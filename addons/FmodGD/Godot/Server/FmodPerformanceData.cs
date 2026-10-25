using System;
using Addons.FmodGD.Interop;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     A snapshot of all the telemetry of the FMOD engine.
/// </summary>
[Tool]
[GlobalClass]
public partial class FmodPerformanceData : RefCounted
{
    private long _prevOtherBytes;
    private long _prevSampleBytes;
    private long _prevStreamBytes;

    // CPU Metrics (%)
    [Export] public float TotalCpu { get; internal set; }
    [Export] public float Dsp { get; internal set; }
    [Export] public float Geometry { get; internal set; }
    [Export] public float Stream { get; internal set; }
    [Export] public float Update { get; internal set; }
    [Export] public float Studio { get; internal set; }
    [Export] public float Convolution1 { get; internal set; }
    [Export] public float Convolution2 { get; internal set; }

    // Memory Metrics
    [Export] public long CurrentlyAllocatedBytes { get; internal set; }
    [Export] public long PeakAllocatedBytes { get; internal set; }
    [Export] public float CurrentlyAllocatedMb { get; internal set; }
    [Export] public float PeakAllocatedMb { get; internal set; }

    // Channels / Voice Allocation
    [Export] public int RealChannelsPlaying { get; internal set; }
    [Export] public int ChannelsPlaying { get; internal set; }

    // File I/O & Streaming Bandwidth
    [Export] public long SampleBytesRead { get; internal set; }
    [Export] public long StreamBytesRead { get; internal set; }
    [Export] public long OtherBytesRead { get; internal set; }
    [Export] public float SampleBytesReadMb { get; internal set; }
    [Export] public float StreamBytesReadMb { get; internal set; }
    [Export] public float OtherBytesReadMb { get; internal set; }
    [Export] public float SampleReadRateKb { get; internal set; }
    [Export] public float StreamReadRateKb { get; internal set; }
    [Export] public float OtherReadRateKb { get; internal set; }

    // Studio Command Buffer & Health
    [Export] public int CommandQueueUsageBytes { get; internal set; }
    [Export] public int CommandQueuePeakBytes { get; internal set; }
    [Export] public float CommandQueueUsageKb { get; internal set; }
    [Export] public float CommandQueuePeakKb { get; internal set; }
    [Export] public int CommandQueueStalls { get; internal set; }
    [Export] public float CommandQueueStallTime { get; internal set; }
    [Export] public int HandleCurrentUsage { get; internal set; }
    [Export] public int HandlePeakUsage { get; internal set; }

    // Asset & Scene Telemetry
    [Export] public int ActiveInstances { get; internal set; }
    [Export] public int LoadedBanks { get; internal set; }

    // Audio Output Telemetry (Master Bus)
    [Export] public float MasterRmsDb { get; internal set; } = -80.0f;
    [Export] public float MasterPeakDb { get; internal set; } = -80.0f;

    // Method is used to create callable's in FmodDiagnostics.cs, stems from issues I had with the editor crashing on
    // shutdown or reloads
    private float GetMetric(StringName name)
    {
        return (name?.ToString()) switch
        {
            "TotalCpu" => TotalCpu,
            "Dsp" => Dsp,
            "Geometry" => Geometry,
            "Stream" => Stream,
            "Update" => Update,
            "Studio" => Studio,
            "Convolution1" => Convolution1,
            "Convolution2" => Convolution2,
            "CurrentlyAllocatedMb" => CurrentlyAllocatedMb,
            "PeakAllocatedMb" => PeakAllocatedMb,
            "RealChannelsPlaying" => RealChannelsPlaying,
            "ChannelsPlaying" => ChannelsPlaying,
            "SampleReadRateKb" => SampleReadRateKb,
            "StreamReadRateKb" => StreamReadRateKb,
            "SampleBytesReadMb" => SampleBytesReadMb,
            "StreamBytesReadMb" => StreamBytesReadMb,
            "OtherBytesReadMb" => OtherBytesReadMb,
            "CommandQueueUsageKb" => CommandQueueUsageKb,
            "CommandQueuePeakKb" => CommandQueuePeakKb,
            "CommandQueueStalls" => CommandQueueStalls,
            "ActiveInstances" => ActiveInstances,
            "LoadedBanks" => LoadedBanks,
            _ => 0.0f
        };
    }

    internal void UpdateSnapshot(
        double delta,
        in Fmod.Studio.CpuUsage studioCpu,
        in Fmod.CpuUsage coreCpu,
        int currentAlloc,
        int maxAlloc,
        long sampleBytes,
        long streamBytes,
        long otherBytes,
        int channels,
        int realChannels,
        in Fmod.Studio.BufferUsage bufferUsage,
        int loadedBanksCount,
        int activeInstancesCount)
    {
        // CPU
        Dsp = coreCpu.Dsp;
        Geometry = coreCpu.Geometry;
        Stream = coreCpu.Stream;
        Update = coreCpu.Update;
        Convolution1 = coreCpu.Convolution1;
        Convolution2 = coreCpu.Convolution2;
        Studio = studioCpu.Update;
        TotalCpu = Dsp + Geometry + Stream + Update;

        // Memory
        CurrentlyAllocatedBytes = currentAlloc;
        PeakAllocatedBytes = maxAlloc;
        CurrentlyAllocatedMb = currentAlloc / (1024.0f * 1024.0f);
        PeakAllocatedMb = maxAlloc / (1024.0f * 1024.0f);

        // Channels
        ChannelsPlaying = channels;
        RealChannelsPlaying = realChannels;

        // File I/O cumulative
        SampleBytesRead = sampleBytes;
        StreamBytesRead = streamBytes;
        OtherBytesRead = otherBytes;
        SampleBytesReadMb = sampleBytes / (1024.0f * 1024.0f);
        StreamBytesReadMb = streamBytes / (1024.0f * 1024.0f);
        OtherBytesReadMb = otherBytes / (1024.0f * 1024.0f);

        // Instantaneous read rate (KB/s)
        if (delta > 0.0001)
        {
            var deltaSeconds = (float)delta;
            SampleReadRateKb = MathF.Max(0f, (sampleBytes - _prevSampleBytes) / (1024.0f * deltaSeconds));
            StreamReadRateKb = MathF.Max(0f, (streamBytes - _prevStreamBytes) / (1024.0f * deltaSeconds));
            OtherReadRateKb = MathF.Max(0f, (otherBytes - _prevOtherBytes) / (1024.0f * deltaSeconds));
        }

        _prevSampleBytes = sampleBytes;
        _prevStreamBytes = streamBytes;
        _prevOtherBytes = otherBytes;

        // Studio command buffer
        CommandQueueUsageBytes = bufferUsage.StudioCommandQueue.CurrentUsage;
        CommandQueuePeakBytes = bufferUsage.StudioCommandQueue.PeakUsage;
        CommandQueueUsageKb = CommandQueueUsageBytes / 1024.0f;
        CommandQueuePeakKb = CommandQueuePeakBytes / 1024.0f;
        CommandQueueStalls = bufferUsage.StudioCommandQueue.StallCount;
        CommandQueueStallTime = bufferUsage.StudioCommandQueue.StallTime;

        HandleCurrentUsage = bufferUsage.StudioHandle.CurrentUsage;
        HandlePeakUsage = bufferUsage.StudioHandle.PeakUsage;

        // Assets
        LoadedBanks = loadedBanksCount;
        ActiveInstances = activeInstancesCount;
    }

    public Godot.Collections.Dictionary ToDictionary()
    {
        return new Godot.Collections.Dictionary
        {
            {
                "cpu", new Godot.Collections.Dictionary
                {
                    { "total", TotalCpu },
                    { "dsp", Dsp },
                    { "studio", Studio },
                    { "geometry", Geometry },
                    { "stream", Stream },
                    { "update", Update },
                    { "convolution1", Convolution1 },
                    { "convolution2", Convolution2 }
                }
            },
            {
                "memory", new Godot.Collections.Dictionary
                {
                    { "current_bytes", CurrentlyAllocatedBytes },
                    { "peak_bytes", PeakAllocatedBytes },
                    { "current_mb", CurrentlyAllocatedMb },
                    { "peak_mb", PeakAllocatedMb }
                }
            },
            {
                "channels", new Godot.Collections.Dictionary
                {
                    { "total", ChannelsPlaying },
                    { "real", RealChannelsPlaying }
                }
            },
            {
                "file", new Godot.Collections.Dictionary
                {
                    { "sample_bytes", SampleBytesRead },
                    { "stream_bytes", StreamBytesRead },
                    { "other_bytes", OtherBytesRead },
                    { "sample_read_rate_kb", SampleReadRateKb },
                    { "stream_read_rate_kb", StreamReadRateKb }
                }
            },
            {
                "studio", new Godot.Collections.Dictionary
                {
                    { "command_queue_bytes", CommandQueueUsageBytes },
                    { "command_queue_peak_bytes", CommandQueuePeakBytes },
                    { "command_queue_stalls", CommandQueueStalls },
                    { "command_queue_stall_time", CommandQueueStallTime },
                    { "loaded_banks", LoadedBanks },
                    { "active_instances", ActiveInstances }
                }
            },
            {
                "audio", new Godot.Collections.Dictionary
                {
                    { "master_rms_db", MasterRmsDb },
                    { "master_peak_db", MasterPeakDb }
                }
            }
        };
    }

    /// <summary>
    ///     Outputs a summary of the current data
    /// </summary>
    public string FormatSummary()
    {
        return $"FMOD Telemetry:\n" +
               $"  CPU: Total={TotalCpu:F1}%, DSP={Dsp:F1}%, Studio={Studio:F1}%, Stream={Stream:F1}%\n" +
               $"  Memory: Current={CurrentlyAllocatedMb:F2} MB, Peak={PeakAllocatedMb:F2} MB\n" +
               $"  Channels: Real={RealChannelsPlaying}, Total={ChannelsPlaying}\n" +
               $"  File I/O: SampleRate={SampleReadRateKb:F1} KB/s, StreamRate={StreamReadRateKb:F1} KB/s\n" +
               $"  Studio: Stalls={CommandQueueStalls}, Instances={ActiveInstances}, Banks={LoadedBanks}\n" +
               $"  Master Level: {MasterRmsDb:F1} dB";
    }
}
