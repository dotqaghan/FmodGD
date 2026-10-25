#if TOOLS
using System;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;


/// <summary>
///     Abstract base class for FmodGD searchable inspector popup pickers (Banks, Events, Parameters).
///     Provides common search header, keyboard navigation forwarding, dark panel styling,
///     tree initialization, status bar, and focus management.
/// </summary>
[Tool]
public abstract partial class FmodPickerPopupBase : PopupPanel
{
    private LineEdit? _filterInput;
    private VBoxContainer _rootVBox = null!;
    private Label _statusLabel = null!;
    private Tree _tree = null!;
    private PanelContainer _treePanel = null!;

    public Tree TreeControl => _tree;
    protected LineEdit? FilterInput => _filterInput;
    protected Label StatusLabel => _statusLabel;

    public override void _Ready()
    {
        Title = DefaultTitle;
        Size = DefaultPopupSize;

        var editorDarkColor = new Color(0.15f, 0.15f, 0.15f);
        if (Engine.IsEditorHint() && Engine.HasSingleton("EditorInterface"))
        {
            try
            {
                var editorBaseCtrl = EditorInterface.Singleton?.GetBaseControl();
                if (editorBaseCtrl != null)
                    editorDarkColor = editorBaseCtrl.GetThemeColor("dark_color_2", "Editor");
            }
            catch (Exception)
            {
                // ignored
            }
        }

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        AddChild(margin);

        _rootVBox = new VBoxContainer();
        _rootVBox.AddThemeConstantOverride("separation", 6);
        margin.AddChild(_rootVBox);

        // Header: Search
        _filterInput = new LineEdit
        {
            PlaceholderText = FilterPlaceholderText,
            ClearButtonEnabled = true
        };
        _filterInput.TextChanged += OnFilterChanged;
        _filterInput.TextSubmitted += OnFilterTextSubmitted;
        _filterInput.GuiInput += OnFilterGuiInput;
        _rootVBox.AddChild(_filterInput);

        // Subclass hook (e.g. TabBar for ParameterPicker)
        OnSetupHeader(_rootVBox);

        // Tree panel
        _treePanel = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var treeStyle = new StyleBoxFlat
        {
            BgColor = editorDarkColor,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 4,
            ContentMarginRight = 4,
            ContentMarginTop = 4,
            ContentMarginBottom = 4
        };
        _treePanel.AddThemeStyleboxOverride("panel", treeStyle);
        _rootVBox.AddChild(_treePanel);

        _tree = new Tree
        {
            Name = "Tree",
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        ConfigureTree(_tree);
        _tree.ItemActivated += OnItemActivated;
        _treePanel.AddChild(_tree);

        // Bottom Bar: Status
        _statusLabel = new Label
        {
            Text = "",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _statusLabel.AddThemeColorOverride("font_color", new Color(0.65f, 0.65f, 0.65f));
        _rootVBox.AddChild(_statusLabel);
    }

    protected abstract string DefaultTitle { get; }

    protected virtual Vector2I DefaultPopupSize => new(420, 440);

    protected virtual string FilterPlaceholderText => "Search...";

    public abstract void PopulateTree(string filter = "");

    protected abstract void OnItemActivated();

    protected virtual void ConfigureTree(Tree tree) { }

    protected virtual void OnSetupHeader(VBoxContainer rootVBox) { }

    protected virtual void OnThemeChanged() { }

    protected void ShowPickerBase(Vector2 screenPosition)
    {
        var viewRect = new Rect2I((Vector2I)screenPosition, Size);
        Popup(viewRect);
        CallDeferred(MethodName.FocusFilterInputDeferred);
    }

    private void FocusFilterInputDeferred()
    {
        if (!IsInstanceValid(this)) return;
        _filterInput?.GrabFocus();
        _filterInput?.SelectAll();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged)
        {
            if (_filterInput != null)
            {
                _filterInput.RightIcon = GetThemeIcon("Search", "EditorIcons");
            }
            OnThemeChanged();
        }
    }

    protected virtual void OnFilterChanged(string newText)
    {
        PopulateTree(newText);
    }

    protected virtual void OnFilterGuiInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true } keyEvent)
        {
            if (keyEvent.Keycode is Key.Up or Key.Down or Key.Pageup or Key.Pagedown)
            {
                _tree._GuiInput(keyEvent);
                _filterInput?.AcceptEvent();
            }
        }
    }

    protected virtual void OnFilterTextSubmitted(string text)
    {
        var selected = _tree.GetSelected();
        if (selected != null && selected.IsSelectable(0))
        {
            OnItemActivated();
            return;
        }

        var root = _tree.GetRoot();
        var firstSelectable = FindFirstSelectableItem(root);
        if (firstSelectable == null) return;
        _tree.SetSelected(firstSelectable, 0);
        OnItemActivated();
    }

    private static TreeItem? FindFirstSelectableItem(TreeItem? parent)
    {
        if (parent == null) return null;
        var child = parent.GetFirstChild();
        while (child != null)
        {
            if (child.IsSelectable(0) && child.GetMetadata(0).VariantType != Variant.Type.Nil)
                return child;

            var sub = FindFirstSelectableItem(child);
            if (sub != null) return sub;

            child = child.GetNext();
        }
        return null;
    }

    protected static string FormatFileSize(long bytes)
    {
        return bytes switch
        {
            < 1024 => $"{bytes} B",
            < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
            _ => $"{bytes / (1024.0 * 1024.0):F2} MB"
        };
    }
}
#endif
