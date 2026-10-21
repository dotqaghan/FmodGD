using System;
using System.Collections.Generic;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Plays an FMOD Studio event at this node's 3D position with doppler velocity tracking, distance culling, and
///       attenuation gizmos.
/// </summary>
[Tool]
[GlobalClass]
[Icon("res://addons/FmodGD/icons/FmodEventEmitter3D.svg")]
public partial class FmodEventEmitter3D : Node3D, IFmodSpatialEventEmitter
{
    [Signal]
    public delegate void EventStateChangedEventHandler(int callbackType);

    [Signal]
    public delegate void TimelineBeatEventHandler(int bar, int beat, int position, float tempo, int timeSignatureUpper,
        int timeSignatureLower);

    [Signal]
    public delegate void TimelineMarkerEventHandler(string name, int position);

    [Obsolete("Use TimelineMarker signal or OnTimelineMarker instead.")]
    public event Action<string, int>? MarkerHit
    {
        add => Playback.OnTimelineMarker += value;
        remove => Playback.OnTimelineMarker -= value;
    }

    private FmodVelocityTracker3D _velocityTracker;

    public FmodEventEmitter3D()
    {
        Playback = new FmodEventPlayback(this);

        Playback.OnInstanceCreated += instance => { instance.Attributes3D = GlobalTransform.ToFmodAttributes(); };

        Playback.OnTimelineBeat += (bar, beat, pos, tempo, tsUpper, tsLower) =>
            EmitSignal(SignalName.TimelineBeat, bar, beat, pos, tempo, tsUpper, tsLower);

        Playback.OnTimelineMarker += (name, pos) =>
            EmitSignal(SignalName.TimelineMarker, name, pos);

        Playback.OnEventStateChanged += type =>
            EmitSignal(SignalName.EventStateChanged, type);
    }

    #region Primary Setup

    /// <summary>
    ///     The FMOD Studio event to play.
    /// </summary>
    [Export]
    public FmodEventReference? Event
    {
        get => Playback.Event;
        set
        {
            Playback.Event = value;
            UpdateConfigurationWarnings();
        }
    }

    /// <summary>
    ///     Master volume of this emitter instance (0.0 to 1.0).
    /// </summary>
    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public float Volume
    {
        get => Playback.Volume;
        set => Playback.Volume = value;
    }

    #endregion

    #region Triggers

    /// <summary>
    ///     Game event that starts audio playback.
    /// </summary>
    [ExportGroup("Triggers")]
    [Export]
    public FmodTriggerEvent PlayOn
    {
        get => Playback.PlayOn;
        set
        {
            Playback.PlayOn = value;
            UpdateConfigurationWarnings();
            NotifyPropertyListChanged();
        }
    }

    /// <summary>
    ///     Game event that stops audio playback.
    /// </summary>
    [Export]
    public FmodTriggerEvent StopOn
    {
        get => Playback.StopOn;
        set
        {
            Playback.StopOn = value;
            NotifyPropertyListChanged();
        }
    }

    /// <summary>
    ///     Optional trigger source node. If unassigned, automatically detects parent Area3D or CollisionObject3D.
    /// </summary>
    [ExportSubgroup("Collision Filtering")]
    [Export]
    public Node? TriggerSource
    {
        get => Playback.TriggerHelper.TriggerSource;
        set
        {
            Playback.TriggerHelper.TriggerSource = value;
            UpdateConfigurationWarnings();
        }
    }

    /// <summary>
    ///     Optional group name filter for physics collision triggers (e.g. "player").
    /// </summary>
    [Export]
    public string TargetGroup
    {
        get => Playback.TriggerHelper.TargetGroup;
        set => Playback.TriggerHelper.TargetGroup = value;
    }

    /// <summary>
    ///     Optional explicit node filter for collision triggers.
    /// </summary>
    [Export]
    public Node? TargetNode
    {
        get => Playback.TriggerHelper.TargetNode;
        set => Playback.TriggerHelper.TargetNode = value;
    }

    /// <summary>
    ///     If true, triggers playback only once and then disconnects trigger listeners.
    /// </summary>
    [Export]
    public bool TriggerOnce
    {
        get => Playback.TriggerHelper.TriggerOnce;
        set => Playback.TriggerHelper.TriggerOnce = value;
    }

    #endregion

    #region Attenuation

    /// <summary>
    ///     Override attenuation min and max distance for this 3D event instance.
    /// </summary>
    [ExportGroup("Attenuation")]
    [Export]
    public bool OverrideAttenuation
    {
        get => Playback.OverrideAttenuation;
        set
        {
            Playback.OverrideAttenuation = value;
            UpdateGizmos();
        }
    }

    /// <summary>
    ///     Overridden 3D minimum attenuation distance in meters.
    /// </summary>
    [Export(PropertyHint.Range, "0,10000,0.1,or_greater")]
    public float OverrideMinDistance
    {
        get => Playback.OverrideMinDistance;
        set
        {
            Playback.OverrideMinDistance = value;
            UpdateGizmos();
        }
    }

    /// <summary>
    ///     Overridden 3D maximum attenuation distance in meters.
    /// </summary>
    [Export(PropertyHint.Range, "0,10000,0.1,or_greater")]
    public float OverrideMaxDistance
    {
        get => Playback.OverrideMaxDistance;
        set
        {
            Playback.OverrideMaxDistance = value;
            UpdateGizmos();
        }
    }

    #endregion

    #region Parameters

    /// <summary>
    ///     Initial parameter value overrides applied whenever this event starts.
    /// </summary>
    [ExportGroup("Parameters")]
    [Export]
    public Godot.Collections.Dictionary<string, float> InitialParameters
    {
        get => Playback.InitialParameters;
        set => Playback.InitialParameters = value;
    }

    #endregion

    #region Advanced

    /// <summary>
    ///     Whether fading out is allowed when stopping. If false, audio stops immediately.
    /// </summary>
    [ExportGroup("Advanced")]
    [Export]
    public bool AllowFadeout
    {
        get => Playback.AllowFadeout;
        set => Playback.AllowFadeout = value;
    }

    /// <summary>
    ///     If true, queue_frees this node automatically once playback finishes.
    /// </summary>
    [Export]
    public bool AutoRelease
    {
        get => Playback.AutoRelease;
        set => Playback.AutoRelease = value;
    }

    /// <summary>
    ///     Preloads the non-streaming sample data for this event during startup.
    /// </summary>
    [Export]
    public bool PreloadSamples
    {
        get => Playback.PreloadSamples;
        set => Playback.PreloadSamples = value;
    }

    /// <summary>
    ///     Automatically updates 3D position and orientation of the event to match this node.
    /// </summary>
    [Export]
    public bool Attached { get; set; } = true;

    /// <summary>
    ///     Optional PhysicsBody3D to retrieve physics velocity from for Doppler effects.
    ///     If unassigned, automatically searches the parent hierarchy.
    /// </summary>
    [Export] public PhysicsBody3D? PhysicsBody;

    /// <summary>
    ///     Optional audio table key or programmer sound identifier for Programmer Instruments.
    /// </summary>
    [Export]
    public string ProgrammerSoundKey
    {
        get => Playback.ProgrammerSoundKey;
        set => Playback.ProgrammerSoundKey = value;
    }

    #endregion

    #region API Properties & Methods

    public FmodEventPlayback Playback { get; }

    public string EventPath
    {
        get => Playback.EventPath;
        set => Playback.EventPath = value;
    }

    public string EventGuid
    {
        get => Playback.EventGuid;
        set => Playback.EventGuid = value;
    }

    public bool Autoplay
    {
        get => Playback.Autoplay;
        set => Playback.Autoplay = value;
    }

    public bool PreloadEvent
    {
        get => Playback.PreloadEvent;
        set => Playback.PreloadEvent = value;
    }

    public bool IsVirtual => Playback.IsVirtual;

    public FmodEventInstance? FmodEventInstance => Playback.FmodEventInstance;

    public bool GetMinMaxDistance(out float min, out float max, out bool is3D) =>
        Playback.GetMinMaxDistance(out min, out max, out is3D);

    public void Play() => Playback.Play();
    public void PlayOneShot() => Playback.PlayOneShot();
    public void Stop(bool allowFadeOut = true) => Playback.Stop(allowFadeOut);
    public void Stop(Fmod.Studio.StopMode mode) => Playback.Stop(mode);
    public void KeyOff() => Playback.KeyOff();
    public void SetPaused(bool paused) => Playback.SetPaused(paused);
    public bool IsPaused() => Playback.IsPaused();

    public void SetParameter(string name, float value, bool ignoreSeekSpeed = false) =>
        Playback.SetParameter(name, value, ignoreSeekSpeed);

    public float GetParameter(string name) => Playback.GetParameter(name);

    public void SetParameter(ulong id, float value, bool ignoreSeekSpeed = false) =>
        Playback.SetParameter(id, value, ignoreSeekSpeed);

    public float GetParameter(ulong id) => Playback.GetParameter(id);
    public Fmod.Result GetEventDescription(out FmodEventDescription desc) => Playback.GetEventDescription(out desc);
    public bool TryGetEventDescription(out FmodEventDescription? desc) => Playback.TryGetEventDescription(out desc);
    public Fmod.Studio.PlaybackState GetPlaybackState() => Playback.GetPlaybackState();
    public bool IsPlaying() => Playback.IsPlaying();
    public void PlayDialogue(string? key = null) => Playback.PlayDialogue(key);
    public void SetupInstance(string? eventPath = null) => Playback.SetupInstance(eventPath);
    public void DestroyInstance() => Playback.DestroyInstance();

    public event Action<Fmod.Studio.EventCallbackType, FmodEventInstance>? OnEventCallback
    {
        add => Playback.OnEventCallback += value;
        remove => Playback.OnEventCallback -= value;
    }

    public event Action<Fmod.Studio.EventCallbackType, FmodEventInstance, IntPtr>? OnAudioThreadEventCallback
    {
        add => Playback.OnAudioThreadEventCallback += value;
        remove => Playback.OnAudioThreadEventCallback -= value;
    }

    #endregion

    #region Lifecycle & Engine Notifications

    public override string[] _GetConfigurationWarnings()
    {
        var warnings = new List<string>();
        if (Event == null || (string.IsNullOrEmpty(Event.Path) && string.IsNullOrEmpty(Event.Guid)))
            warnings.Add("An FMOD event reference must be set for this emitter to play sound.");

        if (PlayOn is not (FmodTriggerEvent.BodyEntered or FmodTriggerEvent.BodyExited or FmodTriggerEvent.AreaEntered
            or FmodTriggerEvent.AreaExited)) return [.. warnings];

        var source = TriggerSource ?? GetParent();
        if (source is not Area3D and not CollisionObject3D)
            warnings.Add(
                $"Trigger event '{PlayOn}' requires TriggerSource or parent node to be an Area3D or CollisionObject3D.");

        return [.. warnings];
    }

    public override void _EnterTree()
    {
        if (Engine.IsEditorHint()) return;
        Playback.OnEnterTree();
    }

    public override void _Ready()
    {
        if (Engine.IsEditorHint()) return;
        Playback.OnReady();
        _velocityTracker.Reset(GlobalPosition);

        PhysicsBody ??= FmodSpatialHelper.FindPhysicsBody3D(GetParent());
    }

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint()) return;

        Playback.Update(delta);

        if (!Attached || Playback.FmodEventInstance == null) return;
        var velocity = _velocityTracker.CalculateVelocity(GlobalPosition, delta, PhysicsBody);
        Playback.FmodEventInstance.Attributes3D = GlobalTransform.ToFmodAttributes(velocity);
    }

    public override void _ExitTree()
    {
        if (Engine.IsEditorHint()) return;
        Playback.OnExitTree();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete)
        {
            Playback.DestroyInstance();
            return;
        }

        if (Engine.IsEditorHint()) return;
        Playback.OnNotification(what);
    }

    #endregion

    #region Editor Helpers

    public new void NotifyPropertyListChanged()
    {
        CallDeferred("notify_property_list_changed");
        if (Engine.IsEditorHint() && GetParent() is { } parent) parent.CallDeferred("notify_property_list_changed");
    }

    #endregion
}