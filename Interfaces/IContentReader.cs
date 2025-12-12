
using ContentDomLib.Models;

namespace ContentDomLib.Interfaces
{
    /// <summary>
    /// Type-agnostic content reader abstraction for Office/PDF/CAD etc.
    /// Concrete implementations are free to use any underlying libraries.
    /// </summary>
    public interface IContentReader
    {
        /// <summary>
        /// Returns all text fragments in logical reading order.
        /// </summary>
        string[] AllText();

        /// <summary>
        /// Returns all headers in the document.
        /// </summary>
        string[] Headers();

        /// <summary>
        /// Returns headers matching the supplied filter text (case-insensitive contains).
        /// </summary>
        string[] Headers(string match);

        /// <summary>
        /// Returns all logical tables in the document.
        /// </summary>
        ContentTable[] Tables();

        /// <summary>
        /// Returns tables whose name or header row contains the supplied text (case-insensitive).
        /// </summary>
        ContentTable[] Tables(string match);

        /// <summary>
        /// Returns the value cells associated with a given label in structured regions
        /// such as a cover sheet table. Implementations decide how to locate fields.
        /// </summary>
        string[] GetField(string fieldName);

        /// <summary>
        /// Builds a DOM representation for high-level navigation and querying.
        /// </summary>
        ContentDom BuildDom();
    }
}
