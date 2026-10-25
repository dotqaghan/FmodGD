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
///     Resolves FMOD native library imports ("fmod", "fmodstudio") to the correct platform binaries.
/// </summary>
/// <remarks>
///     This class allows the addon to be able to load the native libraries without requiring manual setup for the game
///     developer while also not interfering with any other possible addons that work similarly. (It was pain to get this working)
/// </remarks>
public static class FmodNativeLibraryResolver
{
    private static bool _registered;
    private static readonly Lock _lock = new();
    private static readonly ConcurrentDictionary<string, IntPtr> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Registers methods to the AssemblyLoadContext.
    /// </summary>
    public static void EnsureRegistered()
    {
        lock (_lock)
        {
            if (_registered) return;

            var assembly = typeof(FmodNativeLibraryResolver).Assembly;
            var alc = AssemblyLoadContext.GetLoadContext(assembly);
            if (alc != null)
            {
                alc.ResolvingUnmanagedDll += OnResolvingUnmanagedDll;
                if (alc.IsCollectible) alc.Unloading += OnAlcUnloading;
            }
            _registered = true;
            FmodDiagnostics.LogInfo($"{nameof(FmodNativeLibraryResolver)}: Subscribed to AssemblyLoadContext.ResolvingUnmanagedDll.");

            Resolve("fmod", assembly, null);
            Resolve("fmodstudio", assembly, null);
        }
    }

    private static void OnAlcUnloading(AssemblyLoadContext alc)
    {
        lock (_lock)
        {
            alc.ResolvingUnmanagedDll -= OnResolvingUnmanagedDll;
            alc.Unloading -= OnAlcUnloading;
            _registered = false;
            _cache.Clear();
        }
    }

    private static IntPtr OnResolvingUnmanagedDll(Assembly assembly, string libraryName)
    {
        return Resolve(libraryName, assembly, null);
    }

    /// <summary>
    ///     Resolves an unmanaged library name to its loaded module handle.
    ///     Returns IntPtr.Zero if the library does not belong to FMOD or could not be found.
    /// </summary>
    public static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!TryParseModule(libraryName, out var module)) return IntPtr.Zero;

        if (_cache.TryGetValue(module, out var handle)) return handle;

        lock (_lock)
        {
            if (_cache.TryGetValue(module, out handle)) return handle;

            // Ensure Core is loaded before Studio
            if (module == "studio") Resolve("fmod", assembly, searchPath);

            handle = DoLoad(module, assembly, searchPath);
            if (handle != IntPtr.Zero) _cache[module] = handle;

            return handle;
        }
    }

    private static bool TryParseModule(string? libraryName, out string module)
    {
        module = "";
        if (string.IsNullOrEmpty(libraryName)) return false;

        var clean = Path.GetFileNameWithoutExtension(libraryName);
        if (clean.StartsWith("lib", StringComparison.OrdinalIgnoreCase)) clean = clean[3..];

        if (clean.EndsWith('L') || clean.EndsWith('l')) clean = clean[..^1];

        if (clean.Equals("fmod", StringComparison.OrdinalIgnoreCase))
        {
            module = "core";
            return true;
        }

        if (clean.Equals("fmodstudio", StringComparison.OrdinalIgnoreCase))
        {
            module = "studio";
            return true;
        }

        return false;
    }

    private static bool ShouldUseLoggingVariant()
    {
        if (ProjectSettings.HasSetting("fmod/debug/use_logging_library"))
        {
            // 0 is auto 1 is logging 2 is non-logging
            var mode = ProjectSettings.GetSetting("fmod/debug/use_logging_library").AsInt32();
            switch (mode)
            {
                case 1: return true;
                case 2: return false;
            }
        }

        return OS.IsDebugBuild();
    }

    private static IntPtr DoLoad(string module, Assembly assembly, DllImportSearchPath? searchPath)
    {
        // Web / WebAssembly
        if (OperatingSystem.IsBrowser())
            return NativeLibrary.TryLoad("__Internal", assembly, searchPath, out var wasmHandle)
                ? wasmHandle
                : IntPtr.Zero;

        var baseName = module == "studio" ? "fmodstudio" : "fmod";

        var useL = ShouldUseLoggingVariant();
        string[] namesToTry = useL ? [baseName + "L", baseName] : [baseName, baseName + "L"];

        // iOS / tvOS (where the library is statically linked)
        if (OperatingSystem.IsIOS() || OperatingSystem.IsTvOS())
        {
            if (NativeLibrary.TryLoad("__Internal", assembly, searchPath, out var iosHandle) ||
                NativeLibrary.TryLoad(namesToTry[0], assembly, searchPath, out iosHandle) ||
                NativeLibrary.TryLoad(namesToTry[1], assembly, searchPath, out iosHandle))
            {
                FmodDiagnostics.LogInfo(
                    $"[{nameof(FmodNativeLibraryResolver)}] Loaded iOS native library handle via static process binding.");
                return iosHandle;
            }

            FmodDiagnostics.LogError(
                $"[{nameof(FmodNativeLibraryResolver)}] Failed to resolve native library handle on iOS for {baseName}.");
            return IntPtr.Zero;
        }

        if (!TryGetPlatformInfo(out var osDir, out var archDir, out var prefix, out var ext))
        {
            FmodDiagnostics.LogError(
                $"[{nameof(FmodNativeLibraryResolver)}] Unsupported OS: {RuntimeInformation.OSDescription}");
            return IntPtr.Zero;
        }

        foreach (var name in namesToTry)
        {
            var fileName = prefix + name + ext;

            // Try the paths we know
            foreach (var candidate in GetCandidatePaths(fileName, module, osDir, archDir))
                if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
                {
                    FmodDiagnostics.LogInfo(
                        $"[{nameof(FmodNativeLibraryResolver)}] Loaded native library from: {candidate}");
                    return handle;
                }

            // Hope the OS figures it out if we can't
            if (NativeLibrary.TryLoad(fileName, assembly, searchPath, out var sysHandle) ||
                NativeLibrary.TryLoad(name, assembly, searchPath, out sysHandle))
            {
                FmodDiagnostics.LogInfo(
                    $"[{nameof(FmodNativeLibraryResolver)}] Loaded '{fileName}' via system dynamic loader.");
                return sysHandle;
            }
        }

        FmodDiagnostics.LogError($"[{nameof(FmodNativeLibraryResolver)}] Native library not found for: {baseName}");
        return IntPtr.Zero;
    }

    private static bool TryGetPlatformInfo(out string osDir, out string archDir, out string prefix, out string ext)
    {
        prefix = "lib";

        if (OperatingSystem.IsWindows())
        {
            osDir = "Windows";
            prefix = "";
            ext = ".dll";
            archDir = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => "x64",
                Architecture.Arm64 => "arm64",
                Architecture.X86 => "x86",
                _ => "x64"
            };
            return true;
        }

        if (OperatingSystem.IsLinux())
        {
            osDir = "Linux";
            ext = ".so";
            archDir = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => "x86_64",
                Architecture.Arm64 => "arm64",
                Architecture.Arm => "arm",
                Architecture.X86 => "x86",
                _ => "x86_64"
            };
            return true;
        }

        if (OperatingSystem.IsMacOS())
        {
            osDir = "Mac";
            ext = ".dylib";
            archDir = ""; // macOS uses universal binaries
            return true;
        }

        if (OperatingSystem.IsAndroid())
        {
            osDir = "Android";
            ext = ".so";
            archDir = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.Arm64 => "arm64-v8a",
                Architecture.Arm => "armeabi-v7a",
                Architecture.X64 => "x86_64",
                Architecture.X86 => "x86",
                _ => "arm64-v8a"
            };
            return true;
        }

        osDir = archDir = ext = "";
        return false;
    }

    private static IEnumerable<string> GetCandidatePaths(string fileName, string module, string osDir, string archDir)
    {
        // The Bin folder if it exists (for running in the editor / non exported builds)
        var basePath = ProjectSettings.GlobalizePath("res://addons/FmodGD/Bin");
        if (!string.IsNullOrEmpty(basePath) && Directory.Exists(basePath))
        {
            // Bin/{OS}/api/{subdir}/lib/{arch}/{filename}
            if (!string.IsNullOrEmpty(archDir))
                yield return Path.Combine(basePath, osDir, "api", module, "lib", archDir, fileName);
            else
                yield return Path.Combine(basePath, osDir, "api", module, "lib", fileName);

            // Flat fallbacks within Bin
            if (!string.IsNullOrEmpty(archDir)) yield return Path.Combine(basePath, osDir, archDir, fileName);
            yield return Path.Combine(basePath, osDir, fileName);
        }

        // The executable directory (for exported builds)
        var exePath = OS.GetExecutablePath();
        var exeDir = !string.IsNullOrEmpty(exePath) ? exePath.GetBaseDir() : null;

        if (!string.IsNullOrEmpty(exeDir))
        {
            yield return Path.Combine(exeDir, fileName);

            // macOS specific: Contents/Frameworks and Contents/PlugIns
            if (OperatingSystem.IsMacOS())
            {
                yield return Path.GetFullPath(Path.Combine(exeDir, "..", "Frameworks", fileName));
                yield return Path.GetFullPath(Path.Combine(exeDir, "..", "PlugIns", fileName));
            }
        }

        // 3. AppContext Base Directory & Parent
        if (!string.IsNullOrEmpty(AppContext.BaseDirectory) && AppContext.BaseDirectory != exeDir)
        {
            yield return Path.Combine(AppContext.BaseDirectory, fileName);
            string? parentDir = null;
            try
            {
                parentDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", fileName));
            }
            catch
            {
                // ignored
            }

            if (parentDir != null) yield return parentDir;
        }
    }
}
