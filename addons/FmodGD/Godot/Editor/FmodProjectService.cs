#if TOOLS
using System;
using System.Collections.Generic;
using System.IO;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Immutable metadata snapshot for an FMOD Studio event description.
/// </summary>
public readonly record struct FmodEventMetadata(
    string Path,
    Fmod.Guid Guid,
    // ReSharper disable once NotAccessedPositionalProperty.Global
    string[] PathParts,
    string EventName,
    string BankName,
    FmodEventDescription? Description
);

/// <summary>
///     Metadata snapshot for an FMOD Bank and its loaded events.
/// </summary>
public readonly record struct FmodBankMetadata(
    string Path,
    Fmod.Guid Guid,
    string BankName,
    // ReSharper disable once NotAccessedPositionalProperty.Global
    IReadOnlyList<FmodEventMetadata> Events
);

/// <summary>
///     Lightweight bank metadata used for bank picking and references.
/// </summary>
public readonly record struct FmodBankInfo(
    string Name, // e.g. "Effects"
    string Path, // e.g. "bank:/Effects"
    string Guid, // e.g. "{756b63d8-3498-4101-a8aa-bd69e4e137cd}"
    string FilePath, // e.g. "res://FMODStudioProject/Build/Desktop/Effects.bank"
    long FileSizeBytes, // file size on disk in bytes
    int EventCount // number of events contained in this bank
);

/// <summary>
///     Metadata snapshot for an FMOD event or global parameter description.
/// </summary>
public readonly record struct FmodParameterMetadata(
    string Name,
    string Id,
    float Minimum,
    float Maximum,
    float DefaultValue,
    string TypeString,
    bool IsGlobal,
    bool IsDiscrete,
    bool IsLabeled,
    IReadOnlyList<string> Labels,
    string EventPath = ""
);

/// <summary>
///     Centralized service for querying and parsing FMOD Studio project assets (banks, events, parameters).
///     Shared between FmodProjectExplorer and FmodEventPickerPopup.
/// </summary>
public static class FmodProjectService
{
    private static readonly System.Threading.Lock _cacheLock = new();
    private static List<FmodBankInfo>? _cachedBanks;
    private static List<FmodEventMetadata>? _cachedEvents;
    private static List<FmodBankMetadata>? _cachedBankHierarchy;
    private static List<FmodParameterMetadata>? _cachedGlobalParams;
    private static List<FmodParameterMetadata>? _cachedProjectParams;
    private static Dictionary<string, string>? _eventToBankMap;
    private static List<string>? _cachedBuses;
    private static List<string>? _cachedVcas;

    static FmodProjectService()
    {
        FmodServer.BanksReloaded += InvalidateCache;
    }

    /// <summary>
    ///     Clears all cached metadata, forcing subsequent queries to re-read from FMOD and disk.
    ///     Automatically called whenever FmodServer.BanksReloaded is fired.
    /// </summary>
    public static void InvalidateCache()
    {
        lock (_cacheLock)
        {
            _cachedBanks = null;
            _cachedEvents = null;
            _cachedBankHierarchy = null;
            _cachedGlobalParams = null;
            _cachedProjectParams = null;
            _eventToBankMap = null;
            _cachedBuses = null;
            _cachedVcas = null;
        }
    }

    /// <summary>
    ///     Resolves the containing bank name for an event path or GUID.
    ///     E.g. "event:/Player/Movement/Jump" -> "Effects".
    /// </summary>
    public static string GetBankNameForEvent(string? pathOrGuid)
    {
        if (string.IsNullOrEmpty(pathOrGuid)) return "";

        lock (_cacheLock)
        {
            if (_eventToBankMap == null)
            {
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var events = GetAllEvents();
                foreach (var ev in events)
                {
                    if (!string.IsNullOrEmpty(ev.Path))
                        map[ev.Path] = ev.BankName;
                    var guidStr = ev.Guid.ToFormattedString();
                    if (!string.IsNullOrEmpty(guidStr))
                        map[guidStr] = ev.BankName;
                }

                _eventToBankMap = map;
            }

            if (_eventToBankMap.TryGetValue(pathOrGuid, out var bankName))
                return bankName;
        }

        return "";
    }

    /// <summary>
    ///     Parses an FMOD event path into a clean relative path, folder parts, and event leaf name.
    ///     E.g. "event:/Weapons/Guns/Pistol" -> ("Weapons/Guns/Pistol", ["Weapons", "Guns", "Pistol"], "Pistol").
    /// </summary>
    public static (string CleanPath, string[] Parts, string Name) ParseEventPath(string eventPath)
    {
        if (string.IsNullOrEmpty(eventPath))
            return ("", Array.Empty<string>(), "");

        var clean = eventPath;
        if (clean.Contains(":/"))
            clean = clean[(clean.IndexOf(":/", StringComparison.Ordinal) + 2)..];
        if (clean.StartsWith('/'))
            clean = clean[1..];

        var parts = clean.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var name = parts.Length > 0 ? parts[^1] : clean;
        return (clean, parts, name);
    }

    /// <summary>
    ///     Extracts a clean bank name from an FMOD bank path, file path, or GUID.
    ///     E.g. "bank:/Effects" -> "Effects", "res://.../Effects.bank" -> "Effects", "Effects" -> "Effects".
    /// </summary>
    public static string CleanBankName(string? pathOrName)
    {
        return FmodBankManager.CleanBankName(pathOrName);
    }

    /// <summary>
    ///     Resolves a bank path, file name, or GUID to its standardized "bank:/Name" path and GUID.
    /// </summary>
    public static (string Path, string Guid) ResolveBank(string? pathOrGuid)
    {
        if (string.IsNullOrEmpty(pathOrGuid))
            return ("", "");

        // If it's a GUID string
        if (pathOrGuid.StartsWith('{') && pathOrGuid.EndsWith('}'))
        {
            if (FmodServer.Instance != null && FmodServer.Instance.IsInitialized)
                try
                {
                    if (Fmod.Guid.TryParse(pathOrGuid, out var fmodGuid))
                    {
                        var p = FmodServer.Instance.FmodStudioSystem.LookUpPath(fmodGuid);
                        if (!string.IsNullOrEmpty(p))
                            return (p, pathOrGuid);
                    }
                }
                catch (FmodException)
                {
                }

            return ("", pathOrGuid);
        }

        var cleanName = CleanBankName(pathOrGuid);
        var formattedPath = "bank:/" + cleanName;
        var guidStr = "";

        if (FmodServer.Instance != null && FmodServer.Instance.IsInitialized)
            try
            {
                var guid = FmodServer.Instance.FmodStudioSystem.LookupId(formattedPath);
                guidStr = guid.ToFormattedString();
            }
            catch (FmodException)
            {
            }

        return (formattedPath, guidStr);
    }

    /// <summary>
    ///     Discovers all available FMOD banks across loaded memory and the BanksPath directory.
    ///     Excludes .strings.bank files.
    /// </summary>
    public static List<FmodBankInfo> GetAllBanks()
    {
        lock (_cacheLock)
        {
            if (_cachedBanks != null)
                return [.. _cachedBanks];
        }

        var result = new List<FmodBankInfo>();
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return result;

        var loadedBankDict = new Dictionary<string, (Fmod.Guid Guid, int EventCount)>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var loadedBanks = FmodServer.Instance.FmodStudioSystem.GetBankList();
            foreach (var bank in loadedBanks)
            {
                var count = 0;
                var p = bank.Path;
                var id = bank.Id;
                try
                {
                    count = bank.EventList.Length;
                }
                catch (FmodException)
                {
                }

                var name = CleanBankName(p);
                if (!string.IsNullOrEmpty(name) && !name.Contains(".strings", StringComparison.OrdinalIgnoreCase))
                    loadedBankDict[name] = (id, count);
            }
        }
        catch (FmodException)
        {
        }

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Scan BanksPath directory on disk
        var banksDir = ProjectSettings.GlobalizePath(FmodServer.Instance.BanksPath);
        if (Directory.Exists(banksDir))
            foreach (var filePath in Directory.EnumerateFiles(banksDir, "*.bank"))
            {
                var fileName = Path.GetFileName(filePath);
                if (fileName.Contains(".strings", StringComparison.OrdinalIgnoreCase))
                    continue;

                var bankName = Path.GetFileNameWithoutExtension(filePath);
                if (!seenNames.Add(bankName))
                    continue;

                var bankPath = "bank:/" + bankName;
                var fileInfo = new FileInfo(filePath);
                var size = fileInfo.Length;

                var guidStr = "";
                var eventCount = 0;

                if (loadedBankDict.TryGetValue(bankName, out var loadedInfo))
                {
                    guidStr = loadedInfo.Guid.ToFormattedString();
                    eventCount = loadedInfo.EventCount;
                }
                else
                {
                    try
                    {
                        var id = FmodServer.Instance.FmodStudioSystem.LookupId(bankPath);
                        guidStr = id.ToFormattedString();
                    }
                    catch (FmodException)
                    {
                    }
                }

                var relPath = filePath.StartsWith(ProjectSettings.GlobalizePath("res://"))
                    ? "res://" + Path.GetRelativePath(ProjectSettings.GlobalizePath("res://"), filePath)
                        .Replace('\\', '/')
                    : filePath;

                result.Add(new FmodBankInfo(bankName, bankPath, guidStr, relPath, size, eventCount));
            }

        // 2. Include any loaded banks that weren't found on disk in BanksPath
        foreach (var (name, info) in loadedBankDict)
        {
            if (name.Contains(".strings", StringComparison.OrdinalIgnoreCase))
                continue;

            if (seenNames.Add(name))
            {
                var bankPath = "bank:/" + name;
                result.Add(new FmodBankInfo(name, bankPath, info.Guid.ToFormattedString(), "", 0, info.EventCount));
            }
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        lock (_cacheLock)
        {
            _cachedBanks = new List<FmodBankInfo>(result);
        }

        return result;
    }

    /// <summary>
    ///     Queries all currently loaded banks and returns a flat, deduplicated list of all available events.
    ///     Used by FmodEventPickerPopup and code generators.
    /// </summary>
    public static List<FmodEventMetadata> GetAllEvents()
    {
        lock (_cacheLock)
        {
            if (_cachedEvents != null)
                return new List<FmodEventMetadata>(_cachedEvents);
        }

        var result = new List<FmodEventMetadata>();
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return result;

        FmodBank[] banks;
        try
        {
            banks = FmodServer.Instance.FmodStudioSystem.GetBankList();
        }
        catch
        {
            return result;
        }

        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var bank in banks)
        {
            var bankPath = "";
            try
            {
                bankPath = bank.Path;
            }
            catch (FmodException)
            {
            }

            var bankName = string.IsNullOrEmpty(bankPath) ? "Bank (No Path)" : Path.GetFileName(bankPath);

            FmodEventDescription[] events;
            try
            {
                events = bank.EventList;
            }
            catch
            {
                continue;
            }

            foreach (var ev in events)
            {
                string path;
                Fmod.Guid guid;
                try
                {
                    path = ev.Path;
                    guid = ev.Id;
                }
                catch
                {
                    continue;
                }

                if (string.IsNullOrEmpty(path))
                    continue;

                if (!seenPaths.Add(path))
                    continue;

                var (_, parts, name) = ParseEventPath(path);
                result.Add(new FmodEventMetadata(
                    path,
                    guid,
                    parts,
                    name,
                    bankName,
                    ev
                ));
            }
        }

        lock (_cacheLock)
        {
            _cachedEvents = new List<FmodEventMetadata>(result);
        }

        return result;
    }

    /// <summary>
    ///     Queries all currently loaded banks and returns their hierarchical bank structure and events.
    ///     Used by FmodProjectExplorer.
    /// </summary>
    public static List<FmodBankMetadata> GetBankHierarchy()
    {
        lock (_cacheLock)
        {
            if (_cachedBankHierarchy != null)
                return new List<FmodBankMetadata>(_cachedBankHierarchy);
        }

        var result = new List<FmodBankMetadata>();
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return result;

        FmodBank[] banks;
        try
        {
            banks = FmodServer.Instance.FmodStudioSystem.GetBankList();
        }
        catch
        {
            return result;
        }

        foreach (var bank in banks)
        {
            string bankPath;
            Fmod.Guid bankGuid;
            try
            {
                bankPath = bank.Path;
                bankGuid = bank.Id;
            }
            catch
            {
                continue;
            }

            var bankName = string.IsNullOrEmpty(bankPath) ? "Bank (No Path)" : Path.GetFileName(bankPath);

            var bankEvents = new List<FmodEventMetadata>();
            FmodEventDescription[] events;
            try
            {
                events = bank.EventList;
            }
            catch
            {
                events = Array.Empty<FmodEventDescription>();
            }

            foreach (var ev in events)
            {
                string path;
                Fmod.Guid guid;
                try
                {
                    path = ev.Path;
                    guid = ev.Id;
                }
                catch
                {
                    continue;
                }

                if (string.IsNullOrEmpty(path))
                    continue;

                var (_, parts, name) = ParseEventPath(path);
                bankEvents.Add(new FmodEventMetadata(
                    path,
                    guid,
                    parts,
                    name,
                    bankName,
                    ev
                ));
            }

            result.Add(new FmodBankMetadata(
                bankPath,
                bankGuid,
                bankName,
                bankEvents
            ));
        }

        lock (_cacheLock)
        {
            _cachedBankHierarchy = new List<FmodBankMetadata>(result);
        }

        return result;
    }

    /// <summary>
    ///     Safely extracts all parameter descriptions, ranges, types, and labels for a given event.
    /// </summary>
    public static List<FmodParameterMetadata> GetEventParameters(FmodEventDescription? ev, string eventPath = "")
    {
        var result = new List<FmodParameterMetadata>();
        if (ev == null || !ev.IsValid)
            return result;

        try
        {
            var paramCount = ev.ParameterDescriptionCount;
            for (var i = 0; i < paramCount; i++)
            {
                var paramDesc = ev.GetParameterDescriptionByIndex(i);
                var labels = new List<string>();
                if (paramDesc.IsLabeled)
                    for (var labelIdx = 0; labelIdx <= (int)paramDesc.Maximum; labelIdx++)
                        try
                        {
                            var labelName = ev.GetParameterLabelByIndex(i, labelIdx);
                            labels.Add(labelName);
                        }
                        catch
                        {
                            // ignore
                        }

                var typeStr = paramDesc.IsLabeled ? "Labeled"
                    : paramDesc.IsDiscrete ? "Discrete"
                    : paramDesc.Type != Fmod.Studio.ParameterType.GameControlled ? paramDesc.Type.ToString()
                    : "Continuous";

                if (paramDesc.IsGlobal)
                    typeStr += " (Global)";

                result.Add(new FmodParameterMetadata(
                    paramDesc.Name,
                    $"{paramDesc.Id.Data1:x8}{paramDesc.Id.Data2:x8}",
                    paramDesc.Minimum,
                    paramDesc.Maximum,
                    paramDesc.DefaultValue,
                    typeStr,
                    paramDesc.IsGlobal,
                    paramDesc.IsDiscrete,
                    paramDesc.IsLabeled,
                    labels,
                    eventPath
                ));
            }
        }
        catch
        {
            // ignore
        }

        return result;
    }

    /// <summary>
    ///     Safely extracts parameter descriptions for an event identified by path or GUID.
    /// </summary>
    public static List<FmodParameterMetadata> GetEventParameters(string eventPathOrGuid)
    {
        if (string.IsNullOrEmpty(eventPathOrGuid) || FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return new List<FmodParameterMetadata>();

        try
        {
            var res = FmodServer.Cache.GetEventDescription(eventPathOrGuid, out var desc);
            if (res == Fmod.Result.Ok) return GetEventParameters(desc, eventPathOrGuid);
        }
        catch (FmodException)
        {
        }

        return new List<FmodParameterMetadata>();
    }

    /// <summary>
    ///     Queries all global system parameters loaded in the FMOD Studio System.
    /// </summary>
    public static List<FmodParameterMetadata> GetAllGlobalParameters()
    {
        lock (_cacheLock)
        {
            if (_cachedGlobalParams != null)
                return new List<FmodParameterMetadata>(_cachedGlobalParams);
        }

        var result = new List<FmodParameterMetadata>();
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return result;

        try
        {
            var globalDescs = FmodServer.Parameters.GetAllDescriptions();
            foreach (var paramDesc in globalDescs)
            {
                var labels = new List<string>();
                if (paramDesc.IsLabeled)
                    for (var labelIdx = 0; labelIdx <= (int)paramDesc.Maximum; labelIdx++)
                        try
                        {
                            var labelName =
                                FmodServer.Instance.FmodStudioSystem.GetParameterLabelById(paramDesc.Id, labelIdx);
                            labels.Add(labelName);
                        }
                        catch (FmodException)
                        {
                        }

                var typeStr = paramDesc.IsLabeled ? "Labeled"
                    : paramDesc.IsDiscrete ? "Discrete"
                    : paramDesc.Type != Fmod.Studio.ParameterType.GameControlled ? paramDesc.Type.ToString()
                    : "Continuous";

                result.Add(new FmodParameterMetadata(
                    paramDesc.Name,
                    $"{paramDesc.Id.Data1:x8}{paramDesc.Id.Data2:x8}",
                    paramDesc.Minimum,
                    paramDesc.Maximum,
                    paramDesc.DefaultValue,
                    typeStr + " (Global)",
                    true,
                    paramDesc.IsDiscrete,
                    paramDesc.IsLabeled,
                    labels
                ));
            }
        }
        catch (FmodException)
        {
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        lock (_cacheLock)
        {
            _cachedGlobalParams = new List<FmodParameterMetadata>(result);
        }

        return result;
    }

    /// <summary>
    ///     Collects all unique parameters in the project (both global parameters and event parameters across all events).
    /// </summary>
    public static List<FmodParameterMetadata> GetAllProjectParameters()
    {
        lock (_cacheLock)
        {
            if (_cachedProjectParams != null)
                return new List<FmodParameterMetadata>(_cachedProjectParams);
        }

        var result = new List<FmodParameterMetadata>();
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return result;

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Add all global parameters first
        var globals = GetAllGlobalParameters();
        foreach (var g in globals)
            if (seenNames.Add(g.Name))
                result.Add(g);

        // 2. Add parameters from all loaded events
        var events = GetAllEvents();
        foreach (var ev in events)
        {
            if (ev.Description == null) continue;
            var eventParams = GetEventParameters(ev.Description, ev.Path);
            foreach (var p in eventParams)
                if (seenNames.Add(p.Name))
                    result.Add(p);
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        lock (_cacheLock)
        {
            _cachedProjectParams = new List<FmodParameterMetadata>(result);
        }

        return result;
    }

    /// <summary>
    ///     Resolves a parameter by name or ID, checking event context if provided, then global parameters.
    /// </summary>
    public static FmodParameterMetadata? ResolveParameter(string nameOrId, string? eventPath = null)
    {
        if (string.IsNullOrEmpty(nameOrId) || FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return null;

        // 1. Check event parameters if eventPath is provided
        if (!string.IsNullOrEmpty(eventPath))
        {
            var eventParams = GetEventParameters(eventPath);
            foreach (var p in eventParams)
                if (string.Equals(p.Name, nameOrId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.Id, nameOrId, StringComparison.OrdinalIgnoreCase))
                    return p;
        }

        // 2. Check global parameters
        var globals = GetAllGlobalParameters();
        foreach (var g in globals)
            if (string.Equals(g.Name, nameOrId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(g.Id, nameOrId, StringComparison.OrdinalIgnoreCase))
                return g;

        // 3. Fallback to any project parameter
        var all = GetAllProjectParameters();
        foreach (var p in all)
            if (string.Equals(p.Name, nameOrId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Id, nameOrId, StringComparison.OrdinalIgnoreCase))
                return p;

        return null;
    }

    /// <summary>
    ///     Queries all unique bus paths across all loaded banks.
    /// </summary>
    public static List<string> GetAllBuses()
    {
        return GetCachedBankPaths(ref _cachedBuses, b => b.BusList, x => x.Path);
    }

    /// <summary>
    ///     Queries all unique VCA paths across all loaded banks.
    /// </summary>
    public static List<string> GetAllVcas()
    {
        return GetCachedBankPaths(ref _cachedVcas, b => b.VcaList, x => x.Path);
    }

    private static List<string> GetCachedBankPaths<T>(ref List<string>? cache, Func<FmodBank, T[]> getItems,
        Func<T, string> getPath)
    {
        lock (_cacheLock)
        {
            if (cache != null)
                return new List<string>(cache);
        }

        var result = new List<string>();
        if (FmodServer.Instance != null && FmodServer.Instance.IsInitialized)
            try
            {
                var banks = FmodServer.Instance.FmodStudioSystem.GetBankList();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var bank in banks)
                    try
                    {
                        foreach (var item in getItems(bank))
                            try
                            {
                                var path = getPath(item);
                                if (!string.IsNullOrEmpty(path) && seen.Add(path))
                                    result.Add(path);
                            }
                            catch (FmodException)
                            {
                            }
                    }
                    catch (FmodException)
                    {
                    }

                result.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch (FmodException)
            {
            }

        lock (_cacheLock)
        {
            cache = new List<string>(result);
        }

        return result;
    }
}
#endif