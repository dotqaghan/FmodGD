using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;

namespace Addons.FmodGD.Studio;

/// <summary>
///     Instance of an <see cref="FmodEventDescription" />.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.Studio.EventInstance" />.
/// </remarks>
public class FmodEventInstance : FmodResource
{
    private static readonly ConcurrentDictionary<IntPtr, FmodEventInstance> _instanceRegistry = new();

    private Action<FmodEventInstance, IntPtr>? _createProgrammerSound;

    private Action<FmodEventInstance>? _created;

    private Action<FmodEventInstance, IntPtr>? _destroyProgrammerSound;

    private Action<FmodEventInstance>? _destroyed;

    private Fmod.Studio.EventInstance _handle;

    private EventCallback? _managedCallback;

    private Action<FmodEventInstance, IntPtr>? _nestedTimelineBeat;

    private Action<FmodEventInstance, IntPtr>? _pluginCreated;

    private Action<FmodEventInstance, IntPtr>? _pluginDestroyed;

    private Action<FmodEventInstance>? _realToVirtual;

    private Action<FmodEventInstance>? _restarted;

    private Action<FmodEventInstance, IntPtr>? _soundPlayed;

    private Action<FmodEventInstance, IntPtr>? _soundStopped;

    private Action<FmodEventInstance, IntPtr>? _startEventCommand;

    private Action<FmodEventInstance>? _startFailed;

    private Action<FmodEventInstance>? _started;

    private Action<FmodEventInstance>? _starting;

    private Action<FmodEventInstance>? _stopped;

    private Action<FmodEventInstance, IntPtr>? _timelineBeat;

    private Action<FmodEventInstance, IntPtr>? _timelineMarker;

    private Action<FmodEventInstance>? _virtualToReal;

    private string? _audioTableKey;
    private FmodSound? _directProgrammerSound;
    private Func<string, FmodSound?>? _programmerSoundResolver;
    private bool _autoReleaseProgrammerSound;
    private FmodSound? _activeInjectedSound;
    private Action<string, int>? _markerHit;
    private readonly ConcurrentQueue<(string Name, int Position)> _deferredMarkers = new();

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.Studio.EventInstance" /> handle.
    /// </summary>
    /// <param name="handle">Underlying FMOD Studio EventInstance struct handle.</param>
    /// <param name="owner">If true, this instance will release the native handle when disposed.</param>
    public FmodEventInstance(Fmod.Studio.EventInstance handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.Studio.EventInstance" /> struct.
    /// </summary>
    public Fmod.Studio.EventInstance Native => _handle;

    private bool HasActiveSubscriptions =>
        _managedCallback != null ||
        _created != null ||
        _destroyed != null ||
        _starting != null ||
        _started != null ||
        _restarted != null ||
        _stopped != null ||
        _startFailed != null ||
        _createProgrammerSound != null ||
        _destroyProgrammerSound != null ||
        _pluginCreated != null ||
        _pluginDestroyed != null ||
        _timelineMarker != null ||
        _markerHit != null ||
        _audioTableKey != null ||
        _directProgrammerSound != null ||
        _programmerSoundResolver != null ||
        _timelineBeat != null ||
        _soundPlayed != null ||
        _soundStopped != null ||
        _realToVirtual != null ||
        _virtualToReal != null ||
        _startEventCommand != null ||
        _nestedTimelineBeat != null;

    private unsafe void EnsureNativeCallback()
    {
        if (IsDisposed) return;
        if (_handle.Handle == null || _instanceRegistry.ContainsKey((IntPtr)_handle.Handle)) return;
        _instanceRegistry[(IntPtr)_handle.Handle] = this;
        var result = _handle.SetCallback(&NativeEventCallback, Fmod.Studio.EventCallbackType.All);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe void CheckAndUnregisterNativeCallback()
    {
        if (HasActiveSubscriptions || _handle.Handle == null) return;

        var key = (IntPtr)_handle.Handle;
        _instanceRegistry.TryRemove(key, out _);
        _ = _handle.SetCallback(null, Fmod.Studio.EventCallbackType.All);
    }

    /// <summary>
    ///     Raised when the event instance is fully created.
    /// </summary>
    public event Action<FmodEventInstance>? Created
    {
        add
        {
            _created += value;
            EnsureNativeCallback();
        }
        remove
        {
            _created -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when the event instance is just about to be destroyed.
    /// </summary>
    public event Action<FmodEventInstance>? Destroyed
    {
        add
        {
            _destroyed += value;
            EnsureNativeCallback();
        }
        remove
        {
            _destroyed -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when playback is starting.
    /// </summary>
    public event Action<FmodEventInstance>? Starting
    {
        add
        {
            _starting += value;
            EnsureNativeCallback();
        }
        remove
        {
            _starting -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when playback has started.
    /// </summary>
    public event Action<FmodEventInstance>? Started
    {
        add
        {
            _started += value;
            EnsureNativeCallback();
        }
        remove
        {
            _started -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when playback has restarted.
    /// </summary>
    public event Action<FmodEventInstance>? Restarted
    {
        add
        {
            _restarted += value;
            EnsureNativeCallback();
        }
        remove
        {
            _restarted -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when playback has stopped.
    /// </summary>
    public event Action<FmodEventInstance>? Stopped
    {
        add
        {
            _stopped += value;
            EnsureNativeCallback();
        }
        remove
        {
            _stopped -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when playback failed to start due to polyphony or other restrictions.
    /// </summary>
    public event Action<FmodEventInstance>? StartFailed
    {
        add
        {
            _startFailed += value;
            EnsureNativeCallback();
        }
        remove
        {
            _startFailed -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when a programmer sound is about to play.
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? CreateProgrammerSound
    {
        add
        {
            _createProgrammerSound += value;
            EnsureNativeCallback();
        }
        remove
        {
            _createProgrammerSound -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when a programmer sound has stopped playing.
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? DestroyProgrammerSound
    {
        add
        {
            _destroyProgrammerSound += value;
            EnsureNativeCallback();
        }
        remove
        {
            _destroyProgrammerSound -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when a DSP plug-in instance is created.
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? PluginCreated
    {
        add
        {
            _pluginCreated += value;
            EnsureNativeCallback();
        }
        remove
        {
            _pluginCreated -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when a DSP plug-in instance is destroyed.
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? PluginDestroyed
    {
        add
        {
            _pluginDestroyed += value;
            EnsureNativeCallback();
        }
        remove
        {
            _pluginDestroyed -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when the timeline passes a named marker.
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? TimelineMarker
    {
        add
        {
            _timelineMarker += value;
            EnsureNativeCallback();
        }
        remove
        {
            _timelineMarker -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised on the Godot main thread when playback head reaches a named timeline marker (useful for subtitles and sync).
    /// </summary>
    public event Action<string, int>? MarkerHit
    {
        add
        {
            _markerHit += value;
            EnsureNativeCallback();
        }
        remove
        {
            _markerHit -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Configures this event instance to automatically resolve and play an audio asset from loaded Audio Tables using the specified key.
    ///     Injected sounds are created and released automatically on audio callbacks.
    /// </summary>
    /// <param name="audioTableKey">The audio table string key (e.g. "welcome", "npc_quest_01").</param>
    public void SetProgrammerSound(string audioTableKey)
    {
        _audioTableKey = audioTableKey;
        _directProgrammerSound = null;
        _programmerSoundResolver = null;
        _autoReleaseProgrammerSound = true;
        EnsureNativeCallback();
    }

    /// <summary>
    ///     Configures this event instance to use a pre-created FMOD <see cref="FmodSound" /> for its Programmer Instrument.
    /// </summary>
    /// <param name="sound">The sound object to inject.</param>
    /// <param name="autoReleaseOnDestroy">If true, the sound will be automatically disposed when the programmer instrument finishes playing.</param>
    public void SetProgrammerSound(FmodSound sound, bool autoReleaseOnDestroy = false)
    {
        _directProgrammerSound = sound;
        _audioTableKey = null;
        _programmerSoundResolver = null;
        _autoReleaseProgrammerSound = autoReleaseOnDestroy;
        EnsureNativeCallback();
    }

    /// <summary>
    ///     Configures this event instance to dynamically resolve sounds using a callback delegate.
    /// </summary>
    /// <param name="soundResolver">Delegate taking the programmer instrument name and returning a <see cref="FmodSound" />.</param>
    /// <param name="autoReleaseOnDestroy">If true, the returned sound will be automatically disposed when finished.</param>
    public void SetProgrammerSound(Func<string, FmodSound?> soundResolver, bool autoReleaseOnDestroy = true)
    {
        _programmerSoundResolver = soundResolver;
        _audioTableKey = null;
        _directProgrammerSound = null;
        _autoReleaseProgrammerSound = autoReleaseOnDestroy;
        EnsureNativeCallback();
    }

    /// <summary>
    ///     Loads an external audio file (from res://, user://, or OS path) and assigns it as a Programmer Sound.
    ///     Automatically releases the loaded sound when finished.
    /// </summary>
    public void SetProgrammerSoundFile(string filePath, Fmod.Mode mode = Fmod.Mode.Default)
    {
        var core = System.CoreSystem;
        var sound = core.CreateSound(filePath, Fmod.Mode.LoopNormal | Fmod.Mode.CreateCompressedSample | Fmod.Mode.NonBlocking | mode);
        SetProgrammerSound(sound, autoReleaseOnDestroy: true);
    }

    internal void DispatchMarkerHit(string markerName, int positionMs)
    {
        _markerHit?.Invoke(markerName, positionMs);
    }

    /// <summary>
    ///     Processes and dispatches any pending timeline markers queued on this instance.
    ///     Called automatically on the main thread when FmodServer updates.
    /// </summary>
    public void ProcessPendingMarkers()
    {
        while (_deferredMarkers.TryDequeue(out var marker))
        {
            _markerHit?.Invoke(marker.Name, marker.Position);
        }
    }

    /// <summary>
    ///     Raised when the timeline hits a beat in a tempo section
    ///     .
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? TimelineBeat
    {
        add
        {
            _timelineBeat += value;
            EnsureNativeCallback();
        }
        remove
        {
            _timelineBeat -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when the event plays a sound.
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? SoundPlayed
    {
        add
        {
            _soundPlayed += value;
            EnsureNativeCallback();
        }
        remove
        {
            _soundPlayed -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when the event finishes playing a sound.
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? SoundStopped
    {
        add
        {
            _soundStopped += value;
            EnsureNativeCallback();
        }
        remove
        {
            _soundStopped -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when the event becomes virtual.
    /// </summary>
    public event Action<FmodEventInstance>? RealToVirtual
    {
        add
        {
            _realToVirtual += value;
            EnsureNativeCallback();
        }
        remove
        {
            _realToVirtual -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when the event becomes real.
    /// </summary>
    public event Action<FmodEventInstance>? VirtualToReal
    {
        add
        {
            _virtualToReal += value;
            EnsureNativeCallback();
        }
        remove
        {
            _virtualToReal -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when a new event is started by a start event command.
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? StartEventCommand
    {
        add
        {
            _startEventCommand += value;
            EnsureNativeCallback();
        }
        remove
        {
            _startEventCommand -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    /// <summary>
    ///     Raised when the timeline hits a beat in a tempo section of a nested event.
    /// </summary>
    public event Action<FmodEventInstance, IntPtr>? NestedTimelineBeat
    {
        add
        {
            _nestedTimelineBeat += value;
            EnsureNativeCallback();
        }
        remove
        {
            _nestedTimelineBeat -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    public static implicit operator Fmod.Studio.EventInstance(FmodEventInstance? instance)
    {
        instance?.ThrowIfDisposed();
        return instance?._handle ?? default;
    }

    #region Playback Control

    /// <summary>
    ///     The playback state.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         You can poll this function to track the playback state of an event instance.
    ///     </para>
    ///     <para>
    ///         If the instance is invalid, then the state will be set to <see cref="Fmod.Studio.PlaybackState.Stopped" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Start" />
    /// <seealso cref="Stop" />
    /// <seealso cref="Fmod.Studio.EventCallbackType" />
    public Fmod.Studio.PlaybackState PlaybackState => GetPlaybackState();

    /// <summary>
    ///     The pause state.
    /// </summary>
    /// <remarks>
    ///     This function allows pausing/unpausing of an event instance.
    /// </remarks>
    public bool Paused { get => GetPaused(); set => SetPaused(value); }

    private void SetPaused(bool paused)
    {
        ThrowIfDisposed();
        var result = _handle.SetPaused(paused);
        FmodException.ThrowIfFailed(result);
    }

    private bool GetPaused()
    {
        ThrowIfDisposed();
        bool paused;
        unsafe
        {
            var result = _handle.GetPaused(&paused);
            FmodException.ThrowIfFailed(result);
        }

        return paused;
    }

    private Fmod.Studio.PlaybackState GetPlaybackState()
    {
        ThrowIfDisposed();
        Fmod.Studio.PlaybackState state;
        unsafe
        {
            var result = _handle.GetPlaybackState(&state);
            FmodException.ThrowIfFailed(result);
        }

        return state;
    }

    /// <summary>
    ///     Starts playback.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         If the instance was already playing then calling this function will restart the event.
    ///     </para>
    ///     <para>
    ///         Generally it is a best practice to call <see cref="FmodResource.Release" /> on event instances immediately after starting
    ///         them, unless you want to play the event instance multiple times or explicitly stop it and start it again later.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Stop" />
    public void Start()
    {
        ThrowIfDisposed();
        var result = _handle.Start();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Stops playback.
    /// </summary>
    /// <param name="mode">
    ///     Stop mode. (<see cref="Fmod.Studio.StopMode" />)
    /// </param>
    /// <seealso cref="Start" />
    public void Stop(Fmod.Studio.StopMode mode = Fmod.Studio.StopMode.AllowFadeOut)
    {
        ThrowIfDisposed();
        var result = _handle.Stop(mode);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Allow an event to continue past a sustain point.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Multiple sustain points may be bypassed ahead of time and the key off count will be decremented each time the
    ///         timeline cursor passes a sustain point.
    ///     </para>
    ///     <para>
    ///         This function returns <see cref="Fmod.Result.ErrEventNotFound" /> if the event has no sustain points.
    ///     </para>
    /// </remarks>
    public void KeyOff()
    {
        ThrowIfDisposed();
        var result = _handle.KeyOff();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Playback Properties

    /// <summary>
    ///     The pitch multiplier.
    /// </summary>
    /// <remarks>
    ///     The pitch multiplier is used to modulate the event instance's pitch. The pitch multiplier can be set to any
    ///     value greater than or equal to zero but the final combined pitch is clamped to the range [0, 100] before being
    ///     applied.
    /// </remarks>
    /// <seealso cref="Pitch" />
    public float Pitch { get => GetPitch().Pitch; set => SetPitch(value); }

    /// <summary>
    ///     The final combined pitch multiplier.
    /// </summary>
    /// <remarks>
    ///     The final combined value combines the pitch set using <see cref="Pitch" /> with
    ///     the result of any automation or modulation. The final combined pitch is calculated asynchronously when the
    ///     Studio system updates.
    /// </remarks>
    public float FinalPitch { get => GetPitch().FinalPitch; set => SetPitch(value); }

    /// <summary>
    ///     Sets the timeline cursor position.
    /// </summary>
    /// <seealso cref="TimelinePosition" />
    public int TimelinePosition { get => GetTimelinePosition(); set => SetTimelinePosition(value); }

    /// <summary>
    ///     The volume level.
    /// </summary>
    /// <remarks>
    ///     This volume is applied as a scaling factor for the event volume. It does not override the volume level set
    ///     in FMOD Studio, nor any internal volume automation or modulation.
    /// </remarks>
    /// <seealso cref="Volume" />
    public float Volume { get => GetVolume().Volume; set => SetVolume(value); }

    /// <summary>
    ///     The final combined volume level.
    /// </summary>
    /// <remarks>
    ///     The final combined value returned combines the volume set using the public API with the result of any automation
    ///     or modulation. The final combined volume is calculated asynchronously when the Studio system updates.
    /// </remarks>
    public float FinalVolume => GetVolume().FinalVolume;

    /// <summary>
    ///     The virtualization state.
    /// </summary>
    /// <remarks>
    ///     This function checks whether an event instance has been virtualized due to the polyphony limit being exceeded.
    ///     For more information, see the Virtual Voice System section of the Managing Resources in the Core API chapter.
    /// </remarks>
    public bool IsVirtual => GetIsVirtual();

    private void SetPitch(float pitch)
    {
        ThrowIfDisposed();
        var result = _handle.SetPitch(pitch);
        FmodException.ThrowIfFailed(result);
    }

    private (float Pitch, float FinalPitch) GetPitch()
    {
        ThrowIfDisposed();
        float pitch, finalPitch;
        unsafe
        {
            var result = _handle.GetPitch(&pitch, &finalPitch);
            FmodException.ThrowIfFailed(result);
        }

        return (pitch, finalPitch);
    }

    private void SetTimelinePosition(int position)
    {
        ThrowIfDisposed();
        var result = _handle.SetTimelinePosition(position);
        FmodException.ThrowIfFailed(result);
    }

    private int GetTimelinePosition()
    {
        ThrowIfDisposed();
        int position;
        unsafe
        {
            var result = _handle.GetTimelinePosition(&position);
            FmodException.ThrowIfFailed(result);
        }

        return position;
    }

    private void SetVolume(float volume)
    {
        ThrowIfDisposed();
        var result = _handle.SetVolume(volume);
        FmodException.ThrowIfFailed(result);
    }

    private (float Volume, float FinalVolume) GetVolume()
    {
        ThrowIfDisposed();
        float volume, finalVolume;
        unsafe
        {
            var result = _handle.GetVolume(&volume, &finalVolume);
            FmodException.ThrowIfFailed(result);
        }

        return (volume, finalVolume);
    }

    private bool GetIsVirtual()
    {
        ThrowIfDisposed();
        bool virtualState;
        unsafe
        {
            var result = _handle.IsVirtual(&virtualState);
            FmodException.ThrowIfFailed(result);
        }

        return virtualState;
    }

    /// <summary>
    ///     Sets the value of a built-in property.
    /// </summary>
    /// <param name="index">
    ///     Property index. (<see cref="Fmod.Studio.EventProperty" />)
    /// </param>
    /// <param name="value">
    ///     Property value.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This will override the value set in Studio. Using the default <see cref="Fmod.Studio.EventProperty" /> value
    ///         will revert back to the default values set in Studio.
    ///     </para>
    ///     <para>
    ///         An FMOD spatializer or object spatializer may override the values set for
    ///         <see cref="Fmod.Studio.EventProperty.MinimumDistance" /> and
    ///         <see cref="Fmod.Studio.EventProperty.MaximumDistance" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetProperty" />
    public void SetProperty(Fmod.Studio.EventProperty index, float value)
    {
        ThrowIfDisposed();
        var result = _handle.SetProperty(index, value);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the value of a built-in property.
    /// </summary>
    /// <param name="index">
    ///     Property index. (<see cref="Fmod.Studio.EventProperty" />)
    /// </param>
    /// <returns>
    ///     Property value.
    /// </returns>
    /// <remarks>
    ///     A default <see cref="Fmod.Studio.EventProperty" /> value means that the Instance is using the value set in Studio,
    ///     and it has not been overridden using <see cref="SetProperty" />. Access the default property values through the
    ///     <see cref="FmodEventDescription" />.
    /// </remarks>
    public float GetProperty(Fmod.Studio.EventProperty index)
    {
        ThrowIfDisposed();
        float value;
        unsafe
        {
            var result = _handle.GetProperty(index, &value);
            FmodException.ThrowIfFailed(result);
        }

        return value;
    }

    #endregion

    #region 3D Attributes

    /// <summary>
    ///     The 3D attributes.
    /// </summary>
    /// <remarks>
    ///     An event's 3D attributes specify its position, velocity and orientation. The 3D attributes are used to calculate
    ///     3D panning, doppler and the values of automatic distance and angle parameters.
    /// </remarks>
    /// <seealso cref="Attributes3D" />
    public Fmod._3DAttributes Attributes3D { get => Get3DAttributes(); set => Set3DAttributes(ref value); }

    /// <summary>
    ///     The listener mask.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The listener mask controls which listeners are considered when calculating 3D panning and the values of
    ///         listener relative automatic parameters.
    ///     </para>
    ///     <para>
    ///         To create the mask you must perform bitwise OR and shift operations, the basic form is
    ///         <c>1 &lt;&lt; listener_index</c> ORd together with other required listener indices.
    ///     </para>
    ///     <para>
    ///         For example to create a mask for listener index 0 and 2 the calculation would be
    ///         <c>mask = (1 &lt;&lt; 0) | (1 &lt;&lt; 2)</c>, to include all listeners use the default mask of
    ///         <c>0xFFFFFFFF</c>.
    ///     </para>
    /// </remarks>
    /// <seealso cref="ListenerMask" />
    public uint ListenerMask { get => GetListenerMask(); set => SetListenerMask(value); }

    /// <summary>
    ///     The minimum and maximum distances for 3D attenuation.
    /// </summary>
    /// <returns>
    ///     A tuple containing the minimum distance and maximum distance.
    /// </returns>
    public (float Min, float Max) MinMaxDistance => GetMinMaxDistance();

    private void Set3DAttributes(ref Fmod._3DAttributes attributes)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (Fmod._3DAttributes* pAttr = &attributes)
            {
                var result = _handle.Set3DAttributes(pAttr);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    private Fmod._3DAttributes Get3DAttributes()
    {
        ThrowIfDisposed();
        Fmod._3DAttributes attr;
        unsafe
        {
            var result = _handle.Get3DAttributes(&attr);
            FmodException.ThrowIfFailed(result);
        }

        return attr;
    }

    private void SetListenerMask(uint mask)
    {
        ThrowIfDisposed();
        var result = _handle.SetListenerMask(mask);
        FmodException.ThrowIfFailed(result);
    }

    private uint GetListenerMask()
    {
        ThrowIfDisposed();
        uint mask;
        unsafe
        {
            var result = _handle.GetListenerMask(&mask);
            FmodException.ThrowIfFailed(result);
        }

        return mask;
    }

    private (float Min, float Max) GetMinMaxDistance()
    {
        ThrowIfDisposed();
        float min, max;
        unsafe
        {
            var result = _handle.GetMinMaxDistance(&min, &max);
            FmodException.ThrowIfFailed(result);
        }

        return (min, max);
    }

    #endregion

    #region Parameters

    /// <summary>
    ///     Gets or sets a parameter value by name.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive).
    /// </param>
    /// <returns>
    ///     Parameter value.
    /// </returns>
    public float this[string name]
    {
        get => GetParameterByName(name).Value;
        set => SetParameterByName(name, value);
    }

    /// <summary>
    ///     Sets a parameter value by name, including the path if needed.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive).
    /// </param>
    /// <param name="value">
    ///     Value for given name.
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The <paramref name="value" /> will be set instantly regardless of <paramref name="ignoreSeekSpeed" /> when
    ///         the Event playback state is <see cref="Fmod.Studio.PlaybackState.Stopped" />.
    ///     </para>
    ///     <para>
    ///         If the specified parameter is read only, is an automatic parameter or is not of type
    ///         <see cref="Fmod.Studio.ParameterType.GameControlled" /> then <see cref="Fmod.Result.ErrInvalidParam" />
    ///         is returned.
    ///     </para>
    ///     <para>
    ///         If the event has no parameter matching <paramref name="name" /> then
    ///         <see cref="Fmod.Result.ErrEventNotFound" /> is returned.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterById" />
    /// <seealso cref="SetParametersByIDs" />
    /// <seealso cref="GetParameterByName" />
    /// <seealso cref="GetParameterById" />
    public void SetParameterByName(string name, float value, bool ignoreSeekSpeed = false)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(name);
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.SetParameterByName(pName, value, ignoreSeekSpeed);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Sets a parameter value by name, including the path if needed, looking up the value label.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive). (UTF-8 string)
    /// </param>
    /// <param name="label">
    ///     Labeled value for given name.
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The <paramref name="label" /> will be set instantly regardless of <paramref name="ignoreSeekSpeed" /> when
    ///         the Event playback state is <see cref="Fmod.Studio.PlaybackState.Stopped" />.
    ///     </para>
    ///     <para>
    ///         If the specified parameter is read only, is an automatic parameter or is not of type
    ///         <see cref="Fmod.Studio.ParameterType.GameControlled" /> then <see cref="Fmod.Result.ErrInvalidParam" /> is
    ///         returned.
    ///     </para>
    ///     <para>
    ///         If the event has no parameter matching <paramref name="name" /> then
    ///         <see cref="Fmod.Result.ErrEventNotFound" />
    ///         is returned.
    ///     </para>
    ///     <para>
    ///         If the specified label is not found, <see cref="Fmod.Result.ErrEventNotFound" /> is returned. This lookup is
    ///         case-sensitive.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterById" />
    /// <seealso cref="SetParametersByIDs" />
    /// <seealso cref="GetParameterByName" />
    /// <seealso cref="GetParameterById" />
    public void SetParameterByNameWithLabel(string name, string label, bool ignoreSeekSpeed = false)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(name);
        using var nativeLabel = new FmodString(label);
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            fixed (sbyte* pLabel = nativeLabel.Span)
            {
                var result = _handle.SetParameterByNameWithLabel(pName, pLabel, ignoreSeekSpeed);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Retrieves a parameter value by name, including the path if needed.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive). (UTF-8 string)
    /// </param>
    /// <returns>
    ///     A tuple containing the parameter value as set from the public API, and the final combined parameter value.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Automatic parameters always return <c>Value</c> as 0 since they can never have their value set from the public
    ///         API.
    ///     </para>
    ///     <para>
    ///         <c>FinalValue</c> is the final value of the parameter after applying adjustments due to automation, modulation,
    ///         seek speed, and parameter velocity to <c>value</c>. This is calculated asynchronously when the Studio system
    ///         updates.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterByName" />
    public (float Value, float FinalValue) GetParameterByName(string name)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(name);
        float val;
        float finalVal;
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.GetParameterByName(pName, &val, &finalVal);
                FmodException.ThrowIfFailed(result);
            }
        }

        return (val, finalVal);
    }

    /// <summary>
    ///     Sets a parameter value by unique identifier.
    /// </summary>
    /// <param name="id">
    ///     Parameter identifier. (<see cref="Fmod.Studio.ParameterId" />)
    /// </param>
    /// <param name="value">
    ///     Value for given identifier.
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately. Units: Boolean
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The <c>value</c> will be set instantly regardless of <paramref name="ignoreSeekSpeed" /> when the Event
    ///         playback state is <see cref="Fmod.Studio.PlaybackState.Stopped" />.
    ///     </para>
    ///     <para>
    ///         If the specified parameter is read only, is an automatic parameter, or is not of type
    ///         <see cref="Fmod.Studio.ParameterType.GameControlled" />, then <see cref="Fmod.Result.ErrInvalidParam" />
    ///         is returned.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterByName" />
    /// <seealso cref="SetParametersByIDs" />
    /// <seealso cref="GetParameterByName" />
    /// <seealso cref="GetParameterById" />
    public void SetParameterById(Fmod.Studio.ParameterId id, float value, bool ignoreSeekSpeed = false)
    {
        ThrowIfDisposed();
        var result = _handle.SetParameterById(id, value, ignoreSeekSpeed);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Sets a parameter value by unique identifier, looking up the value label.
    /// </summary>
    /// <param name="id">
    ///     Parameter identifier. (<see cref="Fmod.Studio.ParameterId" />)
    /// </param>
    /// <param name="label">
    ///     Labeled value for given name.
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The <c>label</c> will be set instantly regardless of <c>ignoreseekspeed</c> when the Event playback state
    ///         is <see cref="Fmod.Studio.PlaybackState.Stopped" />.
    ///     </para>
    ///     <para>
    ///         If the specified parameter is read only, is an automatic parameter or is not of type
    ///         <see cref="Fmod.Studio.ParameterType.GameControlled" /> then <see cref="Fmod.Result.ErrInvalidParam" /> is
    ///         returned.
    ///     </para>
    ///     <para>
    ///         If the specified label is not found, <see cref="Fmod.Result.ErrEventNotFound" /> is returned. This lookup is
    ///         case-sensitive.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterByName" />
    /// <seealso cref="SetParametersByIDs" />
    /// <seealso cref="GetParameterByName" />
    /// <seealso cref="GetParameterById" />
    public void SetParameterByIdWithLabel(Fmod.Studio.ParameterId id, string label, bool ignoreSeekSpeed = false)
    {
        ThrowIfDisposed();
        using var nativeLabel = new FmodString(label);
        unsafe
        {
            fixed (sbyte* pLabel = nativeLabel.Span)
            {
                var result = _handle.SetParameterByIdWithLabel(id, pLabel, ignoreSeekSpeed);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Retrieves a parameter value by unique identifier.
    /// </summary>
    /// <param name="id">
    ///     Parameter identifier. (<see cref="Fmod.Studio.ParameterId" />)
    /// </param>
    /// <returns>
    ///     A tuple containing the parameter value as set from the public API, and the final combined parameter value.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Automatic parameters always return <c>Value</c> as 0 since they can never have their value set from the public
    ///         API.
    ///     </para>
    ///     <para>
    ///         <c>FinalValue</c> is the final value of the parameter after applying adjustments due to automation,
    ///         modulation, seek speed, and parameter velocity to <c>Value</c>. This is calculated asynchronously when
    ///         the Studio system updates.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterById" />
    public (float Value, float FinalValue) GetParameterById(Fmod.Studio.ParameterId id)
    {
        ThrowIfDisposed();
        float val;
        float finalVal;
        unsafe
        {
            var result = _handle.GetParameterById(id, &val, &finalVal);
            FmodException.ThrowIfFailed(result);
        }

        return (val, finalVal);
    }

    /// <summary>
    ///     Sets multiple parameter values by unique identifier.
    /// </summary>
    /// <param name="ids">
    ///     Array of parameter identifiers. (<see cref="Fmod.Studio.ParameterId" />)
    /// </param>
    /// <param name="values">
    ///     Array of values for each given identifier.
    /// </param>
    /// <param name="count">
    ///     Number of items in the given arrays. Range: [1, 32]
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         All <c>values</c> will be set instantly regardless of <paramref name="ignoreSeekSpeed" /> when the Event
    ///         playback state is <see cref="Fmod.Studio.PlaybackState.Stopped" />.
    ///     </para>
    ///     <para>
    ///         If any ID is set to all zeroes then the corresponding value will be ignored.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterByName" />
    /// <seealso cref="SetParameterById" />
    /// <seealso cref="GetParameterByName" />
    /// <seealso cref="GetParameterById" />
    public void SetParametersByIDs(Fmod.Studio.ParameterId[] ids, float[] values, int count,
        bool ignoreSeekSpeed = false)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(values);
        unsafe
        {
            fixed (Fmod.Studio.ParameterId* pIds = ids)
            fixed (float* pValues = values)
            {
                var result = _handle.SetParametersByIds(pIds, pValues, count, ignoreSeekSpeed);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    #endregion

    #region Core

    /// <summary>
    ///     The core <see cref="ChannelGroup" />.
    /// </summary>
    /// <returns>
    ///     The core <see cref="ChannelGroup" /> object, or null if not available.
    /// </returns>
    /// <remarks>
    ///     Until the event instance has been fully created this function will return
    ///     <see cref="Fmod.Result.ErrStudioNotLoaded" />.
    /// </remarks>
    public FmodChannelGroup? ChannelGroup => GetChannelGroup();

    private FmodChannelGroup? GetChannelGroup()
    {
        ThrowIfDisposed();
        Fmod.ChannelGroup grpHandle = default;
        unsafe
        {
            var result = _handle.GetChannelGroup(&grpHandle);
            FmodException.ThrowIfFailed(result);

            return grpHandle.Handle != null ? new FmodChannelGroup(grpHandle, false) : null;
        }
    }

    /// <summary>
    ///     Sets the core reverb send level.
    /// </summary>
    /// <param name="index">
    ///     Core reverb instance index. Range: [0, 3]
    /// </param>
    /// <param name="level">
    ///     Reverb send level. Units: Linear; Range: [0, 1]; Default: 0
    /// </param>
    /// <remarks>
    ///     This function controls the send level for the signal from the event instance to a core reverb instance.
    /// </remarks>
    /// <seealso cref="GetReverbLevel" />
    public void SetReverbLevel(int index, float level)
    {
        ThrowIfDisposed();
        var result = _handle.SetReverbLevel(index, level);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the core reverb send level.
    /// </summary>
    /// <param name="index">
    ///     Core reverb instance index. Range: [0, 3]
    /// </param>
    /// <returns>
    ///     Reverb send level.
    /// </returns>
    /// <seealso cref="SetReverbLevel" />
    public float GetReverbLevel(int index)
    {
        ThrowIfDisposed();
        float level;
        unsafe
        {
            var result = _handle.GetReverbLevel(index, &level);
            FmodException.ThrowIfFailed(result);
        }

        return level;
    }

    #endregion

    #region Profiling

    /// <summary>
    ///     The event CPU usage data.
    /// </summary>
    /// <returns>
    ///     A tuple containing exclusive and inclusive CPU usage.
    /// </returns>
    /// <remarks>
    ///     <see cref="Fmod.InitFlags.ProfileEnable" /> with <see cref="FmodSystem.Init" /> is required to call this function.
    /// </remarks>
    public (uint Exclusive, uint Inclusive) CpuUsage => GetCpuUsage();

    /// <summary>
    ///     The memory usage statistics.
    /// </summary>
    /// <returns>
    ///     Memory usage statistics (<see cref="Fmod.Studio.MemoryUsage" />).
    /// </returns>
    /// <remarks>
    ///     Memory usage statistics are only available in logging builds, in release builds result will
    ///     contain zero for all values this function.
    /// </remarks>
    public Fmod.Studio.MemoryUsage MemoryUsage => GetMemoryUsage();

    private (uint Exclusive, uint Inclusive) GetCpuUsage()
    {
        ThrowIfDisposed();
        uint exclusive, inclusive;
        unsafe
        {
            var result = _handle.GetCpuUsage(&exclusive, &inclusive);
            FmodException.ThrowIfFailed(result);
        }

        return (exclusive, inclusive);
    }

    private Fmod.Studio.MemoryUsage GetMemoryUsage()
    {
        ThrowIfDisposed();
        Fmod.Studio.MemoryUsage memoryUsage;
        unsafe
        {
            var result = _handle.GetMemoryUsage(&memoryUsage);
            FmodException.ThrowIfFailed(result);
        }

        return memoryUsage;
    }

    #endregion

    #region Callbacks

    /// <summary>
    ///     Sets the event instance user data.
    /// </summary>
    /// <remarks>
    ///     This function allows arbitrary user data to be attached to this object. See the User Data section of the
    ///     glossary for an example of how to get and set user data.
    /// </remarks>
    /// <seealso cref="UserData" />
    public IntPtr UserData { get => GetUserData(); set => SetUserData(value); }

    private unsafe void SetUserData(IntPtr userData)
    {
        ThrowIfDisposed();
        var result = _handle.SetUserData((void*)userData);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe IntPtr GetUserData()
    {
        ThrowIfDisposed();
        void* userData;
        var result = _handle.GetUserData(&userData);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)userData;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fmod.Result NativeEventCallback(
        Fmod.Studio.EventCallbackType type,
        Fmod.Studio.EventInstance instanceHandle,
        void* parameters)
    {
        try
        {
            if (!_instanceRegistry.TryGetValue((IntPtr)instanceHandle.Handle, out var instance)) return Fmod.Result.Ok;

            instance.DispatchEventCallback(type, (IntPtr)parameters);

            if (type == Fmod.Studio.EventCallbackType.Destroyed)
                _instanceRegistry.TryRemove((IntPtr)instanceHandle.Handle, out _);

            return instance._managedCallback?.Invoke(type, instance, (IntPtr)parameters) ?? Fmod.Result.Ok;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    internal void DispatchEventCallback(Fmod.Studio.EventCallbackType type, IntPtr parameters)
    {
        switch (type)
        {
            case Fmod.Studio.EventCallbackType.Created:
                _created?.Invoke(this);
                break;
            case Fmod.Studio.EventCallbackType.Destroyed:
                _destroyed?.Invoke(this);
                break;
            case Fmod.Studio.EventCallbackType.Starting:
                _starting?.Invoke(this);
                break;
            case Fmod.Studio.EventCallbackType.Started:
                _started?.Invoke(this);
                break;
            case Fmod.Studio.EventCallbackType.Restarted:
                _restarted?.Invoke(this);
                break;
            case Fmod.Studio.EventCallbackType.Stopped:
                _stopped?.Invoke(this);
                break;
            case Fmod.Studio.EventCallbackType.StartFailed:
                _startFailed?.Invoke(this);
                break;
            case Fmod.Studio.EventCallbackType.CreateProgrammerSound:
                HandleCreateProgrammerSound(parameters);
                _createProgrammerSound?.Invoke(this, parameters);
                break;
            case Fmod.Studio.EventCallbackType.DestroyProgrammerSound:
                HandleDestroyProgrammerSound(parameters);
                _destroyProgrammerSound?.Invoke(this, parameters);
                break;
            case Fmod.Studio.EventCallbackType.PluginCreated:
                _pluginCreated?.Invoke(this, parameters);
                break;
            case Fmod.Studio.EventCallbackType.PluginDestroyed:
                _pluginDestroyed?.Invoke(this, parameters);
                break;
            case Fmod.Studio.EventCallbackType.TimelineMarker:
                HandleTimelineMarker(parameters);
                _timelineMarker?.Invoke(this, parameters);
                break;
            case Fmod.Studio.EventCallbackType.TimelineBeat:
                _timelineBeat?.Invoke(this, parameters);
                break;
            case Fmod.Studio.EventCallbackType.SoundPlayed:
                _soundPlayed?.Invoke(this, parameters);
                break;
            case Fmod.Studio.EventCallbackType.SoundStopped:
                _soundStopped?.Invoke(this, parameters);
                break;
            case Fmod.Studio.EventCallbackType.RealToVirtual:
                _realToVirtual?.Invoke(this);
                break;
            case Fmod.Studio.EventCallbackType.VirtualToReal:
                _virtualToReal?.Invoke(this);
                break;
            case Fmod.Studio.EventCallbackType.StartEventCommand:
                _startEventCommand?.Invoke(this, parameters);
                break;
            case Fmod.Studio.EventCallbackType.NestedTimelineBeat:
                _nestedTimelineBeat?.Invoke(this, parameters);
                break;
        }
    }

    private unsafe void HandleCreateProgrammerSound(IntPtr parameters)
    {
        if (parameters == IntPtr.Zero) return;
        var props = (Fmod.Studio.ProgrammerSoundProperties*)parameters;

        if (_directProgrammerSound is { IsDisposed: false })
        {
            props->Sound = _directProgrammerSound.Native;
            props->SubsoundIndex = -1;
            _activeInjectedSound = _directProgrammerSound;
            return;
        }

        if (!string.IsNullOrEmpty(_audioTableKey))
        {
            try
            {
                var studio = System;
                if (studio is { IsDisposed: false } && studio.TryGetSoundInfo(_audioTableKey, out var soundInfo))
                {
                    var core = studio.CoreSystem;
                    var sound = core.CreateSound(soundInfo);
                    props->Sound = sound.Native;
                    props->SubsoundIndex = soundInfo.SubsoundIndex;
                    _activeInjectedSound = sound;
                    return;
                }
            }
            catch (Exception ex)
            {
                FmodDiagnostics.Enqueue(FmodLogLevel.Warning,
                    $"[FmodGD] Failed to create sound for audio table key '{_audioTableKey}': {ex.Message}");
            }
        }

        if (_programmerSoundResolver != null)
        {
            try
            {
                var key = props->Name != null ? Marshal.PtrToStringUTF8((IntPtr)props->Name) ?? string.Empty : string.Empty;
                var sound = _programmerSoundResolver(key);
                if (sound is not { IsDisposed: false }) return;
                props->Sound = sound.Native;
                props->SubsoundIndex = -1;
                _activeInjectedSound = sound;
            }
            catch (Exception ex)
            {
                FmodDiagnostics.Enqueue(FmodLogLevel.Warning,
                    $"[FmodGD] Exception in programmer sound resolver: {ex.Message}");
            }
        }
    }

    private void HandleDestroyProgrammerSound(IntPtr parameters)
    {
        if (_activeInjectedSound != null)
        {
            if (_autoReleaseProgrammerSound)
                try { _activeInjectedSound.Dispose(); }
                catch
                {
                    // ignored
                }

            _activeInjectedSound = null;
        }
    }

    private unsafe void HandleTimelineMarker(IntPtr parameters)
    {
        if (parameters == IntPtr.Zero) return;
        var props = *(Fmod.Studio.TimelineMarkerProperties*)parameters;
        var markerName = props.Name != null ? Marshal.PtrToStringUTF8((IntPtr)props.Name) ?? string.Empty : string.Empty;
        var markerPos = props.Position;

        _deferredMarkers.Enqueue((markerName, markerPos));
        if (FmodServer.HasInstance)
        {
            FmodServer.Dialogue.EnqueueMarker(this, markerName, markerPos);
        }
    }

    /// <summary>
    ///     Sets the user callback.
    /// </summary>
    /// <param name="callback">
    ///     User callback. (<see cref="EventCallback" />)
    /// </param>
    /// <param name="mask">
    ///     A bitfield specifying which callback types are required. Defaults to
    ///     <see cref="Fmod.Studio.EventCallbackType.All" />.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         See Event Callbacks for more information about when callbacks occur.
    ///     </para>
    /// </remarks>
    public void SetCallback(EventCallback? callback,
        Fmod.Studio.EventCallbackType mask = Fmod.Studio.EventCallbackType.All)
    {
        ThrowIfDisposed();
        _managedCallback = callback;
        unsafe
        {
            if (callback == null)
            {
                CheckAndUnregisterNativeCallback();
            }
            else
            {
                if (_handle.Handle != null) _instanceRegistry[(IntPtr)_handle.Handle] = this;
                var result = _handle.SetCallback(&NativeEventCallback, mask);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    #endregion

    #region General

    /// <summary>
    ///     The event description.
    /// </summary>
    /// <returns>
    ///     The parent <see cref="FmodEventDescription" />.
    /// </returns>
    public FmodEventDescription Description => GetDescription();

    /// <summary>
    ///     The FMOD Studio System.
    /// </summary>
    /// <returns>
    ///     The parent <see cref="FmodStudioSystem" />.
    /// </returns>
    public FmodStudioSystem System => GetSystem();

    /// <summary>
    ///     Whether that the EventInstance reference is valid.
    /// </summary>
    /// <returns>
    ///     True if this event instance is valid, false otherwise.
    /// </returns>
    public bool IsValid => _handle.IsValid();

    private FmodEventDescription GetDescription()
    {
        ThrowIfDisposed();
        Fmod.Studio.EventDescription descHandle = default;
        unsafe
        {
            var result = _handle.GetDescription(&descHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodEventDescription(descHandle);
    }

    private FmodStudioSystem GetSystem()
    {
        ThrowIfDisposed();
        Fmod.Studio.System sysHandle = default;
        unsafe
        {
            var result = _handle.GetSystem(&sysHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodStudioSystem(sysHandle, false);
    }

    /// <summary>
    ///     Marks the event instance for release.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function marks the event instance to be released. Event instances marked for release are destroyed
    ///         by the asynchronous update when they are in the stopped state (<see cref="Fmod.Studio.PlaybackState.Stopped" />
    ///         ).
    ///     </para>
    ///     <para>
    ///         Generally it is a best practice to release event instances immediately after calling <see cref="Start" />,
    ///         unless you want to play the event instance multiple times or explicitly stop it and start it again later.
    ///         It is possible to interact with the instance after falling <see cref="FmodResource.Release" />, however
    ///         if the sound has stopped <see cref="Fmod.Result.ErrInvalidHandle" /> will be returned.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Stop" />
    /// <seealso cref="PlaybackState" />
    protected override void ReleaseNative()
    {
        if (_activeInjectedSound != null)
        {
            if (_autoReleaseProgrammerSound)
            {
                try { _activeInjectedSound.Dispose(); }
                catch
                {
                    // ignored
                }
            }
            _activeInjectedSound = null;
        }
        _audioTableKey = null;
        _directProgrammerSound = null;
        _programmerSoundResolver = null;

        unsafe
        {
            if (_handle.Handle == null) return;
            _instanceRegistry.TryRemove((IntPtr)_handle.Handle, out _);
        }

        var result = _handle.Release();
        FmodException.ThrowIfFailed(result);
        _handle = default;
    }

    #endregion
}
