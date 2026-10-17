using Addons.FmodGD.Interop;

namespace Addons.FmodGD.Studio;

/// <summary>
///     A source of audio signal that connects to the <see cref="ChannelGroup" /> mixing hierarchy.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.Channel" />.
/// </remarks>
public class FmodChannel : FmodChannelControl
{
    private readonly Fmod.Channel _chanHandle;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.Channel" /> handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD Channel struct handle.
    /// </param>
    public FmodChannel(Fmod.Channel handle) : base(handle)
    {
        _chanHandle = handle;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.Channel" /> struct.
    /// </summary>
    public new Fmod.Channel Native => _chanHandle;

    public static implicit operator Fmod.Channel(FmodChannel? channel)
    {
        channel?.ThrowIfDisposed();
        return channel?._chanHandle ?? default;
    }

    #region Playback Control

    /// <summary>
    ///     The frequency or playback rate.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When a sound is played, that sound's default frequency (see <see cref="FmodSound.Defaults" />) is used as the
    ///         initial frequency for the <see cref="FmodChannel" />.
    ///     </para>
    ///     <para>
    ///         A frequency can be set to any positive value. Negative frequencies are not supported.
    ///     </para>
    /// </remarks>
    /// <seealso cref="FmodChannelControl.Pitch" />
    public float Frequency
    {
        get => GetFrequency();
        set => SetFrequency(value);
    }

    /// <summary>
    ///     The priority used for virtual voice ordering.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Priority is used with the 'max channels' setting of <see cref="FmodSystem.Init" /> to determine what sound
    ///         gets mixed if the number of sounds playing exceeds the maximum available.
    ///     </para>
    ///     <para>
    ///         0 = most important, 256 = least important. Default = 128.
    ///     </para>
    /// </remarks>
    public int Priority
    {
        get => GetPriority();
        set => SetPriority(value);
    }

    /// <summary>
    ///     The current playback position.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When a sound is stopped, the position is reset back to 0.
    ///     </para>
    ///     <para>
    ///         Position is in milliseconds.
    ///     </para>
    /// </remarks>
    /// <seealso cref="FmodChannelControl.DspClock" />
    public uint Position
    {
        get => GetPosition();
        set => SetPosition(value);
    }

    /// <summary>
    ///     The ChannelGroup this object outputs to.
    /// </summary>
    /// <remarks>
    ///     When a Channel is created it is put into the master ChannelGroup (see
    ///     <see cref="FmodSystem.GetMasterChannelGroup" />).
    ///     This function allows you to redirect the output of a Channel to a different ChannelGroup.
    /// </remarks>
    /// <seealso cref="FmodSystem.GetMasterChannelGroup" />
    /// <seealso cref="FmodSystem.CreateChannelGroup(string)" />
    public FmodChannelGroup? ChannelGroup
    {
        get => GetChannelGroup();
        set => SetChannelGroup(value!);
    }

    /// <summary>
    ///     The number of times to loop before stopping.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         0 = oneshot (don't loop), 1 = loop once (play twice), -1 = loop forever. Default = -1 for looping sounds,
    ///         0 for non-looping sounds.
    ///     </para>
    ///     <para>
    ///         This function only has an effect on sounds loaded with <see cref="Fmod.Mode.LoopNormal" /> or
    ///         <see cref="Fmod.Mode.LoopBidi" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="LoopPoints" />
    public int LoopCount
    {
        get => GetLoopCount();
        set => SetLoopCount(value);
    }

    /// <summary>
    ///     The loop start and end points.
    /// </summary>
    /// <remarks>
    ///     If a loop end point is 0 or exceeds the length of the sound, it will default to the length of the sound.
    /// </remarks>
    /// <seealso cref="LoopCount" />
    /// <seealso cref="Position" />
    public (uint LoopStart, Fmod.TimeUnit LoopStartType, uint LoopEnd, Fmod.TimeUnit LoopEndType) LoopPoints
    {
        get => GetLoopPoints();
        set => SetLoopPoints(value.LoopStart, value.LoopStartType, value.LoopEnd, value.LoopEndType);
    }

    private float GetFrequency()
    {
        ThrowIfDisposed();
        float freq;
        unsafe
        {
            var result = _chanHandle.GetFrequency(&freq);
            FmodException.ThrowIfFailed(result);
        }

        return freq;
    }

    private void SetFrequency(float frequency)
    {
        ThrowIfDisposed();
        var result = _chanHandle.SetFrequency(frequency);
        FmodException.ThrowIfFailed(result);
    }

    private int GetPriority()
    {
        ThrowIfDisposed();
        int priority;
        unsafe
        {
            var result = _chanHandle.GetPriority(&priority);
            FmodException.ThrowIfFailed(result);
        }

        return priority;
    }

    private void SetPriority(int priority)
    {
        ThrowIfDisposed();
        var result = _chanHandle.SetPriority(priority);
        FmodException.ThrowIfFailed(result);
    }

    private uint GetPosition(Fmod.TimeUnit posType = Fmod.TimeUnit.Ms)
    {
        ThrowIfDisposed();
        uint position;
        unsafe
        {
            var result = _chanHandle.GetPosition(&position, posType);
            FmodException.ThrowIfFailed(result);
        }

        return position;
    }

    private void SetPosition(uint position, Fmod.TimeUnit posType = Fmod.TimeUnit.Ms)
    {
        ThrowIfDisposed();
        var result = _chanHandle.SetPosition(position, posType);
        FmodException.ThrowIfFailed(result);
    }

    private FmodChannelGroup? GetChannelGroup()
    {
        ThrowIfDisposed();
        Fmod.ChannelGroup channelGroup = default;
        unsafe
        {
            var result = _chanHandle.GetChannelGroup(&channelGroup);
            FmodException.ThrowIfFailed(result);
            return channelGroup.Handle != null
                ? new FmodChannelGroup(channelGroup, false)
                : null;
        }
    }

    private void SetChannelGroup(FmodChannelGroup channelGroup)
    {
        ThrowIfDisposed();
        Fmod.ChannelGroup nativeGroup = channelGroup;
        var result = _chanHandle.SetChannelGroup(nativeGroup);
        FmodException.ThrowIfFailed(result);
    }

    private int GetLoopCount()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _chanHandle.GetLoopCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    private void SetLoopCount(int loopCount)
    {
        ThrowIfDisposed();
        var result = _chanHandle.SetLoopCount(loopCount);
        FmodException.ThrowIfFailed(result);
    }

    private (uint LoopStart, Fmod.TimeUnit LoopStartType, uint LoopEnd, Fmod.TimeUnit LoopEndType) GetLoopPoints(
        Fmod.TimeUnit startType = Fmod.TimeUnit.Ms, Fmod.TimeUnit endType = Fmod.TimeUnit.Ms)
    {
        ThrowIfDisposed();
        uint start, end;
        unsafe
        {
            var result = _chanHandle.GetLoopPoints(&start, startType, &end, endType);
            FmodException.ThrowIfFailed(result);
        }

        return (start, startType, end, endType);
    }

    private void SetLoopPoints(uint loopStart, Fmod.TimeUnit loopStartType, uint loopEnd, Fmod.TimeUnit loopEndType)
    {
        ThrowIfDisposed();
        var result = _chanHandle.SetLoopPoints(loopStart, loopStartType, loopEnd, loopEndType);
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Information

    /// <summary>
    ///     Retrieves whether the Channel is being emulated by the virtual voice system.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When FMOD exceeds the maximum channel count set in <see cref="FmodSystem.Init" />, it will virtualize the
    ///         quietest channels. A virtual channel continues to advance playback position and update parameters, but
    ///         consumes minimal CPU and does not produce sound.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Priority" />
    /// <seealso cref="FmodChannelControl.Audibility" />
    public bool IsVirtual => GetIsVirtual();

    /// <summary>
    ///     Retrieves the currently playing Sound.
    /// </summary>
    /// <seealso cref="FmodSystem.PlaySound(FmodSound,FmodChannelGroup,bool)" />
    public FmodSound? CurrentSound => GetCurrentSound();

    /// <summary>
    ///     Retrieves the index of this object in the System Channel pool.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Channel index is in the range of 0 to the maxChannels parameter passed to <see cref="FmodSystem.Init" /> minus
    ///         1.
    ///     </para>
    /// </remarks>
    /// <seealso cref="FmodSystem.GetChannel(int)" />
    public int Index => GetIndex();

    private bool GetIsVirtual()
    {
        ThrowIfDisposed();
        bool isVirtual;
        unsafe
        {
            var result = _chanHandle.IsVirtual(&isVirtual);
            FmodException.ThrowIfFailed(result);
        }

        return isVirtual;
    }

    private FmodSound? GetCurrentSound()
    {
        ThrowIfDisposed();
        Fmod.Sound sound = default;
        unsafe
        {
            var result = _chanHandle.GetCurrentSound(&sound);
            FmodException.ThrowIfFailed(result);
            return sound.Handle != null
                ? new FmodSound(sound, false)
                : null;
        }
    }

    private int GetIndex()
    {
        ThrowIfDisposed();
        int idx;
        unsafe
        {
            var result = _chanHandle.GetIndex(&idx);
            FmodException.ThrowIfFailed(result);
        }

        return idx;
    }

    #endregion
}