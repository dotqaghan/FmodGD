using System.Collections.Generic;
using Addons.FmodGD.Interop;
using Godot;

namespace Addons.FmodGD;

using Interop_Fmod = Fmod;

/// <summary>
///     Informs the FMOD server about 2D listener position and orientation.
/// </summary>
[Tool]
[GlobalClass]
[Icon("res://addons/FmodGD/icons/FmodListener.svg")]
public partial class FmodListener2D : Node2D
{
    /// <summary>
    ///     When enabled the instance will stop updating the listener transform, locking it in place for FMOD
    /// </summary>
    [Export] public bool IsLocked;

    /// <summary>
    ///     Optional PhysicsBody2D (CharacterBody2D, RigidBody2D) to retrieve physics velocity from. If unassigned,
    ///     automatically searches the parent hierarchy.
    /// </summary>
    [Export] public PhysicsBody2D? PhysicsBody;

    private Node2D? _attenuationObject;
    private int _listenerIndex = -1;

    private FmodVelocityTracker2D _velocityTracker;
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
    ///     Optional Node2D whose position is used for distance attenuation calculations,
    ///     while orientation and stereo panning follow this listener node.
    /// </summary>
    [Export]
    public Node2D? AttenuationObject
    {
        get => _attenuationObject;
        set
        {
            _attenuationObject = value;
            UpdateConfigurationWarnings();
        }
    }

    public int ActualIndex { get; private set; } = -1;

    /// <summary>Relative contribution of this listener if multiple are active (0.0 to 1.0)</summary>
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

        PhysicsBody ??= FmodSpatialHelper.FindPhysicsBody2D(GetParent());
    }

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint()) return;
        if (IsLocked || ActualIndex < 0) return;
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized) return;

        var ppm = FmodServerConfig.PixelsPerMeter;
        var velocity2D = _velocityTracker.CalculateVelocity(GlobalPosition, delta, PhysicsBody, ppm);
        var attributes = GlobalTransform.ToFmodAttributes(ppm, velocity2D);
        Fmod.Vector? attPos = null;
        if (AttenuationObject != null && IsInstanceValid(AttenuationObject) && AttenuationObject.IsInsideTree())
            attPos = new Fmod.Vector
            {
                X = AttenuationObject.GlobalPosition.X / ppm,
                Y = 0,
                Z = AttenuationObject.GlobalPosition.Y / ppm
            };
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
        if (_listenerIndex is < -1 or >= 8) warnings.Add("ListenerIndex must be -1 (auto-assign) or between 0 and 7.");
        if (AttenuationObject == this) warnings.Add("AttenuationObject cannot be set to the listener itself.");
        return [.. warnings];
    }
}