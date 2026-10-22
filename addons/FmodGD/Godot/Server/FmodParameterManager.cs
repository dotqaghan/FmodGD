using System;
using System.Collections.Generic;
using Addons.FmodGD.Studio;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

using Interop_Fmod = Interop.Fmod;

/// <summary>
/// Manages global FMOD Studio parameters by name, hex ID, or ParameterId.
/// </summary>
public sealed class FmodParameterManager
{
    private readonly Func<FmodStudioSystem?> _studioProvider;

    public FmodParameterManager(Func<FmodStudioSystem?> studioProvider)
    {
        _studioProvider = studioProvider;
    }

    private FmodStudioSystem? Studio => _studioProvider();

    /// <summary>
    /// Indexer to set or get a global parameter by name or hex ID (e.g. Parameters["Wind"] = 0.5f).
    /// </summary>
    public float this[string nameOrId]
    {
        get => Get(nameOrId);
        set => Set(nameOrId, value);
    }

    /// <summary>
    /// Indexer to set or get a global parameter by ParameterId.
    /// </summary>
    public float this[Interop_Fmod.Studio.ParameterId id]
    {
        get => Get(id);
        set => Set(id, value);
    }

    /// <summary>
    /// Indexer to set or get a global parameter by 64-bit numeric ID.
    /// </summary>
    public float this[ulong id]
    {
        get => Get(id);
        set => Set(id, value);
    }

    public void Set(string nameOrId, float value, bool ignoreSeekSpeed = false)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(nameOrId)) return;

        if (FmodGodotExtensions.TryParseParameterId(nameOrId, out var fmodId))
        {
            Set(fmodId, value, ignoreSeekSpeed);
            return;
        }

        try
        {
            studio.SetParameterByName(nameOrId, value, ignoreSeekSpeed);
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set global parameter '{nameOrId}': {ex.Message}");
        }
    }

    public float Get(string nameOrId)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(nameOrId)) return 0f;

        if (FmodGodotExtensions.TryParseParameterId(nameOrId, out var fmodId))
        {
            return Get(fmodId);
        }

        try
        {
            return studio.GetParameterByName(nameOrId).Value;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to get global parameter '{nameOrId}': {ex.Message}");
            return 0f;
        }
    }

    public void Set(Interop_Fmod.Studio.ParameterId id, float value, bool ignoreSeekSpeed = false)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return;
        try
        {
            studio.SetParameterById(id, value, ignoreSeekSpeed);
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set global parameter by ID ({id.Data1}:{id.Data2}): {ex.Message}");
        }
    }

    public float Get(Interop_Fmod.Studio.ParameterId id)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return 0f;
        try
        {
            return studio.GetParameterById(id).Value;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to get global parameter by ID ({id.Data1}:{id.Data2}): {ex.Message}");
            return 0f;
        }
    }

    public void Set(ulong id, float value, bool ignoreSeekSpeed = false) =>
        Set(id.ToFmodParameterId(), value, ignoreSeekSpeed);

    public float Get(ulong id) => Get(id.ToFmodParameterId());

    /// <summary>
    /// Checks if a global parameter exists by name or hex ID.
    /// </summary>
    public bool Has(string nameOrId) => GetDescription(nameOrId) != null;

    /// <summary>
    /// Checks if a global parameter exists by ParameterId.
    /// </summary>
    public bool Has(Interop_Fmod.Studio.ParameterId id) => GetDescription(id) != null;

    /// <summary>
    /// Retrieves the description for a global parameter by name or hex ID.
    /// </summary>
    public FmodParameterDescription? GetDescription(string nameOrId)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || string.IsNullOrEmpty(nameOrId)) return null;

        if (FmodGodotExtensions.TryParseParameterId(nameOrId, out var fmodId))
            return GetDescription(fmodId);

        try
        {
            var raw = studio.GetParameterDescriptionByName(nameOrId);
            return new FmodParameterDescription(raw);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Retrieves the description for a global parameter by ParameterId.
    /// </summary>
    public FmodParameterDescription? GetDescription(Interop_Fmod.Studio.ParameterId id)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return null;

        try
        {
            var raw = studio.GetParameterDescriptionById(id);
            return new FmodParameterDescription(raw);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Enumerates all global parameter descriptions.
    /// </summary>
    public IReadOnlyList<FmodParameterDescription> GetAll()
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return Array.Empty<FmodParameterDescription>();
        try
        {
            var rawList = studio.GetParameterDescriptionList();
            var list = new FmodParameterDescription[rawList.Length];
            for (var i = 0; i < rawList.Length; i++)
            {
                list[i] = new FmodParameterDescription(rawList[i]);
            }
            return list;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to get global parameter descriptions: {ex.Message}");
            return Array.Empty<FmodParameterDescription>();
        }
    }
}
