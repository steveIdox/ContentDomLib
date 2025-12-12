namespace ContentDomLib.Models
{
    public class DomTextMatch
    {
        public string Value { get; set; }
        public string SourceType { get; set; } // e.g. "Header", "TableCell"
        public int? RowIndex { get; set; }
        public int? ColIndex { get; set; }
        public int? BlockIndex { get; set; }
        public string SourceText { get; set; }
    }
}