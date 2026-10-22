using System;
using System.Buffers;
using System.Text;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     A submix in the mixing hierarchy akin to a bus that can contain both <see cref="FmodChannel" /> and
///     <see cref="FmodChannelGroup" /> objects.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.ChannelGroup" />.
/// </remarks>
public sealed class FmodChannelGroup : FmodChannelControl, IDisposable
{
    private Fmod.ChannelGroup _channelGroupHandle;

    /// <summary>
    ///     Returns true if the native resources have been released.
    /// </summary>
    public bool IsDisposed { get; private set; }

    /// <summary>
    ///     Indicates whether this instance owns the underlying native handle.
    /// </summary>
    public bool OwnsHandle { get; private set; }

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.ChannelGroup" /> handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD ChannelGroup struct handle.
    /// </param>
    /// <param name="owner">
    ///     If true, this instance will release the native handle when disposed.
    /// </param>
    public FmodChannelGroup(Fmod.ChannelGroup handle, bool owner = true) : base(handle)
    {
        _channelGroupHandle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Release the native resources associated with this object.
    /// </summary>
    public void Dispose()
    {
        if (IsDisposed) return;

        UnregisterControl();

        if (OwnsHandle)
            try
            {
                ReleaseNative();
            }
            catch (Exception)
            {
                // Suppress exception during object disposal to ensure safe cleanup
            }

        IsDisposed = true;

    }

    /// <summary>
    ///     Alias for <see cref="Dispose()" />.
    /// </summary>
    public void Release()
    {
        Dispose();
    }

    protected override void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        base.ThrowIfDisposed();
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.ChannelGroup" /> struct.
    /// </summary>
    public new Fmod.ChannelGroup Native => _channelGroupHandle;

    public static implicit operator Fmod.ChannelGroup(FmodChannelGroup? group)
    {
        group?.ThrowIfDisposed();
        return group?._channelGroupHandle ?? default;
    }

    #region Channel management

    /// <summary>
    ///     Retrieves the number of Channels that feed into to this group.
    /// </summary>
    /// <seealso cref="GetChannel" />
    public int NumChannels => GetNumChannels();

    private int GetNumChannels()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _channelGroupHandle.GetNumChannels(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Retrieves the Channel at the specified index in the list of Channel inputs.
    /// </summary>
    /// <param name="index">
    ///     Offset into the list of <see cref="FmodChannel" /> inputs.
    /// </param>
    /// <returns>
    ///     Channel at the specified index. (<see cref="FmodChannel" />)
    /// </returns>
    /// <seealso cref="NumChannels" />
    public FmodChannel GetChannel(int index)
    {
        ThrowIfDisposed();
        Fmod.Channel chanHandle = default;
        unsafe
        {
            var result = _channelGroupHandle.GetChannel(index, &chanHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodChannel(chanHandle);
    }

    #endregion

    #region ChannelGroup management

    /// <summary>
    ///     Retrieves the number of ChannelGroups that feed into to this group.
    /// </summary>
    /// <seealso cref="AddGroup" />
    /// <seealso cref="GetGroup" />
    /// <seealso cref="ParentGroup" />
    public int NumGroups => GetNumGroups();

    /// <summary>
    ///     Retrieves the ChannelGroup this object outputs to.
    /// </summary>
    /// <seealso cref="AddGroup" />
    /// <seealso cref="NumGroups" />
    /// <seealso cref="GetGroup" />
    public FmodChannelGroup? ParentGroup => GetParentGroup();

    private int GetNumGroups()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _channelGroupHandle.GetNumGroups(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    private FmodChannelGroup? GetParentGroup()
    {
        ThrowIfDisposed();
        Fmod.ChannelGroup grpHandle = default;
        unsafe
        {
            var result = _channelGroupHandle.GetParentGroup(&grpHandle);
            FmodException.ThrowIfFailed(result);
            return grpHandle.Handle != null
                ? new FmodChannelGroup(grpHandle, false)
                : null;
        }
    }

    /// <summary>
    ///     Adds a ChannelGroup as an input to this group.
    /// </summary>
    /// <param name="group">
    ///     Group to add. (<see cref="FmodChannelGroup" />)
    /// </param>
    /// <param name="propagateDspClock">
    ///     Recursively propagate this object's clock values to <paramref name="group" />.
    /// </param>
    /// <returns>
    ///     Connection between the head <see cref="FmodDsp" /> of <paramref name="group" /> and the tail <see cref="FmodDsp" />
    ///     of this object. (<see cref="FmodDspConnection" />)
    /// </returns>
    /// <seealso cref="NumGroups" />
    /// <seealso cref="GetGroup" />
    /// <seealso cref="ParentGroup" />
    public FmodDspConnection? AddGroup(FmodChannelGroup group, bool propagateDspClock = true)
    {
        ThrowIfDisposed();
        Fmod.ChannelGroup nativeGroup = group;
        Fmod.DspConnection connHandle = default;
        unsafe
        {
            var result = _channelGroupHandle.AddGroup(nativeGroup, propagateDspClock, &connHandle);
            FmodException.ThrowIfFailed(result);

            return connHandle.Handle != null ? new FmodDspConnection(connHandle) : null;
        }
    }

    /// <summary>
    ///     Retrieves the ChannelGroup at the specified index in the list of group inputs.
    /// </summary>
    /// <param name="index">
    ///     Offset into the list of group inputs.
    /// </param>
    /// <returns>
    ///     Group at the specified index. (<see cref="FmodChannelGroup" />)
    /// </returns>
    /// <seealso cref="AddGroup" />
    /// <seealso cref="ParentGroup" />
    public FmodChannelGroup GetGroup(int index)
    {
        ThrowIfDisposed();
        Fmod.ChannelGroup grpHandle = default;
        unsafe
        {
            var result = _channelGroupHandle.GetGroup(index, &grpHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodChannelGroup(grpHandle, false);
    }

    #endregion

    #region General

    /// <summary>
    ///     Retrieves the name set when the group was created.
    /// </summary>
    /// <seealso cref="FmodSystem.GetMasterChannelGroup" />
    /// <seealso cref="FmodSystem.CreateChannelGroup(string)" />
    public string Name => GetName();

    private string GetName()
    {
        ThrowIfDisposed();
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(256);
        try
        {
            unsafe
            {
                fixed (sbyte* pBuffer = buffer)
                {
                    var result = _channelGroupHandle.GetName(pBuffer, buffer.Length);
                    FmodException.ThrowIfFailed(result);

                    var len = new ReadOnlySpan<sbyte>(pBuffer, buffer.Length).IndexOf((sbyte)0);
                    if (len == -1) len = buffer.Length;

                    return new string(pBuffer, 0, len, Encoding.UTF8);
                }
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    /// <summary>
    ///     Frees the memory for the group.
    /// </summary>
    /// <remarks>
    ///     Any <see cref="FmodChannel" />s or <see cref="FmodChannelGroup" />s feeding into this group are moved to the master
    ///     <see cref="FmodChannelGroup" />.
    /// </remarks>
    /// <seealso cref="FmodSystem.CreateChannelGroup(string)" />
    /// <seealso cref="FmodSystem.GetMasterChannelGroup" />
    private void ReleaseNative()
    {
        unsafe
        {
            if (_channelGroupHandle.Handle == null) return;
        }

        var result = _channelGroupHandle.Release();
        FmodException.ThrowIfFailed(result);

        _channelGroupHandle = default;
        Handle = default;
    }

    #endregion
}