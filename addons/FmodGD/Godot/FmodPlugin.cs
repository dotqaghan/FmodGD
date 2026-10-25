#if TOOLS
using System;
using Addons.FmodGD.Editor;
using Godot;
using Godot.Collections;
using Array = System.Array;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

[Tool]
public partial class FmodPlugin : EditorPlugin, ISerializationListener
{
    private FmodBankWatcher? _bankWatcher;
    private FmodEventEmitter3DGizmoPlugin? _emitter3DGizmoPlugin;
    private FmodProjectExplorer? _explorerWindow;
    private FmodExportPlugin? _exportPlugin;
    private FmodInspectorPlugin? _inspectorPlugin;
    private bool _isTornDown = true;
    private FmodListener3DGizmoPlugin? _listener3DGizmoPlugin;
    private Button? _toolbarButton;

    public void OnBeforeSerialize()
    {
        Teardown();
    }

    public void OnAfterDeserialize()
    {
        Setup();
    }

    public override void _EnterTree()
    {
        Setup();
    }

    private void Setup()
    {
        if (!_isTornDown) return;
        _isTornDown = false;
        FmodServer.ResetShutdownState();

        // Make sure the FMOD native library resolver is registered.
        FmodNativeLibraryResolver.EnsureRegistered();

        // Autoload singleton registration: only add if not already registered in ProjectSettings
        if (!ProjectSettings.HasSetting("autoload/FmodGD"))
            AddAutoloadSingleton("FmodGD", "res://addons/FmodGD/Godot/Server/FmodServer.cs");

        _exportPlugin = new FmodExportPlugin();
        AddExportPlugin(_exportPlugin);

        // The configuration of the FmodServer class should all be in the project settings with this:
        var newlyAdded = false;
        newlyAdded |= RegisterSetting("fmod/config/banks_path", Variant.Type.String,
            "res://FMODStudioProject/Build/Desktop", PropertyHint.Dir, isBasic: true);
        newlyAdded |= RegisterSetting("fmod/config/is_live_update_enabled", Variant.Type.Bool, true, isBasic: true);
        newlyAdded |= RegisterSetting("fmod/config/live_update_port", Variant.Type.Int, 9264, PropertyHint.Range,
            "1024,65535,1");
        newlyAdded |= RegisterSetting("fmod/config/allow_live_update_in_release", Variant.Type.Bool, false);
        newlyAdded |= RegisterSetting("fmod/config/is_memory_tracking_enabled", Variant.Type.Bool, false);
        newlyAdded |= RegisterSetting("fmod/config/memory_pool_size_mb", Variant.Type.Int, 0);
        newlyAdded |= RegisterSetting("fmod/config/dsp_buffer_size", Variant.Type.Int, 1024, PropertyHint.Enum,
            "64,128,256,512,1024,2048,4048");
        newlyAdded |= RegisterSetting("fmod/config/dsp_buffer_count", Variant.Type.Int, 4);
        newlyAdded |= RegisterSetting("fmod/config/sample_rate", Variant.Type.Int, 48000, PropertyHint.Enum,
            "11025,22050,32000,44100,48000,96000");
        newlyAdded |= RegisterSetting("fmod/config/output_type", Variant.Type.Int, 0, PropertyHint.Enum,
            "Autodetect:0,Unknown:1,NoSound:2,WavWriter:3,NoSoundNrt:4,WavWriterNrt:5,WasApi:6,Asio:7,PulseAudio:8,Alsa:9,CoreAudio:10,AudioTrack:11,OpenSl:12,AudioOut:13,Audio3D:14,Webaudio:15",
            true);
        newlyAdded |= RegisterSetting("fmod/config/speaker_mode", Variant.Type.Int, 3, PropertyHint.Enum,
            "Default:0,Raw:1,Mono:2,Stereo:3,Quad:4,Surround:5,5.1:6,7.1:7,7.1.4:8");
        newlyAdded |= RegisterSetting("fmod/config/raw_speakers_count", Variant.Type.Int, 0);
        newlyAdded |= RegisterSetting("fmod/config/channel_count", Variant.Type.Int, 1024);

        newlyAdded |= RegisterSetting("fmod/3d/doppler_scale", Variant.Type.Float, 1.0f);
        newlyAdded |= RegisterSetting("fmod/3d/distance_factor", Variant.Type.Float, 1.0f);
        newlyAdded |= RegisterSetting("fmod/3d/rolloff_scale", Variant.Type.Float, 1.0f);

        newlyAdded |= RegisterSetting("fmod/2d/pixels_per_meter", Variant.Type.Float, 100.0f, isBasic: true);

        newlyAdded |= RegisterSetting("fmod/debug/missing_asset_behavior", Variant.Type.Int, 0, PropertyHint.Enum,
            "Error:0,Warning:1,Silent:2", true);
        newlyAdded |= RegisterSetting("fmod/debug/enable_vfs_error_logging", Variant.Type.Bool, true);
        newlyAdded |= RegisterSetting("fmod/debug/use_logging_library", Variant.Type.Int, 0, PropertyHint.Enum,
            "Auto (Debug flag):0,Force Logging (fmodL):1,Force Release (fmod):2", true);
        newlyAdded |= RegisterSetting("fmod/debug/debug_level", Variant.Type.Int, 3, PropertyHint.Enum,
            "None:0,Error:1,Warning:2,Log:3,Verbose:4", true);
        newlyAdded |= RegisterSetting("fmod/debug/debug_mode", Variant.Type.Int, 0, PropertyHint.Enum,
            "TTY:0,File:1,Callback:2");
        newlyAdded |= RegisterSetting("fmod/debug/debug_file_path", Variant.Type.String, "user://fmod.log");
        newlyAdded |= RegisterSetting("fmod/debug/overlay_mode", Variant.Type.Int, 0, PropertyHint.Enum,
            "Disabled:0,Enabled:1,Development:2", true);
        newlyAdded |= RegisterSetting("fmod/debug/overlay_position", Variant.Type.Int, 0, PropertyHint.Enum,
            "TopLeft:0,TopCenter:1,TopRight:2,BottomLeft:3,BottomCenter:4,BottomRight:5,Center:6");
        newlyAdded |= RegisterSetting("fmod/debug/overlay_font_size", Variant.Type.Int, 14, PropertyHint.Range,
            "8,32,1");
        newlyAdded |= RegisterSetting("fmod/debug/overlay_toggle_action", Variant.Type.String, "");
        newlyAdded |= RegisterSetting("fmod/debug/enable_performance_monitors", Variant.Type.Bool, true, isBasic: true);

        newlyAdded |= RegisterSetting("fmod/plugins/plugins_base_path", Variant.Type.String,
            "res://FMODStudioProject/Plugins", PropertyHint.Dir);
        newlyAdded |= RegisterSetting("fmod/plugins/plugins", Variant.Type.PackedStringArray, Array.Empty<string>());

        newlyAdded |= RegisterSetting("fmod/lifecycle/suspend_on_pause", Variant.Type.Bool, true);
        newlyAdded |= RegisterSetting("fmod/lifecycle/suspend_on_focus_loss", Variant.Type.Bool, false);

        newlyAdded |= RegisterSetting("fmod/banks/auto_refresh_banks", Variant.Type.Bool, true, isBasic: true);
        newlyAdded |= RegisterSetting("fmod/banks/bank_refresh_cooldown", Variant.Type.Float, 1.5f);

        if (newlyAdded) ProjectSettings.Save();

        // Register 3D Gizmo Plugins
        _emitter3DGizmoPlugin = new FmodEventEmitter3DGizmoPlugin();
        AddNode3DGizmoPlugin(_emitter3DGizmoPlugin);

        _listener3DGizmoPlugin = new FmodListener3DGizmoPlugin();
        AddNode3DGizmoPlugin(_listener3DGizmoPlugin);

        // Register FileSystem Bank Watcher
        _bankWatcher = new FmodBankWatcher();
        _bankWatcher.Start();

        // Register Tools menu item (use named Callable method, avoiding ManagedCallableCustom delegate handles)
        RemoveToolMenuItem("FMOD: Refresh Banks");
        AddToolMenuItem("FMOD: Refresh Banks", new Callable(this, MethodName.OnRefreshBanksMenuPressed));

        // Register Inspector Plugin
        _inspectorPlugin = new FmodInspectorPlugin();
        AddInspectorPlugin(_inspectorPlugin);

        // Configure the project explorer button
        _toolbarButton = new Button
        {
            Icon = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodStudio.svg"),
            TooltipText = "FMOD Studio Project Explorer",
            ThemeTypeVariation = "FlatButton",
            CustomMinimumSize = new Vector2(24, 24),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        _toolbarButton.Connect(BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnToolbarButtonPressed));
        AddControlToContainer(CustomControlContainer.Toolbar, _toolbarButton);
    }

    public override void _EnablePlugin()
    {
        if (!ProjectSettings.HasSetting("autoload/FmodGD"))
            AddAutoloadSingleton("FmodGD", "res://addons/FmodGD/Godot/Server/FmodServer.cs");
    }

    public override void _DisablePlugin()
    {
        if (ProjectSettings.HasSetting("autoload/FmodGD"))
            RemoveAutoloadSingleton("FmodGD");
    }

    public override void _ExitTree()
    {
        Teardown();
    }

    private void Teardown()
    {
        if (_isTornDown) return;
        _isTornDown = true;

        // 1. Pure C# background watcher thread cleanup
        if (_bankWatcher != null)
        {
            _bankWatcher.Stop();
            _bankWatcher.Dispose();
            _bankWatcher = null;
        }

        // 2. Explorer window cleanup
        if (_explorerWindow != null)
        {
            if (IsInstanceValid(_explorerWindow))
            {
                _explorerWindow.QueueFree();
                GC.SuppressFinalize(_explorerWindow);
            }

            _explorerWindow = null;
        }

        // 3. Toolbar button cleanup
        if (_toolbarButton != null)
        {
            if (IsInstanceValid(_toolbarButton))
            {
                if (IsInstanceValid(this))
                    RemoveControlFromContainer(CustomControlContainer.Toolbar, _toolbarButton);
                _toolbarButton.QueueFree();
                GC.SuppressFinalize(_toolbarButton);
            }

            _toolbarButton = null;
        }

        // 4. Godot EditorPlugin registrations (must be guarded by GodotObject.IsInstanceValid(this))
        if (IsInstanceValid(this))
        {
            RemoveToolMenuItem("FMOD: Refresh Banks");

            if (_inspectorPlugin != null)
            {
                if (IsInstanceValid(_inspectorPlugin))
                    RemoveInspectorPlugin(_inspectorPlugin);
                _inspectorPlugin.Dispose();
                _inspectorPlugin = null;
            }

            if (_emitter3DGizmoPlugin != null)
            {
                if (IsInstanceValid(_emitter3DGizmoPlugin))
                    RemoveNode3DGizmoPlugin(_emitter3DGizmoPlugin);
                _emitter3DGizmoPlugin.Dispose();
                _emitter3DGizmoPlugin = null;
            }

            if (_listener3DGizmoPlugin != null)
            {
                if (IsInstanceValid(_listener3DGizmoPlugin))
                    RemoveNode3DGizmoPlugin(_listener3DGizmoPlugin);
                _listener3DGizmoPlugin.Dispose();
                _listener3DGizmoPlugin = null;
            }

            if (_exportPlugin != null)
            {
                if (IsInstanceValid(_exportPlugin))
                    RemoveExportPlugin(_exportPlugin);
                _exportPlugin.Dispose();
                _exportPlugin = null;
            }
        }
        else
        {
            _inspectorPlugin?.Dispose();
            _inspectorPlugin = null;
            _emitter3DGizmoPlugin?.Dispose();
            _emitter3DGizmoPlugin = null;
            _listener3DGizmoPlugin?.Dispose();
            _listener3DGizmoPlugin = null;
            _exportPlugin?.Dispose();
            _exportPlugin = null;
        }

        // 5. Shutdown FmodServer runtime (stops audio, drops monitors, releases studio/core native systems)
        FmodServer.Shutdown();

        // 6. Flush pending garbage collections and finalizers on the main thread while CSharpLanguage is still alive
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    public override void _Process(double delta)
    {
        if (_isTornDown) return;
        _bankWatcher?.Update(delta);
        if (Engine.IsEditorHint() && FmodServer.HasInstance) FmodServer.Instance?.Update(delta);
    }

    private void OnRefreshBanksMenuPressed()
    {
        FmodServer.Instance?.RefreshBanks();
        FmodDiagnostics.Log("Manual bank refresh triggered via Tools menu.");
    }

    private void OnToolbarButtonPressed()
    {
        // lazily create the project explorer window
        if (!IsInstanceValid(_explorerWindow))
        {
            _explorerWindow = new FmodProjectExplorer();
            var baseCtrl = EditorInterface.Singleton?.GetBaseControl();
            baseCtrl?.AddChild(_explorerWindow);
        }

        _explorerWindow?.PopupCentered();
    }

    private static bool RegisterSetting(string name, Variant.Type type, Variant defaultValue,
        PropertyHint hint = PropertyHint.None, string hintString = "", bool isBasic = false)
    {
        var isNew = false;
        if (!ProjectSettings.HasSetting(name))
        {
            ProjectSettings.SetSetting(name, defaultValue);
            isNew = true;
        }

        ProjectSettings.SetInitialValue(name, defaultValue);
        ProjectSettings.SetAsBasic(name, isBasic);
        var info = new Dictionary
        {
            { "name", name }, { "type", (int)type }, { "hint", (int)hint }, { "hint_string", hintString }
        };
        ProjectSettings.AddPropertyInfo(info);
        return isNew;
    }
}
#endif
