namespace Addons.FmodGD.Studio;

/// <summary>
///     Settings for advanced features like configuring memory and CPU usage in FMOD Studio.
/// </summary>
public struct StudioAdvancedSettings
{
    /// <summary>
    ///     Command queue size for studio async processing. Units: Bytes.
    ///     Default: 32768
    /// </summary>
    public uint CommandQueueSize { get; set; }

    /// <summary>
    ///     Initial size to allocate for handles. Memory for handles will grow as needed in pages. Units: Bytes.
    ///     Default: 8192 * sizeof(void*)
    /// </summary>
    public uint HandleInitialSize { get; set; }

    /// <summary>
    ///     Update period of Studio when in async mode, in milliseconds. Will be quantized to the nearest multiple of mixer duration. Units: Milliseconds.
    ///     Default: 20
    /// </summary>
    public int StudioUpdatePeriod { get; set; }

    /// <summary>
    ///     Size in bytes of sample data to retain in memory when no longer used, to avoid repeated disk I/O. Use -1 to disable. Units: Bytes.
    ///     Default: 262144
    /// </summary>
    public int IdleSampleDataPoolSize { get; set; }

    /// <summary>
    ///     Specify the schedule delay for streams, in samples. Lower values can reduce latency when scheduling events containing streams but may cause scheduling issues if too small. Units: Samples.
    ///     Default: 8192
    /// </summary>
    public uint StreamingScheduleDelay { get; set; }

    /// <summary>
    ///     Specify the key for loading sounds from encrypted banks.
    /// </summary>
    public string? EncryptionKey { get; set; }
}
