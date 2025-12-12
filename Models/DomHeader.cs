
namespace ContentDomLib.Models
{
    /// <summary>
    /// Represents a heading in the document (e.g. Heading 1..6).
    /// </summary>
    public class DomHeader
    {
        public string Text { get; set; } = string.Empty;
        public int Level { get; set; }
        public int Index { get; set; }

        /// <summary>
        /// First table that appears after this header in the document flow.
        /// </summary>
        public DomTable? NextTable { get; set; }
    }
}
