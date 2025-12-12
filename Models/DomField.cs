using System.Collections.Generic;

namespace ContentDomLib.Models
{
    public enum DomFieldSource
    {
        Unknown = 0,
        CadAttribute,
        CadTableCell,
        CadDerived,
        DocxTableCell,
        ExcelCell,
        PdfInferred
    }

    public class DomField
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Always store values as an array for consistency.
        /// DOCX: multiple values (e.g. multi-cell rows)
        /// CAD: typically a single entry
        /// PDF: inferred pairs, 1 or more
        /// </summary>
        public List<string> Values { get; set; } = new();

        public int Index { get; set; }
        public DomFieldSource Source { get; set; } = DomFieldSource.Unknown;

        // Optional metadata depending on reader type:
        public string? BlockName { get; set; }   // CAD
        public string? LayerName { get; set; }   // CAD
        public string? TableId { get; set; }     // CAD or PDF
        public string? Units { get; set; }       // CAD / derived
    }
}
