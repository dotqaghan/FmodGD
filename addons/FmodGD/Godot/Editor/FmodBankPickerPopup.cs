#if TOOLS
using System;
using System.Collections.Generic;
using Godot;
using Godot.Collections;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Bank picker popup, self-explanatory.
/// </summary>
[Tool]
public partial class FmodBankPickerPopup : FmodPickerPopupBase
{
    public event Action<string, string, string>? BankSelected; // (Path, Guid, Name)

    protected override string DefaultTitle => "Select FMOD Bank";

    protected override Vector2I DefaultPopupSize => new(420, 420);

    protected override string FilterPlaceholderText => "Search banks...";

    protected override void ConfigureTree(Tree tree)
    {
        tree.Columns = 2;
        tree.SetColumnExpand(0, true);
        tree.SetColumnExpand(1, false);
        tree.SetColumnCustomMinimumWidth(1, 140);
    }

    public void ShowPicker(Vector2 screenPosition, string currentPathOrName = "")
    {
        PopulateTree(FilterInput?.Text ?? "");

        if (!string.IsNullOrEmpty(currentPathOrName)) 
            HighlightBank(currentPathOrName);

        ShowPickerBase(screenPosition);
    }

    public override void PopulateTree(string filter = "")
    {
        TreeControl.Clear();
        var root = TreeControl.CreateItem();

        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
        {
            StatusLabel.Text = "FmodServer not initialized";
            return;
        }

        var bankIcon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodBank.svg");


        var banks = FmodProjectService.GetAllBanks();
        var totalBanks = 0;

        foreach (var b in banks)
        {
            if (!string.IsNullOrEmpty(filter))
                if (b.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 && 
                    b.Path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

            totalBanks++;

            var item = TreeControl.CreateItem(root);
            item.SetText(0, b.Name);
            if (bankIcon != null)
                item.SetIcon(0, bankIcon);

            var infoParts = new List<string>();
            if (b.EventCount > 0)
                infoParts.Add($"{b.EventCount} event{(b.EventCount == 1 ? "" : "s")}");
            if (b.FileSizeBytes > 0)
                infoParts.Add(FormatFileSize(b.FileSizeBytes));

            var infoStr = infoParts.Count > 0 ? string.Join(" • ", infoParts) : "";
            item.SetText(1, infoStr);
            item.SetTextAlignment(1, HorizontalAlignment.Right);
            item.SetCustomColor(1, new Color(0.7f, 0.7f, 0.7f));

            item.SetTooltipText(0, $"{b.Path}\nGUID: {(string.IsNullOrEmpty(b.Guid) ? "(Not loaded)" : b.Guid)}\nFile: {b.FilePath}");
            item.SetTooltipText(1, item.GetTooltipText(0));

            item.SetMetadata(0, new Dictionary
            {
                ["path"] = b.Path,
                ["guid"] = b.Guid,
                ["name"] = b.Name
            });
        }

        StatusLabel.Text = $"{totalBanks} bank{(totalBanks == 1 ? "" : "s")} found";
    }

    private void HighlightBank(string target)
    {
        var cleanTarget = FmodProjectService.CleanBankName(target);

        var root = TreeControl.GetRoot();
        if (root == null) return;

        var child = root.GetFirstChild();
        while (child != null)
        {
            var meta = child.GetMetadata(0).AsGodotDictionary<string, string>();
            var name = meta.GetValueOrDefault("name", "");
            var path = meta.GetValueOrDefault("path", "");
            var guid = meta.GetValueOrDefault("guid", "");

            if (string.Equals(name, cleanTarget, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, target, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(guid, target, StringComparison.OrdinalIgnoreCase))
            {
                TreeControl.SetSelected(child, 0);
                TreeControl.ScrollToItem(child);
                return;
            }
            child = child.GetNext();
        }
    }

    protected override void OnItemActivated()
    {
        var selected = TreeControl.GetSelected();

        var meta = selected?.GetMetadata(0).AsGodotDictionary();
        if (meta == null ||
            !meta.TryGetValue("path", out var p) ||
            !meta.TryGetValue("guid", out var g) ||
            !meta.TryGetValue("name", out var n)) return;
        BankSelected?.Invoke(p.AsString(), g.AsString(), n.AsString());
        Hide();
    }
}
#endif
