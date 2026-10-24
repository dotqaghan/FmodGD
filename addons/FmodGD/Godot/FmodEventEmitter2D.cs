using System;
using System.Collections.Generic;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Plays an FMOD Studio event at this node's 2D position with doppler velocity tracking, distance culling, and 2D
///     canvas attenuation circles.
/// </summary>
[Tool]
[GlobalClass]
[Icon("res://addons/FmodGD/icons/FmodEventEmitter2D.svg")]
public partial class FmodEventEmitter2D : Node2D, IFmodSpatialEventEmitter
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

    private FmodVelocityTracker2D _velocityTracker;

    public FmodEventEmitter2D()
    {
        Playback = new FmodEventPlayback(this);

        Playback.OnInstanceCreated += instance => { instance.Attributes3D = GetFmod3DAttributes(); };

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
    ///     Optional trigger source node. If unassigned, automatically detects parent Area2D or CollisionObject2D.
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
    ///     Override attenuation min and max distance for this 2D event instance.
    /// </summary>
    [ExportGroup("Attenuation")]
    [Export]
    public bool OverrideAttenuation
    {
        get => Playback.OverrideAttenuation;
        set
        {
            Playback.OverrideAttenuation = value;
            QueueRedraw();
        }
    }

    /// <summary>
    ///     Overridden 2D minimum attenuation distance in meters (scaled by PixelsPerMeter).
    /// </summary>
    [Export(PropertyHint.Range, "0,10000,0.1,or_greater")]
    public float OverrideMinDistance
    {
        get => Playback.OverrideMinDistance;
        set
        {
            Playback.OverrideMinDistance = value;
            QueueRedraw();
        }
    }

    /// <summary>
    ///     Overridden 2D maximum attenuation distance in meters (scaled by PixelsPerMeter).
    /// </summary>
    [Export(PropertyHint.Range, "0,10000,0.1,or_greater")]
    public float OverrideMaxDistance
    {
        get => Playback.OverrideMaxDistance;
        set
        {
            Playback.OverrideMaxDistance = value;
            QueueRedraw();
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
    ///     Automatically updates 2D/3D position of the event to match this node.
    /// </summary>
    [Export]
    public bool Attached { get; set; } = true;

    /// <summary>
    ///     Optional PhysicsBody2D to retrieve physics velocity from for Doppler effects.
    ///     If unassigned, automatically searches the parent hierarchy.
    /// </summary>
    [Export] public PhysicsBody2D? PhysicsBody;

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

    #region 2D Gizmos & Lifecycle

    public override void _Draw()
    {
        if (!Engine.IsEditorHint()) return;
        if (!GetMinMaxDistance(out var min, out var max, out var is3D) || !is3D) return;

        var ppm = FmodServerConfig.PixelsPerMeter;
        if (min > 0f) DrawArc(Vector2.Zero, min * ppm, 0, Mathf.Tau, 32, new Color(0.2f, 0.85f, 1.0f, 0.8f), 1.5f);
        if (max > 0f) DrawArc(Vector2.Zero, max * ppm, 0, Mathf.Tau, 64, new Color(1.0f, 0.65f, 0.15f, 0.6f), 1.5f);
    }

    public override string[] _GetConfigurationWarnings()
    {
        var warnings = new List<string>();
        if (Event == null || (string.IsNullOrEmpty(Event.Path) && string.IsNullOrEmpty(Event.Guid)))
            warnings.Add("An FMOD event reference must be set for this emitter to play sound.");

        if (PlayOn is not (FmodTriggerEvent.BodyEntered or FmodTriggerEvent.BodyExited or FmodTriggerEvent.AreaEntered
            or FmodTriggerEvent.AreaExited)) return [.. warnings];

        var source = TriggerSource ?? GetParent();
        if (source is not Area2D and not CollisionObject2D)
            warnings.Add(
                $"Trigger event '{PlayOn}' requires TriggerSource or parent node to be an Area2D or CollisionObject2D.");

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

        PhysicsBody ??= FmodSpatialHelper.FindPhysicsBody2D(GetParent());
    }

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint()) return;

        Playback.Update(delta);

        if (!Attached || Playback.FmodEventInstance == null) return;
        var velocity2D =
            _velocityTracker.CalculateVelocity(GlobalPosition, delta, PhysicsBody, FmodServerConfig.PixelsPerMeter);
        Playback.FmodEventInstance.Attributes3D = GetFmod3DAttributes(velocity2D);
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

    private Fmod._3DAttributes GetFmod3DAttributes(Vector2 velocity2D = default)
    {
        return GlobalTransform.ToFmodAttributes(FmodServerConfig.PixelsPerMeter, velocity2D);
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