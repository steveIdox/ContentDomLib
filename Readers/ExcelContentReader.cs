using System;
using System.Collections.Generic;
using System.Linq;
using Aspose.Cells;
using ContentDomLib.Interfaces;
using ContentDomLib.Models;
using ContentDomLib.Util;

namespace ContentDomLib.Readers
{
    /// <summary>
    /// Aspose.Cells-based implementation of IContentReader for Excel files (XLS/XLSX).
    /// Provides abstraction for extracting text, headers, tables, and fields.
    /// </summary>  
    public class ExcelContentReader : IContentReader
    {
        private readonly Workbook _workbook;

        public ExcelContentReader(string path)
        {
            _workbook = new Workbook(path);
        }

        public string[] AllText()
        {
            var items = new List<string>();
            foreach (var sheet in _workbook.Worksheets)
            {
                foreach (var cell in sheet.Cells)
                {
                    var val = Normalize(cell.ToString());
                    if (!string.IsNullOrWhiteSpace(val))
                        items.Add(val);
                }
            }
            return items.ToArray();
        }

        public string[] Headers()
        {
            var headers = new List<string>();
            foreach (var sheet in _workbook.Worksheets)
            {
                // Assume first row contains headers
                var firstRow = sheet.Cells.Rows[0];
                foreach (var cell in firstRow)
                {
                    var val = Normalize(cell.ToString());
                    if (!string.IsNullOrWhiteSpace(val))
                        headers.Add(val);
                }
            }
            return headers.ToArray();
        }

        public string[] Headers(string match)
        {
            return Headers()
                .Where(h => h.Contains(match, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        public ContentTable[] Tables()
        {
            var tables = new List<ContentTable>();
            foreach (var sheet in _workbook.Worksheets)
            {
                var ct = new ContentTable
                {
                    Name = sheet.Name
                };
                var rows = new List<string[]>();
                for (int r = 0; r < sheet.Cells.MaxDataRow + 1; r++)
                {
                    var row = new List<string>();
                    for (int c = 0; c < sheet.Cells.MaxDataColumn + 1; c++)
                    {
                        var val = Normalize(sheet.Cells[r, c].StringValue);
                        row.Add(val);
                    }
                    rows.Add(row.ToArray());
                }
                ct.Rows = rows.ToArray();
                ct.HeaderRow = rows.Count > 0 ? rows[0] : null;
                tables.Add(ct);
            }
            return tables.ToArray();
        }

        public ContentTable[] Tables(string match)
        {
            return Tables()
                .Where(t => (!string.IsNullOrWhiteSpace(t.Name) && t.Name.Contains(match, StringComparison.OrdinalIgnoreCase))
                    || (t.HeaderRow != null && t.HeaderRow.Any(h => h.Contains(match, StringComparison.OrdinalIgnoreCase))))
                .ToArray();
        }

        public string[] GetField(string fieldName)
        {
            string target = Normalize(fieldName);
            foreach (var sheet in _workbook.Worksheets)
            {
                for (int r = 0; r < sheet.Cells.MaxDataRow + 1; r++)
                {
                    for (int c = 0; c < sheet.Cells.MaxDataColumn + 1; c++)
                    {
                        var label = Normalize(sheet.Cells[r, c].StringValue);
                        if (label.Equals(target, StringComparison.OrdinalIgnoreCase))
                        {
                            // Return all values in the same row after the field name
                            var values = new List<string>();
                            for (int cc = c + 1; cc < sheet.Cells.MaxDataColumn + 1; cc++)
                            {
                                var val = Normalize(sheet.Cells[r, cc].StringValue);
                                if (!string.IsNullOrWhiteSpace(val))
                                    values.Add(val);
                            }
                            return values.ToArray();
                        }
                    }
                }
            }
            return Array.Empty<string>();
        }

        public ContentDom BuildDom()
        {
            var dom = new ContentDom();
            int blockIndex = 0;
            foreach (var text in AllText())
            {
                dom.Blocks.Add(new DomBlock
                {
                    Index = blockIndex++,
                    Text = text
                });
            }
            int headerIndex = 0;
            foreach (var header in Headers())
            {
                dom.Headers.Add(new DomHeader
                {
                    Index = headerIndex++,
                    Text = header,
                    Level = 1
                });
            }
            int tableIndex = 0;
            foreach (var table in Tables())
            {
                dom.Tables.Add(new DomTable
                {
                    Index = tableIndex++,
                    Name = table.Name,
                    Rows = table.Rows,
                    PrecedingHeader = table.HeaderRow != null ? null : null
                });
            }
            // Link headers to tables (simple heuristic: header index matches table index)
            for (int i = 0; i < dom.Headers.Count && i < dom.Tables.Count; i++)
            {
                dom.Headers[i].NextTable = dom.Tables[i];
                dom.Tables[i].PrecedingHeader = dom.Headers[i];
            }
            // Add common fields
            foreach (var fn in new[]
            {
                "Project",
                "Sub Project",
                "Document Number",
                "Document Title",
                "Revision"
            })
            {
                var v = GetField(fn);
                if (v.Length > 0)
                {
                    dom.Fields.Add(new DomField
                    {
                        Name = fn,
                        Values = v.ToList(),
                        Source = DomFieldSource.ExcelCell
                    });
                }
            }
            return dom;
        }

        private static string Normalize(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            return new string(s.Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        }
    }
}
