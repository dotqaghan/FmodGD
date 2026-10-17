using System;
using System.Collections.Generic;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;
using Godot.Collections;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Plays an FMOD Studio event at this node's 2D position with game triggers and physics tracking.
/// </summary>
[Tool]
[GlobalClass]
[Icon("res://addons/FmodGD/icons/FmodEventEmitter2D.svg")]
public partial class FmodEventEmitter2D : Node2D, IFmodEventEmitter
{
    [Signal]
    public delegate void EventStateChangedEventHandler(int callbackType);

    [Signal]
    public delegate void MarkerHitEventHandler(string markerName, int positionMs);

    [Signal]
    public delegate void TimelineBeatEventHandler(int bar, int beat, int position, float tempo, int timeSignatureUpper,
        int timeSignatureLower);

    [Signal]
    public delegate void TimelineMarkerEventHandler(string name, int position);

    /// <summary>
    ///     Update the attributes of this event to match the node's position.
    /// </summary>
    [Export] public bool Attached = true;

    /// <summary>
    ///     PhysicsBody2D to retrieve physics velocity from. If unassigned, searches the parent hierarchy.
    /// </summary>
    [Export] public PhysicsBody2D? PhysicsBody;

    private FmodVelocityTracker2D _velocityTracker;

    public FmodEventEmitter2D()
    {
        Playback = new FmodEventPlayback(this);

        Playback.OnInstanceCreated += instance => { instance.Attributes3D = GetFmod3DAttributes(); };

        Playback.OnTimelineBeat += (bar, beat, pos, tempo, tsUpper, tsLower) =>
            EmitSignal(SignalName.TimelineBeat, bar, beat, pos, tempo, tsUpper, tsLower);

        Playback.OnTimelineMarker += (name, pos) =>
        {
            EmitSignal(SignalName.TimelineMarker, name, pos);
            EmitSignal(SignalName.MarkerHit, name, pos);
        };

        Playback.OnEventStateChanged += type =>
            EmitSignal(SignalName.EventStateChanged, type);
    }

    /// <summary>
    ///     Game event that starts audio playback.
    /// </summary>
    [Export]
    public FmodTriggerEvent PlayOn
    {
        get => Playback.PlayOn;
        set
        {
            Playback.PlayOn = value;
            UpdateConfigurationWarnings();
        }
    }

    /// <summary>
    ///     Game event that stops audio playback.
    /// </summary>
    [Export]
    public FmodTriggerEvent StopOn
    {
        get => Playback.StopOn;
        set => Playback.StopOn = value;
    }

    /// <summary>
    ///     Play event on startup. Aliases PlayOn = FmodTriggerEvent.Ready.
    /// </summary>
    public bool Autoplay
    {
        get => Playback.Autoplay;
        set => Playback.Autoplay = value;
    }

    /// <summary>
    ///     Optional trigger source node. If unassigned, automatically detects parent node (Area2D, Button, etc.).
    /// </summary>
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
    ///     Optional group name filter for physics/area collision triggers (e.g. "player").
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

    [Export]
    public bool PreloadSamples
    {
        get => Playback.PreloadSamples;
        set => Playback.PreloadSamples = value;
    }

    /// <summary>
    ///     Optional audio table key or programmer sound identifier for Programmer Instruments.
    /// </summary>
    [Export]
    public string ProgrammerSoundKey
    {
        get => Playback.ProgrammerSoundKey;
        set => Playback.ProgrammerSoundKey = value;
    }

    /// <summary>
    ///     Gets whether this emitter is currently virtualized (stopped/culled due to distance outside max attenuation).
    /// </summary>
    public bool IsVirtual => Playback.IsVirtual;

    public FmodEventPlayback Playback { get; }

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

    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public float Volume
    {
        get => Playback.Volume;
        set => Playback.Volume = value;
    }

    [Export]
    public bool AutoRelease
    {
        get => Playback.AutoRelease;
        set => Playback.AutoRelease = value;
    }

    [Export]
    public bool PreloadEvent
    {
        get => Playback.PreloadEvent;
        set => Playback.PreloadEvent = value;
    }

    [Export]
    public bool AllowFadeout
    {
        get => Playback.AllowFadeout;
        set => Playback.AllowFadeout = value;
    }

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

    public FmodEventInstance? FmodEventInstance => Playback.FmodEventInstance;

    /// <summary>
    ///     Retrieves current min/max attenuation distances and 3D status.
    ///     Accounts for OverrideAttenuation if active.
    /// </summary>
    public bool GetMinMaxDistance(out float min, out float max, out bool is3D)
    {
        return Playback.GetMinMaxDistance(out min, out max, out is3D);
    }

    public void Play()
    {
        Playback.Play();
    }

    public void Stop(bool allowFadeOut = true)
    {
        Playback.Stop(allowFadeOut);
    }

    public void Stop(Fmod.Studio.StopMode mode)
    {
        Playback.Stop(mode);
    }

    public void KeyOff()
    {
        Playback.KeyOff();
    }

    public void SetParameter(string name, float value, bool ignoreSeekSpeed = false)
    {
        Playback.SetParameter(name, value, ignoreSeekSpeed);
    }

    public float GetParameter(string name)
    {
        return Playback.GetParameter(name);
    }

    public void SetParameter(ulong id, float value, bool ignoreSeekSpeed = false)
    {
        Playback.SetParameter(id, value, ignoreSeekSpeed);
    }

    public float GetParameter(ulong id)
    {
        return Playback.GetParameter(id);
    }

    public Fmod.Result GetEventDescription(out FmodEventDescription desc)
    {
        return Playback.GetEventDescription(out desc);
    }

    public bool TryGetEventDescription(out FmodEventDescription? desc)
    {
        return Playback.TryGetEventDescription(out desc);
    }

    public Fmod.Studio.PlaybackState GetPlaybackState()
    {
        return Playback.GetPlaybackState();
    }

    public bool IsPlaying()
    {
        return Playback.IsPlaying();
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
                $"Trigger event '{PlayOn}' requires TriggerSource or parent node to be an Area or CollisionObject.");

        return [.. warnings];
    }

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

    /// <summary>Plays this event with an optional dynamic dialogue/programmer sound key.</summary>
    public void PlayDialogue(string? key = null)
    {
        Playback.PlayDialogue(key);
    }

    public override void _Draw()
    {
        if (!Engine.IsEditorHint()) return;
        if (!GetMinMaxDistance(out var min, out var max, out var is3D) || !is3D) return;

        var ppm = FmodServerConfig.PixelsPerMeter;
        if (min > 0f) DrawArc(Vector2.Zero, min * ppm, 0, Mathf.Tau, 32, new Color(0.2f, 0.85f, 1.0f, 0.8f), 1.5f);
        if (max > 0f) DrawArc(Vector2.Zero, max * ppm, 0, Mathf.Tau, 64, new Color(1.0f, 0.65f, 0.15f, 0.6f), 1.5f);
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
        var velocity2D = _velocityTracker.CalculateVelocity(GlobalPosition, delta, PhysicsBody, FmodServerConfig.PixelsPerMeter);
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

    private Fmod.Attributes3D GetFmod3DAttributes(Vector2 velocity2D = default)
    {
        return GlobalTransform.ToFmodAttributes(FmodServerConfig.PixelsPerMeter, velocity2D);
    }

    public void SetupInstance(string? eventPath = null)
    {
        Playback.SetupInstance(eventPath);
    }

    public void DestroyInstance()
    {
        Playback.DestroyInstance();
    }

    public new void NotifyPropertyListChanged()
    {
        CallDeferred("notify_property_list_changed");
        if (Engine.IsEditorHint() && GetParent() is { } parent) parent.CallDeferred("notify_property_list_changed");
    }

    public override Array<Dictionary> _GetPropertyList()
    {
        var properties = new Array<Dictionary>();
        Playback.HandleGetPropertyList(properties);
        return properties;
    }

    public override Variant _Get(StringName property)
    {
        return Playback.HandleGet(property, out var val) ? val : default;
    }

    public override bool _Set(StringName property, Variant value)
    {
        return Playback.HandleSet(property, value, NotifyPropertyListChanged);
    }
}