using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     A manager class that owns the FMOD Studio System lifetime, intended to be autoloaded.
///     Coordinates subsystem managers for Banks, Buses, Parameters, Listeners, Playback, and Diagnostics.
/// </summary>
[Tool]
[GlobalClass]
[Icon("res://addons/FmodGD/icons/FmodServer.svg")]
public partial class FmodServer : Node
{
    [Signal]
    public delegate void BankLoadedEventHandler(string bankPath);

    [Signal]
    public delegate void LiveUpdateConnectedEventHandler();

    [Signal]
    public delegate void LiveUpdateDisconnectedEventHandler();

    public enum OverlayMode
    {
        Disabled = 0,
        Enabled = 1,
        Development = 2
    }

    public enum ScreenPosition
    {
        TopLeft = 0,
        TopCenter = 1,
        TopRight = 2,
        BottomLeft = 3,
        BottomCenter = 4,
        BottomRight = 5,
        Center = 6
    }

    private static FmodServer? _instance;
    private static bool _isShuttingDown;
    private InitState _initState = InitState.NotInitialized;

    public static void ResetShutdownState()
    {
        _isShuttingDown = false;
    }

    private readonly FmodBankManager _banks;
    private readonly FmodBusManager _buses;
    private readonly FmodParameterManager _parameters;
    private readonly FmodListenerManager _listeners;
    private readonly FmodPlaybackManager _playback;
    private readonly FmodEventCache _cache;
    private readonly FmodDialogueManager _dialogue;

    public FmodServer()
    {
        _cache = new FmodEventCache(() => FmodStudioSystem);
        _banks = new FmodBankManager(() => FmodStudioSystem);
        _buses = new FmodBusManager(() => FmodStudioSystem);
        _parameters = new FmodParameterManager(() => FmodStudioSystem);
        _listeners = new FmodListenerManager(() => FmodStudioSystem);
        _playback = new FmodPlaybackManager(
            () => IsMixerSuspended,
            _cache,
            SpatialTracker,
            _listeners
        );
        _dialogue = new FmodDialogueManager(
            () => FmodStudioSystem,
            () => CoreSystem,
            _playback,
            _banks,
            _cache
        );
        _banks.Reloaded += EmitBanksReloaded;
    }

    public static FmodServer? Instance
    {
        get
        {
            if (_isShuttingDown) return null;

            if (_instance == null)
            {
                if (Engine.GetMainLoop() is SceneTree tree && tree.Root != null)
                    _instance = tree.Root.GetNodeOrNull<FmodServer>("FmodGD");

                if (_instance == null)
                {
                    FmodDiagnostics.LogInfo("FmodServer auto-initializing on-demand.");
                    FmodNativeLibraryResolver.EnsureRegistered();
                    _instance = new FmodServer();
                    _instance.Initialize();
                }
                else if (_instance._initState == InitState.NotInitialized)
                {
                    _instance.Initialize();
                }
            }
            else if (_instance._initState == InitState.NotInitialized)
            {
                _instance.Initialize();
            }

            return _instance;
        }
        private set => _instance = value;
    }

    public static bool HasInstance
    {
        get
        {
            if (_isShuttingDown) return false;
            if (_instance != null) return true;
            if (Engine.GetMainLoop() is SceneTree tree && tree.Root != null)
                _instance = tree.Root.GetNodeOrNull<FmodServer>("FmodGD");
            return _instance != null;
        }
    }

    // Static Subsystem Domains
    public static FmodBankManager Banks => Instance!._banks;
    public static FmodBusManager Buses => Instance!._buses;
    public static FmodParameterManager Parameters => Instance!._parameters;
    public static FmodListenerManager Listeners => Instance!._listeners;
    public static FmodPlaybackManager Playback => Instance!._playback;
    public static FmodEventCache Cache => Instance!._cache;
    public static FmodDialogueManager Dialogue => Instance!._dialogue;

    public FmodDiagnostics Diagnostics { get; } = new();
    internal FmodSpatialTracker SpatialTracker { get; } = new();

    public FmodStudioSystem FmodStudioSystem { get; private set; } = null!;
    public FmodSystem CoreSystem { get; private set; } = null!;
    internal GodotFileSystem? FileSystem { get; private set; }

    public bool IsInitialized => _initState == InitState.Success && !FmodStudioSystem.IsDisposed;
    public bool IsNoSoundMode { get; private set; }
    public bool IsMixerSuspended { get; private set; }

    public bool AreBanksLoaded => Banks.AreMasterBanksLoaded;
    public string BanksPath => Banks.BasePath;
    public FmodDebugHud? DebugHud => Diagnostics.DebugHud;

    public FmodPerformanceData PerformanceData => Diagnostics.PerformanceData;
    public FmodPerformanceData GetPerformanceData() => Diagnostics.PerformanceData;

    public bool IsDebugOverlayEnabled
    {
        get => Diagnostics.IsDebugOverlayEnabled;
        set => Diagnostics.IsDebugOverlayEnabled = value;
    }

    public int ActiveLiveUpdatePort { get; private set; }
    public bool IsLiveUpdateConnected { get; private set; }

    public static event Action? OnLiveUpdateConnected;
    public static event Action? OnLiveUpdateDisconnected;
    public static event Action? BanksReloaded;

    private static void EmitBanksReloaded()
    {
        _instance?._cache.Clear();
        _instance?._buses.Clear();
        BanksReloaded?.Invoke();
    }

    public override void _EnterTree()
    {
        if (_instance != null && _instance != this)
        {
            if (_instance.GetParent() == null)
            {
                _instance.Cleanup();
                if (GodotObject.IsInstanceValid(_instance))
                {
                    _instance.QueueFree();
                    GC.SuppressFinalize(_instance);
                }
            }
            else
            {
                QueueFree();
                return;
            }
        }

        _instance = this;
        _isShuttingDown = false;
        FmodNativeLibraryResolver.EnsureRegistered();

        if (!Engine.IsEditorHint())
        {
            ProcessMode = ProcessModeEnum.Always;
            Initialize();
        }
    }

    public override void _ExitTree()
    {
        if (_instance != this) return;
        Cleanup();
        _instance = null;
    }

    public override void _Process(double delta)
    {
        Update(delta);
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: not true } keyEvent) return;
        var actionName = FmodServerConfig.OverlayToggleAction;

        if (!string.IsNullOrEmpty(actionName) && InputMap.HasAction(actionName) && keyEvent.IsActionPressed(actionName))
        {
            Diagnostics.ToggleDebugHud(this, (ScreenPosition)FmodServerConfig.OverlayPosition,
                FmodServerConfig.OverlayFontSize);
            GetViewport().SetInputAsHandled();
        }
        else if (string.IsNullOrEmpty(actionName) && keyEvent.Keycode == Key.F11)
        {
            Diagnostics.ToggleDebugHud(this, (ScreenPosition)FmodServerConfig.OverlayPosition,
                FmodServerConfig.OverlayFontSize);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Notification(int what)
    {
        switch ((long)what)
        {
            case NotificationPredelete:
                if (_instance != this) return;
                Cleanup();
                _instance = null;
                break;
            case NotificationApplicationResumed:
                if (FmodServerConfig.SuspendOnPause) ResumeMixer();
                break;
            case NotificationApplicationPaused:
                if (FmodServerConfig.SuspendOnPause) SuspendMixer();
                break;
            case NotificationApplicationFocusIn:
                if (FmodServerConfig.SuspendOnFocusLoss) ResumeMixer();
                break;
            case NotificationApplicationFocusOut:
                if (FmodServerConfig.SuspendOnFocusLoss) SuspendMixer();
                break;
        }
    }

    public void SuspendMixer()
    {
        if (!IsInitialized || IsMixerSuspended) return;

        try
        {
            CoreSystem.MixerSuspend();
            IsMixerSuspended = true;
            FmodDiagnostics.LogInfo("FMOD Mixer suspended.");
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to suspend FMOD Mixer: {ex.Message}");
        }
    }

    public void ResumeMixer()
    {
        if (!IsInitialized || !IsMixerSuspended) return;

        try
        {
            CoreSystem.MixerResume();
            IsMixerSuspended = false;
            FmodDiagnostics.LogInfo("FMOD Mixer resumed.");
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to resume FMOD Mixer: {ex.Message}");
        }
    }

    private void OnLiveUpdateConnectedDeferred()
    {
        if (_instance == null || !GodotObject.IsInstanceValid(_instance)) return;
        IsLiveUpdateConnected = true;
        FmodDiagnostics.LogInfo("FMOD Studio Live Update connected.");
        _cache.Clear();
        _buses.Clear();
        EmitSignal(SignalName.LiveUpdateConnected);
        OnLiveUpdateConnected?.Invoke();
    }

    private void OnLiveUpdateDisconnectedDeferred()
    {
        if (_instance == null || !GodotObject.IsInstanceValid(_instance)) return;
        IsLiveUpdateConnected = false;
        FmodDiagnostics.LogInfo("FMOD Studio Live Update disconnected.");
        EmitSignal(SignalName.LiveUpdateDisconnected);
        OnLiveUpdateDisconnected?.Invoke();
    }

    private static class IosInterruptionBridge
    {
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        public static void OnIosInterruption(bool suspend)
        {
            if (suspend)
                _instance?.SuspendMixer();
            else
                _instance?.ResumeMixer();
        }
    }

    private static void RegisterIosInterruptionHandler()
    {
        try
        {
            if (!OperatingSystem.IsIOS() && !OperatingSystem.IsTvOS()) return;

            var assembly = typeof(FmodServer).Assembly;
            if (NativeLibrary.TryLoad("__Internal", assembly, null, out var handle) &&
                NativeLibrary.TryGetExport(handle, "fmodgd_register_ios_suspend_callback", out var funcPtr))
            {
                unsafe
                {
                    var registerFunc = (delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<bool, void>, void>)funcPtr;
                    registerFunc(&IosInterruptionBridge.OnIosInterruption);
                    FmodDiagnostics.LogInfo("Registered iOS Audio Session interruption callback.");
                }
            }
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogWarning($"Failed to register iOS interruption callback: {ex.Message}");
        }
    }


    public void Initialize()
    {
        if (_initState != InitState.NotInitialized) return;
        _initState = InitState.Initializing;
        FmodDiagnostics.LogInfo("Initialize() started.");

        // 1. Initialize Memory Pool
        Diagnostics.InitializeMemoryPool(FmodServerConfig.MemoryPoolSizeMb);

        // 2. Configure Debug/Logging
        Diagnostics.InitializeDebug(FmodServerConfig.DebugLevel, FmodServerConfig.DebugMode,
            FmodServerConfig.DebugFilePath);

        try
        {
            FmodSystem.MemoryGetStats();
        }
        catch (FmodException) { }

        try
        {
            FmodStudioSystem = new FmodStudioSystem();
            CoreSystem = FmodStudioSystem.CoreSystem;

            // Install Godot virtual file system bridge before initializing Studio
            FileSystem = new GodotFileSystem();
            CoreSystem.SetFileSystem(FileSystem);
            FmodDiagnostics.LogInfo("GodotFileSystem VFS bridge registered.");

            // Register native error and memory callbacks safely
            Diagnostics.InitializeErrorHandling(CoreSystem);

            // Wire LiveUpdate connection callbacks
            FmodStudioSystem.LiveUpdateConnected += _ =>
            {
                if (_instance != null && GodotObject.IsInstanceValid(_instance))
                    _instance.CallDeferred(MethodName.OnLiveUpdateConnectedDeferred);
            };

            FmodStudioSystem.LiveUpdateDisconnected += _ =>
            {
                if (_instance != null && GodotObject.IsInstanceValid(_instance))
                    _instance.CallDeferred(MethodName.OnLiveUpdateDisconnectedDeferred);
            };
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to create Studio/Core System wrappers: {ex.Message}");
            _initState = InitState.Failed;
            Cleanup();
            return;
        }

        // 3. Configure DSP Buffer Settings
        if (FmodServerConfig.DspBufferSize > 0 && FmodServerConfig.DspBufferCount > 0)
            try
            {
                CoreSystem.DspBufferSize = ((uint)FmodServerConfig.DspBufferSize, FmodServerConfig.DspBufferCount);
            }
            catch (Exception ex)
            {
                FmodDiagnostics.LogError($"Failed to set DSP buffer size: {ex.Message}");
            }

        // 4. Configure Software Format
        try
        {
            CoreSystem.SoftwareFormat = (FmodServerConfig.SampleRate, (Fmod.SpeakerMode)FmodServerConfig.SpeakerMode,
                FmodServerConfig.RawSpeakersCount);
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set software format: {ex.Message}");
        }

        // 5. Load Configured Plugins
        foreach (var plugin in FmodServerConfig.Plugins)
        {
            var absolutePath = FmodServerConfig.ResolvePluginPath(plugin);
            if (string.IsNullOrEmpty(absolutePath)) continue;

            try
            {
                CoreSystem.LoadPlugin(absolutePath);
                FmodDiagnostics.LogInfo($"Loaded plugin: {absolutePath}");
            }
            catch (Exception ex)
            {
                FmodDiagnostics.LogError($"Failed to load plugin {absolutePath}: {ex.Message}");
            }
        }

        // 6. Setup Studio/Core Initialization Flags
        var studioInitFlags = Fmod.Studio.InitFlags.Normal;
        const Fmod.InitFlags coreInitFlags = Fmod.InitFlags.Normal | Fmod.InitFlags._3DRightHanded;

        var enableLiveUpdate = !Engine.IsEditorHint() &&
                               FmodServerConfig.IsLiveUpdateEnabled &&
                               (OS.IsDebugBuild() || FmodServerConfig.AllowLiveUpdateInRelease);

        if (enableLiveUpdate)
        {
            var port = FmodServerConfig.LiveUpdatePort;
            if (port != 9264 && port is > 0 and <= 65535)
            {
                try
                {
                    var adv = CoreSystem.AdvancedSettings;
                    adv.ProfilePort = (ushort)port;
                    CoreSystem.AdvancedSettings = adv;
                    FmodDiagnostics.LogInfo($"Configured custom FMOD Live Update port: {port}.");
                }
                catch (Exception ex)
                {
                    FmodDiagnostics.LogWarning($"Failed to configure ProfilePort {port}: {ex.Message}");
                }
            }

            studioInitFlags |= Fmod.Studio.InitFlags.LiveUpdate;
            ActiveLiveUpdatePort = port;
        }
        else
        {
            ActiveLiveUpdatePort = 0;
        }

        if (FmodServerConfig.IsMemoryTrackingEnabled)
            studioInitFlags |= Fmod.Studio.InitFlags.MemoryTracking;

        // 7. Configure Advanced Settings (e.g. Bank Encryption Key)
        var encryptionKey = Banks.EncryptionKey;
        if (!string.IsNullOrEmpty(encryptionKey))
        {
            try
            {
                var advSettings = FmodStudioSystem.AdvancedSettings;
                advSettings.EncryptionKey = encryptionKey;
                FmodStudioSystem.AdvancedSettings = advSettings;
                FmodDiagnostics.LogInfo("Bank encryption key configured.");
            }
            catch (Exception ex)
            {
                FmodDiagnostics.LogError($"Failed to set bank encryption key: {ex.Message}");
            }
        }

        // 8. Configure Output Type
        if (FmodServerConfig.OutputType != 0)
        {
            try
            {
                var outputType = (Fmod.OutputType)FmodServerConfig.OutputType;
                CoreSystem.Output = outputType;
                if (outputType is Fmod.OutputType.NoSound or Fmod.OutputType.NoSoundNrt)
                {
                    IsNoSoundMode = true;
                }
                FmodDiagnostics.LogInfo($"Audio output set to {outputType}.");
            }
            catch (Exception ex)
            {
                FmodDiagnostics.LogError($"Failed to set audio output: {ex.Message}");
            }
        }

        // 9. Initialize Studio System (with fallbacks)
        var initialized = false;
        try
        {
            FmodStudioSystem.Initialize(
                FmodServerConfig.ChannelCount,
                studioInitFlags,
                coreInitFlags,
                IntPtr.Zero);
            initialized = true;
        }
        catch (Exception ex)
        {
            if ((studioInitFlags & Fmod.Studio.InitFlags.LiveUpdate) != 0)
            {
                FmodDiagnostics.LogWarning(
                    $"StudioSystem.Initialize failed with LiveUpdate enabled ({ex.Message}). Retrying with LiveUpdate disabled...");
                studioInitFlags &= ~Fmod.Studio.InitFlags.LiveUpdate;
                ActiveLiveUpdatePort = 0;
                try
                {
                    FmodStudioSystem.Initialize(
                        FmodServerConfig.ChannelCount,
                        studioInitFlags,
                        coreInitFlags,
                        IntPtr.Zero);
                    initialized = true;
                }
                catch (Exception retryEx)
                {
                    ex = retryEx;
                }
            }

            if (!initialized)
            {
                FmodDiagnostics.LogWarning(
                    $"Audio output initialization failed ({ex.Message}). Falling back to OutputType.NoSound...");
                try
                {
                    CoreSystem.Output = Fmod.OutputType.NoSound;
                    IsNoSoundMode = true;
                    FmodStudioSystem.Initialize(
                        FmodServerConfig.ChannelCount,
                        studioInitFlags,
                        coreInitFlags,
                        IntPtr.Zero);
                    initialized = true;
                    FmodDiagnostics.LogInfo("Initialized successfully in NoSound fallback mode.");
                }
                catch (Exception finalEx)
                {
                    FmodDiagnostics.LogError(
                        $"Failed to initialize Studio System even with NoSound fallback: {finalEx.Message}");
                    _initState = InitState.Failed;
                    Cleanup();
                    return;
                }
            }
        }

        // 8. Configure 3D Global Settings
        try
        {
            CoreSystem.Settings3D = (FmodServerConfig.DopplerScale, FmodServerConfig.DistanceFactor,
                FmodServerConfig.RolloffScale);
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set 3D settings: {ex.Message}");
        }

        _initState = InitState.Success;
        FmodDiagnostics.LogInfo("Initialized successfully.");
        if ((studioInitFlags & Fmod.Studio.InitFlags.LiveUpdate) != 0)
        {
            FmodDiagnostics.LogInfo($"FMOD Live Update listening on port {ActiveLiveUpdatePort}.");
        }

        Diagnostics.RegisterMonitors();

        if (Engine.IsEditorHint())
        {
            Banks.LoadAllBanks();
            EmitBanksReloaded();
        }
        else
        {
            Banks.LoadMasterBanks();

            var shouldShowOverlay = FmodServerConfig.OverlayMode switch
            {
                1 => true,
                2 => OS.IsDebugBuild(),
                _ => false
            };

            if (shouldShowOverlay)
                Diagnostics.ShowDebugHud(this, (ScreenPosition)FmodServerConfig.OverlayPosition,
                    FmodServerConfig.OverlayFontSize);
        }

        // 13. Register iOS Audio Interruption Handler if on iOS
        if (OperatingSystem.IsIOS() || OperatingSystem.IsTvOS())
        {
            RegisterIosInterruptionHandler();
        }

        Diagnostics.ProcessPendingLogs();
    }

    public void Cleanup()
    {
        if (_initState != InitState.Success && _initState != InitState.Failed) return;

        if (IsMixerSuspended) ResumeMixer();

        Diagnostics.CleanupErrorHandling(CoreSystem);
        Diagnostics.Cleanup();
        SpatialTracker.Clear();
        _banks.Clear();
        _cache.Clear();
        _buses.Clear();
        _listeners.Clear();
        _dialogue.Cleanup();

        if (FmodStudioSystem is { IsDisposed: false })
        {
            try
            {
                FmodStudioSystem.UnloadAll();
                FmodStudioSystem.FlushCommands();
                FmodStudioSystem.FlushSampleLoading();
                FmodStudioSystem.Update();
            }
            catch (FmodException) { }

            CoreSystem?.ClearFileSystemCallbacks();

            FmodStudioSystem.Dispose();
            FmodStudioSystem = null!;
            CoreSystem = null!;
        }

        if (FileSystem != null)
        {
            FileSystem.Dispose();
            FileSystem = null;
        }

        FmodSystem.ClearFileSystem();

        _initState = InitState.NotInitialized;
        IsNoSoundMode = false;
        ActiveLiveUpdatePort = 0;
        IsLiveUpdateConnected = false;

        Diagnostics.FreeMemoryPool();

        FmodDiagnostics.LogInfo("Cleanup completed.");
    }

    public void RefreshBanks()
    {
        Cleanup();
        Initialize();
        EmitBanksReloaded();
    }

    public static void Shutdown()
    {
        _isShuttingDown = true;

        if (_instance == null) return;
        var inst = _instance;
        _instance = null;

        BanksReloaded = null;
        OnLiveUpdateConnected = null;
        OnLiveUpdateDisconnected = null;

#if TOOLS
        FmodProjectService.InvalidateCache();
#endif

        inst.Cleanup();

        if (GodotObject.IsInstanceValid(inst) && inst.GetParent() == null)
        {
            inst.QueueFree();
            GC.SuppressFinalize(inst);
        }

        FmodDiagnostics.LogInfo("FmodServer shut down.");
    }

    public void Update(double delta = 0.0)
    {
        Diagnostics.ProcessPendingLogs();

        if (IsMixerSuspended || !IsInitialized) return;

        // 1. Process 3D & 2D spatial tracking
        SpatialTracker.Update(delta, FmodServerConfig.PixelsPerMeter);

        // 2. Process deferred unloads and async bank loads
        var loadedBanks = new List<string>();
        Banks.Update(() =>
        {
            _cache.Clear();
            _buses.Clear();
        }, loadedBanks);

        // 3. Emit bank loaded signals
        foreach (var rawPath in loadedBanks) EmitSignal(SignalName.BankLoaded, rawPath);

        // 4. Update Studio System
        try
        {
            FmodStudioSystem.Update();
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"StudioSystem.Update failed: {ex.Message}");
        }

        // 5. Process deferred dialogue timeline markers on main thread
        _dialogue.Update(delta);

        // 6. Sample performance telemetry
        Diagnostics.UpdatePerformanceData(delta, CoreSystem, FmodStudioSystem, Banks.LoadedBanksCount, SpatialTracker.ActiveInstancesCount);

        Diagnostics.ProcessPendingLogs();
    }

    private enum InitState
    {
        NotInitialized,
        Initializing,
        Success,
        Failed
    }
}
