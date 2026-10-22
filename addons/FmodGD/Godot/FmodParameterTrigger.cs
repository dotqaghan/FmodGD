using System.Collections.Generic;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Sets FMOD Studio event instance parameters in response to game events (Area collisions, UI clicks, lifecycles).
/// </summary>
[Tool]
[GlobalClass]
[Icon("res://addons/FmodGD/icons/FmodParameterTrigger.svg")]
public partial class FmodParameterTrigger : FmodParameterTriggerBase
{
    private Node? _targetEmitter;

    /// <summary>
    ///     Target emitter node. If unassigned, automatically searches parent and sibling nodes for an IFmodEventEmitter.
    /// </summary>
    [Export]
    public Node? TargetEmitter
    {
        get => _targetEmitter;
        set
        {
            _targetEmitter = value;
            NotifyPropertyListChanged();
            UpdateConfigurationWarnings();
        }
    }

    protected override string ParameterGroupName => "FMOD Parameters";

    protected override string ExitParameterGroupName => "FMOD Exit Parameters";

    public override string[] _GetConfigurationWarnings()
    {
        var warnings = new List<string>(base._GetConfigurationWarnings());

        if (ResolveEmitter() == null)
            warnings.Add(
                "No target IFmodEventEmitter could be found. Assign TargetEmitter or place this trigger as a sibling or child of an emitter.");

        return [.. warnings];
    }

    /// <summary>
    ///     Resolves the target IFmodEventEmitter instance.
    /// </summary>
    public IFmodEventEmitter? ResolveEmitter()
    {
        if (_targetEmitter is IFmodEventEmitter explicitEmitter)
            return explicitEmitter;

        if (GetParent() is IFmodEventEmitter parentEmitter)
            return parentEmitter;

        if (GetParent() == null) return null;
        foreach (var child in GetParent().GetChildren())
            if (child != this && child is IFmodEventEmitter siblingEmitter)
                return siblingEmitter;

        return null;
    }

    protected override void ApplyParameter(string name, float value)
    {
        var emitter = ResolveEmitter();
        emitter?.SetParameter(name, value, IgnoreSeekSpeed);
    }

    protected override IEnumerable<(string Name, float Min, float Max, float DefaultVal)> GetAvailableParameters()
    {
        if (!FmodServer.HasInstance) yield break;
        var emitter = ResolveEmitter();
        if (emitter == null || emitter.GetEventDescription(out var desc) != Fmod.Result.Ok) yield break;

        var count = desc.ParameterDescriptionCount;
        for (var i = 0; i < count; i++)
        {
            FmodParameterDescription paramDesc;
            try
            {
                paramDesc = desc.GetParameterDescriptionByIndex(i);
            }
            catch
            {
                continue;
            }

            yield return (paramDesc.Name, paramDesc.Minimum, paramDesc.Maximum, paramDesc.DefaultValue);
        }
    }

    protected override float GetDefaultParameterValue(string name)
    {
        var emitter = ResolveEmitter();
        if (emitter == null || emitter.GetEventDescription(out var desc) != Fmod.Result.Ok)
            return 0.0f;

        try
        {
            return desc.GetParameterDescriptionByName(name).DefaultValue;
        }
        catch (FmodException)
        {
            // ignored
        }

        return 0.0f;
    }
}