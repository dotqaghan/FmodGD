using System;
using System.Collections.Generic;
using System.Threading;
using Addons.FmodGD.Studio;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Manages FMOD Bus and VCA caching, volume control, and master pause/mute routing.
/// </summary>
public sealed class FmodBusManager(Func<FmodStudioSystem?> studioProvider)
{
    private readonly Dictionary<string, FmodBus> _busCache = new();
    private readonly Lock _lock = new();
    private readonly Dictionary<string, FmodVca> _vcaCache = new();

    private FmodStudioSystem? Studio => studioProvider();

    /// <summary>
    ///     Gets the master bus ("bus:/").
    /// </summary>
    public FmodBus? Master => GetBus("bus:/");

    /// <summary>
    ///     Indexer to retrieve a bus wrapper by path (e.g. Buses["bus:/Music"]).
    /// </summary>
    public FmodBus? this[string path] => GetBus(path);

    /// <summary>
    ///     Whether all audio events are currently paused via PauseAll.
    /// </summary>
    public bool IsPaused { get; private set; }

    /// <summary>
    ///     Whether all audio events are currently muted via MuteAll.
    /// </summary>
    public bool IsMuted { get; private set; }

    public FmodBus? GetBus(string path)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(path)) return null;

        lock (_lock)
            if (_busCache.TryGetValue(path, out var cachedBus)) return cachedBus;

        try
        {
            var bus = studio.GetBus(path);
            lock (_lock) _busCache[path] = bus;

            return bus;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to get Bus '{path}': {ex.Message}");
            return null;
        }
    }

    public void SetVolume(string path, float volume)
    {
        var bus = GetBus(path);
        if (bus == null)
        {
            FmodDiagnostics.LogWarning($"Cannot set volume: Bus '{path}' was not found.");
            return;
        }

        try
        {
            bus.Volume = volume;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set Bus volume for '{path}': {ex.Message}");
        }
    }

    public float GetVolume(string path)
    {
        var bus = GetBus(path);
        if (bus == null)
        {
            FmodDiagnostics.LogWarning($"Cannot get volume: Bus '{path}' was not found.");
            return 0f;
        }

        try
        {
            return bus.Volume;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to get Bus volume for '{path}': {ex.Message}");
            return 0f;
        }
    }

    public void PauseAll(bool paused)
    {
        var bus = Master;
        if (bus == null) return;
        try
        {
            bus.Paused = paused;
            IsPaused = paused;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set PauseAll({paused}): {ex.Message}");
        }
    }

    public void MuteAll(bool muted)
    {
        var bus = Master;
        if (bus == null) return;
        try
        {
            bus.Mute = muted;
            IsMuted = muted;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set MuteAll({muted}): {ex.Message}");
        }
    }

    public FmodVca? GetVca(string path)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(path)) return null;

        lock (_lock)
            if (_vcaCache.TryGetValue(path, out var cachedVca)) return cachedVca;

        try
        {
            var vca = studio.GetVca(path);
            lock (_lock) _vcaCache[path] = vca;

            return vca;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to get VCA '{path}': {ex.Message}");
            return null;
        }
    }

    public void SetVcaVolume(string path, float volume)
    {
        var vca = GetVca(path);
        if (vca == null)
        {
            FmodDiagnostics.LogWarning($"Cannot set volume: VCA '{path}' was not found.");
            return;
        }

        try
        {
            vca.Volume = volume;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set VCA volume for '{path}': {ex.Message}");
        }
    }

    public float GetVcaVolume(string path)
    {
        var vca = GetVca(path);
        if (vca == null)
        {
            FmodDiagnostics.LogWarning($"Cannot get volume: VCA '{path}' was not found.");
            return 0f;
        }

        try
        {
            return vca.Volume;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to get VCA volume for '{path}': {ex.Message}");
            return 0f;
        }
    }

    internal void Clear()
    {
        lock (_lock)
        {
            _busCache.Clear();
            _vcaCache.Clear();
            IsPaused = false;
            IsMuted = false;
        }
    }
}