using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Threading;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Resolves FMOD native library imports to the correct platform binaries.
///     Handles "fmod"/"fmodL" (core), "fmodstudio"/"fmodstudioL" (studio), and "fsbank"/"fsbankL".
///     Uses AssemblyLoadContext.ResolvingUnmanagedDll (multicast event) exclusively,
///     so it never conflicts with other addons or user code calling NativeLibrary.SetDllImportResolver.
/// </summary>
public static class FmodNativeLibraryResolver
{
    private static bool _registered;
    private static readonly Lock _lock = new();
    private static readonly ConcurrentDictionary<string, IntPtr> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Registers FmodNativeLibraryResolver to the active AssemblyLoadContext.
    ///     Safe to call multiple times; will only register once.
    /// </summary>
    public static void EnsureRegistered()
    {
        lock (_lock)
        {
            if (_registered) return;

            var assembly = typeof(FmodNativeLibraryResolver).Assembly;
            var alc = AssemblyLoadContext.GetLoadContext(assembly) ?? AssemblyLoadContext.Default;
            alc.ResolvingUnmanagedDll += OnResolvingUnmanagedDll;
            _registered = true;
            FmodDiagnostics.Log($"[{nameof(FmodNativeLibraryResolver)}] Subscribed to AssemblyLoadContext.ResolvingUnmanagedDll.");

            // Proactively resolve and preload FMOD Core and Studio into process memory and cache.
            // This guarantees consistent library handles across all P/Invokes, native loaders, and plugins.
            Resolve("fmod", assembly, null);
            Resolve("fmodstudio", assembly, null);
        }
    }

    private static IntPtr OnResolvingUnmanagedDll(Assembly assembly, string libraryName)
    {
        return !IsFmodLibrary(libraryName)
            ? IntPtr.Zero
            : Resolve(libraryName, assembly, null);
    }

    private static bool IsFmodLibrary(string name)
    {
        var clean = Path.GetFileNameWithoutExtension(name);
        if (clean.StartsWith("lib", StringComparison.OrdinalIgnoreCase))
            clean = clean[3..];

        return clean.Equals("fmod", StringComparison.OrdinalIgnoreCase)
               || clean.Equals("fmodL", StringComparison.OrdinalIgnoreCase)
               || clean.Equals("fmodstudio", StringComparison.OrdinalIgnoreCase)
               || clean.Equals("fmodstudioL", StringComparison.OrdinalIgnoreCase)
               || clean.Equals("fsbank", StringComparison.OrdinalIgnoreCase)
               || clean.Equals("fsbankL", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Resolves an unmanaged library name to its loaded module handle.
    ///     Returns IntPtr.Zero if the library does not belong to FMOD or could not be found.
    /// </summary>
    public static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!IsFmodLibrary(libraryName))
            return IntPtr.Zero;

        if (_cache.TryGetValue(libraryName, out var cached) && cached != IntPtr.Zero)
            return cached;

        var clean = Path.GetFileNameWithoutExtension(libraryName);
        if (clean.StartsWith("lib", StringComparison.OrdinalIgnoreCase))
            clean = clean[3..];

        var isCore = clean.Equals("fmod", StringComparison.OrdinalIgnoreCase) ||
                     clean.Equals("fmodL", StringComparison.OrdinalIgnoreCase);
        var isStudio = clean.Equals("fmodstudio", StringComparison.OrdinalIgnoreCase) ||
                       clean.Equals("fmodstudioL", StringComparison.OrdinalIgnoreCase);
        var isFsBank = clean.Equals("fsbank", StringComparison.OrdinalIgnoreCase) ||
                       clean.Equals("fsbankL", StringComparison.OrdinalIgnoreCase);

        // Logging library setting
        var useLVariant = OS.IsDebugBuild();
        if (ProjectSettings.HasSetting("fmod/debug/use_logging_library"))
        {
            var mode = ProjectSettings.GetSetting("fmod/debug/use_logging_library").AsInt32();
            if (mode == 1) useLVariant = true;
            else if (mode == 2) useLVariant = false;
        }

        string targetLibName;
        if (isCore)
        {
            targetLibName = useLVariant ? "fmodL" : "fmod";
        }
        else if (isStudio)
        {
            targetLibName = useLVariant ? "fmodstudioL" : "fmodstudio";

            // Studio depends on Core, so ensure Core is loaded into the process memory first
            var coreName = useLVariant ? "fmodL" : "fmod";
            Resolve(coreName, assembly, searchPath);
        }
        else if (isFsBank)
        {
            targetLibName = useLVariant ? "fsbankL" : "fsbank";

            // FsBank depends on Core
            var coreName = useLVariant ? "fmodL" : "fmod";
            Resolve(coreName, assembly, searchPath);
        }
        else
        {
            targetLibName = libraryName;
        }

        // Check cache again with targetLibName
        if (_cache.TryGetValue(targetLibName, out cached) && cached != IntPtr.Zero)
        {
            _cache[libraryName] = cached;
            return cached;
        }

        var handle = DoLoad(targetLibName, isCore, isStudio, isFsBank, assembly, searchPath);
        if (handle == IntPtr.Zero) return handle;

        var isL = targetLibName.EndsWith("L", StringComparison.OrdinalIgnoreCase);
        var altName = isL ? targetLibName[..^1] : targetLibName + "L";

        _cache[libraryName] = handle;
        _cache[clean] = handle;
        _cache[targetLibName] = handle;
        _cache[altName] = handle;
        _cache["lib" + targetLibName] = handle;
        _cache["lib" + altName] = handle;

        return handle;
    }

    private static IntPtr DoLoad(string targetLibName, bool isCore, bool isStudio, bool isFsBank, Assembly assembly,
        DllImportSearchPath? searchPath)
    {
        var subdir = isCore ? "core" : isStudio ? "studio" : "fsbank";

        // Web / WebAssembly
        if (OperatingSystem.IsBrowser())
        {
            if (NativeLibrary.TryLoad("__Internal", assembly, searchPath, out var wasmHandle))
                return wasmHandle;
            return IntPtr.Zero;
        }

        // iOS / tvOS (Static linking or embedded frameworks)
        if (OperatingSystem.IsIOS() || OperatingSystem.IsTvOS())
        {
            if (NativeLibrary.TryLoad("__Internal", assembly, searchPath, out var iosHandle) ||
                NativeLibrary.TryLoad(targetLibName, assembly, searchPath, out iosHandle))
            {
                FmodDiagnostics.Log($"[{nameof(FmodNativeLibraryResolver)}] Loaded iOS native library handle via static process binding.");
                return iosHandle;
            }

            FmodDiagnostics.LogError(
                $"[{nameof(FmodNativeLibraryResolver)}] Failed to resolve native library handle on iOS for {targetLibName}.");
            return IntPtr.Zero;
        }

        string[] osFolders;
        string ext;
        string prefix;
        var isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        var isMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        var isLinux = RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
        var isAndroid = OperatingSystem.IsAndroid();

        if (isAndroid)
        {
            osFolders = ["Android", "android"];
            ext = ".so";
            prefix = "lib";
        }
        else if (isWindows)
        {
            osFolders = ["Windows", "windows"];
            ext = ".dll";
            prefix = "";
        }
        else if (isLinux)
        {
            osFolders = ["Linux", "linux"];
            ext = ".so";
            prefix = "lib";
        }
        else if (isMac)
        {
            osFolders = ["Mac", "mac", "osx", "macos", "macOS"];
            ext = ".dylib";
            prefix = "lib";
        }
        else
        {
            FmodDiagnostics.LogError(
                $"[{nameof(FmodNativeLibraryResolver)}] Unsupported Operating System: {RuntimeInformation.OSDescription}");
            return IntPtr.Zero;
        }

        string[] archFolders = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => ["arm64-v8a", "arm64", "aarch64"],
            Architecture.Arm => ["armeabi-v7a", "arm", "armv7", "arm32"],
            Architecture.X64 => ["x86_64", "x64", "amd64"],
            Architecture.X86 => ["x86", "x86_32", "i386"],
            _ => ["x86_64", "arm64"]
        };

        var isLTarget = targetLibName.EndsWith("L", StringComparison.OrdinalIgnoreCase);
        var altLibName = isLTarget ? targetLibName[..^1] : targetLibName + "L";

        var primaryFileName = prefix + targetLibName + ext;
        var altFileName = prefix + altLibName + ext;

        // 1. Try disk candidates for primary target (e.g. fmodL in debug)
        var primaryCandidates = BuildDiskCandidates(primaryFileName, subdir, osFolders, archFolders, isMac);
        foreach (var candidate in primaryCandidates)
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
            {
                FmodDiagnostics.Log($"[{nameof(FmodNativeLibraryResolver)}] Loaded native library from: {candidate}");
                return handle;
            }

        // 2. Try disk candidates for alternate target (e.g. fmod release fallback if fmodL isn't found)
        var altCandidates = BuildDiskCandidates(altFileName, subdir, osFolders, archFolders, isMac);
        foreach (var candidate in altCandidates)
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
            {
                FmodDiagnostics.Log($"[{nameof(FmodNativeLibraryResolver)}] Loaded alternative native library from: {candidate}");
                return handle;
            }

        // 3. System Dynamic Linker Fallback for primary target
        if (NativeLibrary.TryLoad(primaryFileName, assembly, searchPath, out var sysHandle))
        {
            FmodDiagnostics.Log($"[{nameof(FmodNativeLibraryResolver)}] Loaded '{primaryFileName}' via system dynamic loader.");
            return sysHandle;
        }

        if (NativeLibrary.TryLoad(targetLibName, assembly, searchPath, out sysHandle))
        {
            FmodDiagnostics.Log(
                $"[{nameof(FmodNativeLibraryResolver)}] Loaded '{targetLibName}' via direct library name fallback.");
            return sysHandle;
        }

        // 4. System Dynamic Linker Fallback for alternate target
        if (NativeLibrary.TryLoad(altFileName, assembly, searchPath, out sysHandle))
        {
            FmodDiagnostics.Log(
                $"[{nameof(FmodNativeLibraryResolver)}] Loaded alternative '{altFileName}' via system dynamic loader.");
            return sysHandle;
        }

        if (NativeLibrary.TryLoad(altLibName, assembly, searchPath, out sysHandle))
        {
            FmodDiagnostics.Log(
                $"[{nameof(FmodNativeLibraryResolver)}] Loaded alternative '{altLibName}' via direct library name fallback.");
            return sysHandle;
        }

        FmodDiagnostics.LogError(
            $"[{nameof(FmodNativeLibraryResolver)}] Native library not found for: {primaryFileName} or {altFileName}");
        return IntPtr.Zero;
    }

    private static List<string> BuildDiskCandidates(string fileName, string subdir, string[] osFolders,
        string[] archFolders, bool isMac)
    {
        var candidates = new List<string>();

        // 1. Bin folder search in res://addons/FmodGD/Bin (for Editor & dev mode)
        var basePath = ProjectSettings.GlobalizePath("res://addons/FmodGD/Bin");
        if (!string.IsNullOrEmpty(basePath) && Directory.Exists(basePath))
            foreach (var osFolder in osFolders)
            {
                // macOS Universal / fat binaries (often placed directly without arch subfolder)
                if (isMac)
                {
                    candidates.Add(Path.Combine(basePath, osFolder, "api", subdir, "lib", fileName));
                    candidates.Add(Path.Combine(basePath, osFolder, subdir, "lib", fileName));
                    candidates.Add(Path.Combine(basePath, osFolder, subdir, fileName));
                    candidates.Add(Path.Combine(basePath, osFolder, "lib", fileName));
                    candidates.Add(Path.Combine(basePath, osFolder, fileName));
                }

                foreach (var archFolder in archFolders)
                {
                    // Official FMOD SDK Windows/Linux layout: Bin/{OS}/api/{subdir}/lib/{arch}/{filename}
                    candidates.Add(Path.Combine(basePath, osFolder, "api", subdir, "lib", archFolder, fileName));
                    // Legacy layout: Bin/{OS}/{subdir}/lib/{arch}/{filename}
                    candidates.Add(Path.Combine(basePath, osFolder, subdir, "lib", archFolder, fileName));
                    // Direct layout: Bin/{OS}/{subdir}/{arch}/{filename}
                    candidates.Add(Path.Combine(basePath, osFolder, subdir, archFolder, fileName));
                    // Unified layout: Bin/{OS}/{arch}/{filename}
                    candidates.Add(Path.Combine(basePath, osFolder, archFolder, fileName));
                    // Deep legacy layout: Bin/{subdir}/{osFolder}/{arch}/{filename}
                    candidates.Add(Path.Combine(basePath, subdir, osFolder, archFolder, fileName));
                }
            }

        // 2. Executable Directory (exported Linux & Windows desktop builds)
        try
        {
            var exePath = OS.GetExecutablePath();
            if (!string.IsNullOrEmpty(exePath))
            {
                var exeDir = exePath.GetBaseDir();
                if (!string.IsNullOrEmpty(exeDir))
                {
                    candidates.Add(Path.Combine(exeDir, fileName));

                    // macOS App Bundle: Contents/Frameworks and Contents/PlugIns
                    if (isMac)
                    {
                        candidates.Add(Path.GetFullPath(Path.Combine(exeDir, "..", "Frameworks", fileName)));
                        candidates.Add(Path.GetFullPath(Path.Combine(exeDir, "..", "PlugIns", fileName)));
                    }
                }
            }
        }
        catch
        {
        }

        // 3. AppContext Base Directory & Parent
        if (!string.IsNullOrEmpty(AppContext.BaseDirectory))
        {
            candidates.Add(Path.Combine(AppContext.BaseDirectory, fileName));
            try
            {
                candidates.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", fileName)));
            }
            catch
            {
            }
        }

        return candidates;
    }
}