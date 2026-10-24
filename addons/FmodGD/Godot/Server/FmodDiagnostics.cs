using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Log severity level for diagnostics dispatched from native FMOD threads to Godot.
/// </summary>
public enum FmodLogLevel
{
    Log,
    Warning,
    Error,
    Rich
}

/// <summary>
///     Immutable log entry captured on an audio or worker thread.
/// </summary>
public readonly record struct FmodLogEntry(FmodLogLevel Level, string Message);

/// <summary>
///     Handles FMOD memory pool, debug logging callback, CPU profiling, and in-game Debug HUD overlay.
///     Guarantees that GD.PushError and GD.PushWarning are only invoked on Godot's main thread.
/// </summary>
public sealed class FmodDiagnostics
{
    private const int MaxPendingLogs = 128;
    private static FmodDiagnostics? _activeInstance;

    private static readonly ConcurrentQueue<FmodLogEntry> _fallbackQueue = new();
    private readonly Lock _enqueueLock = new();
    private readonly ConcurrentQueue<FmodLogEntry> _pendingLogs = new();
    private int _consecutiveRepeatCount;
    private string? _lastEnqueuedMessage;

    private unsafe void* _memoryPool = null;

    public FmodDiagnostics()
    {
        _activeInstance ??= this;
    }

    private readonly List<StringName> _registeredMonitors = [];

    public FmodPerformanceData PerformanceData { get; } = new();

    public FmodDebugHud? DebugHud { get; private set; }

    public bool IsDebugOverlayEnabled { get; set; }

    internal int PendingLogCount => _pendingLogs.Count;

    /// <summary>
    ///     Thread-safely buffers a diagnostic log or error from any native or worker thread.
    ///     Deduplicates consecutive identical messages and caps queue size to prevent unbounded memory growth.
    /// </summary>
    internal void EnqueueLog(FmodLogLevel level, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        lock (_enqueueLock)
        {
            if (message == _lastEnqueuedMessage)
            {
                _consecutiveRepeatCount++;
                return;
            }

            if (_consecutiveRepeatCount > 0)
            {
                var repeatMsg = $"[FMOD] (Previous message repeated {_consecutiveRepeatCount} times)";
                if (_pendingLogs.Count < MaxPendingLogs)
                    _pendingLogs.Enqueue(new FmodLogEntry(FmodLogLevel.Log, repeatMsg));
                _consecutiveRepeatCount = 0;
            }

            _lastEnqueuedMessage = message;

            if (_pendingLogs.Count < MaxPendingLogs) _pendingLogs.Enqueue(new FmodLogEntry(level, message));
        }
    }

    /// <summary>
    ///     Checks whether the caller is running on the main Godot engine thread.
    ///     Safely falls back to true in non-Godot test environments.
    /// </summary>
    internal static bool IsMainThread()
    {
        try
        {
            return OS.GetThreadCallerId() == OS.GetMainThreadId();
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    ///     Formats a diagnostic message with scene path or node name attribution.
    /// </summary>
    public static string FormatMessage(string message, Node? contextNode = null)
    {
        if (contextNode == null) return $"[FmodGD] {message}";

        var nodePath = contextNode.IsInsideTree() ? contextNode.GetPath().ToString() : contextNode.Name.ToString();
        return $"[{nodePath}] {message}";
    }

    /// <summary>
    ///     Thread-safely dispatches an error to Godot's Debugger (Errors tab).
    ///     If on the main thread, pushes immediately; if on a background worker/VFS thread, buffers for deferred dispatch.
    /// </summary>
    public static void LogError(string message, Node? contextNode = null)
    {
        var formatted = FormatMessage(message, contextNode);
        if (IsMainThread())
            try
            {
                GD.PushError(formatted);
            }
            catch (Exception)
            {
                Console.Error.WriteLine(formatted);
            }
        else
            Enqueue(FmodLogLevel.Error, formatted);
    }

    /// <summary>
    ///     Thread-safely dispatches a warning to Godot's Debugger (Warnings tab).
    ///     If on the main thread, pushes immediately; if on a background worker/VFS thread, buffers for deferred dispatch.
    /// </summary>
    public static void LogWarning(string message, Node? contextNode = null)
    {
        var formatted = FormatMessage(message, contextNode);
        if (IsMainThread())
            try
            {
                GD.PushWarning(formatted);
            }
            catch (Exception)
            {
                Console.WriteLine(formatted);
            }
        else
            Enqueue(FmodLogLevel.Warning, formatted);
    }

    /// <summary>
    ///     Thread-safely dispatches an informational log to Godot's Output panel.
    ///     If on the main thread, prints immediately; if on a background worker/VFS thread, buffers for deferred dispatch.
    /// </summary>
    public static void Log(string message, Node? contextNode = null)
    {
        var formatted = FormatMessage(message, contextNode);
        if (IsMainThread())
            try
            {
                GD.Print(formatted);
            }
            catch (Exception)
            {
                Console.WriteLine(formatted);
            }
        else
            Enqueue(FmodLogLevel.Log, formatted);
    }

    /// <summary>
    ///     Thread-safely buffers a diagnostic log or error from any native or worker thread using the active diagnostics
    ///     instance.
    /// </summary>
    public static void Enqueue(FmodLogLevel level, string message)
    {
        if (_activeInstance != null)
            _activeInstance.EnqueueLog(level, message);
        else
            _fallbackQueue.Enqueue(new FmodLogEntry(level, message));
    }

    /// <summary>
    ///     Flushes all pending diagnostic logs to Godot output on the calling thread (strictly main thread).
    /// </summary>
    internal void ProcessPendingLogs()
    {
        while (_fallbackQueue.TryDequeue(out var fallbackEntry)) EnqueueLog(fallbackEntry.Level, fallbackEntry.Message);

        lock (_enqueueLock)
            if (_consecutiveRepeatCount > 0)
            {
                var repeatMsg = $"[FMOD] (Previous message repeated {_consecutiveRepeatCount} times)";
                _pendingLogs.Enqueue(new FmodLogEntry(FmodLogLevel.Log, repeatMsg));
                _consecutiveRepeatCount = 0;
            }

        while (_pendingLogs.TryDequeue(out var entry))
            switch (entry.Level)
            {
                case FmodLogLevel.Error:
                    GD.PushError(entry.Message);
                    break;
                case FmodLogLevel.Warning:
                    GD.PushWarning(entry.Message);
                    break;
                case FmodLogLevel.Rich:
                    GD.PrintRich(entry.Message);
                    break;
                default:
                    GD.Print(entry.Message);
                    break;
            }
    }

    /// <summary>
    ///     Connects to CoreSystem native error and memory events.
    /// </summary>
    internal void InitializeErrorHandling(FmodSystem coreSystem)
    {
        _activeInstance = this;
        coreSystem.ErrorOccurred += OnFmodErrorOccurred;
        coreSystem.MemoryAllocationFailed += OnFmodMemoryAllocationFailed;
    }

    internal void CleanupErrorHandling(FmodSystem? coreSystem)
    {
        if (coreSystem == null || coreSystem.IsDisposed) return;
        coreSystem.ErrorOccurred -= OnFmodErrorOccurred;
        coreSystem.MemoryAllocationFailed -= OnFmodMemoryAllocationFailed;
    }

    private void OnFmodErrorOccurred(FmodSystem system, FmodErrorCallbackInfo info)
    {
        var message =
            $"[FmodGD] Native Error: {info.Result} ({Fmod.ErrorString(info.Result)}) in {info.FunctionName}({info.FunctionParams}) on {info.InstanceType} [0x{info.Instance:X}].";
        var isWarning = info.Result is Fmod.Result.ErrNotReady or Fmod.Result.ErrEventNotFound
            or Fmod.Result.ErrEventAlreadyLoaded;
        EnqueueLog(isWarning ? FmodLogLevel.Warning : FmodLogLevel.Error, message);
    }

    private void OnFmodMemoryAllocationFailed(FmodSystem system)
    {
        EnqueueLog(FmodLogLevel.Error, "[FmodGD] Critical Error: Native FMOD memory allocation failed!");
    }

    internal void InitializeMemoryPool(int poolSizeMb)
    {
        if (poolSizeMb <= 0) return;

        var poolSizeBytes = poolSizeMb * 1024 * 1024;
        unsafe
        {
            _memoryPool = NativeMemory.Alloc((nuint)poolSizeBytes);
            try
            {
                FmodSystem.MemoryInitialize((IntPtr)_memoryPool, poolSizeBytes);
                Log($"Initialized FMOD memory pool of {poolSizeMb} MB.");
            }
            catch (Exception ex)
            {
                LogError($"Failed to initialize FMOD memory pool: {ex.Message}");
                NativeMemory.Free(_memoryPool);
                _memoryPool = null;
            }
        }
    }

    internal void FreeMemoryPool()
    {
        unsafe
        {
            if (_memoryPool == null) return;
            NativeMemory.Free(_memoryPool);
            _memoryPool = null;
            Log("Released memory pool.");
        }
    }

    internal void InitializeDebug(int debugLevel, int debugMode, string debugFilePath)
    {
        _activeInstance = this;

        var flags = Fmod.DebugFlags.LevelNone;
        if (debugLevel >= 1) flags |= Fmod.DebugFlags.LevelError;
        if (debugLevel >= 2) flags |= Fmod.DebugFlags.LevelWarning;
        if (debugLevel >= 3) flags |= Fmod.DebugFlags.LevelLog;
        if (debugLevel >= 4) flags |= Fmod.DebugFlags.TypeTrace;

        var mode = (Fmod.DebugMode)debugMode;
        string? globalLogPath = null;
        if (mode == Fmod.DebugMode.File && !string.IsNullOrEmpty(debugFilePath))
            globalLogPath = ProjectSettings.GlobalizePath(debugFilePath);

        if (flags != Fmod.DebugFlags.LevelNone)
            try
            {
                if (mode == Fmod.DebugMode.Callback)
                    FmodSystem.DebugInitialize(flags, mode, FmodDebugCallback);
                else
                    FmodSystem.DebugInitialize(flags, mode, globalLogPath);
            }
            catch (Exception ex)
            {
                LogError($"Failed to initialize FMOD debug: {ex.Message}");
            }
    }

    private static Fmod.Result FmodDebugCallback(Fmod.DebugFlags flags, string file, int line, string func,
        string message)
    {
        if (string.IsNullOrEmpty(message)) return Fmod.Result.Ok;

        var color = "gray";
        var level = FmodLogLevel.Rich;

        if ((flags & Fmod.DebugFlags.LevelError) != 0)
        {
            color = "red";
            level = FmodLogLevel.Error;
        }
        else if ((flags & Fmod.DebugFlags.LevelWarning) != 0)
        {
            color = "yellow";
            level = FmodLogLevel.Warning;
        }
        else if ((flags & Fmod.DebugFlags.LevelLog) != 0)
        {
            color = "cyan";
        }


        var prefix = !string.IsNullOrEmpty(func) ? $"[FMOD] {func}: " : "[FMOD] ";
        var formatted = level is FmodLogLevel.Error or FmodLogLevel.Warning
            ? $"{prefix}{message.Trim()}"
            : $"[color={color}]{prefix}{message.Trim()}[/color]";

        _activeInstance?.EnqueueLog(level, formatted);
        return Fmod.Result.Ok;
    }

    /// <summary>
    ///     Samples native FMOD telemetry once per engine frame and updates <see cref="PerformanceData" /> in-place.
    /// </summary>
    internal void UpdatePerformanceData(
        double delta,
        FmodSystem? coreSystem,
        FmodStudioSystem? studioSystem,
        int loadedBanksCount,
        int activeInstancesCount)
    {
        if (coreSystem == null || coreSystem.IsDisposed ||
            studioSystem == null || studioSystem.IsDisposed)
            return;

        try
        {
            var (studioCpu, coreCpu) = studioSystem.CpuUsage;
            var (currentAlloc, maxAlloc) = FmodSystem.MemoryGetStats();
            var (sampleBytes, streamBytes, otherBytes) = coreSystem.GetFileUsage();
            var (channels, realChannels) = coreSystem.GetChannelsPlaying();
            var bufferUsage = studioSystem.BufferUsage;

            PerformanceData.UpdateSnapshot(
                delta,
                in studioCpu,
                in coreCpu,
                currentAlloc,
                maxAlloc,
                sampleBytes,
                streamBytes,
                otherBytes,
                channels,
                realChannels,
                in bufferUsage,
                loadedBanksCount,
                activeInstancesCount
            );
        }
        catch (Exception ex)
        {
            EnqueueLog(FmodLogLevel.Warning, $"Failed to sample FMOD telemetry: {ex.Message}");
        }
    }

    internal void RegisterMonitors()
    {
        if (Engine.IsEditorHint() || !FmodServerConfig.EnablePerformanceMonitors) return;

        try
        {
            void AddMonitor(StringName id, Callable getter)
            {
                if (Performance.HasCustomMonitor(id)) return;
                Performance.AddCustomMonitor(id, getter);
                _registeredMonitors.Add(id);
            }

            // CPU (%)
            AddMonitor("FMOD/CPU/Total (%)", Callable.From(() => PerformanceData.TotalCpu));
            AddMonitor("FMOD/CPU/DSP (%)", Callable.From(() => PerformanceData.Dsp));
            AddMonitor("FMOD/CPU/Geometry (%)", Callable.From(() => PerformanceData.Geometry));
            AddMonitor("FMOD/CPU/Stream (%)", Callable.From(() => PerformanceData.Stream));
            AddMonitor("FMOD/CPU/Core Update (%)", Callable.From(() => PerformanceData.Update));
            AddMonitor("FMOD/CPU/Studio (%)", Callable.From(() => PerformanceData.Studio));
            AddMonitor("FMOD/CPU/Convolution 1 (%)", Callable.From(() => PerformanceData.Convolution1));
            AddMonitor("FMOD/CPU/Convolution 2 (%)", Callable.From(() => PerformanceData.Convolution2));

            // Memory (MB)
            AddMonitor("FMOD/Memory/Currently Allocated (MB)", Callable.From(() => PerformanceData.CurrentlyAllocatedMb));
            AddMonitor("FMOD/Memory/Peak Allocated (MB)", Callable.From(() => PerformanceData.PeakAllocatedMb));

            // Channels
            AddMonitor("FMOD/Channels/Real Playing", Callable.From(() => PerformanceData.RealChannelsPlaying));
            AddMonitor("FMOD/Channels/Total Playing", Callable.From(() => PerformanceData.ChannelsPlaying));

            // File I/O
            AddMonitor("FMOD/File/Sample Read Rate (KB/s)", Callable.From(() => PerformanceData.SampleReadRateKb));
            AddMonitor("FMOD/File/Stream Read Rate (KB/s)", Callable.From(() => PerformanceData.StreamReadRateKb));
            AddMonitor("FMOD/File/Sample Bytes Read (MB)", Callable.From(() => PerformanceData.SampleBytesReadMb));
            AddMonitor("FMOD/File/Stream Bytes Read (MB)", Callable.From(() => PerformanceData.StreamBytesReadMb));
            AddMonitor("FMOD/File/Other Bytes Read (MB)", Callable.From(() => PerformanceData.OtherBytesReadMb));

            // Studio
            AddMonitor("FMOD/Studio/Command Queue (KB)", Callable.From(() => PerformanceData.CommandQueueUsageKb));
            AddMonitor("FMOD/Studio/Command Queue Peak (KB)", Callable.From(() => PerformanceData.CommandQueuePeakKb));
            AddMonitor("FMOD/Studio/Command Queue Stalls", Callable.From(() => PerformanceData.CommandQueueStalls));
            AddMonitor("FMOD/Studio/Active Instances", Callable.From(() => PerformanceData.ActiveInstances));
            AddMonitor("FMOD/Studio/Loaded Banks", Callable.From(() => PerformanceData.LoadedBanks));
        }
        catch (Exception ex)
        {
            LogWarning($"Failed to register performance monitors: {ex.Message}");
        }
    }

    private static readonly StringName[] KnownMonitorIds =
    [
        "FMOD/CPU/Total (%)",
        "FMOD/CPU/DSP (%)",
        "FMOD/CPU/Geometry (%)",
        "FMOD/CPU/Stream (%)",
        "FMOD/CPU/Core Update (%)",
        "FMOD/CPU/Studio (%)",
        "FMOD/CPU/Convolution 1 (%)",
        "FMOD/CPU/Convolution 2 (%)",
        "FMOD/Memory/Currently Allocated (MB)",
        "FMOD/Memory/Peak Allocated (MB)",
        "FMOD/Channels/Real Playing",
        "FMOD/Channels/Total Playing",
        "FMOD/File/Sample Read Rate (KB/s)",
        "FMOD/File/Stream Read Rate (KB/s)",
        "FMOD/File/Sample Bytes Read (MB)",
        "FMOD/File/Stream Bytes Read (MB)",
        "FMOD/File/Other Bytes Read (MB)",
        "FMOD/Studio/Command Queue (KB)",
        "FMOD/Studio/Command Queue Peak (KB)",
        "FMOD/Studio/Command Queue Stalls",
        "FMOD/Studio/Active Instances",
        "FMOD/Studio/Loaded Banks"
    ];

    internal void RemoveMonitors()
    {
        try
        {
            foreach (var id in _registeredMonitors)
            {
                if (Performance.HasCustomMonitor(id))
                    Performance.RemoveCustomMonitor(id);
            }

            _registeredMonitors.Clear();

            foreach (var id in KnownMonitorIds)
            {
                if (Performance.HasCustomMonitor(id))
                    Performance.RemoveCustomMonitor(id);
            }
        }
        catch (Exception)
        {
            // Ignored during cleanup
        }
    }

    public void ShowDebugHud(Node parent, FmodServer.ScreenPosition pos, int fontSize)
    {
        IsDebugOverlayEnabled = true;

        if (DebugHud != null && GodotObject.IsInstanceValid(DebugHud))
        {
            DebugHud.Visible = true;
            return;
        }

        DebugHud = new FmodDebugHud
        {
            CurrentPosition = pos,
            FontSize = fontSize
        };
        parent.AddChild(DebugHud);
    }

    public void HideDebugHud()
    {
        IsDebugOverlayEnabled = false;
        if (DebugHud != null && GodotObject.IsInstanceValid(DebugHud)) DebugHud.Visible = false;
    }

    public void ToggleDebugHud(Node parent, FmodServer.ScreenPosition pos, int fontSize)
    {
        if (IsDebugOverlayEnabled && DebugHud is { Visible: true })
            HideDebugHud();
        else
            ShowDebugHud(parent, pos, fontSize);
    }

    internal void Cleanup()
    {
        if (DebugHud != null && GodotObject.IsInstanceValid(DebugHud))
        {
            DebugHud.QueueFree();
            DebugHud = null;
        }

        IsDebugOverlayEnabled = false;

        RemoveMonitors();
        try
        {
            FmodSystem.DebugInitialize(Fmod.DebugFlags.LevelNone);
        }
        catch (FmodException)
        {
        }

        ProcessPendingLogs();
        if (_activeInstance == this) _activeInstance = null;
    }
}