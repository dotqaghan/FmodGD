#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Godot.Collections;
using static System.StringComparison;
using Array = Godot.Collections.Array;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Provides a custom drawer in the inspector for a bank list.
/// </summary>
[Tool]
public partial class FmodEditorPropertyBankList : EditorProperty
{
    private readonly HBoxContainer _actionsBox;
    private readonly Button _addBtn;
    private readonly List<string> _bankGuids = [];
    private readonly Texture2D? _bankIcon;
    private readonly List<string> _bankPaths = [];
    private readonly PanelContainer _bottomContainer;
    private readonly Button _clearAllBtn;
    private readonly VBoxContainer _contentBox;
    private readonly Label _emptyLabel;
    private readonly Button _headerBtn;
    private readonly VBoxContainer _rowsBox;
    private readonly HBoxContainer _warningBanner;
    private readonly TextureRect _warningBannerIcon;
    private readonly Label _warningBannerLabel;

    private PopupMenu? _contextMenu;
    private int _contextMenuTargetIndex = -1;
    private bool _isDropping;
    private bool _isFolded;
    private bool _isUpdating;
    private FmodBankPickerPopup? _pickerPopup;
    private int _pickingTargetIndex = -1;

    private Button? _reorderButton;
    private int _reorderFromIndex = -1;
    private float _reorderMouseYDelta;
    private Control? _reorderRowContainer;
    private int _reorderToIndex = -1;

    public FmodEditorPropertyBankList()
    {
        if (ResourceLoader.Exists("res://addons/FmodGD/icons/FmodBank.svg"))
            _bankIcon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodBank.svg");

        var scale = EditorScale;

        // Header
        _headerBtn = new Button
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            Alignment = HorizontalAlignment.Left,
            ThemeTypeVariation = "EditorInspectorButton",
            ToggleMode = true,
            FocusMode = FocusModeEnum.All,
            TooltipText = "Toggle bank list foldout"
        };
        _headerBtn.Pressed += OnHeaderBtnPressed;
        AddChild(_headerBtn);
        AddFocusable(_headerBtn);

        // The foldout container with the bank list
        _bottomContainer = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _contentBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = "EditorPropertyContainer"
        };
        _contentBox.AddThemeConstantOverride("separation", (int)(4 * scale));

        _emptyLabel = new Label
        {
            Text = "(None assigned)", HorizontalAlignment = HorizontalAlignment.Center, Visible = false
        };

        // Warning banner shown when some banks are invalid
        _warningBanner = new HBoxContainer { Visible = false };
        _warningBannerIcon = new TextureRect
        {
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(16 * scale, 16 * scale)
        };
        _warningBannerLabel = new Label
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _warningBanner.AddChild(_warningBannerIcon);
        _warningBanner.AddChild(_warningBannerLabel);

        // Bank rows container
        _rowsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rowsBox.AddThemeConstantOverride("separation", (int)(3 * scale));

        // Add and clear action buttons at the bottom (centered InspectorActionButton style)
        _actionsBox = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter, Alignment = BoxContainer.AlignmentMode.Center
        };
        _actionsBox.AddThemeConstantOverride("separation", (int)(6 * scale));

        _addBtn = new Button
        {
            Text = "Add Element",
            ThemeTypeVariation = "InspectorActionButton",
            FocusMode = FocusModeEnum.All,
            TooltipText = "Open the bank picker to add a new bank to the list"
        };
        _addBtn.Pressed += OpenPickerPopup;

        _clearAllBtn = new Button
        {
            Text = "Clear All",
            ThemeTypeVariation = "InspectorActionButton",
            FocusMode = FocusModeEnum.All,
            TooltipText = "Remove all banks from the list"
        };
        _clearAllBtn.Pressed += OnClearAllPressed;

        _actionsBox.AddChild(_addBtn);
        _actionsBox.AddChild(_clearAllBtn);

        _contentBox.AddChild(_emptyLabel);
        _contentBox.AddChild(_warningBanner);
        _contentBox.AddChild(_rowsBox);
        _contentBox.AddChild(_actionsBox);
        _bottomContainer.AddChild(_contentBox);

        AddChild(_bottomContainer);

        AddFocusable(_addBtn);
        AddFocusable(_clearAllBtn);

        UpdateHeaderButton();
    }

    private static float EditorScale =>
        Engine.IsEditorHint() ? EditorInterface.Singleton?.GetEditorScale() ?? 1.0f : 1.0f;

    public override void _SetReadOnly(bool readOnly)
    {
        base._SetReadOnly(readOnly);
        if (readOnly && _reorderFromIndex >= 0) CancelReorder();
        _addBtn.Disabled = readOnly;
        _clearAllBtn.Disabled = readOnly;
        RebuildRows();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged)
        {
            UpdateThemeIcons();
        }
        else if (what == NotificationDragEnd)
        {
            if (!_isDropping) return;
            _isDropping = false;
            QueueRedraw();
        }
        else if (what == NotificationWMWindowFocusOut || what == NotificationApplicationFocusOut)
        {
            if (_reorderFromIndex >= 0) CancelReorder();
        }
    }

    public override void _Draw()
    {
        var scale = EditorScale;

        // When unfolded, draw the blue sub-inspector property header background and white label
        if (!_isFolded && _bottomContainer.Visible)
        {
            var headerHeight = _bottomContainer.Position.Y;
            if (headerHeight <= 0) headerHeight = _headerBtn.Size.Y > 0 ? _headerBtn.Size.Y : 24 * scale;

            var headerRect = new Rect2(0, 0, Size.X, headerHeight);

            DrawStyleBox(GetThemeStylebox("sub_inspector_property_bg1", "EditorStyles"), headerRect);

            // Redraw the property label in white on top of the blue header
            var labelText = Label;
            if (string.IsNullOrEmpty(labelText)) labelText = GetLabel();
            if (string.IsNullOrEmpty(labelText)) labelText = "Banks";

            var font = GetThemeFont("font", "Tree");
            var fontSize = GetThemeFontSize("font_size", "Tree");
            var fontOffset = GetThemeConstant("font_offset", "EditorProperty");

            var vOffset = (int)MathF.Round((headerHeight - font.GetHeight(fontSize)) / 2.0f);
            var baseline = vOffset + font.GetAscent(fontSize);

            var textColor = GetThemeColor("sub_inspector_property_color", "EditorStyles");

            var maxTextWidth = _headerBtn.Position.X > fontOffset
                ? _headerBtn.Position.X - fontOffset - (int)MathF.Round(4 * scale)
                : Size.X * 0.5f;

            DrawString(font, new Vector2(fontOffset, baseline), labelText, HorizontalAlignment.Left, maxTextWidth,
                fontSize, textColor);
        }

        if (_isDropping)
        {
            var accentColor = GetThemeColor("accent_color", "Editor");
            DrawRect(new Rect2(Vector2.Zero, Size), accentColor, false, 2 * scale);
        }
    }

    private void UpdateThemeIcons()
    {
        var scale = EditorScale;

        // Apply Godot sub-inspector container stylebox (sub_inspector_bg1)
        // Gives the dropdown container the native blue outline and slightly blue-tinted background
        _bottomContainer.AddThemeStyleboxOverride("panel", GetThemeStylebox("sub_inspector_bg1", "EditorStyles"));

        _addBtn.Icon = GetThemeIcon("Add", "EditorIcons");
        _clearAllBtn.Icon = GetThemeIcon("Clear", "EditorIcons");
        _warningBannerIcon.Texture = GetThemeIcon("NodeWarning", "EditorIcons");
        _warningBannerIcon.CustomMinimumSize = new Vector2(16 * scale, 16 * scale);

        _warningBannerLabel.AddThemeColorOverride("font_color", GetThemeColor("warning_color", "Editor"));
        _emptyLabel.AddThemeColorOverride("font_color", GetThemeColor("font_placeholder_color", "Editor"));

        UpdateHeaderButton();

        if (_bankPaths.Count > 0) RebuildRows();
    }

    private void UpdateHeaderButton()
    {
        _headerBtn.Text = $"Size {_bankPaths.Count}";
        _headerBtn.ButtonPressed = !_isFolded;
        _headerBtn.Icon = GetThemeIcon(_isFolded ? "GuiTreeArrowRight" : "GuiTreeArrowDown", "EditorIcons");
    }

    private void OnHeaderBtnPressed()
    {
        _isFolded = !_headerBtn.ButtonPressed;
        UpdateHeaderButton();

        SetBottomEditor(!_isFolded ? _bottomContainer : null);
        _bottomContainer.Visible = !_isFolded;
        QueueRedraw();
    }

    public override void _UpdateProperty()
    {
        if (_isUpdating) return;
        _isUpdating = true;

        try
        {
            var obj = GetEditedObject();
            if (obj == null) return;

            var paths = obj.Get("bank_paths").AsStringArray();
            var guids = obj.Get("bank_guids").AsStringArray();

            var newPaths = new List<string>();
            var newGuids = new List<string>();

            var allBanks = FmodProjectService.GetAllBanks();
            var maxLen = Math.Max(paths.Length, guids.Length);
            for (var i = 0; i < maxLen; i++)
            {
                var p = paths != null && i < paths.Length ? paths[i] : "";
                var g = guids != null && i < guids.Length ? guids[i] : "";

                // If we have the GUID we don't care about the current path and synchronize it
                if (!string.IsNullOrEmpty(g))
                {
                    var match = allBanks.Find(b => string.Equals(b.Guid, g, OrdinalIgnoreCase));
                    if (!string.IsNullOrEmpty(match.Path))
                    {
                        p = match.Path;
                    }
                    else if (string.IsNullOrEmpty(p))
                    {
                        var (resPath, _) = FmodProjectService.ResolveBank(g);
                        if (!string.IsNullOrEmpty(resPath)) p = resPath;
                    }
                }
                // If we don't have the GUID we try finding the guid from the path
                else if (!string.IsNullOrEmpty(p))
                {
                    var (resPath, resGuid) = FmodProjectService.ResolveBank(p);
                    if (!string.IsNullOrEmpty(resGuid)) g = resGuid;
                    if (!string.IsNullOrEmpty(resPath)) p = resPath;
                }

                newPaths.Add(p);
                newGuids.Add(g);
            }

            // Skip rebuilding if already in sync with current state
            if (AreListsEqual(_bankPaths, newPaths) && AreListsEqual(_bankGuids, newGuids))
                return;

            _bankPaths.Clear();
            _bankPaths.AddRange(newPaths);
            _bankGuids.Clear();
            _bankGuids.AddRange(newGuids);

            RebuildRows();
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private static bool AreListsEqual(List<string> a, List<string> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
            if (!string.Equals(a[i], b[i], Ordinal))
                return false;

        return true;
    }

    private void RebuildRows(int focusIndex = -1)
    {
        foreach (var child in _rowsBox.GetChildren()) child.QueueFree();

        UpdateHeaderButton();

        if (_isFolded)
        {
            SetBottomEditor(null);
            _bottomContainer.Visible = false;
            QueueRedraw();
            return;
        }

        SetBottomEditor(_bottomContainer);
        _bottomContainer.Visible = true;
        QueueRedraw();

        if (_bankPaths.Count == 0)
        {
            _emptyLabel.Visible = true;
            _warningBanner.Visible = false;
            _clearAllBtn.Visible = false;
            return;
        }

        _emptyLabel.Visible = false;
        _clearAllBtn.Visible = true;

        var scale = EditorScale;
        var allBanks = FmodProjectService.GetAllBanks();
        var warningColor = GetThemeColor("warning_color", "Editor");
        var warningIcon = GetThemeIcon("NodeWarning", "EditorIcons");
        var placeholderColor = GetThemeColor("font_placeholder_color", "Editor");

        var missingCount = 0;
        Button? buttonToFocus = null;

        // Prepare native stylebox and arrow icon for resource picker rows (matching EditorResourcePicker)
        var pickerBgStyle = GetThemeStylebox(ReadOnly ? "read_only" : "normal", "LineEdit");
        var selectArrowIcon = GetThemeIcon("select_arrow", "Tree");

        for (var i = 0; i < _bankPaths.Count; i++)
        {
            var index = i;
            var path = _bankPaths[i];
            var guid = i < _bankGuids.Count ? _bankGuids[i] : "";
            var isMissing = !IsBankAvailable(guid, allBanks);
            if (isMissing) missingCount++;

            var cleanName = FmodProjectService.CleanBankName(path);
            if (string.IsNullOrEmpty(cleanName)) cleanName = !string.IsNullOrEmpty(guid) ? guid : "(Unknown Bank)";

            var rowHBox = new HBoxContainer();

            // Reorder handle
            var reorderBtn = new Button
            {
                Icon = GetThemeIcon("TripleBar", "EditorIcons"),
                ThemeTypeVariation = "EditorInspectorFlatButton",
                Flat = true,
                Disabled = ReadOnly,
                FocusMode = FocusModeEnum.All,
                MouseDefaultCursorShape = CursorShape.Move,
                TooltipText = "Drag to reorder bank"
            };

            var currentRow = rowHBox;
            var currentIndex = index;
            reorderBtn.ButtonDown += () => OnReorderButtonDown(currentIndex, currentRow, reorderBtn);
            reorderBtn.ButtonUp += OnReorderButtonUp;
            reorderBtn.GuiInput += OnReorderButtonGuiInput;
            rowHBox.AddChild(reorderBtn);

            if (index == focusIndex) buttonToFocus = reorderBtn;

            // Numeric index
            var indexLabel = new Label
            {
                Text = $"{index}",
                CustomMinimumSize = new Vector2(16 * scale, 0),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            indexLabel.AddThemeColorOverride("font_color", placeholderColor);
            rowHBox.AddChild(indexLabel);

            // 3. Bank item button
            var pickerBox = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            pickerBox.AddThemeConstantOverride("separation", 0);
            pickerBox.Draw += () => pickerBox.DrawStyleBox(pickerBgStyle, new Rect2(Vector2.Zero, pickerBox.Size));

            var bankBtn = new Button
            {
                Text = isMissing ? $"{cleanName} (Missing)" : cleanName,
                Icon = isMissing ? warningIcon ?? _bankIcon : _bankIcon,
                Alignment = HorizontalAlignment.Left,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ClipText = true,
                Flat = true,
                ThemeTypeVariation = "EditorInspectorButton",
                FocusMode = FocusModeEnum.All,
                Disabled = ReadOnly,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                TooltipText = !isMissing
                    ? $"Path: {path}\nGUID: {guid}\n\nClick to change"
                    : $"Invalid Bank!\nPath: {path}\nGUID: {guid}\n\nBank was not found.\nClick to change"
            };
            if (isMissing)
                bankBtn.AddThemeColorOverride("font_color", warningColor);

            var arrowBtn = new Button
            {
                Icon = selectArrowIcon,
                Flat = true,
                ThemeTypeVariation = "EditorInspectorFlatButton",
                FocusMode = FocusModeEnum.None,
                Disabled = ReadOnly,
                MouseDefaultCursorShape = CursorShape.PointingHand
            };

            var pickIdx = index;
            bankBtn.Pressed += () => OpenPickerForIndex(pickIdx, pickerBox);
            arrowBtn.Pressed += () => OpenPickerForIndex(pickIdx, pickerBox);

            bankBtn.GuiInput += HandleRightClick;
            arrowBtn.GuiInput += HandleRightClick;

            pickerBox.AddChild(bankBtn);
            pickerBox.AddChild(arrowBtn);
            rowHBox.AddChild(pickerBox);

            // 4. Remove button (flat)
            var removeBtn = new Button
            {
                Icon = GetThemeIcon("Remove", "EditorIcons"),
                ThemeTypeVariation = "EditorInspectorFlatButton",
                Disabled = ReadOnly,
                FocusMode = FocusModeEnum.All,
                Flat = true
            };
            removeBtn.Pressed += () => RemoveBank(index);
            rowHBox.AddChild(removeBtn);

            _rowsBox.AddChild(rowHBox);
            continue;

            void HandleRightClick(InputEvent @event)
            {
                if (@event is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } mb) return;
                ShowContextMenu(pickIdx, mb.GlobalPosition);
                GetViewport().SetInputAsHandled();
            }
        }

        buttonToFocus?.GrabFocus();

        if (missingCount > 0)
        {
            _warningBanner.Visible = true;
            _warningBannerLabel.Text = missingCount == 1
                ? "A bank is invalid."
                : $"{missingCount} banks are invalid.";
            _warningBanner.TooltipText =
                "One or more banks in this loader could not be identified.";
        }
        else
        {
            _warningBanner.Visible = false;
        }
    }

    private static bool IsBankAvailable(string guid, List<FmodBankInfo> allBanks)
    {
        if (string.IsNullOrEmpty(guid))
            return false;

        foreach (var b in allBanks)
            if (string.Equals(b.Guid, guid, OrdinalIgnoreCase))
                return true;

        return FmodServer.Instance is { IsInitialized: true } &&
               FmodServer.Banks.ResolvePath(guid) != null;
    }

    private void MoveBank(int index, int delta)
    {
        var newIndex = index + delta;
        if (newIndex < 0 || newIndex >= _bankPaths.Count) return;

        (_bankPaths[index], _bankPaths[newIndex]) = (_bankPaths[newIndex], _bankPaths[index]);
        (_bankGuids[index], _bankGuids[newIndex]) = (_bankGuids[newIndex], _bankGuids[index]);

        ApplyChanges(newIndex);
    }

    private void RemoveBank(int index)
    {
        if (index < 0 || index >= _bankPaths.Count) return;

        _bankPaths.RemoveAt(index);
        if (index < _bankGuids.Count) _bankGuids.RemoveAt(index);

        ApplyChanges();
    }

    private void OnClearAllPressed()
    {
        _bankPaths.Clear();
        _bankGuids.Clear();
        ApplyChanges();
    }

    private void EnsurePickerPopup()
    {
        if (_pickerPopup != null && IsInstanceValid(_pickerPopup)) return;

        _pickerPopup = new FmodBankPickerPopup();
        _pickerPopup.BankSelected += (path, guid, _) => OnBankPicked(path, guid);
        _pickerPopup.PopupHide += () => _pickingTargetIndex = -1;
        AddChild(_pickerPopup);
    }

    private void OpenPickerPopup()
    {
        if (ReadOnly) return;

        EnsurePickerPopup();

        _pickingTargetIndex = -1;
        var globalPos = _addBtn.GetScreenPosition();
        globalPos.Y += _addBtn.Size.Y + 4;
        _pickerPopup!.ShowPicker(globalPos);
    }

    private void OpenPickerForIndex(int index, Control anchorControl)
    {
        if (ReadOnly) return;

        EnsurePickerPopup();

        _pickingTargetIndex = index;
        var globalPos = anchorControl.GetScreenPosition();
        globalPos.Y += anchorControl.Size.Y + 4;

        var currentPath = index >= 0 && index < _bankPaths.Count ? _bankPaths[index] : "";
        _pickerPopup!.ShowPicker(globalPos, currentPath);
    }

    private void OnBankPicked(string path, string guid)
    {
        if (string.IsNullOrEmpty(path) && string.IsNullOrEmpty(guid)) return;

        var targetIndex = _pickingTargetIndex;
        _pickingTargetIndex = -1;

        if (targetIndex >= 0 && targetIndex < _bankPaths.Count)
        {
            // if the same bank was already selected
            if (string.Equals(_bankPaths[targetIndex], path, OrdinalIgnoreCase) &&
                string.Equals(_bankGuids[targetIndex], guid, OrdinalIgnoreCase))
                return;

            // if the bank is already assigned somewhere else
            var duplicateIndex = !string.IsNullOrEmpty(guid)
                ? _bankGuids.FindIndex(g => string.Equals(g, guid, OrdinalIgnoreCase))
                : _bankPaths.FindIndex(p => string.Equals(p, path, OrdinalIgnoreCase));

            if (duplicateIndex >= 0 && duplicateIndex != targetIndex)
            {
                FmodDiagnostics.Log($"Bank '{path}' ({guid}) is already on the list at slot {duplicateIndex}.");
                return;
            }

            _bankPaths[targetIndex] = path;
            _bankGuids[targetIndex] = guid;

            ApplyChanges(targetIndex);
            return;
        }

        if ((!string.IsNullOrEmpty(guid) && _bankGuids.Contains(guid)) ||
            (!string.IsNullOrEmpty(path) && _bankPaths.Contains(path)))
        {
            FmodDiagnostics.Log($"Bank '{path}' ({guid}) is already on the list.");
            return;
        }

        _bankPaths.Add(path);
        _bankGuids.Add(guid);

        ApplyChanges(_bankPaths.Count - 1);
    }

    private void ApplyChanges(int focusIndex = -1)
    {
        Array<string> pathsArray = new([.. _bankPaths]), guidsArray = new([.. _bankGuids]);

        // todo: replace with EmitSignalMultiplePropertiesChanged once its signature is fixed to have 3 parameters. godot#123337
        EmitSignal(EditorProperty.SignalName.MultiplePropertiesChanged,
            new[] { "bank_paths", "bank_guids" },
            new Array { pathsArray, guidsArray }, false);

        RebuildRows(focusIndex);
    }

    public override void _EnterTree()
    {
        FmodServer.BanksReloaded += OnBanksReloaded;
    }

    public override void _ExitTree()
    {
        FmodServer.BanksReloaded -= OnBanksReloaded;
        if (_reorderFromIndex >= 0) CancelReorder();
    }

    private void OnBanksReloaded()
    {
        Callable.From(() =>
        {
            if (IsInstanceValid(this)) _UpdateProperty();
        }).CallDeferred();
    }

    #region Row Reordering

    private void OnReorderButtonDown(int index, Control rowContainer, Button button)
    {
        if (ReadOnly) return;

        _reorderFromIndex = index;
        _reorderToIndex = index;
        _reorderMouseYDelta = 0f;
        _reorderRowContainer = rowContainer;
        _reorderButton = button;

        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void OnReorderButtonGuiInput(InputEvent @event)
    {
        if (_reorderFromIndex < 0 || ReadOnly) return;

        switch (@event)
        {
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                CancelReorder();
                GetViewport()?.SetInputAsHandled();
                return;
            case InputEventMouseMotion when !Input.IsMouseButtonPressed(MouseButton.Left):
                OnReorderButtonUp();
                return;
            case InputEventMouseMotion mouseMotion:
            {
                var size = _bankPaths.Count;
                if (size <= 1) return;

                _reorderMouseYDelta += mouseMotion.Relative.Y;

                // Prevent out-of-bounds drag delta accumulation
                if ((_reorderToIndex == 0 && _reorderMouseYDelta < 0.0f) ||
                    (_reorderToIndex >= size - 1 && _reorderMouseYDelta > 0.0f))
                {
                    _reorderMouseYDelta = 0.0f;
                    return;
                }

                var requiredYDistance = 20.0f * EditorScale;
                if (MathF.Abs(_reorderMouseYDelta) > requiredYDistance)
                {
                    var direction = _reorderMouseYDelta > 0.0f ? 1 : -1;
                    _reorderMouseYDelta -= requiredYDistance * direction;

                    _reorderToIndex += direction;
                    _reorderToIndex = Math.Clamp(_reorderToIndex, 0, size - 1);

                    if (_reorderRowContainer != null && _reorderRowContainer.GetParent() == _rowsBox)
                    {
                        _rowsBox.MoveChild(_reorderRowContainer, _reorderToIndex);
                        UpdateRowIndices();

                        var parent = _reorderRowContainer.GetParentControl();
                        while (parent != null)
                        {
                            if (parent is ScrollContainer sc)
                            {
                                sc.EnsureControlVisible(_reorderRowContainer);
                                break;
                            }

                            parent = parent.GetParentControl();
                        }
                    }
                }

                break;
            }
        }
    }

    private void OnReorderButtonUp()
    {
        if (ReadOnly || _reorderFromIndex < 0)
        {
            CancelReorder();
            return;
        }

        var fromIndex = _reorderFromIndex;
        var toIndex = _reorderToIndex;
        var buttonToWarp = _reorderButton;

        Input.MouseMode = Input.MouseModeEnum.Visible;

        if (buttonToWarp != null && IsInstanceValid(buttonToWarp) && buttonToWarp.IsInsideTree())
            buttonToWarp.WarpMouse(buttonToWarp.Size / 2.0f);

        _reorderFromIndex = -1;
        _reorderToIndex = -1;
        _reorderMouseYDelta = 0f;
        _reorderRowContainer = null;
        _reorderButton = null;

        if (fromIndex != toIndex && fromIndex >= 0 && fromIndex < _bankPaths.Count && toIndex >= 0 &&
            toIndex < _bankPaths.Count)
        {
            var path = _bankPaths[fromIndex];
            var guid = _bankGuids[fromIndex];

            _bankPaths.RemoveAt(fromIndex);
            _bankGuids.RemoveAt(fromIndex);

            _bankPaths.Insert(toIndex, path);
            _bankGuids.Insert(toIndex, guid);

            ApplyChanges(toIndex);
        }
        else
        {
            RebuildRows();
        }
    }

    private void CancelReorder()
    {
        if (_reorderFromIndex < 0) return;

        Input.MouseMode = Input.MouseModeEnum.Visible;

        if (_reorderButton != null && IsInstanceValid(_reorderButton) && _reorderButton.IsInsideTree())
            _reorderButton.WarpMouse(_reorderButton.Size / 2.0f);

        _reorderFromIndex = -1;
        _reorderToIndex = -1;
        _reorderMouseYDelta = 0f;
        _reorderRowContainer = null;
        _reorderButton = null;

        RebuildRows();
    }

    private void UpdateRowIndices()
    {
        for (var i = 0; i < _rowsBox.GetChildCount(); i++)
            if (_rowsBox.GetChild(i) is HBoxContainer row &&
                row.GetChildCount() > 1 &&
                row.GetChild(1) is Label lbl)
                lbl.Text = $"{i}";
    }

    #endregion

    #region Context Menu

    private void ShowContextMenu(int index, Vector2 screenPos)
    {
        if (index < 0 || index >= _bankPaths.Count) return;
        _contextMenuTargetIndex = index;

        if (_contextMenu == null || !IsInstanceValid(_contextMenu))
        {
            _contextMenu = new PopupMenu();
            _contextMenu.IdPressed += OnContextMenuIdPressed;
            AddChild(_contextMenu);
        }

        _contextMenu.Clear();
        var path = _bankPaths[index];
        var guid = index < _bankGuids.Count ? _bankGuids[index] : "";
        var hasPath = !string.IsNullOrEmpty(path);
        var hasGuid = !string.IsNullOrEmpty(guid);

        _contextMenu.AddIconItem(GetThemeIcon("ActionCopy", "EditorIcons"), "Copy Path", 0);
        _contextMenu.SetItemDisabled(_contextMenu.GetItemIndex(0), !hasPath);

        _contextMenu.AddIconItem(GetThemeIcon("ActionCopy", "EditorIcons"), "Copy GUID", 1);
        _contextMenu.SetItemDisabled(_contextMenu.GetItemIndex(1), !hasGuid);

        _contextMenu.AddSeparator();

        _contextMenu.AddIconItem(GetThemeIcon("MoveUp", "EditorIcons"), "Move Up", 2);
        _contextMenu.SetItemDisabled(_contextMenu.GetItemIndex(2), ReadOnly || index == 0);

        _contextMenu.AddIconItem(GetThemeIcon("MoveDown", "EditorIcons"), "Move Down", 3);
        _contextMenu.SetItemDisabled(_contextMenu.GetItemIndex(3), ReadOnly || index >= _bankPaths.Count - 1);

        _contextMenu.AddSeparator();

        _contextMenu.AddIconItem(GetThemeIcon("Remove", "EditorIcons"), "Remove", 4);
        _contextMenu.SetItemDisabled(_contextMenu.GetItemIndex(4), ReadOnly);

        _contextMenu.ResetSize();
        _contextMenu.Position = (Vector2I)screenPos;
        _contextMenu.Popup();
    }

    private void OnContextMenuIdPressed(long id)
    {
        var index = _contextMenuTargetIndex;
        if (index < 0 || index >= _bankPaths.Count) return;

        var path = _bankPaths[index];
        var guid = index < _bankGuids.Count ? _bankGuids[index] : "";

        switch (id)
        {
            case 0:
                if (!string.IsNullOrEmpty(path))
                {
                    DisplayServer.ClipboardSet(path);
                    FmodDiagnostics.Log($"Copied Bank Path to clipboard: {path}");
                }

                break;
            case 1:
                if (!string.IsNullOrEmpty(guid))
                {
                    DisplayServer.ClipboardSet(guid);
                    FmodDiagnostics.Log($"Copied Bank GUID to clipboard: {guid}");
                }

                break;
            case 2:
                MoveBank(index, -1);
                break;
            case 3:
                MoveBank(index, 1);
                break;
            case 4:
                RemoveBank(index);
                break;
        }
    }

    #endregion

    #region Drag and Drop Handling

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        if (ReadOnly || data.VariantType != Variant.Type.Dictionary)
        {
            SetDropping(false);
            return false;
        }

        var dict = data.AsGodotDictionary();
        var canDrop = false;

        if (dict.TryGetValue("type", out var t) && t.AsString() == "fmod_bank")
            canDrop = true;
        else if (dict.TryGetValue("type", out var typeVal) && typeVal.AsString() == "files")
            if (dict.TryGetValue("files", out var filesVal) && filesVal.AsStringArray() is { Length: > 0 } files)
                canDrop = files.Any(filePath => filePath.EndsWith(".bank", OrdinalIgnoreCase) &&
                                                !filePath.Contains(".strings", OrdinalIgnoreCase));

        SetDropping(canDrop);
        return canDrop;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        SetDropping(false);

        if (ReadOnly) return;

        var dict = data.AsGodotDictionary();
        if (dict.TryGetValue("type", out var t) && t.AsString() == "fmod_bank")
        {
            var path = dict.TryGetValue("path", out var p) ? p.AsString() : "";
            var guid = dict.TryGetValue("guid", out var g) ? g.AsString() : "";
            OnBankPicked(path, guid);
        }
        else if (dict.TryGetValue("type", out var typeVal) && typeVal.AsString() == "files")
        {
            if (!dict.TryGetValue("files", out var filesVal)
                || filesVal.AsStringArray() is not { Length: > 0 } files) return;

            foreach (var filePath in files)
                if (filePath.EndsWith(".bank", OrdinalIgnoreCase)
                    && !filePath.Contains(".strings", OrdinalIgnoreCase))
                {
                    var (resPath, resGuid) = FmodProjectService.ResolveBank(filePath);
                    OnBankPicked(resPath, resGuid);
                }
        }
    }

    private void SetDropping(bool dropping)
    {
        if (_isDropping == dropping) return;

        _isDropping = dropping;
        QueueRedraw();
    }

    #endregion
}
#endif