using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CraftHub.Core;
using CraftHub.Helpers;

namespace CraftHub.ViewModels;

public partial class WorkspaceViewModel
{
    private Encoding _xmlEncoding = XmlDocumentText.Utf8;
    private string _baselineXmlText = string.Empty;
    private XmlDocument? _xmlTableDocument;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTableEditorMode), nameof(IsTextEditorMode), nameof(IsXmlEditorMode))]
    private bool _isXmlDocument;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextEditorMode), nameof(IsXmlEditorMode))]
    private bool _isXmlTableMode;

    [ObservableProperty] private IReadOnlyList<XmlTableRow> _xmlRows = Array.Empty<XmlTableRow>();
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddXmlNodeCommand), nameof(DeleteXmlNodeCommand))]
    private XmlTableRow? _selectedXmlRow;

    public bool IsXmlEditorMode => IsXmlDocument && !IsXmlTableMode;
    public bool IsTextEditorMode => IsJsonEditorMode || IsXmlEditorMode;
    public bool HasTableUndo => IsTableEditorMode || IsXmlTableMode;

    private async Task<bool> ImportXmlFromPathAsync(string path)
    {
        if (!IsEmpty) return false;

        IsBusy = true;
        _isLoading = true;
        try
        {
            var writeTime = SafeGetWriteTime(path);
            var (text, encoding) = await Task.Run(() => XmlDocumentText.Read(path));
            _xmlEncoding = encoding;
            _baselineXmlText = text;
            StartXmlDocument(text);
            FilePath = path;
            Header = Path.GetFileNameWithoutExtension(path);
            _fileWriteTimeUtc = writeTime;
            IsModified = false;
            await LoadXmlTableAsync(showUnsupported: false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            NotifyError(ex.Message);
            return false;
        }
        finally
        {
            _isLoading = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void NewXml()
    {
        var target = IsEmpty ? this : RequestNewWorkspace?.Invoke();
        if (target == null) return;

        target.StartXmlDocument(XmlDocumentText.NewDocument);
        target.SetXmlTable(XmlDocumentText.ParseTable(XmlDocumentText.NewDocument));
        target.MarkDirty();
    }

    private void StartXmlDocument(string text)
    {
        ClearEditorError();
        RawEditorText = text;
        IsXmlDocument = true;
        NotifyTableUndoChanged();
    }

    partial void OnIsXmlTableModeChanged(bool value) => NotifyTableUndoChanged();

    private void NotifyTableUndoChanged()
    {
        OnPropertyChanged(nameof(HasTableUndo));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private async Task SwitchToXmlTableAsync()
    {
        if (!IsXmlEditorMode || IsBusy) return;
        IsBusy = true;
        try { await LoadXmlTableAsync(showUnsupported: true); }
        finally { IsBusy = false; }
    }

    private async Task LoadXmlTableAsync(bool showUnsupported)
    {
        var text = RawEditorText;
        try
        {
            var document = await Task.Run(() => XmlDocumentText.ParseTable(text));
            if (text != RawEditorText) return;

            ClearEditorError();
            if (document.DocumentType == null)
                SetXmlTable(document);
            else if (showUnsupported)
                NotifyWarning(Localizer.Get("XmlDtdTextOnly"));
        }
        catch (XmlException ex)
        {
            if (text == RawEditorText) ShowXmlError(ex);
        }
    }

    private void SetXmlTable(XmlDocument document)
    {
        _xmlTableDocument = document;
        RefreshXmlRows(document.DocumentElement);
        UndoRedo.Clear();
        IsXmlTableMode = true;
    }

    [RelayCommand]
    private void SwitchToXmlSource()
    {
        IsXmlTableMode = false;
        _xmlTableDocument = null;
        XmlRows = Array.Empty<XmlTableRow>();
        SelectedXmlRow = null;
        UndoRedo.Clear();
    }

    private bool CanAddXmlNode(string? kind) => SelectedXmlRow?.Element != null;
    private bool CanDeleteXmlNode() => SelectedXmlRow?.CanDelete == true;

    [RelayCommand(CanExecute = nameof(CanAddXmlNode))]
    private async Task AddXmlNodeAsync(string? kind)
    {
        if (kind is not ("Element" or "Attribute" or "Text")) return;
        if (_xmlTableDocument is not { } document || SelectedXmlRow?.Element is not { } element) return;

        var textNode = kind == "Text";
        var input = await _dialogService.ShowInputDialogAsync(Localizer.Get($"XmlAdd{kind}"),
            Localizer.Get(textNode ? "XmlNodeValue" : "XmlNodeName"), string.Empty);
        if (string.IsNullOrEmpty(input) || document != _xmlTableDocument) return;

        ApplyXmlTableEdit(() =>
        {
            if (textNode) return element.AppendChild(document.CreateTextNode(input));

            var attribute = kind == "Attribute";
            var (prefix, name, ns) = XmlTableRow.ResolveName(element, input.Trim(), attribute);
            if (!attribute) return element.AppendChild(document.CreateElement(prefix, name, ns));

            CheckXmlAttributeName(element, name, ns);
            return element.Attributes.Append(document.CreateAttribute(prefix, name, ns));
        });
    }

    [RelayCommand(CanExecute = nameof(CanDeleteXmlNode))]
    private void DeleteXmlNode()
    {
        if (SelectedXmlRow is not { CanDelete: true } row) return;
        ApplyXmlTableEdit(() =>
        {
            if (row.Node is XmlAttribute attr)
            {
                var owner = attr.OwnerElement!;
                owner.RemoveAttributeNode(attr);
                return owner;
            }

            var parent = row.Node.ParentNode!;
            parent.RemoveChild(row.Node);
            return parent;
        });
    }

    internal void EditXmlCell(XmlTableRow row, bool name, string value)
    {
        if (!XmlRows.Contains(row) || (name ? !row.CanRename : !row.CanEditValue)) return;
        if (name) value = value.Trim();
        if (value == (name ? row.Name : row.Value)) return;

        ApplyXmlTableEdit(() =>
        {
            if (name) return RenameXmlNode(row.Node, value);

            if (row.Node is XmlComment && (value.Contains("--", StringComparison.Ordinal) || value.EndsWith('-')) ||
                row.Node is XmlCDataSection && value.Contains("]]>", StringComparison.Ordinal) ||
                row.Node is XmlProcessingInstruction && value.Contains("?>", StringComparison.Ordinal))
                throw new ArgumentException(Localizer.Get("XmlNodeValueError", row.Kind.TrimStart()));

            row.Node.Value = XmlConvert.VerifyXmlChars(value);
            return row.Node;
        });
    }

    private static XmlNode RenameXmlNode(XmlNode node, string value)
    {
        var document = node.OwnerDocument!;
        if (node is XmlAttribute attr)
        {
            var owner = attr.OwnerElement!;
            var (prefix, name, ns) = XmlTableRow.ResolveName(owner, value, attribute: true);
            CheckXmlAttributeName(owner, name, ns, attr);
            var replacement = document.CreateAttribute(prefix, name, ns);
            replacement.Value = attr.Value;
            var previous = owner.Attributes.Cast<XmlAttribute>().TakeWhile(a => a != attr).LastOrDefault();
            owner.RemoveAttributeNode(attr);
            return previous == null ? owner.Attributes.Prepend(replacement) : owner.Attributes.InsertAfter(replacement, previous);
        }

        var element = (XmlElement)node;
        var (newPrefix, newName, newNamespace) = XmlTableRow.ResolveName(element, value, attribute: false);
        var newElement = document.CreateElement(newPrefix, newName, newNamespace);
        while (element.Attributes.Count > 0)
            newElement.Attributes.Append(element.Attributes.RemoveAt(0)!);
        while (element.FirstChild is { } child)
            newElement.AppendChild(child);
        element.ParentNode!.ReplaceChild(newElement, element);
        return newElement;
    }

    private static void CheckXmlAttributeName(XmlElement owner, string name, string ns, XmlAttribute? except = null)
    {
        if (owner.GetAttributeNode(name, ns) is { } existing && existing != except)
            throw new ArgumentException(Localizer.Get("XmlDuplicateAttributeError", existing.Name));
    }

    private void ApplyXmlTableEdit(Func<XmlNode?> change)
    {
        if (_xmlTableDocument == null || IsBusy) return;

        var before = RawEditorText;
        try
        {
            var selected = change();
            var after = XmlDocumentText.Serialize(_xmlTableDocument);
            XmlDocumentText.Validate(after, _xmlEncoding);
            RawEditorText = after;
            RefreshXmlRows(selected);
            if (before != after) UndoRedo.Push(new XmlTableEdit(this, before, after));
        }
        catch (Exception ex) when (ex is XmlException or ArgumentException or InvalidOperationException)
        {
            RestoreXmlTable(before);
            NotifyError(Localizer.Get("XmlTableEditError", ex.Message));
        }
    }

    private void RestoreXmlTable(string text)
    {
        _xmlTableDocument = XmlDocumentText.ParseTable(text);
        RawEditorText = text;
        RefreshXmlRows(_xmlTableDocument.DocumentElement);
    }

    private void RefreshXmlRows(XmlNode? selected)
    {
        var rows = XmlTableRow.Enumerate(_xmlTableDocument!).ToArray();
        XmlRows = rows;
        SelectedXmlRow = rows.FirstOrDefault(row => row.Node == selected) ?? rows.FirstOrDefault();
    }

    private sealed class XmlTableEdit(WorkspaceViewModel workspace, string before, string after) : IUndoableAction
    {
        public string Description => Localizer.Get("XmlTableEditDescription");
        public void Undo() => workspace.RestoreXmlTable(before);
        public void Redo() => workspace.RestoreXmlTable(after);
    }

    private async Task ReformatXmlAsync(bool indented)
    {
        if (!IsXmlEditorMode || IsBusy) return;
        var text = RawEditorText;
        try
        {
            var formatted = await Task.Run(() => XmlDocumentText.Format(text, indented));
            if (text != RawEditorText || !IsXmlEditorMode) return;
            if (formatted == null)
                NotifyWarning(Localizer.Get("XmlDtdTextOnly"));
            else
                RawEditorText = formatted;
            ClearEditorError();
        }
        catch (XmlException ex)
        {
            if (text == RawEditorText && IsXmlEditorMode) ShowXmlError(ex);
        }
        catch (InvalidOperationException ex)
        {
            NotifyError(Localizer.Get("XmlTableEditError", ex.Message));
        }
    }

    private void ClearEditorError()
    {
        EditorError = string.Empty;
        IsEditorErrorVisible = false;
        EditorErrorLine = -1;
    }

    private void ShowXmlError(XmlException ex)
    {
        EditorError = $"{Localizer.Get("InvalidXmlError")}: {ex.Message}";
        EditorErrorLine = ex.LineNumber - 1;
        IsEditorErrorVisible = true;
    }
}
