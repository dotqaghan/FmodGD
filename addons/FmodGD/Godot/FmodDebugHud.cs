using System;
using System.Text;
using Addons.FmodGD.Core;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     An on-screen diagnostic HUD overlay for FmodGD, providing audio telemetry
/// </summary>
[Tool]
public partial class FmodDebugHud : CanvasLayer
{
    private const double UpdateInterval = 0.25;
    private readonly StringBuilder _sb = new();
    private Button _closeButton = null!;
    private VBoxContainer _contentBox = null!;
    private Vector2 _dragOffset;
    private HBoxContainer _headerBox = null!;

    private bool _isDragging;
    private Label _metricsLabel = null!;
    private Button _minimizeButton = null!;

    private FmodDsp? _mixerHeadDsp;
    private PanelContainer _panel = null!;
    private VBoxContainer _rootBox = null!;
    private double _timeSinceLastUpdate;
    private Label _titleLabel = null!;
    private StyleBoxFlat _vuFillStyle = null!;
    private ProgressBar _vuMeter = null!;

    public string LastMetricsText { get; private set; } = "";

    private float LastDb { get; set; } = -80.0f;

    public FmodServer.ScreenPosition CurrentPosition { get; set; } = FmodServer.ScreenPosition.TopLeft;
    public int FontSize { get; set; } = 14;

    public override void _Ready()
    {
        Layer = 1000;
        ProcessMode = ProcessModeEnum.Always;

        BuildUi();

        GetViewport()?.SizeChanged += OnViewportSizeChanged;

        CallDeferred(MethodName.ApplyInitialPosition);
    }

    public override void _ExitTree()
    {
        GetViewport()?.SizeChanged -= OnViewportSizeChanged;

        CleanupDsp();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;

        _timeSinceLastUpdate += delta;
        if (_timeSinceLastUpdate >= UpdateInterval)
        {
            _timeSinceLastUpdate = 0.0;
            UpdateTelemetry();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_isDragging) return;

        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                _isDragging = false;
                break;
            case InputEventMouseMotion mm:
            {
                var newPos = mm.GlobalPosition - _dragOffset;
                ClampAndSetPosition(newPos);
                break;
            }
        }
    }

    private void BuildUi()
    {
        _panel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop
        };

        var panelBg = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.12f, 0.88f),
            BorderColor = new Color(0.25f, 0.35f, 0.45f, 0.9f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        };
        _panel.AddThemeStyleboxOverride("panel", panelBg);

        _rootBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _rootBox.AddThemeConstantOverride("separation", 6);
        _panel.AddChild(_rootBox);

        // Header
        _headerBox = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = "Drag to move FMOD Debug HUD"
        };
        _headerBox.GuiInput += OnHeaderGuiInput;

        _titleLabel = new Label
        {
            Text = "FMOD Studio Debug",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        _titleLabel.AddThemeColorOverride("font_color", new Color(0.45f, 0.85f, 1.0f));
        _titleLabel.AddThemeFontSizeOverride("font_size", Mathf.Max(11, FontSize - 1));
        _headerBox.AddChild(_titleLabel);

        _minimizeButton = new Button
        {
            Text = "−",
            Flat = true,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(20, 20),
            TooltipText = "Minimize / Expand"
        };
        _minimizeButton.AddThemeFontSizeOverride("font_size", Mathf.Max(10, FontSize - 2));
        _minimizeButton.Pressed += OnMinimizePressed;
        _headerBox.AddChild(_minimizeButton);

        _closeButton = new Button
        {
            Text = "X",
            Flat = true,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(20, 20),
            TooltipText = "Close Overlay"
        };
        _closeButton.AddThemeFontSizeOverride("font_size", Mathf.Max(10, FontSize - 2));
        _closeButton.Pressed += OnClosePressed;
        _headerBox.AddChild(_closeButton);

        _rootBox.AddChild(_headerBox);

        // Content
        _contentBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _contentBox.AddThemeConstantOverride("separation", 6);

        _metricsLabel = new Label
        {
            Text = "Initializing FMOD telemetry...",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _metricsLabel.AddThemeFontSizeOverride("font_size", FontSize);
        _contentBox.AddChild(_metricsLabel);

        // VU Meter progress bar
        _vuMeter = new ProgressBar
        {
            MinValue = -80.0,
            MaxValue = 10.0,
            Value = -80.0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 6),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };

        var vuBg = new StyleBoxFlat
        {
            BgColor = new Color(0.12f, 0.14f, 0.18f, 0.8f),
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2
        };
        _vuFillStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.2f, 0.85f, 0.35f),
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2
        };
        _vuMeter.AddThemeStyleboxOverride("background", vuBg);
        _vuMeter.AddThemeStyleboxOverride("fill", _vuFillStyle);

        _contentBox.AddChild(_vuMeter);
        _rootBox.AddChild(_contentBox);

        AddChild(_panel);
    }

    private void OnMinimizePressed()
    {
        _contentBox.Visible = !_contentBox.Visible;
        _minimizeButton.Text = _contentBox.Visible ? "−" : "+";
    }

    private void OnClosePressed()
    {
        FmodServer.Instance?.Diagnostics.HideDebugHud();
    }

    private void OnHeaderGuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
            {
                if (mb.Pressed)
                {
                    _isDragging = true;
                    _dragOffset = mb.GlobalPosition - _panel.GlobalPosition;
                }
                else
                {
                    _isDragging = false;
                }

                break;
            }
            case InputEventMouseMotion mm when _isDragging:
            {
                var newPos = mm.GlobalPosition - _dragOffset;
                ClampAndSetPosition(newPos);
                break;
            }
        }
    }

    private void OnViewportSizeChanged()
    {
        ClampAndSetPosition(_panel.GlobalPosition);
    }

    private void ApplyInitialPosition()
    {
        SetPositionPreset(CurrentPosition, FontSize);
    }

    public void SetPositionPreset(FmodServer.ScreenPosition pos, int fontSize)
    {
        CurrentPosition = pos;
        FontSize = fontSize;

        var viewportRect = GetViewport()?.GetVisibleRect() ?? new Rect2(0, 0, 1280, 720);
        var viewportSize = viewportRect.Size;
        if (viewportSize.X < 200 || viewportSize.Y < 200)
            viewportSize = new Vector2(1280, 720);

        var width = fontSize * 20f;
        var height = fontSize * 7f;
        const float margin = 20f;

        var targetPos = pos switch
        {
            FmodServer.ScreenPosition.TopLeft => new Vector2(margin, margin),
            FmodServer.ScreenPosition.TopCenter => new Vector2((viewportSize.X - width) * 0.5f, margin),
            FmodServer.ScreenPosition.TopRight => new Vector2(viewportSize.X - width - margin, margin),
            FmodServer.ScreenPosition.BottomLeft => new Vector2(margin, viewportSize.Y - height - margin),
            FmodServer.ScreenPosition.BottomCenter => new Vector2((viewportSize.X - width) * 0.5f,
                viewportSize.Y - height - margin),
            FmodServer.ScreenPosition.BottomRight => new Vector2(viewportSize.X - width - margin,
                viewportSize.Y - height - margin),
            FmodServer.ScreenPosition.Center => new Vector2((viewportSize.X - width) * 0.5f,
                (viewportSize.Y - height) * 0.5f),
            _ => new Vector2(margin, margin)
        };

        ClampAndSetPosition(targetPos);
    }

    private void ClampAndSetPosition(Vector2 pos)
    {
        var viewportRect = GetViewport()?.GetVisibleRect() ?? new Rect2(0, 0, 1280, 720);
        var viewportSize = viewportRect.Size;
        if (viewportSize.X < 200 || viewportSize.Y < 200)
            viewportSize = new Vector2(1280, 720);

        var panelSize = _panel.Size;

        var (maxX, maxY) = (MathF.Max(0, viewportSize.X - panelSize.X), MathF.Max(0, viewportSize.Y - panelSize.Y));
        var clamped = new Vector2(Mathf.Clamp(pos.X, 0, maxX), Mathf.Clamp(pos.Y, 0, maxY));
        _panel.Position = clamped;
        _panel.GlobalPosition = clamped;
    }

    private void UpdateTelemetry()
    {
        var server = FmodServer.Instance;
        if (server is not { IsInitialized: true })
        {
            _metricsLabel.Text = "[FMOD] System not initialized or failed.";
            _metricsLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.4f, 0.4f));
            _vuMeter.Value = -80.0;
            return;
        }

        _metricsLabel.RemoveThemeColorOverride("font_color");

        try
        {
            _sb.Clear();

            var perf = server.PerformanceData;

            // CPU
            _sb.Append("CPU: dsp = ");
            _sb.Append(perf.Dsp.ToString("F1"));
            _sb.Append("%, studio = ");
            _sb.Append(perf.Studio.ToString("F1"));
            _sb.Append("%, total = ");
            _sb.Append(perf.TotalCpu.ToString("F1"));
            _sb.Append("%\n");

            // Memory
            _sb.Append("MEMORY: cur = ");
            _sb.Append(perf.CurrentlyAllocatedMb.ToString("F1"));
            _sb.Append("MB, peak = ");
            _sb.Append(perf.PeakAllocatedMb.ToString("F1"));
            _sb.Append("MB\n");

            // Channels
            _sb.Append("CHANNELS: real = ");
            _sb.Append(perf.RealChannelsPlaying);
            _sb.Append(", total = ");
            _sb.Append(perf.ChannelsPlaying);
            _sb.Append('\n');

            if (perf.CommandQueueStalls > 0)
            {
                _sb.Append("WARNING: Studio Stalls = ");
                _sb.Append(perf.CommandQueueStalls);
                _sb.Append('\n');
            }

            if (server.ActiveLiveUpdatePort > 0)
            {
                _sb.Append("LIVE UPDATE: ");
                _sb.Append(server.IsLiveUpdateConnected
                    ? $"Connected (Port {server.ActiveLiveUpdatePort})\n"
                    : $"Listening (Port {server.ActiveLiveUpdatePort})\n");
            }

            // Volume
            var db = -80.0f;
            try
            {
                if (_mixerHeadDsp == null || _mixerHeadDsp.IsDisposed)
                {
                    var masterGroup = server.CoreSystem.MasterChannelGroup;
                    _mixerHeadDsp = masterGroup.GetDsp(0);
                    _mixerHeadDsp.MeteringEnabled = (false, true);
                }

                var outputMetering = _mixerHeadDsp.MeteringInfo.OutputInfo;
                if (outputMetering.NumChannels > 0)
                {
                    var rms = 0f;
                    unsafe
                    {
                        for (var i = 0; i < outputMetering.NumChannels; i++)
                        {
                            var lvl = outputMetering.RmsLevel[i];
                            rms += lvl * lvl;
                        }
                    }

                    rms = MathF.Sqrt(rms / outputMetering.NumChannels);
                    db = rms > 0f ? 20.0f * MathF.Log10(rms * MathF.Sqrt(2.0f)) : -80.0f;
                    if (db > 10.0f) db = 10.0f;
                    if (db < -80.0f) db = -80.0f;
                }
            }
            catch
            {
                _mixerHeadDsp?.Dispose();
                _mixerHeadDsp = null;
                db = LastDb;
            }

            LastDb = db;
            perf.MasterRmsDb = db;
            _sb.Append("VOLUME: RMS = ");
            _sb.Append(db.ToString("F2"));
            _sb.Append("db");

            LastMetricsText = _sb.ToString();
            _metricsLabel.Text = LastMetricsText;

            _vuMeter.Value = db;
            _vuFillStyle.BgColor = db switch
            {
                < -12.0f => new Color(0.25f, 0.85f, 0.35f),
                < 0.0f => new Color(0.95f, 0.85f, 0.2f),
                _ => new Color(1.0f, 0.25f, 0.25f)
            };
        }
        catch (Exception ex)
        {
            _metricsLabel.Text = $"[FmodDebugHud] Error:\n{ex.Message}";
        }
    }

    private void CleanupDsp()
    {
        if (_mixerHeadDsp is not { IsDisposed: false }) return;

        try
        {
            _mixerHeadDsp.MeteringEnabled = (false, false);
        }
        catch
        {
            // ignored
        }

        _mixerHeadDsp.Dispose();
        _mixerHeadDsp = null;
    }
}
