#if TOOLS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Provides a custom drawer in the inspector for parameter references.
/// </summary>
[Tool]
public partial class FmodEditorPropertyParameterReference : FmodEditorPropertyBase
{
    public enum ParameterPropertyMode
    {
        Name,
        Id
    }

    private readonly Button _copyIdBtn;
    private readonly Label _idLabel;
    private readonly Label _labelsLabel;
    private readonly Label _rangeLabel;
    private readonly Label _scopeLabel;

    private string _currentId = "";
    private string _currentName = "";
    private bool _isGlobal;
    private FmodParameterPickerPopup? _pickerPopup;

    public FmodEditorPropertyParameterReference() : this(ParameterPropertyMode.Name)
    {
    }

    public FmodEditorPropertyParameterReference(ParameterPropertyMode mode, bool globalOnly = false)
    {
        Mode = mode;
        GlobalOnly = globalOnly;

        MainButton.TooltipText = "Click to select FMOD parameter (Right-click for options)";
        MainButton.Icon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodParameterTrigger.svg");
        ArrowButton.TooltipText = "Click to select FMOD parameter (Right-click for options)";
        FoldoutButton.TooltipText = "Toggle parameter details (ID, Range, Labels)";
        ClearButton.TooltipText = "Clear parameter reference";

        // Row 1: ID and Copy button
        _idLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = "-", ClipText = true };
        _copyIdBtn = new Button
        {
            Flat = true,
            ThemeTypeVariation = "EditorInspectorFlatButton",
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "Copy Parameter ID to clipboard"
        };
        _copyIdBtn.Pressed += OnCopyIdButtonPressed;
        CreateDetailRow("ID: ", _idLabel, _copyIdBtn, 48f);

        // Row 2: Scope
        _scopeLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = "-" };
        CreateDetailRow("Scope: ", _scopeLabel, null, 48f);

        // Row 3: Range
        _rangeLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = "-" };
        CreateDetailRow("Range: ", _rangeLabel, null, 48f);

        // Row 4: Labels
        _labelsLabel = new Label
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Text = "-",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        CreateDetailRow("Labels: ", _labelsLabel, null, 48f);
    }

    public ParameterPropertyMode Mode { get; }

    public bool GlobalOnly { get; }

    protected override string DefaultLabelText => "Parameter";

    protected override bool HasValue => !string.IsNullOrEmpty(_currentName) || !string.IsNullOrEmpty(_currentId);

    protected override void UpdateThemeIcons()
    {
        base.UpdateThemeIcons();
        _copyIdBtn.Icon = GetThemeIcon("ActionCopy", "EditorIcons");
        UpdateUiState();
    }

    protected override void PopulateContextMenu(PopupMenu menu)
    {
        var hasParam = HasValue;

        menu.AddIconItem(GetThemeIcon("Search", "EditorIcons"), "Select", 0);
        if (ReadOnly) menu.SetItemDisabled(menu.GetItemIndex(0), true);

        menu.AddSeparator();

        menu.AddIconItem(GetThemeIcon("ActionCopy", "EditorIcons"), "Copy Name", 1);
        menu.SetItemDisabled(menu.GetItemIndex(1), string.IsNullOrEmpty(_currentName));

        menu.AddIconItem(GetThemeIcon("ActionCopy", "EditorIcons"), "Copy ID", 2);
        menu.SetItemDisabled(menu.GetItemIndex(2), string.IsNullOrEmpty(_currentId));

        menu.AddSeparator();

        menu.AddIconItem(GetThemeIcon(IsUnfolded ? "GuiTreeArrowDown" : "GuiTreeArrowRight", "EditorIcons"),
            IsUnfolded ? "Hide Details" : "Show Details", 3);
        menu.SetItemDisabled(menu.GetItemIndex(3), !hasParam);

        menu.AddSeparator();

        menu.AddIconItem(GetThemeIcon("Clear", "EditorIcons"), "Clear", 4);
        menu.SetItemDisabled(menu.GetItemIndex(4), !hasParam || ReadOnly);
    }

    protected override void OnContextMenuSelected(long id)
    {
        switch (id)
        {
            case 0:
                OpenPickerPopup();
                break;
            case 1:
                CopyToClipboard(_currentName, "Parameter Name to clipboard");
                break;
            case 2:
                CopyToClipboard(_currentId, "Parameter ID to clipboard");
                break;
            case 3:
                ToggleFoldout();
                break;
            case 4:
                ClearParameter();
                break;
        }
    }

    private void OnCopyIdButtonPressed()
    {
        CopyToClipboard(_currentId, "Parameter ID to clipboard");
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
            var val = obj.Get(prop).AsString();

            switch (Mode)
            {
                case ParameterPropertyMode.Id:
                {
                    _currentId = val;
                    _currentName = "";
                    _isGlobal = false;

                    if (!string.IsNullOrEmpty(_currentId))
                    {
                        var eventContext = ResolveEventContext();
                        var meta = FmodProjectService.ResolveParameter(_currentId, eventContext);
                        if (meta != null)
                        {
                            _currentName = meta.Value.Name;
                            _isGlobal = meta.Value.IsGlobal;
                        }
                    }

                    break;
                }
                case ParameterPropertyMode.Name:
                {
                    _currentName = val;
                    _currentId = "";
                    _isGlobal = false;

                    if (!string.IsNullOrEmpty(_currentName))
                    {
                        var eventContext = ResolveEventContext();
                        var meta = FmodProjectService.ResolveParameter(_currentName, eventContext);
                        if (meta != null)
                        {
                            _currentId = meta.Value.Id;
                            _isGlobal = meta.Value.IsGlobal;
                        }
                    }

                    break;
                }
                default:
                    throw new UnreachableException();
            }

            UpdateUiState();
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private void UpdateUiState()
    {
        var hasParam = HasValue;

        FoldoutButton.Visible = hasParam;
        ClearButton.Visible = hasParam && !ReadOnly;

        if (!hasParam)
        {
            MainButton.Text = "(None)";
            MainButton.Icon = null;
            MainButton.AddThemeColorOverride("font_color", GetThemeColor("font_placeholder_color", "Editor"));
            if (IsUnfolded) ToggleFoldout();
        }
        else
        {
            MainButton.Text = _currentName;
            MainButton.RemoveThemeColorOverride("font_color");

            try
            {
                var iconPath = _isGlobal
                    ? "res://addons/FmodGD/icons/FmodGlobalParameterTrigger.svg"
                    : "res://addons/FmodGD/icons/FmodParameterTrigger.svg";
                MainButton.Icon = GD.Load<Texture2D>(iconPath);
            }
            catch
            {
                // ignored
            }
        }

        MainButton.TooltipText = !hasParam
            ? "Click to select FMOD parameter (Right-click for options)"
            : $"{_currentName}\nID: {_currentId}\nScope: {(_isGlobal ? "Global" : "Event Local")}\nRight-click for options";
        ArrowButton.TooltipText = MainButton.TooltipText;

        if (IsUnfolded) RefreshMetadataDetails();
        QueueRedraw();
    }

    protected override void RefreshMetadataDetails()
    {
        _idLabel.Text = string.IsNullOrEmpty(_currentId) ? "-" : _currentId;
        _scopeLabel.Text = _isGlobal ? "Global Parameter" : "Event Local Parameter";

        if (string.IsNullOrEmpty(_currentName))
        {
            _rangeLabel.Text = "-";
            _labelsLabel.Text = "-";
            return;
        }

        var eventContext = ResolveEventContext();
        var meta = FmodProjectService.ResolveParameter(_currentName, eventContext);
        if (meta != null)
        {
            var p = meta.Value;
            _idLabel.Text = p.Id;
            _scopeLabel.Text = p.IsGlobal ? "Global Parameter" :
                !string.IsNullOrEmpty(p.EventPath) ? $"Event: {p.EventPath}" : "Event Local";
            _rangeLabel.Text = $"[{p.Minimum} .. {p.Maximum}] (Default: {p.DefaultValue}) • {p.TypeString}";

            if (p is { IsLabeled: true, Labels.Count: > 0 })
            {
                var labelList = new List<string>();
                for (var i = 0; i < p.Labels.Count; i++) labelList.Add($"{i}: {p.Labels[i]}");
                _labelsLabel.Text = string.Join(", ", labelList);
            }
            else
            {
                _labelsLabel.Text = "None (Continuous / Numeric)";
            }
        }
        else
        {
            _rangeLabel.Text = "Parameter not currently indexed";
            _labelsLabel.Text = "-";
        }
    }

    private string ResolveEventContext()
    {
        var obj = GetEditedObject();
        switch (obj)
        {
            case null:
                return "";
            case IFmodEventEmitter emitterNode:
                return emitterNode.Event?.Path ?? emitterNode.EventPath;
            case FmodParameterTrigger trigger:
            {
                var emitter = trigger.ResolveEmitter();
                if (emitter != null && !string.IsNullOrEmpty(emitter.EventPath))
                    return emitter.Event?.Path ?? emitter.EventPath;
                break;
            }
        }

        return "";
    }

    private bool IsGlobalOnlyContext()
    {
        var obj = GetEditedObject();
        if (obj is FmodGlobalParameterTrigger) return true;

        var prop = GetEditedProperty().ToString();
        return prop.Contains("Global", StringComparison.OrdinalIgnoreCase);
    }

    protected override void OpenPickerPopup()
    {
        if (_pickerPopup == null || !IsInstanceValid(_pickerPopup))
        {
            _pickerPopup = new FmodParameterPickerPopup();
            _pickerPopup.ParameterSelected += (name, id, isGlobal) => ApplyParameter(name, id, isGlobal);
            AddChild(_pickerPopup);
        }

        var globalPos = PickerBox.GetScreenPosition();
        globalPos.Y += PickerBox.Size.Y + 4;

        var eventContext = ResolveEventContext();
        var globalOnly = GlobalOnly || IsGlobalOnlyContext();

        _pickerPopup.ShowPicker(globalPos, _currentName, eventContext, globalOnly);
    }

    internal void ApplyParameter(string name, string id, bool isGlobal, GodotObject? targetObj = null,
        string? targetProp = null)
    {
        _currentName = name;
        _currentId = id;
        _isGlobal = isGlobal;

        var obj = targetObj ?? GetEditedObject();
        if (obj == null) return;

        var prop = targetProp ?? GetEditedProperty();

        var isClear = string.IsNullOrEmpty(name) && string.IsNullOrEmpty(id);

        switch (Mode)
        {
            case ParameterPropertyMode.Id:
            {
                var targetId = id;
                if (string.IsNullOrEmpty(targetId) && !string.IsNullOrEmpty(name))
                {
                    var meta = FmodProjectService.ResolveParameter(name, ResolveEventContext());
                    if (meta != null) targetId = meta.Value.Id;
                }

                _currentId = targetId;
                EmitChanged(prop, isClear ? "" : targetId);
                break;
            }
            case ParameterPropertyMode.Name:
            {
                var targetName = name;
                if (string.IsNullOrEmpty(targetName) && !string.IsNullOrEmpty(id))
                {
                    var meta = FmodProjectService.ResolveParameter(id, ResolveEventContext());
                    if (meta != null) targetName = meta.Value.Name;
                }

                _currentName = targetName;
                EmitChanged(prop, isClear ? "" : targetName);
                break;
            }
            default:
                throw new UnreachableException();
        }

        UpdateUiState();
    }

    protected override void ClearReference()
    {
        ClearParameter();
    }

    private void ClearParameter()
    {
        ApplyParameter("", "", false);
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
            if (dict.TryGetValue("type", out var t) && t.AsString() == "fmod_parameter") canDrop = true;
        }

        SetDropping(canDrop);
        return canDrop;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        SetDropping(false);

        var dict = data.AsGodotDictionary();
        var name = dict.TryGetValue("name", out var n) ? n.AsString() : "";
        var id = dict.TryGetValue("id", out var i) ? i.AsString() : "";
        var isGlobal = dict.TryGetValue("is_global", out var g) && g.AsBool();

        ApplyParameter(name, id, isGlobal);
    }

    #endregion
}
#endif
