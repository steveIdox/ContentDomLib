using Aspose.Pdf;
using Aspose.Pdf.Text;
using ContentDomLib.Interfaces;
using ContentDomLib.Models;
using ContentDomLib.Util;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ContentDomLib.Readers
{
    /// <summary>
    /// Aspose.PDF-based implementation of IContentReader for PDF files.
    /// Includes:
    ///  - Text extraction
    ///  - Table extraction (Aspose.PDF table detector)
    ///  - Heuristic heading detection (similar to WordContentReader)
    ///  - Key/Value field detection (based on 2-column heuristics)
    ///  - DOM builder compatible with the query engine
    /// </summary>
    public class PdfContentReader : IContentReader
    {
        private readonly Document _pdf;

        public PdfContentReader(string path)
        {
            _pdf = new Document(path);
        }

        // -----------------------------------------------------------
        // TEXT EXTRACTION
        // -----------------------------------------------------------
        public string[] AllText()
        {
            var collector = new TextFragmentAbsorber();
            _pdf.Pages.Accept(collector);

            return collector.TextFragments
                .Select(f => Normalize(f.Text))
                .Where(t => t.Length > 0)
                .ToArray();
        }

        // -----------------------------------------------------------
        // HEADER EXTRACTION (HEURISTIC)
        // -----------------------------------------------------------
        public string[] Headers()
        {
            var result = new List<string>();

            foreach (var page in _pdf.Pages)
            {
                var absorber = new TextFragmentAbsorber();
                page.Accept(absorber);

                foreach (var frag in absorber.TextFragments)
                {
                    string text = Normalize(frag.Text);
                    if (text.Length == 0) continue;

                    if (IsLikelyHeader(frag, text))
                        result.Add(text);
                }
            }

            return result.ToArray();
        }

        public string[] Headers(string match)
        {
            return Headers()
                .Where(h => h.ContainsIgnoreCase(match))
                .ToArray();
        }

        // -----------------------------------------------------------
        // TABLE EXTRACTION
        // -----------------------------------------------------------
        public ContentTable[] Tables()
        {
            var list = new List<ContentTable>();

            foreach (var page in _pdf.Pages)
            {
                var absorber = new TableAbsorber();
                absorber.Visit(page);

                foreach (var table in absorber.TableList)
                {
                    var ct = new ContentTable();

                    // Try to detect a title immediately above table (1–2cm region)
                    string? title = ExtractTableTitle(page, table);
                    if (!string.IsNullOrWhiteSpace(title))
                        ct.Name = Normalize(title);

                    // Header row: first row
                    if (table.RowList.Count > 0)
                    {
                        var headerRow = table.RowList[0];
                        ct.HeaderRow = headerRow.CellList
                            .Select(c => Normalize(string.Concat(c.TextFragments.Select(f => f.Text))))
                            .ToArray();
                    }

                    // Rows (all)
                    ct.Rows = table.RowList
                        .Select(row => row.CellList
                            .Select(c => Normalize(string.Concat(c.TextFragments.Select(f => f.Text))))
                            .ToArray())
                        .ToArray();

                    list.Add(ct);
                }
            }

            return list.ToArray();
        }

        public ContentTable[] Tables(string match)
        {
            return Tables()
                .Where(t =>
                    (!string.IsNullOrWhiteSpace(t.Name) &&
                        t.Name.ContainsIgnoreCase(match))
                    ||
                    (t.HeaderRow != null && t.HeaderRow.Any(h =>
                        h.ContainsIgnoreCase(match))))
                .ToArray();
        }

        // -----------------------------------------------------------
        // FIELD (KEY/VALUE) EXTRACTION
        // -----------------------------------------------------------
        public string[] GetField(string fieldName)
        {
            string target = Normalize(fieldName);

            foreach (var table in Tables())
            {
                foreach (var row in table.Rows)
                {
                    if (row.Length < 2)
                        continue;

                    string label = Normalize(row[0]);

                    if (label.Equals(target, StringComparison.OrdinalIgnoreCase))
                    {
                        return row.Skip(1)
                            .Select(Normalize)
                            .Where(v => !string.IsNullOrWhiteSpace(v))
                            .ToArray();
                    }
                }
            }

            return Array.Empty<string>();
        }

        // -----------------------------------------------------------
        // DOM BUILDING
        // -----------------------------------------------------------
        public ContentDom BuildDom()
        {
            var dom = new ContentDom();

            var allBlocks = ExtractBlocks();
            foreach (var block in allBlocks)
                dom.Blocks.Add(block);

            // Detect headers (same heuristic used earlier)
            foreach (var block in allBlocks)
            {
                if (IsLikelyHeader(block))
                {
                    dom.Headers.Add(new DomHeader
                    {
                        Index = block.Index,
                        Text = block.Text,
                        Level = 1
                    });
                }
            }

            // Tables
            var allTables = Tables();
            for (int i = 0; i < allTables.Length; i++)
            {
                dom.Tables.Add(new DomTable
                {
                    Index = i,
                    Name = allTables[i].Name,
                    Rows = allTables[i].Rows
                });
            }

            // Link headers to next table
            LinkHeadersAndTables(dom);

            // Autofill cover sheet fields (if any)
            AddCommonFields(dom);

            return dom;
        }

        // -----------------------------------------------------------
        // Supporting helpers
        // -----------------------------------------------------------
        private List<DomBlock> ExtractBlocks()
        {
            var blocks = new List<DomBlock>();
            int index = 0;

            foreach (var page in _pdf.Pages)
            {
                var absorber = new TextFragmentAbsorber();
                page.Accept(absorber);

                foreach (var frag in absorber.TextFragments)
                {
                    string t = Normalize(frag.Text);
                    if (t.Length == 0) continue;

                    blocks.Add(new DomBlock
                    {
                        Index = index++,
                        Text = t
                    });
                }
            }

            return blocks;
        }

        private static bool IsLikelyHeader(TextFragment frag, string text)
        {
            if (text.Length < 80 &&
                text.Any(char.IsLetter) &&
                char.IsUpper(text[0]) &&
                !text.EndsWith("."))
            {
                // Additional PDF-specific cues:
                // larger font, bold, centered
                var fontSize = frag.TextState.FontSize;
                if (fontSize >= 12) return true;

                if (frag.TextState.FontStyle == FontStyles.Bold)
                    return true;

                return true;
            }

            return false;
        }

        private static bool IsLikelyHeader(DomBlock block)
        {
            var t = block.Text;
            return t.Length < 80 &&
                   t.Any(char.IsLetter) &&
                   char.IsUpper(t[0]) &&
                   !t.EndsWith(".");
        }

        private static void AddCommonFields(ContentDom dom)
        {
            string[] keys =
            {
        "Project", "Sub Project", "Investor",
        "Document Originator", "Contract Number",
        "Contract Order Number", "Document Number",
        "Supplier Document Number", "Sub Supplier Document Number",
        "Document Title", "Document Date",
        "Document Information Categorization", "Revision"
    };

            foreach (var k in keys)
            {
                var vals = dom.Tables
                    .SelectMany(t => t.Rows)
                    .Where(r => r.Length > 1)
                    .Where(r => Normalize(r[0]).Equals(k, StringComparison.OrdinalIgnoreCase))
                    .Select(r => r.Skip(1)
                                  .Select(Normalize)
                                  .Where(v => !string.IsNullOrWhiteSpace(v))
                                  .ToArray())
                    .FirstOrDefault();

                if (vals != null && vals.Length > 0)
                {
                    dom.Fields.Add(new DomField
                    {
                        Name = k,
                        Values = vals.ToList(),
                        Source = DomFieldSource.PdfInferred
                    });
                }
            }
        }


        private static void LinkHeadersAndTables(ContentDom dom)
        {
            foreach (var header in dom.Headers)
            {
                var next = dom.Tables
                    .OrderBy(t => t.Index)
                    .FirstOrDefault(t => t.Index > header.Index);

                if (next != null)
                {
                    header.NextTable = next;
                    next.PrecedingHeader = header;
                }
            }
        }

        private static string? ExtractTableTitle(Page page, AbsorbedTable table)
        {
            var absorber = new TextFragmentAbsorber();
            page.Accept(absorber);

            // Look for nearest text above table bounding box
            var box = table.Rectangle;

            var candidates = absorber.TextFragments
                .Where(f => f.Rectangle.LLY > box.URY &&
                            f.Rectangle.LLY < box.URY + 40) // small band above table
                .OrderBy(f => f.Rectangle.LLY)
                .Select(f => f.Text)
                .ToList();

            return candidates.FirstOrDefault();
        }

        private static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;

            var cleaned = s
                .Replace('\u00A0', ' ')
                .Trim();

            cleaned = new string(cleaned.Where(ch => !char.IsControl(ch)).ToArray());

            return cleaned;
        }
    }
}
