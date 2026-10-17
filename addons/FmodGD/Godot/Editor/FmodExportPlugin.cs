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

        // Recursively search for library files (.so, .dll, .dylib, .jar)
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
            if (ext is ".jar" or ".aar")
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
            else if (segments.Contains("ios") || segments.Contains("iphone"))
                osTag = "ios";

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
                "ios" => featureSet.Contains("ios"),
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

            // Only register if OS and architecture match the current active export features
            if (!osMatches || !archMatches) continue;

            var resPath = ProjectSettings.LocalizePath(file);
            var tags = archTag != null ? new[] { osTag, archTag } : new[] { osTag };
            AddSharedObject(resPath, tags, "");
            FmodDiagnostics.Log($"Export: Registered shared object: {resPath} with tags [{string.Join(", ", tags)}]");
        }

        // Export FMOD Banks (either pack directly into .pck or copy as loose files)
        var sourceBanksDir = ProjectSettings.GlobalizePath(FmodServerConfig.BanksPath);
        if (!Directory.Exists(sourceBanksDir))
            // Fallback to default if custom setting path doesn't exist
            sourceBanksDir = ProjectSettings.GlobalizePath("res://FMODStudioProject/Build/Desktop");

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
                }
            }
        }
        else
        {
            FmodDiagnostics.LogWarning($"Banks source directory does not exist: '{sourceBanksDir}'.");
        }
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
            }
        ];
    }

    public override string _GetName()
    {
        return "FmodGD";
    }
}
#endif