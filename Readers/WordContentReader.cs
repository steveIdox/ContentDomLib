
using System;
using System.Collections.Generic;
using System.Linq;
using Aspose.Words;
using Aspose.Words.Tables;
using ContentDomLib.Interfaces;
using ContentDomLib.Models;
using ContentDomLib.Util;

namespace ContentDomLib.Readers
{
    /// <summary>
    /// Aspose.Words-based implementation of IContentReader for DOC/DOCX files.
    /// Includes:
    ///  - Robust field matching via Normalize()
    ///  - Heuristic header detection (for templates that do not use Heading styles)
    /// </summary>
    public class WordContentReader : IContentReader
    {
        private readonly Document _doc;

        public WordContentReader(string path)
        {
            _doc = new Document(path);
        }

        public string[] AllText()
        {
            return _doc.GetText()
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => Normalize(t))
                .Where(t => t.Length > 0)
                .ToArray();
        }

        public string[] Headers()
        {
            var headers = new List<string>();

            var paras = _doc.GetChildNodes(NodeType.Paragraph, true).OfType<Paragraph>().ToList();
            foreach (var p in paras)
            {
                var text = Normalize(p.GetText());
                if (text.Length == 0) continue;

                if (IsHeadingParagraph(p, text))
                    headers.Add(text);
            }

            return headers.ToArray();
        }

        public string[] Headers(string match)
        {
            return Headers()
                .Where(h => h.ContainsIgnoreCase(match))
                .ToArray();
        }

        public ContentTable[] Tables()
        {
            var tables = _doc.GetChildNodes(NodeType.Table, true).OfType<Table>();
            var result = new List<ContentTable>();

            foreach (var table in tables)
            {
                var ct = new ContentTable();

                // Table name = text of preceding paragraph, if any.
                if (table.PreviousSibling is Paragraph para)
                    ct.Name = Normalize(para.GetText());

                if (table.Rows.Count > 0)
                {
                    var headerCells = table.Rows[0].Cells;
                    ct.HeaderRow = headerCells
                        .Select(c => Normalize(c.GetText()))
                        .ToArray();
                }

                ct.Rows = table.Rows
                    .Cast<Row>()
                    .Select(r => r.Cells.Cast<Cell>()
                        .Select(c => Normalize(c.GetText())).ToArray())
                    .ToArray();

                result.Add(ct);
            }

            return result.ToArray();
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

        public string[] GetField(string fieldName)
        {
            string target = Normalize(fieldName);

            foreach (var table in _doc.GetChildNodes(NodeType.Table, true).OfType<Table>())
            {
                foreach (Row row in table.Rows)
                {
                    for (int colIndex = 0; colIndex < row.Cells.Count; colIndex++)
                    {
                        string raw = row.Cells[colIndex].GetText();
                        string label = Normalize(raw);

                        if (label.Equals(target, StringComparison.OrdinalIgnoreCase))
                        {
                            var values = row.Cells
                                .Cast<Cell>()
                                .Skip(colIndex + 1)
                                .Select(c => Normalize(c.GetText()))
                                .Where(v => !string.IsNullOrWhiteSpace(v))
                                .ToArray();

                            return values;
                        }
                    }
                }
            }

            return Array.Empty<string>();
        }

        public ContentDom BuildDom()
        {
            var dom = new ContentDom();

            var allParas = _doc.GetChildNodes(NodeType.Paragraph, true).OfType<Paragraph>().ToList();

            // Blocks (paragraphs)
            for (int i = 0; i < allParas.Count; i++)
            {
                var text = Normalize(allParas[i].GetText());
                if (text.Length == 0) continue;

                dom.Blocks.Add(new DomBlock
                {
                    Index = i,
                    Text = text
                });
            }

            // Headers (using heading styles OR heuristics)
            for (int i = 0; i < allParas.Count; i++)
            {
                var p = allParas[i];
                var text = Normalize(p.GetText());
                if (text.Length == 0) continue;

                if (!IsHeadingParagraph(p, text))
                    continue;

                dom.Headers.Add(new DomHeader
                {
                    Index = i,
                    Text = text,
                    Level = GuessHeadingLevel(p.ParagraphFormat.StyleIdentifier.ToString())
                });
            }

            // Tables
            var tables = _doc.GetChildNodes(NodeType.Table, true).OfType<Table>().ToList();
            for (int i = 0; i < tables.Count; i++)
            {
                var t = tables[i];
                var domTable = new DomTable
                {
                    Index = i,
                    Rows = t.Rows.Cast<Row>()
                        .Select(r => r.Cells.Cast<Cell>()
                            .Select(c => Normalize(c.GetText())).ToArray())
                        .ToArray()
                };

                if (t.PreviousSibling is Paragraph para)
                    domTable.Name = Normalize(para.GetText());

                dom.Tables.Add(domTable);
            }

            // Link headers to next table and tables to preceding header
            LinkHeadersAndTables(dom, allParas, tables);

            // Common cover sheet fields (you can customise this list)
            AddFieldIfPresent(dom, "Project");
            AddFieldIfPresent(dom, "Sub Project");
            AddFieldIfPresent(dom, "Investor");
            AddFieldIfPresent(dom, "Document Originator");
            AddFieldIfPresent(dom, "Contract Number");
            AddFieldIfPresent(dom, "Contract Order Number");
            AddFieldIfPresent(dom, "Document Number");
            AddFieldIfPresent(dom, "Supplier Document Number");
            AddFieldIfPresent(dom, "Sub Supplier Document Number");
            AddFieldIfPresent(dom, "Document Title");
            AddFieldIfPresent(dom, "Document Date");
            AddFieldIfPresent(dom, "Document Information Categorization");
            AddFieldIfPresent(dom, "Revision");

            return dom;
        }

        private void AddFieldIfPresent(ContentDom dom, string fieldName)
        {
            var values = GetField(fieldName);
            if (values.Length == 0) return;

            dom.Fields.Add(new DomField
            {
                Name = fieldName,
                Values = values.ToList(),
                Source = DomFieldSource.DocxTableCell
            });
        }

        private static int GuessHeadingLevel(string styleIdentifier)
        {
            // e.g. "Heading1", "Heading2"
            var digits = new string(styleIdentifier.Where(char.IsDigit).ToArray());
            if (int.TryParse(digits, out int level))
                return level;

            // For heuristic-only headers, default to level 1
            return 1;
        }

        private static void LinkHeadersAndTables(
            ContentDom dom,
            IList<Paragraph> allParas,
            IList<Table> allTables)
        {
            // Map paragraph index -> table index when table follows that paragraph.
            var paraToTable = new Dictionary<int, DomTable>();

            for (int tIndex = 0; tIndex < allTables.Count; tIndex++)
            {
                var table = allTables[tIndex];
                if (table.PreviousSibling is Paragraph para)
                {
                    var paraIndex = allParas.IndexOf(para);
                    if (paraIndex >= 0)
                    {
                        var domTable = dom.Tables[tIndex];
                        paraToTable[paraIndex] = domTable;
                    }
                }
            }

            // Link header.NextTable
            foreach (var header in dom.Headers)
            {
                if (paraToTable.TryGetValue(header.Index, out var table))
                {
                    header.NextTable = table;
                    table.PrecedingHeader = header;
                }
            }
        }

        private static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;

            // Replace non-breaking spaces with normal spaces and trim.
            var cleaned = s
                .Replace('\u00A0', ' ')  // NBSP
                .Trim();

            // Remove control characters.
            cleaned = new string(cleaned.Where(ch => !char.IsControl(ch)).ToArray());

            return cleaned;
        }

        private static bool IsHeadingParagraph(Paragraph p, string normalizedText)
        {
            if (string.IsNullOrWhiteSpace(normalizedText))
                return false;

            var styleId = p.ParagraphFormat.StyleIdentifier.ToString();
            var styleName = p.ParagraphFormat.StyleName ?? string.Empty;

            // 1) True Word heading style
            if (styleId.StartsWith("Heading", StringComparison.OrdinalIgnoreCase))
                return true;

            // 2) Title-like style names
            if (styleName.IndexOf("Heading", StringComparison.OrdinalIgnoreCase) >= 0 ||
                styleName.IndexOf("Title", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            // 3) Heuristic: short-ish line, starting with capital, containing letters and not ending with '.'
            if (normalizedText.Length < 80 &&
                !normalizedText.EndsWith(".") &&
                normalizedText.Any(char.IsLetter) &&
                char.IsLetter(normalizedText[0]) &&
                char.IsUpper(normalizedText[0]))
            {
                return true;
            }

            return false;
        }
    }
}
