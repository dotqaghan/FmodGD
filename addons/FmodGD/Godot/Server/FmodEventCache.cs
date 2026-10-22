using System;
using System.Collections.Generic;
using Addons.FmodGD.Core;
using Godot;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;

namespace Addons.FmodGD;

using Interop_Fmod = Interop.Fmod;

/// <summary>
/// Thread-safe caching service for FMOD Studio EventDescriptions and ParameterIds.
/// </summary>
public sealed class FmodEventCache
{
    private readonly Func<FmodStudioSystem?> _studioProvider;
    private readonly System.Threading.Lock _lock = new();
    private readonly Dictionary<string, FmodEventDescription> _eventDescCache = new();
    private readonly Dictionary<Interop_Fmod.Guid, FmodEventDescription> _eventGuidDescCache = new();
    private readonly Dictionary<(Interop_Fmod.Guid EventId, string ParamName), Interop_Fmod.Studio.ParameterId> _paramIdCache = new();

    public FmodEventCache(Func<FmodStudioSystem?> studioProvider)
    {
        _studioProvider = studioProvider;
    }

    private FmodStudioSystem? Studio => _studioProvider();

    public Interop_Fmod.Result GetEventDescription(string eventPath, out FmodEventDescription desc)
    {
        desc = null!;
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(eventPath))
            return Interop_Fmod.Result.ErrInvalidParam;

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
                catch (FmodException) { }
            }
            return Fmod.Result.Ok;
        }
        catch (FmodException ex)
        {
            desc = null!;
            return ex.Result;
        }
        catch (System.Exception)
        {
            desc = null!;
            return Fmod.Result.ErrEventNotFound;
        }
    }

    public Interop_Fmod.Result GetEventDescription(Interop_Fmod.Guid eventGuid, out FmodEventDescription desc)
    {
        desc = null!;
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
                catch (FmodException) { }
            }
            return Fmod.Result.Ok;
        }
        catch (FmodException ex)
        {
            desc = null!;
            return ex.Result;
        }
        catch (System.Exception)
        {
            desc = null!;
            return Fmod.Result.ErrEventNotFound;
        }
    }

    public Interop_Fmod.Result GetEventDescription(FmodEventReference? eventRef, out FmodEventDescription desc)
    {
        desc = null!;
        if (eventRef == null || eventRef.IsNull) return Fmod.Result.ErrInvalidParam;

        if (FmodGodotExtensions.TryParse(eventRef.Guid, out var guid))
        {
            var res = GetEventDescription(guid, out desc);
            if (res == Fmod.Result.Ok && desc != null)
                return res;
        }

        if (!string.IsNullOrEmpty(eventRef.Path))
        {
            return GetEventDescription(eventRef.Path, out desc);
        }

        return Fmod.Result.ErrEventNotFound;
    }

    /// <summary>
    /// Retrieves an <see cref="FmodEventDescription"/> by event path, or null if not found.
    /// </summary>
    public FmodEventDescription? GetEventDescription(string eventPath)
    {
        GetEventDescription(eventPath, out var desc);
        return desc;
    }

    /// <summary>
    /// Retrieves an <see cref="FmodEventDescription"/> by GUID, or null if not found.
    /// </summary>
    public FmodEventDescription? GetEventDescription(Interop_Fmod.Guid eventGuid)
    {
        GetEventDescription(eventGuid, out var desc);
        return desc;
    }

    /// <summary>
    /// Retrieves an <see cref="FmodEventDescription"/> by System.Guid, or null if not found.
    /// </summary>
    public FmodEventDescription? GetEventDescription(System.Guid eventGuid) =>
        GetEventDescription(eventGuid.ToFmodGuid());

    public Fmod.Result GetEventDescription(System.Guid eventGuid, out FmodEventDescription desc) =>
        GetEventDescription(eventGuid.ToFmodGuid(), out desc);

    /// <summary>
    /// Retrieves an <see cref="FmodEventDescription"/> using an <see cref="FmodEventReference"/>, or null if not found.
    /// </summary>
    public FmodEventDescription? GetEventDescription(FmodEventReference? eventRef)
    {
        if (eventRef == null) return null;
        GetEventDescription(eventRef, out var desc);
        return desc;
    }

    /// <summary>
    /// Indexer to retrieve an <see cref="FmodEventDescription"/> by event path.
    /// </summary>
    public FmodEventDescription? this[string eventPath] => GetEventDescription(eventPath);

    /// <summary>
    /// Indexer to retrieve an <see cref="FmodEventDescription"/> by GUID.
    /// </summary>
    public FmodEventDescription? this[Interop_Fmod.Guid eventGuid] => GetEventDescription(eventGuid);

    /// <summary>
    /// Indexer to retrieve an <see cref="FmodEventDescription"/> by System.Guid.
    /// </summary>
    public FmodEventDescription? this[System.Guid eventGuid] => GetEventDescription(eventGuid.ToFmodGuid());

    /// <summary>
    /// Indexer to retrieve an <see cref="FmodEventDescription"/> using an <see cref="FmodEventReference"/>.
    /// </summary>
    public FmodEventDescription? this[FmodEventReference eventRef] => GetEventDescription(eventRef);

    public bool TryGetEventDescription(string eventPath, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FmodEventDescription? desc)
    {
        var res = GetEventDescription(eventPath, out var d);
        desc = d;
        return res == Fmod.Result.Ok && desc != null;
    }

    public bool TryGetEventDescription(Fmod.Guid eventGuid, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FmodEventDescription? desc)
    {
        var res = GetEventDescription(eventGuid, out var d);
        desc = d;
        return res == Fmod.Result.Ok && desc != null;
    }

    public bool TryGetEventDescription(System.Guid eventGuid, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FmodEventDescription? desc)
    {
        return TryGetEventDescription(eventGuid.ToFmodGuid(), out desc);
    }

    public bool TryGetEventDescription(FmodEventReference? eventRef, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FmodEventDescription? desc)
    {
        var res = GetEventDescription(eventRef, out var d);
        desc = d;
        return res == Fmod.Result.Ok && desc != null;
    }

    public Interop_Fmod.Result GetParameterId(FmodEventDescription desc, string paramName, out Interop_Fmod.Studio.ParameterId paramId)
    {
        if (desc == null)
        {
            paramId = default;
            return Fmod.Result.ErrInvalidParam;
        }

        Interop_Fmod.Guid eventId = default;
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
            if (_paramIdCache.TryGetValue(key, out paramId))
            {
                return Fmod.Result.Ok;
            }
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

    public Interop_Fmod.Result GetParameterId(FmodEventDescription desc, string eventPath, string paramName, out Interop_Fmod.Studio.ParameterId paramId)
    {
        return GetParameterId(desc, paramName, out paramId);
    }

    internal int CachedEventCount
    {
        get { lock (_lock) return _eventDescCache.Count; }
    }

    internal int CachedParameterCount
    {
        get { lock (_lock) return _paramIdCache.Count; }
    }

    internal void Clear()
    {
        lock (_lock)
        {
            _eventDescCache.Clear();
            _eventGuidDescCache.Clear();
            _paramIdCache.Clear();
        }
    }
}
