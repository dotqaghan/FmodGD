using System;
using System.Buffers;
using System.Text;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;

namespace Addons.FmodGD.Studio;

/// <summary>
///     Banks made in FMOD Studio contain the metadata and audio sample data required for runtime mixing and playback.
///     Audio sample data may be packed into the same bank as the event metadata which references it, or it may be packed
///     into separate banks.
/// </summary>
/// <remarks>
///     <para>
///         Wrapper around <see cref="Fmod.Studio.Bank" />.
///     </para>
/// </remarks>
public class FmodBank : FmodResource
{
    private Fmod.Studio.Bank _handle;

    /// <summary>
    ///     Creates a managed wrapper from an existing <see cref="Fmod.Studio.Bank" /> handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD Studio Bank struct handle.
    /// </param>
    /// <param name="owner">
    ///     If true, this instance will release the native handle when disposed.
    /// </param>
    public FmodBank(Fmod.Studio.Bank handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Gets the underlying raw <see cref="Fmod.Studio.Bank" /> struct.
    /// </summary>
    public Fmod.Studio.Bank Native => _handle;

    public static implicit operator Fmod.Studio.Bank(FmodBank? bank)
    {
        bank?.ThrowIfDisposed();
        return bank?._handle ?? default;
    }

    #region Loading

    /// <summary>
    ///     Retrieves the loading state.
    /// </summary>
    /// <returns>
    ///     Loading state.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This function may be used to check the loading state of a bank which has been loaded asynchronously using the
    ///         FMOD_STUDIO_LOAD_BANK_NONBLOCKING flag, or is pending unload following a call to <see cref="Unload" />.
    ///     </para>
    ///     <para>
    ///         If an asynchronous load failed due to a file error <c>state</c> will contain FMOD_STUDIO_LOADING_STATE_ERROR
    ///         and the return code from this function will be the error code of the bank load function.
    ///     </para>
    /// </remarks>
    public Fmod.Studio.LoadingState LoadingState => GetLoadingState();

    /// <summary>
    ///     Retrieves the loading state of the samples in the bank.
    /// </summary>
    /// <returns>
    ///     Sample loading state.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         May be used for tracking the status of the <see cref="LoadSampleData" /> operation.
    ///     </para>
    ///     <para>
    ///         If <see cref="LoadSampleData" /> has not been called for the bank then this function will return
    ///         FMOD_STUDIO_LOADING_STATE_UNLOADED even though sample data may have been loaded by other API calls.
    ///     </para>
    ///     <para>
    ///         <b>See also:</b> <see cref="UnloadSampleData" />, Sample Data Loading
    ///     </para>
    /// </remarks>
    public Fmod.Studio.LoadingState SampleLoadingState => GetSampleLoadingState();

    private Fmod.Studio.LoadingState GetLoadingState()
    {
        ThrowIfDisposed();
        Fmod.Studio.LoadingState state;
        unsafe
        {
            var result = _handle.GetLoadingState(&state);
            FmodException.ThrowIfFailed(result);
        }

        return state;
    }

    private Fmod.Studio.LoadingState GetSampleLoadingState()
    {
        ThrowIfDisposed();
        Fmod.Studio.LoadingState state;
        unsafe
        {
            var result = _handle.GetSampleLoadingState(&state);
            FmodException.ThrowIfFailed(result);
        }

        return state;
    }

    /// <summary>
    ///     Loads non-streaming sample data for all events in the bank.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Use this function to preload sample data ahead of time so that the events in the bank can play immediately when
    ///         started.
    ///     </para>
    ///     <para>
    ///         This function is equivalent to calling <see cref="FmodEventDescription.LoadSampleData" /> for all events in the
    ///         bank, including referenced events.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SampleLoadingState" />
    /// <seealso cref="UnloadSampleData" />
    public void LoadSampleData()
    {
        ThrowIfDisposed();
        var result = _handle.LoadSampleData();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Unloads non-streaming sample data for all events in the bank.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Sample data loading is reference counted and the sample data will remain loaded until unload requests
    ///         corresponding to all load requests are made, or until the bank is unloaded. For more details see Sample Data
    ///         Loading.
    ///     </para>
    /// </remarks>
    /// <seealso cref="LoadSampleData" />
    public void UnloadSampleData()
    {
        ThrowIfDisposed();
        var result = _handle.UnloadSampleData();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Unloads the bank.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This will destroy all objects created from the bank, unload all sample data inside the bank, and invalidate all
    ///         API handles referring to the bank.
    ///     </para>
    ///     <para>
    ///         If the bank was loaded from user-managed memory, e.g. by <see cref="FmodStudioSystem.LoadBankMemory" /> with
    ///         the
    ///         <see cref="Fmod.Studio.LoadMemoryMode.MemoryPoint" /> mode, then the memory must not be freed until the unload
    ///         has completed. Poll the loading state using <see cref="LoadingState" /> or use the
    ///         <see cref="Fmod.Studio.SystemCallbackType.BankUnload" /> system callback to determine when it is safe to free
    ///         the memory.
    ///     </para>
    /// </remarks>
    public void Unload()
    {
        Dispose();
    }

    #endregion

    #region Buses

    /// <summary>
    ///     Retrieves the number of buses in the bank. This is only relevant for master banks, as other banks do not contain
    ///     buses.
    /// </summary>
    /// <returns>
    ///     Number of buses in the bank.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="BusList" /> to enumerate the buses in the bank.
    /// </remarks>
    public int BusCount => GetBusCount();

    /// <summary>
    ///     Retrieves a list of the buses in the bank. This is only relevant for master banks, as other banks do not contain
    ///     buses.
    /// </summary>
    /// <returns>
    ///     Array of <see cref="FmodBus" /> objects.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="BusCount" /> to enumerate the buses in the bank.
    /// </remarks>
    public FmodBus[] BusList => GetBusList();

    private int GetBusCount()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _handle.GetBusCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    private FmodBus[] GetBusList()
    {
        ThrowIfDisposed();
        var count = GetBusCount();
        if (count == 0) return [];

        var nativeList = new Fmod.Studio.Bus[count];
        int actualCount;
        unsafe
        {
            fixed (Fmod.Studio.Bus* pList = nativeList)
            {
                var result = _handle.GetBusList(pList, count, &actualCount);
                FmodException.ThrowIfFailed(result);
            }
        }

        var array = new FmodBus[actualCount];
        for (var i = 0; i < actualCount; i++)
            array[i] = new FmodBus(nativeList[i]);

        return array;
    }

    #endregion

    #region Events

    /// <summary>
    ///     Retrieves the number of event descriptions in the bank.
    /// </summary>
    /// <returns>
    ///     Number of event descriptions in the bank.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         May be used in conjunction with <see cref="EventList" /> to enumerate the events in the bank.
    ///     </para>
    ///     <para>
    ///         This function counts the events which were added to the bank by the sound designer. The bank may contain
    ///         additional events which are referenced by event instruments but were not added to the bank, and those
    ///         referenced events are not counted.
    ///     </para>
    /// </remarks>
    public int EventCount => GetEventCount();

    /// <summary>
    ///     Retrieves a list of the event descriptions in the bank.
    /// </summary>
    /// <returns>
    ///     Array of <see cref="FmodEventDescription" /> objects.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         May be used in conjunction with <see cref="EventCount" /> to enumerate the events in the bank.
    ///     </para>
    ///     <para>
    ///         This function retrieves the events which were added to the bank by the sound designer. The bank may contain
    ///         additional events which are referenced by event instruments but were not added to the bank, and those
    ///         referenced events are not retrieved.
    ///     </para>
    /// </remarks>
    public FmodEventDescription[] EventList => GetEventList();

    private int GetEventCount()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _handle.GetEventCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    private FmodEventDescription[] GetEventList()
    {
        ThrowIfDisposed();
        var count = GetEventCount();
        if (count == 0) return [];

        var nativeList = new Fmod.Studio.EventDescription[count];
        int actualCount;
        unsafe
        {
            fixed (Fmod.Studio.EventDescription* pList = nativeList)
            {
                var result = _handle.GetEventList(pList, count, &actualCount);
                FmodException.ThrowIfFailed(result);
            }
        }

        var array = new FmodEventDescription[actualCount];
        for (var i = 0; i < actualCount; i++)
            array[i] = new FmodEventDescription(nativeList[i]);
        return array;
    }

    #endregion

    #region String Table

    /// <summary>
    ///     Retrieves the number of string table entries in the bank. This is only relevant for studio string banks, as other
    ///     banks do not contain string tables.
    /// </summary>
    /// <returns>
    ///     Number of string table entries in the bank.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="GetStringInfo" /> to enumerate the string table in a bank.
    /// </remarks>
    public int StringCount => GetStringCount();

    private int GetStringCount()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _handle.GetStringCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Retrieves a string table entry. This is only relevant for studio string banks, as other banks do not contain string
    ///     tables.
    /// </summary>
    /// <param name="index">
    ///     String table entry index.
    /// </param>
    /// <returns>
    ///     A tuple containing the GUID and path of the string table entry.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="StringCount" /> to enumerate the string table in a bank.
    /// </remarks>
    public (Fmod.Guid id, string path) GetStringInfo(int index)
    {
        ThrowIfDisposed();

        Fmod.Guid id = default;
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(512);
        try
        {
            unsafe
            {
                var retrieved = 0;
                Fmod.Result result;

                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetStringInfo(index, &id, pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    var newBuffer = pool.Rent(retrieved);
                    pool.Return(buffer);
                    buffer = newBuffer;

                    fixed (sbyte* pBuf = buffer)
                    {
                        result = _handle.GetStringInfo(index, &id, pBuf, buffer.Length, &retrieved);
                    }
                }

                FmodException.ThrowIfFailed(result);

                var len = retrieved - 1;

                fixed (sbyte* pBuf = buffer)
                {
                    var path = new string(pBuf, 0, len, Encoding.UTF8);

                    return (id, path);
                }
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    #endregion

    #region VCAs

    /// <summary>
    ///     Retrieves the number of VCAs in the bank.
    /// </summary>
    /// <returns>
    ///     Number of VCAs in the bank.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="VcaList" /> to enumerate the VCAs in a bank.
    /// </remarks>
    public int VcaCount => GetVcaCount();

    /// <summary>
    ///     Retrieves a list of the VCAs in the bank.
    /// </summary>
    /// <returns>
    ///     Array of <see cref="FmodVca" /> objects.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="VcaCount" /> to enumerate the VCAs in a bank.
    /// </remarks>
    public FmodVca[] VcaList => GetVcaList();

    private int GetVcaCount()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _handle.GetVcaCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    private FmodVca[] GetVcaList()
    {
        ThrowIfDisposed();
        var count = GetVcaCount();
        if (count == 0) return [];

        var nativeList = new Fmod.Studio.Vca[count];
        int actualCount;
        unsafe
        {
            fixed (Fmod.Studio.Vca* pList = nativeList)
            {
                var result = _handle.GetVcaList(pList, count, &actualCount);
                FmodException.ThrowIfFailed(result);
            }
        }

        var array = new FmodVca[actualCount];
        for (var i = 0; i < actualCount; i++)
            array[i] = new FmodVca(nativeList[i]);

        return array;
    }

    #endregion

    #region General

    /// <summary>
    ///     Retrieves the bank's GUID.
    /// </summary>
    /// <returns>
    ///     The 128-bit GUID.
    /// </returns>
    public Fmod.Guid Id => GetId();

    /// <summary>
    ///     Retrieves the path.
    /// </summary>
    /// <returns>
    ///     The bank path.
    /// </returns>
    /// <remarks>
    ///     The strings bank must be loaded prior to calling this function, otherwise
    ///     <see cref="Fmod.Result.ErrEventNotFound" /> is returned.
    /// </remarks>
    public string Path => GetPath();

    /// <summary>
    ///     Sets the bank's user data.
    /// </summary>
    /// <remarks>
    ///     This function allows arbitrary user data to be attached to this object. See the User Data section of the glossary
    ///     for an example of how to get and set user data.
    /// </remarks>
    /// <seealso cref="UserData" />
    public IntPtr UserData
    {
        get => GetUserData();
        set => SetUserData(value);
    }

    /// <summary>
    ///     Checks that the bank reference is valid.
    /// </summary>
    /// <returns>
    ///     True if this bank reference is valid, false otherwise.
    /// </returns>
    public bool IsValid => _handle.IsValid();

    private Fmod.Guid GetId()
    {
        ThrowIfDisposed();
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
        ThrowIfDisposed();
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(256);
        try
        {
            unsafe
            {
                var retrieved = 0;
                Fmod.Result result;
                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetPath(pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    var newBuffer = pool.Rent(retrieved);
                    pool.Return(buffer);
                    buffer = newBuffer;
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

    private unsafe void SetUserData(IntPtr userData)
    {
        ThrowIfDisposed();
        var result = _handle.SetUserData((void*)userData);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe IntPtr GetUserData()
    {
        ThrowIfDisposed();
        void* data;
        var result = _handle.GetUserData(&data);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)data;
    }

    protected override unsafe void ReleaseNative()
    {
        if (_handle.Handle == null) return;

        var result = _handle.Unload();
        FmodException.ThrowIfFailed(result);
        _handle = default;
    }

    #endregion
}