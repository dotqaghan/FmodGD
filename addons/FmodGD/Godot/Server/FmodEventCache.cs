using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Thread-safe caching service for FMOD Studio EventDescriptions, ParameterIds, and asset enumeration.
/// </summary>
public sealed class FmodEventCache(Func<FmodStudioSystem?> studioProvider)
{
    private readonly Dictionary<string, FmodEventDescription> _eventDescCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Fmod.Guid, FmodEventDescription> _eventGuidDescCache = new();
    private readonly Lock _lock = new();
    private readonly Dictionary<(Fmod.Guid EventId, string ParamName), Fmod.Studio.ParameterId> _paramIdCache = new();
    private List<Fmod.Guid>? _allEventGuids;
    private List<string>? _allEventPaths;

    private List<FmodEventDescription>? _allEvents;

    private FmodStudioSystem? Studio => studioProvider();

    /// <summary>
    ///     Indexer to retrieve an <see cref="FmodEventDescription" /> by event path or GUID string.
    /// </summary>
    public FmodEventDescription? this[string eventPath] => Get(eventPath);

    /// <summary>
    ///     Indexer to retrieve an <see cref="FmodEventDescription" /> by GUID.
    /// </summary>
    public FmodEventDescription? this[Fmod.Guid eventGuid] => Get(eventGuid);

    /// <summary>
    ///     Indexer to retrieve an <see cref="FmodEventDescription" /> by System.Guid.
    /// </summary>
    public FmodEventDescription? this[Guid eventGuid] => Get(eventGuid.ToFmodGuid());

    /// <summary>
    ///     Indexer to retrieve an <see cref="FmodEventDescription" /> using an <see cref="FmodEventReference" />.
    /// </summary>
    public FmodEventDescription? this[FmodEventReference eventRef] => Get(eventRef);

    internal int CachedEventCount
    {
        get
        {
            lock (_lock)
            {
                return _eventDescCache.Count;
            }
        }
    }

    internal int CachedParameterCount
    {
        get
        {
            lock (_lock)
            {
                return _paramIdCache.Count;
            }
        }
    }

    /// <summary>
    ///     Checks if an FMOD event exists in loaded banks by path or GUID string.
    /// </summary>
    public bool Has(string pathOrGuid)
    {
        return Get(pathOrGuid) != null;
    }

    /// <summary>
    ///     Checks if an FMOD event exists in loaded banks by Fmod.Guid.
    /// </summary>
    public bool Has(Fmod.Guid guid)
    {
        return Get(guid) != null;
    }

    /// <summary>
    ///     Checks if an FMOD event exists in loaded banks using an <see cref="FmodEventReference" />.
    /// </summary>
    public bool Has(FmodEventReference? eventRef)
    {
        return Get(eventRef) != null;
    }

    /// <summary>
    ///     Enumerates all event descriptions across all loaded banks. Cached for performance.
    /// </summary>
    public IReadOnlyList<FmodEventDescription> GetAll()
    {
        lock (_lock)
        {
            if (_allEvents != null)
                return _allEvents;
        }

        var studio = Studio;
        if (studio == null || studio.IsDisposed) return Array.Empty<FmodEventDescription>();

        var result = new List<FmodEventDescription>();
        var seen = new HashSet<Fmod.Guid>();

        try
        {
            foreach (var bank in studio.GetBankList())
                try
                {
                    foreach (var ev in bank.EventList)
                        try
                        {
                            var id = ev.Id;
                            if (seen.Add(id))
                            {
                                result.Add(ev);
                                _eventGuidDescCache[id] = ev;
                                var p = ev.Path;
                                if (!string.IsNullOrEmpty(p)) _eventDescCache[p] = ev;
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
            _allEvents = result;
            return _allEvents;
        }
    }

    /// <summary>
    ///     Enumerates all unique event paths across loaded banks, sorted alphabetically. Cached for performance.
    /// </summary>
    public IReadOnlyList<string> GetAllPaths()
    {
        lock (_lock)
        {
            if (_allEventPaths != null)
                return _allEventPaths;
        }

        var events = GetAll();
        var paths = new List<string>(events.Count);
        foreach (var ev in events)
            try
            {
                var p = ev.Path;
                if (!string.IsNullOrEmpty(p)) paths.Add(p);
            }
            catch (FmodException)
            {
            }

        paths.Sort(StringComparer.OrdinalIgnoreCase);

        lock (_lock)
        {
            _allEventPaths = paths;
            return _allEventPaths;
        }
    }

    /// <summary>
    ///     Enumerates all unique event GUIDs across loaded banks. Cached for performance.
    /// </summary>
    public IReadOnlyList<Fmod.Guid> GetAllGuids()
    {
        lock (_lock)
        {
            if (_allEventGuids != null)
                return _allEventGuids;
        }

        var events = GetAll();
        var guids = new List<Fmod.Guid>(events.Count);
        foreach (var ev in events)
            try
            {
                guids.Add(ev.Id);
            }
            catch (FmodException)
            {
            }

        lock (_lock)
        {
            _allEventGuids = guids;
            return _allEventGuids;
        }
    }

    /// <summary>
    ///     Looks up the GUID for an event path using the loaded strings bank.
    /// </summary>
    public Fmod.Guid LookupId(string path)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(path)) return default;
        try
        {
            return studio.LookupId(path);
        }
        catch (FmodException)
        {
            return default;
        }
    }

    /// <summary>
    ///     Looks up the event path for a GUID using the loaded strings bank.
    /// </summary>
    public string LookupPath(Fmod.Guid guid)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return string.Empty;
        try
        {
            return studio.LookupPath(guid);
        }
        catch (FmodException)
        {
            return string.Empty;
        }
    }

    public Fmod.Result GetEventDescription(string eventPath, out FmodEventDescription? desc)
    {
        desc = null;
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(eventPath))
            return Fmod.Result.ErrInvalidParam;

        if (Fmod.Guid.TryParse(eventPath, out var parsedGuid))
            return GetEventDescription(parsedGuid, out desc);

        lock (_lock)
        {
            if (_eventDescCache.TryGetValue(eventPath, out var cachedDesc))
            {
                desc = cachedDesc;
                return Fmod.Result.Ok;
            }
        }

        try
        {
            desc = studio.GetEvent(eventPath);
            lock (_lock)
            {
                _eventDescCache[eventPath] = desc;
                try
                {
                    var guid = desc.Id;
                    _eventGuidDescCache[guid] = desc;
                }
                catch (FmodException)
                {
                }
            }

            return Fmod.Result.Ok;
        }
        catch (FmodException ex)
        {
            desc = null;
            return ex.Result;
        }
        catch (Exception)
        {
            desc = null;
            return Fmod.Result.ErrEventNotFound;
        }
    }

    public Fmod.Result GetEventDescription(Fmod.Guid eventGuid, out FmodEventDescription? desc)
    {
        desc = null;
        var studio = Studio;
        if (studio == null || studio.IsDisposed)
            return Fmod.Result.ErrInvalidParam;

        lock (_lock)
        {
            if (_eventGuidDescCache.TryGetValue(eventGuid, out var cachedDesc))
            {
                desc = cachedDesc;
                return Fmod.Result.Ok;
            }
        }

        try
        {
            desc = studio.GetEventById(eventGuid);
            lock (_lock)
            {
                _eventGuidDescCache[eventGuid] = desc;
                try
                {
                    var path = desc.Path;
                    if (!string.IsNullOrEmpty(path))
                        _eventDescCache[path] = desc;
                }
                catch (FmodException)
                {
                }
            }

            return Fmod.Result.Ok;
        }
        catch (FmodException ex)
        {
            desc = null;
            return ex.Result;
        }
        catch (Exception)
        {
            desc = null;
            return Fmod.Result.ErrEventNotFound;
        }
    }

    public Fmod.Result GetEventDescription(string? path, string? guidStr, out FmodEventDescription? desc)
    {
        desc = null;
        if (!string.IsNullOrEmpty(guidStr) && Fmod.Guid.TryParse(guidStr, out var guid))
        {
            var res = GetEventDescription(guid, out desc);
            if (res == Fmod.Result.Ok && desc != null)
                return res;
        }

        return !string.IsNullOrEmpty(path)
            ? GetEventDescription(path, out desc)
            : Fmod.Result.ErrEventNotFound;
    }

    public Fmod.Result GetEventDescription(FmodEventReference? eventRef, out FmodEventDescription? desc)
    {
        desc = null;
        if (eventRef == null || eventRef.IsNull) return Fmod.Result.ErrInvalidParam;

        if (Fmod.Guid.TryParse(eventRef.Guid, out var guid))
        {
            var res = GetEventDescription(guid, out desc);
            if (res == Fmod.Result.Ok && desc != null)
                return res;
        }

        return !string.IsNullOrEmpty(eventRef.Path)
            ? GetEventDescription(eventRef.Path, out desc)
            : Fmod.Result.ErrEventNotFound;
    }

    /// <summary>
    ///     Retrieves an <see cref="FmodEventDescription" /> by event path or GUID string, or null if not found.
    /// </summary>
    public FmodEventDescription? Get(string pathOrGuid)
    {
        GetEventDescription(pathOrGuid, out var desc);
        return desc;
    }

    /// <summary>
    ///     Retrieves an <see cref="FmodEventDescription" /> by Fmod.Guid, or null if not found.
    /// </summary>
    public FmodEventDescription? Get(Fmod.Guid eventGuid)
    {
        GetEventDescription(eventGuid, out var desc);
        return desc;
    }

    /// <summary>
    ///     Retrieves an <see cref="FmodEventDescription" /> using an <see cref="FmodEventReference" />, or null if not found.
    /// </summary>
    public FmodEventDescription? Get(FmodEventReference? eventRef)
    {
        if (eventRef == null) return null;
        GetEventDescription(eventRef, out var desc);
        return desc;
    }

    /// <summary>
    ///     Retrieves an <see cref="FmodEventDescription" /> by event path or GUID string, or null if not found.
    /// </summary>
    public FmodEventDescription? GetEventDescription(string eventPath)
    {
        return Get(eventPath);
    }

    /// <summary>
    ///     Retrieves an <see cref="FmodEventDescription" /> by GUID, or null if not found.
    /// </summary>
    public FmodEventDescription? GetEventDescription(Fmod.Guid eventGuid)
    {
        return Get(eventGuid);
    }

    /// <summary>
    ///     Retrieves an <see cref="FmodEventDescription" /> by System.Guid, or null if not found.
    /// </summary>
    public FmodEventDescription? GetEventDescription(Guid eventGuid)
    {
        return Get(eventGuid.ToFmodGuid());
    }

    public Fmod.Result GetEventDescription(Guid eventGuid, out FmodEventDescription? desc)
    {
        return GetEventDescription(eventGuid.ToFmodGuid(), out desc);
    }

    /// <summary>
    ///     Retrieves an <see cref="FmodEventDescription" /> using an <see cref="FmodEventReference" />, or null if not found.
    /// </summary>
    public FmodEventDescription? GetEventDescription(FmodEventReference? eventRef)
    {
        return Get(eventRef);
    }

    public bool TryGet(string eventPath, [NotNullWhen(true)] out FmodEventDescription? desc)
    {
        var res = GetEventDescription(eventPath, out desc);
        return res == Fmod.Result.Ok && desc != null;
    }

    public bool TryGet(Fmod.Guid eventGuid, [NotNullWhen(true)] out FmodEventDescription? desc)
    {
        var res = GetEventDescription(eventGuid, out desc);
        return res == Fmod.Result.Ok && desc != null;
    }

    public bool TryGet(Guid eventGuid, [NotNullWhen(true)] out FmodEventDescription? desc)
    {
        return TryGet(eventGuid.ToFmodGuid(), out desc);
    }

    public bool TryGet(FmodEventReference? eventRef, [NotNullWhen(true)] out FmodEventDescription? desc)
    {
        var res = GetEventDescription(eventRef, out desc);
        return res == Fmod.Result.Ok && desc != null;
    }

    public bool TryGetEventDescription(string eventPath, [NotNullWhen(true)] out FmodEventDescription? desc)
    {
        return TryGet(eventPath, out desc);
    }

    public bool TryGetEventDescription(Fmod.Guid eventGuid, [NotNullWhen(true)] out FmodEventDescription? desc)
    {
        return TryGet(eventGuid, out desc);
    }

    public bool TryGetEventDescription(Guid eventGuid, [NotNullWhen(true)] out FmodEventDescription? desc)
    {
        return TryGet(eventGuid.ToFmodGuid(), out desc);
    }

    public bool TryGetEventDescription(FmodEventReference? eventRef,
        [NotNullWhen(true)] out FmodEventDescription? desc)
    {
        return TryGet(eventRef, out desc);
    }

    public Fmod.Result GetParameterId(FmodEventDescription? desc, string paramName, out Fmod.Studio.ParameterId paramId)
    {
        if (desc == null)
        {
            paramId = default;
            return Fmod.Result.ErrInvalidParam;
        }

        Fmod.Guid eventId = default;
        try
        {
            eventId = desc.Id;
        }
        catch
        {
            // Fallback to default GUID if unavailable
        }

        var key = (eventId, paramName);
        lock (_lock)
        {
            if (_paramIdCache.TryGetValue(key, out paramId)) return Fmod.Result.Ok;
        }

        try
        {
            var paramDesc = desc.GetParameterDescriptionByName(paramName);
            paramId = paramDesc.Id;
            lock (_lock)
            {
                _paramIdCache[key] = paramId;
            }

            return Fmod.Result.Ok;
        }
        catch (FmodException ex)
        {
            paramId = default;
            return ex.Result;
        }
        catch
        {
            paramId = default;
            return Fmod.Result.ErrEventNotFound;
        }
    }

    public Fmod.Result GetParameterId(FmodEventDescription? desc, string eventPath, string paramName,
        out Fmod.Studio.ParameterId paramId)
    {
        return GetParameterId(desc, paramName, out paramId);
    }

    internal void Clear()
    {
        lock (_lock)
        {
            _eventDescCache.Clear();
            _eventGuidDescCache.Clear();
            _paramIdCache.Clear();
            _allEvents = null;
            _allEventPaths = null;
            _allEventGuids = null;
        }
    }
}