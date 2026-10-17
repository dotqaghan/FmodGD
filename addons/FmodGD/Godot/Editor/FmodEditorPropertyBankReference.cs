#if TOOLS
using System;
using System.Collections.Generic;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Provides a custom drawer in the inspector for singular bank references.
/// </summary>
[Tool]
public partial class FmodEditorPropertyBankReference : FmodEditorPropertyBase
{
    private readonly Button _copyGuidBtn;
    private readonly Button _copyPathBtn;
    private readonly Label _guidLabel;
    private readonly Label _metaLabel;
    private readonly Label _pathLabel;

    private string _currentGuid = "";
    private string _currentPath = "";
    private FmodBankPickerPopup? _pickerPopup;

    public FmodEditorPropertyBankReference()
    {
        ClearButton.TooltipText = "Clear bank reference";

        // Row 1 - Path
        _pathLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = "-", ClipText = true };
        _copyPathBtn = new Button
        {
            Flat = true,
            ThemeTypeVariation = "EditorInspectorFlatButton",
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "Copy Path"
        };
        _copyPathBtn.Pressed += OnCopyPathButtonPressed;
        CreateDetailRow("Path: ", _pathLabel, _copyPathBtn);

        // Row 2 - GUID
        _guidLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = "-", ClipText = true };
        _copyGuidBtn = new Button
        {
            Flat = true,
            ThemeTypeVariation = "EditorInspectorFlatButton",
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "Copy GUID"
        };
        _copyGuidBtn.Pressed += OnCopyGuidButtonPressed;
        CreateDetailRow("GUID: ", _guidLabel, _copyGuidBtn);

        // Row 3 - Other
        _metaLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = "-", ClipText = true };
        CreateDetailRow("Info: ", _metaLabel);
    }

    protected override string DefaultLabelText => "Bank";

    protected override bool HasValue => !string.IsNullOrEmpty(_currentPath) || !string.IsNullOrEmpty(_currentGuid);

    protected override void UpdateThemeIcons()
    {
        base.UpdateThemeIcons();
        _copyPathBtn.Icon = GetThemeIcon("ActionCopy", "EditorIcons");
        _copyGuidBtn.Icon = GetThemeIcon("ActionCopy", "EditorIcons");
        UpdateUiState();
    }

    protected override void PopulateContextMenu(PopupMenu menu)
    {
        var hasBank = HasValue;

        menu.AddIconItem(GetThemeIcon("Search", "EditorIcons"), "Select...", 0);
        if (ReadOnly) menu.SetItemDisabled(menu.GetItemIndex(0), true);

        menu.AddSeparator();

        menu.AddIconItem(GetThemeIcon("ActionCopy", "EditorIcons"), "Copy Path", 1);
        menu.SetItemDisabled(menu.GetItemIndex(1), !hasBank);

        menu.AddIconItem(GetThemeIcon("ActionCopy", "EditorIcons"), "Copy GUID", 2);
        menu.SetItemDisabled(menu.GetItemIndex(2), string.IsNullOrEmpty(_currentGuid));

        menu.AddSeparator();

        menu.AddIconItem(GetThemeIcon(IsUnfolded ? "GuiTreeArrowDown" : "GuiTreeArrowRight", "EditorIcons"),
            IsUnfolded ? "Hide Details" : "Show Details", 3);
        menu.SetItemDisabled(menu.GetItemIndex(3), !hasBank);

        menu.AddSeparator();

        menu.AddIconItem(GetThemeIcon("Clear", "EditorIcons"), "Clear", 4);
        menu.SetItemDisabled(menu.GetItemIndex(4), !hasBank || ReadOnly);
    }

    protected override void OnContextMenuSelected(long id)
    {
        switch (id)
        {
            case 0:
                OpenPickerPopup();
                break;
            case 1:
                CopyToClipboard(_currentPath, "Path");
                break;
            case 2:
                CopyToClipboard(_currentGuid, "GUID");
                break;
            case 3:
                ToggleFoldout();
                break;
            case 4:
                ClearBank();
                break;
        }
    }

    private void OnCopyPathButtonPressed()
    {
        CopyToClipboard(_currentPath, "Path");
    }

    private void OnCopyGuidButtonPressed()
    {
        CopyToClipboard(_currentGuid, "GUID");
    }

    public override void _UpdateProperty()
    {
        if (IsUpdating) return;
        IsUpdating = true;

        try
        {
            var obj = GetEditedObject();
            if (obj == null) return;

            var prop = GetEditedProperty();

            _currentPath = obj.Get(prop).AsString();
            var (p, g) = FmodProjectService.ResolveBank(_currentPath);
            if (!string.IsNullOrEmpty(p)) _currentPath = p;
            _currentGuid = g;

            UpdateUiState();
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private void UpdateUiState()
    {
        var cleanName = FmodProjectService.CleanBankName(_currentPath);
        if (string.IsNullOrEmpty(cleanName)) cleanName = !string.IsNullOrEmpty(_currentGuid) ? _currentGuid : "(None)";

        var hasBank = HasValue;

        MainButton.Text = cleanName;
        if (!hasBank)
        {
            MainButton.Icon = null;
            MainButton.AddThemeColorOverride("font_color", GetThemeColor("font_placeholder_color", "Editor"));
            FoldoutButton.Visible = false;
            ClearButton.Visible = false;
            if (IsUnfolded) ToggleFoldout();
        }
        else
        {
            MainButton.Icon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodBank.svg");
            MainButton.RemoveThemeColorOverride("font_color");
            FoldoutButton.Visible = true;
            ClearButton.Visible = !ReadOnly;
        }

        MainButton.TooltipText = string.IsNullOrEmpty(_currentPath)
            ? "Click to select FMOD bank (Right-click for options)"
            : $"{_currentPath}\nGUID: {_currentGuid}\nRight-click for options";
        ArrowButton.TooltipText = MainButton.TooltipText;

        if (IsUnfolded) RefreshMetadataDetails();
        QueueRedraw();
    }

    protected override void RefreshMetadataDetails()
    {
        _pathLabel.Text = string.IsNullOrEmpty(_currentPath) ? "-" : _currentPath;
        _guidLabel.Text = string.IsNullOrEmpty(_currentGuid) ? "-" : _currentGuid;

        _copyPathBtn.Visible = !string.IsNullOrEmpty(_currentPath);
        _copyGuidBtn.Visible = !string.IsNullOrEmpty(_currentGuid);

        if (string.IsNullOrEmpty(_currentPath) && string.IsNullOrEmpty(_currentGuid))
        {
            _metaLabel.Text = "-";
            return;
        }

        var banks = FmodProjectService.GetAllBanks();
        var cleanName = FmodProjectService.CleanBankName(_currentPath);

        foreach (var b in banks)
        {
            if (!IsMatch(b)) continue;
            var parts = new List<string>();
            if (b.EventCount > 0) parts.Add($"{b.EventCount} events");
            if (b.FileSizeBytes > 0) parts.Add(FormatSize(b.FileSizeBytes));
            if (!string.IsNullOrEmpty(b.FilePath)) parts.Add(b.FilePath);

            _metaLabel.Text = parts.Count > 0 ? string.Join(" - ", parts) : "Loaded";
            return;
        }

        _metaLabel.Text = "Bank not currently indexed";
        return;

        bool IsMatch(FmodBankInfo b)
        {
            return string.Equals(b.Name, cleanName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(b.Path, _currentPath, StringComparison.OrdinalIgnoreCase) ||
                   (!string.IsNullOrEmpty(_currentGuid) &&
                    string.Equals(b.Guid, _currentGuid, StringComparison.OrdinalIgnoreCase));
        }
    }

    protected override void OpenPickerPopup()
    {
        if (_pickerPopup == null || !IsInstanceValid(_pickerPopup))
        {
            _pickerPopup = new FmodBankPickerPopup();
            _pickerPopup.BankSelected += (path, guid, name) => ApplyBank(path, guid, name);
            AddChild(_pickerPopup);
        }

        var globalPos = PickerBox.GetScreenPosition();
        globalPos.Y += PickerBox.Size.Y + 4;
        _pickerPopup.ShowPicker(globalPos, _currentPath);
    }

    internal void ApplyBank(string path, string guid, string name, GodotObject? targetObj = null,
        string? targetProp = null)
    {
        _currentPath = path;
        _currentGuid = guid;

        var obj = targetObj ?? GetEditedObject();
        if (obj == null) return;

        var prop = targetProp ?? GetEditedProperty();

        EmitChanged(prop, path);
        UpdateUiState();
    }

    protected override void ClearReference()
    {
        ClearBank();
    }

    private void ClearBank()
    {
        ApplyBank("", "", "");
    }

    private static string FormatSize(long bytes)
    {
        return bytes switch
        {
            < 1024 => $"{bytes} B",
            < 1024 * 1024 => $"{bytes / 1024.0:F1} KiB",
            _ => $"{bytes / (1024.0 * 1024.0):F2} MiB"
        };
    }

    #region Drag and Drop Handling

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        if (ReadOnly)
        {
            SetDropping(false);
            return false;
        }

        var canDrop = false;
        if (data.VariantType == Variant.Type.Dictionary)
        {
            var dict = data.AsGodotDictionary();
            if (dict.TryGetValue("type", out var t) && t.AsString() == "fmod_bank")
                canDrop = true;
            else if (dict.TryGetValue("type", out var typeVal) && typeVal.AsString() == "files")
                if (dict.TryGetValue("files", out var filesVal) && filesVal.AsStringArray() is { Length: > 0 } files)
                    canDrop = files[0].EndsWith(".bank", StringComparison.OrdinalIgnoreCase) &&
                              !files[0].Contains(".strings", StringComparison.OrdinalIgnoreCase);
        }

        SetDropping(canDrop);
        return canDrop;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        SetDropping(false);

        var dict = data.AsGodotDictionary();
        if (dict.TryGetValue("type", out var t) && t.AsString() == "fmod_bank")
        {
            var path = dict.TryGetValue("path", out var p) ? p.AsString() : "";
            var guid = dict.TryGetValue("guid", out var g) ? g.AsString() : "";
            var name = dict.TryGetValue("name", out var n) ? n.AsString() : "";
            ApplyBank(path, guid, name);
        }
        else if (dict.TryGetValue("type", out var typeVal) && typeVal.AsString() == "files")
        {
            if (!dict.TryGetValue("files", out var filesVal) || filesVal.AsStringArray() is not { Length: > 0 } files) return;
            var filePath = files[0];
            var (resPath, resGuid) = FmodProjectService.ResolveBank(filePath);
            var cleanName = FmodProjectService.CleanBankName(filePath);
            ApplyBank(resPath, resGuid, cleanName);
        }
    }

    #endregion
}
#endif
