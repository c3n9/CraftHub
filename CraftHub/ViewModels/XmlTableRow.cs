using System;
using System.Collections.Generic;
using System.Xml;
using CraftHub.Helpers;

namespace CraftHub.ViewModels;

public sealed class XmlTableRow
{
    private const string NamespaceUri = "http://www.w3.org/2000/xmlns/";

    internal XmlNode Node { get; }
    private int Depth { get; }
    private bool IsNamespace => Node is XmlAttribute { NamespaceURI: NamespaceUri };

    public string Kind => new string(' ', Depth * 2) + Localizer.Get($"XmlNode{Node.NodeType}");
    public string Name => Node is XmlElement or XmlAttribute or XmlProcessingInstruction ? Node.Name : string.Empty;
    public string Value => Node.Value ?? string.Empty;
    public bool CanRename => Node is XmlElement || Node is XmlAttribute && !IsNamespace;
    public bool CanEditValue => Node is XmlText or XmlCDataSection or XmlSignificantWhitespace or XmlWhitespace
        or XmlComment or XmlProcessingInstruction || Node is XmlAttribute && !IsNamespace;
    public bool CanDelete => !IsNamespace && Node is not XmlElement { ParentNode: XmlDocument };

    internal XmlElement? Element => Node switch
    {
        XmlElement element => element,
        XmlAttribute attribute => attribute.OwnerElement,
        _ => Node.ParentNode as XmlElement
    };

    private XmlTableRow(XmlNode node, int depth)
    {
        Node = node;
        Depth = depth;
    }

    internal static IEnumerable<XmlTableRow> Enumerate(XmlDocument document)
    {
        var nodes = new Stack<(XmlNode Node, int Depth)>();
        PushChildren(document, 0);
        while (nodes.TryPop(out var item))
        {
            var (node, depth) = item;
            if (node is XmlDeclaration || node is XmlWhitespace && node.ParentNode is XmlDocument)
                continue;

            yield return new XmlTableRow(node, depth);
            if (node is not XmlElement element) continue;

            PushChildren(element, depth + 1);
            for (var i = element.Attributes.Count - 1; i >= 0; i--)
                nodes.Push((element.Attributes[i], depth + 1));
        }

        void PushChildren(XmlNode parent, int depth)
        {
            for (var child = parent.LastChild; child != null; child = child.PreviousSibling)
            {
                if (child is XmlWhitespace && child.Value!.Contains('\n') &&
                    (child.PreviousSibling is XmlElement || child.NextSibling is XmlElement))
                    continue;
                nodes.Push((child, depth));
            }
        }
    }

    internal static (string Prefix, string LocalName, string Namespace) ResolveName(
        XmlElement context, string name, bool attribute)
    {
        var separator = name.IndexOf(':');
        var prefix = separator < 0 ? string.Empty : XmlConvert.VerifyNCName(name[..separator]);
        var localName = XmlConvert.VerifyNCName(name[(separator + 1)..]);
        var ns = attribute && prefix.Length == 0 ? string.Empty : context.GetNamespaceOfPrefix(prefix);
        if (prefix == "xmlns" || attribute && (prefix.Length == 0 && localName == "xmlns"))
            throw new ArgumentException(Localizer.Get("XmlNamespaceEditError"));
        if (prefix.Length > 0 && string.IsNullOrEmpty(ns))
            throw new ArgumentException(Localizer.Get("XmlUnknownPrefixError", prefix));
        return (prefix, localName, ns ?? string.Empty);
    }
}
