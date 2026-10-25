using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Addons.FmodGD.Interop;
using Godot;
using Godot.Collections;
using Array = System.Array;
using FileAccess = Godot.FileAccess;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Loads banks specified in the inspector when entering the scene tree and unloads when exiting.
/// </summary>
[Tool]
[GlobalClass]
[Icon("res://addons/FmodGD/icons/FmodBank.svg")]
public partial class FmodBankLoader : Node
{
    [Signal]
    public delegate void AllBanksLoadedEventHandler();

    [Signal]
    public delegate void BankLoadedEventHandler(string bankPath);

    private static readonly StringName PropBankPaths = "bank_paths";
    private static readonly StringName PropBankGuids = "bank_guids";
    private static readonly StringName PropBankPathsAlt = "BankPaths";
    private static readonly StringName PropBankGuidsAlt = "BankGuids";

    private readonly HashSet<string> _loadedBankPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pendingAsyncLoads = new(StringComparer.OrdinalIgnoreCase);

    private string[] _bankGuids = [];
    private string[] _bankPaths = [];

    [Export] public bool LoadAsync { get; set; }
    [Export] public bool PreloadSamples { get; set; }

    /// <summary>
    ///     True if all configured banks have completed loading.
    /// </summary>
    public bool AreAllBanksLoaded => _pendingAsyncLoads.Count == 0 && _loadedBankPaths.Count > 0;

    /// <summary>
    ///     Paths of banks currently loaded by this loader.
    /// </summary>
    public IReadOnlyCollection<string> LoadedBankPaths => _loadedBankPaths;

    /// <summary>
    ///     Stored paths of the banks. Serialized in the scene .tscn file.
    /// </summary>
    public string[] BankPaths
    {
        get => _bankPaths;
        set => SetBankPaths(value);
    }

    /// <summary>
    ///     Stored GUIDs of the banks. Serialized in the scene .tscn file.
    /// </summary>
    public string[] BankGuids
    {
        get => _bankGuids;
        set => SetBankGuids(value);
    }

    public override void _EnterTree()
    {
        if (Engine.IsEditorHint()) return;
        LoadBanks();
    }

    public override void _ExitTree()
    {
        if (Engine.IsEditorHint()) return;
        UnloadBanks();
    }

    /// <summary>
    ///     Loads all configured banks immediately (or asynchronously if <see cref="LoadAsync" /> is enabled).
    /// </summary>
    public void LoadBanks()
    {
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
        {
            FmodDiagnostics.LogError("FmodServer instance not initialized. Unable to load banks.", this);
            return;
        }

        FmodServer.Instance.BankLoaded -= OnServerBankLoaded;
        FmodServer.Instance.BankLoaded += OnServerBankLoaded;

        _pendingAsyncLoads.Clear();

        for (var i = 0; i < Math.Max(_bankPaths.Length, _bankGuids.Length); i++)
        {
            var pathStr = i < _bankPaths.Length ? _bankPaths[i] : "";
            var guidStr = i < _bankGuids.Length ? _bankGuids[i] : "";

            if (string.IsNullOrWhiteSpace(pathStr) && string.IsNullOrWhiteSpace(guidStr)) continue;

            var filePath = ResolveBankPath(pathStr, guidStr);
            var bankDisplayName = !string.IsNullOrWhiteSpace(pathStr) ? pathStr : guidStr;

            if (filePath == null)
            {
                FmodDiagnostics.LogError(
                    $"Could not find the file for bank '{bankDisplayName}' (GUID: {guidStr})", this);
                continue;
            }

            try
            {
                var loadResult = LoadAsync
                    ? FmodServer.Banks.LoadAsync(filePath, PreloadSamples)
                    : FmodServer.Banks.Load(filePath, PreloadSamples);

                if (loadResult == Fmod.Result.Ok)
                {
                    _loadedBankPaths.Add(filePath);

                    if (!LoadAsync)
                        EmitSignal(SignalName.BankLoaded, filePath);
                    else if (FmodServer.Banks.Has(filePath))
                        Callable.From(() =>
                        {
                            if (IsInstanceValid(this))
                                EmitSignal(SignalName.BankLoaded, filePath);
                        }).CallDeferred();
                    else
                        _pendingAsyncLoads.Add(filePath);
                }
                else
                {
                    FmodDiagnostics.LogError(
                        $"Failed to load bank '{bankDisplayName}' from '{filePath}': {Fmod.ErrorString(loadResult)}",
                        this);
                }
            }
            catch (Exception ex)
            {
                FmodDiagnostics.LogError($"Exception loading bank '{bankDisplayName}': {ex.Message}", this);
            }
        }

        if (_pendingAsyncLoads.Count == 0 && _loadedBankPaths.Count > 0)
        {
            if (LoadAsync)
                Callable.From(() =>
                {
                    if (IsInstanceValid(this))
                        EmitSignal(SignalName.AllBanksLoaded);
                }).CallDeferred();
            else
                EmitSignal(SignalName.AllBanksLoaded);
        }
    }

    /// <summary>
    ///     Unloads all banks loaded by this loader.
    /// </summary>
    public void UnloadBanks()
    {
        if (FmodServer.Instance != null)
        {
            FmodServer.Instance.BankLoaded -= OnServerBankLoaded;

            if (FmodServer.Instance.IsInitialized)
                foreach (var path in _loadedBankPaths)
                {
                    FmodDiagnostics.Log($"[{Name}] Unloading bank from '{path}'...", this);
                    FmodServer.Banks.Unload(path);
                }
        }

        _loadedBankPaths.Clear();
        _pendingAsyncLoads.Clear();
    }

    /// <summary>
    ///     Asynchronously waits until all banks in this loader have finished loading.
    ///     Returns immediately if banks are already loaded or if no banks are assigned.
    /// </summary>
    public async Task WaitForLoadedAsync()
    {
        var count = Math.Max(_bankPaths.Length, _bankGuids.Length);
        if (count == 0 || AreAllBanksLoaded) return;

        await ToSignal(this, SignalName.AllBanksLoaded);
    }

    private void OnServerBankLoaded(string bankPath)
    {
        if (!_loadedBankPaths.Contains(bankPath)) return;

        EmitSignal(SignalName.BankLoaded, bankPath);

        if (_pendingAsyncLoads.Remove(bankPath) && _pendingAsyncLoads.Count == 0) EmitSignal(SignalName.AllBanksLoaded);
    }

    private static string? ResolveBankPath(string path, string guid)
    {
        string? resolved = null;

        if (FmodServer.HasInstance)
        {
            if (!string.IsNullOrWhiteSpace(guid))
                resolved = FmodServer.Banks.ResolvePath(guid);

            if (resolved == null && !string.IsNullOrWhiteSpace(path))
                resolved = FmodServer.Banks.ResolvePath(path);
        }

        if (resolved != null) return resolved;
        var displayName = !string.IsNullOrWhiteSpace(path) ? path : guid;
        if (string.IsNullOrWhiteSpace(displayName)) return resolved;
        var cleanName = FmodBankManager.CleanBankName(displayName);
        var banksBase = FmodServerConfig.BanksPath.TrimEnd('/');
        var testPath = $"{banksBase}/{cleanName}.bank";
        if (FileAccess.FileExists(testPath) || File.Exists(ProjectSettings.GlobalizePath(testPath)))
            resolved = testPath;
        else if (FileAccess.FileExists(displayName) || File.Exists(ProjectSettings.GlobalizePath(displayName)))
            resolved = displayName;

        return resolved;
    }

    public void AddBank(string bankPath)
    {
        if (string.IsNullOrWhiteSpace(bankPath)) return;
        var list = new List<string>(_bankPaths) { bankPath };
        BankPaths = list.ToArray();
    }

    public void RemoveBank(string bankPath)
    {
        if (string.IsNullOrWhiteSpace(bankPath)) return;
        var list = new List<string>(_bankPaths);
        list.Remove(bankPath);
        BankPaths = list.ToArray();
    }

    public void ClearBanks()
    {
        BankPaths = [];
        BankGuids = [];
    }

    public override Array<Dictionary> _GetPropertyList()
    {
        return
        [
            new Dictionary
            {
                { "name", PropBankPaths },
                { "type", (int)Variant.Type.PackedStringArray },
                { "usage", (int)(PropertyUsageFlags.Storage | PropertyUsageFlags.Editor) }
            },

            new Dictionary
            {
                { "name", PropBankGuids },
                { "type", (int)Variant.Type.PackedStringArray },
                { "usage", (int)(PropertyUsageFlags.Storage | PropertyUsageFlags.Editor | PropertyUsageFlags.ReadOnly) }
            }
        ];
    }

    public override Variant _Get(StringName property)
    {
        if (property == PropBankPaths || property == PropBankPathsAlt)
        {
            if (_bankPaths.Length > 0)
                return _bankPaths;
            if (_bankGuids.Length == 0)
                return Array.Empty<string>();

            var paths = new List<string>();
            foreach (var guidStr in _bankGuids)
            {
                if (string.IsNullOrWhiteSpace(guidStr))
                {
                    paths.Add("");
                    continue;
                }

                if (FmodServer.Instance != null && FmodServer.Instance.IsInitialized &&
                    Fmod.Guid.TryParse(guidStr, out var fmodGuid))
                    try
                    {
                        var path = FmodServer.Instance.FmodStudioSystem.LookUpPath(fmodGuid);
                        paths.Add(path);
                        continue;
                    }
                    catch
                    {
                        // Fallback to raw GUID if string lookup fails
                    }

                paths.Add(guidStr);
            }

            return paths.ToArray();
        }

        if (property == PropBankGuids || property == PropBankGuidsAlt)
            return _bankGuids;

        return default;
    }

    public override bool _Set(StringName property, Variant value)
    {
        if (property == PropBankPaths || property == PropBankPathsAlt)
        {
            SetBankPaths(value.AsStringArray());
            return true;
        }

        if (property == PropBankGuids || property == PropBankGuidsAlt)
        {
            SetBankGuids(value.AsStringArray());
            return true;
        }

        return false;
    }

    private void SetBankPaths(string[] paths)
    {
        _bankPaths = paths;

        // If no GUIDs are set yet and server is initialized, derive valid GUIDs where possible
        if (_bankGuids.Length == 0 && _bankPaths.Length > 0 &&
            FmodServer.Instance != null && FmodServer.Instance.IsInitialized)
        {
            var guids = new string[_bankPaths.Length];
            for (var i = 0; i < _bankPaths.Length; i++)
            {
                var p = _bankPaths[i];
                if (string.IsNullOrWhiteSpace(p))
                {
                    guids[i] = "";
                    continue;
                }

                if (p.StartsWith('{') && p.EndsWith('}'))
                {
                    guids[i] = p;
                    continue;
                }

                try
                {
                    var cleanName = FmodBankManager.CleanBankName(p);
                    var guid = FmodServer.Instance.FmodStudioSystem.LookupId("bank:/" + cleanName);
                    guids[i] = guid.ToFormattedString();
                }
                catch
                {
                    guids[i] = "";
                }
            }

            _bankGuids = guids;
        }

        NotifyPropertyListChanged();
        UpdateConfigurationWarnings();
    }

    private void SetBankGuids(string[] guids)
    {
        _bankGuids = guids;

        // If no paths are set yet and server is initialized, derive paths from GUIDs
        if (_bankPaths.Length == 0 && _bankGuids.Length > 0 &&
            FmodServer.Instance != null && FmodServer.Instance.IsInitialized)
        {
            var paths = new string[_bankGuids.Length];
            for (var i = 0; i < _bankGuids.Length; i++)
            {
                var g = _bankGuids[i];
                if (!string.IsNullOrWhiteSpace(g) && Fmod.Guid.TryParse(g, out var fmodGuid))
                    try
                    {
                        paths[i] = FmodServer.Instance.FmodStudioSystem.LookUpPath(fmodGuid);
                        continue;
                    }
                    catch
                    {
                        // ignored
                    }

                paths[i] = "";
            }

            _bankPaths = paths;
        }

        NotifyPropertyListChanged();
        UpdateConfigurationWarnings();
    }

    public override string[] _GetConfigurationWarnings()
    {
        var count = Math.Max(_bankPaths.Length, _bankGuids.Length);
        if (count == 0)
            return ["No banks have been assigned to this loader. Add at least one bank to load."];

        var warnings = new List<string>();
        var hasAny = false;

        for (var i = 0; i < count; i++)
        {
            var p = i < _bankPaths.Length ? _bankPaths[i] : "";
            var g = i < _bankGuids.Length ? _bankGuids[i] : "";

            if (string.IsNullOrWhiteSpace(p) && string.IsNullOrWhiteSpace(g)) continue;
            hasAny = true;

            var resolved = ResolveBankPath(p, g);
            if (resolved != null) continue;
            var displayName = !string.IsNullOrWhiteSpace(p) ? p : g;
            warnings.Add(
                $"Bank '{displayName}' could not be resolved to a physical file on disk. Verify that banks have been built in FMOD Studio.");
        }

        return !hasAny
            ? ["No banks have been assigned to this loader. Add at least one bank to load."]
            : [.. warnings];
    }
}
