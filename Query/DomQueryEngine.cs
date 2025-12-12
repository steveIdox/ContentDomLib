using System;
using System.Collections.Generic;
using System.Linq;
using ContentDomLib.Models;
using ContentDomLib.Util;

namespace ContentDomLib.Query
{
    /// <summary>
    /// Extremely small query engine for navigating the ContentDom using a simple, XPath-like syntax.
    /// Examples:
    ///   document/headers['Appendices']/NextTable/Contents
    ///   document/fields['Project']/Value
    ///   document/tables['List of appendixes']/Contents
    /// </summary>
    public class DomQueryEngine
    {
        public List<DomTextMatch> Execute(ContentDom dom, string query)
        {
            if (dom == null) throw new ArgumentNullException(nameof(dom));
            if (string.IsNullOrWhiteSpace(query)) throw new ArgumentNullException(nameof(query));

            var parts = query.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            object  current = null;

            foreach (var rawPart in parts)
            {
                var part = rawPart.Trim();

                if (current == null)
                {
                    if (!part.Equals("document", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Query must start with 'document'.");

                    current = dom;
                    continue;
                }

                current = Step(current, part);
            }

            return current as List<DomTextMatch> ?? new List<DomTextMatch>();
        }

        private List<DomTextMatch> Step(object current, string part)
        {
            // Collections: apply step to each element.
            if (current is IEnumerable<DomHeader> headerSeq)
                return StepOverHeaders(headerSeq, part);

            if (current is IEnumerable<DomField> fieldSeq)
                return StepOverFields(fieldSeq, part);

            if (current is IEnumerable<DomTable> tableSeq)
                return StepOverTables(tableSeq, part);

            // Single nodes or DOM root
            return current switch
            {
                ContentDom dom => StepFromDom(dom, part),
                DomHeader header => StepFromHeader(header, part),
                DomTable table => StepFromTable(table, part),
                DomField field => StepFromField(field, part),
                _ => throw new InvalidOperationException($"Unsupported node type: {current.GetType().Name}")
            };
        }

        private List<DomTextMatch> StepFromDom(ContentDom dom, string part)
        {
            List<DomTextMatch> matches = new List<DomTextMatch>();

            if (part.StartsWith("headers", StringComparison.OrdinalIgnoreCase))
            {
                var filter = ExtractFilter(part);
                if (filter == null)
                    return matches;
                matches.AddRange(dom.Headers
                .Where(h => h.Text != null && h.Text.ContainsIgnoreCase(filter))
                .Select(h => new DomTextMatch { Value = h.Text, SourceType = "Header", BlockIndex = h.Index }));
                return matches;
            }

            if (part.StartsWith("fields", StringComparison.OrdinalIgnoreCase))
            {
                var filter = ExtractFilter(part);
                if (filter == null)
                    return matches;

                matches.AddRange(dom.Fields
                    .Where(f => f.Name != null && f.Name.ContainsIgnoreCase(filter))
                    .Select(f => new DomTextMatch { Value = f.Name, SourceType = "Field", BlockIndex = null }));

                matches.AddRange(dom.Fields
                .SelectMany(f => f.Values)
                .Where(v => v != null && v.ContainsIgnoreCase(filter))
                .Select(v => new DomTextMatch { Value = v, SourceType = "FieldValue", BlockIndex = null }));

                return matches;
            }

            if (part.StartsWith("tables", StringComparison.OrdinalIgnoreCase))
            {
                var filter = ExtractFilter(part);
                if (filter == null)
                    return matches;

                // Table name matches
                matches.AddRange(dom.Tables
                    .Where(t => t.Name != null && t.Name.ContainsIgnoreCase(filter))
                    .Select(t => new DomTextMatch { Value = t.Name, SourceType = "TableName", BlockIndex = t.Index }));

                // Header row matches
                matches.AddRange(dom.Tables
                    .Where(t => t.HeaderRow != null)
                    .SelectMany(t => t.HeaderRow.Select((cell, colIdx) => new { cell, t.Index, colIdx }))
                    .Where(x => x.cell != null && x.cell.ContainsIgnoreCase(filter))
                    .Select(x => new DomTextMatch { Value = x.cell, SourceType = "TableHeader", BlockIndex = x.Index, ColIndex = x.colIdx }));

                // Table cell matches
                matches.AddRange(dom.Tables
                    .Where(t => t.Rows != null)
                    .SelectMany(t => t.Rows.Select((row, rowIdx) => new { row, t.Index, rowIdx }))
                    .SelectMany(x => x.row.Select((cell, colIdx) => new { cell, x.Index, x.rowIdx, colIdx }))
                    .Where(x => x.cell != null && x.cell.ContainsIgnoreCase(filter))
                    .Select(x => new DomTextMatch { Value = x.cell, SourceType = "TableCell", BlockIndex = x.Index, RowIndex = x.rowIdx, ColIndex = x.colIdx }));

                return matches;
            }

            // NEW: handle document/all['...']
            if (part.StartsWith("all", StringComparison.OrdinalIgnoreCase))
            {
                var filter = ExtractFilter(part);
                if (filter == null)
                    return matches;

                // Blocks
                matches.AddRange(dom.Blocks
                    .Where(b => b.Text != null && b.Text.ContainsIgnoreCase(filter))
                    .Select(b => new DomTextMatch { Value = b.Text, SourceType = "Block", BlockIndex = b.Index }));

                // Headers
                matches.AddRange(dom.Headers
                    .Where(h => h.Text != null && h.Text.ContainsIgnoreCase(filter))
                    .Select(h => new DomTextMatch { Value = h.Text, SourceType = "Header", BlockIndex = h.Index }));

                // Fields (name and values)
                matches.AddRange(dom.Fields
                    .Where(f => f.Name != null && f.Name.ContainsIgnoreCase(filter))
                    .Select(f => new DomTextMatch { Value = f.Name, SourceType = "Field", BlockIndex = null }));
                matches.AddRange(dom.Fields
                    .SelectMany(f => f.Values)
                    .Where(v => v != null && v.ContainsIgnoreCase(filter))
                    .Select(v => new DomTextMatch { Value = v, SourceType = "FieldValue", BlockIndex = null }));

                // Tables (name, header row, and cells)
                matches.AddRange(dom.Tables
                    .Where(t => t.Name != null && t.Name.ContainsIgnoreCase(filter))
                    .Select(t => new DomTextMatch { Value = t.Name, SourceType = "TableName", BlockIndex = t.Index }));

                matches.AddRange(dom.Tables
                    .Where(t => t.HeaderRow != null)
                    .SelectMany(t => t.HeaderRow.Select((cell, colIdx) => new { cell, t.Index, colIdx }))
                    .Where(x => x.cell != null && x.cell.ContainsIgnoreCase(filter))
                    .Select(x => new DomTextMatch { Value = x.cell, SourceType = "TableHeader", BlockIndex = x.Index, ColIndex = x.colIdx }));

                matches.AddRange(dom.Tables
                    .Where(t => t.Rows != null)
                    .SelectMany(t => t.Rows.Select((row, rowIdx) => new { row, t.Index, rowIdx }))
                    .SelectMany(x => x.row.Select((cell, colIdx) => new { cell, x.Index, x.rowIdx, colIdx }))
                    .Where(x => x.cell != null && x.cell.ContainsIgnoreCase(filter))
                    .Select(x => new DomTextMatch { Value = x.cell, SourceType = "TableCell", BlockIndex = x.Index, RowIndex = x.rowIdx, ColIndex = x.colIdx }));

                return matches;
            }

            throw new InvalidOperationException($"Unsupported token on root: {part}");
        }

        private List<DomTextMatch> StepFromHeader(DomHeader header, string part)
        {
            var matches = new List<DomTextMatch>();
            if (part.Equals("NextTable", StringComparison.OrdinalIgnoreCase) && header.NextTable != null)
            {
                matches.Add(new DomTextMatch
                {
                    Value = header.NextTable.Name,
                    SourceType = "NextTable",
                    BlockIndex = header.NextTable.Index
                });
            }
            return matches;
        }

        private List<DomTextMatch> StepFromTable(DomTable table, string part)
        {
            var matches = new List<DomTextMatch>();
            if (part.Equals("Contents", StringComparison.OrdinalIgnoreCase) && table.Rows != null)
            {
                for (int rowIdx = 0; rowIdx < table.Rows.Length; rowIdx++)
                {
                    var row = table.Rows[rowIdx];
                    for (int colIdx = 0; colIdx < row.Length; colIdx++)
                    {
                        matches.Add(new DomTextMatch
                        {
                            Value = row[colIdx],
                            SourceType = "TableCell",
                            BlockIndex = table.Index,
                            RowIndex = rowIdx,
                            ColIndex = colIdx
                        });
                    }
                }
            }
            return matches;
        }


        private List<DomTextMatch> StepFromField(DomField field, string part)
        {
            var matches = new List<DomTextMatch>();
            if (part.Equals("Value", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Values", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var value in field.Values)
                {
                    matches.Add(new DomTextMatch
                    {
                        Value = value,
                        SourceType = "FieldValue",
                        BlockIndex = null
                    });
                }
            }
            return matches;
        }

        private List<DomTextMatch> StepOverHeaders(IEnumerable<DomHeader> headers, string part)
        {
            var matches = new List<DomTextMatch>();
            if (part.Equals("NextTable", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var header in headers)
                {
                    if (header.NextTable != null && header.NextTable.Name != null)
                    {
                        matches.Add(new DomTextMatch
                        {
                            Value = header.NextTable.Name,
                            SourceType = "NextTable",
                            BlockIndex = header.NextTable.Index
                        });
                    }
                }
                return matches;
            }
            throw new InvalidOperationException($"Unsupported token for header sequence: {part}");
        }

        private List<DomTextMatch> StepOverFields(IEnumerable<DomField> fields, string part)
        {
            var matches = new List<DomTextMatch>();
            if (part.Equals("Value", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Values", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var field in fields)
                {
                    foreach (var value in field.Values)
                    {
                        matches.Add(new DomTextMatch
                        {
                            Value = value,
                            SourceType = "FieldValue",
                            BlockIndex = null
                        });
                    }
                }
                return matches;
            }
            throw new InvalidOperationException($"Unsupported token for field sequence: {part}");
        }

        private List<DomTextMatch> StepOverTables(IEnumerable<DomTable> tables, string part)
        {
            var matches = new List<DomTextMatch>();
            if (part.Equals("Contents", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var table in tables)
                {
                    if (table.Rows != null)
                    {
                        for (int rowIdx = 0; rowIdx < table.Rows.Length; rowIdx++)
                        {
                            var row = table.Rows[rowIdx];
                            for (int colIdx = 0; colIdx < row.Length; colIdx++)
                            {
                                matches.Add(new DomTextMatch
                                {
                                    Value = row[colIdx],
                                    SourceType = "TableCell",
                                    BlockIndex = table.Index,
                                    RowIndex = rowIdx,
                                    ColIndex = colIdx
                                });
                            }
                        }
                    }
                }
                return matches;
            }
            throw new InvalidOperationException($"Unsupported token for table sequence: {part}");
        }

        /// <summary>
        /// Extracts the content inside ['...'] if present.
        /// Example: headers['Appendices'] -> "Appendices"
        /// </summary>
        private static string? ExtractFilter(string token)
        {
            var start = token.IndexOf("['", StringComparison.Ordinal);
            if (start < 0) return null;

            start += 2;
            var end = token.IndexOf("']", start, StringComparison.Ordinal);
            if (end < 0) return null;

            return token.Substring(start, end - start);
        }
    }
}
