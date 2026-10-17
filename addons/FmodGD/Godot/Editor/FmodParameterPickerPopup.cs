#if TOOLS
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Godot.Collections;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     A popup for picking parameters in the inspector.
/// </summary>
[Tool]
public partial class FmodParameterPickerPopup : FmodPickerPopupBase
{
    public enum ParameterFilterScope
    {
        All,
        EventOnly,
        GlobalOnly
    }

    private readonly List<ParameterFilterScope> _tabScopes = [];
    private string _currentEventPath = "";
    private ParameterFilterScope _currentScope = ParameterFilterScope.All;
    private bool _globalOnlyMode;
    private bool _isSettingUpTabs;

    private TabBar _tabBar = null!;

    protected override string DefaultTitle => "Select FMOD Parameter";

    protected override Vector2I DefaultPopupSize => new(460, 460);

    protected override string FilterPlaceholderText => "Search parameters...";

    public event Action<string, string, bool>? ParameterSelected; // (Name, ID, IsGlobal)

    protected override void ConfigureTree(Tree tree)
    {
        tree.Columns = 2;
        tree.SetColumnExpand(0, true);
        tree.SetColumnExpand(1, false);
        tree.SetColumnCustomMinimumWidth(1, 160);
    }

    protected override void OnSetupHeader(VBoxContainer rootVBox)
    {
        _tabBar = new TabBar
        {
            ClipTabs = false,
            FocusMode = Control.FocusModeEnum.None
        };
        _tabBar.TabChanged += OnTabChanged;
        rootVBox.AddChild(_tabBar);
    }

    public void ShowPicker(Vector2 screenPosition, string currentParam = "", string eventPath = "",
        bool globalOnly = false)
    {
        _currentEventPath = eventPath;
        _globalOnlyMode = globalOnly;

        SetupTabs();

        PopulateTree(FilterInput?.Text ?? "");

        if (!string.IsNullOrEmpty(currentParam)) HighlightParameter(currentParam);

        ShowPickerBase(screenPosition);
    }

    private void SetupTabs()
    {
        _isSettingUpTabs = true;
        try
        {
            _tabScopes.Clear();
            _tabBar.ClearTabs();

            var globalParams = FmodProjectService.GetAllGlobalParameters();
            var globalCount = globalParams.Count;

            if (_globalOnlyMode)
            {
                _tabScopes.Add(ParameterFilterScope.GlobalOnly);
                _tabBar.AddTab($"Global ({globalCount})");
                _tabBar.SetTabTooltip(0, "Global parameters (controlled via FmodServer)");
                _currentScope = ParameterFilterScope.GlobalOnly;
                _tabBar.CurrentTab = 0;
                return;
            }

            var allParams = FmodProjectService.GetAllProjectParameters();
            var allCount = allParams.Count;

            var hasEventContext = !string.IsNullOrEmpty(_currentEventPath);
            var eventCount = 0;
            if (hasEventContext)
            {
                var eventParams = FmodProjectService.GetEventParameters(_currentEventPath);
                eventCount = eventParams.Count;

                _tabScopes.Add(ParameterFilterScope.EventOnly);
                var eventTabIdx = _tabScopes.Count - 1;
                _tabBar.AddTab($"This Event ({eventCount})");
                _tabBar.SetTabTooltip(eventTabIdx, $"Parameters assigned to {_currentEventPath}");
            }

            _tabScopes.Add(ParameterFilterScope.All);
            var allTabIdx = _tabScopes.Count - 1;
            _tabBar.AddTab($"All Parameters ({allCount})");
            _tabBar.SetTabTooltip(allTabIdx, "All parameters across the entire FMOD project");

            _tabScopes.Add(ParameterFilterScope.GlobalOnly);
            var globalTabIdx = _tabScopes.Count - 1;
            _tabBar.AddTab($"Global ({globalCount})");
            _tabBar.SetTabTooltip(globalTabIdx, "Global parameters (check 'Is Global' in FMOD Studio Presets)");

            if (hasEventContext && eventCount > 0)
            {
                _currentScope = ParameterFilterScope.EventOnly;
                _tabBar.CurrentTab = 0;
            }
            else
            {
                _currentScope = ParameterFilterScope.All;
                _tabBar.CurrentTab = allTabIdx;
            }
        }
        finally
        {
            _isSettingUpTabs = false;
        }
    }

    private void OnTabChanged(long tabIdx)
    {
        if (_isSettingUpTabs) return;
        if (tabIdx < 0 || tabIdx >= _tabScopes.Count) return;

        _currentScope = _tabScopes[(int)tabIdx];
        PopulateTree(FilterInput?.Text ?? "");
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

        var localIcon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodParameterTrigger.svg");
        var globalIcon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodGlobalParameterTrigger.svg");

        List<FmodParameterMetadata> parameters;
        if (_currentScope == ParameterFilterScope.GlobalOnly || _globalOnlyMode)
            parameters = FmodProjectService.GetAllGlobalParameters();
        else if (_currentScope == ParameterFilterScope.EventOnly && !string.IsNullOrEmpty(_currentEventPath))
            parameters = FmodProjectService.GetEventParameters(_currentEventPath);
        else
            parameters = FmodProjectService.GetAllProjectParameters();

        if (parameters.Count == 0)
        {
            var emptyItem = TreeControl.CreateItem(root);
            emptyItem.SetSelectable(0, false);
            emptyItem.SetSelectable(1, false);
            emptyItem.SetCustomColor(0, new Color(0.65f, 0.65f, 0.65f));

            if (_currentScope == ParameterFilterScope.GlobalOnly || _globalOnlyMode)
            {
                emptyItem.SetText(0, "No global parameters found in project");
                emptyItem.SetTooltipText(0,
                    "To create a global parameter:\n1. Open FMOD Studio -> Window -> Presets\n2. Create or select a parameter\n3. Check 'Is Global'\n4. Rebuild banks");
                StatusLabel.Text = "0 global parameters (mark 'Is Global' in FMOD Studio Presets)";
            }
            else if (_currentScope == ParameterFilterScope.EventOnly)
            {
                emptyItem.SetText(0, "No parameters assigned to this event");
                emptyItem.SetTooltipText(0,
                    $"Event: {_currentEventPath}\nThis event does not have any local parameters attached in FMOD Studio.\nSwitch to 'All Parameters' to select a project parameter.");
                StatusLabel.Text = $"0 event parameters for {Path.GetFileName(_currentEventPath)}";
            }
            else
            {
                emptyItem.SetText(0, "No parameters found in FMOD project");
                StatusLabel.Text = "0 parameters found in project";
            }

            return;
        }

        var totalCount = 0;
        foreach (var p in parameters)
        {
            if (!string.IsNullOrEmpty(filter))
                if (p.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    p.Id.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (p.Labels == null || !MatchesAnyLabel(p.Labels, filter)))
                    continue;

            totalCount++;

            var item = TreeControl.CreateItem(root);
            item.SetText(0, p.Name);
            if (p.IsGlobal)
            {
                if (globalIcon != null) item.SetIcon(0, globalIcon);
            }
            else
            {
                if (localIcon != null) item.SetIcon(0, localIcon);
            }

            // Column 1: Info (Range, Type, Scope)
            string rangeStr;
            if (p.IsLabeled && p.Labels != null && p.Labels.Count > 0)
                rangeStr = $"Labeled ({p.Labels.Count})";
            else if (p.IsDiscrete)
                rangeStr = $"[{p.Minimum:0}..{p.Maximum:0}]";
            else
                rangeStr = $"[{p.Minimum:0.##}..{p.Maximum:0.##}]";

            if (p.IsGlobal) rangeStr += " • Global";

            item.SetText(1, rangeStr);
            item.SetTextAlignment(1, HorizontalAlignment.Right);
            item.SetCustomColor(1, new Color(0.7f, 0.7f, 0.7f));

            // Tooltip
            var tooltipLines = new List<string>
            {
                $"{p.Name} (ID: {p.Id})",
                $"Scope: {(p.IsGlobal ? "Global Parameter" : !string.IsNullOrEmpty(p.EventPath) ? $"Event: {p.EventPath}" : "Event Local")}",
                $"Range: [{p.Minimum} .. {p.Maximum}] (Default: {p.DefaultValue})",
                $"Type: {p.TypeString}"
            };
            if (p.IsLabeled && p.Labels != null && p.Labels.Count > 0)
            {
                tooltipLines.Add("Labels:");
                for (var i = 0; i < p.Labels.Count; i++) tooltipLines.Add($"  {i}: {p.Labels[i]}");
            }

            var fullTooltip = string.Join("\n", tooltipLines);
            item.SetTooltipText(0, fullTooltip);
            item.SetTooltipText(1, fullTooltip);

            item.SetMetadata(0, new Dictionary
            {
                ["name"] = p.Name,
                ["id"] = p.Id,
                ["is_global"] = p.IsGlobal
            });
        }

        if (totalCount == 0 && !string.IsNullOrEmpty(filter))
        {
            var noMatchItem = TreeControl.CreateItem(root);
            noMatchItem.SetSelectable(0, false);
            noMatchItem.SetSelectable(1, false);
            noMatchItem.SetCustomColor(0, new Color(0.65f, 0.65f, 0.65f));
            noMatchItem.SetText(0, $"No parameters matching \"{filter}\"");
            StatusLabel.Text = $"0 parameters matching \"{filter}\"";
            return;
        }

        StatusLabel.Text = $"{totalCount} parameter{(totalCount == 1 ? "" : "s")} found";
        switch (_currentScope)
        {
            case ParameterFilterScope.EventOnly when !string.IsNullOrEmpty(_currentEventPath):
                StatusLabel.Text += $" in {Path.GetFileName(_currentEventPath)}";
                break;
            case ParameterFilterScope.GlobalOnly:
                StatusLabel.Text += " (global scope)";
                break;
        }
    }

    private static bool MatchesAnyLabel(IReadOnlyList<string> labels, string filter)
    {
        foreach (var l in labels)
            if (l.Contains(filter, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private void HighlightParameter(string target)
    {
        var root = TreeControl.GetRoot();
        if (root == null) return;

        var child = root.GetFirstChild();
        while (child != null)
        {
            var meta = child.GetMetadata(0).AsGodotDictionary<string, string>();
            var name = meta.GetValueOrDefault("name", "");
            var id = meta.GetValueOrDefault("id", "");

            if (string.Equals(name, target, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, target, StringComparison.OrdinalIgnoreCase))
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
        if (selected == null) return;

        var meta = selected.GetMetadata(0).AsGodotDictionary();
        if (meta.TryGetValue("name", out var n) &&
            meta.TryGetValue("id", out var i) &&
            meta.TryGetValue("is_global", out var g))
        {
            ParameterSelected?.Invoke(n.AsString(), i.AsString(), g.AsBool());
            Hide();
        }
    }
}
#endif