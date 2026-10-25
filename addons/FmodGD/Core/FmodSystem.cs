using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     Management object from which all resources are created and played.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.System" />.
/// </remarks>
/// <summary>
///     Managed callback signature for 3D roll-off distance attenuation calculation.
/// </summary>
/// <param name="channelControl">The <see cref="FmodChannelControl"/> instance being evaluated.</param>
/// <param name="distance">Distance between the sound source and the listener.</param>
/// <returns>Attenuation factor from 0.0 (silent) to 1.0 (full volume).</returns>
public delegate float RolloffCallback(FmodChannelControl channelControl, float distance);

/// <summary>
///     Managed callback signature for system-level notifications and events.
/// </summary>
/// <param name="system">The <see cref="FmodSystem"/> instance firing the callback.</param>
/// <param name="type">Type of system event that occurred.</param>
/// <param name="commandData1">Event-specific command data pointer.</param>
/// <param name="commandData2">Event-specific command data pointer.</param>
/// <param name="userData">User data attached to the system.</param>
/// <returns><see cref="Fmod.Result.Ok"/> on success, or an appropriate error code.</returns>
public delegate Fmod.Result SystemCallback(FmodSystem system, Fmod.SystemCallbackType type, IntPtr commandData1,
    IntPtr commandData2, IntPtr userData);

/// <summary>
///     Managed callback signature for debug logging messages.
/// </summary>
/// <param name="flags">Debug flags specifying the log level and subsystem.</param>
/// <param name="file">Source filename where the log originated.</param>
/// <param name="line">Line number in the source file.</param>
/// <param name="func">Function or method name where the log originated.</param>
/// <param name="message">Log message text.</param>
/// <returns><see cref="Fmod.Result.Ok"/> on success.</returns>
public delegate Fmod.Result DebugLogCallback(Fmod.DebugFlags flags, string file, int line, string func, string message);

/// <summary>
/// Information passed when an asynchronous or synchronous FMOD error occurs.
/// </summary>
public readonly record struct FmodErrorCallbackInfo(
    Fmod.Result Result,
    Fmod.ErrorCallbackInstanceType InstanceType,
    IntPtr Instance,
    string FunctionName,
    string FunctionParams
);

public class FmodSystem : FmodResource
{
    private Fmod.System _handle;

    private static RolloffCallback? _activeRolloffCallback;
    private static DebugLogCallback? _activeDebugCallback;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<IntPtr, FmodSystem> _systemRegistry =
        new();

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<IntPtr, object> _fileHandleMap = new();
    private static long _nextFileHandleId = 1;

    private SystemCallback? _managedSystemCallback;
    private IFmodFileSystem? _managedFileSystem;
    private static IFmodFileSystem? _defaultFileSystem;

    public unsafe void ClearFileSystemCallbacks()
    {
        _defaultFileSystem = null;
        _managedFileSystem = null;
        _fileHandleMap.Clear();
        if (_handle.Handle != null)
        {
            _ = _handle.SetFileSystem(null, null, null, null, null, null, -1);
        }
    }

    internal static void ClearFileSystem()
    {
        _defaultFileSystem = null;
        _fileHandleMap.Clear();
    }

    private bool HasActiveSubscriptions =>
        _managedSystemCallback != null ||
        _deviceListChanged != null ||
        _deviceLost != null ||
        _memoryAllocationFailed != null ||
        _threadCreated != null ||
        _errorOccurred != null;

    private unsafe void EnsureNativeCallback()
    {
        if (IsDisposed) return;
        if (_handle.Handle != null && !_systemRegistry.ContainsKey((IntPtr)_handle.Handle))
        {
            _systemRegistry[(IntPtr)_handle.Handle] = this;
            var result = _handle.SetCallback(&NativeSystemCallback, Fmod.SystemCallbackType.All);
            FmodException.ThrowIfFailed(result);
        }
    }

    private unsafe void CheckAndUnregisterNativeCallback()
    {
        if (HasActiveSubscriptions || _handle.Handle == null) return;

        var key = (IntPtr)_handle.Handle;
        _systemRegistry.TryRemove(key, out _);
        _ = _handle.SetCallback(null, Fmod.SystemCallbackType.All);
    }

    private Action<FmodSystem>? _deviceListChanged;

    /// <summary>
    ///     Raised when the output sound device list changes.
    /// </summary>
    public event Action<FmodSystem>? DeviceListChanged
    {
        add
        {
            _deviceListChanged += value;
            EnsureNativeCallback();
        }
        remove
        {
            _deviceListChanged -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    private Action<FmodSystem>? _deviceLost;

    /// <summary>
    ///     Raised when an output sound device is lost or disconnected.
    /// </summary>
    public event Action<FmodSystem>? DeviceLost
    {
        add
        {
            _deviceLost += value;
            EnsureNativeCallback();
        }
        remove
        {
            _deviceLost -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    private Action<FmodSystem>? _memoryAllocationFailed;

    /// <summary>
    ///     Raised when memory allocation fails in FMOD.
    /// </summary>
    public event Action<FmodSystem>? MemoryAllocationFailed
    {
        add
        {
            _memoryAllocationFailed += value;
            EnsureNativeCallback();
        }
        remove
        {
            _memoryAllocationFailed -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    private Action<FmodSystem>? _threadCreated;

    /// <summary>
    ///     Raised when an asynchronous thread initialization completes.
    /// </summary>
    public event Action<FmodSystem>? ThreadCreated
    {
        add
        {
            _threadCreated += value;
            EnsureNativeCallback();
        }
        remove
        {
            _threadCreated -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    private Action<FmodSystem, FmodErrorCallbackInfo>? _errorOccurred;

    /// <summary>
    ///     Raised directly when an API function returns an error, including delayed asynchronous functions.
    ///     Note: Invoked on FMOD's internal threads. Thread-safe handling is required.
    /// </summary>
    public event Action<FmodSystem, FmodErrorCallbackInfo>? ErrorOccurred
    {
        add
        {
            _errorOccurred += value;
            EnsureNativeCallback();
        }
        remove
        {
            _errorOccurred -= value;
            CheckAndUnregisterNativeCallback();
        }
    }


    /// <summary>
    ///     Gets the underlying raw <see cref="Fmod.System" /> struct.
    /// </summary>
    public Fmod.System Native => _handle;

    /// <summary>
    ///     Creates a System object.
    /// </summary>
    /// <remarks>
    ///     To initialize the newly created object, call <see cref="Init" />.
    /// </remarks>
    public FmodSystem()
    {
        Fmod.System handle = default;
        unsafe
        {
            var result = Fmod.SystemCreate(&handle, Fmod.Version);
            FmodException.ThrowIfFailed(result);
        }

        _handle = handle;
    }

    /// <summary>
    ///     Creates the managed wrapper from an existing <see cref="Fmod.System" /> handle.
    /// </summary>
    /// <param name="handle">Underlying FMOD System struct handle.</param>
    /// <param name="owner">If true, this instance will release the native handle when disposed.</param>
    public FmodSystem(Fmod.System handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    public static implicit operator Fmod.System(FmodSystem? system)
    {
        system?.ThrowIfDisposed();
        return system?._handle ?? default;
    }

    #region Lifetime Management

    /// <summary>
    ///     Initialize the system object and prepare FMOD for playback.
    /// </summary>
    /// <param name="maxChannels">
    ///     Maximum number of <see cref="FmodChannel" /> objects available for playback, also known as virtual voices. Virtual
    ///     voices will play with minimal overhead, with a subset of 'real' voices that are mixed, and selected based on
    ///     priority and audibility. See the Virtual Voice System section of the Managing Resources in the Core API chapter for
    ///     more information. Range: [0, 4095]
    /// </param>
    /// <param name="flags">
    ///     Initialization flags. More than one mode can be set at once by combining them with the OR operator. (
    ///     <see cref="Fmod.InitFlags" />)
    /// </param>
    /// <param name="extraDriverData">
    ///     Additional output specific initialization data. This will be passed to the output plug-in. See
    ///     <see cref="Fmod.OutputType" /> for descriptions of data that can be passed in, based on the selected output mode.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Most API functions require an initialized System object before they will succeed, otherwise they will return
    ///         <see cref="Fmod.Result.ErrUninitialized" />. Some can only be called before initialization. These are:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 <see cref="MemoryInitialize" />
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <see cref="SoftwareFormat" />
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <see cref="SoftwareChannels" />
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <see cref="DspBufferSize" />
    ///             </description>
    ///         </item>
    ///     </list>
    ///     <para>
    ///         <see cref="Output" /> / <see cref="SetOutputByPlugin" /> can be called before or after <see cref="Init" /> on
    ///         Android, GameCore, UWP, Windows and Mac. Other platforms can only call this <b>before</b> <see cref="Init" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Close" />
    /// <seealso cref="FmodResource.Release" />
    public void Init(int maxChannels, Fmod.InitFlags flags, IntPtr extraDriverData)
    {
        ThrowIfDisposed();
        unsafe
        {
            var result = _handle.Init(maxChannels, flags, extraDriverData.ToPointer());
            FmodException.ThrowIfFailed(result);
        }
    }

    /// <summary>
    ///     Close the connection to the output and return to an uninitialized state without releasing the object.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Closing renders objects created with this System invalid. Make sure any <see cref="FmodSound" />,
    ///         <see cref="FmodChannelGroup" />, <see cref="FmodGeometry" /> and <see cref="FmodDsp" /> objects are released before calling
    ///         this.
    ///     </para>
    ///     <para>
    ///         All pre-initialize configuration settings will remain and the System can be reinitialized as needed.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Init" />
    /// <seealso cref="FmodResource.Release" />
    public void Close()
    {
        ThrowIfDisposed();
        var result = _handle.Close();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Closes and frees this object and its resources.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This will internally call <see cref="Close" />, so calling <see cref="Close" /> before this function is not
    ///         necessary.
    ///     </para>
    ///     <para>
    ///         Calls to <see cref="FmodSystem()" /> and <see cref="FmodResource.Release" /> are not thread-safe. Do not call these
    ///         functions simultaneously from multiple threads at once.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Init" />
    protected override void ReleaseNative()
    {
        unsafe
        {
            if (_handle.Handle == null) return;
            _ = _handle.SetCallback(null, Fmod.SystemCallbackType.All);
            _ = _handle.SetFileSystem(null, null, null, null, null, null, -1);
            _systemRegistry.TryRemove((IntPtr)_handle.Handle, out _);
        }

        var result = _handle.Release();
        FmodException.ThrowIfFailed(result);
        _handle = default;
    }

    /// <summary>
    ///     Updates the FMOD system.
    /// </summary>
    /// <remarks>
    ///     Should be called once per 'game' tick, or once per frame in your application to perform actions such as:
    ///     <list type="bullet">
    ///         <item><description>Panning and reverb from 3D attributes changes.</description> </item>
    ///         <item><description>Virtualization of <see cref="FmodChannel" />s based on their audibility.</description> </item>
    ///         <item><description>Mixing for non-realtime output types. See comment below.</description></item>
    ///         <item><description>Streaming if using <see cref="Fmod.InitFlags.StreamFromUpdate"/>.</description></item>
    ///         <item><description>Mixing if using <see cref="Fmod.InitFlags.MixFromUpdate"/></description> </item>
    ///         <item><description>Firing callbacks that are deferred until Update.</description></item>
    ///         <item><description><see cref="FmodDsp" /> cleanup.</description></item>
    ///     </list>
    ///     <para>
    ///         If <see cref="Fmod.OutputType.NoSoundNrt" /> or <see cref="Fmod.OutputType.WavWriterNrt" /> output modes are
    ///         used, this function also drives the software / DSP engine, instead of it running asynchronously in a thread
    ///         as is the default behavior.
    ///     </para>
    ///     <para>
    ///         This can be used for faster than realtime updates to the decoding or DSP engine which might be useful if the
    ///         output is the wav writer for example.
    ///     </para>
    ///     <para>
    ///         If <see cref="Fmod.InitFlags.StreamFromUpdate"/> is used, this function will update the stream engine. Combining this with the
    ///         non realtime output will mean smoother captured output.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Init" />
    /// <seealso cref="Fmod.InitFlags" />
    /// <seealso cref="Fmod.OutputType" />
    /// <seealso cref="Fmod.Mode" />
    public void Update()
    {
        ThrowIfDisposed();
        var result = _handle.Update();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Suspend mixer thread and relinquish usage of audio hardware while maintaining internal state.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Used on mobile platforms when entering a backgrounded state to reduce CPU to 0%.
    ///     </para>
    ///     <para>
    ///         All internal state will be maintained, i.e. created <see cref="FmodSound" /> and <see cref="FmodChannel" />s will stay
    ///         available in memory.
    ///     </para>
    /// </remarks>
    /// <seealso cref="MixerResume" />
    public void MixerSuspend()
    {
        ThrowIfDisposed();
        var result = _handle.MixerSuspend();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Resume mixer thread and reacquire access to audio hardware.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Used on mobile platforms when entering the foreground after being suspended.
    ///     </para>
    ///     <para>
    ///         All internal state will resume, i.e. created <see cref="FmodSound" /> and <see cref="FmodChannel" />s are still valid
    ///         and playback will continue.
    ///     </para>
    ///     <para>
    ///         Android specific: Must be called on the same thread as <see cref="MixerSuspend" />.
    ///     </para>
    ///     <para>
    ///         HTML5 specific: Used to start audio from a user interaction event, like a mouse click or screen touch event.
    ///         Without this call audio may not start on some browsers.
    ///     </para>
    /// </remarks>
    /// <seealso cref="MixerSuspend" />
    public void MixerResume()
    {
        ThrowIfDisposed();
        var result = _handle.MixerResume();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Device selection

    /// <summary>
    ///     The type of output interface used to run the mixer.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This property is typically used to select between different OS specific audio APIs which may have different
    ///         features.
    ///     </para>
    ///     <para>
    ///         It is only necessary to modify this property if you want to specifically switch away from the default output mode
    ///         for the operating system. The most optimal mode is selected by default for the operating system.
    ///     </para>
    ///     <para>
    ///         (Windows, UWP, GameCore, Android, macOS, iOS, Linux Only) This property can be modified after <see cref="Init" />
    ///         to perform special handling of driver disconnections, see <see cref="Fmod.SystemCallbackType.DeviceListChanged"/>.
    ///     </para>
    ///     <para>
    ///         When using the Studio API, switching to an NRT (non-realtime) output type after FMOD is already initialized
    ///         will not behave correctly unless the Studio API was initialized with <see cref="Fmod.Studio.InitFlags.SynchronousUpdate"/>.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Output" />
    public Fmod.OutputType Output
    {
        get => GetOutput();
        set => SetOutput(value);
    }


    /// <summary>
    ///     The number of output drivers available for the selected output type.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         If <see cref="Output" /> has not been called, this property will return the number of drivers available for the
    ///         default output type.
    ///     </para>
    ///     <para>
    ///         A possible use for this property is to iterate through available sound devices for the current output type, and
    ///         use <see cref="GetDriverInfo" /> to get the device's name and other attributes.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Driver" />
    public int NumDrivers => GetNumDrivers();

    /// <summary>
    ///     The output driver for the selected output type.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When an output type has more than one driver available, this property can be used to select between them.
    ///     </para>
    ///     <para>
    ///         If this property is modified after <see cref="Init" />, the current driver will be shutdown and the newly
    ///         selected driver will be initialized / started.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Driver" />
    /// <seealso cref="GetDriverInfo" />
    /// <seealso cref="Output" />
    public int Driver
    {
        get => GetDriver();
        set => SetDriver(value);
    }


    private void SetOutput(Fmod.OutputType output)
    {
        ThrowIfDisposed();
        var result = _handle.SetOutput(output);
        FmodException.ThrowIfFailed(result);
    }

    private Fmod.OutputType GetOutput()
    {
        ThrowIfDisposed();
        Fmod.OutputType outVal;
        unsafe
        {
            var result = _handle.GetOutput(&outVal);
            FmodException.ThrowIfFailed(result);
        }

        return outVal;
    }

    private unsafe int GetNumDrivers()
    {
        ThrowIfDisposed();
        int numDrivers;
        var result = _handle.GetNumDrivers(&numDrivers);
        FmodException.ThrowIfFailed(result);
        return numDrivers;
    }

    private void SetDriver(int driver)
    {
        ThrowIfDisposed();
        var result = _handle.SetDriver(driver);
        FmodException.ThrowIfFailed(result);
    }

    private int GetDriver()
    {
        ThrowIfDisposed();
        int driver;
        unsafe
        {
            var result = _handle.GetDriver(&driver);
            FmodException.ThrowIfFailed(result);
        }

        return driver;
    }

    /// <summary>
    ///     Retrieves identification information about a sound device specified by its index, and specific to the selected
    ///     output mode.
    /// </summary>
    /// <param name="id">
    ///     Index of the sound driver device. Range: [0, <see cref="GetNumDrivers"/>)
    /// </param>
    /// <returns>
    ///     A tuple containing the driver name, GUID, system sample rate, speaker mode, and raw speaker mode channels.
    /// </returns>
    /// <seealso cref="Output" />
    public (string Name, Fmod.Guid Guid, int SystemRate, Fmod.SpeakerMode SpeakerMode, int SpeakerModeChannels)
        GetDriverInfo(int id)
    {
        ThrowIfDisposed();
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(256);
        try
        {
            unsafe
            {
                Fmod.Guid guid;
                int systemRate;
                Fmod.SpeakerMode speakerMode;
                int speakerModeChannels;
                Fmod.Result result;
                fixed (sbyte* pName = buffer)
                {
                    result = _handle.GetDriverInfo(id, pName, buffer.Length, &guid, &systemRate, &speakerMode,
                        &speakerModeChannels);
                }

                FmodException.ThrowIfFailed(result);

                fixed (sbyte* pName = buffer)
                {
                    var len = 0;
                    while (len < buffer.Length && pName[len] != 0) len++;
                    var name = new string(pName, 0, len, Encoding.UTF8);
                    return (name, guid, systemRate, speakerMode, speakerModeChannels);
                }
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    #endregion

    #region Setup

    /// <summary>
    ///     The maximum number of software mixed Channels possible.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This property cannot be modified after FMOD is already activated, it must be modified before <see cref="Init" />,
    ///         or after <see cref="Close" />.
    ///     </para>
    ///     <para>
    ///         'Software Channels' refers to real <see cref="FmodChannel" />s that will play, with the result
    ///         referring to the maximum number of <see cref="FmodChannel" />s before successive <see cref="FmodChannel" />s start
    ///         becoming virtual. For differences between real and virtual <see cref="FmodChannel" />s see the Virtual Voice System
    ///         section of the Managing Resources in the Core API chapter.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SoftwareChannels" />
    /// <seealso cref="Init" />
    /// <seealso cref="Close" />
    public int SoftwareChannels
    {
        get => GetSoftwareChannels();
        set => SetSoftwareChannels(value);
    }


    /// <summary>
    ///     The output format for the software mixer.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         If loading banks made in FMOD Studio, this must be called with <c>SpeakerMode</c> corresponding to the project
    ///         output format if there is a possibility of the output audio device not matching the project format. Any
    ///         differences between the project format and <c>SpeakerMode</c> will cause the mix to sound wrong.
    ///     </para>
    ///     <para>
    ///         By default <c>SpeakerMode</c> will assume the setup the OS / output prefers.
    ///     </para>
    ///     <para>
    ///         Altering the <c>SampleRate</c> from the OS / output preferred rate may incur extra latency. Altering the
    ///         <c>speakermode</c> from the OS / output preferred mode may cause an upmix/downmix which can alter the sound.
    ///     </para>
    ///     <para>
    ///         On lower power platforms such as mobile <c>SampleRate</c> will default to 24 kHz to reduce CPU cost.
    ///     </para>
    ///     <para>
    ///         This property must be modified before <see cref="Init" />, or after <see cref="Close" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SoftwareFormat" />
    public (int SampleRate, Fmod.SpeakerMode SpeakerMode, int NumRawSpeakers) SoftwareFormat
    {
        get => GetSoftwareFormat();
        set => SetSoftwareFormat(value.SampleRate, value.SpeakerMode, value.NumRawSpeakers);
    }

    public (uint BufferLength, int NumBuffers) DspBufferSize
    {
        get => GetDspBufferSize();
        set => SetDspBufferSize(value.BufferLength, value.NumBuffers);
    }

    /// <summary>
    ///     The default file buffer size for newly opened streams.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Valid units for <c>BufferSizeType</c> are:
    ///     </para>
    ///     <list type="bullet">
    ///         <item><description><see cref="Fmod.TimeUnit.Ms"/></description></item>
    ///         <item><description><see cref="Fmod.TimeUnit.Pcm"/></description></item>
    ///         <item> <description><see cref="Fmod.TimeUnit.PcmBytes"/></description></item>
    ///         <item><description><see cref="Fmod.TimeUnit.RawBytes"/></description></item>
    ///     </list>
    ///     <para>
    ///         Larger values will consume more memory, whereas smaller values may cause buffer under-run / starvation /
    ///         stuttering caused by large delays in disk access (ie netstream), or CPU usage in slow machines, or by trying to
    ///         play too many streams at once.
    ///     </para>
    ///     <para>
    ///         Does not affect streams created with <see cref="Fmod.Mode.OpenUser"/>, as the buffer size is specified in
    ///         <see cref="CreateSound(string, Fmod.Mode)" />.
    ///     </para>
    ///     <para>
    ///         Does not affect latency of playback. All streams are pre-buffered (unless opened with <see cref="Fmod.Mode.OpenOnly"/>), so they
    ///         will always start immediately.
    ///     </para>
    ///     <para>
    ///         Seek and Play operations can sometimes cause a reflush of this buffer.
    ///     </para>
    ///     <para>
    ///         If <see cref="Fmod.TimeUnit.RawBytes"/> is used, the memory allocated is two times the size passed in, because fmod allocates
    ///         a double buffer.
    ///     </para>
    ///     <para>
    ///         If <see cref="Fmod.TimeUnit.Ms"/>, <see cref="Fmod.TimeUnit.Pcm"/> or <see cref="Fmod.TimeUnit.PcmBytes"/>
    ///         is used, and the stream is infinite (such as a shoutcast netstream), or VBR, then FMOD cannot calculate
    ///         an accurate compression ratio to work with when the file is opened. This means it will then base the buffersize
    ///         on <see cref="Fmod.TimeUnit.PcmBytes"/>, or in other words the number of PCM bytes, but this will be incorrect
    ///         for some compressed formats. Use <see cref="Fmod.TimeUnit.RawBytes"/> for these type (infinite / undetermined
    ///         length) of streams for more accurate read sizes.
    ///     </para>
    ///     <para>
    ///         To determine the actual memory usage of a stream, including sound buffer and other overhead, use
    ///         <see cref="MemoryGetStats" /> before and after creating a sound.
    ///     </para>
    ///     <para>
    ///         Stream may still stutter if the codec uses a large amount of cpu time, which impacts the smaller, internal
    ///         'decode' buffer. The decode buffer size is changeable via <see cref="Fmod.CreateSoundExInfo" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="StreamBufferSize" />
    public (uint BufferSize, Fmod.TimeUnit BufferSizeType) StreamBufferSize
    {
        get => GetStreamBufferSize();
        set => SetStreamBufferSize(value.BufferSize, value.BufferSizeType);
    }

    /// <summary>
    ///     Advanced settings for the system object, typically to allow adjusting of settings related to resource usage or
    ///     audio quality.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         To use, clear the <see cref="Fmod.AdvancedSettings" /> structure to zeroes first, then set the cbSize member to
    ///         the size in bytes of the <see cref="Fmod.AdvancedSettings" /> structure. From here settings can be set one at a
    ///         time, as all defaults are null or 0 for all members.
    ///     </para>
    /// </remarks>
    /// <seealso cref="AdvancedSettings" />
    public Fmod.AdvancedSettings AdvancedSettings
    {
        get => GetAdvancedSettings();
        set => SetAdvancedSettings(ref value);
    }

    /// <summary>
    ///     The global doppler scale, distance factor and log roll-off scale for all 3D sound in FMOD.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The <c>DopplerScale</c> is a general scaling factor for how much the pitch varies due to doppler shifting in 3D
    ///         sound. Doppler is the pitch bending effect when a sound comes towards the listener or moves away from it, much
    ///         like the effect you hear when a train goes past you with its horn sounding. With "DopplerScale" you can
    ///         exaggerate or diminish the effect. FMOD's effective speed of sound at a doppler factor of 1.0 is 340 m/s.
    ///     </para>
    ///     <para>
    ///         The <c>DistanceFactor</c> is the FMOD 3D engine relative distance factor, compared to 1.0 meters. Another way
    ///         to put it is that it equates to "how many units per meter does your engine have". For example, if you are using
    ///         feet then "scale" would equal 3.28.
    ///     </para>
    ///     <para>
    ///         This only affects doppler. If you keep your min/max distance, custom roll-off curves, and positions in scale
    ///         relative to each other, the volume roll-off will not change. If you set this, the mindistance of a sound will
    ///         automatically set itself to this value when it is created in case the user forgets to set the mindistance to
    ///         match the new DistanceFactor.
    ///     </para>
    ///     <para>
    ///         The <c>rolloffscale</c> is a global factor applied to the roll-off of sounds using roll-off modes other than
    ///         <see cref="Fmod.Mode._3DCustomRolloff" />. When a sound uses a roll-off mode other than <see cref="Fmod.Mode._3DCustomRolloff" />
    ///         and the distance is greater than the sound's minimum distance, the distance for the purposes of distance
    ///         attenuation is calculated according to the formula <c>distance = (distance - minDistance) * rolloffscale + minDistance</c>.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Settings3D" />
    public (float DopplerScale, float DistanceFactor, float RolloffScale) Settings3D
    {
        get => Get3DSettings();
        set => Set3DSettings(value.DopplerScale, value.DistanceFactor, value.RolloffScale);
    }

    /// <summary>
    ///     Sets the number of 3D 'listeners' in the 3D sound scene.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function is useful mainly for split-screen game purposes.
    ///     </para>
    ///     <para>
    ///         If the number of listeners is set to more than 1, then panning and doppler are turned off. All sound effects
    ///         will be mono. FMOD uses a 'closest sound to the listener' method to determine what should be heard in this
    ///         case.
    ///     </para>
    ///     <para>
    ///         Users of the Studio API should use <see cref="Studio.FmodStudioSystem.NumListeners"/> instead of this function.
    ///     </para>
    /// </remarks>
    /// <seealso cref="NumListeners3D" />
    /// <seealso cref="Set3DListenerAttributes" />
    public int NumListeners3D
    {
        get => Get3DNumListeners();
        set => Set3DNumListeners(value);
    }


    private void SetSoftwareChannels(int numChannels)
    {
        ThrowIfDisposed();
        var result = _handle.SetSoftwareChannels(numChannels);
        FmodException.ThrowIfFailed(result);
    }

    private int GetSoftwareChannels()
    {
        ThrowIfDisposed();
        int numChannels;
        unsafe
        {
            var result = _handle.GetSoftwareChannels(&numChannels);
            FmodException.ThrowIfFailed(result);
        }

        return numChannels;
    }

    private void SetSoftwareFormat(int sampleRate, Fmod.SpeakerMode speakerMode, int numRawSpeakers)
    {
        ThrowIfDisposed();
        var result = _handle.SetSoftwareFormat(sampleRate, speakerMode, numRawSpeakers);
        FmodException.ThrowIfFailed(result);
    }

    private (int SampleRate, Fmod.SpeakerMode SpeakerMode, int NumRawSpeakers) GetSoftwareFormat()
    {
        ThrowIfDisposed();
        int rate;
        Fmod.SpeakerMode mode;
        int rawSpeakers;
        unsafe
        {
            var result = _handle.GetSoftwareFormat(&rate, &mode, &rawSpeakers);
            FmodException.ThrowIfFailed(result);
        }

        return (rate, mode, rawSpeakers);
    }

    private void SetDspBufferSize(uint bufferLength, int numBuffers)
    {
        ThrowIfDisposed();
        var result = _handle.SetDspBufferSize(bufferLength, numBuffers);
        FmodException.ThrowIfFailed(result);
    }

    private (uint BufferLength, int NumBuffers) GetDspBufferSize()
    {
        ThrowIfDisposed();
        uint len;
        int count;
        unsafe
        {
            var result = _handle.GetDspBufferSize(&len, &count);
            FmodException.ThrowIfFailed(result);
        }

        return (len, count);
    }

    private void SetStreamBufferSize(uint bufferSize, Fmod.TimeUnit bufferSizeType)
    {
        ThrowIfDisposed();
        var result = _handle.SetStreamBufferSize(bufferSize, bufferSizeType);
        FmodException.ThrowIfFailed(result);
    }

    private (uint BufferSize, Fmod.TimeUnit BufferSizeType) GetStreamBufferSize()
    {
        ThrowIfDisposed();
        uint size;
        Fmod.TimeUnit type;
        unsafe
        {
            var result = _handle.GetStreamBufferSize(&size, &type);
            FmodException.ThrowIfFailed(result);
        }

        return (size, type);
    }

    private unsafe void SetAdvancedSettings(ref Fmod.AdvancedSettings settings)
    {
        ThrowIfDisposed();
        fixed (Fmod.AdvancedSettings* pSettings = &settings)
        {
            pSettings->CbSize = sizeof(Fmod.AdvancedSettings);
            var result = _handle.SetAdvancedSettings(pSettings);
            FmodException.ThrowIfFailed(result);
        }
    }

    private unsafe Fmod.AdvancedSettings GetAdvancedSettings()
    {
        ThrowIfDisposed();
        Fmod.AdvancedSettings settings = default;
        settings.CbSize = sizeof(Fmod.AdvancedSettings);
        var result = _handle.GetAdvancedSettings(&settings);
        FmodException.ThrowIfFailed(result);
        return settings;
    }

    private void Set3DSettings(float dopplerScale, float distanceFactor, float rolloffScale)
    {
        ThrowIfDisposed();
        var result = _handle.Set3DSettings(dopplerScale, distanceFactor, rolloffScale);
        FmodException.ThrowIfFailed(result);
    }

    private (float DopplerScale, float DistanceFactor, float RolloffScale) Get3DSettings()
    {
        ThrowIfDisposed();
        float doppler, dist, rolloff;
        unsafe
        {
            var result = _handle.Get3DSettings(&doppler, &dist, &rolloff);
            FmodException.ThrowIfFailed(result);
        }

        return (doppler, dist, rolloff);
    }

    private void Set3DNumListeners(int numListeners)
    {
        ThrowIfDisposed();
        var result = _handle.Set3DNumListeners(numListeners);
        FmodException.ThrowIfFailed(result);
    }

    private int Get3DNumListeners()
    {
        ThrowIfDisposed();
        int numListeners;
        unsafe
        {
            var result = _handle.Get3DNumListeners(&numListeners);
            FmodException.ThrowIfFailed(result);
        }

        return numListeners;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    private static float NativeRolloffCallback(Fmod.ChannelControl controlHandle, float distance)
    {
        try
        {
            if (_activeRolloffCallback != null)
            {
                var control = new GenericChannelControl(controlHandle);
                return _activeRolloffCallback(control, distance);
            }

            return 1.0f;
        }
        catch
        {
            return 1.0f;
        }
    }

    private unsafe void Set3DRolloffCallback(delegate* unmanaged[Cdecl]<Fmod.ChannelControl, float, float> callback)
    {
        ThrowIfDisposed();
        var result = _handle.Set3DRolloffCallback(callback);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Sets the position of the specified speaker for the current speaker mode. This function allows the user to specify
    ///     the position of their speaker to account for non-standard setups. It also allows the user to disable speakers from
    ///     3D consideration in a game.
    /// </summary>
    /// <param name="speaker">
    ///     Speaker. (<see cref="Fmod.Speaker" />)
    /// </param>
    /// <param name="x">
    ///     2D X position relative to the listener. -1 = left, 0 = middle, +1 = right. Range: [-1, 1]
    /// </param>
    /// <param name="y">
    ///     2D Y position relative to the listener. -1 = back, 0 = middle, +1 = front. Range: [-1, 1]
    /// </param>
    /// <param name="active">
    ///     Active state of a speaker. True = included in 3D calculations, False = ignored. Units: Boolean
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This allows you to customize the position of the speakers for the current <see cref="Fmod.SpeakerMode" /> by
    ///         giving X (left to right) and Y (front to back) coordinates.
    ///     </para>
    ///     <para>
    ///         When disabling a speaker, 3D spatialization is redistributed around the missing speaker so that signal isn't
    ///         lost.
    ///     </para>
    ///     <para>
    ///         Stereo setup would look like this:
    ///     </para>
    ///     <para>
    ///         7.1 setup would look like this:
    ///     </para>
    ///     <para>
    ///         Calling <see cref="SoftwareFormat" /> will override any customization made with this function.
    ///     </para>
    ///     <para>
    ///         Users of the Studio API should be aware this function does not affect the speaker positions used by the
    ///         spatializer <see cref="FmodDsp" /> such as the pan and object panner DSPs. It is purely for Core API spatialization
    ///         via <see cref="FmodChannelControl.Attributes3D"/>.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetSpeakerPosition" />
    public void SetSpeakerPosition(Fmod.Speaker speaker, float x, float y, bool active)
    {
        ThrowIfDisposed();
        var result = _handle.SetSpeakerPosition(speaker, x, y, active);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the position of the specified speaker for the current speaker mode.
    /// </summary>
    /// <param name="speaker">
    ///     Speaker. (<see cref="Fmod.Speaker" />)
    /// </param>
    /// <returns>
    ///     A tuple containing the 2D X coordinate, Y coordinate, and active state.
    /// </returns>
    /// <seealso cref="SetSpeakerPosition" />
    public (float X, float Y, bool Active) GetSpeakerPosition(Fmod.Speaker speaker)
    {
        ThrowIfDisposed();
        float x, y;
        bool active;
        unsafe
        {
            var result = _handle.GetSpeakerPosition(speaker, &x, &y, &active);
            FmodException.ThrowIfFailed(result);
        }

        return (x, y, active);
    }

    /// <summary>
    ///     Sets a callback to allow custom calculation of distance attenuation.
    /// </summary>
    /// <param name="callback">
    ///     Custom callback. Set to null to return control of distance attenuation to FMOD. (<see cref="RolloffCallback" />)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This function overrides <see cref="Fmod.Mode._3DInverseRolloff"/>, <see cref="Fmod.Mode._3DLinearRolloff"/>,
    ///         <see cref="Fmod.Mode._3DLinearSquareRolloff"/>, <see cref="Fmod.Mode._3DInverseTaperedRolloff"/> and
    ///         <see cref="Fmod.Mode._3DCustomRolloff"/>.
    ///     </para>
    /// </remarks>
    public void Set3DRolloffCallback(RolloffCallback? callback)
    {
        ThrowIfDisposed();
        _activeRolloffCallback = callback;
        unsafe
        {
            if (callback == null)
                Set3DRolloffCallback((delegate* unmanaged[Cdecl]<Fmod.ChannelControl, float, float>)null);
            else
                Set3DRolloffCallback(&NativeRolloffCallback);
        }
    }

    #endregion

    #region File system setup

    private static unsafe IFmodFileSystem? GetActiveFileSystem(void* userData)
    {
        if (userData != null && _systemRegistry.TryGetValue((IntPtr)userData, out var sys) &&
            sys._managedFileSystem != null) return sys._managedFileSystem;

        if (_defaultFileSystem != null) return _defaultFileSystem;

        foreach (var s in _systemRegistry.Values)
            if (s._managedFileSystem != null)
                return s._managedFileSystem;

        return null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe Fmod.Result NativeUserOpen(sbyte* name, uint* filesize, void** handle, void* userData)
    {
        try
        {
            if (handle == null) return Fmod.Result.ErrInvalidParam;
            *handle = null;

            var nameStr = string.Empty;
            if (name != null) nameStr = Marshal.PtrToStringUTF8((IntPtr)name) ?? string.Empty;

            var fs = GetActiveFileSystem(userData);
            if (fs != null)
            {
                var result = fs.Open(nameStr, out var fileSize, out var fileObj);
                if (filesize != null) *filesize = fileSize;
                if (result == Fmod.Result.Ok && fileObj != null)
                {
                    var fileId = (IntPtr)System.Threading.Interlocked.Increment(ref _nextFileHandleId);
                    _fileHandleMap[fileId] = fileObj;
                    *handle = (void*)fileId;
                }

                return result;
            }

            FmodDiagnostics.LogError(
                $"NativeUserOpen called for '{nameStr}' but no managed file system is registered!");
            return Fmod.Result.ErrFileNotFound;
        }
        catch (Exception ex)
        {
            if (FmodServerConfig.EnableVfsErrorLogging)
                FmodDiagnostics.LogError($"Exception in NativeUserOpen: {ex.Message}");
            return Fmod.Result.ErrInternal;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe Fmod.Result NativeUserClose(void* handle, void* userData)
    {
        try
        {
            if (handle == null) return Fmod.Result.ErrInvalidParam;
            var fileId = (IntPtr)handle;
            _fileHandleMap.TryRemove(fileId, out var fileObj);

            var fs = GetActiveFileSystem(userData);
            if (fs != null) return fs.Close(fileObj);

            if (fileObj is IDisposable disp) disp.Dispose();

            return Fmod.Result.Ok;
        }
        catch (Exception ex)
        {
            if (FmodServerConfig.EnableVfsErrorLogging)
                FmodDiagnostics.LogError($"Exception in NativeUserClose: {ex.Message}");
            return Fmod.Result.ErrInternal;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe Fmod.Result NativeUserRead(void* handle, void* buffer, uint sizebytes, uint* bytesread,
        void* userData)
    {
        try
        {
            if (handle == null || buffer == null) return Fmod.Result.ErrInvalidParam;
            var fileId = (IntPtr)handle;
            if (!_fileHandleMap.TryGetValue(fileId, out var fileObj)) return Fmod.Result.ErrFileBad;

            var fs = GetActiveFileSystem(userData);
            if (fs != null)
            {
                var destination = new Span<byte>(buffer, (int)sizebytes);
                var result = fs.Read(fileObj, destination, out var read);
                if (bytesread != null) *bytesread = read;
                if (result == Fmod.Result.Ok && read < sizebytes) return Fmod.Result.ErrFileEof;
                return result;
            }

            return Fmod.Result.ErrFileBad;
        }
        catch (Exception ex)
        {
            if (FmodServerConfig.EnableVfsErrorLogging)
                FmodDiagnostics.LogError($"Exception in NativeUserRead: {ex.Message}");
            return Fmod.Result.ErrInternal;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe Fmod.Result NativeUserSeek(void* handle, uint pos, void* userData)
    {
        try
        {
            if (handle == null) return Fmod.Result.ErrInvalidParam;
            var fileId = (IntPtr)handle;
            if (!_fileHandleMap.TryGetValue(fileId, out var fileObj)) return Fmod.Result.ErrFileBad;

            var fs = GetActiveFileSystem(userData);
            if (fs != null) return fs.Seek(fileObj, pos);

            return Fmod.Result.ErrFileBad;
        }
        catch (Exception ex)
        {
            if (FmodServerConfig.EnableVfsErrorLogging)
                FmodDiagnostics.LogError($"Exception in NativeUserSeek: {ex.Message}");
            return Fmod.Result.ErrInternal;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe Fmod.Result NativeUserAsyncRead(Fmod.AsyncReadInfo* info, void* userData)
    {
        try
        {
            if (info == null) return Fmod.Result.ErrInvalidParam;

            FmodSystem? sys = null;
            if (userData != null) _systemRegistry.TryGetValue((IntPtr)userData, out sys);

            var fs = sys?._managedFileSystem;
            if (fs == null)
                foreach (var s in _systemRegistry.Values)
                    if (s._managedFileSystem != null)
                    {
                        fs = s._managedFileSystem;
                        break;
                    }

            if (fs is IFmodAsyncFileSystem asyncFs) return asyncFs.AsyncRead((IntPtr)info);

            return Fmod.Result.ErrUnsupported;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe Fmod.Result NativeUserAsyncCancel(Fmod.AsyncReadInfo* info, void* userData)
    {
        try
        {
            if (info == null) return Fmod.Result.ErrInvalidParam;

            FmodSystem? sys = null;
            if (userData != null) _systemRegistry.TryGetValue((IntPtr)userData, out sys);

            var fs = sys?._managedFileSystem;
            if (fs == null)
                foreach (var s in _systemRegistry.Values)
                    if (s._managedFileSystem != null)
                    {
                        fs = s._managedFileSystem;
                        break;
                    }

            if (fs is IFmodAsyncFileSystem asyncFs) return asyncFs.AsyncCancel((IntPtr)info);

            return Fmod.Result.ErrUnsupported;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    private unsafe void SetFileSystem(
        delegate* unmanaged[Cdecl]<sbyte*, uint*, void**, void*, Fmod.Result> userOpen,
        delegate* unmanaged[Cdecl]<void*, void*, Fmod.Result> userClose,
        delegate* unmanaged[Cdecl]<void*, void*, uint, uint*, void*, Fmod.Result> userRead,
        delegate* unmanaged[Cdecl]<void*, uint, void*, Fmod.Result> userSeek,
        delegate* unmanaged[Cdecl]<Fmod.AsyncReadInfo*, void*, Fmod.Result> userAsyncRead,
        delegate* unmanaged[Cdecl]<Fmod.AsyncReadInfo*, void*, Fmod.Result> userAsyncCancel,
        int blockAlign)
    {
        ThrowIfDisposed();
        var result = _handle.SetFileSystem(userOpen, userClose, userRead, userSeek, userAsyncRead, userAsyncCancel,
            blockAlign);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe void AttachFileSystem(
        delegate* unmanaged[Cdecl]<sbyte*, uint*, void**, void*, Fmod.Result> userOpen,
        delegate* unmanaged[Cdecl]<void*, void*, Fmod.Result> userClose,
        delegate* unmanaged[Cdecl]<void*, void*, uint, uint*, void*, Fmod.Result> userRead,
        delegate* unmanaged[Cdecl]<void*, uint, void*, Fmod.Result> userSeek)
    {
        ThrowIfDisposed();
        var result = _handle.AttachFileSystem(userOpen, userClose, userRead, userSeek);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Set callbacks to implement all file I/O instead of using the platform native method.
    /// </summary>
    /// <param name="fileSystem">Managed file system implementation.</param>
    /// <param name="blockAlign">
    ///     File buffering chunk size, specify -1 to keep system default or previously set value. 0 = disable buffering, see
    ///     notes below for more on this. Default: 2048; Units: Bytes
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Setting these callbacks have no effect on sounds loaded with <see cref="Fmod.Mode.OpenMemory" /> or <see cref="Fmod.Mode.OpenUser" />.
    ///     </para>
    ///     <para>
    ///         There are three valid configurations for this function:
    ///     </para>
    ///     <list type="number">
    ///         <item>
    ///             <description>
    ///                 Set <c>useropen</c>, <c>userclose</c>, <c>userread</c>, <c>userseek</c> and optionally
    ///                 <c>blockalign</c> for blocking file I/O.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 Set <c>useropen</c>, <c>userclose</c>, <c>userasyncread</c>, <c>userasynccancel</c> and
    ///                 optionally <c>blockalign</c> for asynchronous file I/O.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 Set <c>blockalign</c> by itself with everything else null, to change platform native file I/O
    ///                 buffering.
    ///             </description>
    ///         </item>
    ///     </list>
    ///     <para>
    ///         Setting <c>blockalign</c> to 0 will disable file buffering and cause every read to invoke the relevant callback
    ///         (not recommended), current default is tuned for memory usage vs performance. Be mindful of the I/O capabilities
    ///         of the platform before increasing this default.
    ///     </para>
    ///     <para>
    ///         <b>Asynchronous file access via <c>userasyncread</c> / <c>userasynccanel</c>.</b>
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 We recommended consulting the 'asyncio' example for reference implementation. For more
    ///                 information, see the Asynchronous I/O and Deferred Fire Reading section of the Loading and Playing
    ///                 Sounds in the Core API chapter.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <c>userasyncread</c> allows the user to return immediately before the data is ready. FMOD will
    ///                 either wait internally (see note below about thread safety), or continuously check in the streamer
    ///                 until data arrives. It is the user's responsibility to provide data in time in the stream case, or the
    ///                 stream may stutter. Data starvation can be detected with <see cref="FmodSound.OpenState" />.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <b>Important:</b> If <c>userasyncread</c> is processed in the main thread, then it will hang
    ///                 the application, because FMOD will wait internally until data is ready, and the main thread will not be
    ///                 able to supply the data. For this reason the user's file access should normally be from a separate
    ///                 thread.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 A <c>userasynccancel</c> must either service or prevent an async read issued previously via
    ///                 <c>userasyncread</c> before returning.
    ///             </description>
    ///         </item>
    ///     </list>
    ///     <para>
    ///         <b>Implementation tips to avoid hangs / crashes.</b>
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>All Callbacks must be thread safe.</description>
    ///         </item>
    ///         <item>
    ///             <description><see cref="Fmod.Result.ErrFileEof" /> must be returned if the number of bytes read is smaller than requested.</description>
    ///         </item>
    ///     </list>
    ///     <para>
    ///         <c>userasyncread</c> and <c>userasynccancel</c> are not supported for JavaScript.
    ///     </para>
    /// </remarks>
    /// <seealso cref="AttachFileSystem" />
    public void SetFileSystem(IFmodFileSystem fileSystem, int blockAlign = 2048)
    {
        ThrowIfDisposed();
        _managedFileSystem = fileSystem;
        _defaultFileSystem = fileSystem;
        unsafe
        {
            if (_handle.Handle != null) _systemRegistry[(IntPtr)_handle.Handle] = this;

            var asyncFs = fileSystem as IFmodAsyncFileSystem;
            SetFileSystem(
                &NativeUserOpen,
                &NativeUserClose,
                &NativeUserRead,
                &NativeUserSeek,
                asyncFs != null ? &NativeUserAsyncRead : null,
                asyncFs != null ? &NativeUserAsyncCancel : null,
                blockAlign);
        }
    }

    /// <summary>
    ///     'Piggyback' on FMOD file reading routines to capture data as it's read. This allows users to capture data as FMOD
    ///     reads it, which may be useful for extracting the raw data that FMOD reads for hard to support sources (for example
    ///     internet streams).
    /// </summary>
    /// <param name="fileSystem">Managed file system implementation.</param>
    /// <remarks>
    ///     <para>
    ///         To detach, pass null or equivalent as the callback parameters.
    ///     </para>
    ///     <para>
    ///         Note: This function is not to replace FMOD's file system. For this functionality, see
    ///         <see cref="SetFileSystem" />.
    ///     </para>
    /// </remarks>
    public void AttachFileSystem(IFmodFileSystem fileSystem)
    {
        ThrowIfDisposed();
        _managedFileSystem = fileSystem;
        unsafe
        {
            AttachFileSystem(
                &NativeUserOpen,
                &NativeUserClose,
                &NativeUserRead,
                &NativeUserSeek);
        }
    }

    #endregion

    #region Plug-in support

    /// <summary>
    ///     Specify a base search path for plug-ins so they can be placed somewhere else than the directory of the main
    ///     executable.
    /// </summary>
    /// <param name="path">
    ///     A character string containing a correctly formatted path to load plug-ins from. (UTF-8 string)
    /// </param>
    /// <seealso cref="LoadPlugin" />
    public unsafe void SetPluginPath(string path)
    {
        ThrowIfDisposed();
        using var nativePath = new FmodString(path);
        fixed (sbyte* pPath = nativePath.Span)
        {
            var result = _handle.SetPluginPath(pPath);
            FmodException.ThrowIfFailed(result);
        }
    }

    /// <summary>
    ///     Loads an FMOD plug-in (<see cref="FmodDsp" />, output or codec) from a file.
    /// </summary>
    /// <param name="path">
    ///     Filename of the plug-in to be loaded.
    /// </param>
    /// <param name="priority">
    ///     Codec load priority where 0 represents most important and higher numbers represent less importance.
    ///     <see cref="Fmod.PluginType.Codec" /> only.
    /// </param>
    /// <returns>
    ///     Plugin handle.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Once loaded, DSP plug-ins can be used via <see cref="CreateDspByPlugin" />, output plug-ins can be used via
    ///         <see cref="SetOutputByPlugin" />, and codec plug-ins are used automatically.
    ///     </para>
    ///     <para>
    ///         When opening a file each codec tests whether it can support the file format in <c>priority</c> order.
    ///     </para>
    ///     <para>
    ///         The format of the plug-in is dependent on the operating system:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>Windows / UWP / Xbox One: .dll</description>
    ///         </item>
    ///         <item>
    ///             <description>Linux / Android: .so</description>
    ///         </item>
    ///         <item>
    ///             <description>Macintosh: .dylib</description>
    ///         </item>
    ///         <item>
    ///             <description>PS4: .prx</description>
    ///         </item>
    ///     </list>
    /// </remarks>
    /// <seealso cref="UnloadPlugin" />
    /// <seealso cref="SetPluginPath" />
    /// <seealso cref="GetNumPlugins" />
    /// <seealso cref="GetPluginHandle" />
    /// <seealso cref="GetPluginInfo" />
    public unsafe uint LoadPlugin(string path, uint priority = 0)
    {
        ThrowIfDisposed();
        using var nativePath = new FmodString(path);
        uint h;
        fixed (sbyte* pPath = nativePath.Span)
        {
            var result = _handle.LoadPlugin(pPath, &h, priority);
            FmodException.ThrowIfFailed(result);
        }

        return h;
    }

    /// <summary>
    ///     Unloads an FMOD (<see cref="FmodDsp" />, Output or Codec) plug-in.
    /// </summary>
    /// <param name="handle">
    ///     Handle to an already loaded plug-in.
    /// </param>
    /// <seealso cref="LoadPlugin" />
    public void UnloadPlugin(uint handle)
    {
        ThrowIfDisposed();
        var result = _handle.UnloadPlugin(handle);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the number of nested plug-ins from the selected plug-in.
    /// </summary>
    /// <param name="handle">
    ///     Handle obtained from <see cref="LoadPlugin" />.
    /// </param>
    /// <returns>
    ///     Number of nested plugins.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Most plug-ins contain a single definition, in which case the count is 1, however some have a list of
    ///         definitions. This function returns the number of plug-ins that have been defined.
    ///     </para>
    ///     <para>
    ///         See the DSP Plug-in API guide for more information.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetNestedPlugin" />
    public unsafe int GetNumNestedPlugins(uint handle)
    {
        ThrowIfDisposed();
        int count;
        var result = _handle.GetNumNestedPlugins(handle, &count);
        FmodException.ThrowIfFailed(result);
        return count;
    }

    /// <summary>
    ///     Retrieves the handle of a nested plug-in.
    /// </summary>
    /// <param name="handle">
    ///     Handle obtained from <see cref="LoadPlugin" />.
    /// </param>
    /// <param name="index">
    ///     Index into the list of plug-in definitions. Range: [0, <see cref="GetNumNestedPlugins" />)
    /// </param>
    /// <returns>
    ///     Nested plugin handle.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This function is used to iterate handles for plug-ins that have a list of definitions.
    ///     </para>
    ///     <para>
    ///         Most plug-ins contain a single definition. If this is the case, only index 0 is valid, and the returned handle
    ///         is the same as the handle passed in.
    ///     </para>
    ///     <para>
    ///         See the DSP Plug-in API guide for more information.
    ///     </para>
    /// </remarks>
    public unsafe uint GetNestedPlugin(uint handle, int index)
    {
        ThrowIfDisposed();
        uint nested;
        var result = _handle.GetNestedPlugin(handle, index, &nested);
        FmodException.ThrowIfFailed(result);
        return nested;
    }

    /// <summary>
    ///     Retrieves the number of loaded plug-ins.
    /// </summary>
    /// <param name="pluginType">
    ///     Plugin type. (<see cref="Fmod.PluginType" />)
    /// </param>
    /// <returns>
    ///     Number of plugins.
    /// </returns>
    /// <seealso cref="LoadPlugin" />
    /// <seealso cref="GetPluginHandle" />
    public unsafe int GetNumPlugins(Fmod.PluginType pluginType)
    {
        ThrowIfDisposed();
        int count;
        var result = _handle.GetNumPlugins(pluginType, &count);
        FmodException.ThrowIfFailed(result);
        return count;
    }

    /// <summary>
    ///     Retrieves the handle of a plug-in based on its type and relative index.
    /// </summary>
    /// <param name="pluginType">
    ///     Plug-in type. (<see cref="Fmod.PluginType" />)
    /// </param>
    /// <param name="index">
    ///     Index in the list of plug-ins for the given <c>plugintype</c>.
    /// </param>
    /// <returns>
    ///     Plugin handle.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         All plug-ins, whether built-in or loaded, can be enumerated using this and <see cref="GetNumPlugins" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="LoadPlugin" />
    public unsafe uint GetPluginHandle(Fmod.PluginType pluginType, int index)
    {
        ThrowIfDisposed();
        uint h;
        var result = _handle.GetPluginHandle(pluginType, index, &h);
        FmodException.ThrowIfFailed(result);
        return h;
    }

    /// <summary>
    ///     Retrieves information for the selected plug-in.
    /// </summary>
    /// <param name="handle">
    ///     Handle to an already loaded plug-in.
    /// </param>
    /// <returns>
    ///     A tuple containing plugin type, name, and version.
    /// </returns>
    /// <seealso cref="GetNumPlugins" />
    /// <seealso cref="GetPluginHandle" />
    public unsafe (Fmod.PluginType PluginType, string Name, uint Version) GetPluginInfo(uint handle)
    {
        ThrowIfDisposed();
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(256);
        try
        {
            uint version;
            Fmod.Result result;

            Fmod.PluginType type;
            fixed (sbyte* pName = buffer)
            {
                result = _handle.GetPluginInfo(handle, &type, pName, buffer.Length, &version);
            }

            FmodException.ThrowIfFailed(result);

            fixed (sbyte* pName = buffer)
            {
                var len = 0;
                while (len < buffer.Length && pName[len] != 0) len++;
                var name = new string(pName, 0, len, Encoding.UTF8);
                return (type, name, version);
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    /// <summary>
    ///     Selects an output type given a plug-in handle.
    /// </summary>
    /// <param name="handle">
    ///     Handle to an already loaded output plug-in.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         (Windows Only) This function can be called after FMOD is already initialized. You can use it to change the
    ///         output mode at runtime. If <see cref="Fmod.SystemCallbackType.DeviceListChanged" /> is specified use the <see cref="Output" /> call to change
    ///         to <see cref="Fmod.OutputType.NoSound" /> if no more sound card drivers exist.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetNumPlugins" />
    /// <seealso cref="GetOutputByPlugin" />
    /// <seealso cref="Output" />
    public void SetOutputByPlugin(uint handle)
    {
        ThrowIfDisposed();
        var result = _handle.SetOutputByPlugin(handle);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the plug-in handle for the currently selected output type.
    /// </summary>
    /// <returns>
    ///     Output plugin handle.
    /// </returns>
    /// <seealso cref="GetNumPlugins" />
    /// <seealso cref="SetOutputByPlugin" />
    /// <seealso cref="Output" />
    public unsafe uint GetOutputByPlugin()
    {
        ThrowIfDisposed();
        uint handle;
        var result = _handle.GetOutputByPlugin(&handle);
        FmodException.ThrowIfFailed(result);
        return handle;
    }

    /// <summary>
    ///     Create a <see cref="FmodDsp" /> with a specified plug-in handle.
    /// </summary>
    /// <param name="handle">
    ///     Handle to an already loaded DSP plug-in.
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodDsp" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         A DSP object is a module that can be inserted into the DSP graph to allow sound filtering or sound generation.
    ///         For more information, see the DSP Architecture and Usage section of the Using DSP Effects in the Core API
    ///         chapter.
    ///     </para>
    ///     <para>
    ///         A handle can come from a newly loaded plug-in with <see cref="LoadPlugin" /> or an existing plug-in with
    ///         <see cref="GetPluginHandle" />.
    ///     </para>
    ///     <para>
    ///         DSPs must be attached to the DSP graph before they become active, either via <see cref="FmodChannelControl.AddDsp" /> or
    ///         <see cref="FmodDsp.AddInput" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="CreateDsp" />
    /// <seealso cref="CreateDspByType" />
    public unsafe FmodDsp CreateDspByPlugin(uint handle)
    {
        ThrowIfDisposed();
        Fmod.Dsp dspHandle;
        var result = _handle.CreateDspByPlugin(handle, &dspHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodDsp(dspHandle);
    }

    /// <summary>
    ///     Retrieve the description structure for a pre-existing <see cref="FmodDsp" /> plug-in.
    /// </summary>
    /// <param name="handle">
    ///     Handle to a pre-existing DSP plug-in, loaded by <see cref="LoadPlugin" />.
    /// </param>
    /// <returns>
    ///     Pointer to the DSP description structure.
    /// </returns>
    /// <seealso cref="LoadPlugin" />
    public unsafe IntPtr GetDspInfoByPlugin(uint handle)
    {
        ThrowIfDisposed();
        Fmod.DspDescription* desc;
        var result = _handle.GetDspInfoByPlugin(handle, &desc);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)desc;
    }

    /// <summary>
    ///     Register a Codec plug-in description structure for later use.
    /// </summary>
    /// <param name="description">
    ///     Structure describing the Codec to register. (<see cref="Fmod.CodecDescription" />)
    /// </param>
    /// <param name="priority">
    ///     Codec load priority where 0 represents most important and higher numbers represent less importance.
    /// </param>
    /// <returns>
    ///     Plugin handle.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         To create an instances of this plug-in use <see cref="CreateSound(string, Fmod.Mode)" /> and
    ///         <see cref="CreateStream(string, Fmod.Mode)" />.
    ///     </para>
    ///     <para>
    ///         When opening a file each Codec tests whether it can support the file format in <c>priority</c> order. The
    ///         priority for each <see cref="Fmod.SoundType" /> are as follows:
    ///     </para>
    ///     <para>
    ///         XMA, AT9, Vorbis, Opus and FADPCM are supported through the FSB format, and therefore have the same priority as
    ///         FSB.
    ///     </para>
    ///     <para>
    ///         Media Foundation is supported through the User codec, and therefore has the same priority as User.
    ///     </para>
    ///     <para>
    ///         Raw and User are only accessible if <see cref="Fmod.Mode.OpenRaw" /> or <see cref="Fmod.Mode.OpenUser" /> is specified as the mode in
    ///         <see cref="CreateSound(string, Fmod.Mode)" />.
    ///     </para>
    /// </remarks>
    public unsafe uint RegisterCodec(IntPtr description, uint priority)
    {
        ThrowIfDisposed();
        uint handle;
        var result = _handle.RegisterCodec((Fmod.CodecDescription*)description.ToPointer(), &handle, priority);
        FmodException.ThrowIfFailed(result);
        return handle;
    }

    /// <summary>
    ///     Register a <see cref="FmodDsp" /> plug-in description structure for later use.
    /// </summary>
    /// <param name="description">
    ///     Structure describing the DSP to register. (<see cref="Fmod.DspDescription" />)
    /// </param>
    /// <returns>
    ///     Plugin handle.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         To create an instance of this plug-in, use <see cref="CreateDspByPlugin" />.
    ///     </para>
    /// </remarks>
    public unsafe uint RegisterDsp(IntPtr description)
    {
        ThrowIfDisposed();
        uint handle;
        var result = _handle.RegisterDsp((Fmod.DspDescription*)description.ToPointer(), &handle);
        FmodException.ThrowIfFailed(result);
        return handle;
    }

    /// <summary>
    ///     Register an Output plug-in description structure for later use.
    /// </summary>
    /// <param name="description">
    ///     Structure describing the Output to register. (<see cref="Fmod.OutputDescription" />)
    /// </param>
    /// <returns>
    ///     Plugin handle.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         To select this plug-in for output use, use <see cref="SetOutputByPlugin" />.
    ///     </para>
    /// </remarks>
    public unsafe uint RegisterOutput(IntPtr description)
    {
        ThrowIfDisposed();
        uint handle;
        var result = _handle.RegisterOutput((Fmod.OutputDescription*)description.ToPointer(), &handle);
        FmodException.ThrowIfFailed(result);
        return handle;
    }

    #endregion

    #region Network configuration

    /// <summary>
    ///     Set the timeout for network streams.
    /// </summary>
    /// <seealso cref="NetworkTimeout" />
    public int NetworkTimeout
    {
        get => GetNetworkTimeout();
        set => SetNetworkTimeout(value);
    }

    /// <inheritdoc cref="NetworkTimeout" />
    public int NetworkTimeOut
    {
        get => NetworkTimeout;
        set => NetworkTimeout = value;
    }

    private void SetNetworkTimeout(int timeout)
    {
        ThrowIfDisposed();
        var result = _handle.SetNetworkTimeout(timeout);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe int GetNetworkTimeout()
    {
        ThrowIfDisposed();
        int timeout;
        var result = _handle.GetNetworkTimeout(&timeout);
        FmodException.ThrowIfFailed(result);
        return timeout;
    }

    /// <summary>
    ///     Set a proxy server to use for all subsequent internet connections.
    /// </summary>
    /// <param name="proxy">
    ///     Proxy server URL. (UTF-8 string)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Specify the proxy in <c>host:port</c> format e.g. <c>www.fmod.com:8888</c> (defaults to port 80 if no port is
    ///         specified).
    ///     </para>
    ///     <para>
    ///         Basic authentication is supported using <c>user:password@host:port</c> format e.g.
    ///         <c>bob:sekrit123@www.fmod.com:8888</c>
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetNetworkProxy" />
    public unsafe void SetNetworkProxy(string proxy)
    {
        ThrowIfDisposed();
        using var nativeProxy = new FmodString(proxy);
        fixed (sbyte* pProxy = nativeProxy.Span)
        {
            var result = _handle.SetNetworkProxy(pProxy);
            FmodException.ThrowIfFailed(result);
        }
    }

    /// <summary>
    ///     Retrieves the URL of the proxy server used in internet streaming.
    /// </summary>
    /// <returns>
    ///     Proxy server URL string.
    /// </returns>
    /// <seealso cref="SetNetworkProxy" />
    public unsafe string GetNetworkProxy()
    {
        ThrowIfDisposed();
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(512);
        try
        {
            Fmod.Result result;
            fixed (sbyte* pProxy = buffer)
            {
                result = _handle.GetNetworkProxy(pProxy, buffer.Length);
            }

            FmodException.ThrowIfFailed(result);
            fixed (sbyte* pProxy = buffer)
            {
                var len = 0;
                while (len < buffer.Length && pProxy[len] != 0) len++;
                return new string(pProxy, 0, len, Encoding.UTF8);
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    #endregion

    #region Information

    /// <summary>
    ///     Retrieves the FMOD version and build number.
    /// </summary>
    /// <returns>
    ///     A tuple containing the header version and binary build number.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The version is a 32 bit hexadecimal value formatted as 16:8:8, with the upper 16 bits being the product
    ///         version, the middle 8 bits being the major version and the bottom 8 bits being the minor version. For example a
    ///         value of 0x00010203 is equal to 1.02.03.
    ///     </para>
    ///     <para>
    ///         Compare against <see cref="Fmod.Version" /> to make sure header and runtime library versions match.
    ///     </para>
    /// </remarks>
    /// <seealso cref="FmodSystem()" />
    public unsafe (uint Version, uint BuildNumber) GetVersion()
    {
        ThrowIfDisposed();
        uint version;
        uint buildNumber;
        var result = _handle.GetVersion(&version, &buildNumber);
        FmodException.ThrowIfFailed(result);
        return (version, buildNumber);
    }

    /// <summary>
    ///     Retrieves an output type specific internal native interface.
    /// </summary>
    /// <returns>
    ///     Low-level output handle pointer.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Reinterpret the returned handle based on the selected output type, not all types return something.
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description><see cref="Fmod.OutputType.WavWriter" />: Pointer to stdio FILE is returned.</description>
    ///         </item>
    ///         <item>
    ///             <description><see cref="Fmod.OutputType.WavWriterNrt" />: Pointer to stdio FILE is returned.</description>
    ///         </item>
    ///         <item>
    ///             <description><see cref="Fmod.OutputType.WasApi" />: Pointer to type IAudioClient is returned.</description>
    ///         </item>
    ///         <item>
    ///             <description><see cref="Fmod.OutputType.Alsa" />: Pointer to type snd_pcm_t is returned.</description>
    ///         </item>
    ///         <item>
    ///             <description><see cref="Fmod.OutputType.CoreAudio" />: Handle of type AudioUnit is returned.</description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <see cref="Fmod.OutputType.AudioOut" />: Pointer to type int is returned. Handle returned from
    ///                 sceAudioOutOpen.
    ///             </description>
    ///         </item>
    ///     </list>
    /// </remarks>
    /// <seealso cref="Fmod.OutputType" />
    /// <seealso cref="Output" />
    /// <seealso cref="Init" />
    public unsafe IntPtr GetOutputHandle()
    {
        ThrowIfDisposed();
        void* handleValue;
        var result = _handle.GetOutputHandle(&handleValue);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)handleValue;
    }

    /// <summary>
    ///     Retrieves the number of currently playing Channels.
    /// </summary>
    /// <returns>
    ///     A tuple containing the number of currently playing channels and real (non-virtual) channels.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         For differences between real and virtual voices see the Virtual Voice System section of the Managing Resources
    ///         in the Core API chapter for more information.
    ///     </para>
    /// </remarks>
    public unsafe (int Channels, int RealChannels) GetChannelsPlaying()
    {
        ThrowIfDisposed();
        int channels;
        int realChannels;
        var result = _handle.GetChannelsPlaying(&channels, &realChannels);
        FmodException.ThrowIfFailed(result);
        return (channels, realChannels);
    }

    /// <summary>
    ///     Retrieves the amount of CPU used for different parts of the Core API.
    /// </summary>
    /// <returns>
    ///     CPU usage statistics struct (<see cref="Fmod.CpuUsage" />).
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         For readability, the percentage values are smoothed to provide a more stable output.
    ///     </para>
    /// </remarks>
    public unsafe Fmod.CpuUsage GetCpuUsage()
    {
        ThrowIfDisposed();
        Fmod.CpuUsage usage = default;
        var result = _handle.GetCpuUsage(&usage);
        FmodException.ThrowIfFailed(result);
        return usage;
    }

    /// <summary>
    ///     Retrieves information about file reads.
    /// </summary>
    /// <returns>
    ///     A tuple containing sample bytes read, stream bytes read, and other bytes read.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The values returned are running totals that never reset.
    ///     </para>
    /// </remarks>
    public unsafe (long SampleBytesRead, long StreamBytesRead, long OtherBytesRead) GetFileUsage()
    {
        ThrowIfDisposed();
        long sample, stream, other;
        var result = _handle.GetFileUsage(&sample, &stream, &other);
        FmodException.ThrowIfFailed(result);
        return (sample, stream, other);
    }

    /// <summary>
    ///     Retrieves the default matrix used to convert from one speaker mode to another.
    /// </summary>
    /// <param name="sourceSpeakerMode">
    ///     The speaker mode being converted from. (<see cref="Fmod.SpeakerMode" />)
    /// </param>
    /// <param name="targetSpeakerMode">
    ///     The speaker mode being converted to. (<see cref="Fmod.SpeakerMode" />)
    /// </param>
    /// <param name="matrix">
    ///     The output matrix. Its minimum size in number of floats must be the number of source channels multiplied by the
    ///     number of target channels. Source and target channels cannot exceed <see cref="Fmod.MaxChannelWidth" />.
    /// </param>
    /// <param name="matrixHop">
    ///     The number of source channels in the matrix. If this is 0, the number of source channels will be derived from
    ///     <c>sourcespeakermode</c>. Maximum of <see cref="Fmod.MaxChannelWidth" />.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The gain for source channel 's' to target channel 't' is matrix[t * matrixhop + s].
    ///     </para>
    ///     <para>
    ///         If 'sourcespeakermode' or 'targetspeakermode' is <see cref="Fmod.SpeakerMode.Raw" />, this function will return
    ///         <see cref="Fmod.Result.ErrInvalidParam" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetSpeakerModeChannels" />
    public unsafe void GetDefaultMixMatrix(Fmod.SpeakerMode sourceSpeakerMode, Fmod.SpeakerMode targetSpeakerMode,
        float[] matrix, int matrixHop)
    {
        ThrowIfDisposed();
        fixed (float* pMatrix = matrix)
        {
            var result = _handle.GetDefaultMixMatrix(sourceSpeakerMode, targetSpeakerMode, pMatrix, matrixHop);
            FmodException.ThrowIfFailed(result);
        }
    }

    /// <summary>
    ///     Retrieves the channel count for a given speaker mode.
    /// </summary>
    /// <param name="mode">
    ///     Speaker mode to query. (<see cref="Fmod.SpeakerMode" />)
    /// </param>
    /// <returns>
    ///     Number of channels in the speaker mode.
    /// </returns>
    public unsafe int GetSpeakerModeChannels(Fmod.SpeakerMode mode)
    {
        ThrowIfDisposed();
        int channels;
        var result = _handle.GetSpeakerModeChannels(mode, &channels);
        FmodException.ThrowIfFailed(result);
        return channels;
    }

    #endregion

    #region Creation and retrieval

    /// <summary>
    ///     Retrieves the master ChannelGroup that all sounds ultimately route to.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This is the default <see cref="FmodChannelGroup" /> that <see cref="FmodChannel" />s play on, unless a different
    ///         <see cref="FmodChannelGroup" /> is specified with <see cref="PlaySound" />, <see cref="PlayDsp" /> or
    ///         <see cref="FmodChannel.ChannelGroup" />.
    ///     </para>
    ///     <para>
    ///         A master <see cref="FmodChannelGroup" /> can be used to do things like set the 'master volume' for all playing
    ///         <see cref="FmodChannel" />s. See <see cref="FmodChannelControl.Volume" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="CreateChannelGroup" />
    public FmodChannelGroup MasterChannelGroup
    {
        get
        {
            ThrowIfDisposed();
            return GetMasterChannelGroup();
        }
    }

    private unsafe FmodChannelGroup GetMasterChannelGroup()
    {
        ThrowIfDisposed();
        Fmod.ChannelGroup grpHandle = default;
        var result = _handle.GetMasterChannelGroup(&grpHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodChannelGroup(grpHandle, false);
    }

    /// <summary>
    ///     Loads a sound into memory, opens it for streaming or sets it up for callback based sounds.
    /// </summary>
    /// <param name="nameOrUrl">
    ///     Name of the file or URL to open (UTF-8 string) or a pointer to a preloaded sound memory block if <see cref="Fmod.Mode.OpenMemory" /> /
    ///     <see cref="Fmod.Mode.OpenMemoryPoint" /> is used.
    /// </param>
    /// <param name="mode">
    ///     Behavior modifier for opening the sound. (<see cref="Fmod.Mode" />) Default: <see cref="Fmod.Mode.Default" />
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodSound" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <see cref="Fmod.Mode.CreateSample" /> will try to load and decompress the whole sound into memory, use <see cref="Fmod.Mode.CreateStream" /> to open it
    ///         as a stream and have it play back in realtime from disk or another medium. <see cref="Fmod.Mode.CreateCompressedSample" /> can also
    ///         be used for certain formats to play the sound directly in its compressed format from the mixer.
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 To open a file or URL as a stream, so that it decompresses / reads at runtime, instead of
    ///                 loading / decompressing into memory all at the time of this call, use the <see cref="Fmod.Mode.CreateStream" /> flag.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 To open a file or URL as a compressed sound effect that is not streamed and is not
    ///                 decompressed into memory at load time, use <see cref="Fmod.Mode.CreateCompressedSample" />. This is supported with MPEG
    ///                 (mp2/mp3), ADPCM/FADPCM, XMA, AT9 and FSB Vorbis files only. This is useful for those who want realtime
    ///                 compressed soundeffects, but not the overhead of disk access.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 To open a sound as 2D, so that it is not affected by 3D processing, use the <see cref="Fmod.Mode._2D" /> flag. 3D
    ///                 sound commands will be ignored on these types of sounds.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>To open a sound as 3D, so that it is treated as a 3D sound, use the <see cref="Fmod.Mode._3D" /> flag.</description>
    ///         </item>
    ///     </list>
    ///     <para>
    ///         Note that <see cref="Fmod.Mode.OpenRaw" />, <see cref="Fmod.Mode.OpenMemory" />, <see cref="Fmod.Mode.OpenMemoryPoint" /> and <see cref="Fmod.Mode.OpenUser" /> will not work here without the
    ///         exinfo structure present, as more information is needed.
    ///     </para>
    ///     <para>
    ///         Use <see cref="Fmod.Mode.NonBlocking" /> to have the sound open or load in the background. You can use <see cref="FmodSound.OpenState" /> to
    ///         determine if it has finished loading / opening or not. While it is loading (not ready), sound functions are not
    ///         accessible for that sound. Do not free memory provided with <see cref="Fmod.Mode.OpenMemory" /> if the sound is not in a ready
    ///         state, as it will most likely lead to a crash.
    ///     </para>
    ///     <para>
    ///         To account for slow media that might cause buffer underrun (skipping / stuttering / repeating blocks of audio)
    ///         with sounds created with <see cref="Fmod.Mode.CreateStream" />, use <see cref="StreamBufferSize" /> to increase read ahead.
    ///     </para>
    ///     <para>
    ///         As using <see cref="Fmod.Mode.OpenUser" /> causes FMOD to ignore whatever is passed as the first argument <c>name_or_data</c>,
    ///         recommended practice is to pass null or equivalent.
    ///     </para>
    ///     <para>
    ///         Specifying <see cref="Fmod.Mode.OpenMemoryPoint" /> will POINT to your memory rather allocating its own sound buffers and
    ///         duplicating it internally, this means you cannot free the memory while FMOD is using it, until after
    ///         <see cref="FmodSound.Release" /> is called.
    ///     </para>
    ///     <para>
    ///         With <see cref="Fmod.Mode.OpenMemoryPoint" />, only PCM formats and compressed formats using <see cref="Fmod.Mode.CreateCompressedSample" /> are
    ///         supported.
    ///     </para>
    ///     <para>
    ///         Use of <see cref="Fmod.Mode.NonBlocking" /> is currently not supported for JavaScript.
    ///     </para>
    /// </remarks>
    public unsafe FmodSound CreateSound(string nameOrUrl, Fmod.Mode mode)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(nameOrUrl);
        Fmod.Sound soundHandle = default;

        fixed (sbyte* pName = nativeName.Span)
        {
            var result = _handle.CreateSound(pName, mode, null, &soundHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSound(soundHandle);
    }

    /// <summary>
    ///     Loads a sound into memory, opens it for streaming or sets it up for callback based sounds.
    /// </summary>
    /// <param name="nameOrUrl">
    ///     Name of the file or URL to open (UTF-8 string) or a pointer to a preloaded sound memory block if <see cref="Fmod.Mode.OpenMemory" /> /
    ///     <see cref="Fmod.Mode.OpenMemoryPoint" /> is used.
    /// </param>
    /// <param name="mode">
    ///     Behavior modifier for opening the sound. (<see cref="Fmod.Mode" />) Default: <see cref="Fmod.Mode.Default" />
    /// </param>
    /// <param name="exInfo">
    ///     Extended information for creating the sound. (<see cref="Fmod.CreateSoundExInfo" />)
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodSound" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <see cref="Fmod.Mode.CreateSample" /> will try to load and decompress the whole sound into memory, use <see cref="Fmod.Mode.CreateStream" /> to open it
    ///         as a stream and have it play back in realtime from disk or another medium. <see cref="Fmod.Mode.CreateCompressedSample" /> can also
    ///         be used for certain formats to play the sound directly in its compressed format from the mixer.
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 To open a file or URL as a stream, so that it decompresses / reads at runtime, instead of
    ///                 loading / decompressing into memory all at the time of this call, use the <see cref="Fmod.Mode.CreateStream" /> flag.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 To open a file or URL as a compressed sound effect that is not streamed and is not
    ///                 decompressed into memory at load time, use <see cref="Fmod.Mode.CreateCompressedSample" />. This is supported with MPEG
    ///                 (mp2/mp3), ADPCM/FADPCM, XMA, AT9 and FSB Vorbis files only. This is useful for those who want realtime
    ///                 compressed soundeffects, but not the overhead of disk access.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 To open a sound as 2D, so that it is not affected by 3D processing, use the <see cref="Fmod.Mode._2D" /> flag. 3D
    ///                 sound commands will be ignored on these types of sounds.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>To open a sound as 3D, so that it is treated as a 3D sound, use the <see cref="Fmod.Mode._3D" /> flag.</description>
    ///         </item>
    ///     </list>
    ///     <para>
    ///         Note that <see cref="Fmod.Mode.OpenRaw" />, <see cref="Fmod.Mode.OpenMemory" />, <see cref="Fmod.Mode.OpenMemoryPoint" /> and <see cref="Fmod.Mode.OpenUser" /> will not work here without the
    ///         exinfo structure present, as more information is needed.
    ///     </para>
    ///     <para>
    ///         Use <see cref="Fmod.Mode.NonBlocking" /> to have the sound open or load in the background. You can use <see cref="FmodSound.OpenState" /> to
    ///         determine if it has finished loading / opening or not. While it is loading (not ready), sound functions are not
    ///         accessible for that sound. Do not free memory provided with <see cref="Fmod.Mode.OpenMemory" /> if the sound is not in a ready
    ///         state, as it will most likely lead to a crash.
    ///     </para>
    ///     <para>
    ///         To account for slow media that might cause buffer underrun (skipping / stuttering / repeating blocks of audio)
    ///         with sounds created with <see cref="Fmod.Mode.CreateStream" />, use <see cref="StreamBufferSize" /> to increase read ahead.
    ///     </para>
    ///     <para>
    ///         As using <see cref="Fmod.Mode.OpenUser" /> causes FMOD to ignore whatever is passed as the first argument <c>name_or_data</c>,
    ///         recommended practice is to pass null or equivalent.
    ///     </para>
    ///     <para>
    ///         Specifying <see cref="Fmod.Mode.OpenMemoryPoint" /> will POINT to your memory rather allocating its own sound buffers and
    ///         duplicating it internally, this means you cannot free the memory while FMOD is using it, until after
    ///         <see cref="FmodSound.Release" /> is called.
    ///     </para>
    ///     <para>
    ///         With <see cref="Fmod.Mode.OpenMemoryPoint" />, only PCM formats and compressed formats using <see cref="Fmod.Mode.CreateCompressedSample" /> are
    ///         supported.
    ///     </para>
    /// </remarks>
    public unsafe FmodSound CreateSound(string nameOrUrl, Fmod.Mode mode, ref Fmod.CreateSoundExInfo exInfo)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(nameOrUrl);
        Fmod.Sound soundHandle = default;

        fixed (sbyte* pName = nativeName.Span)
        fixed (Fmod.CreateSoundExInfo* pExInfo = &exInfo)
        {
            var result = _handle.CreateSound(pName, mode, pExInfo, &soundHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSound(soundHandle);
    }

    /// <summary>
    ///     Creates a sound directly from an FMOD Studio <see cref="Fmod.Studio.SoundInfo" /> structure (e.g. from an Audio Table).
    /// </summary>
    /// <param name="soundInfo">Sound info retrieved via <see cref="FmodStudioSystem.GetSoundInfo" />.</param>
    /// <param name="extraMode">Extra mode flags to combine with the sound info's mode. Default: <see cref="Fmod.Mode.LoopNormal" /> | <see cref="Fmod.Mode.CreateCompressedSample" /> | <see cref="Fmod.Mode.NonBlocking" />.</param>
    /// <returns>Newly created <see cref="FmodSound" /> object.</returns>
    public unsafe FmodSound CreateSound(
        in Fmod.Studio.SoundInfo soundInfo,
        Fmod.Mode extraMode = Fmod.Mode.LoopNormal | Fmod.Mode.CreateCompressedSample | Fmod.Mode.NonBlocking)
    {
        ThrowIfDisposed();
        Fmod.Sound soundHandle = default;
        var exInfo = soundInfo.ExInfo;
        var mode = soundInfo.Mode | extraMode;

        var result = _handle.CreateSound(soundInfo.NameOrData, mode, &exInfo, &soundHandle);
        FmodException.ThrowIfFailed(result);

        return new FmodSound(soundHandle);
    }

    /// <summary>
    ///     Opens a sound for streaming.
    /// </summary>
    /// <param name="nameOrUrl">
    ///     Name of the file or URL to open (UTF-8 string) or a pointer to a preloaded sound memory block if <see cref="Fmod.Mode.OpenMemory" /> /
    ///     <see cref="Fmod.Mode.OpenMemoryPoint" /> is used.
    /// </param>
    /// <param name="mode">
    ///     Behavior modifier for opening the sound. (<see cref="Fmod.Mode" />) Default: <see cref="Fmod.Mode.Default" />
    /// </param>
    /// <returns>
    ///     Newly created stream <see cref="FmodSound" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This is a convenience function for <see cref="CreateSound(string, Fmod.Mode)" /> with the <see cref="Fmod.Mode.CreateStream" />
    ///         flag added.
    ///     </para>
    ///     <para>
    ///         A stream only has one decode buffer and file handle, and therefore can only be played once. It cannot play
    ///         multiple times at once because it cannot share a stream buffer if the stream is playing at different positions.
    ///         Open multiple streams to have them play concurrently.
    ///     </para>
    /// </remarks>
    public unsafe FmodSound CreateStream(string nameOrUrl, Fmod.Mode mode)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(nameOrUrl);
        Fmod.Sound soundHandle = default;

        fixed (sbyte* pName = nativeName.Span)
        {
            var result = _handle.CreateStream(pName, mode, null, &soundHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSound(soundHandle);
    }

    /// <summary>
    ///     Loads a sound into memory, opens it for streaming or sets it up for callback based sounds.
    /// </summary>
    /// <param name="nameOrUrl">
    ///     Name of the file or URL to open (UTF-8 string) or a pointer to a preloaded sound memory block if <see cref="Fmod.Mode.OpenMemory" /> /
    ///     <see cref="Fmod.Mode.OpenMemoryPoint" /> is used.
    /// </param>
    /// <param name="mode">
    ///     Behavior modifier for opening the sound. (<see cref="Fmod.Mode" />) Default: <see cref="Fmod.Mode.Default" />
    /// </param>
    /// <param name="exInfo">
    ///     Extended information for creating the sound. (<see cref="Fmod.CreateSoundExInfo" />)
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodSound" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <see cref="Fmod.Mode.CreateSample" /> will try to load and decompress the whole sound into memory, use <see cref="Fmod.Mode.CreateStream" /> to open it
    ///         as a stream and have it play back in realtime from disk or another medium. <see cref="Fmod.Mode.CreateCompressedSample" /> can also
    ///         be used for certain formats to play the sound directly in its compressed format from the mixer.
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 To open a file or URL as a stream, so that it decompresses / reads at runtime, instead of
    ///                 loading / decompressing into memory all at the time of this call, use the <see cref="Fmod.Mode.CreateStream" /> flag.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 To open a file or URL as a compressed sound effect that is not streamed and is not
    ///                 decompressed into memory at load time, use <see cref="Fmod.Mode.CreateCompressedSample" />. This is supported with MPEG
    ///                 (mp2/mp3), ADPCM/FADPCM, XMA, AT9 and FSB Vorbis files only. This is useful for those who want realtime
    ///                 compressed soundeffects, but not the overhead of disk access.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 To open a sound as 2D, so that it is not affected by 3D processing, use the <see cref="Fmod.Mode._2D" /> flag. 3D
    ///                 sound commands will be ignored on these types of sounds.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>To open a sound as 3D, so that it is treated as a 3D sound, use the <see cref="Fmod.Mode._3D" /> flag.</description>
    ///         </item>
    ///     </list>
    ///     <para>
    ///         Note that <see cref="Fmod.Mode.OpenRaw" />, <see cref="Fmod.Mode.OpenMemory" />, <see cref="Fmod.Mode.OpenMemoryPoint" /> and <see cref="Fmod.Mode.OpenUser" /> will not work here without the
    ///         exinfo structure present, as more information is needed.
    ///     </para>
    ///     <para>
    ///         Use <see cref="Fmod.Mode.NonBlocking" /> to have the sound open or load in the background. You can use <see cref="FmodSound.OpenState" /> to
    ///         determine if it has finished loading / opening or not. While it is loading (not ready), sound functions are not
    ///         accessible for that sound. Do not free memory provided with <see cref="Fmod.Mode.OpenMemory" /> if the sound is not in a ready
    ///         state, as it will most likely lead to a crash.
    ///     </para>
    ///     <para>
    ///         To account for slow media that might cause buffer underrun (skipping / stuttering / repeating blocks of audio)
    ///         with sounds created with <see cref="Fmod.Mode.CreateStream" />, use <see cref="StreamBufferSize" /> to increase read ahead.
    ///     </para>
    ///     <para>
    ///         As using <see cref="Fmod.Mode.OpenUser" /> causes FMOD to ignore whatever is passed as the first argument <c>name_or_data</c>,
    ///         recommended practice is to pass null or equivalent.
    ///     </para>
    ///     <para>
    ///         Specifying <see cref="Fmod.Mode.OpenMemoryPoint" /> will POINT to your memory rather allocating its own sound buffers and
    ///         duplicating it internally, this means you cannot free the memory while FMOD is using it, until after
    ///         <see cref="FmodSound.Release" /> is called.
    ///     </para>
    ///     <para>
    ///         With <see cref="Fmod.Mode.OpenMemoryPoint" />, only PCM formats and compressed formats using <see cref="Fmod.Mode.CreateCompressedSample" /> are
    ///         supported.
    ///     </para>
    ///     <para>
    ///         Use of <see cref="Fmod.Mode.NonBlocking" /> is currently not supported for JavaScript.
    ///     </para>
    /// </remarks>
    public unsafe FmodSound CreateStream(string nameOrUrl, Fmod.Mode mode, ref Fmod.CreateSoundExInfo exInfo)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(nameOrUrl);
        Fmod.Sound soundHandle = default;

        fixed (sbyte* pName = nativeName.Span)
        fixed (Fmod.CreateSoundExInfo* pExInfo = &exInfo)
        {
            var result = _handle.CreateStream(pName, mode, pExInfo, &soundHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSound(soundHandle);
    }

    /// <summary>
    ///     Create a <see cref="FmodDsp" /> given a plug-in description structure.
    /// </summary>
    /// <param name="description">
    ///     Structure describing the DSP to create. (<see cref="Fmod.DspDescription" />)
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodDsp" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         A DSP unit is a module that can be inserted into the DSP graph to allow sound filtering or sound generation.
    ///         For more information, see the DSP Architecture and Usage section of the Using DSP Effects in the Core API
    ///         chapter.
    ///     </para>
    ///     <para>
    ///         DSPs must be attached to the DSP graph before they become active, either via
    ///         <see cref="FmodChannelControl.AddDsp" /> or <see cref="FmodDsp.AddInput" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="CreateDspByType" />
    /// <seealso cref="CreateDspByPlugin" />
    public unsafe FmodDsp CreateDsp(IntPtr description)
    {
        ThrowIfDisposed();
        Fmod.Dsp dspHandle;
        var result = _handle.CreateDsp((Fmod.DspDescription*)description.ToPointer(), &dspHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodDsp(dspHandle);
    }

    /// <summary>
    ///     Create a <see cref="FmodDsp" /> with a specified built-in type index.
    /// </summary>
    /// <param name="type">
    ///     Type of built-in unit. (<see cref="Fmod.DspType" />)
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodDsp" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         A DSP unit (or "DSP") is a module that can be inserted into the DSP graph to allow sound filtering or sound
    ///         generation. For more information, see the DSP Architecture and Usage section of the Using DSP Effects in the
    ///         Core API chapter.
    ///     </para>
    ///     <para>
    ///         DSPs must be attached to the DSP graph before they become active, either via
    ///         <see cref="FmodChannelControl.AddDsp" /> or <see cref="FmodDsp.AddInput" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="CreateDsp" />
    public unsafe FmodDsp CreateDspByType(Fmod.DspType type)
    {
        ThrowIfDisposed();
        Fmod.Dsp dspHandle;
        var result = _handle.CreateDspByType(type, &dspHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodDsp(dspHandle);
    }

    /// <summary>
    ///     Create a DSPConnection object.
    /// </summary>
    /// <param name="type">
    ///     Type of connection. (<see cref="Fmod.DspConnectionType" />)
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodDspConnection" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Creating a DSP connection with this function allows you to configure its initial state before using it to
    ///         connect two DSPs via <see cref="FmodDsp.AddInput" />.
    ///     </para>
    /// </remarks>
    public unsafe FmodDspConnection CreateDspConnection(Fmod.DspConnectionType type = Fmod.DspConnectionType.Standard)
    {
        ThrowIfDisposed();
        Fmod.DspConnection conn;
        var result = _handle.CreateDspConnection(type, &conn);
        FmodException.ThrowIfFailed(result);
        return new FmodDspConnection(conn);
    }

    /// <summary>
    ///     Create a ChannelGroup object.
    /// </summary>
    /// <param name="name">
    ///     Label for identification purposes. (UTF-8 string)
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodChannelGroup" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <see cref="FmodChannelGroup" />s can be used to assign / group <see cref="FmodChannel" />s, for things such as volume
    ///         scaling. <see cref="FmodChannelGroup" />s are also used for sub-mixing. Any <see cref="FmodChannel" />s that are
    ///         assigned to a <see cref="FmodChannelGroup" /> get submixed into that <see cref="FmodChannelGroup" />'s 'tail'
    ///         <see cref="FmodDsp" />. See <see cref="Fmod.ChannelControlDspIndex.Tail" />.
    ///     </para>
    ///     <para>
    ///         If a <see cref="FmodChannelGroup" /> has an effect added to it, the effect is processed post-mix from the
    ///         <see cref="FmodChannel" />s and <see cref="FmodChannelGroup" />s below it in the mix hierarchy. For more information,
    ///         see the DSP Architecture and Usage section of the Using DSP Effects in the Core API chapter.
    ///     </para>
    ///     <para>
    ///         All <see cref="FmodChannelGroup" />s will initially output directly to the master <see cref="FmodChannelGroup" /> (See
    ///         <see cref="MasterChannelGroup" />). <see cref="FmodChannelGroup" />s can be re-parented this with
    ///         <see cref="FmodChannelGroup.AddGroup" />.
    ///     </para>
    /// </remarks>
    public unsafe FmodChannelGroup CreateChannelGroup(string name)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(name);
        Fmod.ChannelGroup grpHandle = default;

        fixed (sbyte* pName = nativeName.Span)
        {
            var result = _handle.CreateChannelGroup(pName, &grpHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodChannelGroup(grpHandle);
    }

    /// <summary>
    ///     Creates a SoundGroup object.
    /// </summary>
    /// <param name="name">
    ///     Name of the sound group.
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodSoundGroup" /> object.
    /// </returns>
    /// <seealso cref="FmodSoundGroup" />
    public unsafe FmodSoundGroup CreateSoundGroup(string name)
    {
        ThrowIfDisposed();
        using var nativeName = new FmodString(name);
        Fmod.SoundGroup groupHandle;
        fixed (sbyte* pName = nativeName.Span)
        {
            var result = _handle.CreateSoundGroup(pName, &groupHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSoundGroup(groupHandle);
    }

    /// <summary>
    ///     Creates a 'virtual reverb' object. This object reacts to 3D location and morphs the reverb environment based on how
    ///     close it is to the reverb object's center. Multiple reverb objects can be created to achieve a multi-reverb
    ///     environment. 1 reverb object is used for all 3D reverb objects (slot 0 by default).
    /// </summary>
    /// <returns>
    ///     Newly created <see cref="FmodReverb3D" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The 3D reverb object is a sphere having 3D attributes (position, minimum distance, maximum distance) and reverb
    ///         properties.
    ///     </para>
    ///     <para>
    ///         The properties and 3D attributes of all reverb objects collectively determine, along with the listener's
    ///         position, the settings of and input gains into a single 3D reverb DSP.
    ///     </para>
    ///     <para>
    ///         When the listener is within the sphere of effect of one or more 3D reverbs, the listener's 3D reverb properties
    ///         are a weighted combination of such 3D reverbs.
    ///     </para>
    ///     <para>
    ///         When the listener is outside all of the reverbs, no reverb is applied.
    ///     </para>
    ///     <para>
    ///         <see cref="SetReverbProperties" /> can be used to create an alternative reverb that can be used for 2D and
    ///         background global reverb.
    ///     </para>
    ///     <para>
    ///         To avoid this reverb interfering with the reverb slot used by the 3D reverb, 2D reverb should use a different
    ///         slot id with <see cref="SetReverbProperties" />, otherwise <see cref="Fmod.AdvancedSettings.Reverb3DInstance" />
    ///         can also be used to place 3D reverb on a different reverb slot.
    ///     </para>
    ///     <para>
    ///         Use <see cref="FmodChannelControl.SetReverbProperties" /> to turn off reverb for 2D sounds (ie set wet = 0).
    ///     </para>
    ///     <para>
    ///         Creating multiple reverb objects does not impact performance. This is because these reverb objects are 'virtual
    ///         reverbs': There is only one reverb <see cref="FmodDsp" /> running at a time, and its parameter values are morphed
    ///         to those of each virtual reverb as needed.
    ///     </para>
    ///     <para>
    ///         To remove the reverb DSP unit and the associated CPU cost, first make sure all 3D reverb objects are released.
    ///         Then, call <see cref="SetReverbProperties" /> with the 3D reverb's slot ID (0 by default) with a property point
    ///         of 0 or NULL, to signal that the reverb instance should be deleted.
    ///     </para>
    ///     <para>
    ///         If a 3D reverb is still present, and <see cref="SetReverbProperties" /> function is called to free the reverb,
    ///         the 3D reverb system recreates it upon the next <see cref="Update" /> call.
    ///     </para>
    ///     <para>
    ///         The 3D reverb system does not affect Studio events unless it is explicitly enabled by calling
    ///         <see cref="FmodEventInstance.SetReverbLevel" /> on each event instance.
    ///     </para>
    /// </remarks>
    public unsafe FmodReverb3D CreateReverb3D()
    {
        ThrowIfDisposed();
        Fmod.Reverb3D reverbHandle = default;
        var result = _handle.CreateReverb3D(&reverbHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodReverb3D(reverbHandle);
    }

    /// <summary>
    ///     Plays a Sound on a Channel.
    /// </summary>
    /// <param name="sound">
    ///     Sound to play. (<see cref="FmodSound" />)
    /// </param>
    /// <param name="channelGroup">
    ///     Group to output to instead of the master. (<see cref="FmodChannelGroup" />)
    /// </param>
    /// <param name="paused">
    ///     Whether to start in the paused state. Start a <see cref="FmodChannel" /> paused to allow altering attributes without it
    ///     being audible, then follow it up with setting <see cref="FmodChannelControl.Paused" /> to <c>false</c>. Units:
    ///     Boolean
    /// </param>
    /// <returns>
    ///     The <see cref="FmodChannel" /> playing the sound.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         When a sound is played, it will use the sound's default frequency and priority. See <see cref="FmodSound.SetDefaults" />.
    ///     </para>
    ///     <para>
    ///         A sound defined as <see cref="Fmod.Mode._3D" /> will by default play at the 3D position of the listener. To set the 3D position of
    ///         the <see cref="FmodChannel" /> before the sound is audible, start the <see cref="FmodChannel" /> paused by setting the
    ///         <c>paused</c> parameter to true, and call <see cref="FmodChannelControl.Set3DAttributes" />.
    ///     </para>
    ///     <para>
    ///         Specifying a <c>channelgroup</c> as part of playSound is more efficient than using <see cref="FmodChannel.ChannelGroup" />
    ///         after playSound, and could avoid audible glitches if the playSound is not in a paused state.
    ///     </para>
    ///     <para>
    ///         <see cref="FmodChannel" />s are reference counted to handle dead or stolen <see cref="FmodChannel" /> handles. For more
    ///         information, see the Channel and Channel Group Handles section of the Mixing and Routing in the Core API
    ///         chapter.
    ///     </para>
    ///     <para>
    ///         Playing more <see cref="FmodSound" />s than physical <see cref="FmodChannel" />s allow is handled with virtual voices.
    ///         See the Virtual Voice System section of the Managing Resources in the Core API chapter for more information.
    ///     </para>
    /// </remarks>
    /// <seealso cref="CreateSound(string, Fmod.Mode)" />
    /// <seealso cref="CreateStream(string, Fmod.Mode)" />
    public unsafe FmodChannel PlaySound(FmodSound sound, FmodChannelGroup? channelGroup, bool paused)
    {
        ThrowIfDisposed();
        Fmod.Sound nativeSound = sound;
        var nativeGroup = channelGroup != null ? (Fmod.ChannelGroup)channelGroup : default;
        Fmod.Channel chanHandle = default;

        var result = _handle.PlaySound(nativeSound, nativeGroup, paused, &chanHandle);
        FmodException.ThrowIfFailed(result);

        return new FmodChannel(chanHandle);
    }

    /// <summary>
    ///     Plays a <see cref="FmodDsp" /> along with any of its inputs on a <see cref="FmodChannel" />.
    /// </summary>
    /// <param name="dsp">
    ///     Unit to play. (<see cref="FmodDsp" />)
    /// </param>
    /// <param name="channelGroup">
    ///     Group to output to instead of the master. (<see cref="FmodChannelGroup" />)
    /// </param>
    /// <param name="paused">
    ///     Whether to start in the paused state. Start a <see cref="FmodChannel" /> paused to allow altering attributes without it
    ///     being audible, then follow it up with setting <see cref="FmodChannelControl.Paused" /> to <c>false</c>. Units:
    ///     Boolean
    /// </param>
    /// <returns>
    ///     The <see cref="FmodChannel" /> playing the DSP unit.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Specifying a <c>channelgroup</c> as part of playDSP is more efficient than using <see cref="FmodChannel.ChannelGroup" /> after
    ///         playDSP, and could avoid audible glitches if the playDSP is not in a paused state.
    ///     </para>
    ///     <para>
    ///         If <c>dsp</c> returns <see cref="Fmod.Result.ErrFileEof" /> from its process or read callback, the channel will stop.
    ///     </para>
    ///     <para>
    ///         <see cref="FmodChannel" />s are reference counted to handle dead or stolen <see cref="FmodChannel" /> handles. See the
    ///         Channel and Channel Group Handles section of the Mixing and Routing in the Core API chapter for more
    ///         information.
    ///     </para>
    ///     <para>
    ///         Playing more <see cref="FmodSound" />s or <see cref="FmodDsp" />s than physical <see cref="FmodChannel" />s allow is
    ///         handled with virtual voices. See the Virtual Voice System section of the Managing Resources in the Core API
    ///         chapter for more information.
    ///     </para>
    /// </remarks>
    /// <seealso cref="CreateDsp" />
    /// <seealso cref="CreateDspByType" />
    /// <seealso cref="CreateDspByPlugin" />
    public unsafe FmodChannel PlayDsp(FmodDsp dsp, FmodChannelGroup? channelGroup = null, bool paused = false)
    {
        ThrowIfDisposed();
        Fmod.Channel chanHandle;
        var cgHandle = channelGroup?.Native ?? default;
        var result = _handle.PlayDsp(dsp.Native, cgHandle, paused, &chanHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodChannel(chanHandle);
    }

    /// <summary>
    ///     Retrieves a handle to a Channel by ID.
    /// </summary>
    /// <param name="channelId">
    ///     Index in the FMOD <see cref="FmodChannel" /> pool. Specify a <see cref="FmodChannel" /> number from 0 to the 'maxchannels'
    ///     value specified in <see cref="Init" /> minus 1.
    /// </param>
    /// <returns>
    ///     The <see cref="FmodChannel" /> object at the specified index.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This function is mainly for getting handles to existing (playing) <see cref="FmodChannel" />s and setting their
    ///         attributes. The only way to 'create' an instance of a <see cref="FmodChannel" /> for playback is to use
    ///         <see cref="PlaySound" /> or <see cref="PlayDsp" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Init" />
    public unsafe FmodChannel GetChannel(int channelId)
    {
        ThrowIfDisposed();
        Fmod.Channel chanHandle;
        var result = _handle.GetChannel(channelId, &chanHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodChannel(chanHandle);
    }

    /// <summary>
    ///     Retrieve the description structure for a built-in <see cref="FmodDsp" /> plug-in.
    /// </summary>
    /// <param name="type">
    ///     Type of built-in unit. (<see cref="Fmod.DspType" />)
    /// </param>
    /// <returns>
    ///     Pointer to the DSP description structure.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <see cref="Fmod.DspType.Mixer" /> not supported.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetDspInfoByPlugin" />
    public unsafe IntPtr GetDspInfoByType(Fmod.DspType type)
    {
        ThrowIfDisposed();
        Fmod.DspDescription* desc;
        var result = _handle.GetDspInfoByType(type, &desc);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)desc;
    }

    /// <summary>
    ///     Retrieves the default SoundGroup, where all sounds are placed when they are created.
    /// </summary>
    /// <returns>
    ///     The master <see cref="Fmod.SoundGroup" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         If <see cref="Fmod.SoundGroup" /> is released, the <see cref="FmodSound" />s will be put back into this
    ///         <see cref="Fmod.SoundGroup" />.
    ///     </para>
    /// </remarks>
    public unsafe Fmod.SoundGroup GetMasterSoundGroup()
    {
        ThrowIfDisposed();
        Fmod.SoundGroup groupHandle;
        var result = _handle.GetMasterSoundGroup(&groupHandle);
        FmodException.ThrowIfFailed(result);
        return groupHandle;
    }

    #endregion

    #region Runtime control

    /// <summary>
    ///     Sets the position, velocity and orientation of the specified 3D sound listener.
    /// </summary>
    /// <param name="listener">
    ///     Index of listener to set 3D attributes on. Listeners are indexed from 0, to <see cref="Fmod.MaxListeners" /> - 1, in a
    ///     multi-listener environment. Range: [0, <see cref="Fmod.MaxListeners" />)
    /// </param>
    /// <param name="pos">
    ///     Position in 3D world space used for panning and attenuation. (<see cref="Fmod.Vector" />) Units: Distance units
    /// </param>
    /// <param name="vel">
    ///     Velocity in 3D space used for doppler. (<see cref="Fmod.Vector" />) Units: Distance units per second
    /// </param>
    /// <param name="forward">
    ///     Forwards orientation. (<see cref="Fmod.Vector" />)
    /// </param>
    /// <param name="up">
    ///     Upwards orientation. (<see cref="Fmod.Vector" />)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         The <c>forward</c> and <c>up</c> vectors must be perpendicular and be of unit length (magnitude of each vector
    ///         should be 1).
    ///     </para>
    ///     <para>
    ///         Vectors must be provided in the correct handedness.
    ///     </para>
    ///     <para>
    ///         For velocity, remember to use units per <b>second</b>, and not units per frame. This is a common mistake and
    ///         will make the doppler effect sound wrong if velocity is based on movement per frame rather than a fixed time
    ///         period.
    ///     </para>
    ///     <para>
    ///         If velocity per frame is calculated, it can be converted to velocity per second by dividing it by the time
    ///         taken between frames as a fraction of a second.
    ///     </para>
    ///     <para>
    ///         i.e.
    ///     </para>
    ///     <para>
    ///         At 60fps the formula would look like
    ///         <i>velocity_units_per_second = (position_currentframe - position_lastframe) / 0.0166667</i>.
    ///     </para>
    ///     <para>
    ///         Users of the Studio API should call <see cref="FmodStudioSystem.SetListenerAttributes" /> instead of this function.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Get3DListenerAttributes" />
    /// <seealso cref="Settings3D" />
    public unsafe void Set3DListenerAttributes(int listener, Fmod.Vector? pos, Fmod.Vector? vel, Fmod.Vector? forward,
        Fmod.Vector? up)
    {
        ThrowIfDisposed();
        var nativePos = pos ?? default;
        var nativeVel = vel ?? default;
        var nativeFwd = forward ?? default;
        var nativeUp = up ?? default;

        var result = _handle.Set3DListenerAttributes(
            listener,
            pos.HasValue ? &nativePos : null,
            vel.HasValue ? &nativeVel : null,
            forward.HasValue ? &nativeFwd : null,
            up.HasValue ? &nativeUp : null
        );
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the position, velocity and orientation of the specified 3D sound listener.
    /// </summary>
    /// <param name="listener">
    ///     Index of listener to get 3D attributes for. Listeners are indexed from 0, to <see cref="Fmod.MaxListeners" /> - 1, in a
    ///     multi-listener environment. Range: [0, <see cref="Fmod.MaxListeners" />)
    /// </param>
    /// <returns>
    ///     A tuple containing the listener position, velocity, forward vector, and up vector.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Users of the Studio API should call <see cref="FmodStudioSystem.GetListenerAttributes" /> instead of this function.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Set3DListenerAttributes" />
    public unsafe (Fmod.Vector Pos, Fmod.Vector Vel, Fmod.Vector Forward, Fmod.Vector Up)
        Get3DListenerAttributes(int listener)
    {
        ThrowIfDisposed();
        Fmod.Vector pos;
        Fmod.Vector vel;
        Fmod.Vector forward;
        Fmod.Vector up;
        var result = _handle.Get3DListenerAttributes(listener, &pos, &vel, &forward, &up);
        FmodException.ThrowIfFailed(result);
        return (pos, vel, forward, up);
    }

    /// <summary>
    ///     Sets parameters for the global reverb environment.
    /// </summary>
    /// <param name="instance">
    ///     Index of the particular reverb instance to target. Range: [0, 4].
    /// </param>
    /// <param name="prop">
    ///     Reverb environment description. Passing 0 or NULL to this function will delete the reverb. (
    ///     <see cref="Fmod.ReverbProperties" />)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         To assist in defining reverb properties there are several presets available; see the
    ///         <c>Fmod.ReverbPreset*</c> constants (e.g. <c>Fmod.ReverbPresetGeneric</c>).
    ///     </para>
    ///     <para>
    ///         When using each instance for the first time, FMOD will create an SFX reverb <see cref="FmodDsp" /> that takes up
    ///         several hundred kilobytes of memory and some CPU.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetReverbProperties" />
    public unsafe void SetReverbProperties(int instance, ref Fmod.ReverbProperties prop)
    {
        ThrowIfDisposed();
        fixed (Fmod.ReverbProperties* pProp = &prop)
        {
            var result = _handle.SetReverbProperties(instance, pProp);
            FmodException.ThrowIfFailed(result);
        }
    }

    /// <summary>
    ///     Retrieves the current reverb environment for the specified reverb instance.
    /// </summary>
    /// <param name="instance">
    ///     Index of the particular reverb instance to target.
    /// </param>
    /// <returns>
    ///     Ambient reverb properties structure (<see cref="Fmod.ReverbProperties" />).
    /// </returns>
    /// <seealso cref="SetReverbProperties" />
    public unsafe Fmod.ReverbProperties GetReverbProperties(int instance)
    {
        ThrowIfDisposed();
        Fmod.ReverbProperties prop;
        var result = _handle.GetReverbProperties(instance, &prop);
        FmodException.ThrowIfFailed(result);
        return prop;
    }

    /// <summary>
    ///     Connect the output of the specified ChannelGroup to an audio port on the output driver.
    /// </summary>
    /// <param name="portType">
    ///     Port type (output mode specific). (<see cref="Fmod.PortType" />)
    /// </param>
    /// <param name="portIndex">
    ///     Index to specify which instance of the specified <c>portType</c> to use (output mode specific) (
    ///     <see cref="Fmod.PortIndex" />)
    /// </param>
    /// <param name="channelGroup">
    ///     Group to attach the port to. (<see cref="FmodChannelGroup" />)
    /// </param>
    /// <param name="passThrough">
    ///     Specifies whether to pass audio through to the master mix as well. Default is false.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Ports are additional outputs supported by some <see cref="Fmod.OutputType" /> plug-ins and can include things
    ///         like controller headsets or dedicated background music streams. See the Port Support section (where applicable)
    ///         of each platform's getting started guide found in the platform details chapter.
    ///     </para>
    /// </remarks>
    /// <seealso cref="DetachChannelGroupFromPort" />
    public void AttachChannelGroupToPort(Fmod.PortType portType, Fmod.PortIndex portIndex,
        FmodChannelGroup channelGroup, bool passThrough = false)
    {
        ThrowIfDisposed();
        var result = _handle.AttachChannelGroupToPort(portType, portIndex, channelGroup.Native, passThrough);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Disconnect the output of the specified ChannelGroup from an audio port on the output driver.
    /// </summary>
    /// <param name="channelGroup">
    ///     Group to detach the port from. (<see cref="FmodChannelGroup" />)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Removing a <see cref="FmodChannelGroup" /> from a port will reroute the audio back to the main mix.
    ///     </para>
    /// </remarks>
    /// <seealso cref="AttachChannelGroupToPort" />
    public void DetachChannelGroupFromPort(FmodChannelGroup channelGroup)
    {
        ThrowIfDisposed();
        var result = _handle.DetachChannelGroupFromPort(channelGroup);
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Recording

    /// <summary>
    ///     Retrieves the number of output drivers available for the selected output type.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         If <see cref="Output" /> has not been called, this function will return the number of drivers available for the
    ///         default output type.
    ///     </para>
    ///     <para>
    ///         A possible use for this function is to iterate through available sound devices for the current output type, and
    ///         use <see cref="GetDriverInfo" /> to get the device's name and other attributes.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Driver" />
    public unsafe (int NumDrivers, int NumConnected) GetRecordNumDrivers()
    {
        ThrowIfDisposed();
        int numDrivers;
        int numConnected;
        var result = _handle.GetRecordNumDrivers(&numDrivers, &numConnected);
        FmodException.ThrowIfFailed(result);
        return (numDrivers, numConnected);
    }

    /// <summary>
    ///     Retrieves identification information about an audio device specified by its index, and specific to the output mode.
    /// </summary>
    /// <param name="id">
    ///     Index of the recording device. Range: [0, <see cref="GetRecordNumDrivers" />)
    /// </param>
    /// <returns>
    ///     A tuple containing the recording device name, GUID, system rate, speaker mode, channels count, and driver state.
    /// </returns>
    /// <remarks>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>Units: Bytes</description>
    ///         </item>
    ///     </list>
    /// </remarks>
    /// <seealso cref="Output" />
    public unsafe (string Name, Fmod.Guid Guid, int SystemRate, Fmod.SpeakerMode SpeakerMode, int SpeakerModeChannels,
        Fmod.DriverState State) GetRecordDriverInfo(int id)
    {
        ThrowIfDisposed();
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(256);
        try
        {
            Fmod.Guid guid;
            int systemRate;
            Fmod.SpeakerMode speakerMode;
            int speakerModeChannels;
            Fmod.DriverState state;
            Fmod.Result result;

            fixed (sbyte* pName = buffer)
            {
                result = _handle.GetRecordDriverInfo(id, pName, buffer.Length, &guid, &systemRate, &speakerMode,
                    &speakerModeChannels, &state);
            }

            FmodException.ThrowIfFailed(result);

            fixed (sbyte* pName = buffer)
            {
                var len = 0;
                while (len < buffer.Length && pName[len] != 0) len++;
                var name = new string(pName, 0, len, Encoding.UTF8);
                return (name, guid, systemRate, speakerMode, speakerModeChannels, state);
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    /// <summary>
    ///     Retrieves the current recording position of the record buffer in PCM samples.
    /// </summary>
    /// <param name="id">
    ///     Index of the recording device. Range: [0, <see cref="GetRecordNumDrivers" />)
    /// </param>
    /// <returns>
    ///     Current recording position in sample frames.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Will return <see cref="Fmod.Result.ErrRecordDisconnected" /> if the driver is unplugged.
    ///     </para>
    ///     <para>
    ///         The position will return to 0 when <see cref="RecordStop" /> is called or when a non-looping recording reaches
    ///         the end.
    ///     </para>
    ///     <para>
    ///         <i>PS4 specific note:</i> Record devices are virtual so 'position' will continue to update if the device is
    ///         unplugged (the OS is generating silence). This function will still report <see cref="Fmod.Result.ErrRecordDisconnected" /> for your
    ///         information though.
    ///     </para>
    /// </remarks>
    /// <seealso cref="RecordStart" />
    /// <seealso cref="RecordStop" />
    public unsafe uint GetRecordPosition(int id)
    {
        ThrowIfDisposed();
        uint pos;
        var result = _handle.GetRecordPosition(id, &pos);
        FmodException.ThrowIfFailed(result);
        return pos;
    }

    /// <summary>
    ///     Starts the recording engine recording to a pre-created Sound object.
    /// </summary>
    /// <param name="id">
    ///     Index of the recording device. Range: [0, <see cref="GetRecordNumDrivers" />)
    /// </param>
    /// <param name="sound">
    ///     User created sound for the user to record to. (<see cref="FmodSound" />)
    /// </param>
    /// <param name="loop">
    ///     Flag to tell the recording engine whether to continue recording to the provided sound from the start again, after
    ///     it has reached the end. If this is set to true the data will be continually be overwritten once every loop. Units:
    ///     Boolean
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Will return <see cref="Fmod.Result.ErrRecordDisconnected" /> if the driver is unplugged.
    ///     </para>
    ///     <para>
    ///         Sound must be created as <see cref="Fmod.Mode.CreateSample" />. Raw PCM data can be accessed with
    ///         <see cref="FmodSound.Lock" />, <see cref="FmodSound.Unlock" /> and <see cref="GetRecordPosition" />.
    ///     </para>
    ///     <para>
    ///         Recording from the same driver a second time will stop the first recording.
    ///     </para>
    ///     <para>
    ///         For lowest latency set the <see cref="FmodSound" /> sample rate to the rate returned by <see cref="GetRecordDriverInfo" />,
    ///         otherwise a resampler will be allocated to handle the difference in frequencies, which adds latency.
    ///     </para>
    /// </remarks>
    /// <seealso cref="RecordStop" />
    public void RecordStart(int id, FmodSound sound, bool loop)
    {
        ThrowIfDisposed();
        var result = _handle.RecordStart(id, sound, loop);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Stops the recording engine from recording to a pre-created Sound object.
    /// </summary>
    /// <param name="id">
    ///     Index of the recording device. Range: [0, <see cref="GetRecordNumDrivers" />)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Returns no error if unplugged or already stopped.
    ///     </para>
    /// </remarks>
    /// <seealso cref="RecordStart" />
    public void RecordStop(int id)
    {
        ThrowIfDisposed();
        var result = _handle.RecordStop(id);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the state of the FMOD recording API, ie if it is currently recording or not.
    /// </summary>
    /// <param name="id">
    ///     Index of the recording device. Range: [0, <see cref="GetRecordNumDrivers" />).
    /// </param>
    /// <returns>
    ///     True if recording is active, false otherwise.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Recording can be started with <see cref="RecordStart" /> and stopped with <see cref="RecordStop" />.
    ///     </para>
    ///     <para>
    ///         Will return <see cref="Fmod.Result.ErrRecordDisconnected" /> if the driver is unplugged.
    ///     </para>
    ///     <para>
    ///         <i>PS4 specific note:</i> Record devices are virtual so 'recording' will continue to report true if the device
    ///         is unplugged (the OS is generating silence). This function will still report <see cref="Fmod.Result.ErrRecordDisconnected" /> for
    ///         your information though.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetRecordPosition" />
    public unsafe bool IsRecording(int id)
    {
        ThrowIfDisposed();
        bool recording;
        var result = _handle.IsRecording(id, &recording);
        FmodException.ThrowIfFailed(result);
        return recording;
    }

    #endregion

    #region Geometry management

    /// <summary>
    ///     Sets the maximum world size for the geometry engine for performance / precision reasons.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         FMOD uses an efficient spatial partitioning system to store polygons for ray casting purposes.
    ///     </para>
    ///     <para>
    ///         The maximum size of the world should (<c>maxworldsize</c>) be set to allow processing within a known range.
    ///     </para>
    ///     <para>
    ///         Outside of this range, objects and polygons will not be processed as efficiently.
    ///     </para>
    ///     <para>
    ///         Excessive world size settings can also cause loss of precision and efficiency.
    ///     </para>
    ///     <para>
    ///         Setting <c>maxworldsize</c> should be done first before creating any geometry. It can be done any time
    ///         afterwards but may be slow in this case.
    ///     </para>
    /// </remarks>
    /// <seealso cref="CreateGeometry" />
    /// <seealso cref="GeometryMaxWorldSize" />
    /// <seealso cref="Settings3D" />
    public float GeometryMaxWorldSize
    {
        get => GetGeometrySettings();
        set => SetGeometrySettings(value);
    }

    private void SetGeometrySettings(float maxWorldSize)
    {
        ThrowIfDisposed();
        var result = _handle.SetGeometrySettings(maxWorldSize);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe float GetGeometrySettings()
    {
        ThrowIfDisposed();
        float size;
        var result = _handle.GetGeometrySettings(&size);
        FmodException.ThrowIfFailed(result);
        return size;
    }

    /// <summary>
    ///     Geometry creation function. This function will create a base geometry object which can then have polygons added to
    ///     it.
    /// </summary>
    /// <param name="maxPolygons">
    ///     Maximum number of polygons within this object.
    /// </param>
    /// <param name="maxVertices">
    ///     Maximum number of vertices within this object.
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodGeometry" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Polygons can be added to a geometry object using <see cref="FmodGeometry.AddPolygon" />. For best efficiency, avoid overlapping
    ///         of polygons and long thin polygons.
    ///     </para>
    ///     <para>
    ///         A geometry object stores its polygons in a group to allow optimization for line testing, insertion and updating
    ///         of geometry in real-time.
    ///     </para>
    ///     <para>
    ///         Geometry objects also allow for efficient rotation, scaling and translation of groups of polygons.
    ///     </para>
    ///     <para>
    ///         It is important to set the value of maxworldsize to an appropriate value using
    ///         <see cref="GeometryMaxWorldSize" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GeometryMaxWorldSize" />
    /// <seealso cref="LoadGeometry" />
    public unsafe FmodGeometry CreateGeometry(int maxPolygons, int maxVertices)
    {
        ThrowIfDisposed();
        Fmod.Geometry geomHandle = default;
        var result = _handle.CreateGeometry(maxPolygons, maxVertices, &geomHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodGeometry(geomHandle);
    }

    /// <summary>
    ///     Creates a geometry object from a block of memory which contains pre-saved geometry data. This function avoids the
    ///     need to manually create and add geometry for faster start time.
    /// </summary>
    /// <param name="data">
    ///     Pre-saved geometry data from <see cref="FmodGeometry.Save" />.
    /// </param>
    /// <param name="dataSize">
    ///     Size of <c>data</c>.
    /// </param>
    /// <returns>
    ///     Newly created <see cref="FmodGeometry" /> object.
    /// </returns>
    /// <remarks>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>Units: Bytes</description>
    ///         </item>
    ///     </list>
    /// </remarks>
    /// <seealso cref="CreateGeometry" />
    public unsafe FmodGeometry LoadGeometry(IntPtr data, int dataSize)
    {
        ThrowIfDisposed();
        Fmod.Geometry geomHandle;
        var result = _handle.LoadGeometry(data.ToPointer(), dataSize, &geomHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodGeometry(geomHandle);
    }

    /// <summary>
    ///     Calculates geometry occlusion between a listener and a sound source.
    /// </summary>
    /// <param name="listener">
    ///     The listener position. (<see cref="Fmod.Vector" />)
    /// </param>
    /// <param name="source">
    ///     The source position. (<see cref="Fmod.Vector" />)
    /// </param>
    /// <returns>
    ///     A tuple containing direct occlusion factor and reverb occlusion factor.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         If single sided polygons have been created, it is important to get the source and listener positions around the
    ///         right way,
    ///     </para>
    ///     <para>
    ///         as the occlusion from point A to point B may not be the same as the occlusion from point B to point A.
    ///     </para>
    /// </remarks>
    /// <seealso cref="CreateGeometry" />
    public unsafe (float Direct, float Reverb) GetGeometryOcclusion(ref Fmod.Vector listener, ref Fmod.Vector source)
    {
        ThrowIfDisposed();
        float direct;
        float reverb;
        fixed (Fmod.Vector* pListener = &listener)
        fixed (Fmod.Vector* pSource = &source)
        {
            var result = _handle.GetGeometryOcclusion(pListener, pSource, &direct, &reverb);
            FmodException.ThrowIfFailed(result);
        }

        return (direct, reverb);
    }

    #endregion

    #region General

    /// <summary>
    ///     Sets a user value associated with a System object.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function allows arbitrary user data to be attached to this object, which wll be passed through the
    ///         <c>userdata</c> parameter in any <see cref="Fmod.SystemCallbackType" />s. See the User Data section of the
    ///         glossary for an example of how to get and set user data.
    ///     </para>
    /// </remarks>
    /// <seealso cref="UserData" />
    /// <seealso cref="SetCallback" />
    public IntPtr UserData
    {
        get => GetUserData();
        set => SetUserData(value);
    }

    private unsafe void SetUserData(IntPtr userData)
    {
        ThrowIfDisposed();
        var result = _handle.SetUserData((void*)userData);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe IntPtr GetUserData()
    {
        ThrowIfDisposed();
        void* data;
        var result = _handle.GetUserData(&data);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)data;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe Fmod.Result NativeSystemCallback(Fmod.System systemHandle, Fmod.SystemCallbackType type,
        void* commandData1, void* commandData2, void* userData)
    {
        try
        {
            if (_systemRegistry.TryGetValue((IntPtr)systemHandle.Handle, out var system))
            {
                system.DispatchSystemCallback(type, (IntPtr)commandData1);
                if (system._managedSystemCallback != null)
                    return system._managedSystemCallback(system, type, (IntPtr)commandData1, (IntPtr)commandData2,
                        (IntPtr)userData);
            }

            return Fmod.Result.Ok;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    private void DispatchSystemCallback(Fmod.SystemCallbackType type, IntPtr commandData1)
    {
        switch (type)
        {
            case Fmod.SystemCallbackType.DeviceListChanged:
                _deviceListChanged?.Invoke(this);
                break;
            case Fmod.SystemCallbackType.DeviceLost:
                _deviceLost?.Invoke(this);
                break;
            case Fmod.SystemCallbackType.MemoryAllocationFailed:
                _memoryAllocationFailed?.Invoke(this);
                break;
            case Fmod.SystemCallbackType.ThreadCreated:
                _threadCreated?.Invoke(this);
                break;
            case Fmod.SystemCallbackType.Error:
                if (_errorOccurred != null && commandData1 != IntPtr.Zero)
                    unsafe
                    {
                        var pInfo = (Fmod.ErrorCallbackInfo*)commandData1;
                        var info = new FmodErrorCallbackInfo(
                            pInfo->Result,
                            pInfo->InstanceType,
                            (IntPtr)pInfo->Instance,
                            pInfo->FunctionName != null
                                ? Marshal.PtrToStringUTF8((IntPtr)pInfo->FunctionName) ?? string.Empty
                                : string.Empty,
                            pInfo->FunctionParams != null
                                ? Marshal.PtrToStringUTF8((IntPtr)pInfo->FunctionParams) ?? string.Empty
                                : string.Empty
                        );
                        _errorOccurred.Invoke(this, info);
                    }

                break;
        }
    }


    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe Fmod.Result NativeDebugCallback(Fmod.DebugFlags flags, sbyte* file, int line, sbyte* func,
        sbyte* message)
    {
        try
        {
            if (_activeDebugCallback != null)
            {
                var fileStr = file != null ? Marshal.PtrToStringUTF8((IntPtr)file) ?? string.Empty : string.Empty;
                var funcStr = func != null ? Marshal.PtrToStringUTF8((IntPtr)func) ?? string.Empty : string.Empty;
                var msgStr = message != null ? Marshal.PtrToStringUTF8((IntPtr)message) ?? string.Empty : string.Empty;
                return _activeDebugCallback(flags, fileStr, line, funcStr, msgStr);
            }

            return Fmod.Result.Ok;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    private static unsafe void DebugInitialize(Fmod.DebugFlags flags, Fmod.DebugMode mode,
        delegate* unmanaged[Cdecl]<Fmod.DebugFlags, sbyte*, int, sbyte*, sbyte*, Fmod.Result> callback,
        string? filename = null)
    {
        if (filename != null)
        {
            using var nativeFilename = new FmodString(filename);
            fixed (sbyte* pFilename = nativeFilename.Span)
            {
                var result = Fmod.DebugInitialize(flags, mode, callback, pFilename);
                FmodException.ThrowIfFailed(result);
            }
        }
        else
        {
            var result = Fmod.DebugInitialize(flags, mode, callback, null);
            FmodException.ThrowIfFailed(result);
        }
    }

    /// <summary>
    ///     Mutual exclusion function to lock the DSP engine (which runs asynchronously in another thread), so that it will not
    ///     execute.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         If the DSP engine is already executing, this function is blocked until it has completed.
    ///     </para>
    ///     <para>
    ///         The function may be used to synchronize DSP graph operations carried out by your code. For example, you could
    ///         use this to construct a DSP sub-graph without the DSP engine executing in the background while the sub-graph is
    ///         still under construction.
    ///     </para>
    ///     <para>
    ///         Once you no longer need the DSP engine to be locked, it can be unlocked with <see cref="UnlockDsp" />.
    ///     </para>
    ///     <para>
    ///         Note that if the DSP engine is locked for a significant amount of time, it may result in audible skipping or
    ///         stuttering.
    ///     </para>
    /// </remarks>
    public void LockDsp()
    {
        ThrowIfDisposed();
        var result = _handle.LockDsp();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Mutual exclusion function to unlock the DSP engine (which runs asynchronously in another thread) and let it
    ///     continue executing.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The DSP engine must be locked with <see cref="LockDsp" /> before this function is called.
    ///     </para>
    /// </remarks>
    public void UnlockDsp()
    {
        ThrowIfDisposed();
        var result = _handle.UnlockDsp();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Sets the callback for System level notifications.
    /// </summary>
    /// <param name="callback">
    ///     Callback to invoke when system notification happens. (<see cref="SystemCallback" />)
    /// </param>
    /// <param name="callbackType">
    ///     Types of system events to listen for. (<see cref="Fmod.SystemCallbackType" />)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         System callbacks can be called by a variety of FMOD threads, so make sure any code executed inside the callback
    ///         is thread safe.
    ///     </para>
    /// </remarks>
    public void SetCallback(SystemCallback? callback,
        Fmod.SystemCallbackType callbackType = Fmod.SystemCallbackType.All)
    {
        ThrowIfDisposed();
        _managedSystemCallback = callback;
        unsafe
        {
            if (callback == null)
            {
                CheckAndUnregisterNativeCallback();
            }
            else
            {
                if (_handle.Handle != null) _systemRegistry[(IntPtr)_handle.Handle] = this;
                var result = _handle.SetCallback(&NativeSystemCallback, callbackType);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Specifies a method for FMOD to allocate and free memory, either through user supplied callbacks or through a user
    ///     supplied memory buffer with a fixed size.
    /// </summary>
    /// <param name="poolMem">
    ///     Block of memory of size <c>poollen</c> bytes for FMOD to manage, mutually exclusive with <c>useralloc</c> /
    ///     <c>userrealloc</c> / <c>userfree</c>.
    /// </param>
    /// <param name="poolLen">
    ///     Size of <c>poolmem</c>, must be a multiple of 512. Units: Bytes
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This function must be called before any FMOD <see cref="FmodSystem" /> object is created.
    ///     </para>
    ///     <para>
    ///         Valid usage of this function requires either <c>poolmem</c> and <c>poollen</c> or <c>useralloc</c>,
    ///         <c>userrealloc</c> and <c>userfree</c> being set.
    ///     </para>
    ///     <para>
    ///         If 'useralloc' and 'userfree' are provided without 'userrealloc' the reallocation is implemented via an
    ///         allocation of the new size, copy from old address to new, then a free of the old address.
    ///     </para>
    ///     <para>
    ///         To find out the required fixed size call <see cref="MemoryInitialize" /> with an overly large pool size (or no
    ///         pool) and find out the maximum RAM usage at any one time with <see cref="MemoryGetStats" />.
    ///     </para>
    ///     <para>
    ///         Callback implementations must be thread safe.
    ///     </para>
    ///     <para>
    ///         If you specify a fixed size pool that is too small, FMOD will return <see cref="Fmod.Result.ErrMemory" /> when the limit of the
    ///         fixed size pool is exceeded. At this point, it's possible that FMOD may become unstable. To maintain stability,
    ///         do not allow FMOD to run out of memory.
    ///     </para>
    /// </remarks>
    public static unsafe void MemoryInitialize(IntPtr poolMem, int poolLen)
    {
        var result = Fmod.MemoryInitialize(
            poolMem.ToPointer(),
            poolLen,
            null,
            null,
            null,
            Fmod.MemoryType.All
        );
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Returns information on the memory usage of FMOD.
    /// </summary>
    /// <returns>
    ///     A tuple containing current allocated memory and maximum allocated memory in bytes.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This information is byte accurate and counts all allocs and frees internally. This is useful for determining a
    ///         fixed memory size to make FMOD work within for fixed memory machines such as consoles.
    ///     </para>
    ///     <para>
    ///         Note that if using <see cref="MemoryInitialize" />, the memory usage will be slightly higher than without it,
    ///         as FMOD has to have a small amount of memory overhead to manage the available memory.
    ///     </para>
    /// </remarks>
    public static unsafe (int CurrentAlloced, int MaxAlloced) MemoryGetStats()
    {
        int cur;
        int max;
        var result = Fmod.MemoryGetStats(&cur, &max, 0); // 0 (false) for blocking parameter
        FmodException.ThrowIfFailed(result);
        return (cur, max);
    }

    /// <summary>
    ///     Specify the level and delivery method of log messages when using the logging version of FMOD.
    /// </summary>
    /// <param name="flags">
    ///     Debug level, type and display control flags. More than one mode can be set at once by combining them with the OR
    ///     operator. (<see cref="Fmod.DebugFlags" />)
    /// </param>
    /// <param name="mode">
    ///     Destination for log messages. (<see cref="Fmod.DebugMode" />)
    /// </param>
    /// <param name="filename">
    ///     Filename to use when mode is set to file, only required when using that mode. (UTF-8 string)
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This function will return <see cref="Fmod.Result.ErrUnsupported" /> when using the non-logging (release)
    ///         versions of FMOD.
    ///     </para>
    ///     <para>
    ///         The logging version of FMOD can be recognized by the 'L' suffix in the library name, fmodL.dll or libfmodL.so
    ///         for instance.
    ///     </para>
    ///     <para>
    ///         Note that:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description><see cref="Fmod.DebugFlags.LevelLog" /> produces informational, warning and error messages.</description>
    ///         </item>
    ///         <item>
    ///             <description><see cref="Fmod.DebugFlags.LevelWarning" /> produces warnings and error messages.</description>
    ///         </item>
    ///         <item>
    ///             <description><see cref="Fmod.DebugFlags.LevelError" /> produces error messages only.</description>
    ///         </item>
    ///     </list>
    /// </remarks>
    public static void DebugInitialize(Fmod.DebugFlags flags, Fmod.DebugMode mode = Fmod.DebugMode.Tty,
        string? filename = null)
    {
        _activeDebugCallback = null;
        unsafe
        {
            DebugInitialize(flags, mode,
                (delegate* unmanaged[Cdecl]<Fmod.DebugFlags, sbyte*, int, sbyte*, sbyte*, Fmod.Result>)null, filename);
        }
    }

    /// <summary>
    ///     Specify the level and delivery method of log messages when using the logging version of FMOD with a managed callback.
    /// </summary>
    /// <param name="flags">Debug level, type and display control flags.</param>
    /// <param name="mode">Destination for log messages.</param>
    /// <param name="callback">Managed log callback receiving formatted strings instead of raw pointers. (<see cref="DebugLogCallback" />)</param>
    /// <param name="filename">Filename to use when mode is set to file.</param>
    /// <remarks>
    ///     <para>
    ///         This function will return <see cref="Fmod.Result.ErrUnsupported" /> when using the non-logging (release)
    ///         versions of FMOD.
    ///     </para>
    ///     <para>
    ///         The logging version of FMOD can be recognized by the 'L' suffix in the library name, fmodL.dll or libfmodL.so
    ///         for instance.
    ///     </para>
    ///     <para>
    ///         Note that:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description><see cref="Fmod.DebugFlags.LevelLog" /> produces informational, warning and error messages.</description>
    ///         </item>
    ///         <item>
    ///             <description><see cref="Fmod.DebugFlags.LevelWarning" /> produces warnings and error messages.</description>
    ///         </item>
    ///         <item>
    ///             <description><see cref="Fmod.DebugFlags.LevelError" /> produces error messages only.</description>
    ///         </item>
    ///     </list>
    /// </remarks>
    public static void DebugInitialize(Fmod.DebugFlags flags, Fmod.DebugMode mode, DebugLogCallback? callback,
        string? filename = null)
    {
        _activeDebugCallback = callback;
        unsafe
        {
            if (callback != null)
                DebugInitialize(flags, mode, &NativeDebugCallback, filename);
            else
                DebugInitialize(flags, mode,
                    (delegate* unmanaged[Cdecl]<Fmod.DebugFlags, sbyte*, int, sbyte*, sbyte*, Fmod.Result>)null,
                    filename);
        }
    }

    #endregion
}

internal class GenericChannelControl(Fmod.ChannelControl handle) : FmodChannelControl(handle);