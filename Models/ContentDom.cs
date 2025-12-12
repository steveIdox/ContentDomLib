using ContentDomLib.Models;
using System.Collections.Generic;

public class ContentDom
{
    public List<DomBlock> Blocks { get; } = new();
    public List<DomHeader> Headers { get; } = new();
    public List<DomField> Fields { get; } = new();
    public List<DomTable> Tables { get; } = new();
}
