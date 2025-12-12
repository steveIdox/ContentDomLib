
using System;

namespace ContentDomLib.Models
{
    /// <summary>
    /// Logical table representation used by the DOM and readers.
    /// </summary>
    public class ContentTable
    {
        public string? Name { get; set; }
        public string[]? HeaderRow { get; set; }
        public string[][] Rows { get; set; } = Array.Empty<string[]>();
    }
}
