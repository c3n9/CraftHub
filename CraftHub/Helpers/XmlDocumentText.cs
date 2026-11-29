using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;

namespace CraftHub.Helpers;

internal static class XmlDocumentText
{
    public const string Extension = ".xml";
    public const string NewDocument = "<root />";
    public static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    static XmlDocumentText() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static bool IsXmlFile(string path) =>
        Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase);

    public static (string Text, Encoding Encoding) Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Encoding encoding = new UTF8Encoding(false);

        // Probe the XML declaration even for documents whose body is malformed. The raw
        // text must still be available in the editor so the user can fix it.
        using (var probe = new XmlTextReader(new MemoryStream(bytes))
               { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })
        {
            try { probe.Read(); }
            catch (Exception ex) when (ex is XmlException or NotSupportedException or ArgumentException) { }

            if (probe.Encoding is { } detected && detected.CodePage != Utf8.CodePage)
                encoding = detected;
        }

        // Detect physical BOMs and use replacement characters for broken byte sequences so
        // the document can still be opened for repair.
        using var reader = new StreamReader(new MemoryStream(bytes), encoding);
        var text = reader.ReadToEnd();
        return (text, reader.CurrentEncoding);
    }

    public static Encoding Validate(string text, Encoding originalEncoding)
    {
        string? declaredEncoding = null;
        using var reader = CreateReader(text);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.XmlDeclaration)
                declaredEncoding = reader.GetAttribute("encoding");
        }

        if (declaredEncoding == null)
            return originalEncoding.CodePage == Utf8.CodePage || originalEncoding.GetPreamble().Length > 0
                ? originalEncoding
                : Utf8;

        // A generic UTF-16/32 declaration can be used with either byte order.
        if ((declaredEncoding.Equals("utf-16", StringComparison.OrdinalIgnoreCase) &&
             originalEncoding.CodePage is 1200 or 1201) ||
            (declaredEncoding.Equals("utf-32", StringComparison.OrdinalIgnoreCase) &&
             originalEncoding.CodePage is 12000 or 12001))
            return originalEncoding;

        var encoding = Encoding.GetEncoding(declaredEncoding);
        if (encoding.CodePage == originalEncoding.CodePage) return originalEncoding;
        return encoding.CodePage == Utf8.CodePage ? Utf8 : encoding;
    }

    public static async Task WriteAsync(string path, string text, Encoding encoding)
    {
        var strict = (Encoding)encoding.Clone();
        strict.EncoderFallback = EncoderFallback.ExceptionFallback;
        var temporaryPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".{Guid.NewGuid():N}.tmp");

        var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 4096, useAsync: true);
        try
        {
            await using (stream)
            await using (var writer = new StreamWriter(stream, strict, leaveOpen: true))
                await writer.WriteAsync(text);

            if (File.Exists(path))
                File.Replace(temporaryPath, path, null);
            else
                File.Move(temporaryPath, path);
        }
        catch
        {
            try { File.Delete(temporaryPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    public static XmlDocument ParseTable(string text)
    {
        using var reader = CreateReader(text);
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        document.Load(reader);
        return document;
    }

    public static string? Format(string text, bool indented)
    {
        var document = ParseTable(text);
        // A DOM loaded through XmlReader can expand entity references. Keep their source intact.
        if (document.DocumentType != null) return null;

        Layout(document, indented);
        var formatted = Serialize(document, indented ? "\n" : string.Empty);
        return text.Contains("\r\n", StringComparison.Ordinal)
            ? formatted.Replace("\n", "\r\n", StringComparison.Ordinal)
            : formatted;
    }

    public static string Serialize(XmlDocument document, string? topLevelSeparator = null)
    {
        var result = new StringBuilder();
        if (document.FirstChild is XmlDeclaration declaration)
            result.Append(declaration.OuterXml);

        // Entitize characters such as a literal CR in a text node or tabs in an attribute.
        // Writing them out verbatim would change their value on the next XML parse.
        using (var writer = XmlWriter.Create(result, new XmlWriterSettings
               { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize }))
        {
            var hasPreviousNode = result.Length > 0;
            foreach (XmlNode node in document.ChildNodes)
            {
                if (node is XmlDeclaration || topLevelSeparator != null && node is XmlWhitespace) continue;

                if (hasPreviousNode && topLevelSeparator is { Length: > 0 }) writer.WriteWhitespace(topLevelSeparator);
                node.WriteTo(writer);
                hasPreviousNode = true;
            }
        }
        return result.ToString();
    }

    private static XmlReader CreateReader(string text) => XmlReader.Create(new StringReader(text), new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Parse,
        XmlResolver = null,
        MaxCharactersFromEntities = 1_000_000
    });

    private static void Layout(XmlDocument document, bool indented)
    {
        var pending = new Stack<(XmlElement Element, int Depth)>();
        pending.Push((document.DocumentElement!, 1));
        while (pending.TryPop(out var item))
        {
            var (element, depth) = item;
            if (indented && depth > 256)
                throw new XmlException(Localizer.Get("XmlFormatDepthError", 256));

            if (element.GetAttribute("space", "http://www.w3.org/XML/1998/namespace") == "preserve")
                continue;

            var nodes = element.ChildNodes.Cast<XmlNode>().ToArray();
            // Preserve mixed content, whitespace-only values and spaces between inline elements.
            if (nodes.All(node => node is XmlWhitespace) ||
                nodes.Any(node => node is XmlText or XmlCDataSection or XmlSignificantWhitespace ||
                    node is XmlWhitespace whitespace && !whitespace.Value!.Contains('\n')))
                continue;

            foreach (var node in nodes)
            {
                if (node is XmlWhitespace)
                {
                    element.RemoveChild(node);
                    continue;
                }

                if (indented)
                    element.InsertBefore(document.CreateWhitespace("\n" + new string(' ', depth * 2)), node);
                if (node is XmlElement child)
                    pending.Push((child, depth + 1));
            }

            if (indented)
                element.AppendChild(document.CreateWhitespace("\n" + new string(' ', (depth - 1) * 2)));
        }
    }
}
