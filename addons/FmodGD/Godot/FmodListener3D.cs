using System.Collections.Generic;
using Addons.FmodGD.Interop;
using Godot;

namespace Addons.FmodGD;

using Fmod = Fmod;

/// <summary>
///     Informs the FMOD server about 3D listener position and orientation.
/// </summary>
[Tool]
[GlobalClass]
[Icon("res://addons/FmodGD/icons/FmodListener.svg")]
public partial class FmodListener3D : Node3D
{
    /// <summary>
    ///     Controls whether the listener tracks the node's position dynamically
    /// </summary>
    [Export] public bool IsLocked;

    /// <summary>
    ///     Optional PhysicsBody3D to retrieve physics velocity from. If unassigned, automatically searches the parent
    ///     hierarchy.
    /// </summary>
    [Export] public PhysicsBody3D? PhysicsBody;

    private Node3D? _attenuationObject;
    private int _listenerIndex = -1;

    private FmodVelocityTracker3D _velocityTracker;

    private float _weight = 1.0f;

    /// <summary>
    ///     FMOD listener index. Set to -1 to automatically assign the next available index.
    /// </summary>
    [Export]
    public int ListenerIndex
    {
        get => _listenerIndex;
        set
        {
            _listenerIndex = value;
            UpdateConfigurationWarnings();
        }
    }

    /// <summary>
    ///     Optional Node3D whose position is used for distance attenuation calculations,
    ///     while orientation and stereo panning follow this listener node (ideal for 3rd-person cameras).
    /// </summary>
    [Export]
    public Node3D? AttenuationObject
    {
        get => _attenuationObject;
        set
        {
            _attenuationObject = value;
            UpdateConfigurationWarnings();
        }
    }

    public int ActualIndex { get; private set; } = -1;

    /// <summary>
    ///     Relative contribution of this listener if multiple are active (0.0 to 1.0)
    /// </summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float Weight
    {
        get => _weight;
        set
        {
            _weight = value;
            if (ActualIndex >= 0 && FmodServer.Instance != null && FmodServer.Instance.IsInitialized)
                FmodServer.Listeners.SetWeight(ActualIndex, _weight);
        }
    }

    public override void _Ready()
    {
        if (Engine.IsEditorHint()) return;
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized) return;

        ActualIndex = FmodServer.Listeners.Register(ListenerIndex, _weight);
        _velocityTracker.Reset(GlobalPosition);

        PhysicsBody ??= FmodSpatialHelper.FindPhysicsBody3D(GetParent());
    }

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint()) return;
        if (IsLocked || ActualIndex < 0) return;
        if (FmodServer.Instance is not { IsInitialized: true }) return;
        var velocity = _velocityTracker.CalculateVelocity(GlobalPosition, delta, PhysicsBody);
        var attributes = GlobalTransform.ToFmodAttributes(velocity);
        Fmod.Vector? attPos = null;
        if (AttenuationObject != null && IsInstanceValid(AttenuationObject) && AttenuationObject.IsInsideTree())
            attPos = AttenuationObject.GlobalPosition.AsFmodVector();

        FmodServer.Listeners.SetAttributes(ActualIndex, ref attributes, attPos);
    }

    public override void _ExitTree()
    {
        if (Engine.IsEditorHint()) return;
        if (ActualIndex >= 0 && FmodServer.Instance != null && FmodServer.Instance.IsInitialized)
            FmodServer.Listeners.Unregister(ActualIndex);
        ActualIndex = -1;
    }

    public override string[] _GetConfigurationWarnings()
    {
        var warnings = new List<string>();
        if (_listenerIndex is < -1 or >= 8)
            warnings.Add("ListenerIndex must be -1 (auto-assign) or between 0 and 7.");
        if (AttenuationObject == this)

            warnings.Add("AttenuationObject cannot be set to the listener itself.");

        return [.. warnings];
    }
}