
# ContentDomLib

A small C# library that builds a DOM-like model over Office documents and exposes
a simple query language for configuration-driven extraction.

## Features

- `IContentReader` abstraction for type-agnostic readers (Word/PDF/CAD).
- `WordContentReader` implementation using Aspose.Words.
- DOM model:
  - `ContentDom`, `DomHeader`, `DomTable`, `DomField`, `DomBlock`.
- Query engine:
  - XPath-like queries such as:

    - `document/headers['Appendices']/NextTable/Contents`
    - `document/fields['Project']/Value`
    - `document/tables['List of appendixes']/Contents`

## Getting Started

1. Add the project to your solution and restore NuGet packages.
2. Make sure you have a valid Aspose.Words license if required.

```csharp
using ContentDomLib.Readers;
using ContentDomLib.Query;

// Build reader and DOM
var reader = new WordContentReader("0111-F01-coverpage-PEJ-v3.docx");
var dom = reader.BuildDom();

// Example 1: cover sheet field
var engine = new DomQueryEngine();
var projectValue = engine.Execute(dom, "document/fields['Project']/Value");

// Example 2: table after 'Appendices' header
var appendicesTableRows = engine.Execute(dom, "document/headers['Appendices']/NextTable/Contents");
```

The query engine returns `object` so you will typically cast the result to the expected type
(e.g. `string`, `string[]`, `string[][]`, or a list of those).
