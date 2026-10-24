#if TOOLS
using System;
using System.Runtime.Loader;
using Addons.FmodGD.Editor;
using Godot;
using Godot.Collections;
using Array = System.Array;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

[Tool]
public partial class FmodPlugin : EditorPlugin
{
    private FmodBankWatcher? _bankWatcher;
    private FmodEventEmitter3DGizmoPlugin? _emitter3DGizmoPlugin;
    private FmodProjectExplorer? _explorerWindow;
    private FmodExportPlugin? _exportPlugin;
    private FmodInspectorPlugin? _inspectorPlugin;
    private FmodListener3DGizmoPlugin? _listener3DGizmoPlugin;
    private Button? _toolbarButton;
    private bool _isTornDown;

    public override void _EnterTree()
    {
        _isTornDown = false;

        var alc = AssemblyLoadContext.GetLoadContext(typeof(FmodPlugin).Assembly);
        if (alc is { IsCollectible: true })
        {
            alc.Unloading -= OnAssemblyUnloading;
            alc.Unloading += OnAssemblyUnloading;
        }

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
        newlyAdded |= RegisterSetting("fmod/config/live_update_port", Variant.Type.Int, 9264, PropertyHint.Range, "1024,65535,1");
        newlyAdded |= RegisterSetting("fmod/config/allow_live_update_in_release", Variant.Type.Bool, false);
        newlyAdded |= RegisterSetting("fmod/config/is_memory_tracking_enabled", Variant.Type.Bool, false);
        newlyAdded |= RegisterSetting("fmod/config/memory_pool_size_mb", Variant.Type.Int, 0);
        newlyAdded |= RegisterSetting("fmod/config/dsp_buffer_size", Variant.Type.Int, 1024, PropertyHint.Enum,
            "64,128,256,512,1024,2048,4048");
        newlyAdded |= RegisterSetting("fmod/config/dsp_buffer_count", Variant.Type.Int, 4);
        newlyAdded |= RegisterSetting("fmod/config/sample_rate", Variant.Type.Int, 48000, PropertyHint.Enum,
            "11025,22050,32000,44100,48000,96000");
        newlyAdded |= RegisterSetting("fmod/config/output_type", Variant.Type.Int, 0, PropertyHint.Enum,
            "Autodetect:0,Unknown:1,NoSound:2,WavWriter:3,NoSoundNrt:4,WavWriterNrt:5,WasApi:6,Asio:7,PulseAudio:8,Alsa:9,CoreAudio:10,AudioTrack:11,OpenSl:12,AudioOut:13,Audio3D:14,Webaudio:15", isBasic: true);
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
        try
        {
            RemoveToolMenuItem("FMOD: Refresh Banks");
        }
        catch
        {
            // ignored
        }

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
        _toolbarButton.Connect(Button.SignalName.Pressed, new Callable(this, MethodName.OnToolbarButtonPressed));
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

    private void OnAssemblyUnloading(AssemblyLoadContext alc)
    {
        try
        {
            Teardown();
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[FmodGD] Exception during assembly unloading: {ex}");
        }
    }

    public override void _ExitTree()
    {
        Teardown();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Teardown();
        base.Dispose(disposing);
    }

    private void Teardown()
    {
        if (_isTornDown) return;
        _isTornDown = true;

        var alc = AssemblyLoadContext.GetLoadContext(typeof(FmodPlugin).Assembly);
        if (alc != null) alc.Unloading -= OnAssemblyUnloading;

        // 1. Pure C# background watcher thread cleanup
        if (_bankWatcher != null)
        {
            try
            {
                _bankWatcher.Stop();
                _bankWatcher.Dispose();
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[FmodGD] Error stopping bank watcher: {ex.Message}");
            }
            _bankWatcher = null;
        }

        // 2. Explorer window cleanup
        if (_explorerWindow != null)
        {
            try
            {
                if (IsInstanceValid(_explorerWindow)) _explorerWindow.QueueFree();
            }
            catch { /* ignored */ }
            _explorerWindow = null;
        }

        // 3. Toolbar button cleanup
        if (_toolbarButton != null)
        {
            try
            {
                if (IsInstanceValid(_toolbarButton))
                {
                    if (_toolbarButton.IsConnected(Button.SignalName.Pressed, new Callable(this, MethodName.OnToolbarButtonPressed)))
                        _toolbarButton.Disconnect(Button.SignalName.Pressed, new Callable(this, MethodName.OnToolbarButtonPressed));

                    if (IsInstanceValid(this))
                        RemoveControlFromContainer(CustomControlContainer.Toolbar, _toolbarButton);
                    else
                        _toolbarButton.GetParent()?.RemoveChild(_toolbarButton);

                    _toolbarButton.QueueFree();
                }
            }
            catch (ObjectDisposedException) { }
            catch (Exception ex)
            {
                GD.PushWarning($"[FmodGD] Error removing toolbar button: {ex.Message}");
            }
            _toolbarButton = null;
        }

        // 4. Godot EditorPlugin registrations (must be guarded by IsInstanceValid(this))
        if (IsInstanceValid(this))
        {
            try
            {
                RemoveToolMenuItem("FMOD: Refresh Banks");
            }
            catch (ObjectDisposedException) { }
            catch (Exception ex)
            {
                GD.PushWarning($"[FmodGD] Error removing tool menu item: {ex.Message}");
            }

            if (_inspectorPlugin != null)
            {
                try
                {
                    if (IsInstanceValid(_inspectorPlugin)) RemoveInspectorPlugin(_inspectorPlugin);
                }
                catch (ObjectDisposedException) { }
                catch (Exception ex)
                {
                    GD.PushWarning($"[FmodGD] Error removing inspector plugin: {ex.Message}");
                }
                _inspectorPlugin = null;
            }

            if (_emitter3DGizmoPlugin != null)
            {
                try
                {
                    if (IsInstanceValid(_emitter3DGizmoPlugin)) RemoveNode3DGizmoPlugin(_emitter3DGizmoPlugin);
                }
                catch (ObjectDisposedException) { }
                catch (Exception ex)
                {
                    GD.PushWarning($"[FmodGD] Error removing emitter gizmo plugin: {ex.Message}");
                }
                _emitter3DGizmoPlugin = null;
            }

            if (_listener3DGizmoPlugin != null)
            {
                try
                {
                    if (IsInstanceValid(_listener3DGizmoPlugin)) RemoveNode3DGizmoPlugin(_listener3DGizmoPlugin);
                }
                catch (ObjectDisposedException) { }
                catch (Exception ex)
                {
                    GD.PushWarning($"[FmodGD] Error removing listener gizmo plugin: {ex.Message}");
                }
                _listener3DGizmoPlugin = null;
            }

            if (_exportPlugin != null)
            {
                try
                {
                    if (IsInstanceValid(_exportPlugin)) RemoveExportPlugin(_exportPlugin);
                }
                catch (ObjectDisposedException) { }
                catch (Exception ex)
                {
                    GD.PushWarning($"[FmodGD] Error removing export plugin: {ex.Message}");
                }
                _exportPlugin = null;
            }
        }
        else
        {
            _inspectorPlugin = null;
            _emitter3DGizmoPlugin = null;
            _listener3DGizmoPlugin = null;
            _exportPlugin = null;
        }

        // 5. Shutdown FmodServer unconditionally (drops performance monitors, frees node, closes FMOD)
        try
        {
            FmodServer.Shutdown();
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[FmodGD] Error shutting down FmodServer: {ex.Message}");
        }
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
