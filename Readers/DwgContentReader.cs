using System;
using System.Collections.Generic;
using System.Linq;
using ContentDomLib.Interfaces;
using ContentDomLib.Models;
using ContentDomLib.Util;
using IxMilia.Dxf;
using IxMilia.Dxf.Entities;

namespace ContentDomLib.Readers
{
    /// <summary>
    /// DWG/DXF reader based on IxMilia.Dxf.
    /// For DWG files we first convert to DXF using CADHelper.DwgToDxf().
    ///
    /// Implements the same IContentReader contract as Word/PDF readers and
    /// builds a ContentDom compatible with the query engine.
    /// </summary>
    public class DwgContentReader : IContentReader
    {
        private readonly DxfFile _file;
        private ContentDom? _cachedDom;

        public DwgContentReader(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));

            if (path.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase))
            {
                // External ODA-based converter -> DXF
                path = CadHelper.DwgToDxf(path);
            }

            _file = DxfFile.Load(path);
        }

        // --------------------------------------------------------------------
        // IContentReader surface API
        // --------------------------------------------------------------------

        public string[] AllText()
        {
            var dom = BuildDom();
            return dom.Blocks.Select(b => b.Text).ToArray();
        }

        public string[] Headers()
        {
            var dom = BuildDom();
            return dom.Headers.Select(h => h.Text).ToArray();
        }

        public string[] Headers(string match)
        {
            if (string.IsNullOrWhiteSpace(match))
                return Headers();

            var dom = BuildDom();
            return dom.Headers
                .Where(h => h.Text.ContainsIgnoreCase(match))
                .Select(h => h.Text)
                .ToArray();
        }

        public ContentTable[] Tables()
        {
            var dom = BuildDom();

            // For now, we only expose DomTable.Rows as ContentTable.Rows.
            // You can later enhance this to use actual DxfTable entities.
            return dom.Tables
                .Select(t => new ContentTable
                {
                    Name = t.Name,
                    HeaderRow = t.Rows.FirstOrDefault(),
                    Rows = t.Rows
                })
                .ToArray();
        }

        public ContentTable[] Tables(string match)
        {
            if (string.IsNullOrWhiteSpace(match))
                return Tables();

            return Tables()
                .Where(t =>
                    (!string.IsNullOrWhiteSpace(t.Name) &&
                     t.Name.ContainsIgnoreCase(match)) ||
                    (t.HeaderRow != null &&
                     t.HeaderRow.Any(h => h.ContainsIgnoreCase(match))))
                .ToArray();
        }

        public string[] GetField(string fieldName)
        {
            if (string.IsNullOrWhiteSpace(fieldName))
                return Array.Empty<string>();

            var dom = BuildDom();
            var target = fieldName.Trim();

            return dom.Fields
                .Where(f => f.Name.Equals(target, StringComparison.OrdinalIgnoreCase))
                .SelectMany(f => f.Values)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .ToArray();
        }

        public ContentDom BuildDom()
        {
            if (_cachedDom != null)
                return _cachedDom;

            var dom = new ContentDom();

            BuildBlocks(dom);
            BuildHeaders(dom);
            // TODO: Build CAD tables → DomTable.Rows if/when needed.
            BuildFields(dom);   // A + (stubbed) B/C

            _cachedDom = dom;
            return dom;
        }

        // --------------------------------------------------------------------
        // DOM building helpers
        // --------------------------------------------------------------------

        /// <summary>
        /// Build generic text blocks from text-like entities.
        /// </summary>
        private void BuildBlocks(ContentDom dom)
        {
            var blocks = new List<DomBlock>();
            int index = 0;

            foreach (var entity in _file.Entities)
            {
                string text = entity switch
                {
                    DxfMText mt => mt.Text ?? string.Empty,
                    DxfText t => t.Value?? string.Empty,   // NOTE: if your IxMilia version uses .Value, change to t.Value
                    DxfAttribute att => att.Value ?? string.Empty,
                    _ => string.Empty
                };

                text = Normalize(text);
                if (text.Length == 0)
                    continue;

                blocks.Add(new DomBlock
                {
                    Index = index++,
                    Text = text
                });
            }

            dom.Blocks.AddRange(blocks);
        }

        /// <summary>
        /// Very simple heuristic header detection based on DomBlock text.
        /// </summary>
        private void BuildHeaders(ContentDom dom)
        {
            foreach (var block in dom.Blocks)
            {
                if (IsLikelyHeader(block.Text))
                {
                    dom.Headers.Add(new DomHeader
                    {
                        Index = block.Index,
                        Text = block.Text,
                        Level = 1
                    });
                }
            }

            // No DomTable for CAD yet, so no NextTable linking here.
        }

        private void BuildFields(ContentDom dom)
        {
            int index = dom.Fields.Count;

            BuildAttributeFields(dom, ref index);   // A
            BuildTableFields(dom, ref index);       // B (stub for now → no CAD DomTable populated yet)
            BuildDerivedFields(dom, ref index);     // C (stub)
        }

        /// <summary>
        /// A: Treat block attributes as fields.
        /// document/fields['TAG'] will resolve to these.
        /// </summary>
        private void BuildAttributeFields(ContentDom dom, ref int index)
        {
            var inserts = _file.Entities.OfType<DxfInsert>();

            foreach (var insert in inserts)
            {
                var attrs = insert.Attributes;
                if (attrs == null || attrs.Count == 0)
                    continue;

                string blockName = insert.Name ?? string.Empty;
                string layerName = insert.Layer ?? string.Empty;

                foreach (var att in attrs)
                {
                    // IxMilia 0.8.4:
                    //  TagName = attribute tag
                    //  Value   = displayed value
                    var tag = (att.AttributeTag ?? string.Empty).Trim();
                    var text = Normalize(att.Value ?? string.Empty);

                    if (string.IsNullOrWhiteSpace(tag) ||
                        string.IsNullOrWhiteSpace(text))
                        continue;

                    var field = new DomField
                    {
                        Index = index++,
                        Name = tag,
                        Values = new List<string> { text },
                        Source = DomFieldSource.CadAttribute,
                        BlockName = blockName,
                        LayerName = layerName
                    };

                    dom.Fields.Add(field);
                }
            }
        }

        /// <summary>
        /// B: Optionally treat 2-column rows as key/value fields *if* DomTable is populated.
        /// For now DomTable is not produced by the CAD reader, so this is a safe no-op.
        /// </summary>
        private void BuildTableFields(ContentDom dom, ref int index)
        {
            if (dom.Tables.Count == 0)
                return;

            foreach (var table in dom.Tables)
            {
                foreach (var row in table.Rows)
                {
                    if (row.Length < 2)
                        continue;

                    var key = Normalize(row[0]);
                    var val = Normalize(row[1]);

                    if (string.IsNullOrWhiteSpace(key) ||
                        string.IsNullOrWhiteSpace(val))
                        continue;

                    dom.Fields.Add(new DomField
                    {
                        Index = index++,
                        Name = key,
                        Values = new List<string> { val },
                        Source = DomFieldSource.CadTableCell,
                        TableId = table.Name // just reuse name as a lightweight identifier
                    });
                }
            }
        }

        /// <summary>
        /// C: derived metrics (areas, lengths, etc.) – stubbed for now.
        /// </summary>
        private void BuildDerivedFields(ContentDom dom, ref int index)
        {
            // Example (not implemented, just a placeholder for later):
            // foreach (var poly in _file.Entities.OfType<DxfPolyline>().Where(p => p.IsClosed))
            // {
            //     double area = ComputeArea(poly);
            //     dom.Fields.Add(new DomField
            //     {
            //         Index = index++,
            //         Name = "AREA",
            //         Values = new List<string> { area.ToString(CultureInfo.InvariantCulture) },
            //         Units = "square-feet",
            //         Source = DomFieldSource.CadDerived,
            //         LayerName = poly.Layer
            //     });
            // }
        }

        // --------------------------------------------------------------------
        // Utility helpers
        // --------------------------------------------------------------------

        private static bool IsLikelyHeader(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;

            text = text.Trim();

            return text.Length < 80 &&
                   text.Any(char.IsLetter) &&
                   char.IsUpper(text[0]) &&
                   !text.EndsWith(".");
        }

        private static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;

            var cleaned = s
                .Replace('\u00A0', ' ')  // NBSP
                .Trim();

            cleaned = new string(cleaned.Where(ch => !char.IsControl(ch)).ToArray());
            return cleaned;
        }
    }
}
