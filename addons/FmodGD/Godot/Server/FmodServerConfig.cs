using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using Godot;

namespace Addons.FmodGD;

/// <summary>
///     Controls diagnostic reporting behavior when an audio event, parameter, bus, or bank asset is not found.
/// </summary>
public enum MissingAssetBehavior
{
    Error = 0,
    Warning = 1,
    Silent = 2
}

/// <summary>
///     Centralized configuration provider reading FMOD settings from Godot ProjectSettings.
/// </summary>
public static class FmodServerConfig
{
    private static bool? _stopEventsOutsideMaxDistanceOverride;

    public static string BanksPath => ProjectSettings.HasSetting("fmod/config/banks_path")
        ? ProjectSettings.GetSetting("fmod/config/banks_path").AsString()
        : "res://FMODStudioProject/Build/Desktop";

    public static bool PackBanksIntoPck =>
        !ProjectSettings.HasSetting("fmod/export/pack_banks_into_pck") ||
        ProjectSettings.GetSetting("fmod/export/pack_banks_into_pck").AsBool();

    public static string EncryptionKey => ProjectSettings.HasSetting("fmod/encryption/key")
        ? ProjectSettings.GetSetting("fmod/encryption/key").AsString()
        : "";

    public static string DefaultLocale => ProjectSettings.HasSetting("fmod/localization/default_locale")
        ? ProjectSettings.GetSetting("fmod/localization/default_locale").AsString()
        : "en";

    public static string[] Locales
    {
        get
        {
            if (ProjectSettings.HasSetting("fmod/localization/locales"))
            {
                var val = ProjectSettings.GetSetting("fmod/localization/locales");
                if (val.VariantType == Variant.Type.PackedStringArray || val.VariantType == Variant.Type.Array)
                    return val.AsStringArray();
                var str = val.AsString();
                if (!string.IsNullOrWhiteSpace(str))
                    return str.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            }

            return ["en"];
        }
    }

    public static float PixelsPerMeter
    {
        get
        {
            if (ProjectSettings.HasSetting("fmod/2d/pixels_per_meter"))
            {
                var ppm = (float)ProjectSettings.GetSetting("fmod/2d/pixels_per_meter").AsDouble();
                if (ppm > 0f) return ppm;
            }

            return 100.0f;
        }
    }

    public static int MemoryPoolSizeMb =>
        ProjectSettings.HasSetting("fmod/config/memory_pool_size_mb")
            ? ProjectSettings.GetSetting("fmod/config/memory_pool_size_mb").AsInt32()
            : 0;

    public static int DspBufferSize =>
        ProjectSettings.HasSetting("fmod/config/dsp_buffer_size")
            ? ProjectSettings.GetSetting("fmod/config/dsp_buffer_size").AsInt32()
            : 1024;

    public static int DspBufferCount =>
        ProjectSettings.HasSetting("fmod/config/dsp_buffer_count")
            ? ProjectSettings.GetSetting("fmod/config/dsp_buffer_count").AsInt32()
            : 4;

    public static int SampleRate =>
        ProjectSettings.HasSetting("fmod/config/sample_rate")
            ? ProjectSettings.GetSetting("fmod/config/sample_rate").AsInt32()
            : 48000;

    public static int OutputType =>
        ProjectSettings.HasSetting("fmod/config/output_type")
            ? ProjectSettings.GetSetting("fmod/config/output_type").AsInt32()
            : 0; // Autodetect

    public static int SpeakerMode =>
        ProjectSettings.HasSetting("fmod/config/speaker_mode")
            ? ProjectSettings.GetSetting("fmod/config/speaker_mode").AsInt32()
            : 3; // Stereo

    public static int RawSpeakersCount =>
        ProjectSettings.HasSetting("fmod/config/raw_speakers_count")
            ? ProjectSettings.GetSetting("fmod/config/raw_speakers_count").AsInt32()
            : 0;

    public static int ChannelCount =>
        ProjectSettings.HasSetting("fmod/config/channel_count")
            ? ProjectSettings.GetSetting("fmod/config/channel_count").AsInt32()
            : 1024;

    public static bool IsLiveUpdateEnabled =>
        !ProjectSettings.HasSetting("fmod/config/is_live_update_enabled") ||
        ProjectSettings.GetSetting("fmod/config/is_live_update_enabled").AsBool();

    public static int LiveUpdatePort =>
        ProjectSettings.HasSetting("fmod/config/live_update_port")
            ? ProjectSettings.GetSetting("fmod/config/live_update_port").AsInt32()
            : 9264;

    public static bool AllowLiveUpdateInRelease =>
        ProjectSettings.HasSetting("fmod/config/allow_live_update_in_release") &&
        ProjectSettings.GetSetting("fmod/config/allow_live_update_in_release").AsBool();

    public static bool IsMemoryTrackingEnabled =>
        ProjectSettings.HasSetting("fmod/config/is_memory_tracking_enabled") &&
        ProjectSettings.GetSetting("fmod/config/is_memory_tracking_enabled").AsBool();

    public static float DopplerScale =>
        ProjectSettings.HasSetting("fmod/3d/doppler_scale")
            ? (float)ProjectSettings.GetSetting("fmod/3d/doppler_scale").AsDouble()
            : 1.0f;

    public static float DistanceFactor =>
        ProjectSettings.HasSetting("fmod/3d/distance_factor")
            ? (float)ProjectSettings.GetSetting("fmod/3d/distance_factor").AsDouble()
            : 1.0f;

    public static float RolloffScale =>
        ProjectSettings.HasSetting("fmod/3d/rolloff_scale")
            ? (float)ProjectSettings.GetSetting("fmod/3d/rolloff_scale").AsDouble()
            : 1.0f;

    /// <summary>
    ///     If enabled, 3D one-shots triggered outside their maximum attenuation distance will be culled immediately,
    ///     and looping emitters outside attenuation range will be virtualized to preserve audio voices.
    ///     Maps to project setting 'fmod/general/stop_events_outside_max_distance'.
    /// </summary>
    public static bool StopEventsOutsideMaxDistance
    {
        get => _stopEventsOutsideMaxDistanceOverride ?? (
            ProjectSettings.HasSetting("fmod/general/stop_events_outside_max_distance") &&
            ProjectSettings.GetSetting("fmod/general/stop_events_outside_max_distance").AsBool());
        set => _stopEventsOutsideMaxDistanceOverride = value;
    }

    public static MissingAssetBehavior MissingAssetBehavior =>
        ProjectSettings.HasSetting("fmod/debug/missing_asset_behavior")
            ? (MissingAssetBehavior)ProjectSettings.GetSetting("fmod/debug/missing_asset_behavior").AsInt32()
            : MissingAssetBehavior.Error;

    public static bool EnableVfsErrorLogging =>
        !ProjectSettings.HasSetting("fmod/debug/enable_vfs_error_logging") ||
        ProjectSettings.GetSetting("fmod/debug/enable_vfs_error_logging").AsBool();

    public static int DebugLevel =>
        ProjectSettings.HasSetting("fmod/debug/debug_level")
            ? ProjectSettings.GetSetting("fmod/debug/debug_level").AsInt32()
            : 1;

    public static int DebugMode =>
        ProjectSettings.HasSetting("fmod/debug/debug_mode")
            ? ProjectSettings.GetSetting("fmod/debug/debug_mode").AsInt32()
            : 0;

    public static string DebugFilePath =>
        ProjectSettings.HasSetting("fmod/debug/debug_file_path")
            ? ProjectSettings.GetSetting("fmod/debug/debug_file_path").AsString()
            : "user://fmod.log";

    public static int OverlayMode =>
        ProjectSettings.HasSetting("fmod/debug/overlay_mode")
            ? ProjectSettings.GetSetting("fmod/debug/overlay_mode").AsInt32()
            : 0;

    public static int OverlayPosition =>
        ProjectSettings.HasSetting("fmod/debug/overlay_position")
            ? ProjectSettings.GetSetting("fmod/debug/overlay_position").AsInt32()
            : 0;

    public static int OverlayFontSize =>
        ProjectSettings.HasSetting("fmod/debug/overlay_font_size")
            ? ProjectSettings.GetSetting("fmod/debug/overlay_font_size").AsInt32()
            : 14;

    public static string OverlayToggleAction =>
        ProjectSettings.HasSetting("fmod/debug/overlay_toggle_action")
            ? ProjectSettings.GetSetting("fmod/debug/overlay_toggle_action").AsString()
            : "";

    public static bool EnablePerformanceMonitors =>
        !ProjectSettings.HasSetting("fmod/debug/enable_performance_monitors") ||
        ProjectSettings.GetSetting("fmod/debug/enable_performance_monitors").AsBool();

    public static bool SuspendOnPause =>
        !ProjectSettings.HasSetting("fmod/lifecycle/suspend_on_pause") ||
        ProjectSettings.GetSetting("fmod/lifecycle/suspend_on_pause").AsBool();

    public static bool SuspendOnFocusLoss =>
        ProjectSettings.HasSetting("fmod/lifecycle/suspend_on_focus_loss") &&
        ProjectSettings.GetSetting("fmod/lifecycle/suspend_on_focus_loss").AsBool();

    public static string PluginsBasePath =>
        ProjectSettings.HasSetting("fmod/plugins/plugins_base_path")
            ? ProjectSettings.GetSetting("fmod/plugins/plugins_base_path").AsString()
            : "res://FMODStudioProject/Plugins";

    public static string[] Plugins =>
        ProjectSettings.HasSetting("fmod/plugins/plugins")
            ? ProjectSettings.GetSetting("fmod/plugins/plugins").AsStringArray()
            : [];

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Dynamic optional lookup of Phonon resolver")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Dynamic optional lookup of Phonon resolver")]
    public static string ResolvePluginPath(string plugin)
    {
        if (string.IsNullOrWhiteSpace(plugin)) return "";

        // 1. If an external plugin provider (such as PhononGD) is present, resolve dynamically without hard compile-time dependency
        try
        {
            var assembly = typeof(FmodServerConfig).Assembly;
            var phononType = assembly.GetType("PhononGD.PhononNativeLibraryResolver");
            if (phononType != null)
            {
                var method = phononType.GetMethod("FindLibraryPath", BindingFlags.Public | BindingFlags.Static);
                if (method != null)
                {
                    var phononPath = method.Invoke(null, [plugin]) as string;
                    if (!string.IsNullOrEmpty(phononPath) && File.Exists(phononPath)) return phononPath;
                }
            }
        }
        catch (Exception)
        {
        }

        var ext = OS.GetName() switch
        {
            "Windows" => ".dll",
            "macOS" => ".dylib",
            _ => ".so"
        };

        var pluginPath = plugin;
        var currentExt = Path.GetExtension(pluginPath);
        if (!string.IsNullOrEmpty(currentExt) && currentExt != ext) pluginPath = Path.ChangeExtension(pluginPath, ext);

        if (!pluginPath.Contains("://") && !pluginPath.StartsWith("/"))
            pluginPath = PluginsBasePath.TrimEnd('/') + "/" + pluginPath.TrimStart('/');

        var absolutePath = ProjectSettings.GlobalizePath(pluginPath);
        if (File.Exists(absolutePath)) return absolutePath;

        var fileName = Path.GetFileName(pluginPath);

        // 2. On Android, native libraries reside in the app's native library directory and are loaded by filename
        if (OperatingSystem.IsAndroid()) return fileName;
        try
        {
            var exePath = OS.GetExecutablePath();
            if (!string.IsNullOrEmpty(exePath))
            {
                var exeDir = exePath.GetBaseDir();
                var exeCandidate = Path.Combine(exeDir, fileName);
                if (File.Exists(exeCandidate))
                    return exeCandidate;
            }
        }
        catch (Exception)
        {
        }

        // 3. Check AppContext.BaseDirectory
        if (!string.IsNullOrEmpty(AppContext.BaseDirectory))
        {
            var fallbackPath = Path.Combine(AppContext.BaseDirectory, fileName);
            if (File.Exists(fallbackPath))
                return fallbackPath;

            // 4. Check parent of AppContext (data_<app>_<platform>_<arch>/..)
            try
            {
                var parentCandidate = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", fileName));
                if (File.Exists(parentCandidate))
                    return parentCandidate;
            }
            catch (Exception)
            {
            }
        }

        // 5. macOS app bundle directories
        if (OS.GetName() == "macOS")
            try
            {
                var exePath = OS.GetExecutablePath();
                if (!string.IsNullOrEmpty(exePath))
                {
                    var exeDir = exePath.GetBaseDir();
                    var fwCandidate = Path.GetFullPath(Path.Combine(exeDir, "..", "Frameworks", fileName));
                    if (File.Exists(fwCandidate)) return fwCandidate;
                    var piCandidate = Path.GetFullPath(Path.Combine(exeDir, "..", "PlugIns", fileName));
                    if (File.Exists(piCandidate)) return piCandidate;
                }
            }
            catch (Exception)
            {
            }

        return absolutePath;
    }
}