#if TOOLS
using System;
using System.Collections.Generic;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;
using Array = Godot.Collections.Array;
using Dictionary = Godot.Collections.Dictionary;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     A FMOD Studio project window explorer window 
/// </summary>
[Tool]
public partial class FmodProjectExplorer : AcceptDialog
{
    private const string MetadataSection = "dialog_bounds";
    private const string MetadataKey = "fmod_project_explorer";

    private readonly Dictionary<string, ParameterLiveControl> _paramControls = new();

    private Texture2D? _bankIcon;
    private PopupMenu _contextMenu = null!;
    private Dictionary? _contextMenuMetadata;
    private ScrollContainer _detailsScroll = null!;
    private VBoxContainer _detailsVBox = null!;
    private Texture2D? _eventIcon;

    private LineEdit? _filterInput;
    private Texture2D? _folderIcon;
    private bool _isPreviewPaused;
    private Button? _playBtn;

    private FmodEventInstance? _previewInstance;
    private FmodProjectTree _projectTree = null!;
    private string? _selectedEventPath;
    private HSplitContainer _split = null!;
    private Button? _stopBtn;

    private static Control? GetEditorBaseControl()
    {
        try
        {
            return Engine.IsEditorHint()
                ? EditorInterface.Singleton?.GetBaseControl()
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static float GetEditorScale()
    {
        return Engine.IsEditorHint() ? EditorInterface.Singleton?.GetEditorScale() ?? 1.0f : 1.0f;
    }

    private static Color GetEditorThemeColor(string colorName, Color fallback)
    {
        var ctrl = GetEditorBaseControl();
        if (ctrl != null && ctrl.HasThemeColor(colorName, "Editor")) return ctrl.GetThemeColor(colorName, "Editor");
        return fallback;
    }

    private static Texture2D? GetEditorThemeIcon(string iconName)
    {
        var ctrl = GetEditorBaseControl();
        return ctrl?.GetThemeIcon(iconName, "EditorIcons");
    }

    public override void _Ready()
    {
        Title = "FMOD Project Explorer";
        OkButtonText = "Close";
        FmodServer.BanksReloaded += OnBanksReloaded;

        _bankIcon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodBank.svg");
        _eventIcon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodEvent.svg");
        _folderIcon = GetEditorThemeIcon("Folder");

        var edScale = GetEditorScale();
        MinSize = new Vector2I((int)(650 * edScale), (int)(420 * edScale));

        // Add action buttons to the native AcceptDialog button bar
        var refreshBtn = AddButton("Refresh Banks", false, "refresh");
        refreshBtn.Icon = GetEditorThemeIcon("Reload");

        var generateBtn = AddButton("Generate C# Constants", false, "generate_constants");
        generateBtn.Icon = GetEditorThemeIcon("Script");

        CustomAction += action =>
        {
            if (action == "refresh")
                OnRefreshPressed();
            else if (action == "generate_constants")
                OnGenerateConstantsPressed();
        };

        // Main Layout: SplitContainer
        _split = new HSplitContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        AddChild(_split);

        // Left Panel: Search + Navigation Tree
        var leftVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(200 * edScale, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.28f
        };
        leftVBox.AddThemeConstantOverride("separation", (int)(4 * edScale));
        _split.AddChild(leftVBox);

        _filterInput = new LineEdit
        {
            PlaceholderText = "Filter Events...",
            ClearButtonEnabled = true,
            RightIcon = GetEditorThemeIcon("Search")
        };
        _filterInput.TextChanged += PopulateTree;
        _filterInput.GuiInput += ev =>
        {
            if (ev is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Down })
            {
                _projectTree.GrabFocus();
                GetViewport().SetInputAsHandled();
            }
        };
        leftVBox.AddChild(_filterInput);

        _projectTree = new FmodProjectTree
        {
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            ThemeTypeVariation = "TreeSecondary",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _projectTree.SetColumnExpand(0, true);
        _projectTree.AddThemeConstantOverride("icon_max_width", (int)(16 * edScale));
        _projectTree.AddThemeConstantOverride("indentation", (int)(16 * edScale));
        _projectTree.AddThemeConstantOverride("draw_guides", 1);
        _projectTree.ItemSelected += OnItemSelected;
        _projectTree.ItemActivated += OnItemActivated;
        _projectTree.ItemMouseSelected += OnTreeItemMouseSelected;
        leftVBox.AddChild(_projectTree);

        // Right Panel: Details Scroll Container (standard Godot container hierarchy)
        _detailsScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(280 * edScale, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.72f,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        _split.AddChild(_detailsScroll);

        _detailsVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _detailsVBox.AddThemeConstantOverride("separation", (int)(14 * edScale));
        _detailsScroll.AddChild(_detailsVBox);

        // Context Menu
        _contextMenu = new PopupMenu();
        _contextMenu.IdPressed += OnContextMenuIdPressed;
        AddChild(_contextMenu);

        // Dialog Close Signals
        Confirmed += OnDialogClosed;
        Canceled += OnDialogClosed;
        CloseRequested += OnDialogClosed;

        // Initial setup
        PopulateTree();
        ShowEmptyState();
        RestoreDialogBounds();
    }

    public override void _Notification(int what)
    {
        base._Notification(what);
        if (what == NotificationThemeChanged)
        {
            _bankIcon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodBank.svg");
            _eventIcon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodEvent.svg");
            _folderIcon = GetEditorThemeIcon("Folder");
            if (_filterInput != null && IsInstanceValid(_filterInput))
                _filterInput.RightIcon = GetEditorThemeIcon("Search");
            UpdateTransportButtonStates();
        }
        else if (what == NotificationVisibilityChanged)
        {
            if (IsVisible())
            {
                RestoreDialogBounds();
                _filterInput?.GrabFocus();
            }
            else
            {
                StopPreview();
                SaveDialogBounds();
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        base._UnhandledInput(@event);
        if (_filterInput?.HasFocus() == true) return;
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Space })
        {
            if (_previewInstance is { IsDisposed: false, IsValid: true })
            {
                TogglePausePreview();
                GetViewport().SetInputAsHandled();
            }
            else if (!string.IsNullOrEmpty(_selectedEventPath))
            {
                PlayPreview(_selectedEventPath);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private void RestoreDialogBounds()
    {
        var edScale = GetEditorScale();
        var edSettings = EditorInterface.Singleton?.GetEditorSettings();
        if (edSettings != null)
        {
            var savedRect = edSettings.GetProjectMetadata(MetadataSection, MetadataKey, new Rect2()).AsRect2();
            if (savedRect.Size is { X: > 200, Y: > 200 })
            {
                Position = (Vector2I)savedRect.Position;
                Size = (Vector2I)savedRect.Size;
            }
            else
            {
                Size = new Vector2I((int)(920 * edScale), (int)(580 * edScale));
            }

            var savedSplit = edSettings.GetProjectMetadata(MetadataSection, MetadataKey + "_split_offset", 0).AsInt32();
            if (savedSplit != 0 && IsInstanceValid(_split)) _split.SplitOffsets = [savedSplit];
            return;
        }

        Size = new Vector2I((int)(920 * edScale), (int)(580 * edScale));
    }

    private void SaveDialogBounds()
    {
        if (Size is not { X: > 200, Y: > 200 }) return;

        var edSettings = EditorInterface.Singleton?.GetEditorSettings();
        edSettings?.SetProjectMetadata(MetadataSection, MetadataKey, new Rect2(Position, Size));
        if (IsInstanceValid(_split))
        {
            var offsets = _split.SplitOffsets;
            if (offsets is { Length: > 0 })
                edSettings?.SetProjectMetadata(MetadataSection, MetadataKey + "_split_offset", offsets[0]);
        }
    }

    private void PopulateTree(string filter = "")
    {
        _projectTree.Clear();
        var root = _projectTree.CreateItem();

        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
        {
            ShowWarning("FmodServer is not active. Make sure the FmodGD plugin is enabled.");
            return;
        }

        var isFiltering = !string.IsNullOrWhiteSpace(filter);
        var bankHierarchy = FmodProjectService.GetBankHierarchy();

        foreach (var bankMeta in bankHierarchy)
        {
            var bankMatches = isFiltering && bankMeta.BankName.Contains(filter, StringComparison.OrdinalIgnoreCase);
            TreeItem? bankItem = null;

            if (bankMatches)
            {
                bankItem = _projectTree.CreateItem(root);
                bankItem.SetText(0, bankMeta.BankName);
                bankItem.SetIcon(0, _bankIcon);
                bankItem.SetMetadata(0, new Dictionary
                {
                    ["type"] = "bank",
                    ["guid"] = bankMeta.Guid.ToFormattedString(),
                    ["path"] = bankMeta.Path,
                    ["name"] = bankMeta.BankName,
                    ["event_count"] = bankMeta.Events.Count
                });
            }

            var bankDirNodes = new Dictionary<string, TreeItem>();

            foreach (var ev in bankMeta.Events)
            {
                var matches = bankMatches || !isFiltering;
                if (!matches)
                    matches = ev.EventName.Contains(filter, StringComparison.OrdinalIgnoreCase)
                              || ev.Path.Contains(filter, StringComparison.OrdinalIgnoreCase);

                if (!matches) continue;

                if (bankItem == null)
                {
                    bankItem = _projectTree.CreateItem(root);
                    bankItem.SetText(0, bankMeta.BankName);
                    bankItem.SetIcon(0, _bankIcon);
                    bankItem.SetMetadata(0, new Dictionary
                    {
                        ["type"] = "bank",
                        ["guid"] = bankMeta.Guid.ToFormattedString(),
                        ["path"] = bankMeta.Path,
                        ["name"] = bankMeta.BankName,
                        ["event_count"] = bankMeta.Events.Count
                    });
                }

                var currentParent = bankItem;
                var currentPath = "";

                for (var i = 0; i < ev.PathParts.Length - 1; i++)
                {
                    var part = ev.PathParts[i];
                    currentPath = string.IsNullOrEmpty(currentPath) ? part : $"{currentPath}/{part}";

                    if (!bankDirNodes.TryGetValue(currentPath, out var dirItem))
                    {
                        dirItem = _projectTree.CreateItem(currentParent);
                        dirItem.SetText(0, part);
                        dirItem.SetIcon(0, _folderIcon ?? GetEditorThemeIcon("Folder"));
                        dirItem.SetSelectable(0, true);
                        if (isFiltering) dirItem.Collapsed = false;
                        bankDirNodes[currentPath] = dirItem;
                    }

                    currentParent = dirItem;
                }

                var eventItem = _projectTree.CreateItem(currentParent);
                eventItem.SetText(0, ev.EventName);
                eventItem.SetIcon(0, _eventIcon);

                var eventMetaDict = new Dictionary
                {
                    ["type"] = "event",
                    ["guid"] = ev.Guid.ToFormattedString(),
                    ["path"] = ev.Path,
                    ["name"] = ev.EventName,
                    ["bank"] = bankMeta.BankName
                };

                var paramsArray = new Array();
                var paramList = FmodProjectService.GetEventParameters(ev.Description);
                foreach (var param in paramList)
                {
                    var labelsArray = new Array();
                    foreach (var l in param.Labels) labelsArray.Add(l);

                    paramsArray.Add(new Dictionary
                    {
                        ["name"] = param.Name,
                        ["id"] = param.Id,
                        ["min"] = param.Minimum,
                        ["max"] = param.Maximum,
                        ["default"] = param.DefaultValue,
                        ["type"] = param.TypeString,
                        ["is_global"] = param.IsGlobal,
                        ["is_discrete"] = param.IsDiscrete,
                        ["is_labeled"] = param.IsLabeled,
                        ["labels"] = labelsArray
                    });
                }

                eventMetaDict["parameters"] = paramsArray;
                eventItem.SetMetadata(0, eventMetaDict);
            }

            if (bankItem != null) bankItem.Collapsed = false;
        }
    }

    private void OnTreeItemMouseSelected(Vector2 mousePos, long mouseButtonIndex)
    {
        if ((MouseButton)mouseButtonIndex != MouseButton.Right) return;

        var item = _projectTree.GetItemAtPosition(mousePos);
        if (item == null) return;

        item.Select(0);

        var variantMeta = item.GetMetadata(0);
        if (variantMeta.VariantType == Variant.Type.Nil) return;
        var meta = variantMeta.AsGodotDictionary();
        var type = meta.ContainsKey("type") ? meta["type"].AsString() : "";

        _contextMenu.Clear();

        if (type == "event")
        {
            _contextMenu.AddIconItem(GetEditorThemeIcon("ActionCopy"), "Copy Event Path", 1);
            _contextMenu.AddIconItem(GetEditorThemeIcon("ActionCopy"), "Copy Event GUID", 2);
            _contextMenu.AddSeparator();

            var isPlaying = _previewInstance is { IsDisposed: false, IsValid: true };
            if (isPlaying)
                _contextMenu.AddIconItem(GetEditorThemeIcon("Stop"), "Stop Preview", 4);
            else
                _contextMenu.AddIconItem(GetEditorThemeIcon("MainPlay"), "Play Audition", 3);

            _contextMenuMetadata = meta;
        }
        else if (type == "bank")
        {
            _contextMenu.AddIconItem(GetEditorThemeIcon("ActionCopy"), "Copy Bank Path", 10);
            _contextMenu.AddIconItem(GetEditorThemeIcon("ActionCopy"), "Copy Bank GUID", 11);
            _contextMenu.AddSeparator();
            _contextMenu.AddIconItem(GetEditorThemeIcon("Reload"), "Refresh Banks", 12);

            _contextMenuMetadata = meta;
        }
        else
        {
            return;
        }

        _contextMenu.ResetSize();
        _contextMenu.Position = DisplayServer.MouseGetPosition();
        _contextMenu.Popup();
    }

    private void OnContextMenuIdPressed(long id)
    {
        if (_contextMenuMetadata == null) return;
        var path = _contextMenuMetadata.ContainsKey("path") ? _contextMenuMetadata["path"].AsString() : "";
        var guid = _contextMenuMetadata.ContainsKey("guid") ? _contextMenuMetadata["guid"].AsString() : "";

        switch (id)
        {
            case 1: // Copy Event Path
                DisplayServer.ClipboardSet(path);
                break;
            case 2: // Copy Event GUID
                DisplayServer.ClipboardSet(guid);
                break;
            case 3: // Play Audition
                PlayPreview(path);
                break;
            case 4: // Stop Preview
                StopPreview();
                break;
            case 10: // Copy Bank Path
                DisplayServer.ClipboardSet(path);
                break;
            case 11: // Copy Bank GUID
                DisplayServer.ClipboardSet(guid);
                break;
            case 12: // Reload Banks
                OnRefreshPressed();
                break;
        }
    }

    private void OnItemActivated()
    {
        var selected = _projectTree.GetSelected();
        if (selected == null) return;

        var variantMeta = selected.GetMetadata(0);
        if (variantMeta.VariantType == Variant.Type.Nil)
        {
            // Folder node
            selected.Collapsed = !selected.Collapsed;
            return;
        }

        var meta = variantMeta.AsGodotDictionary();
        var type = meta.ContainsKey("type") ? meta["type"].AsString() : "";
        if (type == "event")
        {
            var path = meta.ContainsKey("path") ? meta["path"].AsString() : "";
            if (!string.IsNullOrEmpty(path))
            {
                if (_previewInstance is { IsDisposed: false, IsValid: true })
                    TogglePausePreview();
                else
                    PlayPreview(path);
            }
        }
        else if (type == "bank")
        {
            selected.Collapsed = !selected.Collapsed;
        }
    }

    private void OnItemSelected()
    {
        StopPreview();
        _paramControls.Clear();

        var selected = _projectTree.GetSelected();
        if (selected == null)
        {
            ShowEmptyState();
            return;
        }

        var variantMeta = selected.GetMetadata(0);
        if (variantMeta.VariantType == Variant.Type.Nil)
        {
            ShowFolderDetails(selected.GetText(0));
            return;
        }

        var meta = variantMeta.AsGodotDictionary();
        var type = meta.ContainsKey("type") ? meta["type"].AsString() : "";

        if (type == "event")
            ShowEventDetails(meta);
        else if (type == "bank")
            ShowBankDetails(meta);
        else
            ShowEmptyState();
    }

    private void ShowEmptyState()
    {
        ClearChildren(_detailsVBox);
        var edScale = GetEditorScale();
        var centerVBox = new VBoxContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        centerVBox.AddThemeConstantOverride("separation", (int)(8 * edScale));

        var iconRect = new TextureRect
        {
            Texture = GetEditorThemeIcon("AudioStreamPlayer"),
            StretchMode = TextureRect.StretchModeEnum.KeepCentered,
            CustomMinimumSize = new Vector2(0, 48 * edScale),
            Modulate = new Color(1, 1, 1, 0.3f)
        };
        centerVBox.AddChild(iconRect);

        var label = new Label
        {
            Text = "Select a bank or event to inspect details and audition.",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        label.Modulate = new Color(1, 1, 1, 0.5f);
        centerVBox.AddChild(label);

        _detailsVBox.AddChild(centerVBox);
    }

    private void CreateHeader(Texture2D? icon, string title, string subtitle, float iconSize)
    {
        var edScale = GetEditorScale();
        var headerHBox = new HBoxContainer();
        headerHBox.AddThemeConstantOverride("separation", (int)(12 * edScale));
        _detailsVBox.AddChild(headerHBox);

        var iconRect = new TextureRect
        {
            Texture = icon,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(iconSize, iconSize),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        headerHBox.AddChild(iconRect);

        var titleVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        headerHBox.AddChild(titleVBox);

        var nameLabel = new Label { Text = title, ThemeTypeVariation = "HeaderSmall" };
        titleVBox.AddChild(nameLabel);

        var typeSubLabel = new Label { Text = subtitle };
        typeSubLabel.Modulate = new Color(1, 1, 1, 0.65f);
        titleVBox.AddChild(typeSubLabel);
    }

    private void ShowFolderDetails(string folderName)
    {
        ClearChildren(_detailsVBox);
        var edScale = GetEditorScale();
        CreateHeader(_folderIcon ?? GetEditorThemeIcon("Folder"), folderName, "Event Category / Folder", 28 * edScale);
    }

    private void ShowBankDetails(Dictionary meta)
    {
        ClearChildren(_detailsVBox);
        var edScale = GetEditorScale();

        var name = meta.ContainsKey("name") ? meta["name"].AsString() : "";
        var path = meta.ContainsKey("path") ? meta["path"].AsString() : "";
        var guid = meta.ContainsKey("guid") ? meta["guid"].AsString() : "";
        var eventCount = meta.ContainsKey("event_count") ? meta["event_count"].AsInt32() : 0;

        CreateHeader(_bankIcon, name, "FMOD Studio Bank", 32 * edScale);

        // 2. Information Section
        var infoSection = new VBoxContainer();
        infoSection.AddThemeConstantOverride("separation", (int)(8 * edScale));
        _detailsVBox.AddChild(infoSection);

        var infoTitle = new Label { Text = "Bank Information", ThemeTypeVariation = "HeaderSmall" };
        infoSection.AddChild(infoTitle);

        var propVBox = new VBoxContainer();
        propVBox.AddThemeConstantOverride("separation", (int)(6 * edScale));
        infoSection.AddChild(propVBox);

        AddPropertyRow(propVBox, "Path", path, path);
        AddPropertyRow(propVBox, "GUID", guid, guid);
        AddPropertyRow(propVBox, "Events", eventCount.ToString());
    }

    private void ShowEventDetails(Dictionary meta)
    {
        ClearChildren(_detailsVBox);
        var edScale = GetEditorScale();

        var path = meta.ContainsKey("path") ? meta["path"].AsString() : "";
        var guid = meta.ContainsKey("guid") ? meta["guid"].AsString() : "";
        var bank = meta.ContainsKey("bank") ? meta["bank"].AsString() : "";
        var eventName = meta.ContainsKey("name") ? meta["name"].AsString() :
            path.Contains('/') ? path[(path.LastIndexOf('/') + 1)..] : path;

        _selectedEventPath = path;

        CreateHeader(_eventIcon, eventName, "FMOD Studio Event", 32 * edScale);

        // 2. Event Information Section
        var infoSection = new VBoxContainer();
        infoSection.AddThemeConstantOverride("separation", (int)(8 * edScale));
        _detailsVBox.AddChild(infoSection);

        var infoTitle = new Label { Text = "Event Information", ThemeTypeVariation = "HeaderSmall" };
        infoSection.AddChild(infoTitle);

        var propVBox = new VBoxContainer();
        propVBox.AddThemeConstantOverride("separation", (int)(6 * edScale));
        infoSection.AddChild(propVBox);

        AddPropertyRow(propVBox, "Path", path, path);
        AddPropertyRow(propVBox, "GUID", guid, guid);
        if (!string.IsNullOrEmpty(bank))
            AddPropertyRow(propVBox, "Bank", bank);

        var hasParams = meta.ContainsKey("parameters");
        Array? paramsArray = null;
        if (hasParams)
        {
            paramsArray = meta["parameters"].AsGodotArray();
            if (paramsArray.Count == 0) hasParams = false;
        }

        // 3. Parameter List Section (shown ABOVE Audition)
        if (hasParams && paramsArray != null)
        {
            var specSection = new VBoxContainer();
            specSection.AddThemeConstantOverride("separation", (int)(8 * edScale));
            _detailsVBox.AddChild(specSection);

            var specTitle = new Label { Text = "Parameter List", ThemeTypeVariation = "HeaderSmall" };
            specSection.AddChild(specTitle);

            BuildParameterSpecTree(specSection, paramsArray);
        }

        // 4. Audition Section
        var auditionSection = new VBoxContainer();
        auditionSection.AddThemeConstantOverride("separation", (int)(8 * edScale));
        _detailsVBox.AddChild(auditionSection);

        var auditionTitle = new Label { Text = "Audition", ThemeTypeVariation = "HeaderSmall" };
        auditionSection.AddChild(auditionTitle);

        var transportMargin = new MarginContainer();
        transportMargin.AddThemeConstantOverride("margin_left", (int)(4 * edScale));
        auditionSection.AddChild(transportMargin);

        var transportHBox = new HBoxContainer();
        transportHBox.AddThemeConstantOverride("separation", (int)(8 * edScale));
        transportMargin.AddChild(transportHBox);

        _playBtn = new Button
        {
            Icon = GetEditorThemeIcon("MainPlay"),
            Text = "Play",
            TooltipText = "Play / Pause Preview (Space)",
            FocusMode = Control.FocusModeEnum.None
        };
        _playBtn.Pressed += () =>
        {
            if (_previewInstance is { IsDisposed: false, IsValid: true })
                TogglePausePreview();
            else if (!string.IsNullOrEmpty(_selectedEventPath))
                PlayPreview(_selectedEventPath);
        };
        transportHBox.AddChild(_playBtn);

        _stopBtn = new Button
        {
            Icon = GetEditorThemeIcon("Stop"),
            Text = "Stop",
            TooltipText = "Stop Preview",
            Disabled = true,
            FocusMode = Control.FocusModeEnum.None
        };
        _stopBtn.Pressed += StopPreview;
        transportHBox.AddChild(_stopBtn);

        // 5. Live Parameters Section (if parameters exist)
        if (hasParams && paramsArray != null)
        {
            var paramsSection = new VBoxContainer();
            paramsSection.AddThemeConstantOverride("separation", (int)(8 * edScale));
            _detailsVBox.AddChild(paramsSection);

            var paramsTitle = new Label { Text = "Parameters", ThemeTypeVariation = "HeaderSmall" };
            paramsSection.AddChild(paramsTitle);

            var liveParamsVBox = new VBoxContainer();
            liveParamsVBox.AddThemeConstantOverride("separation", (int)(6 * edScale));
            paramsSection.AddChild(liveParamsVBox);

            foreach (var pVal in paramsArray)
            {
                var pMeta = pVal.AsGodotDictionary();
                BuildLiveParameterControl(liveParamsVBox, pMeta);
            }
        }
    }

    private void AddPropertyRow(VBoxContainer parent, string labelText, string valueText, string? copyText = null)
    {
        var edScale = GetEditorScale();
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", (int)(8 * edScale));
        parent.AddChild(row);

        var label = new Label
        {
            Text = labelText,
            CustomMinimumSize = new Vector2(70 * edScale, 0),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        label.Modulate = new Color(1, 1, 1, 0.65f);
        row.AddChild(label);

        var lineEdit = new LineEdit
        {
            Text = valueText,
            Editable = false,
            SelectingEnabled = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CaretColumn = 0
        };
        row.AddChild(lineEdit);

        if (!string.IsNullOrEmpty(copyText))
        {
            var copyBtn = new Button
            {
                Icon = GetEditorThemeIcon("ActionCopy"),
                Flat = true,
                TooltipText = $"Copy {labelText}",
                FocusMode = Control.FocusModeEnum.None
            };
            copyBtn.Pressed += () => DisplayServer.ClipboardSet(copyText);
            row.AddChild(copyBtn);
        }
    }

    private void BuildLiveParameterControl(VBoxContainer parent, Dictionary pMeta)
    {
        var edScale = GetEditorScale();
        var pName = pMeta["name"].AsString();
        var min = pMeta["min"].AsSingle();
        var max = pMeta["max"].AsSingle();
        var def = pMeta["default"].AsSingle();
        var isGlobal = pMeta.ContainsKey("is_global") && pMeta["is_global"].AsBool();
        var isDiscrete = pMeta.ContainsKey("is_discrete") && pMeta["is_discrete"].AsBool();
        var isLabeled = pMeta.ContainsKey("is_labeled") && pMeta["is_labeled"].AsBool();
        var labels = pMeta.ContainsKey("labels") ? pMeta["labels"].AsGodotArray() : null;

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", (int)(8 * edScale));
        parent.AddChild(row);

        var nameLabel = new Label
        {
            Text = isGlobal ? $"{pName} (Global)" : pName,
            CustomMinimumSize = new Vector2(140 * edScale, 0),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            ClipText = true,
            TooltipText = isGlobal ? $"{pName} (Global Parameter)" : pName
        };
        nameLabel.Modulate = isGlobal 
            ? new Color(0.4f, 0.75f, 1.0f) 
            : new Color(1, 1, 1, 0.85f);
        
        row.AddChild(nameLabel);

        if (isLabeled && labels is { Count: > 0 })
        {
            var opt = new OptionButton
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                FocusMode = Control.FocusModeEnum.None
            };
            for (var i = 0; i < labels.Count; i++) opt.AddItem(labels[i].AsString(), i);
            var defIdx = Mathf.Clamp((int)Math.Round(def), 0, labels.Count - 1);
            opt.Select(defIdx);

            var paramCaptured = pName;
            var isGlobalCaptured = isGlobal;
            opt.ItemSelected += idx => { SetParameterValue(paramCaptured, idx, isGlobalCaptured); };
            row.AddChild(opt);

            var revertBtn = new Button
            {
                Icon = GetEditorThemeIcon("Reload"),
                Flat = true,
                TooltipText = "Reset to default value",
                FocusMode = Control.FocusModeEnum.None
            };
            revertBtn.Pressed += () =>
            {
                opt.Select(defIdx);
                SetParameterValue(paramCaptured, def, isGlobalCaptured);
            };
            row.AddChild(revertBtn);

            _paramControls[pName] = new ParameterLiveControl
            {
                IsGlobal = isGlobal,
                IsLabeled = true,
                OptionButton = opt,
                DefaultValue = def
            };
        }
        else
        {
            var slider = new HSlider
            {
                MinValue = min,
                MaxValue = max,
                Value = def,
                Step = isDiscrete ? 1.0 : max - min > 10 ? 1.0 : 0.01,
                Rounded = isDiscrete,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                FocusMode = Control.FocusModeEnum.None
            };

            var valLabel = new Label
            {
                Text = isDiscrete ? ((int)def).ToString() : def.ToString("F2"),
                CustomMinimumSize = new Vector2(45 * edScale, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            };
            valLabel.Modulate = new Color(1, 1, 1, 0.85f);

            var paramCaptured = pName;
            var isGlobalCaptured = isGlobal;
            slider.ValueChanged += v =>
            {
                valLabel.Text = isDiscrete ? ((int)v).ToString() : ((float)v).ToString("F2");
                SetParameterValue(paramCaptured, (float)v, isGlobalCaptured);
            };

            row.AddChild(slider);
            row.AddChild(valLabel);

            var revertBtn = new Button
            {
                Icon = GetEditorThemeIcon("Reload"),
                Flat = true,
                TooltipText = "Reset to default value",
                FocusMode = Control.FocusModeEnum.None
            };
            revertBtn.Pressed += () =>
            {
                slider.Value = def;
                valLabel.Text = isDiscrete ? ((int)def).ToString() : def.ToString("F2");
                SetParameterValue(paramCaptured, def, isGlobalCaptured);
            };
            row.AddChild(revertBtn);

            _paramControls[pName] = new ParameterLiveControl
            {
                IsGlobal = isGlobal,
                IsLabeled = false,
                Slider = slider,
                ValueLabel = valLabel,
                DefaultValue = def,
                IsDiscrete = isDiscrete
            };
        }
    }

    private void SetParameterValue(string paramName, float val, bool isGlobal)
    {
        if (isGlobal)
            try
            {
                FmodServer.Parameters.Set(paramName, val);
            }
            catch (FmodException)
            {
            }
        else if (_previewInstance is { IsDisposed: false, IsValid: true })
            try
            {
                _previewInstance.SetParameterByName(paramName, val);
            }
            catch (FmodException)
            {
            }
    }

    private void BuildParameterSpecTree(VBoxContainer parent, Array paramsArray)
    {
        var edScale = GetEditorScale();
        var tree = new Tree
        {
            ThemeTypeVariation = "TreeTable",
            Columns = 5,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row
        };
        tree.SetColumnTitlesVisible(true);

        tree.SetColumnTitle(0, "Name");
        tree.SetColumnTitle(1, "Type");
        tree.SetColumnTitle(2, "Range / Labels");
        tree.SetColumnTitle(3, "Default");
        tree.SetColumnTitle(4, "ID");

        tree.SetColumnTitleAlignment(0, HorizontalAlignment.Left);
        tree.SetColumnTitleAlignment(1, HorizontalAlignment.Left);
        tree.SetColumnTitleAlignment(2, HorizontalAlignment.Left);
        tree.SetColumnTitleAlignment(3, HorizontalAlignment.Left);
        tree.SetColumnTitleAlignment(4, HorizontalAlignment.Left);

        tree.SetColumnExpand(0, true);
        tree.SetColumnExpand(1, false);
        tree.SetColumnExpand(2, true);
        tree.SetColumnExpand(3, false);
        tree.SetColumnExpand(4, false);

        tree.SetColumnCustomMinimumWidth(1, (int)(80 * edScale));
        tree.SetColumnCustomMinimumWidth(3, (int)(70 * edScale));
        tree.SetColumnCustomMinimumWidth(4, (int)(120 * edScale));

        var rowHeight = (int)(26 * edScale);
        var targetHeight = Math.Min(180 * edScale, (paramsArray.Count + 1) * rowHeight + 10);
        tree.CustomMinimumSize = new Vector2(0, targetHeight);

        var root = tree.CreateItem();

        foreach (var pVal in paramsArray)
        {
            var pMeta = pVal.AsGodotDictionary();
            var item = tree.CreateItem(root);

            var pName = pMeta["name"].AsString();
            var pId = pMeta.ContainsKey("id") ? pMeta["id"].AsString() : "";
            var pType = pMeta["type"].AsString();
            var min = pMeta["min"].AsSingle();
            var max = pMeta["max"].AsSingle();
            var def = pMeta["default"].AsSingle();
            var isDiscrete = pMeta.ContainsKey("is_discrete") && pMeta["is_discrete"].AsBool();
            var isLabeled = pMeta.ContainsKey("is_labeled") && pMeta["is_labeled"].AsBool();
            var labels = pMeta.ContainsKey("labels") ? pMeta["labels"].AsGodotArray() : null;

            string rangeStr;
            if (isLabeled && labels is { Count: > 0 })
            {
                var labelStrings = new List<string>();
                foreach (var l in labels) labelStrings.Add(l.AsString());
                rangeStr = string.Join(", ", labelStrings);
            }
            else if (isDiscrete)
            {
                rangeStr = $"{(int)min} .. {(int)max}";
            }
            else
            {
                rangeStr = $"{min:F2} .. {max:F2}";
            }

            string defStr;
            if (isLabeled && labels is { Count: > 0 })
            {
                var defIdx = Mathf.Clamp((int)Math.Round(def), 0, labels.Count - 1);
                defStr = labels[defIdx].AsString();
            }
            else
            {
                defStr = isDiscrete ? ((int)def).ToString() : def.ToString("F2");
            }

            item.SetText(0, pName);
            item.AddButton(0, GetEditorThemeIcon("ActionCopy"), 0, false, "Copy Parameter Name");
            item.SetText(1, pType);
            item.SetText(2, rangeStr);
            item.SetText(3, defStr);
            item.SetText(4, pId);

            if (!string.IsNullOrEmpty(pId))
                item.AddButton(4, GetEditorThemeIcon("ActionCopy"), 0, false, "Copy Parameter ID");
        }

        tree.ButtonClicked += (item, col, _, _) =>
        {
            if (item == null) return;
            switch (col)
            {
                case 0:
                {
                    var nameText = item.GetText(0);
                    if (!string.IsNullOrEmpty(nameText)) DisplayServer.ClipboardSet(nameText);
                    break;
                }
                case 4:
                {
                    var idText = item.GetText(4);
                    if (!string.IsNullOrEmpty(idText)) DisplayServer.ClipboardSet(idText);
                    break;
                }
            }
        };

        parent.AddChild(tree);
    }

    private void ShowWarning(string message)
    {
        ClearChildren(_detailsVBox);
        var centerVBox = new VBoxContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        var errorLabel = new Label
        {
            Text = message,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        errorLabel.AddThemeColorOverride("font_color",
            GetEditorThemeColor("warning_color", new Color(1.0f, 0.75f, 0.3f)));
        centerVBox.AddChild(errorLabel);
        _detailsVBox.AddChild(centerVBox);
    }

    private static void ClearChildren(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }
    }

    public override void _Process(double delta)
    {
        if (_previewInstance is { IsDisposed: false })
            try
            {
                if (!_previewInstance.IsValid || _previewInstance.PlaybackState == Fmod.Studio.PlaybackState.Stopped)
                    StopPreview();
            }
            catch
            {
                StopPreview();
            }
    }

    private void StopPreview()
    {
        if (_previewInstance is { IsDisposed: false })
        {
            try
            {
                if (_previewInstance.IsValid) _previewInstance.Stop(Fmod.Studio.StopMode.Immediate);
                _previewInstance.Dispose();
            }
            catch (FmodException)
            {
            }

            _previewInstance = null;
        }

        _isPreviewPaused = false;
        UpdateTransportButtonStates();
    }

    private void PlayPreview(string eventPath)
    {
        StopPreview();
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized) return;

        try
        {
            var desc = FmodServer.Instance.FmodStudioSystem.GetEvent(eventPath);
            _previewInstance = desc.CreateInstance();

            foreach (var kvp in _paramControls)
            {
                var paramVal = kvp.Value.GetCurrentValue();
                if (kvp.Value.IsGlobal)
                    FmodServer.Parameters.Set(kvp.Key, paramVal);
                else
                    _previewInstance.SetParameterByName(kvp.Key, paramVal);
            }

            _previewInstance.Start();
            _isPreviewPaused = false;
            UpdateTransportButtonStates();
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Preview playback failed for '{eventPath}': {ex.Message}");
        }
    }

    private void TogglePausePreview()
    {
        if (_previewInstance is not { IsDisposed: false }) return;
        try
        {
            _isPreviewPaused = !_isPreviewPaused;
            _previewInstance.Paused = _isPreviewPaused;
            UpdateTransportButtonStates();
        }
        catch
        {
            // ignored
        }
    }

    private void UpdateTransportButtonStates()
    {
        var isPlaying = _previewInstance is { IsDisposed: false, IsValid: true };
        if (_playBtn != null && IsInstanceValid(_playBtn))
        {
            if (isPlaying && !_isPreviewPaused)
            {
                _playBtn.Icon = GetEditorThemeIcon("Pause");
                _playBtn.Text = "Pause";
                _playBtn.TooltipText = "Pause Preview (Space)";
            }
            else if (isPlaying && _isPreviewPaused)
            {
                _playBtn.Icon = GetEditorThemeIcon("MainPlay");
                _playBtn.Text = "Resume";
                _playBtn.TooltipText = "Resume Preview (Space)";
            }
            else
            {
                _playBtn.Icon = GetEditorThemeIcon("MainPlay");
                _playBtn.Text = "Play";
                _playBtn.TooltipText = "Play Preview (Space)";
            }
        }

        if (_stopBtn != null && IsInstanceValid(_stopBtn)) _stopBtn.Disabled = !isPlaying;
    }

    private void OnRefreshPressed()
    {
        StopPreview();
        _paramControls.Clear();
        if (FmodServer.Instance != null) FmodServer.Instance.RefreshBanks();
        PopulateTree(_filterInput?.Text ?? "");
        ShowEmptyState();
    }

    private void OnGenerateConstantsPressed()
    {
        var result = FmodCodeGenerator.GenerateConstantsFile();
        if (result.Success)
            FmodDiagnostics.LogInfo(result.Message);
        else
            FmodDiagnostics.LogError(result.Message);
    }

    private void OnDialogClosed()
    {
        StopPreview();
        SaveDialogBounds();
        Hide();
    }

    public override void _ExitTree()
    {
        FmodServer.BanksReloaded -= OnBanksReloaded;
        StopPreview();
        _paramControls.Clear();
    }

    private void OnBanksReloaded()
    {
        if (IsInstanceValid(this))
            CallDeferred(MethodName.PopulateTreeDeferred);
    }

    private void PopulateTreeDeferred()
    {
        if (IsInstanceValid(this))
            PopulateTree(_filterInput?.Text ?? "");
    }

    private sealed class ParameterLiveControl
    {
        public bool IsGlobal { get; init; }
        public bool IsLabeled { get; init; }
        public bool IsDiscrete { get; init; }
        public float DefaultValue { get; init; }
        public HSlider? Slider { get; init; }
        public Label? ValueLabel { get; init; }
        public OptionButton? OptionButton { get; init; }

        public float GetCurrentValue()
        {
            if (IsLabeled && OptionButton != null) return OptionButton.Selected;
            return Slider != null ? (float)Slider.Value : DefaultValue;
        }
    }

    [Tool]
    private partial class FmodProjectTree : Tree
    {
        public override Variant _GetDragData(Vector2 atPosition)
        {
            var item = GetItemAtPosition(atPosition);
            if (item == null) return default;

            var meta = item.GetMetadata(0).AsGodotDictionary();
            if (!meta.TryGetValue("type", out var type))
                return default;

            var typeStr = type.AsString();
            switch (typeStr)
            {
                case "event":
                {
                    var path = meta.TryGetValue("path", out var p) ? p.AsString() : "";
                    var guid = meta.TryGetValue("guid", out var g) ? g.AsString() : "";

                    var preview = new Button
                    {
                        Flat = true,
                        Icon = item.GetIcon(0),
                        Text = item.GetText(0),
                        MouseFilter = MouseFilterEnum.Ignore
                    };
                    SetDragPreview(preview);

                    return new Dictionary
                    {
                        ["type"] = "fmod_event",
                        ["path"] = path,
                        ["guid"] = guid
                    };
                }
                case "bank":
                {
                    var path = meta.TryGetValue("path", out var p) ? p.AsString() : "";
                    var guid = meta.TryGetValue("guid", out var g) ? g.AsString() : "";
                    var name = item.GetText(0);

                    var preview = new Button
                    {
                        Flat = true,
                        Icon = item.GetIcon(0),
                        Text = name,
                        MouseFilter = MouseFilterEnum.Ignore
                    };
                    SetDragPreview(preview);

                    return new Dictionary
                    {
                        ["type"] = "fmod_bank",
                        ["path"] = path,
                        ["guid"] = guid,
                        ["name"] = name
                    };
                }
                default:
                    return default;
            }
        }
    }
}
#endif