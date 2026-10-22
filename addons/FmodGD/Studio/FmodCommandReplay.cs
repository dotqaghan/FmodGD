using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;

namespace Addons.FmodGD.Studio;

/// <summary>
///     Managed callback for when the command replay advances to the next frame.
/// </summary>
/// <param name="replay">The <see cref="FmodCommandReplay" /> instance issuing the callback.</param>
/// <param name="commandIndex">Index of the command about to be executed.</param>
/// <param name="currentTime">Current playback time in seconds.</param>
/// <returns><see cref="Fmod.Result.Ok" /> on success, or an appropriate error code.</returns>
public delegate Fmod.Result CommandReplayFrameCallback(FmodCommandReplay replay, int commandIndex, float currentTime);

/// <summary>
///     Managed callback for custom bank loading during command replay.
/// </summary>
/// <param name="replay">The <see cref="FmodCommandReplay" /> instance issuing the callback.</param>
/// <param name="commandIndex">Index of the command requesting bank load.</param>
/// <param name="guid">GUID of the bank being loaded.</param>
/// <param name="bankFilename">Filename or path of the bank being loaded.</param>
/// <param name="flags">Bank loading flags.</param>
/// <param name="bank">The loaded <see cref="FmodBank" /> instance returned by the callback.</param>
/// <returns><see cref="Fmod.Result.Ok" /> on success, or an appropriate error code.</returns>
public delegate Fmod.Result CommandReplayLoadBankCallback(
    FmodCommandReplay replay,
    int commandIndex,
    Fmod.Guid guid,
    string bankFilename,
    Fmod.Studio.LoadBankFlags flags,
    out FmodBank? bank);

/// <summary>
///     Managed callback for custom event instance creation during command replay.
/// </summary>
/// <param name="replay">The <see cref="FmodCommandReplay" /> instance issuing the callback.</param>
/// <param name="commandIndex">Index of the command requesting instance creation.</param>
/// <param name="description">The <see cref="FmodEventDescription" /> from which to create the instance.</param>
/// <param name="instance">The created <see cref="FmodEventInstance" /> returned by the callback.</param>
/// <returns><see cref="Fmod.Result.Ok" /> on success, or an appropriate error code.</returns>
public delegate Fmod.Result CommandReplayCreateInstanceCallback(
    FmodCommandReplay replay,
    int commandIndex,
    FmodEventDescription description,
    out FmodEventInstance? instance);

/// <summary>
///     Playback object used to replay captured commands.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.Studio.CommandReplay" />.
/// </remarks>
public class FmodCommandReplay : FmodResource
{
    private static readonly ConcurrentDictionary<IntPtr, FmodCommandReplay> _replayRegistry = new();

    private Fmod.Studio.CommandReplay _handle;
    private CommandReplayCreateInstanceCallback? _managedCreateInstanceCallback;

    private CommandReplayFrameCallback? _managedFrameCallback;
    private CommandReplayLoadBankCallback? _managedLoadBankCallback;

    /// <summary>
    ///     Creates a managed wrapper from an existing <see cref="Fmod.Studio.CommandReplay" /> handle.
    /// </summary>
    /// <param name="handle">Underlying FMOD Studio CommandReplay struct handle.</param>
    /// <param name="owner">If true, this instance will release the native handle when disposed.</param>
    public FmodCommandReplay(Fmod.Studio.CommandReplay handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Gets the underlying raw <see cref="Fmod.Studio.CommandReplay" /> struct.
    /// </summary>
    public Fmod.Studio.CommandReplay Native => _handle;

    public static implicit operator Fmod.Studio.CommandReplay(FmodCommandReplay? replay)
    {
        replay?.ThrowIfDisposed();
        return replay?._handle ?? default;
    }

    #region Lifetime

    /// <summary>
    ///     Releases the command replay.
    /// </summary>
    protected override unsafe void ReleaseNative()
    {
        if (_handle.Handle == null) return;
        _replayRegistry.TryRemove((IntPtr)_handle.Handle, out _);
        var result = _handle.Release();
        FmodException.ThrowIfFailed(result);
        _handle = default;
    }

    #endregion

    #region Setup

    /// <summary>
    ///     Sets user data.
    /// </summary>
    /// <remarks>
    ///     This function allows arbitrary user data to be attached to this object. See the User Data section of the
    ///     glossary for an example of how to get and set user data.
    /// </remarks>
    /// <seealso cref="UserData" />
    /// <seealso cref="SetCreateInstanceCallback" />
    /// <seealso cref="SetFrameCallback" />
    /// <seealso cref="SetLoadBankCallback" />
    public IntPtr UserData { get => GetUserData(); set => SetUserData(value); }

    private bool HasActiveSubscriptions =>
        _managedCreateInstanceCallback != null ||
        _managedFrameCallback != null ||
        _managedLoadBankCallback != null;

    private void SetUserData(IntPtr userData)
    {
        ThrowIfDisposed();
        unsafe
        {
            var result = _handle.SetUserData((void*)userData);
            FmodException.ThrowIfFailed(result);
        }
    }

    private IntPtr GetUserData()
    {
        unsafe
        {
            ThrowIfDisposed();
            void* userData = null;
            var result = _handle.GetUserData(&userData);
            FmodException.ThrowIfFailed(result);
            return ((IntPtr)userData)!;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fmod.Result NativeCreateInstanceCallback(Fmod.Studio.CommandReplay replayHandle,
        int commandIndex, Fmod.Studio.EventDescription eventDescription, Fmod.Studio.EventInstance* instance,
        void* userData)
    {
        try
        {
            if (instance == null) return Fmod.Result.ErrInvalidParam;
            *instance = default;

            if (!_replayRegistry.TryGetValue((IntPtr)replayHandle.Handle, out var replay) ||
                replay._managedCreateInstanceCallback == null)
                return Fmod.Result.Ok;

            var desc = new FmodEventDescription(eventDescription);
            var result = replay._managedCreateInstanceCallback(replay, commandIndex, desc, out var instObj);
            if (result == Fmod.Result.Ok && instObj != null) *instance = instObj.Native;
            return result;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }


    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fmod.Result NativeFrameCallback(Fmod.Studio.CommandReplay replayHandle, int commandIndex,
        float currentTime, void* userData)
    {
        try
        {
            if (_replayRegistry.TryGetValue((IntPtr)replayHandle.Handle, out var replay) &&
                replay._managedFrameCallback != null)
                return replay._managedFrameCallback(replay, commandIndex, currentTime);
            return Fmod.Result.Ok;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fmod.Result NativeLoadBankCallback(Fmod.Studio.CommandReplay replayHandle, int commandIndex,
        Fmod.Guid* guid, sbyte* bankFilename, Fmod.Studio.LoadBankFlags flags, Fmod.Studio.Bank* bank, void* userData)
    {
        try
        {
            if (bank == null) return Fmod.Result.ErrInvalidParam;
            *bank = default;

            if (!_replayRegistry.TryGetValue((IntPtr)replayHandle.Handle, out var replay) ||
                replay._managedLoadBankCallback == null)
                return Fmod.Result.Ok;

            var g = guid != null ? *guid : default;
            var filename = bankFilename != null
                ? Marshal.PtrToStringUTF8((IntPtr)bankFilename) ?? string.Empty
                : string.Empty;
            var result = replay._managedLoadBankCallback(replay, commandIndex, g, filename, flags, out var bankObj);
            if (result == Fmod.Result.Ok && bankObj != null) *bank = bankObj.Native;
            return result;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    /// <summary>
    ///     Sets a path substitution that will be used when loading banks with this replay.
    /// </summary>
    /// <param name="bankPath">
    ///     The path to use when loading banks. (UTF-8 string)
    /// </param>
    /// <remarks>
    ///     <see cref="FmodStudioSystem.LoadBankFile" /> commands in the replay are redirected to load banks from the specified
    ///     directory, instead of using the directory recorded in the captured commands.
    /// </remarks>
    /// <seealso cref="SetLoadBankCallback" />
    public void SetBankPath(string bankPath)
    {
        unsafe
        {
            ThrowIfDisposed();
            using var nativePath = new FmodString(bankPath);
            fixed (sbyte* pPath = nativePath.Span)
            {
                var result = _handle.SetBankPath(pPath);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Sets the create event instance callback.
    /// </summary>
    /// <param name="callback">
    ///     Callback function. (<see cref="CommandReplayCreateInstanceCallback" />)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The createInstance callback is invoked each time a <see cref="FmodEventDescription.CreateInstance"/> command is
    ///         processed.
    ///     </para>
    ///     <para>
    ///         The callback can either create a new event instance based on the callback parameters or skip creating the
    ///         instance. If the instance is not created then subsequent commands for the event instance will be ignored in the
    ///         replay.
    ///     </para>
    ///     <para>
    ///         If this callback is not set then the system will always create an event instance.
    ///     </para>
    /// </remarks>
    /// <seealso cref="UserData" />
    public void SetCreateInstanceCallback(CommandReplayCreateInstanceCallback? callback)
    {
        ThrowIfDisposed();
        _managedCreateInstanceCallback = callback;
        unsafe
        {
            if (callback == null)
            {
                var result = _handle.SetCreateInstanceCallback(null);
                FmodException.ThrowIfFailed(result);
                if (!HasActiveSubscriptions && _handle.Handle != null)
                {
                    _replayRegistry.TryRemove((IntPtr)_handle.Handle, out _);
                }
            }
            else
            {
                if (_handle.Handle != null) _replayRegistry[(IntPtr)_handle.Handle] = this;
                var result = _handle.SetCreateInstanceCallback(&NativeCreateInstanceCallback);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Sets a callback that is issued each time the replay reaches a new frame.
    /// </summary>
    /// <param name="callback">
    ///     Callback function. (<see cref="CommandReplayFrameCallback" />)
    /// </param>
    /// <seealso cref="UserData" />
    public void SetFrameCallback(CommandReplayFrameCallback? callback)
    {
        ThrowIfDisposed();
        _managedFrameCallback = callback;
        unsafe
        {
            if (callback == null)
            {
                var result = _handle.SetFrameCallback(null);
                FmodException.ThrowIfFailed(result);
                if (!HasActiveSubscriptions && _handle.Handle != null)
                {
                    _replayRegistry.TryRemove((IntPtr)_handle.Handle, out _);
                }
            }
            else
            {
                if (_handle.Handle != null) _replayRegistry[(IntPtr)_handle.Handle] = this;
                var result = _handle.SetFrameCallback(&NativeFrameCallback);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Sets the bank loading callback.
    /// </summary>
    /// <param name="callback">
    ///     Callback function. (<see cref="CommandReplayLoadBankCallback" />)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The load bank callback is invoked whenever any of the Studio load bank functions are reached.
    ///     </para>
    ///     <para>
    ///         This callback is required to be implemented to successfully replay <see cref="FmodStudioSystem.LoadBankMemory"/>and
    ///         <see cref="FmodStudioSystem.LoadBankCustom"/> commands.
    ///     </para>
    ///     <para>
    ///         The callback is responsible for loading the bank based on the callback parameters. If the bank is not loaded
    ///         subsequent commands which reference objects in the bank will fail.
    ///     </para>
    ///     <para>
    ///         If this callback is not set then the system will attempt to load banks from file according to recorded
    ///         <see cref="FmodStudioSystem.LoadBankFile" /> commands and skip other load commands.
    ///     </para>
    /// </remarks>
    /// <seealso cref="UserData" />
    public void SetLoadBankCallback(CommandReplayLoadBankCallback? callback)
    {
        ThrowIfDisposed();
        _managedLoadBankCallback = callback;
        unsafe
        {
            if (callback == null)
            {
                var result = _handle.SetLoadBankCallback(null);
                FmodException.ThrowIfFailed(result);
                if (!HasActiveSubscriptions && _handle.Handle != null)
                {
                    _replayRegistry.TryRemove((IntPtr)_handle.Handle, out _);
                }
            }
            else
            {
                if (_handle.Handle != null) _replayRegistry[(IntPtr)_handle.Handle] = this;
                var result = _handle.SetLoadBankCallback(&NativeLoadBankCallback);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    #endregion

    #region Playback

    /// <summary>
    ///     Retrieves the progress through the command replay.
    /// </summary>
    /// <returns>
    ///     A tuple containing the command index and current playback time in seconds.
    /// </returns>
    /// <remarks>
    ///     If this function is called before <see cref="Start" /> then both <c>Index</c> and <c>CurrentTime</c>
    ///     will be returned as 0. If this function is called after <see cref="Stop" /> then the index and time of the last
    ///     command which was replayed will be returned.
    /// </remarks>
    public (int Index, float CurrentTime) CurrentCommand => GetCurrentCommand();

    /// <summary>
    ///     Retrieves the playback state.
    /// </summary>
    /// <returns>
    ///     Playback state.
    /// </returns>
    public Fmod.Studio.PlaybackState PlaybackState => GetPlaybackState();

    /// <summary>
    ///     Sets the paused state.
    /// </summary>
    /// <seealso cref="Paused" />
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
        var paused = false;
        unsafe
        {
            var result = _handle.GetPaused(&paused);
            FmodException.ThrowIfFailed(result);
        }

        return paused;
    }

    private unsafe Fmod.Studio.PlaybackState GetPlaybackState()
    {
        ThrowIfDisposed();
        Fmod.Studio.PlaybackState state = default;
        var result = _handle.GetPlaybackState(&state);
        FmodException.ThrowIfFailed(result);
        return state;
    }

    private (int CommandIndex, float CurrentTime) GetCurrentCommand()
    {
        ThrowIfDisposed();
        var commandIndex = 0;
        float currentTime = 0;
        unsafe
        {
            var result = _handle.GetCurrentCommand(&commandIndex, &currentTime);
            FmodException.ThrowIfFailed(result);
        }

        return (commandIndex, currentTime);
    }

    /// <summary>
    ///     Begins playback.
    /// </summary>
    /// <remarks>
    ///     If the replay is already running then calling this function will restart replay from the beginning.
    /// </remarks>
    /// <seealso cref="Stop" />
    /// <seealso cref="PlaybackState" />
    public void Start()
    {
        ThrowIfDisposed();
        var result = _handle.Start();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Stops playback.
    /// </summary>
    /// <remarks>
    ///     If the <see cref="Fmod.Studio.CommandReplayFlags.SkipCleanup"/> flag has been used then the system state is
    ///     left as it was at the end of the playback, otherwise all resources that were created as part of the replay
    ///     will be cleaned up.
    /// </remarks>
    /// <seealso cref="Start" />
    /// <seealso cref="PlaybackState" />
    /// <seealso cref="FmodStudioSystem.LoadCommandReplay" />
    public void Stop()
    {
        ThrowIfDisposed();
        var result = _handle.Stop();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Seeks the playback position to a command.
    /// </summary>
    /// <param name="commandIndex">
    ///     Command index to seek to.
    /// </param>
    /// <seealso cref="SeekToTime" />
    public void SeekToCommand(int commandIndex)
    {
        ThrowIfDisposed();
        var result = _handle.SeekToCommand(commandIndex);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Seeks the playback position to a time.
    /// </summary>
    /// <param name="time">
    ///     Time to seek to.
    /// </param>
    /// <remarks>
    ///     This function moves the playback position to the first command at or after <paramref name="time"/>. If no
    ///     command exists at or after <paramref name="time"/>; then <see cref="Fmod.Result.ErrEventNotFound" /> is
    ///     returned.
    /// </remarks>
    /// <seealso cref="SeekToCommand" />
    public void SeekToTime(float time)
    {
        ThrowIfDisposed();
        var result = _handle.SeekToTime(time);
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Query

    /// <summary>
    ///     Retrieves the number of commands in the replay.
    /// </summary>
    /// <returns>
    ///     Number of commands in the replay.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="GetCommandInfo" /> to enumerate the commands in the replay.
    /// </remarks>
    public int CommandCount => GetCommandCount();

    /// <summary>
    ///     Retrieves the total playback time.
    /// </summary>
    /// <returns>
    ///     Total playback length in seconds.
    /// </returns>
    public float Length => GetLength();

    /// <summary>
    ///     Retrieves the Studio System object associated with this replay object.
    /// </summary>
    /// <returns>
    ///     The parent <see cref="FmodStudioSystem" /> object.
    /// </returns>
    public FmodStudioSystem System => GetSystem();

    /// <summary>
    ///     Checks that the <see cref="FmodCommandReplay"/> reference is valid.
    /// </summary>
    /// <returns>
    ///     True if this command replay reference is valid, false otherwise.
    /// </returns>
    public bool IsValid => _handle.IsValid();

    private int GetCommandCount()
    {
        ThrowIfDisposed();
        var count = 0;
        unsafe
        {
            var result = _handle.GetCommandCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    private float GetLength()
    {
        ThrowIfDisposed();
        float length = 0;
        unsafe
        {
            var result = _handle.GetLength(&length);
            FmodException.ThrowIfFailed(result);
        }

        return length;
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
    ///     Retrieves the command index corresponding to the given playback time.
    /// </summary>
    /// <param name="time">
    ///     The time used to find a command index.
    /// </param>
    /// <returns>
    ///     Index of the command.
    /// </returns>
    /// <remarks>
    ///     This function will return an index for the first command at or after <paramref name="time"/>.
    ///     <paramref name="time"/> is greater than the total playback time then
    ///     <see cref="Fmod.Result.ErrEventNotFound" /> is returned.
    /// </remarks>
    /// <seealso cref="Length" />
    public int GetCommandAtTime(float time)
    {
        ThrowIfDisposed();
        var commandIndex = 0;
        unsafe
        {
            var result = _handle.GetCommandAtTime(time, &commandIndex);
            FmodException.ThrowIfFailed(result);
        }

        return commandIndex;
    }

    /// <summary>
    ///     Retrieves command information.
    /// </summary>
    /// <param name="commandIndex">
    ///     The index of the command.
    /// </param>
    /// <returns>
    ///     Command information struct (<see cref="Fmod.Studio.CommandInfo" />).
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="CommandCount" /> to enumerate the commands in the replay.
    /// </remarks>
    public Fmod.Studio.CommandInfo GetCommandInfo(int commandIndex)
    {
        ThrowIfDisposed();
        Fmod.Studio.CommandInfo info = default;
        unsafe
        {
            var result = _handle.GetCommandInfo(commandIndex, &info);
            FmodException.ThrowIfFailed(result);
        }

        return info;
    }

    /// <summary>
    ///     Retrieves the string representation of a command.
    /// </summary>
    /// <param name="commandIndex">
    ///     The index of the command.
    /// </param>
    /// <param name="bufferLength">Buffer length to be used to receive the string.</param>
    /// <returns>
    ///     String representation of the command.
    /// </returns>
    /// <remarks>
    ///     If the string representation of the command is too long to fit in the buffer it will be truncated and this
    ///     function will return <see cref="Fmod.Result.ErrTruncated"/>.
    /// </remarks>
    public string GetCommandString(int commandIndex, int bufferLength = 512)
    {
        unsafe
        {
            ThrowIfDisposed();
            var pool = ArrayPool<sbyte>.Shared;
            var buffer = pool.Rent(bufferLength);
            try
            {
                Fmod.Result result;
                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetCommandString(commandIndex, pBuf, buffer.Length);
                }

                FmodException.ThrowIfFailed(result);
                fixed (sbyte* pBuf = buffer)
                {
                    var len = 0;
                    while (len < buffer.Length && pBuf[len] != 0) len++;
                    return new string(pBuf, 0, len, Encoding.UTF8);
                }
            }
            finally
            {
                pool.Return(buffer);
            }
        }
    }

    #endregion
}
