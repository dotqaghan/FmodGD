#if TOOLS
using System;
using System.Collections.Generic;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Abstract base class for FmodGD inspector property drawers.
///     Provides common composite picker UI, foldout details panel, LineEdit-style
///     drawing, theme adaptation, context menu skeleton, and FmodServer reactivity.
/// </summary>
[Tool]
public abstract partial class FmodEditorPropertyBase : EditorProperty
{
    protected readonly Button ArrowButton;
    protected readonly Button ClearButton;
    protected readonly Button FoldoutButton;
    protected readonly HBoxContainer HeaderBox;
    protected readonly Button MainButton;
    protected readonly HBoxContainer PickerBox;
    private readonly PanelContainer _detailsPanel;
    private readonly VBoxContainer _detailsVBox;
    private readonly List<(Label Label, float BaseWidth)> _prefixLabels = [];
    protected bool IsUnfolded;
    protected bool IsUpdating;

    private PopupMenu? _contextMenu;
    private bool _isDropping;

    protected FmodEditorPropertyBase()
    {
        // 1. Header Box
        HeaderBox = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        HeaderBox.AddThemeConstantOverride("separation", 0);

        // 2. Composite Picker Box (EditorResourcePicker pattern)
        PickerBox = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        PickerBox.AddThemeConstantOverride("separation", 0);
        PickerBox.Draw += OnPickerBoxDraw;

        MainButton = new Button
        {
            Flat = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ThemeTypeVariation = "EditorInspectorButton",
            Text = "(None)",
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        MainButton.Pressed += OpenPickerPopup;
        MainButton.GuiInput += OnMainButtonGuiInput;
        PickerBox.AddChild(MainButton);

        ArrowButton = new Button
        {
            Flat = true,
            ThemeTypeVariation = "EditorInspectorFlatButton",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        ArrowButton.Pressed += OpenPickerPopup;
        ArrowButton.GuiInput += OnMainButtonGuiInput;
        PickerBox.AddChild(ArrowButton);

        HeaderBox.AddChild(PickerBox);

        // 3. Foldout Button
        FoldoutButton = new Button
        {
            Flat = true,
            ThemeTypeVariation = "EditorInspectorFlatButton",
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "Toggle details"
        };
        FoldoutButton.Pressed += ToggleFoldout;
        HeaderBox.AddChild(FoldoutButton);

        // 4. Clear Button
        ClearButton = new Button
        {
            Flat = true,
            ThemeTypeVariation = "EditorInspectorFlatButton",
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        ClearButton.Pressed += ClearReference;
        HeaderBox.AddChild(ClearButton);

        AddChild(HeaderBox);

        // 5. Details Panel
        _detailsPanel = new PanelContainer { Visible = false };
        _detailsVBox = new VBoxContainer { ThemeTypeVariation = "EditorPropertyContainer" };
        _detailsPanel.AddChild(_detailsVBox);
        AddChild(_detailsPanel);

        AddFocusable(MainButton);
        AddFocusable(FoldoutButton);
        AddFocusable(ClearButton);
    }

    protected static float EditorScale =>
        Engine.IsEditorHint() ? EditorInterface.Singleton?.GetEditorScale() ?? 1.0f : 1.0f;

    /// <summary>
    ///     Fallback label text drawn in inspector when Label is empty (e.g. "Bank", "Parameter", "Event").
    /// </summary>
    protected abstract string DefaultLabelText { get; }

    /// <summary>
    ///     Indicates whether this reference currently holds a non-empty selection.
    /// </summary>
    protected abstract bool HasValue { get; }

    /// <summary>
    ///     Opens the corresponding picker popup (Bank, Parameter, Event).
    /// </summary>
    protected abstract void OpenPickerPopup();

    /// <summary>
    ///     Clears the current reference.
    /// </summary>
    protected abstract void ClearReference();

    /// <summary>
    ///     Refreshes details labels inside the details panel when unfolded.
    /// </summary>
    protected abstract void RefreshMetadataDetails();

    /// <summary>
    ///     Populates reference-specific items into the right-click context menu.
    /// </summary>
    protected abstract void PopulateContextMenu(PopupMenu menu);

    /// <summary>
    ///     Handles reference-specific context menu item selections.
    /// </summary>
    protected abstract void OnContextMenuSelected(long id);

    /// <summary>
    ///     Helper to create a detail row with a prefix label, value label, and optional action/copy button.
    /// </summary>
    protected HBoxContainer CreateDetailRow(string prefixText, Label valueLabel, Button? actionBtn = null,
        float prefixWidth = 40f)
    {
        var row = new HBoxContainer();
        var prefixLabel = new Label { CustomMinimumSize = new Vector2(prefixWidth, 0), Text = prefixText };
        _prefixLabels.Add((prefixLabel, prefixWidth));

        row.AddChild(prefixLabel);
        row.AddChild(valueLabel);
        if (actionBtn != null)
        {
            row.AddChild(actionBtn);
            AddFocusable(actionBtn);
        }

        _detailsVBox.AddChild(row);
        return row;
    }

    /// <summary>
    ///     Copies text to the system clipboard and logs the action.
    /// </summary>
    protected static void CopyToClipboard(string text, string description)
    {
        if (string.IsNullOrEmpty(text)) return;
        DisplayServer.ClipboardSet(text);
        FmodDiagnostics.Log($"Copied {description}: {text}");
    }

    public override void _SetReadOnly(bool readOnly)
    {
        MainButton.Disabled = readOnly;
        ArrowButton.Disabled = readOnly;
        ClearButton.Visible = !readOnly && HasValue;
        PickerBox.QueueRedraw();
    }

    protected void ToggleFoldout()
    {
        IsUnfolded = !IsUnfolded;
        UpdateFoldoutIcon();
        _detailsPanel.Visible = IsUnfolded;
        SetBottomEditor(IsUnfolded ? _detailsPanel : null);
        if (IsUnfolded) RefreshMetadataDetails();
        QueueRedraw();
    }

    protected void UpdateFoldoutIcon()
    {
        FoldoutButton.Icon = GetThemeIcon(IsUnfolded ? "GuiTreeArrowDown" : "GuiTreeArrowRight", "EditorIcons");
    }

    protected void SetDropping(bool dropping)
    {
        if (_isDropping == dropping) return;
        _isDropping = dropping;
        PickerBox.QueueRedraw();
    }

    private void OnMainButtonGuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } mouseButton) return;
        ShowContextMenu(mouseButton.GlobalPosition);
        GetViewport().SetInputAsHandled();
    }

    private void OnPickerBoxDraw()
    {
        var scale = EditorScale;
        var pickerBgStyle = GetThemeStylebox(ReadOnly ? "read_only" : "normal", "LineEdit");
        PickerBox.DrawStyleBox(pickerBgStyle, new Rect2(Vector2.Zero, PickerBox.Size));

        if (!_isDropping) return;

        var accentColor = GetThemeColor("accent_color", "Editor");
        PickerBox.DrawRect(new Rect2(Vector2.Zero, PickerBox.Size), accentColor, false, 2 * scale);
    }

    public override void _Draw()
    {
        base._Draw();
        var scale = EditorScale;
        if (!IsUnfolded || !_detailsPanel.Visible) return;

        var headerHeight = _detailsPanel.Position.Y;
        if (headerHeight <= 0)
            headerHeight = HeaderBox.Size.Y > 0 ? HeaderBox.Size.Y : 24 * scale;

        var headerRect = new Rect2(0, 0, Size.X, headerHeight);
        DrawStyleBox(GetThemeStylebox("sub_inspector_property_bg1", "EditorStyles"), headerRect);

        var labelText = !string.IsNullOrEmpty(Label) ? Label : DefaultLabelText;

        var font = GetThemeFont("font", "Tree");
        var fontSize = GetThemeFontSize("font_size", "Tree");
        var fontOffset = GetThemeConstant("font_offset", "EditorProperty");

        var vOffset = (int)MathF.Round((headerHeight - font.GetHeight(fontSize)) / 2.0f);
        var baseline = vOffset + font.GetAscent(fontSize);
        var textColor = GetThemeColor("sub_inspector_property_color", "EditorStyles");

        var maxTextWidth = HeaderBox.Position.X > fontOffset
            ? HeaderBox.Position.X - fontOffset - (int)MathF.Round(4 * scale)
            : Size.X * 0.5f;

        DrawString(font, new Vector2(fontOffset, baseline), labelText, HorizontalAlignment.Left, maxTextWidth, fontSize,
            textColor);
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
            PickerBox.QueueRedraw();
        }
    }

    protected virtual void UpdateThemeIcons()
    {
        var scale = EditorScale;

        UpdateFoldoutIcon();
        ArrowButton.Icon = GetThemeIcon("select_arrow", "Tree");
        ClearButton.Icon = GetThemeIcon("Clear", "EditorIcons");

        var placeholderColor = GetThemeColor("font_placeholder_color", "Editor");
        foreach (var (lbl, baseWidth) in _prefixLabels)
        {
            lbl.AddThemeColorOverride("font_color", placeholderColor);
            lbl.CustomMinimumSize = new Vector2(baseWidth * scale, 0);
        }

        _detailsPanel.AddThemeStyleboxOverride("panel", GetThemeStylebox("sub_inspector_bg1", "EditorStyles"));
        PickerBox.QueueRedraw();
    }

    private void ShowContextMenu(Vector2 screenPos)
    {
        if (_contextMenu == null || !IsInstanceValid(_contextMenu))
        {
            _contextMenu = new PopupMenu();
            _contextMenu.IdPressed += OnContextMenuSelected;
            AddChild(_contextMenu);
        }

        _contextMenu.Clear();
        PopulateContextMenu(_contextMenu);
        _contextMenu.ResetSize();
        _contextMenu.Position = (Vector2I)screenPos;
        _contextMenu.Popup();
    }

    public override void _EnterTree()
    {
        FmodServer.BanksReloaded += OnBanksReloaded;
    }

    public override void _ExitTree()
    {
        FmodServer.BanksReloaded -= OnBanksReloaded;
    }

    private void OnBanksReloaded()
    {
        Callable.From(() =>
        {
            if (IsInstanceValid(this)) _UpdateProperty();
        }).CallDeferred();
    }
}
#endif