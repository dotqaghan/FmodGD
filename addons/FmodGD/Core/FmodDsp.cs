using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     Callback for DSP notifications.
/// </summary>
/// <param name="dsp">
///     DSP unit handle. (<see cref="FmodDsp" />)
/// </param>
/// <param name="type">
///     Type of callback. (<see cref="Fmod.DspCallbackType" />)
/// </param>
/// <param name="data">
///     Callback data; see <see cref="Fmod.DspCallbackType" /> for details.
/// </param>
/// <returns>
///     <see cref="Fmod.Result.Ok" /> on success, or an error result code.
/// </returns>
public delegate Fmod.Result DspCallback(
    FmodDsp dsp,
    Fmod.DspCallbackType type,
    IntPtr data);

/// <summary>
///     A digital signal processor is one node within a graph that transforms input audio signals into an output stream.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.Dsp" />.
/// </remarks>
public class FmodDsp : FmodResource
{
    private static readonly ConcurrentDictionary<IntPtr, FmodDsp> DspRegistry = new();

    private Fmod.Dsp _handle;

    private DspCallback? _managedCallback;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.Dsp" /> handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD DSP struct handle.
    /// </param>
    /// <param name="owner">
    ///     If true, this instance will release the native handle when disposed.
    /// </param>
    public FmodDsp(Fmod.Dsp handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.Dsp" /> struct.
    /// </summary>
    public Fmod.Dsp Native => _handle;

    public static implicit operator Fmod.Dsp(FmodDsp? dsp)
    {
        dsp?.ThrowIfDisposed();
        return dsp?._handle ?? default;
    }

    private Action<FmodDsp, IntPtr>? _dataParameterRelease;

    /// <summary>
    ///     Raised when a DSP's data parameter can be released.
    /// </summary>
    public event Action<FmodDsp, IntPtr>? DataParameterRelease
    {
        add
        {
            _dataParameterRelease += value;
            EnsureNativeCallback();
        }
        remove
        {
            _dataParameterRelease -= value;
            CheckAndUnregisterNativeCallback();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (IsDisposed) return;

        unsafe
        {
            if (_handle.Handle != null)
            {
                DspRegistry.TryRemove((IntPtr)_handle.Handle, out _);
                _ = _handle.SetCallback(null);
            }
        }

        base.Dispose(disposing);
    }

    /// <summary>
    ///     Releases a DSP unit, freeing the memory used by that object.
    /// </summary>
    protected override unsafe void ReleaseNative()
    {
        if (_handle.Handle == null) return;

        var result = _handle.Release();
        FmodException.ThrowIfFailed(result);
        _handle = default;
    }

    #region Connections

    /// <summary>
    ///     Retrieves the number of DSP units in the input list.
    /// </summary>
    /// <seealso cref="GetInput" />
    /// <seealso cref="AddInput" />
    public int NumInputs => GetNumInputs();

    /// <summary>
    ///     Retrieves the number of DSP units in the output list.
    /// </summary>
    /// <seealso cref="GetOutput" />
    public int NumOutputs => GetNumOutputs();

    private int GetNumInputs()
    {
        ThrowIfDisposed();
        int inputs;
        unsafe
        {
            var result = _handle.GetNumInputs(&inputs);
            FmodException.ThrowIfFailed(result);
        }

        return inputs;
    }

    private int GetNumOutputs()
    {
        ThrowIfDisposed();
        int outputs;
        unsafe
        {
            var result = _handle.GetNumOutputs(&outputs);
            FmodException.ThrowIfFailed(result);
        }

        return outputs;
    }

    /// <summary>
    ///     Adds a DSP unit as an input to this object.
    /// </summary>
    /// <param name="input">
    ///     DSP unit to be added.
    /// </param>
    /// <param name="type">
    ///     Type of connection between the two units.
    /// </param>
    /// <returns>
    ///     Connection between the two units.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         When a DSP unit is added as an input, the output of that unit is routed into the input of this unit.
    ///     </para>
    ///     <para>
    ///         A DSP unit can have multiple inputs and multiple outputs.
    ///     </para>
    /// </remarks>
    /// <seealso cref="DisconnectFrom" />
    /// <seealso cref="GetInput" />
    /// <seealso cref="NumInputs" />
    public FmodDspConnection AddInput(FmodDsp input, Fmod.DspConnectionType type = Fmod.DspConnectionType.Standard)
    {
        ThrowIfDisposed();
        Fmod.DspConnection conn;
        unsafe
        {
            var result = _handle.AddInput(input.Native, &conn, type);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodDspConnection(conn);
    }

    /// <summary>
    ///     Adds a preallocated DSP unit as an input to this object.
    /// </summary>
    /// <param name="input">
    ///     DSP unit to be added.
    /// </param>
    /// <returns>
    ///     Connection between the two units.
    /// </returns>
    /// <remarks>
    ///     This function is used for network DSP connections or preallocated memory scenarios.
    /// </remarks>
    /// <seealso cref="AddInput" />
    public FmodDspConnection AddInputPreallocated(FmodDsp input) => AddInputPreAllocated(input);

    /// <inheritdoc cref="AddInputPreallocated" />
    public FmodDspConnection AddInputPreAllocated(FmodDsp input)
    {
        ThrowIfDisposed();
        Fmod.DspConnection nativeConn = default;
        unsafe
        {
            var result = _handle.AddInputPreallocated(input, &nativeConn);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodDspConnection(nativeConn);
    }

    /// <summary>
    ///     Retrieves the DSP unit at the specified index in the input list.
    /// </summary>
    /// <param name="index">
    ///     Offset into the input list.
    /// </param>
    /// <returns>
    ///     A tuple containing the input <see cref="FmodDsp" /> and the <see cref="FmodDspConnection" /> between them.
    /// </returns>
    /// <seealso cref="NumInputs" />
    /// <seealso cref="AddInput" />
    public (FmodDsp InputDsp, FmodDspConnection Connection) GetInput(int index)
    {
        ThrowIfDisposed();
        Fmod.Dsp inputDsp;
        Fmod.DspConnection conn;
        unsafe
        {
            var result = _handle.GetInput(index, &inputDsp, &conn);
            FmodException.ThrowIfFailed(result);
        }

        return (new FmodDsp(inputDsp, false), new FmodDspConnection(conn));
    }

    /// <summary>
    ///     Retrieves the DSP unit at the specified index in the output list.
    /// </summary>
    /// <param name="index">
    ///     Offset into the output list.
    /// </param>
    /// <returns>
    ///     A tuple containing the output <see cref="FmodDsp" /> and the <see cref="FmodDspConnection" /> between them.
    /// </returns>
    /// <seealso cref="NumOutputs" />
    /// <seealso cref="AddInput" />
    public (FmodDsp OutputDsp, FmodDspConnection Connection) GetOutput(int index)
    {
        ThrowIfDisposed();
        Fmod.Dsp outputDsp;
        Fmod.DspConnection conn;
        unsafe
        {
            var result = _handle.GetOutput(index, &outputDsp, &conn);
            FmodException.ThrowIfFailed(result);
        }

        return (new FmodDsp(outputDsp, false), new FmodDspConnection(conn));
    }

    /// <summary>
    ///     Disconnects all inputs and/or outputs.
    /// </summary>
    /// <param name="inputs">
    ///     true = disconnect all inputs. false = leave inputs alone.
    /// </param>
    /// <param name="outputs">
    ///     true = disconnect all outputs. false = leave outputs alone.
    /// </param>
    /// <remarks>
    ///     This is useful if you want to remove a DSP unit from the DSP graph without having to disconnect them
    ///     individually.
    /// </remarks>
    /// <seealso cref="DisconnectFrom" />
    /// <seealso cref="AddInput" />
    public void DisconnectAll(bool inputs, bool outputs)
    {
        ThrowIfDisposed();
        var result = _handle.DisconnectAll(inputs, outputs);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Disconnect the specified input DSP.
    /// </summary>
    /// <param name="target">
    ///     DSP unit to disconnect from.
    /// </param>
    /// <param name="connection">
    ///     Connection between the two units.
    /// </param>
    /// <remarks>
    ///     If <paramref name="target" /> is null, all connections between this unit and all its inputs will be disconnected.
    /// </remarks>
    /// <seealso cref="DisconnectAll" />
    /// <seealso cref="AddInput" />
    public void DisconnectFrom(FmodDsp target, FmodDspConnection connection)
    {
        ThrowIfDisposed();
        var result = _handle.DisconnectFrom(target, connection);
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Parameters

    /// <summary>
    ///     Retrieves the number of parameters exposed by this unit.
    /// </summary>
    /// <seealso cref="GetParameterInfo" />
    public int NumParameters => GetNumParameters();

    private unsafe int GetNumParameters()
    {
        ThrowIfDisposed();
        int count;
        var result = _handle.GetNumParameters(&count);
        FmodException.ThrowIfFailed(result);
        return count;
    }

    /// <summary>
    ///     Retrieve the index of the first data parameter of a particular data type.
    /// </summary>
    /// <param name="dataType">
    ///     Data parameter type to find.
    /// </param>
    /// <returns>
    ///     Index of the first matching data parameter.
    /// </returns>
    /// <seealso cref="SetParameterData" />
    /// <seealso cref="GetParameterData" />
    public int GetDataParameterIndex(Fmod.DspParameterDataType dataType)
    {
        ThrowIfDisposed();
        int index;
        unsafe
        {
            var result = _handle.GetDataParameterIndex((int)dataType, &index);
            FmodException.ThrowIfFailed(result);
        }

        return index;
    }

    /// <summary>
    ///     Sets a boolean parameter by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <param name="value">
    ///     Boolean parameter value.
    /// </param>
    /// <seealso cref="GetParameterBool" />
    /// <seealso cref="GetParameterInfo" />
    public void SetParameterBool(int index, bool value)
    {
        ThrowIfDisposed();
        var result = _handle.SetParameterBool(index, value);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves a boolean parameter by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <returns>
    ///     Boolean parameter value.
    /// </returns>
    /// <seealso cref="SetParameterBool" />
    /// <seealso cref="GetParameterInfo" />
    public bool GetParameterBool(int index)
    {
        ThrowIfDisposed();
        bool value;
        unsafe
        {
            var result = _handle.GetParameterBool(index, &value, null, 0);
            FmodException.ThrowIfFailed(result);
        }

        return value;
    }

    /// <summary>
    ///     Sets a binary data parameter by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <param name="data">
    ///     Pointer to binary data.
    /// </param>
    /// <param name="length">
    ///     Length of data in bytes.
    /// </param>
    /// <seealso cref="GetParameterData" />
    /// <seealso cref="GetParameterInfo" />
    /// <seealso cref="GetDataParameterIndex" />
    public void SetParameterData(int index, IntPtr data, uint length)
    {
        ThrowIfDisposed();
        unsafe
        {
            var result = _handle.SetParameterData(index, (void*)data, length);
            FmodException.ThrowIfFailed(result);
        }
    }

    /// <summary>
    ///     Retrieves a binary data parameter by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <returns>
    ///     Byte array of the binary parameter data.
    /// </returns>
    /// <seealso cref="SetParameterData" />
    /// <seealso cref="GetParameterInfo" />
    /// <seealso cref="GetDataParameterIndex" />
    public byte[] GetParameterData(int index)
    {
        ThrowIfDisposed();
        unsafe
        {
            void* data;
            uint length;
            var result = _handle.GetParameterData(index, &data, &length, null, 0);
            FmodException.ThrowIfFailed(result);

            if (length == 0 || data == null) return [];

            var bytes = new byte[length];
            var span = new ReadOnlySpan<byte>(data, (int)length);
            span.CopyTo(bytes);
            return bytes;
        }
    }

    /// <summary>
    ///     Sets a floating point parameter by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <param name="value">
    ///     Floating point parameter value.
    /// </param>
    /// <seealso cref="GetParameterFloat" />
    /// <seealso cref="GetParameterInfo" />
    public void SetParameterFloat(int index, float value)
    {
        ThrowIfDisposed();
        var result = _handle.SetParameterFloat(index, value);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves a floating point parameter by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <returns>
    ///     Floating point parameter value.
    /// </returns>
    /// <seealso cref="SetParameterFloat" />
    /// <seealso cref="GetParameterInfo" />
    public float GetParameterFloat(int index)
    {
        ThrowIfDisposed();
        float value;
        unsafe
        {
            var result = _handle.GetParameterFloat(index, &value, null, 0);
            FmodException.ThrowIfFailed(result);
        }

        return value;
    }

    /// <summary>
    ///     Sets an integer parameter by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <param name="value">
    ///     Integer parameter value.
    /// </param>
    /// <seealso cref="GetParameterInt" />
    /// <seealso cref="GetParameterInfo" />
    public void SetParameterInt(int index, int value)
    {
        ThrowIfDisposed();
        var result = _handle.SetParameterInt(index, value);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves an integer parameter by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <returns>
    ///     Integer parameter value.
    /// </returns>
    /// <seealso cref="SetParameterInt" />
    /// <seealso cref="GetParameterInfo" />
    public int GetParameterInt(int index)
    {
        ThrowIfDisposed();
        int value;
        unsafe
        {
            var result = _handle.GetParameterInt(index, &value, null, 0);
            FmodException.ThrowIfFailed(result);
        }

        return value;
    }

    /// <summary>
    ///     Retrieve information about a specified parameter.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <returns>
    ///     Pointer to parameter description struct. (<see cref="Fmod.DspParameterDesc" />)
    /// </returns>
    /// <seealso cref="NumParameters" />
    public unsafe Fmod.DspParameterDesc* GetParameterInfo(int index)
    {
        ThrowIfDisposed();
        Fmod.DspParameterDesc* pDesc;
        var result = _handle.GetParameterInfo(index, &pDesc);
        FmodException.ThrowIfFailed(result);
        return pDesc;
    }

    #endregion

    #region Channel format

    /// <summary>
    ///     Gets or sets the PCM input format this DSP is to receive when processing.
    /// </summary>
    /// <remarks>
    ///     This is the modern FMOD 2.04+ API which omits <see cref="Fmod.ChannelMask" />.
    /// </remarks>
    /// <seealso cref="GetOutputChannelFormat(int, Fmod.SpeakerMode)" />
    public (int InChannels, Fmod.SpeakerMode InMode) InputChannelFormat
    {
        get => GetInputChannelFormat();
        set => SetInputChannelFormat(value.InChannels, value.InMode);
    }

    private void SetInputChannelFormat(int inChannels, Fmod.SpeakerMode inMode)
    {
        ThrowIfDisposed();
        var result = _handle.SetInputChannelFormat(inChannels, inMode);
        FmodException.ThrowIfFailed(result);
    }

    private (int InChannels, Fmod.SpeakerMode InMode) GetInputChannelFormat()
    {
        ThrowIfDisposed();
        int inChannels;
        Fmod.SpeakerMode inMode;
        unsafe
        {
            var result = _handle.GetInputChannelFormat(&inChannels, &inMode);
            FmodException.ThrowIfFailed(result);
        }

        return (inChannels, inMode);
    }

    /// <summary>
    ///     The PCM input format this DSP is to receive when processing.
    /// </summary>
    /// <remarks>
    ///     Setting the format forces the DSP unit to process at that format, mixing if necessary.
    /// </remarks>
    /// <seealso cref="GetOutputChannelFormat(Fmod.ChannelMask, int, Fmod.SpeakerMode)" />
    [Obsolete("ChannelMask has been removed from DSP channel format in FMOD 2.04+. Use InputChannelFormat instead.")]
    public (Fmod.ChannelMask ChannelMask, int NumChannels, Fmod.SpeakerMode SourceSpeakerMode) ChannelFormat
    {
        get => GetChannelFormat();
        set => SetChannelFormat(value.ChannelMask, value.NumChannels, value.SourceSpeakerMode);
    }

    private void SetChannelFormat(Fmod.ChannelMask channelMask, int numChannels, Fmod.SpeakerMode sourceSpeakerMode)
    {
        ThrowIfDisposed();
        var result = _handle.SetChannelFormat(channelMask, numChannels, sourceSpeakerMode);
        FmodException.ThrowIfFailed(result);
    }

    private (Fmod.ChannelMask ChannelMask, int NumChannels, Fmod.SpeakerMode SourceSpeakerMode) GetChannelFormat()
    {
        ThrowIfDisposed();
        Fmod.ChannelMask mask;
        int channels;
        Fmod.SpeakerMode mode;
        unsafe
        {
            var result = _handle.GetChannelFormat(&mask, &channels, &mode);
            FmodException.ThrowIfFailed(result);
        }

        return (mask, channels, mode);
    }

    /// <summary>
    ///     Retrieves the output format this DSP produces when processing based on the input specified.
    /// </summary>
    /// <param name="inChannels">
    ///     Number of input channels.
    /// </param>
    /// <param name="inSpeakerMode">
    ///     Speaker mode of input signal. (<see cref="Fmod.SpeakerMode" />)
    /// </param>
    /// <returns>
    ///     A tuple containing the number of output channels and output speaker mode.
    /// </returns>
    public (int OutChannels, Fmod.SpeakerMode OutSpeakerMode) GetOutputChannelFormat(
        int inChannels, Fmod.SpeakerMode inSpeakerMode)
    {
        ThrowIfDisposed();
        int outChannels;
        Fmod.SpeakerMode outSpeakerMode;
        unsafe
        {
            var result = _handle.GetOutputChannelFormat(inChannels, inSpeakerMode, &outChannels,
                &outSpeakerMode);
            FmodException.ThrowIfFailed(result);
        }

        return (outChannels, outSpeakerMode);
    }

    /// <summary>
    ///     Retrieves the output format this DSP produces when processing based on the input specified.
    /// </summary>
    /// <param name="inMask">
    ///     Channel mask of input signal. (<see cref="Fmod.ChannelMask" />)
    /// </param>
    /// <param name="inChannels">
    ///     Number of input channels.
    /// </param>
    /// <param name="inSpeakerMode">
    ///     Speaker mode of input signal. (<see cref="Fmod.SpeakerMode" />)
    /// </param>
    /// <returns>
    ///     A tuple containing the output channel mask, number of output channels, and output speaker mode.
    /// </returns>
    /// <seealso cref="ChannelFormat" />
    [Obsolete("ChannelMask has been removed from DSP channel format in FMOD 2.04+. Use GetOutputChannelFormat(int, SpeakerMode) instead.")]
    public (Fmod.ChannelMask OutMask, int OutChannels, Fmod.SpeakerMode OutSpeakerMode) GetOutputChannelFormat(
        Fmod.ChannelMask inMask, int inChannels, Fmod.SpeakerMode inSpeakerMode)
    {
        ThrowIfDisposed();
        Fmod.ChannelMask outMask;
        int outChannels;
        Fmod.SpeakerMode outSpeakerMode;
        unsafe
        {
            var result = _handle.GetOutputChannelFormat(inMask, inChannels, inSpeakerMode, &outMask, &outChannels,
                &outSpeakerMode);
            FmodException.ThrowIfFailed(result);
        }

        return (outMask, outChannels, outSpeakerMode);
    }

    #endregion

    #region Metering

    /// <summary>
    ///     The signal metering enabled metering information.
    /// </summary>
    /// <remarks>
    ///     Returns a tuple containing the input and output metering information.
    /// </remarks>
    /// <seealso cref="MeteringEnabled" />
    public (Fmod.DspMeteringInfo InputInfo, Fmod.DspMeteringInfo OutputInfo) MeteringInfo => GetMeteringInfo();

    /// <summary>
    ///     The input and output signal metering enabled states.
    /// </summary>
    /// <remarks>
    ///     Enable metering to calculate peak, RMS, and waveform values during processing.
    /// </remarks>
    /// <seealso cref="MeteringInfo" />
    public (bool InputEnabled, bool OutputEnabled) MeteringEnabled
    {
        get => GetMeteringEnabled();
        set => SetMeteringEnabled(value.InputEnabled, value.OutputEnabled);
    }

    private (Fmod.DspMeteringInfo InputInfo, Fmod.DspMeteringInfo OutputInfo) GetMeteringInfo()
    {
        ThrowIfDisposed();
        var (inEnabled, outEnabled) = MeteringEnabled;
        Fmod.DspMeteringInfo inInfo = default, outInfo = default;
        unsafe
        {
            // only request what is enabled
            Fmod.DspMeteringInfo* pIn = inEnabled ? &inInfo : null, pOut = outEnabled ? &outInfo : null;
            if (pIn == null && pOut == null) return (inInfo, outInfo);

            var result = _handle.GetMeteringInfo(pIn, pOut);
            FmodException.ThrowIfFailed(result);
        }

        return (inInfo, outInfo);
    }

    private void SetMeteringEnabled(bool inputEnabled, bool outputEnabled)
    {
        ThrowIfDisposed();
        var result = _handle.SetMeteringEnabled(inputEnabled, outputEnabled);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe (bool InputEnabled, bool OutputEnabled) GetMeteringEnabled()
    {
        ThrowIfDisposed();
        bool inEnabled;
        bool outEnabled;
        var result = _handle.GetMeteringEnabled(&inEnabled, &outEnabled);
        FmodException.ThrowIfFailed(result);
        return (inEnabled, outEnabled);
    }

    #endregion

    #region Processing

    /// <summary>
    ///     The processing active state.
    /// </summary>
    /// <remarks>
    ///     When active, the DSP unit processes audio; when inactive, it is bypassed and consumes no processing time.
    /// </remarks>
    /// <seealso cref="Bypass" />
    public bool Active
    {
        get => GetActive();
        set => SetActive(value);
    }

    /// <summary>
    ///     The processing bypass state.
    /// </summary>
    /// <remarks>
    ///     When bypassed, the DSP unit continues to run its clock and process its subnetwork (if any), but the main
    ///     processing function is skipped.
    /// </remarks>
    /// <seealso cref="Active" />
    public bool Bypass
    {
        get => GetBypass();
        set => SetBypass(value);
    }

    /// <summary>
    ///     The scale of the wet and dry signal components.
    /// </summary>
    /// <remarks>
    ///     Allows balancing dry signal against pre-DSP and post-DSP wet signals.
    /// </remarks>
    /// <seealso cref="Active" />
    public (float PreWet, float PostWet, float Dry) WetDryMix
    {
        get => GetWetDryMix();
        set => SetWetDryMix(value.PreWet, value.PostWet, value.Dry);
    }

    /// <summary>
    ///     Retrieves the idle state.
    /// </summary>
    /// <remarks>
    ///     A DSP unit is idle when it is not processing any audio (e.g. silent input and silence produced).
    /// </remarks>
    public bool Idle => GetIdle();

    private void SetActive(bool active)
    {
        ThrowIfDisposed();
        var result = _handle.SetActive(active);
        FmodException.ThrowIfFailed(result);
    }

    private bool GetActive()
    {
        ThrowIfDisposed();
        bool active;
        unsafe
        {
            var result = _handle.GetActive(&active);
            FmodException.ThrowIfFailed(result);
        }

        return active;
    }

    private void SetBypass(bool bypass)
    {
        ThrowIfDisposed();
        var result = _handle.SetBypass(bypass);
        FmodException.ThrowIfFailed(result);
    }

    private bool GetBypass()
    {
        ThrowIfDisposed();
        bool bypass;
        unsafe
        {
            var result = _handle.GetBypass(&bypass);
            FmodException.ThrowIfFailed(result);
        }

        return bypass;
    }

    private void SetWetDryMix(float preWet, float postWet, float dry)
    {
        ThrowIfDisposed();
        var result = _handle.SetWetDryMix(preWet, postWet, dry);
        FmodException.ThrowIfFailed(result);
    }

    private (float PreWet, float PostWet, float Dry) GetWetDryMix()
    {
        ThrowIfDisposed();
        float preWet;
        float postWet;
        float dry;
        unsafe
        {
            var result = _handle.GetWetDryMix(&preWet, &postWet, &dry);
            FmodException.ThrowIfFailed(result);
        }

        return (preWet, postWet, dry);
    }

    private bool GetIdle()
    {
        ThrowIfDisposed();
        bool id;
        unsafe
        {
            var result = _handle.GetIdle(&id);
            FmodException.ThrowIfFailed(result);
        }

        return id;
    }

    #endregion

    #region Callbacks

    private bool HasActiveSubscriptions =>
        _managedCallback != null ||
        _dataParameterRelease != null;

    private unsafe void EnsureNativeCallback()
    {
        ThrowIfDisposed();
        if (_handle.Handle == null) return;

        var key = (IntPtr)_handle.Handle;
        if (!DspRegistry.ContainsKey(key))
        {
            DspRegistry[key] = this;
            var result = _handle.SetCallback(&NativeDspCallback);
            FmodException.ThrowIfFailed(result);
        }
    }

    private unsafe void CheckAndUnregisterNativeCallback()
    {
        if (HasActiveSubscriptions || _handle.Handle == null) return;

        var key = (IntPtr)_handle.Handle;
        DspRegistry.TryRemove(key, out _);
        _ = _handle.SetCallback(null);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fmod.Result NativeDspCallback(
        Fmod.Dsp dspHandle,
        Fmod.DspCallbackType type,
        void* data)
    {
        try
        {
            if (!DspRegistry.TryGetValue((IntPtr)dspHandle.Handle, out var dsp))
                return Fmod.Result.Ok;

            dsp.DispatchDspCallback(type, (IntPtr)data);

            return dsp._managedCallback?.Invoke(dsp, type, (IntPtr)data) ?? Fmod.Result.Ok;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    private void DispatchDspCallback(Fmod.DspCallbackType type, IntPtr data)
    {
        switch (type)
        {
            case Fmod.DspCallbackType.DataParameterRelease:
                _dataParameterRelease?.Invoke(this, data);
                break;
        }
    }

    /// <summary>
    ///     Sets the callback for DSP notifications.
    /// </summary>
    /// <param name="callback">
    ///     Callback to invoke. (<see cref="DspCallback" />)
    /// </param>
    /// <remarks>
    ///     Callbacks are called from the game thread when set from the Core API or Studio API in synchronous mode,
    ///     and from the Studio Update Thread when in default / async mode.
    /// </remarks>
    /// <seealso cref="DspCallback" />
    /// <seealso cref="Fmod.DspCallbackType" />
    public void SetCallback(DspCallback? callback)
    {
        ThrowIfDisposed();
        _managedCallback = callback;

        if (callback != null)
            EnsureNativeCallback();
        else
            CheckAndUnregisterNativeCallback();
    }

    #endregion

    #region General

    /// <summary>
    ///     Retrieves the pre-defined type of the FMOD registered DSP unit.
    /// </summary>
    /// <seealso cref="Fmod.DspType" />
    public Fmod.DspType Type => GetType();

    /// <summary>
    ///     Retrieves information about this DSP unit.
    /// </summary>
    public (string Name, uint Version, int Channels, int ConfigWidth, int ConfigHeight) Info => GetInfo();

    /// <summary>
    ///     Retrieves statistics on the mixer thread CPU usage for this unit.
    /// </summary>
    public (uint Exclusive, uint Inclusive) CpuUsage => GetCpuUsage();

    /// <summary>
    ///     A user value associated with this object.
    /// </summary>
    /// <remarks>
    ///     This function allows arbitrary user data to be attached to this object.
    /// </remarks>
    /// <seealso cref="UserData" />
    public IntPtr UserData
    {
        get => GetUserData();
        set => SetUserData(value);
    }

    private new Fmod.DspType GetType()
    {
        ThrowIfDisposed();
        Fmod.DspType type;
        unsafe
        {
            var result = _handle.GetType(&type);
            FmodException.ThrowIfFailed(result);
        }

        return type;
    }

    private (string Name, uint Version, int Channels, int ConfigWidth, int ConfigHeight) GetInfo()
    {
        ThrowIfDisposed();
        unsafe
        {
            var nameBuf = stackalloc sbyte[256];
            uint version;
            int channels, width, height;
            var result = _handle.GetInfo(nameBuf, &version, &channels, &width, &height);
            FmodException.ThrowIfFailed(result);

            var name = new string(nameBuf);
            return (name, version, channels, width, height);
        }
    }

    private (uint Exclusive, uint Inclusive) GetCpuUsage()
    {
        ThrowIfDisposed();
        uint excl, incl;
        unsafe
        {
            var result = _handle.GetCpuUsage(&excl, &incl);
            FmodException.ThrowIfFailed(result);
        }

        return (excl, incl);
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

    /// <summary>
    ///     Display or hide a DSP unit configuration dialog box inside the target window.
    /// </summary>
    /// <param name="hwnd">
    ///     Target window handle.
    /// </param>
    /// <param name="show">
    ///     true = show dialog, false = hide dialog.
    /// </param>
    /// <remarks>
    ///     Win32 only. Used primarily for VST and other third-party plugin configuration dialogs.
    ///     Note: Removed in FMOD 2.04+. Will return ErrUnsupported on FMOD 2.04+.
    /// </remarks>
    [Obsolete("Removed in FMOD 2.04+. Will return ErrUnsupported on FMOD 2.04+.")]
    public unsafe void ShowConfigDialog(IntPtr hwnd, bool show)
    {
        ThrowIfDisposed();
        var result = _handle.ShowConfigDialog((void*)hwnd, show);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Reset a DSP's internal state, making it ready for a new input signal.
    /// </summary>
    /// <remarks>
    ///     Clears internal delay lines, filter memories, and state buffers.
    /// </remarks>
    public void Reset()
    {
        ThrowIfDisposed();
        var result = _handle.Reset();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the parent System object.
    /// </summary>
    /// <returns>
    ///     System object. (<see cref="FmodSystem" />)
    /// </returns>
    public FmodSystem GetSystemObject()
    {
        ThrowIfDisposed();
        Fmod.System nativeSys = default;
        unsafe
        {
            var result = _handle.GetSystemObject(&nativeSys);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSystem(nativeSys, false);
    }

    #endregion
}