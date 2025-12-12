
namespace ContentDomLib.Models
{
    /// <summary>
    /// Represents a generic text block (paragraph) in the document.
    /// Currently minimal but can be extended with position, style, etc.
    /// </summary>
    public class DomBlock
    {
        public string Name { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public int Index { get; set; }
    }
}
