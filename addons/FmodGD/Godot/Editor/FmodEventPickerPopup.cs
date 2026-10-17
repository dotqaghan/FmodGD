#if TOOLS
using System;
using Godot;
using Godot.Collections;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     A popup for picking events in the inspector, self-explanatory.
/// </summary>
[Tool]
public partial class FmodEventPickerPopup : FmodPickerPopupBase
{
    private Texture2D? _folderIcon;

    public event Action<string, string>? EventSelected; // (Path, Guid)

    protected override string DefaultTitle => "Select FMOD Event";

    protected override Vector2I DefaultPopupSize => new(420, 480);

    protected override string FilterPlaceholderText => "Search events...";

    protected override void OnThemeChanged()
    {
        _folderIcon = GetThemeIcon("Folder", "EditorIcons");
    }

    public void ShowPicker(Vector2 screenPosition, string currentPath = "")
    {
        PopulateTree(FilterInput?.Text ?? "");

        if (!string.IsNullOrEmpty(currentPath)) 
            HighlightPath(currentPath);

        ShowPickerBase(screenPosition);
    }

    public override void PopulateTree(string filter = "")
    {
        TreeControl.Clear();
        var root = TreeControl.CreateItem();

        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
        {
            StatusLabel.Text = "FMOD Server not initialized";
            return;
        }

        var folderIcon = _folderIcon ?? (Engine.IsEditorHint() ? GetThemeIcon("Folder", "EditorIcons") : null);
        var eventIcon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodEvent.svg");

        var allEvents = FmodProjectService.GetAllEvents();
        var totalEvents = 0;
        var folderCache = new System.Collections.Generic.Dictionary<string, TreeItem>();

        foreach (var ev in allEvents)
        {
            if (!string.IsNullOrEmpty(filter))
            {
                if (ev.EventName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    ev.Path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
            }

            totalEvents++;

            // Build folder hierarchy
            var currentParent = root;
            var accumulatedFolder = "";
            for (var i = 0; i < ev.PathParts.Length - 1; i++)
            {
                accumulatedFolder += (accumulatedFolder.Length > 0 ? "/" : "") + ev.PathParts[i];
                if (!folderCache.TryGetValue(accumulatedFolder, out var folderItem))
                {
                    folderItem = TreeControl.CreateItem(currentParent);
                    folderItem.SetText(0, ev.PathParts[i]);
                    if (folderIcon != null) folderItem.SetIcon(0, folderIcon);
                    folderItem.SetSelectable(0, false);
                    folderCache[accumulatedFolder] = folderItem;
                }
                currentParent = folderItem;
            }

            var item = TreeControl.CreateItem(currentParent);
            item.SetText(0, ev.EventName);
            if (eventIcon != null) item.SetIcon(0, eventIcon);
            item.SetTooltipText(0, $"{ev.Path}\nGUID: {ev.Guid.ToFormattedString()}\nBank: {ev.BankName}");

            item.SetMetadata(0, new Dictionary
            {
                ["path"] = ev.Path,
                ["guid"] = ev.Guid.ToFormattedString(),
                ["bank"] = ev.BankName
            });
        }

        StatusLabel.Text = $"{totalEvents} event{(totalEvents == 1 ? "" : "s")} found";
    }

    private void HighlightPath(string targetPath)
    {
        void SearchRecursive(TreeItem parent)
        {
            var child = parent.GetFirstChild();
            while (child != null)
            {
                var meta = child.GetMetadata(0).AsGodotDictionary<string, string>();
                if (meta.TryGetValue("path", out var p) && p == targetPath)
                {
                    TreeControl.SetSelected(child, 0);
                    TreeControl.ScrollToItem(child);
                    return;
                }
                SearchRecursive(child);
                child = child.GetNext();
            }
        }

        var root = TreeControl.GetRoot();
        if (root != null) SearchRecursive(root);
    }

    protected override void OnItemActivated()
    {
        var selected = TreeControl.GetSelected();
        if (selected == null) return;

        var meta = selected.GetMetadata(0).AsGodotDictionary<string, string>();
        if (meta.TryGetValue("path", out var p) && meta.TryGetValue("guid", out var g))
        {
            EventSelected?.Invoke(p, g);
            Hide();
        }
    }
}
#endif
