using System.Collections.Generic;
using Addons.FmodGD.Core;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Sets FMOD Studio global system parameters in response to game events (Area collisions, UI clicks, lifecycles).
/// </summary>
[Tool]
[GlobalClass]
[Icon("res://addons/FmodGD/icons/FmodGlobalParameterTrigger.svg")]
public partial class FmodGlobalParameterTrigger : FmodParameterTriggerBase
{
    protected override string ParameterGroupName => "FMOD Global Parameters";

    protected override string ExitParameterGroupName => "FMOD Global Exit Parameters";

    protected override void ApplyParameter(string name, float value)
    {
        if (FmodServer.Instance != null && FmodServer.Instance.IsInitialized)
            FmodServer.Parameters.Set(name, value, IgnoreSeekSpeed);
    }

    protected override IEnumerable<(string Name, float Min, float Max, float DefaultVal)> GetAvailableParameters()
    {
        if (!FmodServer.HasInstance || !FmodServer.Instance!.IsInitialized) yield break;
        var globalParams = FmodServer.Parameters.GetAll();
        foreach (var paramDesc in globalParams)
            yield return (paramDesc.Name, paramDesc.Minimum, paramDesc.Maximum, paramDesc.DefaultValue);
    }

    protected override float GetDefaultParameterValue(string name)
    {
        if (!FmodServer.HasInstance || !FmodServer.Instance!.IsInitialized)
            return 0.0f;

        try
        {
            return FmodServer.Instance.FmodStudioSystem.GetParameterDescriptionByName(name).DefaultValue;
        }
        catch (FmodException)
        {
        }

        return 0.0f;
    }
}