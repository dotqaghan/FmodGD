#if TOOLS
using System;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Provides a custom drawer in the inspector for event references.
/// </summary>
[Tool]
public partial class FmodEditorPropertyEventReference : FmodEditorPropertyBase
{
    public enum EventPropertyMode
    {
        Resource,
        Path,
        Id
    }

    private readonly Label _bankLabel;
    private readonly Button _copyGuidBtn;
    private readonly Label _guidLabel;
    private readonly Button _playBtn;
    private readonly Label _propsLabel;

    private string _currentGuid = "";
    private string _currentPath = "";
    private FmodEventPickerPopup? _pickerPopup;
    private FmodEventInstance? _previewInstance;

    // Basic constructor required by Godot
    public FmodEditorPropertyEventReference() : this(EventPropertyMode.Resource)
    {
    }

    public FmodEditorPropertyEventReference(EventPropertyMode mode)
    {
        Mode = mode;

        MainButton.TooltipText = "Click to select event";
        ArrowButton.TooltipText = "Click to select event";
        FoldoutButton.TooltipText = "Toggle details";
        ClearButton.TooltipText = "Clear event reference";

        // Play button in header (inserted before foldout button)
        _playBtn = new Button
        {
            Flat = true,
            ThemeTypeVariation = "EditorInspectorFlatButton",
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "Audition / Stop preview sound"
        };
        _playBtn.Pressed += TogglePreview;
        HeaderBox.AddChild(_playBtn);
        HeaderBox.MoveChild(_playBtn, 1);
        AddFocusable(_playBtn);

        // Row 1: GUID and Copy button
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

        // Row 2: Bank Info
        _bankLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = "-" };
        CreateDetailRow("Bank: ", _bankLabel);

        // Row 3: Event Properties
        _propsLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = "-" };
        CreateDetailRow("Type: ", _propsLabel);
    }

    public EventPropertyMode Mode { get; }

    protected override string DefaultLabelText => "Event";

    protected override bool HasValue => !string.IsNullOrEmpty(_currentPath) || !string.IsNullOrEmpty(_currentGuid);

    public override void _SetReadOnly(bool readOnly)
    {
        base._SetReadOnly(readOnly);
        _playBtn.Disabled = readOnly;
    }

    protected override void UpdateThemeIcons()
    {
        base.UpdateThemeIcons();
        UpdatePlayButtonIcon();
        _copyGuidBtn.Icon = GetThemeIcon("ActionCopy", "EditorIcons");
        UpdateUiState();
    }

    private void UpdatePlayButtonIcon()
    {
        _playBtn.Icon = GetThemeIcon(_previewInstance != null ? "Stop" : "MainPlay", "EditorIcons");
    }

    protected override void PopulateContextMenu(PopupMenu menu)
    {
        var hasEvent = HasValue;

        menu.AddIconItem(GetThemeIcon("Search", "EditorIcons"), "Select...", 0);
        if (ReadOnly) menu.SetItemDisabled(menu.GetItemIndex(0), true);

        menu.AddIconItem(GetThemeIcon(_previewInstance != null ? "Stop" : "MainPlay", "EditorIcons"),
            _previewInstance != null ? "Stop Preview" : "Play Preview", 1);
        menu.SetItemDisabled(menu.GetItemIndex(1), !hasEvent);

        menu.AddSeparator();

        menu.AddIconItem(GetThemeIcon("ActionCopy", "EditorIcons"), "Copy Path", 2);
        menu.SetItemDisabled(menu.GetItemIndex(2), string.IsNullOrEmpty(_currentPath));

        menu.AddIconItem(GetThemeIcon("ActionCopy", "EditorIcons"), "Copy GUID", 3);
        menu.SetItemDisabled(menu.GetItemIndex(3), string.IsNullOrEmpty(_currentGuid));

        menu.AddSeparator();

        menu.AddIconItem(GetThemeIcon(IsUnfolded ? "GuiTreeArrowDown" : "GuiTreeArrowRight", "EditorIcons"),
            IsUnfolded ? "Hide Details" : "Show Details", 4);
        menu.SetItemDisabled(menu.GetItemIndex(4), !hasEvent);

        menu.AddSeparator();

        menu.AddIconItem(GetThemeIcon("Clear", "EditorIcons"), "Clear", 5);
        menu.SetItemDisabled(menu.GetItemIndex(5), !hasEvent || ReadOnly);
    }

    protected override void OnContextMenuSelected(long id)
    {
        switch (id)
        {
            case 0:
                OpenPickerPopup();
                break;
            case 1:
                TogglePreview();
                break;
            case 2:
                CopyToClipboard(_currentPath, "Event Path to clipboard");
                break;
            case 3:
                CopyToClipboard(_currentGuid, "Event GUID to clipboard");
                break;
            case 4:
                ToggleFoldout();
                break;
            case 5:
                ClearEvent();
                break;
        }
    }

    private void OnCopyGuidButtonPressed()
    {
        CopyToClipboard(_currentGuid, "GUID to clipboard");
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

            switch (Mode)
            {
                case EventPropertyMode.Id:
                {
                    var val = obj.Get(prop).AsString();
                    _currentGuid = val;
                    _currentPath = "";

                    if (!string.IsNullOrEmpty(_currentGuid))
                        TryResolvePathFromGuid(ref _currentPath, _currentGuid, resolved =>
                        {
                            _currentPath = resolved;
                            UpdateUiState();
                        });
                    break;
                }
                case EventPropertyMode.Path:
                {
                    var val = obj.Get(prop).AsString();
                    _currentPath = val;
                    _currentGuid = "";

                    if (!string.IsNullOrEmpty(_currentPath))
                        TryResolveGuidFromPath(_currentPath, resolved => { _currentGuid = resolved; });
                    break;
                }
                case EventPropertyMode.Resource:
                {
                    if (obj.Get(prop).Obj is FmodEventReference res)
                    {
                        _currentPath = res.Path;
                        _currentGuid = res.Guid;
                        AutoHealResource(res, obj);
                    }
                    else if (obj is IFmodEventEmitter emitter)
                    {
                        if (emitter.Event != null)
                        {
                            _currentPath = emitter.Event.Path;
                            _currentGuid = emitter.Event.Guid;
                            AutoHealResource(emitter.Event, obj);
                        }
                        else
                        {
                            _currentPath = emitter.EventPath;
                            _currentGuid = emitter.EventGuid;
                        }
                    }
                    else
                    {
                        var val = obj.Get(prop).AsString();
                        if (val.StartsWith('{') && val.EndsWith('}'))
                        {
                            _currentGuid = val;
                            _currentPath = "";
                            TryResolvePathFromGuid(ref _currentPath, _currentGuid, resolved =>
                            {
                                _currentPath = resolved;
                                UpdateUiState();
                            });
                        }
                        else
                        {
                            _currentPath = val;
                            _currentGuid = "";
                            if (!string.IsNullOrEmpty(_currentPath))
                                TryResolveGuidFromPath(_currentPath, resolved => { _currentGuid = resolved; });
                        }
                    }

                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException();
            }

            UpdateUiState();
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private static void TryResolveGuidFromPath(string path, Action<string> onResolved)
    {
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized || string.IsNullOrEmpty(path))
            return;

        var res = FmodServer.Cache.GetEventDescription(new FmodEventReference(path), out var desc);
        if (res != Fmod.Result.Ok || desc == null) return;

        try
        {
            var guidStr = desc.Id.ToFormattedString();
            if (!string.IsNullOrEmpty(guidStr)) onResolved(guidStr);
        }
        catch (FmodException)
        {
            // Native handle was invalid or destroyed
        }
    }

    private static void TryResolvePathFromGuid(ref string currentPath, string guidStr, Action<string> onResolved)
    {
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return;

        if (!Fmod.Guid.TryParse(guidStr, out var guid)) return;

        string? resolved = null;
        try
        {
            resolved = FmodServer.Instance.FmodStudioSystem.LookUpPath(guid);
        }
        catch (FmodException)
        {
            var res = FmodServer.Cache.GetEventDescription(new FmodEventReference("", guidStr), out var desc);
            if (res == Fmod.Result.Ok && desc != null)
                try
                {
                    resolved = desc.Path;
                }
                catch (FmodException)
                {
                    // Path string not indexed in strings bank
                }
        }

        if (string.IsNullOrEmpty(resolved)) return;

        currentPath = resolved;
        onResolved(resolved);
    }

    private void UpdateUiState()
    {
        var hasPath = !string.IsNullOrEmpty(_currentPath);
        var hasGuid = !string.IsNullOrEmpty(_currentGuid);
        var hasEvent = hasPath || hasGuid;

        if (hasPath)
        {
            MainButton.Text = _currentPath;
            MainButton.RemoveThemeColorOverride("font_color");
        }
        else if (hasGuid)
        {
            MainButton.Text = $"Event: {_currentGuid}";
            MainButton.AddThemeColorOverride("font_color", GetThemeColor("warning_color", "Editor"));
        }
        else
        {
            MainButton.Text = "(None)";
            MainButton.AddThemeColorOverride("font_color", GetThemeColor("font_placeholder_color", "Editor"));
        }

        _playBtn.Visible = hasEvent;
        FoldoutButton.Visible = hasEvent;
        ClearButton.Visible = hasEvent && !ReadOnly;

        if (!hasEvent)
        {
            MainButton.Icon = null;
            if (IsUnfolded) ToggleFoldout();
        }
        else
        {
            MainButton.Icon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodEvent.svg");
        }

        MainButton.TooltipText = string.IsNullOrEmpty(_currentPath)
            ? "Click to select FMOD event (Right-click for options)"
            : $"{_currentPath}\nGUID: {_currentGuid}\nRight-click for options";
        ArrowButton.TooltipText = MainButton.TooltipText;

        if (IsUnfolded) RefreshMetadataDetails();
        QueueRedraw();
    }

    private void AutoHealResource(FmodEventReference res, GodotObject obj)
    {
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return;

        if (string.IsNullOrEmpty(_currentPath) && string.IsNullOrEmpty(_currentGuid))
            return;

        var tempRef = new FmodEventReference(_currentPath, _currentGuid);
        var result = FmodServer.Cache.GetEventDescription(tempRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null) return;

        string realPath;
        string realGuid;
        try
        {
            realPath = desc.Path;
            realGuid = desc.Id.ToFormattedString();
        }
        catch (FmodException)
        {
            return;
        }

        var pathDrift = !string.IsNullOrEmpty(realPath) &&
                        !string.Equals(_currentPath, realPath, StringComparison.OrdinalIgnoreCase);
        var guidDrift = !string.IsNullOrEmpty(realGuid) &&
                        !string.Equals(_currentGuid, realGuid, StringComparison.OrdinalIgnoreCase);

        if (!pathDrift && !guidDrift) return;

        var oldPath = _currentPath;

        res.Path = realPath;
        res.Guid = realGuid;
        _currentPath = realPath;
        _currentGuid = realGuid;

        res.EmitChanged();

        if (obj is IFmodEventEmitter emitter)
        {
            emitter.EventPath = realPath;
            emitter.EventGuid = realGuid;
        }

        FmodDiagnostics.Log(
            $"Auto-healed event reference: '{(pathDrift ? $"{oldPath} -> {realPath}" : realPath)}' ({realGuid})");
    }

    protected override void RefreshMetadataDetails()
    {
        _guidLabel.Text = string.IsNullOrEmpty(_currentGuid) ? "(No GUID)" : _currentGuid;
        _bankLabel.Text = "-";
        _propsLabel.Text = "-";

        if (string.IsNullOrEmpty(_currentPath) && string.IsNullOrEmpty(_currentGuid)) return;

        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
        {
            _propsLabel.Text = "FMOD Server offline";
            return;
        }

        var eventRef = new FmodEventReference(_currentPath, _currentGuid);
        var result = FmodServer.Cache.GetEventDescription(eventRef, out var desc);

        if (result == Fmod.Result.Ok && desc != null)
            try
            {
                var realPath = desc.Path;
                var realGuid = desc.Id.ToFormattedString();

                _guidLabel.Text = realGuid;

                var bankName = FmodProjectService.GetBankNameForEvent(realPath);
                if (string.IsNullOrEmpty(bankName))
                    bankName = FmodProjectService.GetBankNameForEvent(realGuid);
                _bankLabel.Text = !string.IsNullOrEmpty(bankName) ? bankName : "-";

                var is3D = desc.Is3D ? "3D" : "2D";
                var isOneShot = desc.IsOneShot ? "One-shot" : "Continuous";
                var isStream = desc.IsStream ? "Stream" : "In-Memory";
                _propsLabel.Text = $"{is3D} • {isOneShot} • {isStream}";
            }
            catch (FmodException ex)
            {
                _propsLabel.Text = $"Metadata unavailable ({ex.Result})";
            }
        else
            _propsLabel.Text = "Event not found in loaded banks";
    }

    protected override void OpenPickerPopup()
    {
        if (_pickerPopup == null || !IsInstanceValid(_pickerPopup))
        {
            _pickerPopup = new FmodEventPickerPopup();
            _pickerPopup.EventSelected += (path, guid) => ApplyEvent(path, guid);
            AddChild(_pickerPopup);
        }

        var globalPos = PickerBox.GetScreenPosition();
        globalPos.Y += PickerBox.Size.Y + 4;
        _pickerPopup.ShowPicker(globalPos, _currentPath);
    }

    internal void ApplyEvent(string path, string guid, GodotObject? targetObj = null, string? targetProp = null)
    {
        StopPreview();

        _currentPath = path;
        _currentGuid = guid;

        var obj = targetObj ?? GetEditedObject();
        if (obj == null) return;

        var prop = targetProp ?? GetEditedProperty();

        var isClear = string.IsNullOrEmpty(path) && string.IsNullOrEmpty(guid);

        switch (Mode)
        {
            case EventPropertyMode.Id:
            {
                var targetGuid = guid;
                if (string.IsNullOrEmpty(targetGuid) && !string.IsNullOrEmpty(path))
                    TryResolveGuidFromPath(path, resolved => targetGuid = resolved);
                _currentGuid = targetGuid;
                EmitChanged(prop, isClear ? "" : targetGuid);
                break;
            }
            case EventPropertyMode.Path:
            {
                var targetPath = path;
                if (string.IsNullOrEmpty(targetPath) && !string.IsNullOrEmpty(guid))
                    TryResolvePathFromGuid(ref targetPath, guid, resolved => targetPath = resolved);
                _currentPath = targetPath;
                EmitChanged(prop, isClear ? "" : targetPath);
                break;
            }
            case EventPropertyMode.Resource:
            {
                var res = isClear ? null : new FmodEventReference(path, guid);
                EmitChanged(prop, res != null ? Variant.From(res) : default);
                if (obj is IFmodEventEmitter emitter && prop == "Event") emitter.Event = res;

                break;
            }
            default:
                throw new ArgumentOutOfRangeException();
        }

        UpdateUiState();
    }

    protected override void ClearReference()
    {
        ClearEvent();
    }

    private void ClearEvent()
    {
        ApplyEvent("", "");
    }

    private void TogglePreview()
    {
        if (_previewInstance != null)
        {
            StopPreview();
            return;
        }

        if (string.IsNullOrEmpty(_currentPath) && string.IsNullOrEmpty(_currentGuid)) return;

        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
        {
            FmodDiagnostics.LogError("Preview: Server not initialized.");
            return;
        }

        try
        {
            var eventRef = new FmodEventReference(_currentPath, _currentGuid);
            var result = FmodServer.Cache.GetEventDescription(eventRef, out var desc);
            if (result != Fmod.Result.Ok || desc == null)
            {
                FmodDiagnostics.LogError($"Preview: Event not found ({Fmod.ErrorString(result)})");
                return;
            }

            _previewInstance = desc.CreateInstance();
            _previewInstance.Start();
            UpdatePlayButtonIcon();
        }
        catch (FmodException ex)
        {
            FmodDiagnostics.LogError($"Preview: Failed. {ex.Message}");
            StopPreview();
        }
    }

    private void StopPreview()
    {
        if (_previewInstance != null)
            try
            {
                if (_previewInstance.IsValid && !_previewInstance.IsDisposed)
                    _previewInstance.Stop(Fmod.Studio.StopMode.Immediate);
            }
            catch (FmodException)
            {
            }
            finally
            {
                _previewInstance.Dispose();
                _previewInstance = null;
            }

        UpdatePlayButtonIcon();
    }

    public override void _Process(double delta)
    {
        if (_previewInstance == null) return;

        if (!_previewInstance.IsValid || _previewInstance.IsDisposed)
        {
            StopPreview();
            return;
        }

        try
        {
            var state = _previewInstance.PlaybackState;
            if (state == Fmod.Studio.PlaybackState.Stopped) StopPreview();
        }
        catch (FmodException)
        {
            StopPreview();
        }
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        StopPreview();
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
            if (dict.ContainsKey("type") && dict["type"].AsString() == "fmod_event") canDrop = true;
        }

        SetDropping(canDrop);
        return canDrop;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        SetDropping(false);

        var dict = data.AsGodotDictionary();
        var path = dict.ContainsKey("path") ? dict["path"].AsString() : "";
        var guid = dict.ContainsKey("guid") ? dict["guid"].AsString() : "";

        ApplyEvent(path, guid);
    }

    #endregion
}
#endif