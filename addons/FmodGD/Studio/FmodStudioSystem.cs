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
///     Managed callback signature for Studio System notifications and events.
/// </summary>
/// <param name="system">The <see cref="FmodStudioSystem" /> instance firing the callback.</param>
/// <param name="type">Type of system event that occurred.</param>
/// <param name="commandData">Event-specific command data pointer.</param>
/// <param name="userData">User data attached to the system.</param>
/// <returns><see cref="Fmod.Result.Ok" /> on success, or an appropriate error code.</returns>
public delegate Fmod.Result StudioSystemCallback(FmodStudioSystem system, Fmod.Studio.SystemCallbackType type,
    IntPtr commandData, IntPtr userData);

/// <summary>
///     The main system object for FMOD Studio.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.Studio.System" />.
/// </remarks>
public class FmodStudioSystem : FmodResource
{
    private static readonly ConcurrentDictionary<IntPtr, FmodStudioSystem> _systemRegistry = new();

    private Fmod.Studio.System _handle;
    private IntPtr _encryptionKeyMemory = IntPtr.Zero;
    private string? _cachedEncryptionKey;

    private StudioSystemCallback? _managedSystemCallback;

    /// <summary>
    ///     Gets whether this Studio System has been initialized via <see cref="Initialize" />.
    /// </summary>
    public bool IsInitialized { get; private set; }

    /// <summary>
    ///     Creates a new unmanaged FMOD Studio System instance.
    /// </summary>
    public FmodStudioSystem()
    {
        unsafe
        {
            Fmod.Studio.System handle = default;
            var result = Fmod.Studio.System.Create(&handle, Fmod.Version);
            FmodException.ThrowIfFailed(result);
            _handle = handle;
        }
    }

    /// <summary>
    ///     Creates a managed wrapper from an existing <see cref="Fmod.Studio.System" /> handle.
    /// </summary>
    /// <param name="handle">Underlying FMOD Studio System struct handle.</param>
    /// <param name="owner">If true, this instance will release the native handle when disposed.</param>
    public FmodStudioSystem(Fmod.Studio.System handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.Studio.System" /> struct.
    /// </summary>
    public Fmod.Studio.System Native => _handle;

    private bool HasActiveSubscriptions =>
        _managedSystemCallback != null ||
        _preUpdate != null ||
        _postUpdate != null ||
        _bankUnload != null ||
        _liveUpdateConnected != null ||
        _liveUpdateDisconnected != null;

    private unsafe void EnsureNativeCallback()
    {
        if (IsDisposed) return;
        if (_handle.Handle != null && !_systemRegistry.ContainsKey((IntPtr)_handle.Handle))
        {
            _systemRegistry[(IntPtr)_handle.Handle] = this;
            var result = _handle.SetCallback(&NativeSystemCallback, Fmod.Studio.SystemCallbackType.All);
            FmodException.ThrowIfFailed(result);
        }
    }

    private unsafe void CheckAndUnregisterNativeCallback()
    {
        if (HasActiveSubscriptions || _handle.Handle == null) return;

        var key = (IntPtr)_handle.Handle;
        _systemRegistry.TryRemove(key, out _);
        _ = _handle.SetCallback(null, Fmod.Studio.SystemCallbackType.All);
    }

    private Action<FmodStudioSystem>? _preUpdate;
    /// <summary>Raised before the Studio system updates.</summary>
    public event Action<FmodStudioSystem>? PreUpdate
    {
        add { _preUpdate += value; EnsureNativeCallback(); }
        remove { _preUpdate -= value; CheckAndUnregisterNativeCallback(); }
    }

    private Action<FmodStudioSystem>? _postUpdate;
    /// <summary>Raised after the Studio system updates.</summary>
    public event Action<FmodStudioSystem>? PostUpdate
    {
        add { _postUpdate += value; EnsureNativeCallback(); }
        remove { _postUpdate -= value; CheckAndUnregisterNativeCallback(); }
    }

    private Action<FmodStudioSystem>? _bankUnload;
    /// <summary>Raised when a bank has completed unloading.</summary>
    public event Action<FmodStudioSystem>? BankUnload
    {
        add { _bankUnload += value; EnsureNativeCallback(); }
        remove { _bankUnload -= value; CheckAndUnregisterNativeCallback(); }
    }

    private Action<FmodStudioSystem>? _liveUpdateConnected;
    /// <summary>Raised after a live update connection has been established with the FMOD Studio authoring tool.</summary>
    public event Action<FmodStudioSystem>? LiveUpdateConnected
    {
        add { _liveUpdateConnected += value; EnsureNativeCallback(); }
        remove { _liveUpdateConnected -= value; CheckAndUnregisterNativeCallback(); }
    }

    private Action<FmodStudioSystem>? _liveUpdateDisconnected;
    /// <summary>Raised after a live update session with the FMOD Studio authoring tool disconnects.</summary>
    public event Action<FmodStudioSystem>? LiveUpdateDisconnected
    {
        add { _liveUpdateDisconnected += value; EnsureNativeCallback(); }
        remove { _liveUpdateDisconnected -= value; CheckAndUnregisterNativeCallback(); }
    }

    /// <summary>
    ///     Creates a new Studio System.
    /// </summary>
    /// <param name="headerVersion">FMOD header version.</param>
    /// <returns>The newly created <see cref="FmodStudioSystem" /> object.</returns>
    public static unsafe FmodStudioSystem Create(uint headerVersion = Fmod.Version)
    {
        Fmod.Studio.System handle = default;
        var result = Fmod.Studio.System.Create(&handle, headerVersion);
        FmodException.ThrowIfFailed(result);
        return new FmodStudioSystem(handle);
    }

    public static implicit operator Fmod.Studio.System(FmodStudioSystem? system)
    {
        system?.ThrowIfDisposed();
        return system?._handle ?? default;
    }

    #region Initialization

    /// <summary>
    ///     Advanced settings for the Studio system object.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This property must be set prior to Studio system initialization.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Initialize" />
    public StudioAdvancedSettings AdvancedSettings
    {
        get => GetAdvancedSettings();
        set => SetAdvancedSettings(value);
    }

    private StudioAdvancedSettings GetAdvancedSettings()
    {
        ThrowIfDisposed();
        Fmod.Studio.AdvancedSettings settings = default;
        string? encryptionKey = null;
        unsafe
        {
            settings.CbSize = sizeof(Fmod.Studio.AdvancedSettings);
            var result = _handle.GetAdvancedSettings(&settings);
            FmodException.ThrowIfFailed(result);

            if (settings.EncryptionKey != null)
            {
                encryptionKey = Encoding.UTF8.GetString(
                    MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)settings.EncryptionKey));
            }
        }

        return new StudioAdvancedSettings
        {
            CommandQueueSize = settings.CommandQueueSize,
            HandleInitialSize = settings.HandleInitialSize,
            StudioUpdatePeriod = settings.StudioUpdatePeriod,
            IdleSampleDataPoolSize = settings.IdleSampleDataPoolSize,
            StreamingScheduleDelay = settings.StreamingScheduleDelay,
            EncryptionKey = encryptionKey ?? _cachedEncryptionKey
        };
    }

    private void SetAdvancedSettings(StudioAdvancedSettings settings)
    {
        ThrowIfDisposed();
        unsafe
        {
            if (_encryptionKeyMemory != IntPtr.Zero)
            {
                NativeMemory.Free((void*)_encryptionKeyMemory);
                _encryptionKeyMemory = IntPtr.Zero;
            }

            sbyte* pKey = null;
            if (!string.IsNullOrEmpty(settings.EncryptionKey))
            {
                var byteCount = Encoding.UTF8.GetByteCount(settings.EncryptionKey);
                var pMem = (byte*)NativeMemory.Alloc((nuint)(byteCount + 1));
                _encryptionKeyMemory = (IntPtr)pMem;
                Encoding.UTF8.GetBytes(settings.EncryptionKey.AsSpan(), new Span<byte>(pMem, byteCount));
                pMem[byteCount] = 0;
                pKey = (sbyte*)pMem;
            }

            var rawSettings = new Fmod.Studio.AdvancedSettings
            {
                CbSize = sizeof(Fmod.Studio.AdvancedSettings),
                CommandQueueSize = settings.CommandQueueSize,
                HandleInitialSize = settings.HandleInitialSize,
                StudioUpdatePeriod = settings.StudioUpdatePeriod,
                IdleSampleDataPoolSize = settings.IdleSampleDataPoolSize,
                StreamingScheduleDelay = settings.StreamingScheduleDelay,
                EncryptionKey = pKey
            };

            var result = _handle.SetAdvancedSettings(&rawSettings);
            FmodException.ThrowIfFailed(result);
            _cachedEncryptionKey = settings.EncryptionKey;
        }
    }

    /// <summary>
    ///     Initializes the Studio System.
    /// </summary>
    /// <param name="maxChannels">
    ///     The maximum number of Channels, including both virtual and real, to be used in FMOD.
    /// </param>
    /// <param name="studioFlags">
    ///     Studio system initialization flags.
    /// </param>
    /// <param name="flags">
    ///     Core system initialization flags.
    /// </param>
    /// <param name="extraDriverData">
    ///     Driver specific data to be passed to the output plug-in.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The core system used by the studio system is initialized at the same time as the studio system.
    ///     </para>
    ///     <para>
    ///         The <paramref name="flags" /> and <paramref name="extraDriverData" /> parameters are passed to
    ///         <see cref="FmodSystem.Init" /> to initialize the core. The Studio system automatically sets the
    ///         <see cref="Fmod.InitFlags.Vol0BecomesVirtual" /> flag.
    ///     </para>
    /// </remarks>
    public void Initialize(int maxChannels, Fmod.Studio.InitFlags studioFlags, Fmod.InitFlags flags,
        IntPtr extraDriverData)
    {
        ThrowIfDisposed();
        unsafe
        {
            var result = _handle.Initialize(maxChannels, studioFlags, flags,
                (void*)extraDriverData);
            FmodException.ThrowIfFailed(result);
            IsInitialized = true;
        }
    }

    /// <summary>
    ///     Update the studio system.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When Studio is initialized in the default asynchronous processing mode this function submits all buffered
    ///         commands for execution on the Studio Update thread for asynchronous processing. This is a fast operation since
    ///         the commands are not processed on the calling thread. If Studio is initialized with
    ///         <see cref="Fmod.Studio.InitFlags.DeferredCallbacks" /> then any deferred callbacks fired during any
    ///         asynchronous updates since the last call to this function will be called. If an error occurred during any
    ///         asynchronous updates since the last call to this function then this function will return the error result.
    ///     </para>
    ///     <para>
    ///         When Studio is initialized with <see cref="Fmod.Studio.InitFlags.SynchronousUpdate" /> queued commands will be
    ///         processed immediately when calling this function, the scheduling and update logic for the Studio system are
    ///         executed and all callbacks are fired. This may block the calling thread for a substantial amount of time.
    ///     </para>
    /// </remarks>
    public void Update()
    {
        ThrowIfDisposed();
        var result = _handle.Update();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Block until all pending commands have been executed.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function blocks the calling thread until all pending commands have been executed and all non-blocking bank
    ///         loads have been completed.
    ///     </para>
    ///     <para>
    ///         This is equivalent to calling <see cref="Update" /> and then sleeping until the asynchronous thread has
    ///         finished executing all pending commands.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Initialize" />
    /// <seealso cref="Update" />
    /// <seealso cref="FlushSampleLoading" />
    public void FlushCommands()
    {
        ThrowIfDisposed();
        var result = _handle.FlushCommands();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Block until all sample loading and unloading has completed.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function may stall for a long time if other threads are continuing to issue calls to load and unload
    ///         sample data, e.g. by creating new event instances.
    ///     </para>
    /// </remarks>
    /// <seealso cref="FlushCommands" />
    public void FlushSampleLoading()
    {
        ThrowIfDisposed();
        var result = _handle.FlushSampleLoading();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Plugins

    /// <summary>
    ///     Registers a DSP plug-in.
    /// </summary>
    /// <param name="description">
    ///     The description of the DSP. (<see cref="Fmod.DspDescription" />)
    /// </param>
    /// <remarks>
    ///     DSP plug-ins used by an event must be registered using this function before loading the bank containing the event.
    /// </remarks>
    /// <seealso cref="UnregisterPlugin" />
    public void RegisterPlugin(IntPtr description)
    {
        ThrowIfDisposed();
        if (description == IntPtr.Zero)
            throw new ArgumentNullException(nameof(description), "Plugin description pointer cannot be null.");

        unsafe
        {
            var result = _handle.RegisterPlugin((Fmod.DspDescription*)description);
            FmodException.ThrowIfFailed(result);
        }
    }

    /// <summary>
    ///     Unregisters a DSP plug-in.
    /// </summary>
    /// <param name="name">
    ///     The name of the DSP. This must match the description passed to <see cref="RegisterPlugin" />.
    /// </param>
    /// <seealso cref="RegisterPlugin" />
    public void UnregisterPlugin(string name)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(name);
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.UnregisterPlugin(pName);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    #endregion

    #region Command Capture and Replay

    /// <summary>
    ///     Start recording Studio API commands to a file.
    /// </summary>
    /// <param name="fileName">
    ///     The name of the file to which the recorded commands are to be written.
    /// </param>
    /// <param name="flags">
    ///     Flags that control command capturing.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Commands generated by the Studio API can be captured and later replayed for debugging and profiling purposes.
    ///     </para>
    ///     <para>
    ///         Unless the <see cref="Fmod.Studio.CommandCaptureFlags.SkipInitialState" /> flag is specified, the command
    ///         capture first records the set of all banks and event instances that currently exist.
    ///     </para>
    /// </remarks>
    /// <seealso cref="StopCommandCapture" />
    /// <seealso cref="LoadCommandReplay" />
    public void StartCommandCapture(string fileName, Fmod.Studio.CommandCaptureFlags flags)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(fileName);
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.StartCommandCapture(pName, flags);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Stop recording Studio API commands.
    /// </summary>
    /// <seealso cref="StartCommandCapture" />
    /// <seealso cref="LoadCommandReplay" />
    public void StopCommandCapture()
    {
        ThrowIfDisposed();
        var result = _handle.StopCommandCapture();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Load a command replay.
    /// </summary>
    /// <param name="fileName">
    ///     The name of the file from which to load the command replay.
    /// </param>
    /// <param name="flags">
    ///     Flags that control the command replay.
    /// </param>
    /// <returns>
    ///     The loaded <see cref="StartCommandCapture" /> object.
    /// </returns>
    /// <seealso cref="StopCommandCapture" />
    /// <seealso cref="FmodCommandReplay" />
    public FmodCommandReplay LoadCommandReplay(string fileName,
        Fmod.Studio.CommandReplayFlags flags = Fmod.Studio.CommandReplayFlags.Normal)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(fileName);
        Fmod.Studio.CommandReplay replay;
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.LoadCommandReplay(pName, flags, &replay);
                FmodException.ThrowIfFailed(result);
            }
        }

        return new FmodCommandReplay(replay);
    }

    #endregion

    #region Playback and Routing

    /// <summary>
    ///     Retrieves an EventDescription of an event or snapshot with the specified file path.
    /// </summary>
    /// <param name="pathOrGuid">
    ///     The path or the ID string that identifies the event or snapshot.
    /// </param>
    /// <returns>
    ///     The event description.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This function allows you to retrieve a handle to any loaded event description.
    ///     </para>
    ///     <para>
    ///         <c>path</c> may be a path, such as <c>event:/UI/Cancel</c> or <c>snapshot:/IngamePause</c>, or an ID string,
    ///         such as <c>{2a3e48e6-94fc-4363-9468-33d2dd4d7b00}</c>.
    ///     </para>
    ///     <para>
    ///         Path lookups only succeed if the strings bank is loaded.
    ///     </para>
    /// </remarks>
    /// <seealso cref="LookupId" />
    /// <seealso cref="GetEventById" />
    public FmodEventDescription GetEvent(string pathOrGuid)
    {
        ThrowIfDisposed();
        using var nativePath = new FmodString(pathOrGuid);
        Fmod.Studio.EventDescription desc;
        unsafe
        {
            fixed (sbyte* pPath = nativePath.Span)
            {
                var result = _handle.GetEvent(pPath, &desc);
                FmodException.ThrowIfFailed(result);
            }
        }

        return new FmodEventDescription(desc);
    }

    /// <summary>
    ///     Retrieves an EventDescription.
    /// </summary>
    /// <param name="id">
    ///     The event or snapshot's GUID.
    /// </param>
    /// <returns>
    ///     The event description.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This function allows you to retrieve a handle to any loaded event description.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetEvent" />
    public FmodEventDescription GetEventById(Fmod.Guid id)
    {
        ThrowIfDisposed();
        Fmod.Studio.EventDescription desc;
        unsafe
        {
            var result = _handle.GetEventById(&id, &desc);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodEventDescription(desc);
    }

    /// <summary>
    ///     Retrieves a loaded bus.
    /// </summary>
    /// <param name="pathOrGuid">
    ///     The bus path or the ID string that identifies the bus.
    /// </param>
    /// <returns>
    ///     The bus object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This function allows you to retrieve a handle for any bus in the global mixer.
    ///     </para>
    ///     <para>
    ///         <c>path</c> may be a path, such as <c>bus:/SFX/Ambience</c>, or an ID string, such as
    ///         <c>{d9982c58-a056-4e6c-b8e3-883854b4bffb}</c>.
    ///     </para>
    ///     <para>
    ///         Path lookups only succeed if the strings bank is loaded.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetBusById" />
    public FmodBus GetBus(string pathOrGuid)
    {
        ThrowIfDisposed();
        using var nativePath = new FmodString(pathOrGuid);
        Fmod.Studio.Bus bus;
        unsafe
        {
            fixed (sbyte* pPath = nativePath.Span)
            {
                var result = _handle.GetBus(pPath, &bus);
                FmodException.ThrowIfFailed(result);
            }
        }

        return new FmodBus(bus);
    }

    /// <summary>
    ///     Retrieves a loaded bus.
    /// </summary>
    /// <param name="id">
    ///     Bus GUID.
    /// </param>
    /// <returns>
    ///     The bus object.
    /// </returns>
    /// <remarks>
    ///     This function allows you to retrieve a handle for any bus in the global mixer.
    /// </remarks>
    /// <seealso cref="GetBus" />
    public FmodBus GetBusById(Fmod.Guid id)
    {
        ThrowIfDisposed();
        Fmod.Studio.Bus bus;
        unsafe
        {
            var result = _handle.GetBusById(&id, &bus);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodBus(bus);
    }

    /// <summary>
    ///     Retrieves a loaded VCA.
    /// </summary>
    /// <param name="pathOrGuid">
    ///     The path or the ID string that identifies the VCA.
    /// </param>
    /// <returns>
    ///     The VCA object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This function allows you to retrieve a handle for any VCA in the global mixer.
    ///     </para>
    ///     <para>
    ///         <c>path</c> may be a path, such as <c>vca:/MyVCA</c>, or an ID string, such as
    ///         <c>{d9982c58-a056-4e6c-b8e3-883854b4bffb}</c>.
    ///     </para>
    ///     <para>
    ///         Path lookups only succeed if the strings bank is loaded.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetVcaById" />
    public FmodVca GetVca(string pathOrGuid)
    {
        ThrowIfDisposed();
        using var nativePath = new FmodString(pathOrGuid);
        Fmod.Studio.Vca vca;
        unsafe
        {
            fixed (sbyte* pPath = nativePath.Span)
            {
                var result = _handle.GetVca(pPath, &vca);
                FmodException.ThrowIfFailed(result);
            }
        }

        return new FmodVca(vca);
    }

    /// <summary>
    ///     Retrieves a loaded VCA.
    /// </summary>
    /// <param name="id">
    ///     VCA GUID.
    /// </param>
    /// <returns>
    ///     The VCA object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This function allows you to retrieve a handle for any VCA in the global mixer.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetVca" />
    public FmodVca GetVcaById(Fmod.Guid id)
    {
        ThrowIfDisposed();
        Fmod.Studio.Vca vca;
        unsafe
        {
            var result = _handle.GetVcaById(&id, &vca);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodVca(vca);
    }

    /// <summary>
    ///     Retrieves information for loading a sound from the audio table.
    /// </summary>
    /// <param name="key">
    ///     The key that identifies the sound.
    /// </param>
    /// <returns>
    ///     Sound information structure (<see cref="Fmod.Studio.SoundInfo" />).
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The <see cref="Fmod.Studio.SoundInfo" /> structure contains information to be passed to
    ///         <see cref="FmodSystem.CreateSound(string, Fmod.Mode)" /> (which will create a parent sound), along with a
    ///         sub-sound index to be passed to <see cref="FmodSound.GetSubsound" /> once the parent sound is loaded.
    ///     </para>
    ///     <para>
    ///         The user is expected to call <see cref="FmodSystem.CreateSound(string, Fmod.Mode)" /> with the given
    ///         information. It is up to the user to combine in any desired loading flags, such as
    ///         <see cref="Fmod.Mode.CreateStream" />, <see cref="Fmod.Mode.CreateCompressedSample" /> or
    ///         <see cref="Fmod.Mode.NonBlocking" /> with the flags in <see cref="Fmod.Studio.SoundInfo.Mode" />.
    ///     </para>
    ///     <para>
    ///         If the banks were loaded by <see cref="LoadBankMemory" />, the mode is returned as
    ///         <see cref="Fmod.Mode.OpenMemoryPoint" />. This won't work with the default
    ///         <see cref="Fmod.Mode.CreateSample" /> mode. For in-memory banks, you should add in the
    ///         <see cref="Fmod.Mode.CreateCompressedSample" /> or <see cref="Fmod.Mode.CreateStream" /> flag, or remove
    ///         <see cref="Fmod.Mode.OpenMemoryPoint" /> and add <see cref="Fmod.Mode.OpenMemory" /> to decompress the sample
    ///         into a new allocation.
    ///     </para>
    /// </remarks>
    public Fmod.Studio.SoundInfo GetSoundInfo(string key)
    {
        ThrowIfDisposed();
        using var nativeKey = new FmodString(key);
        Fmod.Studio.SoundInfo info = default;
        unsafe
        {
            fixed (sbyte* pKey = nativeKey.Span)
            {
                var result = _handle.GetSoundInfo(pKey, &info);
                FmodException.ThrowIfFailed(result);
            }
        }

        return info;
    }

    /// <summary>
    ///     Attempts to retrieve sound info from an audio table by key without throwing exceptions on missing keys.
    /// </summary>
    /// <param name="key">Audio table key.</param>
    /// <param name="info">When this method returns, contains the sound info if found; otherwise, default.</param>
    /// <returns>True if the key was found in loaded audio tables; false otherwise.</returns>
    public bool TryGetSoundInfo(string key, out Fmod.Studio.SoundInfo info)
    {
        info = default;
        if (IsDisposed || string.IsNullOrEmpty(key)) return false;

        using var nativeKey = new FmodString(key);
        unsafe
        {
            fixed (sbyte* pKey = nativeKey.Span)
            {
                var result = _handle.GetSoundInfo(pKey, (Fmod.Studio.SoundInfo*)Unsafe.AsPointer(ref info));
                return result == Fmod.Result.Ok;
            }
        }
    }

    /// <summary>
    ///     Retrieves the ID for a bank, event, snapshot, bus or VCA.
    /// </summary>
    /// <param name="path">
    ///     Path.
    /// </param>
    /// <returns>
    ///     The 128-bit GUID.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The strings bank must be loaded prior to calling this function, otherwise
    ///         <see cref="Fmod.Result.ErrEventNotFound" /> is returned.
    ///     </para>
    ///     <para>
    ///         The path can be copied to the system clipboard from FMOD Studio by using the "Copy Path" context menu command.
    ///     </para>
    /// </remarks>
    /// <seealso cref="LookUpPath" />
    public Fmod.Guid LookupId(string path)
    {
        ThrowIfDisposed();
        using var nativePath = new FmodString(path);
        Fmod.Guid id = default;
        unsafe
        {
            fixed (sbyte* pPath = nativePath.Span)
            {
                var result = _handle.LookupId(pPath, &id);
                FmodException.ThrowIfFailed(result);
            }
        }

        return id;
    }

    /// <summary>
    ///     Retrieves the path for a bank, event, snapshot, bus or VCA.
    /// </summary>
    /// <param name="id">
    ///     The GUID.
    /// </param>
    /// <returns>
    ///     The path corresponding to the given ID.
    /// </returns>
    /// <remarks>
    ///     The strings bank must be loaded prior to calling this function, otherwise
    ///     <see cref="Fmod.Result.ErrEventNotFound" /> is returned.
    /// </remarks>
    /// <seealso cref="LookupId" />
    public string LookupPath(Fmod.Guid id) => LookUpPath(id);

    /// <inheritdoc cref="LookupPath" />
    public string LookUpPath(Fmod.Guid id)
    {
        ThrowIfDisposed();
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
                    result = _handle.LookupPath(&id, pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    pool.Return(buffer);
                    buffer = pool.Rent(retrieved);
                    fixed (sbyte* pBuf = buffer)
                    {
                        result = _handle.LookupPath(&id, pBuf, buffer.Length, &retrieved);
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

    #region Banks

    /// <summary>
    ///     Retrieves the number of currently-loaded banks.
    /// </summary>
    /// <returns>
    ///     Number of loaded banks.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="GetBankList" /> to enumerate the loaded banks.
    /// </remarks>
    public int BankCount => GetBankCount();

    private int GetBankCount()
    {
        ThrowIfDisposed();
        var count = 0;
        unsafe
        {
            var result = _handle.GetBankCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Loads the metadata of a bank. This does not load the bank's sample data.
    /// </summary>
    /// <param name="fileName">
    ///     Name of the file on disk.
    /// </param>
    /// <param name="flags">
    ///     Flags to control bank loading.
    /// </param>
    /// <returns>
    ///     The loaded <see cref="FmodBank" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Sample data must be loaded separately see Sample Data Loading for details.
    ///     </para>
    ///     <para>
    ///         By default, this function blocks until the file load finishes and returns the <see cref="Fmod" /> to
    ///         indicate the result. If the load fails, then result contains NULL.
    ///     </para>
    ///     <para>
    ///         Using the <see cref="Fmod.Studio.LoadBankFlags.NonBlocking" /> flag causes the bank to be loaded
    ///         asynchronously. In that case, this function returns immediately and the result contains a valid
    ///         bank handle. Load errors for asynchronous banks can be detected by checking <see cref="FmodBank.LoadingState" />.
    ///         Failed asynchronous banks should be released by calling <see cref="FmodBank.Dispose" />.
    ///     </para>
    ///     <para>
    ///         If a bank is split, separating out sample data, metadata, and optionally streams into separate .bank files, all
    ///         parts of the bank must be loaded before any APIs that use the data are called. We recommend you load each part
    ///         one after another (the order is not important), then proceed with dependent API calls such as
    ///         <see cref="FmodBank" /> or <see cref="LoadBankCustom" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="LoadBankMemory" />
    /// <seealso cref="FmodBank" />
    public FmodBank LoadBankFile(string fileName, Fmod.Studio.LoadBankFlags flags)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(fileName);
        Fmod.Studio.Bank bankHandle = default;
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.LoadBankFile(pName, flags, &bankHandle);
                FmodException.ThrowIfFailed(result);
            }
        }

        return new FmodBank(bankHandle);
    }

    /// <summary>
    ///     Loads the metadata of a bank from memory. Does not load the bank's sample data.
    /// </summary>
    /// <param name="buffer">
    ///     The memory buffer.
    /// </param>
    /// <param name="mode">
    ///     The loading mode to use.
    /// </param>
    /// <param name="flags">
    ///     Flags to control bank loading.
    /// </param>
    /// <returns>
    ///     The loaded <see cref="FmodBank" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Sample data must be loaded separately. See the Sample Data Loading section of the Studio API Guide chapter for
    ///         details.
    ///     </para>
    ///     <para>
    ///         When <paramref name="mode" /> is <see cref="Fmod.Studio.LoadMemoryMode.Memory" />, the FMOD Engine allocates an
    ///         internal buffer and copies the data from the passed-in buffer before using it. When used in this mode, there
    ///         are no alignment restrictions on <paramref name="buffer" />, and the memory pointed to by
    ///         <paramref name="buffer" /> may be cleaned up at any time after this function returns.
    ///     </para>
    ///     <para>
    ///         When <paramref name="mode" /> is <see cref="Fmod.Studio.LoadMemoryMode.MemoryPoint" />, the FMOD Engine uses
    ///         the passed memory buffer directly. When using this mode, the buffer must be aligned to
    ///         <see cref="Fmod.Studio.LoadMemoryAlignment" /> bytes and the memory must persist until the bank is fully unloaded,
    ///         which may not happen until some time after calling <see cref="FmodBank.Dispose" />. You can ensure the memory is not
    ///         being freed prematurely by only freeing it after receiving the
    ///         <see cref="Fmod.Studio.SystemCallbackType" /> callback.
    ///     </para>
    ///     <para>
    ///         By default, this function blocks until the load finishes. If the load fails, an exception is thrown.
    ///     </para>
    ///     <para>
    ///         Using the <see cref="Fmod.Studio.LoadBankFlags.NonBlocking" /> flag causes the bank to be loaded
    ///         asynchronously. In that case, this function returns immediately and the result contains a
    ///         valid bank handle. Load errors for asynchronous banks can be detected by calling
    ///         <see cref="FmodBank.LoadingState" />. Failed asynchronous banks should be released by calling
    ///         <see cref="FmodBank.Dispose" />.
    ///     </para>
    ///     <para>
    ///         This function is not compatible with <see cref="StudioAdvancedSettings" />, using them together
    ///         will cause an error to be returned.
    ///     </para>
    ///     <para>
    ///         If a bank is split, separating out sample data, metadata, and optionally streams into separate .bank files, all
    ///         parts of the bank must be loaded before any APIs that use the data are called. We recommend you load each part
    ///         one after another (the order is not important), then proceed with dependent API calls such as
    ///         <see cref="FmodBank" /> or <see cref="LoadBankFile" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="LoadBankCustom" />
    /// <seealso cref="SetCallback" />
    /// <seealso cref="StudioSystemCallback" />
    public FmodBank LoadBankMemory(byte[] buffer, Fmod.Studio.LoadMemoryMode mode, Fmod.Studio.LoadBankFlags flags)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(buffer);
        Fmod.Studio.Bank bankHandle = default;
        unsafe
        {
            fixed (byte* pBuf = buffer)
            {
                var result = _handle.LoadBankMemory((sbyte*)pBuf, buffer.Length, mode, flags, &bankHandle);
                FmodException.ThrowIfFailed(result);
            }
        }

        // todo: It is unclear whether this handle can be null or not, I should figure that out probably
        return new FmodBank(bankHandle);
    }

    /// <summary>
    ///     Loads the metadata of a bank using custom read callbacks.
    /// </summary>
    /// <param name="info">
    ///     Information for loading the bank.
    /// </param>
    /// <param name="flags">
    ///     Flags to control bank loading.
    /// </param>
    /// <returns>
    ///     The loaded <see cref="FmodBank" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Sample data must be loaded separately. See the Sample Data Loading section of the Studio API Guide chapter for
    ///         details.
    ///     </para>
    ///     <para>
    ///         By default, this function blocks until the load finishes. If the load fails, an exception is thrown.
    ///     </para>
    ///     <para>
    ///         Using the <see cref="Fmod.Studio.LoadBankFlags.NonBlocking" /> flag causes the bank to be loaded
    ///         asynchronously. In that case, this function returns immediately and the result contains a
    ///         valid bank handle. Load errors for asynchronous banks can be detected by calling
    ///         <see cref="FmodBank.LoadingState" />. Failed asynchronous banks should be released by calling
    ///         <see cref="FmodBank.Dispose" />.
    ///     </para>
    ///     <para>
    ///         If <c>info.userdata</c> is set but <c>info.UserDataLength</c> is zero, <c>info.UserData</c> must remain valid
    ///         until the bank is unloaded and each call to <c>info.OpenCallback</c> is matched by a call to
    ///         <c>info.CloseCallback</c>. This requirement allows playback of shared streaming assets to continue after a bank
    ///         is unloaded.
    ///     </para>
    ///     <para>
    ///         If a bank is split, separating out sample data and optionally streams from the metadata bank, all parts must be
    ///         loaded before any APIs that use the data are called. We recommend you load each part one after another (the
    ///         order in which they are loaded is not important), then proceed with dependent API calls such as
    ///         <see cref="FmodBank" /> or <see cref="LoadBankFile" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="LoadBankMemory" />
    /// <seealso cref="FmodBank" />
    public FmodBank LoadBankCustom(ref Fmod.Studio.BankInfo info, Fmod.Studio.LoadBankFlags flags)
    {
        ThrowIfDisposed();
        Fmod.Studio.Bank bankHandle = default;
        unsafe
        {
            fixed (Fmod.Studio.BankInfo* pInfo = &info)
            {
                var result = _handle.LoadBankCustom(pInfo, flags, &bankHandle);
                FmodException.ThrowIfFailed(result);
            }
        }

        return new FmodBank(bankHandle);
    }

    /// <summary>
    ///     Retrieves a loaded bank with the specified file path.
    /// </summary>
    /// <param name="pathOrGuid">
    ///     The bank path or the ID string that identifies the bank.
    /// </param>
    /// <returns>
    ///     The bank object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <paramref name="pathOrGuid" /> may be a path, such as <c>bank:/Weapons</c> or an ID string such as
    ///         <c>{793cddb6-7fa1-4e06-b805-4c74c0fd625b}</c>.
    ///     </para>
    ///     <para>
    ///         Note that path lookups will only succeed if the strings bank has been loaded.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetBankById" />
    public FmodBank GetBank(string pathOrGuid)
    {
        ThrowIfDisposed();
        using var nativePath = new FmodString(pathOrGuid);
        Fmod.Studio.Bank bank;
        unsafe
        {
            fixed (sbyte* pPath = nativePath.Span)
            {
                var result = _handle.GetBank(pPath, &bank);
                FmodException.ThrowIfFailed(result);
            }
        }

        return new FmodBank(bank);
    }

    /// <summary>
    ///     Retrieves a loaded bank with the specified ID.
    /// </summary>
    /// <param name="id">
    ///     Bank GUID.
    /// </param>
    /// <returns>
    ///     The bank object.
    /// </returns>
    /// <seealso cref="LookupId" />
    /// <seealso cref="GetBank" />
    public FmodBank GetBankById(Fmod.Guid id)
    {
        ThrowIfDisposed();
        Fmod.Studio.Bank bank;
        unsafe
        {
            var result = _handle.GetBankById(&id, &bank);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodBank(bank);
    }

    /// <summary>
    ///     Retrieves a list of the currently-loaded banks.
    /// </summary>
    /// <returns>
    ///     Array of loaded <see cref="BankCount" /> objects.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         May be used in conjunction with <see cref="FmodBank" /> to enumerate the loaded banks.
    ///     </para>
    /// </remarks>
    public FmodBank[] GetBankList()
    {
        ThrowIfDisposed();
        var count = BankCount;
        if (count <= 0) return [];

        var rawArray = new Fmod.Studio.Bank[count];
        int actualCount;
        unsafe
        {
            fixed (Fmod.Studio.Bank* pArray = rawArray)
            {
                var result = _handle.GetBankList(pArray, count, &actualCount);
                FmodException.ThrowIfFailed(result);
            }
        }

        var banks = new FmodBank[actualCount];
        for (var i = 0; i < actualCount; i++)
            banks[i] = new FmodBank(rawArray[i], false);

        return banks;
    }

    /// <summary>
    ///     Unloads all currently loaded banks.
    /// </summary>
    /// <seealso cref="LoadBankFile" />
    /// <seealso cref="LoadBankMemory" />
    /// <seealso cref="LoadBankCustom" />
    public void UnloadAll()
    {
        ThrowIfDisposed();
        var result = _handle.UnloadAll();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Global Parameters

    /// <summary>
    ///     Retrieves the number of global parameters.
    /// </summary>
    /// <returns>
    ///     Number of global parameter descriptions.
    /// </returns>
    /// <seealso cref="GetParameterDescriptionList" />
    public int ParameterDescriptionCount => GetParameterDescriptionCount();

    public float this[string name]
    {
        get => GetParameterByName(name).Value;
        set => SetParameterByName(name, value);
    }

    private int GetParameterDescriptionCount()
    {
        ThrowIfDisposed();
        var count = 0;
        unsafe
        {
            var result = _handle.GetParameterDescriptionCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Retrieves a global parameter by name, including the path if needed.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive).
    /// </param>
    /// <returns>
    ///     Parameter description structure (<see cref="Fmod.Studio.ParameterDescription" />).
    /// </returns>
    /// <remarks>
    ///     <paramref name="name" /> can be the short name (such as 'Wind') or the full path (such as
    ///     'parameter:/Ambience/Wind'). Path lookups only succeed if the strings bank is loaded.
    /// </remarks>
    public Fmod.Studio.ParameterDescription GetParameterDescriptionByName(string name)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(name);
        Fmod.Studio.ParameterDescription description = default;
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.GetParameterDescriptionByName(pName, &description);
                FmodException.ThrowIfFailed(result);
            }
        }

        return description;
    }

    /// <summary>
    ///     Retrieves a global parameter by ID.
    /// </summary>
    /// <param name="id">
    ///     Parameter ID.
    /// </param>
    /// <returns>
    ///     Parameter description structure (<see cref="Fmod.Studio.ParameterDescription" />).
    /// </returns>
    public Fmod.Studio.ParameterDescription GetParameterDescriptionById(Fmod.Studio.ParameterId id)
    {
        ThrowIfDisposed();
        Fmod.Studio.ParameterDescription description = default;
        unsafe
        {
            var result = _handle.GetParameterDescriptionById(id, &description);
            FmodException.ThrowIfFailed(result);
        }

        return description;
    }

    /// <summary>
    ///     Retrieves a list of global parameters.
    /// </summary>
    /// <returns>
    ///     Array of global <see cref="Fmod.Studio.ParameterDescription" /> structures.
    /// </returns>
    /// <seealso cref="ParameterDescriptionCount" />
    public Fmod.Studio.ParameterDescription[] GetParameterDescriptionList()
    {
        ThrowIfDisposed();
        var count = ParameterDescriptionCount;
        if (count <= 0) return [];

        var list = new Fmod.Studio.ParameterDescription[count];
        var actualCount = 0;
        unsafe
        {
            fixed (Fmod.Studio.ParameterDescription* pList = list)
            {
                var result = _handle.GetParameterDescriptionList(pList, count, &actualCount);
                FmodException.ThrowIfFailed(result);
            }
        }

        return list;
    }

    /// <summary>
    ///     Retrieves a global parameter label by name, including the path if needed.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive).
    /// </param>
    /// <param name="labelIndex">
    ///     Label index to retrieve. Range: [0, FMOD_STUDIO_PARAMETER_DESCRIPTION::maximum].
    /// </param>
    /// <returns>
    ///     Parameter label name.
    /// </returns>
    /// <remarks>
    ///     <paramref name="name" /> can be the short name (such as 'Wind') or the full path (such as
    ///     'parameter:/Ambience/Wind'). Path lookups only succeed if the strings bank is loaded.
    /// </remarks>
    public string GetParameterLabelByName(string name, int labelIndex)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(name);
        var retrieved = 0;
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(64);
        try
        {
            unsafe
            {
                Fmod.Result result;
                fixed (sbyte* pName = nativeName.Span)
                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetParameterLabelByName(pName, labelIndex, pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    pool.Return(buffer);
                    buffer = pool.Rent(retrieved);
                    fixed (sbyte* pName = nativeName.Span)
                    fixed (sbyte* pBuf = buffer)
                    {
                        result = _handle.GetParameterLabelByName(pName, labelIndex, pBuf, buffer.Length, &retrieved);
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

    /// <summary>
    ///     Retrieves a global parameter label by ID.
    /// </summary>
    /// <param name="id">
    ///     Parameter ID.
    /// </param>
    /// <param name="labelIndex">
    ///     Label index to retrieve. Range: [0, FMOD_STUDIO_PARAMETER_DESCRIPTION::maximum].
    /// </param>
    /// <returns>
    ///     Parameter label name.
    /// </returns>
    public string GetParameterLabelById(Fmod.Studio.ParameterId id, int labelIndex)
    {
        ThrowIfDisposed();
        var retrieved = 0;
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(64);
        try
        {
            unsafe
            {
                Fmod.Result result;
                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetParameterLabelById(id, labelIndex, pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    pool.Return(buffer);
                    buffer = pool.Rent(retrieved);
                    fixed (sbyte* pBuf = buffer)
                    {
                        result = _handle.GetParameterLabelById(id, labelIndex, pBuf, buffer.Length, &retrieved);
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

    /// <summary>
    ///     Retrieves a global parameter value by name, including the path if needed.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive).
    /// </param>
    /// <returns>
    ///     A tuple containing the parameter value as set from the public API, and the final combined parameter value.
    /// </returns>
    /// <remarks>
    ///     <c>FinalValue</c> is the final value of the parameter after applying adjustments due to automation, modulation,
    ///     seek speed, and parameter velocity to <c>value</c>. This is calculated asynchronously when the Studio system
    ///     updates.
    /// </remarks>
    /// <seealso cref="SetParameterByName" />
    public (float Value, float FinalValue) GetParameterByName(string name)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(name);
        float value = 0f, finalValue = 0f;
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.GetParameterByName(pName, &value, &finalValue);
                FmodException.ThrowIfFailed(result);
            }
        }

        return (value, finalValue);
    }

    /// <summary>
    ///     Sets a global parameter value by name, including the path if needed.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive).
    /// </param>
    /// <param name="value">
    ///     Value for given name.
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately. Units: Boolean
    /// </param>
    /// <seealso cref="SetParameterById" />
    /// <seealso cref="SetParametersByIds" />
    /// <seealso cref="GetParameterById" />
    /// <seealso cref="GetParameterByName" />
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
    ///     Sets a global parameter value by name, including the path if needed, looking up the value label.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive).
    /// </param>
    /// <param name="label">
    ///     Labeled value for given name.
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         If the specified label is not found, <see cref="Fmod.Result.ErrEventNotFound" /> is returned. This lookup is
    ///         case-sensitive.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterById" />
    /// <seealso cref="SetParametersByIds" />
    /// <seealso cref="GetParameterById" />
    /// <seealso cref="GetParameterByName" />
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
    ///     Retrieves a global parameter value by unique identifier.
    /// </summary>
    /// <param name="id">
    ///     Parameter identifier.
    /// </param>
    /// <returns>
    ///     A tuple containing the parameter value as set from the public API, and the final combined parameter value.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <c>finalvalue</c> is the final value of the parameter after applying adjustments due to automation, modulation,
    ///         seek speed, and parameter velocity to <c>value</c>. This is calculated asynchronously when the Studio system
    ///         updates.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterById" />
    public (float Value, float FinalValue) GetParameterById(Fmod.Studio.ParameterId id)
    {
        ThrowIfDisposed();
        float value = 0f, finalValue = 0f;
        unsafe
        {
            var result = _handle.GetParameterById(id, &value, &finalValue);
            FmodException.ThrowIfFailed(result);
        }

        return (value, finalValue);
    }

    /// <summary>
    ///     Sets a global parameter value by unique identifier.
    /// </summary>
    /// <param name="id">
    ///     Parameter identifier.
    /// </param>
    /// <param name="value">
    ///     Value for given identifier.
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately.
    /// </param>
    /// <seealso cref="SetParameterByName" />
    /// <seealso cref="SetParametersByIds" />
    /// <seealso cref="GetParameterById" />
    /// <seealso cref="GetParameterByName" />
    public void SetParameterById(Fmod.Studio.ParameterId id, float value, bool ignoreSeekSpeed = false)
    {
        ThrowIfDisposed();
        var result = _handle.SetParameterById(id, value, ignoreSeekSpeed);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Sets a global parameter value by unique identifier, looking up the value label.
    /// </summary>
    /// <param name="id">
    ///     Parameter identifier.
    /// </param>
    /// <param name="label">
    ///     Labeled value for given identifier.
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately.
    /// </param>
    /// <remarks>
    ///     If the specified label is not found, <see cref="Fmod.Result.ErrEventNotFound" /> is returned. This lookup is
    ///     case-sensitive.
    /// </remarks>
    /// <seealso cref="SetParameterByName" />
    /// <seealso cref="SetParametersByIds" />
    /// <seealso cref="GetParameterById" />
    /// <seealso cref="GetParameterByName" />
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
    ///     Sets multiple global parameter values by unique identifier.
    /// </summary>
    /// <param name="ids">
    ///     Array of parameter identifiers.
    /// </param>
    /// <param name="values">
    ///     Array of values for each given identifier.
    /// </param>
    /// <param name="ignoreSeekSpeed">
    ///     Specifies whether to ignore the parameter's seek speed and set the value immediately. Units: Boolean
    /// </param>
    /// <remarks>
    ///     <para>
    ///         If any ID is set to all zeroes then the corresponding value will be ignored.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetParameterById" />
    /// <seealso cref="SetParameterByName" />
    /// <seealso cref="GetParameterById" />
    /// <seealso cref="GetParameterByName" />
    public void SetParametersByIds(ReadOnlySpan<Fmod.Studio.ParameterId> ids, ReadOnlySpan<float> values,
        bool ignoreSeekSpeed = false)
    {
        ThrowIfDisposed();
        if (ids.Length != values.Length)
            throw new ArgumentException("Arrays must have the same length.");

        unsafe
        {
            fixed (Fmod.Studio.ParameterId* pIds = ids)
            fixed (float* pValues = values)
            {
                var result = _handle.SetParametersByIds(pIds, pValues, ids.Length, ignoreSeekSpeed);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    #endregion

    #region 3D Listeners

    /// <summary>
    ///     Sets the number of listeners in the 3D sound scene.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         If the number of listeners is set to more than 1 then FMOD uses a 'closest sound to the listener' method to
    ///         determine what should be heard.
    ///     </para>
    ///     <para>
    ///         See the Studio API 3D Events chapter for more information.
    ///     </para>
    /// </remarks>
    /// <seealso cref="NumListeners" />
    /// <seealso cref="SetListenerAttributes" />
    /// <seealso cref="SetListenerWeight" />
    public int NumListeners { get => GetNumListeners(); set => SetNumListeners(value); }

    private int GetNumListeners()
    {
        ThrowIfDisposed();
        var numListeners = 0;
        unsafe
        {
            var result = _handle.GetNumListeners(&numListeners);
            FmodException.ThrowIfFailed(result);
        }

        return numListeners;
    }

    private void SetNumListeners(int numListeners)
    {
        ThrowIfDisposed();
        var result = _handle.SetNumListeners(numListeners);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Sets the 3D attributes of the listener.
    /// </summary>
    /// <param name="listener">
    ///     Index of listener to set 3D attributes on. Listeners are indexed from 0, to FMOD_MAX_LISTENERS - 1, in a
    ///     multi-listener environment.
    /// </param>
    /// <param name="attributes">
    ///     3D attributes.
    /// </param>
    /// <param name="attenuationPosition">
    ///     Position used for calculating attenuation.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Passing NULL for <paramref name="attenuationPosition" /> will result in the listener only using the position in
    ///         <paramref name="attributes" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetListenerAttributes" />
    public void SetListenerAttributes(int listener, ref Fmod._3DAttributes attributes,
        Fmod.Vector? attenuationPosition = null)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (Fmod._3DAttributes* pAttr = &attributes)
            {
                if (attenuationPosition.HasValue)
                {
                    var attPos = attenuationPosition.Value;
                    var result = _handle.SetListenerAttributes(listener, pAttr, &attPos);
                    FmodException.ThrowIfFailed(result);
                }
                else
                {
                    var result = _handle.SetListenerAttributes(listener, pAttr, null);
                    FmodException.ThrowIfFailed(result);
                }
            }
        }
    }

    /// <summary>
    ///     Retrieves listener 3D attributes.
    /// </summary>
    /// <param name="listener">
    ///     Index of listener to get 3D attributes for. Listeners are indexed from 0, to FMOD_MAX_LISTENERS - 1, in a
    ///     multi-listener environment.
    /// </param>
    /// <returns>
    ///     A tuple containing 3D attributes and attenuation position.
    /// </returns>
    /// <seealso cref="NumListeners" />
    /// <seealso cref="SetListenerAttributes" />
    public (Fmod._3DAttributes Attributes, Fmod.Vector AttenuationPosition) GetListenerAttributes(int listener)
    {
        ThrowIfDisposed();
        Fmod._3DAttributes attr = default;
        Fmod.Vector attPos = default;
        unsafe
        {
            var result = _handle.GetListenerAttributes(listener, &attr, &attPos);
            FmodException.ThrowIfFailed(result);
        }

        return (attr, attPos);
    }

    /// <summary>
    ///     Sets the listener weighting.
    /// </summary>
    /// <param name="listener">
    ///     Listener index.
    /// </param>
    /// <param name="weight">
    ///     Weighting value. Range: [0, 1]; Default: 1
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Listener weighting is a factor which determines how much the listener influences the mix. It is taken into
    ///         account for 3D panning, doppler, and the automatic distance event parameter. A listener with a weight of 0 has
    ///         no effect on the mix.
    ///     </para>
    ///     <para>
    ///         Listener weighting can be used to fade in and out multiple listeners. For example to do a crossfade, an
    ///         additional listener can be created with a weighting of 0 that ramps up to 1 while the old listener weight is
    ///         ramped down to 0. After the crossfade is finished the number of listeners can be reduced to 1 again.
    ///     </para>
    ///     <para>
    ///         The sum of all the listener weights should add up to at least 1. It is a user error to set all listener weights
    ///         to 0.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetListenerWeight" />
    /// <seealso cref="NumListeners" />
    public void SetListenerWeight(int listener, float weight)
    {
        ThrowIfDisposed();
        var result = _handle.SetListenerWeight(listener, weight);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves listener weighting.
    /// </summary>
    /// <param name="listener">
    ///     Listener index.
    /// </param>
    /// <returns>
    ///     Weight for the listener.
    /// </returns>
    /// <seealso cref="SetListenerWeight" />
    /// <seealso cref="NumListeners" />
    /// <seealso cref="GetListenerAttributes" />
    public float GetListenerWeight(int listener)
    {
        ThrowIfDisposed();
        float weight = 0;
        unsafe
        {
            var result = _handle.GetListenerWeight(listener, &weight);
            FmodException.ThrowIfFailed(result);
        }

        return weight;
    }

    #endregion

    #region Profiling

    /// <summary>
    ///     Retrieves the amount of CPU used for different parts of the FMOD Engine.
    /// </summary>
    /// <returns>
    ///     A tuple containing Studio CPU usage and Core CPU usage.
    /// </returns>
    /// <remarks>
    ///     For readability, the percentage values are smoothed to provide a more stable output.
    /// </remarks>
    public (Fmod.Studio.CpuUsage Usage, Fmod.CpuUsage UsageCore) CpuUsage => GetCpuUsage();

    /// <summary>
    ///     Retrieves memory usage statistics.
    /// </summary>
    /// <returns>
    ///     Memory usage statistics (<see cref="Fmod.Studio.MemoryUsage" />).
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The memory usage <c>sampleData</c> value for the system is the total size of non-streaming sample data
    ///         currently loaded.
    ///     </para>
    ///     <para>
    ///         Memory usage statistics are only available in logging builds, in release builds <c>MemoryUsage</c> will contain
    ///         zero for all values after calling this function.
    ///     </para>
    /// </remarks>
    public Fmod.Studio.MemoryUsage MemoryUsage => GetMemoryUsage();

    /// <summary>
    ///     Retrieves buffer usage information.
    /// </summary>
    /// <returns>
    ///     Buffer usage structure (<see cref="Fmod.Studio.BufferUsage" />).
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Stall count and time values are cumulative. They can be reset by calling <see cref="ResetBufferUsage" />.
    ///     </para>
    ///     <para>
    ///         Stalls due to the studio command queue overflowing can be avoided by setting a larger command queue size with
    ///         <see cref="AdvancedSettings" />.
    ///     </para>
    /// </remarks>
    public Fmod.Studio.BufferUsage BufferUsage => GetBufferUsage();

    private (Fmod.Studio.CpuUsage Usage, Fmod.CpuUsage UsageCore) GetCpuUsage()
    {
        ThrowIfDisposed();
        Fmod.Studio.CpuUsage usage = default;
        Fmod.CpuUsage usageCore = default;
        unsafe
        {
            var result = _handle.GetCpuUsage(&usage, &usageCore);
            FmodException.ThrowIfFailed(result);
        }

        return (usage, usageCore);
    }

    private Fmod.Studio.MemoryUsage GetMemoryUsage()
    {
        ThrowIfDisposed();
        Fmod.Studio.MemoryUsage memoryUsage = default;
        unsafe
        {
            var result = _handle.GetMemoryUsage(&memoryUsage);
            FmodException.ThrowIfFailed(result);
        }

        return memoryUsage;
    }

    private Fmod.Studio.BufferUsage GetBufferUsage()
    {
        ThrowIfDisposed();
        Fmod.Studio.BufferUsage usage = default;
        unsafe
        {
            var result = _handle.GetBufferUsage(&usage);
            FmodException.ThrowIfFailed(result);
        }

        return usage;
    }

    /// <summary>
    ///     Resets memory buffer usage statistics.
    /// </summary>
    /// <remarks>
    ///     This function resets the buffer usage data tracked by the Studio system.
    /// </remarks>
    /// <seealso cref="Fmod.Studio.BufferUsage" />
    /// <seealso cref="BufferUsage" />
    public void ResetBufferUsage()
    {
        ThrowIfDisposed();
        var result = _handle.ResetBufferUsage();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Callbacks

    /// <summary>
    ///     Sets the user data.
    /// </summary>
    /// <remarks>
    ///     This function allows arbitrary user data to be attached to this object, which wll be passed through the
    ///     <c>userdata</c> parameter in any <see cref="StudioSystemCallback" />s. See the User Data section of the glossary
    ///     for an example of how to get and set user data.
    /// </remarks>
    /// <seealso cref="UserData" />
    /// <seealso cref="SetCallback(StudioSystemCallback, Fmod.Studio.SystemCallbackType)" />
    public IntPtr UserData { get => GetUserData(); set => SetUserData(value); }

    private unsafe IntPtr GetUserData()
    {
        ThrowIfDisposed();
        void* userData = null;
        var result = _handle.GetUserData(&userData);
        FmodException.ThrowIfFailed(result);
        return userData != null ? (IntPtr)userData : IntPtr.Zero;
    }

    private unsafe void SetUserData(IntPtr userData)
    {
        ThrowIfDisposed();
        var result = _handle.SetUserData((void*)userData);
        FmodException.ThrowIfFailed(result);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fmod.Result NativeSystemCallback(Fmod.Studio.System systemHandle,
        Fmod.Studio.SystemCallbackType type, void* commandData, void* userData)
    {
        try
        {
            if (!_systemRegistry.TryGetValue((IntPtr)systemHandle.Handle, out var system)) return Fmod.Result.Ok;
            system.DispatchSystemCallback(type);
            return system._managedSystemCallback?.Invoke(system, type, (IntPtr)commandData, (IntPtr)userData) ??
                   Fmod.Result.Ok;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    private void DispatchSystemCallback(Fmod.Studio.SystemCallbackType type)
    {
        switch (type)
        {
            case Fmod.Studio.SystemCallbackType.PreUpdate:
                _preUpdate?.Invoke(this);
                break;
            case Fmod.Studio.SystemCallbackType.PostUpdate:
                _postUpdate?.Invoke(this);
                break;
            case Fmod.Studio.SystemCallbackType.BankUnload:
                _bankUnload?.Invoke(this);
                break;
            case Fmod.Studio.SystemCallbackType.LiveUpdateConnected:
                _liveUpdateConnected?.Invoke(this);
                break;
            case Fmod.Studio.SystemCallbackType.LiveUpdateDisconnected:
                _liveUpdateDisconnected?.Invoke(this);
                break;
        }
    }

    /// <summary>
    ///     Sets a callback for the Studio System.
    /// </summary>
    /// <param name="callback">
    ///     System callback function.
    /// </param>
    /// <param name="callbackMask">
    ///     A bitfield specifying which callback types are required. Defaults to
    ///     <see cref="Fmod.Studio.SystemCallbackType.All" />.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The system callback function is called for a variety of reasons, use the <paramref name="callbackMask" /> to
    ///         choose which callbacks you are interested in.
    ///     </para>
    ///     <para>
    ///         Callbacks are called from the Studio Update Thread in default / async mode and the main (calling) thread in
    ///         synchronous mode. See the <see cref="Fmod.Studio.SystemCallbackType" /> for details.
    ///     </para>
    /// </remarks>
    /// <seealso cref="UserData" />
    public void SetCallback(StudioSystemCallback? callback,
        Fmod.Studio.SystemCallbackType callbackMask = Fmod.Studio.SystemCallbackType.All)
    {
        ThrowIfDisposed();
        _managedSystemCallback = callback;
        unsafe
        {
            if (callback == null)
            {
                CheckAndUnregisterNativeCallback();
            }
            else
            {
                if (_handle.Handle != null) _systemRegistry[(IntPtr)_handle.Handle] = this;
                var result = _handle.SetCallback(&NativeSystemCallback, callbackMask);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    #endregion

    #region General

    /// <summary>
    ///     Retrieves the Core System.
    /// </summary>
    /// <returns>
    ///     The low-level <see cref="FmodSystem" /> object.
    /// </returns>
    /// <remarks>
    ///     The Core System object can be retrieved before initializing the Studio System object to call additional core
    ///     configuration functions.
    /// </remarks>
    public FmodSystem CoreSystem => GetCoreSystem();

    /// <summary>
    ///     Checks that the System reference is valid and has been initialized.
    /// </summary>
    /// <returns>
    ///     True if this Studio System reference is valid, false otherwise.
    /// </returns>
    public bool IsValid
    {
        get
        {
            unsafe
            {
                return _handle.Handle != null && _handle.IsValid();
            }
        }
    }

    private unsafe FmodSystem GetCoreSystem()
    {
        ThrowIfDisposed();
        Fmod.System coreSys = default;
        var result = _handle.GetCoreSystem(&coreSys);
        FmodException.ThrowIfFailed(result);
        return new FmodSystem(coreSys);
    }

    /// <summary>
    ///     Shut down and free the Studio System object.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function will free the memory used by the Studio System object and everything created under it.
    ///     </para>
    ///     <para>
    ///         <see cref="Create" /> and <see cref="Dispose" /> are not thread-safe. Calling either of these functions
    ///         concurrently with any Studio API function (including these two functions) may cause undefined behavior.
    ///         External synchronization must be used if calls to <see cref="Create" /> or <see cref="Dispose" /> could overlap
    ///         other Studio API calls. All other Studio API functions are thread safe and may be called freely from any thread
    ///         unless otherwise documented.
    ///     </para>
    ///     <para>
    ///         All handles or pointers to objects associated with a Studio System object become invalid when the Studio System
    ///         object is released. The Studio API attempts to protect against stale handles and pointers being used with a
    ///         different Studio System object but this protection cannot be guaranteed and attempting to use stale handles or
    ///         pointers may cause undefined behavior.
    ///     </para>
    /// </remarks>
    protected override unsafe void ReleaseNative()
    {
        if (_encryptionKeyMemory != IntPtr.Zero)
        {
            NativeMemory.Free((void*)_encryptionKeyMemory);
            _encryptionKeyMemory = IntPtr.Zero;
        }
        _cachedEncryptionKey = null;
        IsInitialized = false;

        if (_handle.Handle == null) return;
        _ = _handle.SetCallback(null, Fmod.Studio.SystemCallbackType.All);
        _systemRegistry.TryRemove((IntPtr)_handle.Handle, out _);
        var result = _handle.Release();
        FmodException.ThrowIfFailed(result);
        _handle = default;
    }

    #endregion
}
