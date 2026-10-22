using System.Buffers;
using System.Text;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;

namespace Addons.FmodGD.Studio;

/// <summary>
///     Represents a global mixer bus.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.Studio.Bus" />.
/// </remarks>
public class FmodBus
{
    private readonly Fmod.Studio.Bus _handle;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.Studio.Bus" /> handle.
    /// </summary>
    /// <param name="handle">Underlying FMOD Studio Bus struct handle.</param>
    public FmodBus(Fmod.Studio.Bus handle)
    {
        _handle = handle;
    }

    /// <summary>
    ///     Gets the underlying raw <see cref="Fmod.Studio.Bus" /> struct.
    /// </summary>
    public Fmod.Studio.Bus Native => _handle;

    public static implicit operator Fmod.Studio.Bus(FmodBus? bus)
    {
        return bus?._handle ?? default;
    }

    #region Playback Control

    /// <summary>
    ///     Sets the pause state.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function allows pausing/unpausing of all audio routed into the bus.
    ///     </para>
    ///     <para>
    ///         An individual pause state is kept for each bus. Pausing a bus will override the pause state of its inputs
    ///         (meaning they return true from <see cref="Paused" />), while unpausing a bus will cause its inputs to obey
    ///         their individual pause state. The pause state is processed in the Studio system update, so
    ///         <see cref="Paused" /> will return the state as determined by the last update.
    ///     </para>
    /// </remarks>
    public bool Paused { get => GetPaused(); set => SetPaused(value); }

    private void SetPaused(bool paused)
    {
        var result = _handle.SetPaused(paused);
        FmodException.ThrowIfFailed(result);
    }

    private bool GetPaused()
    {
        bool p;
        unsafe
        {
            var result = _handle.GetPaused(&p);
            FmodException.ThrowIfFailed(result);
        }

        return p;
    }

    /// <summary>
    ///     Stops all event instances that are routed into the bus.
    /// </summary>
    /// <param name="mode">
    ///     Stop mode. (<see cref="Fmod.Studio.StopMode" />)
    /// </param>
    public void StopAllEvents(Fmod.Studio.StopMode mode = Fmod.Studio.StopMode.AllowFadeOut)
    {
        var result = _handle.StopAllEvents(mode);
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Playback Properties

    /// <summary>
    ///     The volume level.
    /// </summary>
    /// <remarks>
    ///     This volume is applied as a scaling factor to the volume level set in FMOD Studio.
    /// </remarks>
    /// <seealso cref="FinalVolume" />
    public float Volume { get => GetVolume().Set; set => SetVolume(value); }

    /// <summary>
    ///     The final combined volume level.
    /// </summary>
    /// <remarks>
    ///     The value is calculated by combining the volume set via <see cref="Volume" /> with the bus's default volume and any
    ///     snapshots or VCAs that affect the bus. Volume changes are processed in the Studio system update, so
    ///     <c>finalvolume</c> will be the value calculated by the last update.
    /// </remarks>
    /// <seealso cref="Volume" />
    public float FinalVolume => GetVolume().Final;

    /// <summary>
    ///     Sets the mute state.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Mute is an additional control for volume, the effect of which is equivalent to setting the volume to zero.
    ///     </para>
    ///     <para>
    ///         An individual mute state is kept for each bus. Muting a bus will override the mute state of its inputs (meaning
    ///         they return true from <see cref="Mute" />), while unmuting a bus will cause its inputs to obey their individual
    ///         mute state. The mute state is processed in the Studio system update, so <see cref="Mute" /> will return the
    ///         state as determined by the last update.
    ///     </para>
    /// </remarks>
    public bool Mute { get => GetMute(); set => SetMute(value); }

    /// <summary>
    ///     Sets the port index to use when attaching to an output port.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When a bus which is an output port is instantiated it is connected to an output port based on the port type set
    ///         in FMOD Studio. For some port types, a platform-specific port index is required to connect to the correct
    ///         output port. For example, if the output port type is a speaker in a controller, then a platform-specific port
    ///         index may be required to specify which controller the bus is to attach to. In such a case, call this function
    ///         passing the platform specific port index.
    ///     </para>
    ///     <para>
    ///         There is no need to call this function for port types which do not require an index.
    ///     </para>
    ///     <para>
    ///         This function may be called at any time after a bank containing the bus has been loaded.
    ///     </para>
    /// </remarks>
    /// <seealso cref="PortIndex" />
    public Fmod.PortIndex PortIndex { get => GetPortIndex(); set => SetPortIndex(value); }

    private void SetVolume(float volume)
    {
        var result = _handle.SetVolume(volume);
        FmodException.ThrowIfFailed(result);
    }

    private (float Set, float Final) GetVolume()
    {
        float set, final;
        unsafe
        {
            var result = _handle.GetVolume(&set, &final);
            FmodException.ThrowIfFailed(result);
        }

        return (set, final);
    }

    private void SetMute(bool mute)
    {
        var result = _handle.SetMute(mute);
        FmodException.ThrowIfFailed(result);
    }

    private bool GetMute()
    {
        bool m;
        unsafe
        {
            var result = _handle.GetMute(&m);
            FmodException.ThrowIfFailed(result);
        }

        return m;
    }

    private void SetPortIndex(Fmod.PortIndex index)
    {
        var result = _handle.SetPortIndex(index);
        FmodException.ThrowIfFailed(result);
    }

    private Fmod.PortIndex GetPortIndex()
    {
        Fmod.PortIndex idx;
        unsafe
        {
            var result = _handle.GetPortIndex(&idx);
            FmodException.ThrowIfFailed(result);
        }

        return idx;
    }

    #endregion

    #region Core

    /// <summary>
    ///     Retrieves the core ChannelGroup.
    /// </summary>
    /// <returns>
    ///     The core <see cref="ChannelGroup" />, or null if not available.
    /// </returns>
    /// <remarks>
    ///     By default, the <see cref="ChannelGroup" /> will only exist when it is needed; see Signal Paths for details. If the
    ///     <see cref="ChannelGroup" /> does not exist, this function will return <see cref="Fmod.Result.ErrStudioNotLoaded" />
    ///     .
    /// </remarks>
    /// <seealso cref="LockChannelGroup" />
    public FmodChannelGroup? ChannelGroup => GetChannelGroup();

    private FmodChannelGroup? GetChannelGroup()
    {
        Fmod.ChannelGroup nativeGroup = default;
        unsafe
        {
            var result = _handle.GetChannelGroup(&nativeGroup);
            FmodException.ThrowIfFailed(result);
            return nativeGroup.Handle != null
                ? new FmodChannelGroup(nativeGroup, false)
                : null;
        }
    }

    /// <summary>
    ///     Locks the core ChannelGroup.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function forces the system to create the <see cref="ChannelGroup" /> and keep it available until
    ///         <see cref="UnlockChannelGroup" /> is called. See Signal Paths for details.
    ///     </para>
    ///     <para>
    ///         The <see cref="ChannelGroup" /> may not be available immediately after calling this function. When Studio has
    ///         been initialized in asynchronous mode, the <see cref="ChannelGroup" /> will not be created until the command
    ///         has been executed in the async thread. When Studio has been initialized with
    ///         <see cref="Fmod.Studio.InitFlags.SynchronousUpdate" />, the <see cref="ChannelGroup" /> will be created in the
    ///         next <see cref="FmodStudioSystem.Update" /> call.
    ///     </para>
    ///     <para>
    ///         You can call <see cref="FmodStudioSystem.FlushCommands" /> to ensure the <see cref="ChannelGroup" /> has been
    ///         created. Alternatively you can keep trying to obtain the <see cref="ChannelGroup" /> via
    ///         <see cref="ChannelGroup" /> until it is ready.
    ///     </para>
    /// </remarks>
    public void LockChannelGroup()
    {
        var result = _handle.LockChannelGroup();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Unlocks the core ChannelGroup.
    /// </summary>
    /// <remarks>
    ///     This function allows the system to destroy the <see cref="ChannelGroup" /> when it is not needed. See Signal Paths
    ///     for details.
    /// </remarks>
    /// <seealso cref="LockChannelGroup" />
    public void UnlockChannelGroup()
    {
        var result = _handle.UnlockChannelGroup();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Profiling

    /// <summary>
    ///     The bus CPU usage data.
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
    ///     Memory usage statistics are only available in logging builds, in release builds the result will contain zero for
    ///     all values after calling this function.
    /// </remarks>
    public Fmod.Studio.MemoryUsage MemoryUsage => GetMemoryUsage();

    private (uint Exclusive, uint Inclusive) GetCpuUsage()
    {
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
        Fmod.Studio.MemoryUsage usage;
        unsafe
        {
            var result = _handle.GetMemoryUsage(&usage);
            FmodException.ThrowIfFailed(result);
        }

        return usage;
    }

    #endregion

    #region General

    /// <summary>
    ///     Retrieves the GUID.
    /// </summary>
    /// <returns>
    ///     The 128-bit GUID.
    /// </returns>
    public Fmod.Guid Id => GetId();

    /// <summary>
    ///     Retrieves the path.
    /// </summary>
    /// <returns>
    ///     The path of the bus.
    /// </returns>
    /// <remarks>
    ///     The strings bank must be loaded prior to calling this function, otherwise
    ///     <see cref="Fmod.Result.ErrEventNotFound" /> is returned.
    /// </remarks>
    public string Path => GetPath();

    /// <summary>
    ///     Checks that the Bus reference is valid.
    /// </summary>
    /// <returns>
    ///     True if this bus reference is valid, false otherwise.
    /// </returns>
    public bool IsValid => _handle.IsValid();

    private Fmod.Guid GetId()
    {
        Fmod.Guid gid;
        unsafe
        {
            var result = _handle.GetId(&gid);
            FmodException.ThrowIfFailed(result);
        }

        return gid;
    }

    private string GetPath()
    {
        var retrieved = 0;
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(256);
        try
        {
            unsafe
            {
                Fmod.Result result;
                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetPath(pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    pool.Return(buffer);
                    buffer = pool.Rent(retrieved);
                    fixed (sbyte* pBuf = buffer)
                    {
                        result = _handle.GetPath(pBuf, buffer.Length, &retrieved);
                    }
                }

                FmodException.ThrowIfFailed(result);
                fixed (sbyte* pBuf = buffer)
                {
                    var len = retrieved - 1;

                    return new string(pBuf, 0, len, Encoding.UTF8);
                }
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    #endregion
}
