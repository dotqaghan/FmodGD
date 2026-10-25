#if TOOLS
using System;
using System.IO;
using Godot;
using FileAccess = System.IO.FileAccess;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Monitors the FMOD banks directory for modifications and automatically reloads
///     all banks in the editor when FMOD Studio completes a build.
/// </summary>
public sealed class FmodBankWatcher : IDisposable
{
    private double _timeUntilReload;
    private FileSystemWatcher? _watcher;

    /// <summary>
    ///     Cooldown in seconds after the last detected file modification before triggering reload.
    /// </summary>
    public double CooldownDuration { get; set; } = 1.5;

    /// <summary>
    ///     Whether automatic bank reloading on file change is enabled.
    /// </summary>
    public bool AutoRefreshEnabled { get; set; } = true;

    /// <summary>
    ///     Whether the watcher is currently active.
    /// </summary>
    public bool IsRunning => _watcher is { EnableRaisingEvents: true };

    /// <summary>
    ///     Whether a bank reload is pending debounce execution.
    /// </summary>
    public bool IsReloadPending { get; private set; }

    /// <summary>
    ///     Current absolute directory path being watched.
    /// </summary>
    public string WatchedPath { get; private set; } = "";

    public void Dispose()
    {
        Stop();
    }

    public void Start()
    {
        UpdateWatchPath();
    }

    public void Stop()
    {
        if (_watcher != null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Changed -= OnFileChanged;
            _watcher.Created -= OnFileChanged;
            _watcher.Deleted -= OnFileChanged;
            _watcher.Renamed -= OnFileRenamed;
            _watcher.Dispose();
            _watcher = null;
        }

        IsReloadPending = false;
        WatchedPath = "";
    }

    public void Update(double delta)
    {
        // Check if settings path changed
        var configuredPath = GetConfiguredBanksPath();
        if (configuredPath != WatchedPath) UpdateWatchPath();

        // Check if auto-refresh setting changed
        if (ProjectSettings.HasSetting("fmod/banks/auto_refresh_banks"))
            AutoRefreshEnabled = ProjectSettings.GetSetting("fmod/banks/auto_refresh_banks").AsBool();

        if (ProjectSettings.HasSetting("fmod/banks/bank_refresh_cooldown"))
        {
            var cd = ProjectSettings.GetSetting("fmod/banks/bank_refresh_cooldown").AsDouble();
            if (cd > 0.1) CooldownDuration = cd;
        }

        if (!IsReloadPending || !AutoRefreshEnabled) return;

        _timeUntilReload -= delta;
        if (!(_timeUntilReload <= 0.0)) return;
        if (string.IsNullOrEmpty(WatchedPath) || !Directory.Exists(WatchedPath))
        {
            IsReloadPending = false;
            return;
        }

        if (AreBankFilesReady(WatchedPath))
        {
            IsReloadPending = false;
            FmodDiagnostics.LogInfo($"Bank files changed. Reloading banks from '{WatchedPath}'...");
            try
            {
                FmodServer.Instance?.RefreshBanks();
                FmodDiagnostics.LogInfo("Banks auto-reloaded successfully.");
            }
            catch (Exception ex)
            {
                FmodDiagnostics.LogError($"Failed to auto-reload banks: {ex.Message}");
            }
        }
        else
        {
            // Files might still be locked by FMOD Studio while writing. Defer briefly.
            _timeUntilReload = 0.5;
        }
    }

    private void UpdateWatchPath()
    {
        var targetPath = GetConfiguredBanksPath();
        if (targetPath == WatchedPath && (_watcher != null || string.IsNullOrEmpty(targetPath) || !Directory.Exists(targetPath))) return;

        Stop();
        WatchedPath = targetPath;

        if (string.IsNullOrEmpty(targetPath) || !Directory.Exists(targetPath))
        {
            FmodDiagnostics.LogWarning(
                $"Bank watcher could not start: configured banks directory '{targetPath}' does not exist.");
            return;
        }

        try
        {
            _watcher = new FileSystemWatcher(targetPath, "*.bank")
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size |
                               NotifyFilters.CreationTime
            };

            _watcher.Changed += OnFileChanged;
            _watcher.Created += OnFileChanged;
            _watcher.Deleted += OnFileChanged;
            _watcher.Renamed += OnFileRenamed;
            _watcher.EnableRaisingEvents = true;

            WatchedPath = targetPath;
            FmodDiagnostics.LogInfo($"FileSystem bank watcher started for: {WatchedPath}");
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Could not start bank watcher for '{targetPath}': {ex.Message}");
            WatchedPath = "";
        }
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        TriggerPendingReload();
    }

    private void OnFileRenamed(object sender, RenamedEventArgs e)
    {
        TriggerPendingReload();
    }

    public void TriggerPendingReload()
    {
        IsReloadPending = true;
        _timeUntilReload = CooldownDuration;
    }

    /// <summary>
    ///     Checks whether all .bank files in the directory are accessible and not locked by another process.
    /// </summary>
    public static bool AreBankFilesReady(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return false;
            var files = Directory.GetFiles(dir, "*.bank");
            if (files.Length == 0) return false;

            foreach (var file in files)
                try
                {
                    using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    if (stream.Length == 0) return false; // File is still being created
                }
                catch (IOException)
                {
                    // File is locked
                    return false;
                }
                catch (UnauthorizedAccessException)
                {
                    return false;
                }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string GetConfiguredBanksPath()
    {
        var banksPath = "res://FMODStudioProject/Build/Desktop";
        if (ProjectSettings.HasSetting("fmod/config/banks_path"))
        {
            var p = ProjectSettings.GetSetting("fmod/config/banks_path").AsString();
            if (!string.IsNullOrEmpty(p)) banksPath = p;
        }

        return ProjectSettings.GlobalizePath(banksPath);
    }
}
#endif