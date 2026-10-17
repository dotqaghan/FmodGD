#if TOOLS
using System;
using Addons.FmodGD.Studio;
using Addons.FmodGD.Interop;
using Godot;
using Godot.Collections;
using Array = Godot.Collections.Array;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     A FMOD Studio project window explorer window 
/// </summary>
[Tool]
public partial class FmodProjectExplorer : Window
{
    private FmodProjectTree _projectTree = null!;
    private VBoxContainer _detailsPanel = null!;
    private VBoxContainer _rightPanelVBox = null!;
    private VBoxContainer _topDetailsVBox = null!;

    private FmodEventInstance? _previewInstance;
    private bool _isPreviewPaused;
    private Button? _playBtn;
    private Button? _pauseBtn;
    private Button? _stopBtn;
    private readonly System.Collections.Generic.Dictionary<string, (HSlider Slider, bool IsGlobal)> _paramSliders = new();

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

    private static Color GetEditorThemeColor(string colorName, Color fallback)
    {
        var ctrl = GetEditorBaseControl();
        return ctrl?.GetThemeColor(colorName, "Editor") ?? fallback;
    }

    private static Texture2D? GetEditorThemeIcon(string iconName)
    {
        var ctrl = GetEditorBaseControl();
        return ctrl?.GetThemeIcon(iconName, "EditorIcons");
    }

    public override void _Ready()
    {
        FmodServer.BanksReloaded += OnBanksReloaded;
        Title = "FMOD Project Explorer";
        Size = new Vector2I(1200, 650);
        MinSize = new Vector2I(700, 450);
        WrapControls = false;

        var editorBaseColor = GetEditorThemeColor("base_color", new Color(0.2f, 0.2f, 0.2f));
        var editorDarkColor1 = GetEditorThemeColor("dark_color_1", new Color(0.15f, 0.15f, 0.15f));
        var editorDarkColor2 = GetEditorThemeColor("dark_color_2", new Color(0.12f, 0.12f, 0.12f));

        // Background
        var bg = new Panel();
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        bg.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = editorBaseColor });
        AddChild(bg);

        // Padding
        var margin = new MarginContainer();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 5);
        margin.AddThemeConstantOverride("margin_right", 5);
        margin.AddThemeConstantOverride("margin_top", 5);
        margin.AddThemeConstantOverride("margin_bottom", 15);
        AddChild(margin);

        var mainVBox = new VBoxContainer();
        mainVBox.AddThemeConstantOverride("separation", 15);
        margin.AddChild(mainVBox);

        // Main layout
        var split = new HSplitContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        mainVBox.AddChild(split);

        // Left Panel: Tree
        var leftVBox = new VBoxContainer();
        leftVBox.AddThemeConstantOverride("separation", 2);
        split.AddChild(leftVBox);

        var filterInput = new LineEdit { PlaceholderText = "Filter Items", ClearButtonEnabled = true };
        filterInput.TextChanged += PopulateTree;
        leftVBox.AddChild(filterInput);

        var iconMargin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        iconMargin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        iconMargin.AddThemeConstantOverride("margin_right", 10);
        filterInput.AddChild(iconMargin);

        var searchIcon = new TextureRect
        {
            Texture = GetEditorThemeIcon("Search"),
            StretchMode = TextureRect.StretchModeEnum.KeepCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        iconMargin.AddChild(searchIcon);

        var treePanel = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var treeStyle = new StyleBoxFlat
        {
            BgColor = editorDarkColor2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 5,
            ContentMarginRight = 5,
            ContentMarginTop = 5,
            ContentMarginBottom = 5
        };
        treePanel.AddThemeStyleboxOverride("panel", treeStyle);
        leftVBox.AddChild(treePanel);

        _projectTree = new FmodProjectTree
        {
            CustomMinimumSize = new Vector2(250, 0), HideRoot = true, SelectMode = Tree.SelectModeEnum.Row
        };
        _projectTree.AddThemeConstantOverride("indentation", 20);
        treePanel.AddChild(_projectTree);

        // Right Panel: Details
        var detailsBg = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var detailsStyle = new StyleBoxFlat
        {
            BgColor = editorDarkColor1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 10,
            ContentMarginBottom = 10
        };
        detailsBg.AddThemeStyleboxOverride("panel", detailsStyle);
        split.AddChild(detailsBg);

        _rightPanelVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _rightPanelVBox.AddThemeConstantOverride("separation", 15);
        detailsBg.AddChild(_rightPanelVBox);

        _topDetailsVBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _topDetailsVBox.AddThemeConstantOverride("separation", 15);
        _rightPanelVBox.AddChild(_topDetailsVBox);

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _rightPanelVBox.AddChild(scroll);

        _detailsPanel = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _detailsPanel.AddThemeConstantOverride("separation", 15);
        scroll.AddChild(_detailsPanel);

        // Connect signals
        _projectTree.ItemSelected += OnItemSelected;
        CloseRequested += OnCloseRequested;

        // Populate Tree
        PopulateTree();

        // Bottom Bar
        var bottomBar = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        bottomBar.AddThemeConstantOverride("separation", 20);
        mainVBox.AddChild(bottomBar);

        var refreshBtn = new Button
        {
            Text = "Refresh Banks",
            Icon = GetEditorThemeIcon("Reload"),
            TooltipText = "Reload all FMOD banks from directory"
        };
        refreshBtn.Pressed += OnRefreshPressed;
        bottomBar.AddChild(refreshBtn);

        var generateBtn = new Button
        {
            Text = "Generate C# Constants",
            Icon = GetEditorThemeIcon("Script"),
            TooltipText = "Generate strongly-typed C# constants for all banks and events"
        };
        generateBtn.Pressed += OnGenerateConstantsPressed;
        bottomBar.AddChild(generateBtn);

        var closeBtn = new Button
        {
            Text = "Close",
            Icon = GetEditorThemeIcon("Close"),
            TooltipText = "Close the FMOD Explorer"
        };
        closeBtn.Pressed += Hide;
        bottomBar.AddChild(closeBtn);
    }


    private void PopulateTree(string filter = "")
    {
        _projectTree.Clear();
        var root = _projectTree.CreateItem();

        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
        {
            ShowError("FmodServer is not active. Make sure the FmodGD plugin is enabled.");
            return;
        }

        var editorAccentColor = GetEditorThemeColor("accent_color", new Color(0.3f, 0.6f, 0.9f));
        var bankHierarchy = FmodProjectService.GetBankHierarchy();

        foreach (var bankMeta in bankHierarchy)
        {
            var bankMatches = string.IsNullOrEmpty(filter) ||
                              bankMeta.BankName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
            TreeItem? bankItem = null;

            if (bankMatches)
            {
                bankItem = _projectTree.CreateItem(root);
                bankItem.SetText(0, bankMeta.BankName);
                bankItem.SetIcon(0, GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodBank.svg"));
                bankItem.SetIconModulate(0, editorAccentColor);

                bankItem.SetMetadata(0,
                    new Dictionary { ["type"] = "bank", ["guid"] = bankMeta.Guid.ToFormattedString(), ["path"] = bankMeta.Path });
            }

            var bankDirNodes = new System.Collections.Generic.Dictionary<string, TreeItem>();

            foreach (var ev in bankMeta.Events)
            {
                var matches = bankMatches;
                if (!matches && !string.IsNullOrEmpty(filter))
                    matches = ev.EventName.Contains(filter, StringComparison.OrdinalIgnoreCase)
                              || ev.Path.Contains(filter, StringComparison.OrdinalIgnoreCase);

                if (!matches) continue;

                if (bankItem == null)
                {
                    bankItem = _projectTree.CreateItem(root);
                    bankItem.SetText(0, bankMeta.BankName);
                    bankItem.SetIcon(0, GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodBank.svg"));
                    bankItem.SetIconModulate(0, editorAccentColor);

                    bankItem.SetMetadata(0,
                        new Dictionary
                        {
                            ["type"] = "bank", ["guid"] = bankMeta.Guid.ToFormattedString(), ["path"] = bankMeta.Path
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
                        dirItem.SetIcon(0, GetEditorThemeIcon("Folder"));
                        dirItem.SetIconModulate(0, editorAccentColor);
                        dirItem.SetSelectable(0, false);
                        bankDirNodes[currentPath] = dirItem;
                    }

                    currentParent = dirItem;
                }

                var eventItem = _projectTree.CreateItem(currentParent);
                eventItem.SetText(0, ev.EventName);
                eventItem.SetIcon(0, GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodEvent.svg"));

                var eventMetaDict = new Dictionary
                {
                    ["type"] = "event", ["guid"] = ev.Guid.ToFormattedString(), ["path"] = ev.Path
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
        }
    }

    private void OnRefreshPressed()
    {
        StopPreview();
        _paramSliders.Clear();
        if (FmodServer.Instance != null) FmodServer.Instance.RefreshBanks();
        PopulateTree();
        ClearChildren(_detailsPanel);
    }

    private void OnItemSelected()
    {
        StopPreview();
        _paramSliders.Clear();

        var selected = _projectTree.GetSelected();
        if (selected == null) return;

        var variantMeta = selected.GetMetadata(0);
        if (variantMeta.VariantType == Variant.Type.Nil) return;

        var meta = variantMeta.AsGodotDictionary();

        ClearChildren(_detailsPanel);
        ClearChildren(_topDetailsVBox);

        var type = meta.ContainsKey("type") ? meta["type"].AsString() : "";
        var guid = meta.ContainsKey("guid") ? meta["guid"].AsString() : "";
        var path = meta.ContainsKey("path") ? meta["path"].AsString() : "";

        var editorAccent = GetEditorThemeColor("accent_color", new Color(0.3f, 0.6f, 0.9f));

        // Type Label
        var typeLabel = new Label { Text = type.ToUpper() };
        typeLabel.AddThemeColorOverride("font_color", editorAccent);
        typeLabel.AddThemeFontSizeOverride("font_size", 14);
        _topDetailsVBox.AddChild(typeLabel);

        // Details Rows
        var displayName = path.Contains('/') ? path[(path.LastIndexOf('/') + 1)..] : path;
        AddDetailRow(_topDetailsVBox, "Name:", displayName);
        AddDetailRow(_topDetailsVBox, "Path:", path, path);
        AddDetailRow(_topDetailsVBox, "GUID:", guid, guid);

        // Audition Controls (if Event)
        if (type == "event")
        {
            var auditionBox = new HBoxContainer();
            auditionBox.AddThemeConstantOverride("separation", 10);
            _topDetailsVBox.AddChild(auditionBox);

            var previewLabel = new Label { Text = "Audition:" };
            previewLabel.AddThemeColorOverride("font_color", new Color(0.7f, 0.7f, 0.7f));
            auditionBox.AddChild(previewLabel);

            _playBtn = new Button
            {
                Text = "Play",
                Icon = GetEditorThemeIcon("MainPlay"),
                TooltipText = "Play event preview in editor"
            };
            var capturedPath = path;
            _playBtn.Pressed += () => PlayPreview(capturedPath);
            auditionBox.AddChild(_playBtn);

            _pauseBtn = new Button
            {
                Text = "Pause",
                Icon = GetEditorThemeIcon("Pause"),
                TooltipText = "Pause/Resume event preview",
                Disabled = true
            };
            _pauseBtn.Pressed += TogglePausePreview;
            auditionBox.AddChild(_pauseBtn);

            _stopBtn = new Button
            {
                Text = "Stop",
                Icon = GetEditorThemeIcon("Stop"),
                TooltipText = "Stop event preview",
                Disabled = true
            };
            _stopBtn.Pressed += StopPreview;
            auditionBox.AddChild(_stopBtn);
        }

        // Parameters (if Event)
        if (type == "event" && meta.ContainsKey("parameters"))
        {
            var paramsArray = meta["parameters"].AsGodotArray();
            if (paramsArray.Count <= 0) return;

            _topDetailsVBox.AddChild(new HSeparator());

            var paramsTitle = new Label { Text = "PARAMETERS" };
            paramsTitle.AddThemeFontSizeOverride("font_size", 14);
            paramsTitle.AddThemeColorOverride("font_color", editorAccent);
            _detailsPanel.AddChild(paramsTitle);

            var grid = new GridContainer { Columns = 7 };
            grid.AddThemeConstantOverride("h_separation", 15);
            grid.AddThemeConstantOverride("v_separation", 10);
            _detailsPanel.AddChild(grid);

            // Headers
            grid.AddChild(CreateHeaderLabel("Name"));
            grid.AddChild(CreateHeaderLabel("ID"));
            grid.AddChild(CreateHeaderLabel("Type"));
            grid.AddChild(CreateHeaderLabel("Min"));
            grid.AddChild(CreateHeaderLabel("Max"));
            grid.AddChild(CreateHeaderLabel("Default"));
            grid.AddChild(CreateHeaderLabel("Test Slider"));

            foreach (var pVal in paramsArray)
            {
                var pMeta = pVal.AsGodotDictionary();
                var pName = pMeta["name"].AsString();
                var min = pMeta["min"].AsSingle();
                var max = pMeta["max"].AsSingle();
                var def = pMeta["default"].AsSingle();

                grid.AddChild(new Label { Text = pName });

                var idContainer = new HBoxContainer();
                idContainer.AddThemeConstantOverride("separation", 5);
                grid.AddChild(idContainer);

                var pId = pMeta.ContainsKey("id") ? pMeta["id"].AsString() : "";
                var idLbl = new Label { Text = pId };
                idLbl.AddThemeColorOverride("font_color", new Color(0.8f, 0.8f, 0.8f));
                idContainer.AddChild(idLbl);

                var copyIdBtn = new Button
                {
                    Icon = GetEditorThemeIcon("ActionCopy"),
                    TooltipText = "Copy Parameter ID"
                };
                StyleCopyButton(copyIdBtn);
                copyIdBtn.Pressed += () => DisplayServer.ClipboardSet(pId);
                idContainer.AddChild(copyIdBtn);

                var isGlobal = pMeta.ContainsKey("is_global") && pMeta["is_global"].AsBool();
                var isDiscrete = pMeta.ContainsKey("is_discrete") && pMeta["is_discrete"].AsBool();
                var isLabeled = pMeta.ContainsKey("is_labeled") && pMeta["is_labeled"].AsBool();
                var labels = pMeta.ContainsKey("labels") ? pMeta["labels"].AsGodotArray() : null;

                string FormatParamValue(float val)
                {
                    var intVal = (int)Math.Round(val);
                    if (isLabeled && labels != null && intVal >= 0 && intVal < labels.Count)
                        return $"{labels[intVal]} ({intVal})";
                    return isDiscrete ? intVal.ToString() : val.ToString("F2");
                }

                var typeLbl = new Label { Text = pMeta["type"].AsString() };
                typeLbl.AddThemeColorOverride("font_color", new Color(0.7f, 0.7f, 0.7f));
                grid.AddChild(typeLbl);

                var minLbl = new Label { Text = isLabeled ? "0" : (isDiscrete ? ((int)min).ToString() : min.ToString("F2")) };
                minLbl.AddThemeColorOverride("font_color", new Color(0.7f, 0.7f, 0.7f));
                grid.AddChild(minLbl);

                var maxValDisplay = isLabeled && labels is { Count: > 0 } ? (labels.Count - 1).ToString() : (isDiscrete ? ((int)max).ToString() : max.ToString("F2"));
                var maxLbl = new Label { Text = maxValDisplay };
                maxLbl.AddThemeColorOverride("font_color", new Color(0.7f, 0.7f, 0.7f));
                grid.AddChild(maxLbl);

                var defLbl = new Label { Text = FormatParamValue(def) };
                defLbl.AddThemeColorOverride("font_color", new Color(0.7f, 0.7f, 0.7f));
                grid.AddChild(defLbl);

                // Parameter Test Slider
                var sliderContainer = new HBoxContainer { CustomMinimumSize = new Vector2(180, 0) };
                var sliderMax = isLabeled && labels is { Count: > 0 } ? labels.Count - 1 : max;
                var slider = new HSlider
                {
                    MinValue = min,
                    MaxValue = sliderMax,
                    Value = def,
                    Step = (isDiscrete || isLabeled) ? 1.0 : ((max - min) > 10 ? 1.0 : 0.01),
                    Rounded = isDiscrete || isLabeled,
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
                };
                var valDisplay = new Label { Text = FormatParamValue(def), CustomMinimumSize = new Vector2(60, 0) };
                valDisplay.AddThemeColorOverride("font_color", new Color(0.9f, 0.9f, 0.9f));
                var paramCaptured = pName;
                var isGlobalCaptured = isGlobal;
                slider.ValueChanged += (v) =>
                {
                    var intVal = (int)Math.Round(v);
                    if (isLabeled && labels != null && intVal >= 0 && intVal < labels.Count)
                    {
                        valDisplay.Text = $"{labels[intVal]} ({intVal})";
                    }
                    else if (isDiscrete)
                    {
                        valDisplay.Text = intVal.ToString();
                    }
                    else
                    {
                        valDisplay.Text = ((float)v).ToString("F2");
                    }

                    var setVal = isDiscrete || isLabeled ? intVal : (float)v;

                    if (isGlobalCaptured)
                    {
                        try
                        {
                            FmodServer.Parameters.Set(paramCaptured, setVal);
                        }
                        catch (FmodException) {}
                    }
                    else if (_previewInstance is { IsDisposed: false, IsValid: true })
                    {
                        try
                        {
                            _previewInstance.SetParameterByName(paramCaptured, setVal);
                        }
                        catch (FmodException) {}
                    }
                };
                sliderContainer.AddChild(slider);
                sliderContainer.AddChild(valDisplay);
                grid.AddChild(sliderContainer);
                _paramSliders[pName] = (slider, isGlobal);
            }
        }
    }

    private static void AddDetailRow(VBoxContainer parent, string title, string value, string? copyText = null)
    {
        var container = new HBoxContainer();
        container.AddThemeConstantOverride("separation", 10);
        parent.AddChild(container);

        var titleLabel = new Label { Text = title, CustomMinimumSize = new Vector2(50, 0) };
        titleLabel.AddThemeColorOverride("font_color", new Color(0.5f, 0.5f, 0.5f));
        titleLabel.AddThemeFontSizeOverride("font_size", 13);
        container.AddChild(titleLabel);

        var valueLabel = new Label
        {
            Text = value,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(50, 0),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        valueLabel.AddThemeColorOverride("font_color", new Color(0.8f, 0.8f, 0.8f));
        valueLabel.AddThemeFontSizeOverride("font_size", 13);
        container.AddChild(valueLabel);

        if (copyText != null)
        {
            var copyBtn = new Button
            {
                Icon = GetEditorThemeIcon("ActionCopy"),
                TooltipText = $"Copy {title.TrimEnd(':')}"
            };
            StyleCopyButton(copyBtn);
            copyBtn.Pressed += () => DisplayServer.ClipboardSet(copyText);
            container.AddChild(copyBtn);
        }
    }

    private static Label CreateHeaderLabel(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeColorOverride("font_color", new Color(0.7f, 0.7f, 0.7f));
        return label;
    }

    private static void StyleCopyButton(Button btn)
    {
        btn.Flat = false;
        var darkColor3 = GetEditorThemeColor("dark_color_3", new Color(0.18f, 0.18f, 0.18f));
        var darkColor1 = GetEditorThemeColor("dark_color_1", new Color(0.15f, 0.15f, 0.15f));

        btn.AddThemeStyleboxOverride("normal", CreateStyle(darkColor3));
        btn.AddThemeStyleboxOverride("hover", CreateStyle(darkColor1));
        btn.AddThemeStyleboxOverride("pressed", CreateStyle(darkColor1));
        return;

        StyleBoxFlat CreateStyle(Color color)
        {
            return new StyleBoxFlat
            {
                BgColor = color,
                CornerRadiusTopLeft = 4,
                CornerRadiusTopRight = 4,
                CornerRadiusBottomLeft = 4,
                CornerRadiusBottomRight = 4,
                ContentMarginLeft = 6,
                ContentMarginRight = 6,
                ContentMarginTop = 4,
                ContentMarginBottom = 4
            };
        }
    }

    private void ShowError(string message)
    {
        ClearChildren(_detailsPanel);
        var errorLabel = new Label { Text = message };
        errorLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.3f, 0.3f));
        _detailsPanel.AddChild(errorLabel);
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
            catch (FmodException) {}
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

            foreach (var kvp in _paramSliders)
            {
                if (GodotObject.IsInstanceValid(kvp.Value.Slider))
                {
                    var paramVal = (float)kvp.Value.Slider.Value;
                    if (kvp.Value.IsGlobal)
                    {
                        FmodServer.Parameters.Set(kvp.Key, paramVal);
                    }
                    else
                    {
                        _previewInstance.SetParameterByName(kvp.Key, paramVal);
                    }
                }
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
            _previewInstance.Paused =  _isPreviewPaused;
            UpdateTransportButtonStates();
        }
        catch
        {
            // ignored
        }
    }

    private void UpdateTransportButtonStates()
    {
        if (_playBtn != null && GodotObject.IsInstanceValid(_playBtn))
        {
            _playBtn.Disabled = _previewInstance is { IsDisposed: false } && !_isPreviewPaused;
        }
        if (_pauseBtn != null && GodotObject.IsInstanceValid(_pauseBtn))
        {
            _pauseBtn.Disabled = _previewInstance == null || _previewInstance.IsDisposed;
            _pauseBtn.Text = _isPreviewPaused ? "Resume" : "Pause";
        }
        if (_stopBtn != null && GodotObject.IsInstanceValid(_stopBtn))
        {
            _stopBtn.Disabled = _previewInstance == null || _previewInstance.IsDisposed;
        }
    }

    private void OnGenerateConstantsPressed()
    {
        var result = FmodCodeGenerator.GenerateConstantsFile();
        if (result.Success)
            FmodDiagnostics.Log(result.Message);
        else
            FmodDiagnostics.LogError(result.Message);
    }

    private void OnCloseRequested()
    {
        StopPreview();
        _paramSliders.Clear();
        QueueFree();
    }

    public override void _ExitTree()
    {
        FmodServer.BanksReloaded -= OnBanksReloaded;
        StopPreview();
        _paramSliders.Clear();
    }

    private void OnBanksReloaded()
    {
        Callable.From(() => PopulateTree("")).CallDeferred();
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

                    var previewPanel = new PanelContainer();
                    previewPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                    {
                        BgColor = new Color(0.12f, 0.12f, 0.12f, 0.9f),
                        CornerRadiusTopLeft = 4,
                        CornerRadiusTopRight = 4,
                        CornerRadiusBottomLeft = 4,
                        CornerRadiusBottomRight = 4,
                        ContentMarginLeft = 6,
                        ContentMarginRight = 6,
                        ContentMarginTop = 4,
                        ContentMarginBottom = 4
                    });
                    var previewLabel = new Label { Text = $"🎵 {path}" };
                    previewPanel.AddChild(previewLabel);
                    SetDragPreview(previewPanel);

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

                    var previewPanel = new PanelContainer();
                    previewPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                    {
                        BgColor = new Color(0.12f, 0.12f, 0.12f, 0.9f),
                        CornerRadiusTopLeft = 4,
                        CornerRadiusTopRight = 4,
                        CornerRadiusBottomLeft = 4,
                        CornerRadiusBottomRight = 4,
                        ContentMarginLeft = 6,
                        ContentMarginRight = 6,
                        ContentMarginTop = 4,
                        ContentMarginBottom = 4
                    });
                    var previewLabel = new Label { Text = $"📦 {name}" };
                    previewPanel.AddChild(previewLabel);
                    SetDragPreview(previewPanel);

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
