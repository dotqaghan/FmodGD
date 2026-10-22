#if TOOLS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Godot.Collections;
using FileAccess = Godot.FileAccess;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

public partial class FmodExportPlugin : EditorExportPlugin
{
    private const string IosInterruptionBridgeCode = """

                                                     #import <Foundation/Foundation.h>
                                                     #import <AVFoundation/AVFoundation.h>

                                                     typedef void (*FmodGDSuspendCallback)(bool suspend);
                                                     static FmodGDSuspendCallback s_fmodgd_suspend_callback = NULL;

                                                     extern "C" __attribute__((visibility("default"))) void fmodgd_register_ios_suspend_callback(FmodGDSuspendCallback callback) {
                                                         if (s_fmodgd_suspend_callback != NULL || callback == NULL) {
                                                             return;
                                                         }
                                                         s_fmodgd_suspend_callback = callback;

                                                         [[NSNotificationCenter defaultCenter] addObserverForName:AVAudioSessionInterruptionNotification
                                                                                                           object:nil
                                                                                                            queue:nil
                                                                                                       usingBlock:^(NSNotification *notification) {
                                                             NSNumber *interruptionType = (NSNumber *)[notification.userInfo valueForKey:AVAudioSessionInterruptionTypeKey];
                                                             if (!interruptionType) return;

                                                             if ([interruptionType unsignedIntegerValue] == AVAudioSessionInterruptionTypeBegan) {
                                                                 NSLog(@"[FmodGD] iOS Audio Session Interruption Began");
                                                                 if (s_fmodgd_suspend_callback) s_fmodgd_suspend_callback(true);
                                                             } else if ([interruptionType unsignedIntegerValue] == AVAudioSessionInterruptionTypeEnded) {
                                                                 NSLog(@"[FmodGD] iOS Audio Session Interruption Ended");
                                                                 NSError *error = nil;
                                                                 [[AVAudioSession sharedInstance] setActive:YES error:&error];
                                                                 if (s_fmodgd_suspend_callback) s_fmodgd_suspend_callback(false);
                                                             }
                                                         }];

                                                         [[NSNotificationCenter defaultCenter] addObserverForName:UIApplicationDidBecomeActiveNotification
                                                                                                           object:nil
                                                                                                            queue:nil
                                                                                                       usingBlock:^(NSNotification *notification) {
                                                             NSError *error = nil;
                                                             [[AVAudioSession sharedInstance] setActive:YES error:&error];
                                                             if (s_fmodgd_suspend_callback) s_fmodgd_suspend_callback(false);
                                                         }];

                                                         [[NSNotificationCenter defaultCenter] addObserverForName:AVAudioSessionMediaServicesWereResetNotification
                                                                                                           object:nil
                                                                                                            queue:nil
                                                                                                       usingBlock:^(NSNotification *notification) {
                                                             NSLog(@"[FmodGD] iOS Audio Session Media Services Reset");
                                                             if (s_fmodgd_suspend_callback) {
                                                                 s_fmodgd_suspend_callback(true);
                                                                 s_fmodgd_suspend_callback(false);
                                                             }
                                                         }];
                                                     }

                                                     """;

    public override void _ExportBegin(string[] features, bool isDebug, string path, uint flags)
    {
        var basePath = ProjectSettings.GlobalizePath("res://addons/FmodGD/Bin");
        if (!Directory.Exists(basePath))
            return;

        var loggingMode = 0;
        try
        {
            var opt = GetOption("fmod/logging_library");
            loggingMode = opt.AsInt32();
        }
        catch (Exception)
        {
        }

        var useLVariantTarget = loggingMode switch
        {
            1 => true, // Force Logging (fmodL)
            2 => false, // Force Release (fmod)
            _ => isDebug // Auto: follow Godot's Export With Debug flag
        };

        var featureSet = new HashSet<string>(features, StringComparer.OrdinalIgnoreCase);

        // Handle iOS Export pipeline
        if (featureSet.Contains("ios"))
            ExportIos(basePath, featureSet, useLVariantTarget, isDebug, path);
        else
            ExportSharedObjects(basePath, featureSet, useLVariantTarget);

        // Export FMOD Banks (either pack directly into .pck or copy as loose files)
        ExportBanks(path, featureSet.Contains("ios"));
    }

    private void ExportSharedObjects(string basePath, HashSet<string> featureSet, bool useLVariantTarget)
    {
        // Recursively search for library files (.so, .dll, .dylib)
        var files = Directory.GetFiles(basePath, "*.*", SearchOption.AllDirectories);
        foreach (var file in files)
        {
            var rel = Path.GetRelativePath(basePath, file).Replace('\\', '/');
            if (rel.Contains("/examples/") || rel.Contains("/inc/"))
                continue;

            var ext = Path.GetExtension(file).ToLowerInvariant();
            var lowerRel = rel.ToLowerInvariant();
            var segments = lowerRel.Split('/');

            // Skip .jar and .aar from AddSharedObject; handled via _GetAndroidLibraries
            if (ext is ".jar" or ".aar" or ".a")
                continue;

            if (ext is not (".so" or ".dll" or ".dylib"))
                continue;

            // Only export FMOD runtime libraries (core & studio)
            var nameWithoutExt = Path.GetFileNameWithoutExtension(file);
            var lowerName = nameWithoutExt.ToLowerInvariant();
            if (!lowerName.StartsWith("libfmod") && !lowerName.StartsWith("fmod"))
                continue;

            // Determine OS tag
            string? osTag = null;
            if (segments.Contains("android")) osTag = "android";
            else if (segments.Contains("linux")) osTag = "linux";
            else if (segments.Contains("windows") || segments.Contains("win"))
                osTag = "windows";
            else if (segments.Contains("osx") || segments.Contains("macos") || segments.Contains("mac"))
                osTag = "macos";

            if (osTag == null)
                continue;

            // Determine Arch tag
            string? archTag = null;
            if (segments.Contains("x86_64") || segments.Contains("x64") || segments.Contains("amd64"))
                archTag = "x86_64";
            else if (segments.Contains("x86") || segments.Contains("x86_32") || segments.Contains("i386"))
                archTag = "x86_32";
            else if (segments.Contains("arm64-v8a") || segments.Contains("arm64") || segments.Contains("aarch64"))
                archTag = "arm64";
            else if (segments.Contains("armeabi-v7a") || segments.Contains("armeabi") ||
                     segments.Contains("arm") || segments.Contains("arm32") || segments.Contains("armv7"))
                archTag = "arm32";

            // Only export L variants when logging target is enabled, and normal variants otherwise
            var isLVariant = nameWithoutExt.EndsWith("L");
            if (useLVariantTarget != isLVariant)
                continue;

            var osMatches = osTag switch
            {
                "linux" => featureSet.Contains("linux") || featureSet.Contains("linuxbsd"),
                "windows" => featureSet.Contains("windows"),
                "macos" => featureSet.Contains("macos") || featureSet.Contains("osx"),
                "android" => featureSet.Contains("android"),
                _ => featureSet.Contains(osTag)
            };

            var archMatches = archTag == null || archTag switch
            {
                "x86_64" => featureSet.Contains("x86_64") || featureSet.Contains("x64") || featureSet.Contains("64"),
                "x86_32" => featureSet.Contains("x86_32") || featureSet.Contains("x86") || featureSet.Contains("32"),
                "arm64" => featureSet.Contains("arm64") || featureSet.Contains("arm64-v8a"),
                "arm32" => featureSet.Contains("arm32") || featureSet.Contains("armeabi-v7a") || featureSet.Contains("arm"),
                _ => featureSet.Contains(archTag)
            };

            if (!osMatches || !archMatches) continue;

            var resPath = ProjectSettings.LocalizePath(file);
            var tags = archTag != null ? new[] { osTag, archTag } : new[] { osTag };
            AddSharedObject(resPath, tags, "");
            FmodDiagnostics.Log($"Export: Registered shared object: {resPath} with tags [{string.Join(", ", tags)}]");
        }
    }

    private void ExportIos(string basePath, HashSet<string> featureSet, bool useLVariantTarget, bool isDebug, string path)
    {
        var isSimulator = featureSet.Contains("simulator") ||
                          (featureSet.Contains("x86_64") && !featureSet.Contains("arm64"));

        var suffix = isSimulator ? "_iphonesimulator.a" : "_iphoneos.a";
        var otherSuffix = isSimulator ? "_iphoneos.a" : "_iphonesimulator.a";
        var coreCandidates = new[]
        {
            (useLVariantTarget ? "libfmodL" : "libfmod") + suffix,
            (useLVariantTarget ? "libfmod" : "libfmodL") + suffix,
            (useLVariantTarget ? "libfmodL" : "libfmod") + otherSuffix,
            (useLVariantTarget ? "libfmod" : "libfmodL") + otherSuffix
        };

        var studioCandidates = new[]
        {
            (useLVariantTarget ? "libfmodstudioL" : "libfmodstudio") + suffix,
            (useLVariantTarget ? "libfmodstudio" : "libfmodstudioL") + suffix,
            (useLVariantTarget ? "libfmodstudioL" : "libfmodstudio") + otherSuffix,
            (useLVariantTarget ? "libfmodstudio" : "libfmodstudioL") + otherSuffix
        };

        // 1. Locate and link FMOD Core and Studio static libraries (.a)
        var coreLibPath = FindIosLibrary(basePath, coreCandidates);
        if (!string.IsNullOrEmpty(coreLibPath))
        {
            var resPath = ProjectSettings.LocalizePath(coreLibPath);
            AddStaticLibrary(resPath);
            FmodDiagnostics.Log($"Export: Registered iOS static library: {resPath}");
        }
        else
        {
            FmodDiagnostics.LogWarning(
                $"Export: FMOD iOS Core library not found (searched: {string.Join(", ", coreCandidates)}). Please ensure official FMOD iOS SDK binaries are in 'res://addons/FmodGD/Bin/iOS/'.");
        }

        var studioLibPath = FindIosLibrary(basePath, studioCandidates);
        if (!string.IsNullOrEmpty(studioLibPath))
        {
            var resPath = ProjectSettings.LocalizePath(studioLibPath);
            AddStaticLibrary(resPath);
            FmodDiagnostics.Log($"Export: Registered iOS static library: {resPath}");
        }
        else
        {
            FmodDiagnostics.LogWarning(
                $"Export: FMOD iOS Studio library not found (searched: {string.Join(", ", studioCandidates)}). Please ensure official FMOD iOS SDK binaries are in 'res://addons/FmodGD/Bin/iOS/'.");
        }

        // 2. Link required Apple system frameworks
        AddFramework("AudioToolbox");
        AddFramework("AVFoundation");
        AddFramework("CoreAudio");
        FmodDiagnostics.Log("Export: Registered iOS system frameworks (AudioToolbox, AVFoundation, CoreAudio).");

        // 3. Force-load linker flag to prevent dead-code stripping of unmanaged FMOD C functions
        AddLinkerFlags("-Wl,-all_load");
        FmodDiagnostics.Log("Export: Added linker flags '-Wl,-all_load' for iOS static archive retention.");

        // 4. Injected Objective-C++ interruption bridge
        AddCppCode(IosInterruptionBridgeCode);
        FmodDiagnostics.Log("Export: Injected native Objective-C++ AVAudioSession interruption listener.");

        // 5. Optional background audio mode in Info.plist
        var backgroundAudio = false;
        try
        {
            var opt = GetOption("fmod/ios/background_audio");
            backgroundAudio = opt.AsBool();
        }
        catch (Exception)
        {
        }

        if (backgroundAudio)
        {
            const string bgAudioPlist = @"<key>UIBackgroundModes</key>
<array>
    <string>audio</string>
</array>";
            AddPlistContent(bgAudioPlist);
            FmodDiagnostics.Log("Export: Injected UIBackgroundModes: audio into iOS Info.plist.");
        }
    }

    private static string? FindIosLibrary(string basePath, string[] candidateNames)
    {
        var iosFolders = new[] { "iOS", "ios" };

        foreach (var osFolder in iosFolders)
        {
            var folderPath = Path.Combine(basePath, osFolder);
            if (!Directory.Exists(folderPath)) continue;

            var files = Directory.GetFiles(folderPath, "*.a", SearchOption.AllDirectories);
            foreach (var name in candidateNames)
            {
                var match = files.FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
                if (match != null) return match;
            }
        }

        return null;
    }

    private void ExportBanks(string path, bool isIos)
    {
        var sourceBanksDir = ProjectSettings.GlobalizePath(FmodServerConfig.BanksPath);
        if (!Directory.Exists(sourceBanksDir))
        {
            // Check mobile/desktop fallbacks
            var fallbacks = new[]
            {
                "res://FMODStudioProject/Build/Mobile",
                "res://FMODStudioProject/Build/iOS",
                "res://FMODStudioProject/Build/Desktop"
            };

            foreach (var fb in fallbacks)
            {
                var candidate = ProjectSettings.GlobalizePath(fb);
                if (Directory.Exists(candidate))
                {
                    sourceBanksDir = candidate;
                    break;
                }
            }
        }

        if (Directory.Exists(sourceBanksDir))
        {
            var bankFiles = Directory.GetFiles(sourceBanksDir, "*.bank", SearchOption.AllDirectories);
            if (bankFiles.Length == 0)
                FmodDiagnostics.LogWarning(
                    $"No .bank files found in '{sourceBanksDir}'. Did you build banks in FMOD Studio?");

            if (FmodServerConfig.PackBanksIntoPck)
            {
                foreach (var bankFile in bankFiles)
                {
                    var resPath = ProjectSettings.LocalizePath(bankFile);
                    if (string.IsNullOrEmpty(resPath) || !resPath.StartsWith("res://"))
                    {
                        var relPath = Path.GetRelativePath(sourceBanksDir, bankFile).Replace('\\', '/');
                        resPath = $"{FmodServerConfig.BanksPath.TrimEnd('/')}/{relPath}";
                    }

                    var fileData = File.ReadAllBytes(bankFile);
                    AddFile(resPath, fileData, false);
                    FmodDiagnostics.Log($"Export: Embedded bank in .pck: {resPath} ({fileData.Length} bytes)");
                }
            }
            else
            {
                var exportDir = Path.GetDirectoryName(path);
                if (exportDir == null) return;

                var destBanksDir = Path.Combine(exportDir, "audio");
                Directory.CreateDirectory(destBanksDir);

                foreach (var bankFile in bankFiles)
                {
                    var relPath = Path.GetRelativePath(sourceBanksDir, bankFile);
                    var destFile = Path.Combine(destBanksDir, relPath);
                    var destFileDir = Path.GetDirectoryName(destFile);
                    if (destFileDir != null && !Directory.Exists(destFileDir)) Directory.CreateDirectory(destFileDir);

                    File.Copy(bankFile, destFile, true);
                    FmodDiagnostics.Log($"Export: Copied bank file to export directory: {destFile}");

                    if (isIos)
                    {
                        AddBundleFile(destFile);
                        FmodDiagnostics.Log($"Export: Added iOS bundle resource: {destFile}");
                    }
                }
            }
        }
        else
        {
            FmodDiagnostics.LogWarning($"Banks source directory does not exist: '{sourceBanksDir}'.");
        }
    }

    private void AddStaticLibrary(string path)
    {
        AddAppleEmbeddedPlatformProjectStaticLib(path);
    }

    private void AddFramework(string path)
    {
        AddAppleEmbeddedPlatformFramework(path);
    }

    private void AddLinkerFlags(string flags)
    {
        AddAppleEmbeddedPlatformLinkerFlags(flags);
    }

    private void AddCppCode(string code)
    {
        AddAppleEmbeddedPlatformCppCode(code);
    }

    private void AddBundleFile(string path)
    {
        AddAppleEmbeddedPlatformBundleFile(path);
    }

    private void AddPlistContent(string plist)
    {
        AddAppleEmbeddedPlatformPlistContent(plist);
    }

    public override string[] _GetAndroidLibraries(EditorExportPlatform platform, bool debug)
    {
        var aarPath = "res://addons/FmodGD/Bin/Android/fmodgd-android.aar";
        if (FileAccess.FileExists(aarPath))
        {
            FmodDiagnostics.Log($"Export: Registered Android Plugin AAR: {aarPath}");
            return [aarPath];
        }

        var jarPath = "res://addons/FmodGD/Bin/Android/api/core/lib/fmod.jar";
        if (!FileAccess.FileExists(jarPath)) jarPath = "res://addons/FmodGD/Bin/Android/core/lib/fmod.jar";
        if (!FileAccess.FileExists(jarPath)) return [];

        FmodDiagnostics.Log($"Export: Registered Android JAR fallback: {jarPath}");
        return [jarPath];
    }

    public override Array<Dictionary> _GetExportOptions(EditorExportPlatform platform)
    {
        return
        [
            new Dictionary
            {
                {
                    "option", new Dictionary
                    {
                        { "name", "fmod/logging_library" },
                        { "type", (int)Variant.Type.Int },
                        { "hint", (int)PropertyHint.Enum },
                        { "hint_string", "Auto (Debug flag):0,Force Logging (fmodL):1,Force Release (fmod):2" }
                    }
                },
                { "default_value", 0 }
            },
            new Dictionary
            {
                {
                    "option", new Dictionary
                    {
                        { "name", "fmod/ios/background_audio" },
                        { "type", (int)Variant.Type.Bool }
                    }
                },
                { "default_value", false }
            }
        ];
    }

    public override string _GetName()
    {
        return "FmodGD";
    }
}
#endif