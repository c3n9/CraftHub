<p align="center">
  <img src="build-resources/horizontal_banner.png" width="720" alt="CraftHub" />
</p>

# CraftHub

CraftHub is a desktop editor for JSON and XML on Windows, macOS, and Linux. Open a config in a table, switch to its source for a larger edit, and review the changes before saving.

[Download CraftHub](https://github.com/c3n9/CraftHub/releases) · [VS Code extension](https://marketplace.visualstudio.com/items?itemName=c3n9.crafthub) · [Статья об XML-редакторе](docs/crafthub-xml.md)

## Screenshots

These screenshots use sample device configurations. Click any image for the full-size view.

<table>
  <tr>
    <th width="50%">JSON table</th>
    <th width="50%">XML table</th>
  </tr>
  <tr>
    <td><a href="docs/screenshots/json-table.png"><img src="docs/screenshots/json-table.png" alt="JSON table with five sample devices and their polling intervals" /></a></td>
    <td><a href="docs/screenshots/xml-table.png"><img src="docs/screenshots/xml-table.png" alt="XML table with device elements, attributes, and an edited polling interval" /></a></td>
  </tr>
  <tr>
    <th>XML source</th>
    <th>Changes before saving</th>
  </tr>
  <tr>
    <td><a href="docs/screenshots/xml-source.png"><img src="docs/screenshots/xml-source.png" alt="Syntax-highlighted XML source with the new 500 ms polling interval selected" /></a></td>
    <td><a href="docs/screenshots/xml-changes.png"><img src="docs/screenshots/xml-changes.png" alt="Side-by-side comparison showing a polling interval change from 1000 to 500 ms" /></a></td>
  </tr>
</table>

## Features

- **JSON editing.** Import an existing file, review the detected field types, and edit records in a table. Use the source editor for direct changes or open nested objects and arrays from their cells.
- **XML editing.** Edit elements, attributes, and text in a table that follows the document hierarchy. Switch to the source for syntax highlighting, find and replace, formatting, and validation. Files with a DTD open in source mode.
- **Change review.** Compare your current JSON or XML document with the saved version. The standalone JSON comparer accepts two to six documents and supports comparison options, structural differences, and patch export.
- **Formulas and portable workspaces.** Use spreadsheet-style formulas in JSON tables. Keep the formulas in a `.formulas.json` sidecar or export the schema, data, and formulas together as a `.crhb` bundle.
- **C# class import and export.** Build a JSON table schema from a C# class or generate a class from an existing schema.

## Run from source

Install the .NET 10 SDK and run the following commands in a terminal.

```sh
git clone https://github.com/c3n9/CraftHub.git
cd CraftHub
dotnet run --project CraftHub/CraftHub.csproj
```

For a packaged desktop build, see [GitHub Releases](https://github.com/c3n9/CraftHub/releases).

## Community

- [Report a bug or suggest a feature](https://github.com/c3n9/CraftHub/issues)
- [Web tool for class generation by tonyswity](https://tonyswity.github.io/JSONparser/)
- [License](LICENSE)
