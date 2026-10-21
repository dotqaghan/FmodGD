#if TOOLS
using System;
using System.Collections.Generic;
using Godot;
using Godot.Collections;
using Addons.FmodGD.Studio;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Custom inspector drawer for IFmodEventEmitter initial parameters.
///     Provides an opt-in Add/Remove workflow with native enum popups for labeled parameters,
///     integer steps for discrete parameters, and range sliders for continuous parameters.
/// </summary>
[Tool]
public partial class FmodEditorPropertyInitialParameters : EditorProperty
{
    private readonly Button _headerBtn;
    private readonly PanelContainer _container;
    private readonly VBoxContainer _contentBox;
    private readonly VBoxContainer _rowsBox;
    private readonly HBoxContainer _actionsBox;
    private readonly Button _addBtn;
    private readonly Button _clearAllBtn;
    private readonly Label _emptyLabel;
    private readonly PopupMenu _addMenu;

    private readonly Godot.Collections.Dictionary<string, float> _parameters = new();
    private bool _isFolded;
    private bool _isUpdating;

    public FmodEditorPropertyInitialParameters()
    {
        var scale = EditorScale;

        // Header button
        _headerBtn = new Button
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            Alignment = HorizontalAlignment.Left,
            ThemeTypeVariation = "EditorInspectorButton",
            ToggleMode = true,
            FocusMode = FocusModeEnum.All,
            TooltipText = "Toggle Initial Parameters foldout"
        };
        _headerBtn.Pressed += OnHeaderBtnPressed;
        AddChild(_headerBtn);
        AddFocusable(_headerBtn);

        // Container
        _container = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _contentBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ThemeTypeVariation = "EditorPropertyContainer"
        };
        _contentBox.AddThemeConstantOverride("separation", (int)(4 * scale));

        _emptyLabel = new Label
        {
            Text = "(No parameters overridden)",
            HorizontalAlignment = HorizontalAlignment.Center,
            Visible = false
        };

        _rowsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rowsBox.AddThemeConstantOverride("separation", (int)(4 * scale));

        _actionsBox = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        _actionsBox.AddThemeConstantOverride("separation", (int)(6 * scale));

        _addBtn = new Button
        {
            Text = "Add Parameter",
            ThemeTypeVariation = "InspectorActionButton",
            FocusMode = FocusModeEnum.All,
            TooltipText = "Override an initial parameter value for this event"
        };
        _addBtn.Pressed += OnAddBtnPressed;

        _clearAllBtn = new Button
        {
            Text = "Clear All",
            ThemeTypeVariation = "InspectorActionButton",
            FocusMode = FocusModeEnum.All,
            TooltipText = "Remove all parameter overrides"
        };
        _clearAllBtn.Pressed += OnClearAllPressed;

        _addMenu = new PopupMenu();
        _addMenu.IdPressed += OnAddMenuItemPressed;
        AddChild(_addMenu);

        _actionsBox.AddChild(_addBtn);
        _actionsBox.AddChild(_clearAllBtn);

        _contentBox.AddChild(_emptyLabel);
        _contentBox.AddChild(_rowsBox);
        _contentBox.AddChild(_actionsBox);
        _container.AddChild(_contentBox);

        AddChild(_container);
        AddFocusable(_addBtn);
        AddFocusable(_clearAllBtn);

        UpdateHeader();
    }

    private static float EditorScale =>
        Engine.IsEditorHint() ? EditorInterface.Singleton?.GetEditorScale() ?? 1.0f : 1.0f;

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged)
        {
            UpdateTheme();
        }
    }

    private void UpdateTheme()
    {
        _container.AddThemeStyleboxOverride("panel", GetThemeStylebox("sub_inspector_bg1", "EditorStyles"));
        _addBtn.Icon = GetThemeIcon("Add", "EditorIcons");
        _clearAllBtn.Icon = GetThemeIcon("Clear", "EditorIcons");
        _emptyLabel.AddThemeColorOverride("font_color", GetThemeColor("font_placeholder_color", "Editor"));
        UpdateHeader();
    }

    private void UpdateHeader()
    {
        _headerBtn.Text = $"Initial Parameters ({_parameters.Count})";
        _headerBtn.ButtonPressed = !_isFolded;
        _headerBtn.Icon = GetThemeIcon(_isFolded ? "GuiTreeArrowRight" : "GuiTreeArrowDown", "EditorIcons");
    }

    private void OnHeaderBtnPressed()
    {
        _isFolded = !_headerBtn.ButtonPressed;
        UpdateHeader();
        SetBottomEditor(!_isFolded ? _container : null);
        _container.Visible = !_isFolded;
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

            var current = obj.Get(GetEditedProperty()).As<Godot.Collections.Dictionary<string, float>>();
            _parameters.Clear();
            if (current != null)
            {
                foreach (var kvp in current)
                    _parameters[kvp.Key] = kvp.Value;
            }

            RebuildRows();
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private void RebuildRows()
    {
        foreach (var child in _rowsBox.GetChildren()) child.QueueFree();

        UpdateHeader();

        if (_isFolded)
        {
            SetBottomEditor(null);
            _container.Visible = false;
            QueueRedraw();
            return;
        }

        SetBottomEditor(_container);
        _container.Visible = true;
        QueueRedraw();

        var obj = GetEditedObject();
        if (obj is not IFmodEventEmitter emitter) return;

        var hasEvent = emitter.TryGetEventDescription(out var desc);
        if (!hasEvent || desc == null)
        {
            _emptyLabel.Text = "(Assign an Event above to configure parameters)";
            _emptyLabel.Visible = true;
            _clearAllBtn.Visible = false;
            _addBtn.Disabled = true;
            return;
        }

        _addBtn.Disabled = false;

        if (_parameters.Count == 0)
        {
            _emptyLabel.Text = "(No parameters overridden)";
            _emptyLabel.Visible = true;
            _clearAllBtn.Visible = false;
            return;
        }

        _emptyLabel.Visible = false;
        _clearAllBtn.Visible = true;

        var scale = EditorScale;
        var removeIcon = GetThemeIcon("Remove", "EditorIcons");

        foreach (var kvp in _parameters)
        {
            var paramName = kvp.Key;
            var paramValue = kvp.Value;

            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", (int)(6 * scale));

            // Parameter name label
            var nameLabel = new Label
            {
                Text = paramName,
                CustomMinimumSize = new Vector2(120 * scale, 0),
                ClipText = true,
                TooltipText = paramName
            };
            row.AddChild(nameLabel);

            // Fetch description if available
            FmodParameterDescription? pDesc = null;
            try
            {
                pDesc = desc.GetParameterDescriptionByName(paramName);
            }
            catch
            {
                // Unresolved
            }

            Control valueEditor;

            if (pDesc is { IsLabeled: true })
            {
                // Labeled (Enum) Popup
                var optButton = new OptionButton
                {
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    FocusMode = FocusModeEnum.All,
                    Disabled = ReadOnly
                };

                var labels = desc.GetParameterLabels(pDesc.Value);
                for (var i = 0; i < labels.Length; i++)
                {
                    optButton.AddItem(labels[i], i);
                }

                var currentIdx = Mathf.Clamp((int)MathF.Round(paramValue), 0, Math.Max(0, labels.Length - 1));
                if (optButton.ItemCount > currentIdx) optButton.Selected = currentIdx;

                var captureName = paramName;
                optButton.ItemSelected += idx =>
                {
                    _parameters[captureName] = idx;
                    ApplyChanges();
                };

                valueEditor = optButton;
            }
            else if (pDesc is { IsDiscrete: true })
            {
                // Discrete (Integer Slider/SpinBox)
                var spinBox = new SpinBox
                {
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    MinValue = pDesc.Value.Minimum,
                    MaxValue = pDesc.Value.Maximum,
                    Step = 1.0,
                    Value = paramValue,
                    Editable = !ReadOnly
                };

                var captureName = paramName;
                spinBox.ValueChanged += val =>
                {
                    _parameters[captureName] = (float)val;
                    ApplyChanges();
                };

                valueEditor = spinBox;
            }
            else
            {
                // Continuous Float Slider
                var sliderBox = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                sliderBox.AddThemeConstantOverride("separation", (int)(4 * scale));

                var min = pDesc?.Minimum ?? 0.0f;
                var max = pDesc?.Maximum ?? 1.0f;

                var slider = new HSlider
                {
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    MinValue = min,
                    MaxValue = max,
                    Step = 0.01,
                    Value = paramValue,
                    Editable = !ReadOnly
                };

                var spinBox = new SpinBox
                {
                    CustomMinimumSize = new Vector2(70 * scale, 0),
                    MinValue = min,
                    MaxValue = max,
                    Step = 0.01,
                    Value = paramValue,
                    Editable = !ReadOnly
                };

                var captureName = paramName;
                var isSyncing = false;
                void OnFloatChanged(double val, Godot.Range other)
                {
                    if (isSyncing) return;
                    isSyncing = true;
                    other.Value = val;
                    _parameters[captureName] = (float)val;
                    ApplyChanges();
                    isSyncing = false;
                }

                slider.ValueChanged += val => OnFloatChanged(val, spinBox);
                spinBox.ValueChanged += val => OnFloatChanged(val, slider);

                sliderBox.AddChild(slider);
                sliderBox.AddChild(spinBox);
                valueEditor = sliderBox;
            }

            row.AddChild(valueEditor);

            // Remove button
            var removeBtn = new Button
            {
                Icon = removeIcon,
                Flat = true,
                ThemeTypeVariation = "EditorInspectorFlatButton",
                FocusMode = FocusModeEnum.All,
                Disabled = ReadOnly,
                TooltipText = $"Remove override for {paramName}"
            };

            var toRemove = paramName;
            removeBtn.Pressed += () =>
            {
                _parameters.Remove(toRemove);
                ApplyChanges();
                RebuildRows();
            };
            row.AddChild(removeBtn);

            _rowsBox.AddChild(row);
        }
    }

    private void OnAddBtnPressed()
    {
        if (ReadOnly) return;
        var obj = GetEditedObject();
        if (obj is not IFmodEventEmitter emitter || !emitter.TryGetEventDescription(out var desc) || desc == null)
            return;

        _addMenu.Clear();

        var missingParams = new List<(string Name, float DefaultVal)>();
        var count = desc.ParameterDescriptionCount;

        for (var i = 0; i < count; i++)
        {
            var pDesc = desc.GetParameterDescriptionByIndex(i);
            if (!_parameters.ContainsKey(pDesc.Name))
            {
                missingParams.Add((pDesc.Name, pDesc.DefaultValue));
            }
        }

        if (missingParams.Count == 0)
        {
            _addMenu.AddItem("(All parameters overridden)", -1);
            _addMenu.SetItemDisabled(0, true);
        }
        else
        {
            _addMenu.AddItem("Add All", 9999);
            _addMenu.AddSeparator();

            for (var i = 0; i < missingParams.Count; i++)
            {
                _addMenu.AddItem(missingParams[i].Name, i);
            }
        }

        var globalPos = _addBtn.GetScreenPosition();
        globalPos.Y += _addBtn.Size.Y + 4;
        _addMenu.Position = (Vector2I)globalPos;
        _addMenu.Popup();
    }

    private void OnAddMenuItemPressed(long id)
    {
        var obj = GetEditedObject();
        if (obj is not IFmodEventEmitter emitter || !emitter.TryGetEventDescription(out var desc) || desc == null)
            return;

        if (id == 9999)
        {
            // Add All
            var count = desc.ParameterDescriptionCount;
            for (var i = 0; i < count; i++)
            {
                var pDesc = desc.GetParameterDescriptionByIndex(i);
                if (!_parameters.ContainsKey(pDesc.Name))
                    _parameters[pDesc.Name] = pDesc.DefaultValue;
            }
        }
        else if (id >= 0)
        {
            var itemIdx = _addMenu.GetItemIndex((int)id);
            if (itemIdx >= 0)
            {
                var paramName = _addMenu.GetItemText(itemIdx);
                try
                {
                    var pDesc = desc.GetParameterDescriptionByName(paramName);
                    _parameters[paramName] = pDesc.DefaultValue;
                }
                catch
                {
                    _parameters[paramName] = 0.0f;
                }
            }
        }

        ApplyChanges();
        RebuildRows();
    }

    private void OnClearAllPressed()
    {
        _parameters.Clear();
        ApplyChanges();
        RebuildRows();
    }

    private void ApplyChanges() =>
        EmitChanged(GetEditedProperty(), new Godot.Collections.Dictionary<string, float>(_parameters));
}
#endif
