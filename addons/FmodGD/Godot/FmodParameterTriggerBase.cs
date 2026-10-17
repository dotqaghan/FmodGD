using System.Collections.Generic;
using Godot;
using Godot.Collections;
using Array = System.Array;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Abstract base class for FMOD parameter triggers.
///     Consolidates event handling, collision filtering, lifecycle events,
///     signal emission, parameter dictionaries, and dynamic inspector registration.
/// </summary>
[Tool]
public abstract partial class FmodParameterTriggerBase : Node
{
    [Signal]
    public delegate void ParametersResetEventHandler();

    [Signal]
    public delegate void ParametersTriggeredEventHandler();

    private readonly FmodTriggerHelper _triggerHelper;

    private string _parameter = "";
    private bool _resetOnExit;

    protected FmodParameterTriggerBase()
    {
        _triggerHelper = new FmodTriggerHelper(this)
        {
            TriggerOn = FmodTriggerEvent.BodyEntered,
            OnTrigger = Trigger,
            OnReset = Reset
        };
    }

    /// <summary>Optional trigger source node. If unassigned, automatically detects parent node (Area3D/2D, Button, etc.).</summary>
    [Export]
    public Node? TriggerSource
    {
        get => _triggerHelper.TriggerSource;
        set => _triggerHelper.TriggerSource = value;
    }

    /// <summary>Game event that triggers parameter application.</summary>
    [Export]
    public FmodTriggerEvent TriggerOn
    {
        get => _triggerHelper.TriggerOn;
        set
        {
            _triggerHelper.TriggerOn = value;
            UpdateResetEvent();
        }
    }

    /// <summary>
    ///     If true, resets parameters to ExitValue / ExitParameters when the inverse event occurs (e.g. BodyExited on
    ///     Area3D/2D).
    /// </summary>
    [Export]
    public bool ResetOnExit
    {
        get => _resetOnExit;
        set
        {
            _resetOnExit = value;
            UpdateResetEvent();
            NotifyPropertyListChanged();
        }
    }

    /// <summary>Optional group name filter for collision triggers (e.g. "player").</summary>
    [Export]
    public string TargetGroup
    {
        get => _triggerHelper.TargetGroup;
        set => _triggerHelper.TargetGroup = value;
    }

    /// <summary>Optional explicit node filter for collision triggers.</summary>
    [Export]
    public Node? TargetNode
    {
        get => _triggerHelper.TargetNode;
        set => _triggerHelper.TargetNode = value;
    }

    /// <summary>If true, triggers only once and then disconnects listeners.</summary>
    [Export]
    public bool TriggerOnce
    {
        get => _triggerHelper.TriggerOnce;
        set => _triggerHelper.TriggerOnce = value;
    }

    /// <summary>If true, ignores seek speed when setting the parameter value.</summary>
    [Export]
    public bool IgnoreSeekSpeed { get; set; }

    /// <summary>Convenient single parameter name to set.</summary>
    [Export(PropertyHint.None, FmodPropertyHints.Parameter)]
    public string Parameter
    {
        get => _parameter;
        set
        {
            _parameter = value;
            UpdateConfigurationWarnings();
        }
    }

    /// <summary>Target value to set on trigger.</summary>
    [Export]
    public float Value { get; set; }

    /// <summary>Exit value to set when ResetOnExit is enabled.</summary>
    [Export]
    public float ExitValue { get; set; }

    public System.Collections.Generic.Dictionary<string, float> Parameters { get; } = new();

    public System.Collections.Generic.Dictionary<string, float> ExitParameters { get; } = new();

    protected abstract string ParameterGroupName { get; }

    protected abstract string ExitParameterGroupName { get; }

    public override void _EnterTree()
    {
        if (Engine.IsEditorHint()) return;
        _triggerHelper.CheckLifecycleEvent(FmodTriggerEvent.TreeEntered);
    }

    public override void _Ready()
    {
        if (Engine.IsEditorHint()) return;
        UpdateResetEvent();
        _triggerHelper.Bind();
        _triggerHelper.CheckLifecycleEvent(FmodTriggerEvent.Ready);
    }

    public override void _ExitTree()
    {
        if (Engine.IsEditorHint()) return;
        _triggerHelper.CheckLifecycleEvent(FmodTriggerEvent.TreeExiting);
        _triggerHelper.Unbind();
    }

    protected void UpdateResetEvent()
    {
        if (_resetOnExit)
            _triggerHelper.ResetOn = TriggerOn switch
            {
                FmodTriggerEvent.BodyEntered => FmodTriggerEvent.BodyExited,
                FmodTriggerEvent.BodyExited => FmodTriggerEvent.BodyEntered,
                FmodTriggerEvent.AreaEntered => FmodTriggerEvent.AreaExited,
                FmodTriggerEvent.AreaExited => FmodTriggerEvent.AreaEntered,
                FmodTriggerEvent.MouseEntered => FmodTriggerEvent.MouseExited,
                FmodTriggerEvent.MouseExited => FmodTriggerEvent.MouseEntered,
                FmodTriggerEvent.TreeEntered => FmodTriggerEvent.TreeExiting,
                _ => FmodTriggerEvent.None
            };
        else
            _triggerHelper.ResetOn = FmodTriggerEvent.None;
    }

    /// <summary>
    ///     Applies the configured parameters using the concrete trigger's target scope.
    /// </summary>
    public void Trigger(float? dynamicValue = null)
    {
        if (!string.IsNullOrEmpty(Parameter))
        {
            var val = dynamicValue ?? Value;
            ApplyParameter(Parameter, val);
        }

        foreach (var (paramName, val) in Parameters) ApplyParameter(paramName, val);

        EmitSignal(SignalName.ParametersTriggered);
    }

    /// <summary>
    ///     Resets the configured parameters to their exit values.
    /// </summary>
    public void Reset(float? dynamicValue = null)
    {
        if (!string.IsNullOrEmpty(Parameter))
        {
            var val = dynamicValue ?? ExitValue;
            ApplyParameter(Parameter, val);
        }

        foreach (var (paramName, val) in ExitParameters) ApplyParameter(paramName, val);

        EmitSignal(SignalName.ParametersReset);
    }

    /// <summary>
    ///     Sets a parameter value in the dictionary and applies it immediately.
    /// </summary>
    public void SetParameter(string name, float value)
    {
        Parameters[name] = value;
        ApplyParameter(name, value);
    }

    public override string[] _GetConfigurationWarnings()
    {
        if (string.IsNullOrWhiteSpace(Parameter) && Parameters.Count == 0)
            return ["A parameter name or key-value pair must be configured for this trigger."];

        return Array.Empty<string>();
    }

    public new void NotifyPropertyListChanged()
    {
        CallDeferred("notify_property_list_changed");
    }

    protected abstract void ApplyParameter(string name, float value);

    protected abstract IEnumerable<(string Name, float Min, float Max, float DefaultVal)> GetAvailableParameters();

    protected virtual float GetDefaultParameterValue(string name)
    {
        foreach (var param in GetAvailableParameters())
            if (param.Name == name)
                return param.DefaultVal;

        return 0.0f;
    }

    public override Array<Dictionary> _GetPropertyList()
    {
        var properties = new Array<Dictionary>();

        var paramList = new List<(string Name, float Min, float Max, float DefaultVal)>();
        foreach (var p in GetAvailableParameters()) paramList.Add(p);

        if (paramList.Count > 0)
        {
            properties.Add(new Dictionary
            {
                { "name", ParameterGroupName },
                { "type", (int)Variant.Type.Nil },
                { "hint_string", $"{ParameterGroupName}/" },
                { "usage", (int)PropertyUsageFlags.Group }
            });

            foreach (var (paramName, min, max, _) in paramList)
                properties.Add(new Dictionary
                {
                    { "name", $"{ParameterGroupName}/{paramName}" },
                    { "type", (int)Variant.Type.Float },
                    { "hint", (int)PropertyHint.Range },
                    { "hint_string", $"{min},{max},0.01" },
                    { "usage", (int)PropertyUsageFlags.Default }
                });

            if (_resetOnExit)
            {
                properties.Add(new Dictionary
                {
                    { "name", ExitParameterGroupName },
                    { "type", (int)Variant.Type.Nil },
                    { "hint_string", $"{ExitParameterGroupName}/" },
                    { "usage", (int)PropertyUsageFlags.Group }
                });

                foreach (var (paramName, min, max, _) in paramList)
                    properties.Add(new Dictionary
                    {
                        { "name", $"{ExitParameterGroupName}/{paramName}" },
                        { "type", (int)Variant.Type.Float },
                        { "hint", (int)PropertyHint.Range },
                        { "hint_string", $"{min},{max},0.01" },
                        { "usage", (int)PropertyUsageFlags.Default }
                    });
            }
        }

        return properties;
    }

    public override Variant _Get(StringName property)
    {
        var propName = property.ToString();
        var paramPrefix = $"{ParameterGroupName}/";
        if (propName.StartsWith(paramPrefix))
        {
            var paramName = propName.Substring(paramPrefix.Length);
            if (Parameters.TryGetValue(paramName, out var val))
                return val;

            return GetDefaultParameterValue(paramName);
        }

        var exitParamPrefix = $"{ExitParameterGroupName}/";
        if (propName.StartsWith(exitParamPrefix))
        {
            var paramName = propName.Substring(exitParamPrefix.Length);
            if (ExitParameters.TryGetValue(paramName, out var val))
                return val;

            return GetDefaultParameterValue(paramName);
        }

        return default;
    }

    public override bool _Set(StringName property, Variant value)
    {
        var propName = property.ToString();
        var paramPrefix = $"{ParameterGroupName}/";
        if (propName.StartsWith(paramPrefix))
        {
            var paramName = propName.Substring(paramPrefix.Length);
            Parameters[paramName] = value.AsSingle();
            return true;
        }

        var exitParamPrefix = $"{ExitParameterGroupName}/";
        if (propName.StartsWith(exitParamPrefix))
        {
            var paramName = propName.Substring(exitParamPrefix.Length);
            ExitParameters[paramName] = value.AsSingle();
            return true;
        }

        return false;
    }
}