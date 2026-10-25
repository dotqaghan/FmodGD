using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;
using FileAccess = Godot.FileAccess;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Manages FMOD Studio bank loading, reference counting, non-blocking async loads,
///     deferred unloads, and bank file path resolution.
/// </summary>
public sealed class FmodBankManager(Func<FmodStudioSystem?> studioProvider)
{
    private readonly Dictionary<string, (FmodBank Bank, int RefCount)> _bankRegistry = new();
    private readonly Dictionary<string, (FmodBank Bank, string RawPath, bool LoadSamples)> _loadingBanks = new();
    private readonly Lock _lock = new();
    private readonly HashSet<string> _persistentBanks = [];
    private readonly List<string> _reusableKeys = [];
    private readonly Dictionary<string, int> _unloadQueue = new();

    private string? _encryptionKey;

    private FmodStudioSystem? Studio => studioProvider();

    public string BasePath => FmodServerConfig.BanksPath;
    public bool AreMasterBanksLoaded { get; private set; }

    public int LoadedBanksCount
    {
        get
        {
            lock (_lock)
                return _bankRegistry.Count;
        }
    }

    /// <summary>
    ///     Whether any bank metadata or sample data is currently loading in the background.
    /// </summary>
    public bool IsLoading => AnySampleDataLoading();

    /// <summary>
    ///     Blocks until all pending asynchronous bank metadata and sample loading has completed.
    /// </summary>
    public void WaitForAllLoads()
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return;

        while (true)
        {
            bool hasLoadingBanks;
            lock (_lock)
            {
                hasLoadingBanks = _loadingBanks.Count > 0;
            }

            if (!hasLoadingBanks && !AnySampleDataLoading())
                break;

            studio.Update();
            Update();

            try
            {
                studio.FlushCommands();
                studio.FlushSampleLoading();
            }
            catch (FmodException)
            {
            }

            if (!AnySampleDataLoading())
                break;

            Thread.Sleep(1);
        }

        try
        {
            studio.FlushCommands();
            studio.FlushSampleLoading();
        }
        catch (FmodException)
        {
        }
    }

    /// <summary>
    ///     Checks if an FMOD bank is loaded into memory by path or name.
    /// </summary>
    public bool Has(string pathOrName)
    {
        var absolutePath = ResolvePath(pathOrName) ?? pathOrName;
        lock (_lock)
        {
            return _bankRegistry.ContainsKey(absolutePath) || _persistentBanks.Contains(absolutePath);
        }
    }

    /// <summary>
    ///     Enumerates all currently loaded FMOD Bank wrappers from the Studio system.
    /// </summary>
    public IReadOnlyList<FmodBank> GetAll()
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return Array.Empty<FmodBank>();
        try
        {
            return studio.GetBankList();
        }
        catch (FmodException)
        {
            return Array.Empty<FmodBank>();
        }
    }

    /// <summary>
    ///     Enumerates the paths of all currently loaded banks.
    /// </summary>
    public IReadOnlyList<string> GetAllPaths()
    {
        lock (_lock)
        {
            return [.. _bankRegistry.Keys.Concat(_persistentBanks).Distinct(StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>
    ///     Gets or sets the bank encryption key.
    /// </summary>
    public string EncryptionKey
    {
        get => _encryptionKey ?? FmodServerConfig.EncryptionKey;
        set => SetEncryptionKey(value);
    }

    public string CurrentLocale { get; private set; } = FmodServerConfig.DefaultLocale;
    public IReadOnlyList<string> SupportedLocales => FmodServerConfig.Locales;

    private static void TryLoadSampleData(FmodBank bank)
    {
        try
        {
            bank.LoadSampleData();
        }
        catch (FmodException)
        {
        }
    }

    public event Action? Reloaded;

    private void EmitReloaded()
    {
        Reloaded?.Invoke();
    }

    public void Refresh()
    {
        EmitReloaded();
    }

    /// <summary>
    ///     Configures the encryption key used to decode encrypted FMOD Studio banks.
    ///     If Studio is not yet initialized, applies directly to AdvancedSettings.
    ///     If Studio is already initialized, stores the key for subsequent reloads.
    /// </summary>
    private void SetEncryptionKey(string? key)
    {
        _encryptionKey = key;
        var studio = Studio;
        if (studio == null || studio.IsDisposed || studio.IsInitialized) return;
        try
        {
            var adv = studio.AdvancedSettings;
            adv.EncryptionKey = key;
            studio.AdvancedSettings = adv;
        }
        catch (FmodException)
        {
            // FMOD does not allow setting advanced settings after Studio is initialized.
            // Stored _encryptionKey will be applied on subsequent initializations/reloads.
        }
    }

    public event Action<string>? LocaleChanged;

    /// <summary>
    ///     Changes the current active audio locale.
    ///     Unloads any currently loaded localized banks for the previous locale,
    ///     and loads the corresponding localized banks for the new locale.
    /// </summary>
    /// <param name="newLocale">The target locale code (e.g. "ja", "en", "de").</param>
    /// <returns>True if the locale was successfully set (or already active); false on failure.</returns>
    public bool SetLocale(string newLocale)
    {
        if (string.IsNullOrWhiteSpace(newLocale)) return false;
        newLocale = newLocale.Trim();

        if (string.Equals(CurrentLocale, newLocale, StringComparison.OrdinalIgnoreCase))
            return true;

        var oldLocale = CurrentLocale;
        var studio = Studio;
        if (studio == null || studio.IsDisposed)
        {
            CurrentLocale = newLocale;
            LocaleChanged?.Invoke(newLocale);
            return true;
        }

        // 1. Identify loaded localized banks that match oldLocale
        var banksToSwap =
            new List<(string OldPath, string BaseName, string Extension, int RefCount, bool LoadSamples)>();

        lock (_lock)
        {
            var oldSuffix = $"_{oldLocale}.bank";
            var oldStringsSuffix = $"_{oldLocale}.strings.bank";

            foreach (var (path, entry) in _bankRegistry)
            {
                var fileName = Path.GetFileName(path);

                if (fileName.EndsWith(oldStringsSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    var baseName = fileName[..^oldStringsSuffix.Length];
                    var samplesLoaded = entry.Bank.SampleLoadingState == Fmod.Studio.LoadingState.Loaded;
                    banksToSwap.Add((path, baseName, ".strings.bank", entry.RefCount, samplesLoaded));
                }
                else if (fileName.EndsWith(oldSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    var baseName = fileName[..^oldSuffix.Length];
                    var samplesLoaded = entry.Bank.SampleLoadingState == Fmod.Studio.LoadingState.Loaded;
                    banksToSwap.Add((path, baseName, ".bank", entry.RefCount, samplesLoaded));
                }
            }
        }

        // 2. Perform the swap
        foreach (var (oldPath, baseName, ext, refCount, loadSamples) in banksToSwap)
        {
            var dir = Path.GetDirectoryName(oldPath)?.Replace('\\', '/') ?? BasePath.TrimEnd('/');
            var newFileName = $"{baseName}_{newLocale}{ext}";
            var newPath = $"{dir}/{newFileName}";

            Unload(oldPath, true);

            if (FileAccess.FileExists(newPath) || File.Exists(newPath))
            {
                for (var i = 0; i < refCount; i++) Load(newPath, loadSamples);
                FmodDiagnostics.LogInfo($"Swapped localized bank '{Path.GetFileName(oldPath)}' -> '{newFileName}'.");
            }
            else
            {
                FmodDiagnostics.LogWarning($"Localized bank not found for locale '{newLocale}': {newPath}");
            }
        }

        CurrentLocale = newLocale;
        studio.Update();
        LocaleChanged?.Invoke(newLocale);
        EmitReloaded();
        return true;
    }

    /// <summary>
    ///     Extracts a clean bank name from an FMOD bank path, file path, or GUID.
    ///     E.g. "bank:/Effects" -> "Effects", "res://.../Effects.bank" -> "Effects", "Effects" -> "Effects".
    /// </summary>
    public static string CleanBankName(string? pathOrName)
    {
        if (string.IsNullOrEmpty(pathOrName))
            return "";

        var clean = pathOrName;
        if (clean.StartsWith("bank:/", StringComparison.OrdinalIgnoreCase))
            clean = clean["bank:/".Length..];

        if (clean.EndsWith(".bank", StringComparison.OrdinalIgnoreCase))
            clean = clean[..^5];

        if (clean.Contains('/') || clean.Contains('\\'))
            clean = Path.GetFileNameWithoutExtension(clean);

        return clean;
    }

    public string? ResolvePath(string? bankPathOrName)
    {
        if (string.IsNullOrEmpty(bankPathOrName)) return null;

        // 1. Try looking up path from GUID if bankPathOrName is a GUID
        var bankName = "";
        var studio = Studio;
        if (Fmod.Guid.TryParse(bankPathOrName, out var fmodGuid) && studio is { IsDisposed: false })
            try
            {
                var lookedUpPath = studio.LookUpPath(fmodGuid);
                if (!string.IsNullOrEmpty(lookedUpPath)) bankName = lookedUpPath;
            }
            catch (FmodException)
            {
            }

        if (string.IsNullOrEmpty(bankName)) bankName = bankPathOrName;

        // Strip bank:/ prefix
        if (bankName.StartsWith("bank:/", StringComparison.OrdinalIgnoreCase)) bankName = bankName["bank:/".Length..];

        // If path is already an existing virtual or absolute path
        if (FileAccess.FileExists(bankName)) return bankName;

        if (!bankName.EndsWith(".bank", StringComparison.OrdinalIgnoreCase))
        {
            bankName += ".bank";
            if (FileAccess.FileExists(bankName)) return bankName;
        }

        var filename = Path.GetFileName(bankName);

        // Check configured BasePath (res://...)
        var baseBanks = BasePath.TrimEnd('/');
        var pathInBanks = $"{baseBanks}/{filename}";
        if (FileAccess.FileExists(pathInBanks)) return pathInBanks;

        // Check desktop fallback directory
        var fallbackPath = Path.Combine(AppContext.BaseDirectory, "audio", filename).Replace('\\', '/');
        if (FileAccess.FileExists(fallbackPath)) return fallbackPath;

        // Check physical filesystem via GlobalizePath
        var rawGlobal = ProjectSettings.GlobalizePath(pathInBanks);
        if (File.Exists(rawGlobal)) return pathInBanks;

        return null;
    }

    private void LoadBank(string bankPath)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return;

        try
        {
            studio.LoadBankFile(bankPath, Fmod.Studio.LoadBankFlags.Normal);
            lock (_lock)
            {
                _persistentBanks.Add(bankPath);
            }

            FmodDiagnostics.LogInfo($"Loaded bank: {Path.GetFileName(bankPath)}");
        }
        catch (FmodException ex)
        {
            if (ex.Result == Fmod.Result.ErrEventAlreadyLoaded)
                lock (_lock)
                {
                    _persistentBanks.Add(bankPath);
                }
            else
                FmodDiagnostics.LogError($"Failed to load bank {bankPath}: {ex.Message}");
        }
    }

    public void LoadMasterBanks()
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || AreMasterBanksLoaded) return;

        FmodDiagnostics.LogInfo("Loading Master banks");

        var basePath = BasePath.TrimEnd('/');

        // 1. Locate strings bank (prefer localized strings bank if matching CurrentLocale)
        string? stringsPath = null;
        var localizedStrings1 = $"{basePath}/Master_{CurrentLocale}.strings.bank";
        var localizedStrings2 = $"{basePath}/Master.strings_{CurrentLocale}.bank";
        var defaultStrings = $"{basePath}/Master.strings.bank";

        if (FileAccess.FileExists(localizedStrings1))
        {
            stringsPath = localizedStrings1;
        }
        else if (FileAccess.FileExists(localizedStrings2))
        {
            stringsPath = localizedStrings2;
        }
        else if (FileAccess.FileExists(defaultStrings))
        {
            stringsPath = defaultStrings;
        }
        else
        {
            // Scan BasePath using DirAccess for any *.strings.bank
            using var dir = DirAccess.Open(basePath);
            if (dir != null)
                foreach (var file in dir.GetFiles())
                    if (file.EndsWith(".strings.bank", StringComparison.OrdinalIgnoreCase))
                    {
                        stringsPath = $"{basePath}/{file}";
                        break;
                    }
        }

        // Fallback to desktop audio directory if not in BasePath
        if (stringsPath == null)
        {
            var fallbackStrings = Path.Combine(AppContext.BaseDirectory, "audio", "Master.strings.bank")
                .Replace('\\', '/');
            if (FileAccess.FileExists(fallbackStrings))
            {
                stringsPath = fallbackStrings;
                basePath = Path.GetDirectoryName(fallbackStrings)?.Replace('\\', '/') ?? basePath;
            }
        }

        if (stringsPath != null && FileAccess.FileExists(stringsPath))
            LoadBank(stringsPath);
        else
            FmodDiagnostics.LogWarning(
                $"Master.strings.bank not found in '{basePath}'. Event path lookups will fail!");

        // 2. Locate master bank
        string? masterPath = null;
        if (stringsPath != null)
        {
            var masterFileName = Path.GetFileName(stringsPath).Replace(".strings.bank", ".bank");
            var candidateMaster = $"{basePath}/{masterFileName}";
            if (FileAccess.FileExists(candidateMaster)) masterPath = candidateMaster;
        }

        if (masterPath == null)
        {
            var defaultMaster = $"{basePath}/Master.bank";
            if (FileAccess.FileExists(defaultMaster)) masterPath = defaultMaster;
        }

        if (masterPath != null && FileAccess.FileExists(masterPath))
        {
            LoadBank(masterPath);

            // Optional companion assets bank (e.g. Master.assets.bank)
            var assetsPath = masterPath.Replace(".bank", ".assets.bank");
            if (FileAccess.FileExists(assetsPath)) LoadBank(assetsPath);
        }
        else
        {
            FmodDiagnostics.LogWarning(
                $"Master bank could not be loaded from '{basePath}'. Sound playback will fail until banks are built in FMOD Studio.");
        }

        studio.Update();
        lock (_lock)
        {
            if (masterPath != null && _persistentBanks.Contains(masterPath))
            {
                AreMasterBanksLoaded = true;
                FmodDiagnostics.LogInfo("Master banks loaded successfully. System updated.");
            }
            else
            {
                AreMasterBanksLoaded = false;
            }
        }
    }

    public void LoadAllBanks()
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed || AreMasterBanksLoaded) return;

        FmodDiagnostics.LogInfo("Loading all banks");

        var basePath = BasePath.TrimEnd('/');
        var dir = DirAccess.Open(basePath);
        if (dir == null)
        {
            var fallback = Path.Combine(AppContext.BaseDirectory, "audio").Replace('\\', '/');
            dir = DirAccess.Open(fallback);
            if (dir == null)
            {
                FmodDiagnostics.LogInfo(
                    $"Banks directory not found: {basePath} (and fallback {fallback} also not found)");
                return;
            }

            basePath = fallback;
        }

        using (dir)
        {
            var files = dir.GetFiles();

            // Load strings banks first
            foreach (var file in files)
                if (file.EndsWith(".strings.bank", StringComparison.OrdinalIgnoreCase))
                    LoadBank($"{basePath}/{file}");

            // Load all other banks
            foreach (var file in files)
                if (file.EndsWith(".bank", StringComparison.OrdinalIgnoreCase) &&
                    !file.EndsWith(".strings.bank", StringComparison.OrdinalIgnoreCase))
                    LoadBank($"{basePath}/{file}");
        }

        studio.Update();
        lock (_lock)
        {
            AreMasterBanksLoaded = true;
        }

        FmodDiagnostics.LogInfo($"All banks loaded successfully from {basePath}. System updated.");
    }

    private bool TryGetLoadedOrQueuedBank(FmodStudioSystem studio, string absolutePath, bool loadSamples,
        out Fmod.Result result)
    {
        if (_unloadQueue.Remove(absolutePath))
        {
            FmodDiagnostics.LogInfo($"Cancelled pending unload for bank: {Path.GetFileName(absolutePath)}");
            if (_bankRegistry.TryGetValue(absolutePath, out var entry))
            {
                entry.RefCount = 1;
                _bankRegistry[absolutePath] = entry;
                if (loadSamples) TryLoadSampleData(entry.Bank);
                result = Fmod.Result.Ok;
                return true;
            }
        }

        if (_persistentBanks.Contains(absolutePath))
            try
            {
                var bank = studio.GetBank(absolutePath);
                if (loadSamples) TryLoadSampleData(bank);
                result = Fmod.Result.Ok;
                return true;
            }
            catch (FmodException ex)
            {
                result = ex.Result;
                return true;
            }

        if (_bankRegistry.TryGetValue(absolutePath, out var entry2))
        {
            entry2.RefCount++;
            _bankRegistry[absolutePath] = entry2;
            if (loadSamples) TryLoadSampleData(entry2.Bank);
            result = Fmod.Result.Ok;
            return true;
        }

        result = Fmod.Result.Ok;
        return false;
    }

    /// <summary>
    ///     Loads a bank synchronously by path, file path, or GUID.
    ///     Optionally preloads all non-streaming sample data immediately into memory.
    /// </summary>
    public Fmod.Result Load(string path, bool loadSamples = false)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return Fmod.Result.ErrInvalidHandle;

        var absolutePath = ResolvePath(path) ?? path;

        lock (_lock)
        {
            if (TryGetLoadedOrQueuedBank(studio, absolutePath, loadSamples, out var existingResult))
                return existingResult;
        }

        try
        {
            var bank = studio.LoadBankFile(absolutePath, Fmod.Studio.LoadBankFlags.Normal);
            lock (_lock)
            {
                _bankRegistry[absolutePath] = (bank, 1);
            }

            if (loadSamples)
                try
                {
                    bank.LoadSampleData();
                }
                catch (Exception ex)
                {
                    FmodDiagnostics.LogError($"Failed to load sample data for bank {absolutePath}: {ex.Message}");
                }

            FmodDiagnostics.LogInfo($"Loaded dynamic bank: {Path.GetFileName(absolutePath)} (Ref count: 1)");
            return Fmod.Result.Ok;
        }
        catch (FmodException ex)
        {
            if (ex.Result == Fmod.Result.ErrEventAlreadyLoaded)
                try
                {
                    var bank = studio.GetBank(absolutePath);
                    lock (_lock)
                    {
                        _bankRegistry[absolutePath] = (bank, 1);
                    }

                    if (loadSamples) TryLoadSampleData(bank);
                    return Fmod.Result.Ok;
                }
                catch (FmodException ex2)
                {
                    return ex2.Result;
                }

            FmodDiagnostics.LogError($"Failed to load bank {absolutePath}: {ex.Message}");
            return ex.Result;
        }
    }

    /// <summary>
    ///     Loads a bank asynchronously by path, file path, or GUID.
    ///     Optionally preloads all non-streaming sample data once the bank finishes loading.
    /// </summary>
    public Fmod.Result LoadAsync(string path, bool loadSamples = false)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return Fmod.Result.ErrInvalidHandle;

        var absolutePath = ResolvePath(path) ?? path;

        lock (_lock)
        {
            if (TryGetLoadedOrQueuedBank(studio, absolutePath, loadSamples, out var existingResult))
                return existingResult;

            if (_loadingBanks.TryGetValue(absolutePath, out var loadingEntry))
            {
                if (loadSamples) TryLoadSampleData(loadingEntry.Bank);
                return Fmod.Result.Ok;
            }
        }

        try
        {
            var bank = studio.LoadBankFile(absolutePath, Fmod.Studio.LoadBankFlags.NonBlocking);
            lock (_lock)
            {
                _loadingBanks[absolutePath] = (bank, path, loadSamples);
            }

            FmodDiagnostics.LogInfo($"Loading bank asynchronously: {Path.GetFileName(absolutePath)}...");
            return Fmod.Result.Ok;
        }
        catch (FmodException ex)
        {
            if (ex.Result == Fmod.Result.ErrEventAlreadyLoaded)
            {
                var bank = studio.GetBank(absolutePath);
                lock (_lock)
                {
                    _loadingBanks[absolutePath] = (bank, path, loadSamples);
                }

                if (loadSamples) TryLoadSampleData(bank);
                return Fmod.Result.Ok;
            }

            FmodDiagnostics.LogError($"Failed to start async load for bank {absolutePath}: {ex.Message}");
            return ex.Result;
        }
    }

    public Fmod.Result Unload(string path, bool immediate = false)
    {
        var absolutePath = ResolvePath(path) ?? path;

        lock (_lock)
        {
            if (_persistentBanks.Contains(absolutePath) || !_bankRegistry.TryGetValue(absolutePath, out var entry))
                return Fmod.Result.Ok;

            entry.RefCount--;
            if (entry.RefCount <= 0)
            {
                if (immediate)
                {
                    _unloadQueue.Remove(absolutePath);
                    entry.Bank.Dispose();
                    _bankRegistry.Remove(absolutePath);
                    FmodDiagnostics.LogInfo($"Immediately unloaded dynamic bank: {Path.GetFileName(absolutePath)}");
                }
                else
                {
                    _unloadQueue[absolutePath] = 2;
                    FmodDiagnostics.LogInfo($"Queued dynamic bank for unload: {Path.GetFileName(absolutePath)}");
                }
            }
            else
            {
                _bankRegistry[absolutePath] = entry;
                FmodDiagnostics.LogInfo(
                    $"Decremented dynamic bank: {Path.GetFileName(absolutePath)} (Ref count: {entry.RefCount})");
            }
        }

        return Fmod.Result.Ok;
    }


    /// <summary>
    ///     Returns the current active reference count for the specified bank.
    /// </summary>
    public int GetRefCount(string path)
    {
        var absolutePath = ResolvePath(path) ?? path;
        lock (_lock)
        {
            if (_bankRegistry.TryGetValue(absolutePath, out var entry))
                return entry.RefCount;

            return _persistentBanks.Contains(absolutePath) ? 1 : 0;
        }
    }

    /// <summary>
    ///     Checks whether any bank is currently loading metadata or sample data asynchronously.
    /// </summary>
    private bool AnySampleDataLoading()
    {
        lock (_lock)
        {
            if (_loadingBanks.Count > 0)
                return true;

            foreach (var entry in _bankRegistry.Values)
                try
                {
                    if (entry.Bank.SampleLoadingState == Fmod.Studio.LoadingState.Loading ||
                        entry.Bank.LoadingState == Fmod.Studio.LoadingState.Loading)
                        return true;
                }
                catch (FmodException)
                {
                }

            var studio = Studio;
            if (studio is not { IsDisposed: false }) return false;

            foreach (var persistentPath in _persistentBanks)
            {
                if (persistentPath.StartsWith("memory://", StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    var bank = studio.GetBank(persistentPath);
                    if (bank.SampleLoadingState == Fmod.Studio.LoadingState.Loading ||
                        bank.LoadingState == Fmod.Studio.LoadingState.Loading)
                        return true;
                }
                catch (FmodException)
                {
                }
            }

            return false;
        }
    }



    /// <summary>
    ///     Preloads non-streaming audio sample data for all events in the specified bank.
    /// </summary>
    public Fmod.Result LoadSampleData(string path)
    {
        var absolutePath = ResolvePath(path) ?? path;
        lock (_lock)
        {
            if (_bankRegistry.TryGetValue(absolutePath, out var entry))
                try
                {
                    entry.Bank.LoadSampleData();
                    return Fmod.Result.Ok;
                }
                catch (FmodException ex)
                {
                    return ex.Result;
                }

            var studio = Studio;
            if (studio is not { IsDisposed: false } || !_persistentBanks.Contains(absolutePath))
                return Fmod.Result.ErrEventNotFound;

            try
            {
                var bank = studio.GetBank(absolutePath);
                bank.LoadSampleData();
                return Fmod.Result.Ok;
            }
            catch (FmodException ex)
            {
                return ex.Result;
            }
        }
    }

    /// <summary>
    ///     Unloads non-streaming audio sample data for all events in the specified bank.
    /// </summary>
    public Fmod.Result UnloadSampleData(string path)
    {
        var absolutePath = ResolvePath(path) ?? path;
        lock (_lock)
        {
            if (_bankRegistry.TryGetValue(absolutePath, out var entry))
                try
                {
                    entry.Bank.UnloadSampleData();
                    return Fmod.Result.Ok;
                }
                catch (FmodException ex)
                {
                    return ex.Result;
                }

            var studio = Studio;
            if (studio is not { IsDisposed: false } || !_persistentBanks.Contains(absolutePath))
                return Fmod.Result.ErrEventNotFound;

            try
            {
                var bank = studio.GetBank(absolutePath);
                bank.UnloadSampleData();
                return Fmod.Result.Ok;
            }
            catch (FmodException ex)
            {
                return ex.Result;
            }
        }
    }

    /// <summary>
    ///     Retrieves the current sample data loading state of the specified bank.
    /// </summary>
    public Fmod.Studio.LoadingState GetSampleLoadingState(string path)
    {
        var absolutePath = ResolvePath(path) ?? path;
        lock (_lock)
        {
            if (_loadingBanks.ContainsKey(absolutePath)) return Fmod.Studio.LoadingState.Loading;

            if (_bankRegistry.TryGetValue(absolutePath, out var entry))
                try
                {
                    return entry.Bank.SampleLoadingState;
                }
                catch (FmodException)
                {
                    return Fmod.Studio.LoadingState.Error;
                }

            var studio = Studio;
            if (studio is { IsDisposed: false } && _persistentBanks.Contains(absolutePath))
                try
                {
                    var bank = studio.GetBank(absolutePath);
                    return bank.SampleLoadingState;
                }
                catch (FmodException)
                {
                    return Fmod.Studio.LoadingState.Error;
                }
        }

        return Fmod.Studio.LoadingState.Unloaded;
    }

    /// <summary>
    ///     Loads a bank directly from an in-memory byte buffer.
    ///     Useful for web requests, runtime decrypted packages, or dynamic memory assets.
    /// </summary>
    public FmodBank LoadBankMemory(byte[] buffer, Fmod.Studio.LoadMemoryMode mode = Fmod.Studio.LoadMemoryMode.Memory,
        Fmod.Studio.LoadBankFlags flags = Fmod.Studio.LoadBankFlags.Normal)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) throw new InvalidOperationException("FMOD Studio is not initialized.");
        var bank = studio.LoadBankMemory(buffer, mode, flags);
        lock (_lock)
        {
            var memoryId = $"memory://{buffer.GetHashCode()}";
            _persistentBanks.Add(memoryId);
        }

        return bank;
    }

    internal void Update(Action? onBankUnloaded = null, List<string>? loadedBanksOut = null)
    {
        lock (_lock)
        {
            // 1. Tick deferred unloads
            if (_unloadQueue.Count > 0)
            {
                _reusableKeys.Clear();
                _reusableKeys.AddRange(_unloadQueue.Keys);
                foreach (var key in _reusableKeys)
                {
                    _unloadQueue[key]--;
                    if (_unloadQueue[key] > 0) continue;

                    _unloadQueue.Remove(key);
                    if (!_bankRegistry.TryGetValue(key, out var entry) || entry.RefCount > 0) continue;

                    entry.Bank.Dispose();
                    _bankRegistry.Remove(key);
                    onBankUnloaded?.Invoke();
                    FmodDiagnostics.LogInfo($"Unloaded dynamic bank after delay: {Path.GetFileName(key)}");
                }
            }

            // 2. Check async loading banks
            if (_loadingBanks.Count <= 0) return;

            _reusableKeys.Clear();
            foreach (var kvp in _loadingBanks)
                try
                {
                    var state = kvp.Value.Bank.LoadingState;
                    switch (state)
                    {
                        case Fmod.Studio.LoadingState.Loaded:
                            _reusableKeys.Add(kvp.Key);
                            _bankRegistry[kvp.Key] = (kvp.Value.Bank, 1);
                            if (kvp.Value.LoadSamples)
                                TryLoadSampleData(kvp.Value.Bank);

                            FmodDiagnostics.LogInfo($"Async bank loaded successfully: {Path.GetFileName(kvp.Key)}");
                            loadedBanksOut?.Add(kvp.Value.RawPath);
                            break;
                        case Fmod.Studio.LoadingState.Error:
                            _reusableKeys.Add(kvp.Key);
                            FmodDiagnostics.LogError($"Failed to load async bank: {Path.GetFileName(kvp.Key)}");
                            break;
                    }
                }
                catch (Exception ex)
                {
                    _reusableKeys.Add(kvp.Key);
                    FmodDiagnostics.LogError(
                        $"GetLoadingState failed for bank: {Path.GetFileName(kvp.Key)} ({ex.Message})");
                }

            foreach (var key in _reusableKeys) _loadingBanks.Remove(key);
        }
    }

    internal void Clear()
    {
        lock (_lock)
        {
            _bankRegistry.Clear();
            _persistentBanks.Clear();
            _unloadQueue.Clear();
            _loadingBanks.Clear();
            _reusableKeys.Clear();
            AreMasterBanksLoaded = false;
        }
    }
}