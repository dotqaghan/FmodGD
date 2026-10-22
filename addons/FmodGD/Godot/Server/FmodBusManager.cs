using System;
using System.Collections.Generic;
using System.Threading;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Manages FMOD Bus and VCA caching, volume control, enumeration, and master pause/mute routing.
/// </summary>
public sealed class FmodBusManager(Func<FmodStudioSystem?> studioProvider)
{
    private readonly Dictionary<string, FmodBus> _busCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, FmodVca> _vcaCache = new(StringComparer.OrdinalIgnoreCase);
    private List<string>? _allBusPaths;

    private List<FmodBus>? _allBuses;
    private List<string>? _allVcaPaths;
    private List<FmodVca>? _allVcas;

    private FmodStudioSystem? Studio => studioProvider();

    /// <summary>
    ///     Gets the master bus ("bus:/").
    /// </summary>
    public FmodBus? Master => Get("bus:/");

    /// <summary>
    ///     Indexer to retrieve a bus wrapper by path or GUID string (e.g. Buses["bus:/Music"]).
    /// </summary>
    public FmodBus? this[string pathOrGuid] => Get(pathOrGuid);

    /// <summary>
    ///     Indexer to retrieve a bus wrapper by Fmod.Guid.
    /// </summary>
    public FmodBus? this[Fmod.Guid guid] => Get(guid);

    /// <summary>
    ///     Whether all audio events are currently paused via PauseAll.
    /// </summary>
    public bool IsPaused { get; private set; }

    /// <summary>
    ///     Whether all audio events are currently muted via MuteAll.
    /// </summary>
    public bool IsMuted { get; private set; }

    /// <summary>
    ///     Retrieves an FMOD Bus wrapper by string path (e.g. "bus:/SFX") or formatted GUID string.
    /// </summary>
    public FmodBus? Get(string pathOrGuid)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(pathOrGuid)) return null;

        if (Fmod.Guid.TryParse(pathOrGuid, out var guid))
            return Get(guid);

        lock (_lock)
        {
            if (_busCache.TryGetValue(pathOrGuid, out var cachedBus)) return cachedBus;
        }

        try
        {
            var bus = studio.GetBus(pathOrGuid);
            lock (_lock)
            {
                _busCache[pathOrGuid] = bus;
                try
                {
                    var idStr = bus.Id.ToFormattedString();
                    if (!string.IsNullOrEmpty(idStr)) _busCache[idStr] = bus;
                }
                catch (FmodException)
                {
                }
            }

            return bus;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Retrieves an FMOD Bus wrapper by its Fmod.Guid.
    /// </summary>
    public FmodBus? Get(Fmod.Guid guid)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return null;

        var guidKey = guid.ToFormattedString();
        lock (_lock)
        {
            if (!string.IsNullOrEmpty(guidKey) && _busCache.TryGetValue(guidKey, out var cachedBus)) return cachedBus;
        }

        try
        {
            var bus = studio.GetBusById(guid);
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(guidKey)) _busCache[guidKey] = bus;
                try
                {
                    var path = bus.Path;
                    if (!string.IsNullOrEmpty(path)) _busCache[path] = bus;
                }
                catch (FmodException)
                {
                }
            }

            return bus;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Checks if an FMOD Bus exists in the loaded banks by path or GUID string.
    /// </summary>
    public bool Has(string pathOrGuid)
    {
        return Get(pathOrGuid) != null;
    }

    /// <summary>
    ///     Checks if an FMOD Bus exists in the loaded banks by Fmod.Guid.
    /// </summary>
    public bool Has(Fmod.Guid guid)
    {
        return Get(guid) != null;
    }

    /// <summary>
    ///     Retrieves an FMOD VCA wrapper by string path (e.g. "vca:/Music") or formatted GUID string.
    /// </summary>
    public FmodVca? GetVca(string pathOrGuid)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(pathOrGuid)) return null;

        if (Fmod.Guid.TryParse(pathOrGuid, out var guid))
            return GetVca(guid);

        lock (_lock)
        {
            if (_vcaCache.TryGetValue(pathOrGuid, out var cachedVca)) return cachedVca;
        }

        try
        {
            var vca = studio.GetVca(pathOrGuid);
            lock (_lock)
            {
                _vcaCache[pathOrGuid] = vca;
                try
                {
                    var idStr = vca.Id.ToFormattedString();
                    if (!string.IsNullOrEmpty(idStr)) _vcaCache[idStr] = vca;
                }
                catch (FmodException)
                {
                }
            }

            return vca;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Retrieves an FMOD VCA wrapper by its Fmod.Guid.
    /// </summary>
    public FmodVca? GetVca(Fmod.Guid guid)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return null;

        var guidKey = guid.ToFormattedString();
        lock (_lock)
        {
            if (!string.IsNullOrEmpty(guidKey) && _vcaCache.TryGetValue(guidKey, out var cachedVca)) return cachedVca;
        }

        try
        {
            var vca = studio.GetVcaById(guid);
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(guidKey)) _vcaCache[guidKey] = vca;
                try
                {
                    var path = vca.Path;
                    if (!string.IsNullOrEmpty(path)) _vcaCache[path] = vca;
                }
                catch (FmodException)
                {
                }
            }

            return vca;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Checks if an FMOD VCA exists in the loaded banks by path or GUID string.
    /// </summary>
    public bool HasVca(string pathOrGuid)
    {
        return GetVca(pathOrGuid) != null;
    }

    /// <summary>
    ///     Checks if an FMOD VCA exists in the loaded banks by Fmod.Guid.
    /// </summary>
    public bool HasVca(Fmod.Guid guid)
    {
        return GetVca(guid) != null;
    }

    /// <summary>
    ///     Enumerates all FMOD mixer buses across all loaded banks. Cached for performance.
    /// </summary>
    public IReadOnlyList<FmodBus> GetAll()
    {
        lock (_lock)
        {
            if (_allBuses != null) return _allBuses;
        }

        var studio = Studio;
        if (studio == null || studio.IsDisposed) return Array.Empty<FmodBus>();

        var result = new List<FmodBus>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var bank in studio.GetBankList())
                try
                {
                    foreach (var bus in bank.BusList)
                        try
                        {
                            var path = bus.Path;
                            var idStr = bus.Id.ToFormattedString();
                            var key = !string.IsNullOrEmpty(path) ? path : idStr;
                            if (!string.IsNullOrEmpty(key) && seen.Add(key))
                            {
                                result.Add(bus);
                                if (!string.IsNullOrEmpty(path)) _busCache[path] = bus;
                                if (!string.IsNullOrEmpty(idStr)) _busCache[idStr] = bus;
                            }
                        }
                        catch (FmodException)
                        {
                        }
                }
                catch (FmodException)
                {
                }
        }
        catch (FmodException)
        {
        }

        lock (_lock)
        {
            _allBuses = result;
            return _allBuses;
        }
    }

    /// <summary>
    ///     Enumerates all unique bus paths across loaded banks, sorted alphabetically. Cached for performance.
    /// </summary>
    public IReadOnlyList<string> GetAllPaths()
    {
        lock (_lock)
        {
            if (_allBusPaths != null) return _allBusPaths;
        }

        var buses = GetAll();
        var paths = new List<string>(buses.Count);
        foreach (var b in buses)
            try
            {
                var p = b.Path;
                if (!string.IsNullOrEmpty(p)) paths.Add(p);
            }
            catch (FmodException)
            {
            }

        paths.Sort(StringComparer.OrdinalIgnoreCase);

        lock (_lock)
        {
            _allBusPaths = paths;
            return _allBusPaths;
        }
    }

    /// <summary>
    ///     Enumerates all FMOD VCAs across all loaded banks. Cached for performance.
    /// </summary>
    public IReadOnlyList<FmodVca> GetAllVcas()
    {
        lock (_lock)
        {
            if (_allVcas != null) return _allVcas;
        }

        var studio = Studio;
        if (studio == null || studio.IsDisposed) return Array.Empty<FmodVca>();

        var result = new List<FmodVca>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var bank in studio.GetBankList())
                try
                {
                    foreach (var vca in bank.VcaList)
                        try
                        {
                            var path = vca.Path;
                            var idStr = vca.Id.ToFormattedString();
                            var key = !string.IsNullOrEmpty(path) ? path : idStr;
                            if (!string.IsNullOrEmpty(key) && seen.Add(key))
                            {
                                result.Add(vca);
                                if (!string.IsNullOrEmpty(path)) _vcaCache[path] = vca;
                                if (!string.IsNullOrEmpty(idStr)) _vcaCache[idStr] = vca;
                            }
                        }
                        catch (FmodException)
                        {
                        }
                }
                catch (FmodException)
                {
                }
        }
        catch (FmodException)
        {
        }

        lock (_lock)
        {
            _allVcas = result;
            return _allVcas;
        }
    }

    /// <summary>
    ///     Enumerates all unique VCA paths across loaded banks, sorted alphabetically. Cached for performance.
    /// </summary>
    public IReadOnlyList<string> GetAllVcaPaths()
    {
        lock (_lock)
        {
            if (_allVcaPaths != null) return _allVcaPaths;
        }

        var vcas = GetAllVcas();
        var paths = new List<string>(vcas.Count);
        foreach (var v in vcas)
            try
            {
                var p = v.Path;
                if (!string.IsNullOrEmpty(p)) paths.Add(p);
            }
            catch (FmodException)
            {
            }

        paths.Sort(StringComparer.OrdinalIgnoreCase);

        lock (_lock)
        {
            _allVcaPaths = paths;
            return _allVcaPaths;
        }
    }

    public void SetVolume(string path, float volume)
    {
        var bus = Get(path);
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
        var bus = Get(path);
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
            _allBuses = null;
            _allBusPaths = null;
            _allVcas = null;
            _allVcaPaths = null;
            IsPaused = false;
            IsMuted = false;
        }
    }
}