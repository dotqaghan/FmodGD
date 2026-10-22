using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     Callback for Channel or ChannelGroup notifications.
/// </summary>
/// <param name="control">
///     Base <see cref="FmodChannel" /> or <see cref="FmodChannelGroup" /> handle. (<see cref="FmodChannelControl" />)
/// </param>
/// <param name="controlType">
///     Identifier to distinguish between <see cref="FmodChannel" /> and <see cref="FmodChannelGroup" />. (
///     <see cref="Fmod.ChannelControlType" />)
/// </param>
/// <param name="callbackType">
///     Type of callback. (<see cref="Fmod.ChannelControlCallbackType" />)
/// </param>
/// <param name="commandData1">
///     First callback parameter, see <see cref="Fmod.ChannelControlCallbackType" /> for details.
/// </param>
/// <param name="commandData2">
///     Second callback parameter, see <see cref="Fmod.ChannelControlCallbackType" /> for details.
/// </param>
/// <returns>
///     <see cref="Fmod.Result.Ok" /> on success, or an error result code.
/// </returns>
public delegate Fmod.Result ChannelControlCallback(
    FmodChannelControl control,
    Fmod.ChannelControlType controlType,
    Fmod.ChannelControlCallbackType callbackType,
    IntPtr commandData1,
    IntPtr commandData2);

/// <summary>
///     An interface that represents the shared APIs between <see cref="FmodChannel" /> and <see cref="FmodChannelGroup" />.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.ChannelControl" />.
/// </remarks>
public abstract class FmodChannelControl
{
    private static readonly ConcurrentDictionary<IntPtr, FmodChannelControl> _controlRegistry = new();

    protected Fmod.ChannelControl Handle;

    private ChannelControlCallback? _managedCallback;

    /// <summary>
    ///     Creates the wrapper with the specified handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD ChannelControl struct handle.
    /// </param>
    protected FmodChannelControl(Fmod.ChannelControl handle)
    {
        Handle = handle;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.ChannelControl" /> struct.
    /// </summary>
    public Fmod.ChannelControl Native => Handle;

    public static implicit operator Fmod.ChannelControl(FmodChannelControl? control)
    {
        control?.ThrowIfDisposed();
        return control?.Handle ?? default;
    }

    private Action<FmodChannelControl>? _end;

    /// <summary>
    ///     Raised when a sound ends. Supported by <see cref="FmodChannel" /> only.
    /// </summary>
    public event Action<FmodChannelControl>? End
    {
        add
        {
            _end += value;
            EnsureNativeCallback();
        }
        remove
        {
            _end -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    private Action<FmodChannelControl, bool>? _virtualVoice;

    /// <summary>
    ///     Raised when a <see cref="FmodChannel" /> is made virtual or real. Supported by <see cref="FmodChannel" /> only.
    ///     The parameter is true when becoming virtual (real to virtual), false when becoming real (virtual to real).
    /// </summary>
    public event Action<FmodChannelControl, bool>? VirtualVoice
    {
        add
        {
            _virtualVoice += value;
            EnsureNativeCallback();
        }
        remove
        {
            _virtualVoice -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    private Action<FmodChannelControl, int>? _syncPoint;

    /// <summary>
    ///     Raised when a sync point is encountered. Supported by <see cref="FmodChannel" /> only.
    ///     The parameter is the index of the sync point.
    /// </summary>
    public event Action<FmodChannelControl, int>? SyncPoint
    {
        add
        {
            _syncPoint += value;
            EnsureNativeCallback();
        }
        remove
        {
            _syncPoint -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    private Action<FmodChannelControl, IntPtr, IntPtr>? _occlusion;

    /// <summary>
    ///     Raised when geometry occlusion values are calculated. Supported by <see cref="FmodChannel" /> and
    ///     <see cref="FmodChannelGroup" />.
    ///     The parameters are pointers to the direct and reverb occlusion values.
    /// </summary>
    public event Action<FmodChannelControl, IntPtr, IntPtr>? Occlusion
    {
        add
        {
            _occlusion += value;
            EnsureNativeCallback();
        }
        remove
        {
            _occlusion -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    protected virtual void ThrowIfDisposed()
    {
        unsafe
        {
            if (Handle.Handle == null)
                throw new ObjectDisposedException(GetType().Name);
        }
    }

    internal unsafe void UnregisterControl()
    {
        if (Handle.Handle != null)
        {
            _controlRegistry.TryRemove((IntPtr)Handle.Handle, out _);
            _ = Handle.SetCallback(null);
        }
    }

    #region Playback

    /// <summary>
    ///     Retrieves the playing state.
    /// </summary>
    /// <remarks>
    ///     An individual playing state is kept for each object, stopping a parent <see cref="FmodChannelGroup" /> will stop
    ///     all child <see cref="FmodChannel" />s and <see cref="FmodChannelGroup" />s.
    /// </remarks>
    /// <seealso cref="Stop" />
    public bool IsPlaying => GetIsPlaying();

    /// <summary>
    ///     The paused state.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Pause halts playback which effectively freezes <see cref="FmodChannel.Position" /> and <see cref="DspClock" />
    ///         values.
    ///     </para>
    ///     <para>
    ///         An individual pause state is kept for each object, pausing a parent <see cref="FmodChannelGroup" /> will
    ///         effectively pause
    ///         this object however when queried the individual pause state is returned.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Paused" />
    public bool Paused
    {
        get => GetPaused();
        set => SetPaused(value);
    }

    /// <summary>
    ///     The playback mode bits that control how this object behaves.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Modes supported: <see cref="Fmod.Mode.LoopOff" />, <see cref="Fmod.Mode.LoopNormal" />,
    ///         <see cref="Fmod.Mode.LoopBidi" />, <see cref="Fmod.Mode._2D" />, <see cref="Fmod.Mode._3D" />,
    ///         <see cref="Fmod.Mode._3DHeadRelative" />, <see cref="Fmod.Mode._3DWorldRelative" />,
    ///         <see cref="Fmod.Mode._3DInverseRolloff" />, <see cref="Fmod.Mode._3DLinearRolloff" />,
    ///         <see cref="Fmod.Mode._3DLinearSquareRolloff" />, <see cref="Fmod.Mode._3DInverseTaperedRolloff" />,
    ///         <see cref="Fmod.Mode._3DCustomRolloff" />, <see cref="Fmod.Mode._3DIgnoreGeometry" />,
    ///         <see cref="Fmod.Mode.VirtualPlayFromStart" />.
    ///     </para>
    ///     <para>
    ///         When changing the loop mode, sounds created with <see cref="FmodSystem.CreateStream(string, Fmod.Mode)" /> or
    ///         <see cref="Fmod.Mode.CreateStream" /> may have already been pre-buffered and executed their loop logic ahead of
    ///         time
    ///         before this call was even made. This is dependent on the size of the sound versus the size of the stream
    ///         <i>decode</i>
    ///         buffer (see <see cref="Fmod.CreateSoundExInfo" />). If this happens, you may need to reflush the stream buffer
    ///         by
    ///         calling <see cref="FmodChannel.Position" />. Note this will usually only happen if you have sounds or loop points
    ///         that
    ///         are smaller than the stream decode buffer size.
    ///     </para>
    ///     <para>
    ///         When changing the loop mode of sounds created with <see cref="FmodSystem.CreateSound(string, Fmod.Mode)" /> or
    ///         <see cref="Fmod.Mode.CreateSample" />, if the sound was set up as <see cref="Fmod.Mode.LoopOff" />, then set to
    ///         <see cref="Fmod.Mode.LoopNormal" /> with this function, the sound may click when playing the end of the sound.
    ///         This is because the sound needs to be prepared for looping using <see cref="FmodSound.Mode" />, by modifying the
    ///         content of the PCM data (i.e. data past the end of the actual sample data) to allow the interpolators to read
    ///         ahead without clicking.
    ///         If you use <see cref="Mode" /> it will not do this (because different <see cref="FmodChannel" />s
    ///         may have different loop modes for the same sound) and may click if you try to set it to looping on an
    ///         unprepared sound.
    ///         If you want to change the loop mode at runtime it may be better to load the sound as looping first (or
    ///         use <see cref="FmodSound.Mode" />), to let it prepare the data as if it was looping so that it does not
    ///         click whenever <see cref="Mode" /> is used to turn looping on.
    ///     </para>
    ///     <para>
    ///         If <see cref="Fmod.Mode._3DIgnoreGeometry" /> or <see cref="Fmod.Mode.VirtualPlayFromStart" /> is not
    ///         specified,
    ///         the flag will be cleared if it was specified previously.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Fmod.Mode" />
    public Fmod.Mode Mode
    {
        get => GetMode();
        set => SetMode(value);
    }

    /// <summary>
    ///     The relative pitch / playback rate.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Pitch value where 0.5 represents half pitch (one octave down), 1.0 represents unmodified pitch and 2.0
    ///         represents double pitch (one octave up).
    ///     </para>
    ///     <para>
    ///         Scales playback frequency of <see cref="FmodChannel" /> object or if issued on a <see cref="FmodChannelGroup" /> it
    ///         scales the frequencies of all <see cref="FmodChannel" />s contained in the <see cref="FmodChannelGroup" />.
    ///     </para>
    ///     <para>
    ///         An individual pitch value is kept for each object, changing the pitch of a parent <see cref="FmodChannelGroup" />
    ///         will effectively alter the pitch of this object however when queried the individual pitch value is returned.
    ///     </para>
    /// </remarks>
    /// <seealso cref="FmodChannel.Frequency" />
    public float Pitch
    {
        get => GetPitch();
        set => SetPitch(value);
    }

    private bool GetIsPlaying()
    {
        ThrowIfDisposed();
        bool playing;
        unsafe
        {
            var result = Handle.IsPlaying(&playing);
            if (result is Fmod.Result.ErrInvalidHandle or Fmod.Result.ErrChannelStolen)
                return false;
            FmodException.ThrowIfFailed(result);
        }

        return playing;
    }

    private void SetPaused(bool paused)
    {
        ThrowIfDisposed();
        var result = Handle.SetPaused(paused);
        FmodException.ThrowIfFailed(result);
    }

    private bool GetPaused()
    {
        ThrowIfDisposed();
        bool paused;
        unsafe
        {
            var result = Handle.GetPaused(&paused);
            FmodException.ThrowIfFailed(result);
        }

        return paused;
    }

    private void SetMode(Fmod.Mode mode)
    {
        ThrowIfDisposed();
        var result = Handle.SetMode(mode);
        FmodException.ThrowIfFailed(result);
    }

    private Fmod.Mode GetMode()
    {
        ThrowIfDisposed();
        Fmod.Mode mode;
        unsafe
        {
            var result = Handle.GetMode(&mode);
            FmodException.ThrowIfFailed(result);
        }

        return mode;
    }

    private void SetPitch(float pitch)
    {
        ThrowIfDisposed();
        var result = Handle.SetPitch(pitch);
        FmodException.ThrowIfFailed(result);
    }

    private float GetPitch()
    {
        ThrowIfDisposed();
        float p;
        unsafe
        {
            var result = Handle.GetPitch(&p);
            FmodException.ThrowIfFailed(result);
        }

        return p;
    }

    /// <summary>
    ///     Stops the Channel (or all Channels in nested ChannelGroups) from playing.
    /// </summary>
    /// <seealso cref="IsPlaying" />
    public void Stop()
    {
        ThrowIfDisposed();
        var result = Handle.Stop();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Volume levels

    /// <summary>
    ///     Gets the calculated audibility based on all attenuation factors which contribute to the final output volume.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Audibility is an estimate of the attenuation factors applied to another object by the mixer. It is calculated
    ///         by multiplying the following volume factors together:
    ///     </para>
    ///     <para>
    ///         * <see cref="Volume" /> * Object <see cref="Mute" /> state * Parent <see cref="FmodChannelGroup" />
    ///         <see cref="Volume" />
    ///         * Parent <see cref="FmodChannelGroup" /> <see cref="Mute" /> state * 3D Pan attenuation * 3D Occlusion attenuation
    ///         * 3D Cone attenuation
    ///     </para>
    ///     <para>
    ///         Audibility does not take into account the fade points, the DSP graph, any DSPs that are active, or master
    ///         volume. It is purely an audibility calculation at the 'Channel' or 'ChannelGroup' level.
    ///     </para>
    ///     <para>
    ///         This function is useful for determining whether a sound is audible or not, which can be useful for
    ///         virtualization or prioritizing.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Volume" />
    /// <seealso cref="Mute" />
    public float Audibility => GetAudibility();

    /// <summary>
    ///     The volume level.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         0 = silent, 1 = full. Negative level inverts the signal. Values larger than 1 amplify the signal.
    ///     </para>
    ///     <para>
    ///         When a sound is played, that sound's default volume (see <see cref="FmodSound.Defaults" />) is used as the
    ///         initial volume for the <see cref="FmodChannel" />.
    ///     </para>
    ///     <para>
    ///         An individual volume level is kept for each object, changing the volume of a parent <see cref="FmodChannelGroup" />
    ///         will effectively alter the volume of this object however when queried the individual volume level is returned.
    ///     </para>
    ///     <para>
    ///         <see cref="Audibility" /> can be used to calculate overall audibility for a <see cref="FmodChannel" /> or
    ///         <see cref="FmodChannelGroup" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="VolumeRamp" />
    /// <seealso cref="Audibility" />
    public float Volume
    {
        get => GetVolume();
        set => SetVolume(value);
    }

    /// <summary>
    ///     Whether volume changes are ramped or instantaneous.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When changing a volume, an automated fade can take place to smooth the transition and avoid a pop sound.
    ///         This function allows the brand-new volume to be applied immediately without a ramp.
    ///     </para>
    ///     <para>
    ///         When setting volume, volume ramp is enabled by default.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Volume" />
    public bool VolumeRamp
    {
        get => GetVolumeRamp();
        set => SetVolumeRamp(value);
    }

    /// <summary>
    ///     The mute state.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Mute state. True = silent. False = audible.
    ///     </para>
    ///     <para>
    ///         Mute is an additional control for volume, the effect of which is equivalent to setting the volume to zero.
    ///     </para>
    ///     <para>
    ///         An individual mute state is kept for each object, muting a parent <see cref="FmodChannelGroup" /> will effectively
    ///         mute this object however when queried the individual mute state is returned. <see cref="Audibility" /> can be
    ///         used to calculate overall audibility for a <see cref="FmodChannel" /> or <see cref="FmodChannelGroup" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Audibility" />
    public bool Mute
    {
        get => GetMute();
        set => SetMute(value);
    }

    private float GetAudibility()
    {
        ThrowIfDisposed();
        float audibility;
        unsafe
        {
            var result = Handle.GetAudibility(&audibility);
            FmodException.ThrowIfFailed(result);
        }

        return audibility;
    }

    private void SetVolume(float volume)
    {
        ThrowIfDisposed();
        var result = Handle.SetVolume(volume);
        FmodException.ThrowIfFailed(result);
    }

    private float GetVolume()
    {
        ThrowIfDisposed();
        float volume;
        unsafe
        {
            var result = Handle.GetVolume(&volume);
            FmodException.ThrowIfFailed(result);
        }

        return volume;
    }

    private void SetVolumeRamp(bool ramp)
    {
        ThrowIfDisposed();
        var result = Handle.SetVolumeRamp(ramp);
        FmodException.ThrowIfFailed(result);
    }

    private bool GetVolumeRamp()
    {
        ThrowIfDisposed();
        bool volumeRamp;
        unsafe
        {
            var result = Handle.GetVolumeRamp(&volumeRamp);
            FmodException.ThrowIfFailed(result);
        }

        return volumeRamp;
    }

    private void SetMute(bool mute)
    {
        ThrowIfDisposed();
        var result = Handle.SetMute(mute);
        FmodException.ThrowIfFailed(result);
    }

    private bool GetMute()
    {
        ThrowIfDisposed();
        bool isMuted;
        unsafe
        {
            var result = Handle.GetMute(&isMuted);
            FmodException.ThrowIfFailed(result);
        }

        return isMuted;
    }

    #endregion

    #region Spatialization

    /// <summary>
    ///     The 3D position and velocity used to apply panning, attenuation and doppler.
    /// </summary>
    /// <remarks>
    ///     A 'distance unit' is specified by <see cref="FmodSystem.Set3DSettings" />.
    /// </remarks>
    /// <seealso cref="FmodSystem.Set3DListenerAttributes" />
    public (Fmod.Vector Position, Fmod.Vector Velocity) Attributes3D
    {
        get => Get3DAttributes();
        set => Set3DAttributes(value.Position, value.Velocity);
    }

    /// <summary>
    ///     The orientation of a 3D cone shape, used for simulated occlusion.
    /// </summary>
    /// <remarks>
    ///     An orientation vector of (0, 0, 0) is ignored.
    /// </remarks>
    /// <seealso cref="ConeSettings3D" />
    public Fmod.Vector ConeOrientation3D
    {
        get => Get3DConeOrientation();
        set => Set3DConeOrientation(ref value);
    }

    /// <summary>
    ///     The angles and attenuation levels of a 3D cone shape, for simulated occlusion which is based on direction.
    /// </summary>
    /// <remarks>
    ///     When a 3D sound is pointing away from the listener, the volume is attenuated based on the cone settings.
    /// </remarks>
    /// <seealso cref="ConeOrientation3D" />
    public (float InsideConeAngle, float OutsideConeAngle, float OutsideVolume) ConeSettings3D
    {
        get => Get3DConeSettings();
        set => Set3DConeSettings(value.InsideConeAngle, value.OutsideConeAngle, value.OutsideVolume);
    }

    /// <summary>
    ///     The current custom roll-off shape for 3D distance attenuation.
    /// </summary>
    /// <remarks>
    ///     Requires <see cref="Fmod.Mode._3DCustomRolloff" /> to be set on this object to take effect.
    /// </remarks>
    /// <seealso cref="Fmod.Mode" />
    /// <seealso cref="MinMaxDistance3D" />
    public Fmod.Vector[] CustomRolloff3D
    {
        get => Get3DCustomRolloff();
        set => Set3DCustomRolloff(value);
    }

    /// <summary>
    ///     The override value for the 3D distance filter.
    /// </summary>
    /// <remarks>
    ///     Overrides built-in distance filtering calculation.
    /// </remarks>
    public (bool Custom, float CustomLevel, float CenterFreq) DistanceFilter3D
    {
        get => Get3DDistanceFilter();
        set => Set3DDistanceFilter(value.Custom, value.CustomLevel, value.CenterFreq);
    }

    /// <summary>
    ///     The amount by which doppler is scaled.
    /// </summary>
    /// <remarks>
    ///     0.0 = no doppler, 1.0 = normal doppler, 5.0 = extreme doppler.
    /// </remarks>
    public float DopplerLevel3D
    {
        get => Get3DDopplerLevel();
        set => Set3DDopplerLevel(value);
    }

    /// <summary>
    ///     The blend between 3D panning and 2D panning.
    /// </summary>
    /// <remarks>
    ///     0.0 = completely 2D, 1.0 = completely 3D.
    /// </remarks>
    public float Level3D
    {
        get => Get3DLevel();
        set => Set3DLevel(value);
    }

    /// <summary>
    ///     The minimum and maximum distances used to calculate the 3D roll-off attenuation.
    /// </summary>
    /// <remarks>
    ///     When the listener is closer to the sound than the minimum distance, the sound is at its maximum volume.
    ///     Outside the minimum distance, the sound attenuates down to the maximum distance.
    /// </remarks>
    /// <seealso cref="CustomRolloff3D" />
    public (float Min, float Max) MinMaxDistance3D
    {
        get => Get3DMinMaxDistance();
        set => Set3DMinMaxDistance(value.Min, value.Max);
    }

    /// <summary>
    ///     The 3D attenuation factors for the direct and reverb paths.
    /// </summary>
    /// <remarks>
    ///     0.0 = not occluded (full volume), 1.0 = fully occluded (silent).
    /// </remarks>
    public (float Direct, float Reverb) Occlusion3D
    {
        get => Get3DOcclusion();
        set => Set3DOcclusion(value.Direct, value.Reverb);
    }

    /// <summary>
    ///     The spread of a 3D sound in speaker space.
    /// </summary>
    /// <remarks>
    ///     0 = 3D sound is a point source, 360 = 3D sound is a full surround sound source.
    /// </remarks>
    public float Spread3D
    {
        get => Get3DSpread();
        set => Set3DSpread(value);
    }

    private void Set3DAttributes(Fmod.Vector position, Fmod.Vector velocity)
    {
        ThrowIfDisposed();
        unsafe
        {
            var result = Handle.Set3DAttributes(&position, &velocity);
            FmodException.ThrowIfFailed(result);
        }
    }

    private (Fmod.Vector Position, Fmod.Vector Velocity) Get3DAttributes()
    {
        ThrowIfDisposed();
        Fmod.Vector position, velocity;
        unsafe
        {
            var result = Handle.Get3DAttributes(&position, &velocity);
            FmodException.ThrowIfFailed(result);
        }

        return (position, velocity);
    }

    private void Set3DConeOrientation(ref Fmod.Vector orientation)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (Fmod.Vector* pOrient = &orientation)
            {
                var result = Handle.Set3DConeOrientation(pOrient);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    private Fmod.Vector Get3DConeOrientation()
    {
        ThrowIfDisposed();
        Fmod.Vector orientation;
        unsafe
        {
            var result = Handle.Get3DConeOrientation(&orientation);
            FmodException.ThrowIfFailed(result);
        }

        return orientation;
    }

    private void Set3DConeSettings(float insideConeAngle, float outsideConeAngle, float outsideVolume)
    {
        ThrowIfDisposed();
        var result = Handle.Set3DConeSettings(insideConeAngle, outsideConeAngle, outsideVolume);
        FmodException.ThrowIfFailed(result);
    }

    private (float InsideConeAngle, float OutsideConeAngle, float OutsideVolume) Get3DConeSettings()
    {
        ThrowIfDisposed();
        float inside, outside, outVol;
        unsafe
        {
            var result = Handle.Get3DConeSettings(&inside, &outside, &outVol);
            FmodException.ThrowIfFailed(result);
        }

        return (inside, outside, outVol);
    }

    private void Set3DCustomRolloff(Fmod.Vector[] points)
    {
        ThrowIfDisposed();
        if (points.Length == 0) return;

        unsafe
        {
            fixed (Fmod.Vector* pPoints = points)
            {
                var result = Handle.Set3DCustomRolloff(pPoints, points.Length);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    private Fmod.Vector[] Get3DCustomRolloff()
    {
        ThrowIfDisposed();
        unsafe
        {
            Fmod.Vector* pPoints = null;
            var numPoints = 0;
            var result = Handle.Get3DCustomRolloff(&pPoints, &numPoints);
            FmodException.ThrowIfFailed(result);

            if (numPoints <= 0 || pPoints == null) return [];

            var points = new Fmod.Vector[numPoints];
            for (var i = 0; i < numPoints; i++)
                points[i] = pPoints[i];

            return points;
        }
    }

    private void Set3DDistanceFilter(bool custom, float customLevel, float centerFreq)
    {
        ThrowIfDisposed();
        var result = Handle.Set3DDistanceFilter(custom, customLevel, centerFreq);
        FmodException.ThrowIfFailed(result);
    }

    private (bool Custom, float CustomLevel, float CenterFreq) Get3DDistanceFilter()
    {
        ThrowIfDisposed();
        bool custom;
        float level, freq;
        unsafe
        {
            var result = Handle.Get3DDistanceFilter(&custom, &level, &freq);
            FmodException.ThrowIfFailed(result);
        }

        return (custom, level, freq);
    }

    private void Set3DDopplerLevel(float level)
    {
        ThrowIfDisposed();
        var result = Handle.Set3DDopplerLevel(level);
        FmodException.ThrowIfFailed(result);
    }

    private float Get3DDopplerLevel()
    {
        ThrowIfDisposed();
        float level;
        unsafe
        {
            var result = Handle.Get3DDopplerLevel(&level);
            FmodException.ThrowIfFailed(result);
        }

        return level;
    }

    private void Set3DLevel(float level)
    {
        ThrowIfDisposed();
        var result = Handle.Set3DLevel(level);
        FmodException.ThrowIfFailed(result);
    }

    private float Get3DLevel()
    {
        ThrowIfDisposed();
        float level;
        unsafe
        {
            var result = Handle.Get3DLevel(&level);
            FmodException.ThrowIfFailed(result);
        }

        return level;
    }

    private void Set3DMinMaxDistance(float minDistance, float maxDistance)
    {
        ThrowIfDisposed();
        var result = Handle.Set3DMinMaxDistance(minDistance, maxDistance);
        FmodException.ThrowIfFailed(result);
    }

    private (float MinDistance, float MaxDistance) Get3DMinMaxDistance()
    {
        ThrowIfDisposed();
        float minDistance, maxDistance;
        unsafe
        {
            var result = Handle.Get3DMinMaxDistance(&minDistance, &maxDistance);
            FmodException.ThrowIfFailed(result);
        }

        return (minDistance, maxDistance);
    }

    private void Set3DOcclusion(float directOcclusion, float reverbOcclusion)
    {
        ThrowIfDisposed();
        var result = Handle.Set3DOcclusion(directOcclusion, reverbOcclusion);
        FmodException.ThrowIfFailed(result);
    }

    private (float DirectOcclusion, float ReverbOcclusion) Get3DOcclusion()
    {
        ThrowIfDisposed();
        float directOcclusion, reverbOcclusion;
        unsafe
        {
            var result = Handle.Get3DOcclusion(&directOcclusion, &reverbOcclusion);
            FmodException.ThrowIfFailed(result);
        }

        return (directOcclusion, reverbOcclusion);
    }

    private void Set3DSpread(float angle)
    {
        ThrowIfDisposed();
        var result = Handle.Set3DSpread(angle);
        FmodException.ThrowIfFailed(result);
    }

    private float Get3DSpread()
    {
        ThrowIfDisposed();
        float spread;
        unsafe
        {
            var result = Handle.Get3DSpread(&spread);
            FmodException.ThrowIfFailed(result);
        }

        return spread;
    }

    #endregion

    #region Panning and level adjustment

    /// <summary>
    ///     Sets the left/right pan level.
    /// </summary>
    /// <param name="pan">
    ///     Pan level where -1 represents full left, 0 represents center and 1 represents full right.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This is a convenience function to avoid passing a matrix, it will overwrite values set via
    ///         <see cref="SetMixLevelsInput" />, <see cref="SetMixLevelsOutput" /> and
    ///         <see cref="SetMixMatrix(float[,], int)" />.
    ///     </para>
    ///     <para>
    ///         Mono inputs are panned from left to right using constant power panning (nonlinear fade). Stereo and greater
    ///         inputs will isolate the front left and right input channels and fade them up and down based on the pan value
    ///         (silencing other channels). The output channel count will always match the System speaker mode set via
    ///         <see cref="FmodSystem.SetSoftwareFormat" />.
    ///     </para>
    ///     <para>
    ///         If the System is initialized with <see cref="Fmod.SpeakerMode.Raw" /> calling this function will produce
    ///         silence.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetMixMatrix" />
    public void SetPan(float pan)
    {
        ThrowIfDisposed();
        var result = Handle.SetPan(pan);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Sets the incoming volume level for each channel of a multichannel signal.
    /// </summary>
    /// <param name="levels">
    ///     Array of volume levels for each incoming channel. Volume level. 0 = silent, 1 = full. Negative level inverts
    ///     the signal. Values larger than 1 amplify the signal.
    /// </param>
    /// <seealso cref="SetPan" />
    /// <seealso cref="SetMixLevelsOutput" />
    /// <seealso cref="SetMixMatrix(float[,], int)" />
    public void SetMixLevelsInput(float[] levels)
    {
        ThrowIfDisposed();
        if (levels.Length == 0) return;
        unsafe
        {
            fixed (float* pLevels = levels)
            {
                var result = Handle.SetMixLevelsInput(pLevels, levels.Length);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Sets the outgoing volume levels for each speaker.
    /// </summary>
    /// <param name="frontLeft">Volume level for <see cref="Fmod.Speaker.FrontLeft" />.</param>
    /// <param name="frontRight">Volume level for <see cref="Fmod.Speaker.FrontRight" />.</param>
    /// <param name="center">Volume level for <see cref="Fmod.Speaker.FrontCenter" />.</param>
    /// <param name="lfe">Volume level for <see cref="Fmod.Speaker.LowFrequency" />.</param>
    /// <param name="surroundLeft">Volume level for <see cref="Fmod.Speaker.SurroundLeft" />.</param>
    /// <param name="surroundRight">Volume level for <see cref="Fmod.Speaker.SurroundRight" />.</param>
    /// <param name="backLeft">Volume level for <see cref="Fmod.Speaker.BackLeft" />.</param>
    /// <param name="backRight">Volume level for <see cref="Fmod.Speaker.BackRight" />.</param>
    /// <remarks>
    ///     <para>
    ///         Specify the level for a given output speaker, if the channel count of the input and output do not match,
    ///         channels will be up/down mixed as appropriate to approximate the given speaker values.
    ///     </para>
    ///     <para>
    ///         This is a convenience function to avoid passing a matrix, it will overwrite values set via
    ///         <see cref="SetPan" />,
    ///         <see cref="SetMixLevelsInput" /> and <see cref="SetMixMatrix(float[,], int)" />.
    ///     </para>
    ///     <para>
    ///         The output channel count will always match the System speaker mode set via
    ///         <see cref="FmodSystem.SetSoftwareFormat" />.
    ///     </para>
    ///     <para>
    ///         If the System is initialized with <see cref="Fmod.SpeakerMode.Raw" /> calling this function will produce
    ///         silence.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetMixMatrix" />
    public void SetMixLevelsOutput(float frontLeft, float frontRight, float center, float lfe, float surroundLeft,
        float surroundRight, float backLeft, float backRight)
    {
        ThrowIfDisposed();
        var result = Handle.SetMixLevelsOutput(frontLeft, frontRight, center, lfe, surroundLeft, surroundRight,
            backLeft, backRight);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Sets a two-dimensional pan matrix that maps the signal from input channels (columns) to output speakers (rows).
    /// </summary>
    /// <param name="matrix">
    ///     Two-dimensional array of volume levels in row-major order. Each row represents an output speaker, each column
    ///     represents an input channel.
    /// </param>
    /// <param name="inChannelHop">
    ///     Width (total number of columns) in source matrix. A matrix element is referenced as
    ///     'rows * <paramref name="inChannelHop" /> + columns'.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This will overwrite values set via <see cref="SetPan" />, <see cref="SetMixLevelsInput" /> and
    ///         <see cref="SetMixLevelsOutput" />.
    ///     </para>
    ///     <para>
    ///         If no matrix is passed in a default upmix, downmix, or unit matrix will take its place. A unit matrix allows
    ///         a signal to pass through unchanged.
    ///     </para>
    ///     <para>
    ///         Matrix element values can be below 0 to invert a signal and above 1 to amplify the signal. Note that
    ///         increasing the signal level too far may cause audible distortion.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetMixMatrix" />
    public void SetMixMatrix(float[,]? matrix, int inChannelHop)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(matrix);
        var inChannels = matrix.GetLength(1);
        if (inChannelHop < inChannels)
            throw new ArgumentOutOfRangeException(
                nameof(inChannelHop), "inChannelHop cannot be less than the number of input channels (cols).");

        unsafe
        {
            fixed (float* pMatrix = matrix)
            {
                var result = Handle.SetMixMatrix(pMatrix, matrix.GetLength(0), inChannels, inChannelHop);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Sets a two-dimensional pan matrix that maps the signal from input channels (columns) to output speakers (rows).
    /// </summary>
    /// <param name="matrix">
    ///     Two-dimensional array of volume levels in row-major order. Each row represents an output speaker, each column
    ///     represents an input channel.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This will overwrite values set via <see cref="SetPan" />, <see cref="SetMixLevelsInput" /> and
    ///         <see cref="SetMixLevelsOutput" />.
    ///     </para>
    ///     <para>
    ///         If no matrix is passed in a default upmix, downmix, or unit matrix will take its place. A unit matrix allows
    ///         a signal to pass through unchanged.
    ///     </para>
    ///     <para>
    ///         Matrix element values can be below 0 to invert a signal and above 1 to amplify the signal. Note that
    ///         increasing the signal level too far may cause audible distortion.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetMixMatrix" />
    public void SetMixMatrix(float[,]? matrix)
    {
        var inChannels = matrix?.GetLength(1) ?? 0;
        SetMixMatrix(matrix, inChannels);
    }

    /// <summary>
    ///     Retrieves the dimensions (number of output channels (rows) and input channels (columns)) of the mix matrix.
    /// </summary>
    /// <returns>
    ///     A tuple containing the number of output channels (<c>OutChannels</c>) and input channels (<c>InChannels</c>).
    /// </returns>
    public (int OutChannels, int InChannels) GetMixMatrixDimensions()
    {
        ThrowIfDisposed();
        int outChannels, inChannels;
        unsafe
        {
            var result = Handle.GetMixMatrix(null, &outChannels, &inChannels, 0);
            FmodException.ThrowIfFailed(result);
        }

        return (outChannels, inChannels);
    }

    /// <summary>
    ///     Retrieves a 2-dimensional pan matrix that maps the signal from input channels (columns) to output speakers (rows).
    /// </summary>
    /// <param name="inChannelHop">
    ///     Width (total number of columns) in destination matrix. A matrix element is referenced as
    ///     'rows * <paramref name="inChannelHop" /> + columns'.
    /// </param>
    /// <returns>
    ///     Two-dimensional array of volume levels in row-major order. Each row represents an output speaker, each column
    ///     represents an input channel.
    /// </returns>
    /// <seealso cref="SetMixMatrix(float[,], int)" />
    public float[,] GetMixMatrix(int inChannelHop = 0)
    {
        ThrowIfDisposed();
        unsafe
        {
            int outChannels, inChannels;
            var result = Handle.GetMixMatrix(null, &outChannels, &inChannels, inChannelHop);
            FmodException.ThrowIfFailed(result);

            if (outChannels <= 0 || inChannels <= 0)
                return new float[0, 0];

            var matrix = new float[outChannels, inChannels];
            fixed (float* pMatrix = matrix)
            {
                result = Handle.GetMixMatrix(pMatrix, &outChannels, &inChannels, inChannelHop);
                FmodException.ThrowIfFailed(result);
            }

            return matrix;
        }
    }

    #endregion

    #region Filtering

    /// <summary>
    ///     The gain of the dry signal when built in lowpass / distance filtering is applied.
    /// </summary>
    /// <remarks>
    ///     0.0 = silent, 1.0 = full volume.
    /// </remarks>
    public float LowPassGain
    {
        get => GetLowPassGain();
        set => SetLowPassGain(value);
    }

    private void SetLowPassGain(float gain)
    {
        ThrowIfDisposed();
        var result = Handle.SetLowPassGain(gain);
        FmodException.ThrowIfFailed(result);
    }

    private float GetLowPassGain()
    {
        ThrowIfDisposed();
        float gain;
        unsafe
        {
            var result = Handle.GetLowPassGain(&gain);
            FmodException.ThrowIfFailed(result);
        }

        return gain;
    }

    /// <summary>
    ///     Sets the wet / send level for a particular reverb instance.
    /// </summary>
    /// <param name="instance">
    ///     Reverb instance index.
    /// </param>
    /// <param name="wet">
    ///     Send level for the signal to the reverb. 0 = none, 1 = full. Negative level inverts the signal.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Channels are automatically connected to all existing reverb instances due to the default wet level of 1.
    ///         <see cref="FmodChannelGroup" />s however will not send to any reverb by default requiring an explicit call to this
    ///         function.
    ///     </para>
    ///     <para>
    ///         <see cref="FmodChannelGroup" /> reverb is optimal for the case where you want to send 1 mixed signal to the reverb,
    ///         rather than a lot of individual <see cref="FmodChannel" /> reverb sends. It is advisable to do this to reduce CPU
    ///         if you have many <see cref="FmodChannel" />s inside a <see cref="FmodChannelGroup" />.
    ///     </para>
    ///     <para>
    ///         When setting a wet level for a <see cref="FmodChannelGroup" />, any <see cref="FmodChannel" />s under that
    ///         <see cref="FmodChannelGroup" /> will still have their existing sends to the reverb. To avoid this doubling up you
    ///         should explicitly set the <see cref="FmodChannel" /> wet levels to 0.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetReverbProperties" />
    public void SetReverbProperties(int instance, float wet)
    {
        ThrowIfDisposed();
        var result = Handle.SetReverbProperties(instance, wet);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the wet / send level for a particular reverb instance.
    /// </summary>
    /// <param name="instance">
    ///     Reverb instance index.
    /// </param>
    /// <returns>
    ///     Send level for the signal to the reverb.
    /// </returns>
    /// <seealso cref="SetReverbProperties" />
    public float GetReverbProperties(int instance)
    {
        ThrowIfDisposed();
        float wet;
        unsafe
        {
            var result = Handle.GetReverbProperties(instance, &wet);
            FmodException.ThrowIfFailed(result);
        }

        return wet;
    }

    #endregion

    #region DSP chain configuration

    /// <summary>
    ///     Retrieves the number of DSP units in the DSP chain.
    /// </summary>
    /// <seealso cref="GetDsp" />
    public int NumDsps => GetNumDsps();

    private int GetNumDsps()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = Handle.GetNumDsps(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Adds a DSP unit to the specified index in the DSP chain.
    /// </summary>
    /// <param name="index">
    ///     Offset into the DSP chain, see <see cref="Fmod.ChannelControlDspIndex" /> for special named offsets for 'head'
    ///     and 'tail' and 'fader' units.
    /// </param>
    /// <param name="dsp">
    ///     DSP unit to be added. (<see cref="FmodDsp" />)
    /// </param>
    /// <remarks>
    ///     If <paramref name="dsp" /> is already added to an existing object it will be removed and then added to this
    ///     object.
    /// </remarks>
    /// <seealso cref="RemoveDsp" />
    /// <seealso cref="FmodSystem.CreateDsp" />
    /// <seealso cref="FmodSystem.CreateDspByType" />
    public void AddDsp(int index, FmodDsp dsp)
    {
        ThrowIfDisposed();
        var result = Handle.AddDsp(index, dsp);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Removes the specified DSP unit from the DSP chain.
    /// </summary>
    /// <param name="dsp">
    ///     DSP unit to be removed. (<see cref="FmodDsp" />)
    /// </param>
    /// <seealso cref="AddDsp" />
    public void RemoveDsp(FmodDsp dsp)
    {
        ThrowIfDisposed();
        var result = Handle.RemoveDsp(dsp);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the DSP unit at the specified index in the DSP chain.
    /// </summary>
    /// <param name="index">
    ///     Offset into the DSP chain, see <see cref="Fmod.ChannelControlDspIndex" /> for special named offsets for 'head'
    ///     and 'tail' and 'fader' units.
    /// </param>
    /// <returns>
    ///     DSP unit at the specified index. (<see cref="FmodDsp" />)
    /// </returns>
    /// <seealso cref="NumDsps" />
    public FmodDsp GetDsp(int index)
    {
        ThrowIfDisposed();
        Fmod.Dsp dspHandle = default;
        unsafe
        {
            var result = Handle.GetDsp(index, &dspHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodDsp(dspHandle, false);
    }

    /// <summary>
    ///     Sets the index in the DSP chain of the specified DSP.
    /// </summary>
    /// <param name="dsp">
    ///     DSP unit that exists in the DSP chain. (<see cref="FmodDsp" />)
    /// </param>
    /// <param name="index">
    ///     Offset into the DSP chain to move the DSP to, see <see cref="Fmod.ChannelControlDspIndex" /> for special named
    ///     offsets.
    /// </param>
    /// <remarks>
    ///     This function moves an existing DSP unit to a different index in the DSP chain.
    /// </remarks>
    /// <seealso cref="GetDspIndex" />
    /// <seealso cref="NumDsps" />
    public void SetDspIndex(FmodDsp dsp, int index)
    {
        ThrowIfDisposed();
        var result = Handle.SetDspIndex(dsp, index);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the index of a DSP inside the Channel or ChannelGroup's DSP chain.
    /// </summary>
    /// <param name="dsp">
    ///     DSP unit that exists in the DSP chain. (<see cref="FmodDsp" />)
    /// </param>
    /// <returns>
    ///     Offset into the DSP chain.
    /// </returns>
    /// <seealso cref="SetDspIndex" />
    /// <seealso cref="NumDsps" />
    public int GetDspIndex(FmodDsp dsp)
    {
        ThrowIfDisposed();
        int index;
        unsafe
        {
            var result = Handle.GetDspIndex(dsp, &index);
            FmodException.ThrowIfFailed(result);
        }

        return index;
    }

    #endregion

    #region Sample accurate scheduling

    /// <summary>
    ///     The DSP clock values at this point in time. Returns the value for the tail DSP node and the tail DSP node of
    ///     the parent <see cref="FmodChannelGroup" />.
    /// </summary>
    /// <remarks>
    ///     The DSP clock is incremented per DSP buffer (see <see cref="FmodSystem.SetDspBufferSize" />) and runs at the
    ///     rate set via <see cref="FmodSystem.SetSoftwareFormat" />.
    /// </remarks>
    /// <seealso cref="SetFadePointRamp" />
    /// <seealso cref="AddFadePoint" />
    /// <seealso cref="Delay" />
    public (ulong dspClock, ulong parentDspClock) DspClock => GetDspClock();

    /// <summary>
    ///     A sample accurate start (and/or stop) time relative to the parent ChannelGroup DSP clock.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Every <see cref="FmodChannel" /> and <see cref="FmodChannelGroup" /> has its own DSP clock. A <see cref="FmodChannel" />
    ///         or <see cref="FmodChannelGroup" /> clock advances at the rate of the parent <see cref="FmodChannelGroup" /> it is
    ///         outputting to.
    ///     </para>
    ///     <para>
    ///         When a parent <see cref="FmodChannelGroup" /> changes pitch or pauses, the child clock will slow down or pause as
    ///         well.
    ///     </para>
    ///     <para>
    ///         Clock values are in samples and reference the parent <see cref="FmodChannelGroup" />'s DSP clock.
    ///     </para>
    /// </remarks>
    /// <seealso cref="DspClock" />
    public (ulong DspClockStart, ulong DspClockEnd, bool StopChannels) Delay
    {
        get => GetDelay();
        set => SetDelay(value.DspClockStart, value.DspClockEnd, value.StopChannels);
    }

    private (ulong dspClock, ulong parentDspClock) GetDspClock()
    {
        ThrowIfDisposed();
        ulong dspClock, parentDspClock;
        unsafe
        {
            var result = Handle.GetDspClock(&dspClock, &parentDspClock);
            FmodException.ThrowIfFailed(result);
        }

        return (dspClock, parentDspClock);
    }

    private void SetDelay(ulong dspClockStart, ulong dspClockEnd, bool stopChannels = true)
    {
        ThrowIfDisposed();
        var result = Handle.SetDelay(dspClockStart, dspClockEnd, stopChannels);
        FmodException.ThrowIfFailed(result);
    }

    private (ulong DspClockStart, ulong DspClockEnd, bool StopChannels) GetDelay()
    {
        ThrowIfDisposed();
        ulong start, end;
        bool stop;
        unsafe
        {
            var result = Handle.GetDelay(&start, &end, &stop);
            FmodException.ThrowIfFailed(result);
        }

        return (start, end, stop);
    }

    /// <summary>
    ///     Adds a sample accurate fade point at a time relative to the parent ChannelGroup DSP clock.
    /// </summary>
    /// <param name="dspClock">
    ///     DSP clock of the parent <see cref="FmodChannelGroup" /> to set the fade point volume.
    /// </param>
    /// <param name="volume">
    ///     Volume level at the given <paramref name="dspClock" />. Values above 1.0 amplify the signal.
    /// </param>
    /// <remarks>
    ///     Fade points are sample accurate volume changes stored in a list. When the DSP clock passes a fade point time,
    ///     the volume is ramped towards that target volume until the next fade point time is reached.
    /// </remarks>
    /// <seealso cref="SetFadePointRamp" />
    /// <seealso cref="RemoveFadePoints" />
    /// <seealso cref="GetFadePoints" />
    public void AddFadePoint(ulong dspClock, float volume)
    {
        ThrowIfDisposed();
        var result = Handle.AddFadePoint(dspClock, volume);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Adds a volume ramp at the specified time in the future using fade points.
    /// </summary>
    /// <param name="dspClock">
    ///     Time at which the ramp will end, as measured by the DSP clock of the parent <see cref="FmodChannelGroup" />.
    /// </param>
    /// <param name="volume">
    ///     Volume level at the given <paramref name="dspClock" />. 0 = silent, 1 = full.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This is a convenience function that creates a scheduled 64 sample fade point ramp from the current volume
    ///         level to volume arriving at <paramref name="dspClock" /> time.
    ///     </para>
    ///     <para>
    ///         Can be used in conjunction with <see cref="Delay" />.
    ///     </para>
    ///     <para>
    ///         All fade points after <paramref name="dspClock" /> will be removed.
    ///     </para>
    /// </remarks>
    /// <seealso cref="AddFadePoint" />
    /// <seealso cref="RemoveFadePoints" />
    /// <seealso cref="GetFadePoints" />
    public void SetFadePointRamp(ulong dspClock, float volume)
    {
        ThrowIfDisposed();
        var result = Handle.SetFadePointRamp(dspClock, volume);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Removes all fade points between the two specified clock values (inclusive).
    /// </summary>
    /// <param name="dspClockStart">
    ///     DSP clock of the parent <see cref="FmodChannelGroup" /> at which to begin removing fade points.
    /// </param>
    /// <param name="dspClockEnd">
    ///     DSP clock of the parent <see cref="FmodChannelGroup" /> at which to stop removing fade points.
    /// </param>
    /// <seealso cref="AddFadePoint" />
    /// <seealso cref="SetFadePointRamp" />
    /// <seealso cref="GetFadePoints" />
    public void RemoveFadePoints(ulong dspClockStart, ulong dspClockEnd)
    {
        ThrowIfDisposed();
        var result = Handle.RemoveFadePoints(dspClockStart, dspClockEnd);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves information about stored fade points.
    /// </summary>
    /// <param name="numPoints">
    ///     Number of fade points.
    /// </param>
    /// <param name="pointDspClock">
    ///     Array of DSP clock values that represent the fade point times.
    /// </param>
    /// <param name="pointVolume">
    ///     Array of volume levels that represent the fade point values.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Passing 0 / null for <paramref name="pointDspClock" /> and <paramref name="pointVolume" /> will allow you to
    ///         query the number of fade points stored, with result stored in <paramref name="numPoints" />.
    ///     </para>
    ///     <para>
    ///         If <paramref name="numPoints" /> is specified by the user, the value will be used as an input for the
    ///         maximum number of fade points to output. It will then output as the number of fade points retrieved.
    ///     </para>
    /// </remarks>
    /// <seealso cref="AddFadePoint" />
    /// <seealso cref="RemoveFadePoints" />
    /// <seealso cref="SetFadePointRamp" />
    public void GetFadePoints(ref uint numPoints, ulong[]? pointDspClock = null, float[]? pointVolume = null)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (uint* pNum = &numPoints)
            fixed (ulong* pClock = pointDspClock)
            fixed (float* pVol = pointVolume)
            {
                var result = Handle.GetFadePoints(pNum, pClock, pVol);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    #endregion

    #region Callbacks

    private bool HasActiveSubscriptions =>
        _managedCallback != null ||
        _end != null ||
        _virtualVoice != null ||
        _syncPoint != null ||
        _occlusion != null;

    private unsafe void EnsureNativeCallback()
    {
        ThrowIfDisposed();
        if (Handle.Handle == null) return;

        var key = (IntPtr)Handle.Handle;
        if (!_controlRegistry.ContainsKey(key))
        {
            _controlRegistry[key] = this;
            var result = Handle.SetCallback(&NativeChannelControlCallback);
            FmodException.ThrowIfFailed(result);
        }
    }

    private unsafe void CheckAndUnregisterNativeCallback()
    {
        if (HasActiveSubscriptions || Handle.Handle == null) return;

        var key = (IntPtr)Handle.Handle;
        _controlRegistry.TryRemove(key, out _);
        _ = Handle.SetCallback(null);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fmod.Result NativeChannelControlCallback(
        Fmod.ChannelControl controlHandle,
        Fmod.ChannelControlType controlType,
        Fmod.ChannelControlCallbackType callbackType,
        void* commandData1,
        void* commandData2)
    {
        try
        {
            if (!_controlRegistry.TryGetValue((IntPtr)controlHandle.Handle, out var control))
                return Fmod.Result.Ok;

            control.DispatchChannelControlCallback(callbackType, (IntPtr)commandData1,
                (IntPtr)commandData2);

            return control._managedCallback?.Invoke(control, controlType, callbackType, (IntPtr)commandData1,
                (IntPtr)commandData2) ?? Fmod.Result.Ok;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    private void DispatchChannelControlCallback(
        Fmod.ChannelControlCallbackType callbackType,
        IntPtr commandData1,
        IntPtr commandData2)
    {
        switch (callbackType)
        {
            case Fmod.ChannelControlCallbackType.End:
                _end?.Invoke(this);
                break;
            case Fmod.ChannelControlCallbackType.VirtualVoice:
                _virtualVoice?.Invoke(this, commandData1 != IntPtr.Zero);
                break;
            case Fmod.ChannelControlCallbackType.SyncPoint:
                _syncPoint?.Invoke(this, commandData1.ToInt32());
                break;
            case Fmod.ChannelControlCallbackType.Occlusion:
                _occlusion?.Invoke(this, commandData1, commandData2);
                break;
        }
    }

    /// <summary>
    ///     Sets the callback for ChannelControl level notifications.
    /// </summary>
    /// <param name="callback">
    ///     Callback to invoke. (<see cref="ChannelControlCallback" />)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Callbacks are called from the game thread when set from the Core API or Studio API in synchronous mode,
    ///         and from the Studio Update Thread when in default / async mode.
    ///     </para>
    /// </remarks>
    /// <seealso cref="ChannelControlCallback" />
    /// <seealso cref="Fmod.ChannelControlCallbackType" />
    public void SetCallback(ChannelControlCallback? callback)
    {
        ThrowIfDisposed();
        _managedCallback = callback;

        if (callback != null)
            EnsureNativeCallback();
        else
            CheckAndUnregisterNativeCallback();
    }

    #endregion

    #region General

    /// <summary>
    ///     A user value associated with this object.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function allows arbitrary user data to be attached to this object.
    ///     </para>
    /// </remarks>
    /// <seealso cref="UserData" />
    public IntPtr UserData
    {
        get => GetUserData();
        set => SetUserData(value);
    }

    private unsafe void SetUserData(IntPtr userData)
    {
        ThrowIfDisposed();
        var result = Handle.SetUserData((void*)userData);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe IntPtr GetUserData()
    {
        ThrowIfDisposed();
        void* data;
        var result = Handle.GetUserData(&data);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)data;
    }

    /// <summary>
    ///     Retrieves the System that created this object.
    /// </summary>
    /// <returns>
    ///     System object. (<see cref="FmodSystem" />)
    /// </returns>
    public FmodSystem GetSystemObject()
    {
        ThrowIfDisposed();
        Fmod.System nativeSys = default;
        unsafe
        {
            var result = Handle.GetSystemObject(&nativeSys);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSystem(nativeSys, false);
    }

    #endregion
}