namespace ContentDomLib.Models
{
    /// <summary>
    /// Table node in the DOM with a link back to its preceding header.
    /// </summary>
    public class DomTable
    {
        public string? Name { get; set; }
        public int Index { get; set; }
        public string[][] Rows { get; set; } = new string[0][];

        /// <summary>
        /// Header that directly precedes this table (if any).
        /// </summary>
        public DomHeader? PrecedingHeader { get; set; }
        public string[] HeaderRow { get; set; }
    }
}
