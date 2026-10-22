using System;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     An interface that manages Digital Signal Processor (DSP) connections.
/// </summary>
/// <remarks>
///     <para>
///         Wrapper around <see cref="Fmod.DspConnection" />.
///     </para>
/// </remarks>
public class FmodDspConnection
{
    private readonly Fmod.DspConnection _handle;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.DspConnection" /> handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD DSPConnection struct handle.
    /// </param>
    public FmodDspConnection(Fmod.DspConnection handle)
    {
        _handle = handle;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.DspConnection" /> struct.
    /// </summary>
    public Fmod.DspConnection Native => _handle;

    public static implicit operator Fmod.DspConnection(FmodDspConnection? connection)
    {
        return connection?._handle ?? default;
    }

    #region Mix Properties

    /// <summary>
    ///     The connection's volume scale.
    /// </summary>
    /// <remarks>
    ///     Volume scale applied to the input before being passed to the output. 0 = silent, 1 = full. Negative level
    ///     inverts the signal. Values larger than 1 amplify the signal.
    /// </remarks>
    /// <seealso cref="SetMixMatrix(float[,], int)" />
    /// <seealso cref="GetMixMatrix" />
    public float Mix
    {
        get => GetMix();
        set => SetMix(value);
    }

    private void SetMix(float volume)
    {
        var result = _handle.SetMix(volume);
        FmodException.ThrowIfFailed(result);
    }

    private float GetMix()
    {
        float volume;
        unsafe
        {
            var result = _handle.GetMix(&volume);
            FmodException.ThrowIfFailed(result);
        }

        return volume;
    }

    /// <summary>
    ///     Sets a 2-dimensional pan matrix that maps the signal from input channels (columns) to output speakers (rows).
    /// </summary>
    /// <param name="matrix">
    ///     Two-dimensional array of volume levels in row-major order. Each row represents an output speaker, each column
    ///     represents an input channel. Null or equivalent sets a 'default' matrix.
    /// </param>
    /// <param name="inChannelHop">
    ///     Width (total number of columns) in source matrix. Can be larger than inChannels to represent a smaller valid
    ///     region inside a larger matrix.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         A matrix element is referenced from the incoming matrix data as
    ///         <c>outchannel * <paramref name="inChannelHop" /> + inChannel</c>.
    ///     </para>
    ///     <para>
    ///         If null or equivalent is passed in via <paramref name="matrix" /> a default upmix, downmix, or unit matrix
    ///         will take its place. A unit matrix allows a signal to pass through unchanged.
    ///     </para>
    ///     <para>
    ///         Matrix element values can be below 0 to invert a signal and above 1 to amplify the signal. Note that
    ///         increasing the signal level too far may cause audible distortion.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetMixMatrix" />
    public void SetMixMatrix(float[,]? matrix, int inChannelHop)
    {
        if (matrix == null)
        {
            unsafe
            {
                var result = _handle.SetMixMatrix(null, 0, 0, 0);
                FmodException.ThrowIfFailed(result);
            }

            return;
        }

        var inChannels = matrix.GetLength(1);
        if (inChannelHop < inChannels)
            throw new ArgumentOutOfRangeException(
                nameof(inChannelHop), "inChannelHop cannot be less than the number of input channels (cols).");

        unsafe
        {
            fixed (float* pMatrix = matrix)
            {
                var result = _handle.SetMixMatrix(pMatrix, matrix.GetLength(0), inChannels, inChannelHop);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Sets a 2-dimensional pan matrix that maps the signal from input channels (columns) to output speakers (rows).
    /// </summary>
    /// <param name="matrix">
    ///     Two-dimensional array of volume levels in row-major order. Each row represents an output speaker, each column
    ///     represents an input channel. Null or equivalent sets a 'default' matrix.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         If null or equivalent is passed in via <paramref name="matrix" /> a default upmix, downmix, or unit matrix
    ///         will take its place. A unit matrix allows a signal to pass through unchanged.
    ///     </para>
    ///     <para>
    ///         Matrix element values can be below 0 to invert a signal and above 1 to amplify the signal. Note that
    ///         increasing the signal level too far may cause audible distortion.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetMixMatrix" />
    public void SetMixMatrix(float[,]? matrix)
    {
        var inChannels = matrix?.GetLength(1) ?? 0;
        SetMixMatrix(matrix, inChannels);
    }

    /// <summary>
    ///     Retrieves the dimensions (number of output channels (rows) and input channels (columns)) of the mix matrix.
    /// </summary>
    /// <returns>
    ///     A tuple containing the number of output channels (<c>OutChannels</c>) and input channels (<c>InChannels</c>).
    /// </returns>
    /// <seealso cref="GetMixMatrix" />
    /// <seealso cref="SetMixMatrix(float[,], int)" />
    public (int OutChannels, int InChannels) GetMixMatrixDimensions()
    {
        int outChannels, inChannels;
        unsafe
        {
            var result = _handle.GetMixMatrix(null, &outChannels, &inChannels, 0);
            FmodException.ThrowIfFailed(result);
        }

        return (outChannels, inChannels);
    }

    /// <summary>
    ///     Retrieves a 2-dimensional pan matrix that maps the signal from input channels (columns) to output speakers (rows).
    /// </summary>
    /// <param name="inChannelHop">
    ///     Width (total number of columns) in destination matrix. Can be larger than the number of columns
    ///     to represent a smaller valid region inside a larger matrix.
    /// </param>
    /// <returns>
    ///     Two-dimensional array of volume levels in row-major order. Each row represents an output speaker, each column
    ///     represents an input channel.
    /// </returns>
    /// <remarks>
    ///     A matrix element is referenced from the incoming matrix data as
    ///     <c>outChannel * <paramref name="inChannelHop" /> + inChannel</c>.
    /// </remarks>
    /// <seealso cref="SetMixMatrix(float[,], int)" />
    public float[,] GetMixMatrix(int inChannelHop = 0)
    {
        unsafe
        {
            int outChannels, inChannels;
            var result = _handle.GetMixMatrix(null, &outChannels, &inChannels, inChannelHop);
            FmodException.ThrowIfFailed(result);

            if (outChannels <= 0 || inChannels <= 0)
                return new float[0, 0];

            var matrix = new float[outChannels, inChannels];
            fixed (float* pMatrix = matrix)
            {
                result = _handle.GetMixMatrix(pMatrix, &outChannels, &inChannels, inChannelHop);
                FmodException.ThrowIfFailed(result);
            }

            return matrix;
        }
    }

    #endregion

    #region General

    /// <summary>
    ///     Retrieves the connection's input DSP unit.
    /// </summary>
    /// <remarks>
    ///     If this property is accessed very soon after <see cref="FmodDsp.AddInput" />, the connection might not be ready
    ///     because the DSP system is still queued to be connected and may need to wait several milliseconds for the next
    ///     mix to occur. When this occurs, an exception is thrown.
    /// </remarks>
    /// <seealso cref="Output" />
    /// <seealso cref="FmodDsp.AddInput" />
    public FmodDsp Input => GetInput();

    /// <summary>
    ///     Retrieves the connection's output DSP unit.
    /// </summary>
    /// <remarks>
    ///     If this property is accessed very soon after <see cref="FmodDsp.AddInput" />, the connection might not be ready
    ///     because the DSP system is still queued to be connected and may need to wait several milliseconds for the next
    ///     mix to occur. When this occurs, an exception is thrown.
    /// </remarks>
    /// <seealso cref="Input" />
    /// <seealso cref="FmodDsp.AddInput" />
    public FmodDsp Output => GetOutput();

    /// <summary>
    ///     Retrieves the type of the connection between two DSP units.
    /// </summary>
    /// <seealso cref="Fmod.DspConnectionType" />
    public Fmod.DspConnectionType Type => GetType();

    /// <summary>
    ///     A user value associated with this object.
    /// </summary>
    /// <remarks>
    ///     This property allows arbitrary user data to be attached to or retrieved from this object.
    /// </remarks>
    public IntPtr UserData
    {
        get => GetUserData();
        set => SetUserData(value);
    }

    private unsafe FmodDsp GetInput()
    {
        Fmod.Dsp dspHandle = default;
        var result = _handle.GetInput(&dspHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodDsp(dspHandle, false);
    }

    private unsafe FmodDsp GetOutput()
    {
        Fmod.Dsp dspHandle = default;
        var result = _handle.GetOutput(&dspHandle);
        FmodException.ThrowIfFailed(result);
        return new FmodDsp(dspHandle, false);
    }

    private new Fmod.DspConnectionType GetType()
    {
        Fmod.DspConnectionType type;
        unsafe
        {
            var result = _handle.GetType(&type);
            FmodException.ThrowIfFailed(result);
        }

        return type;
    }

    private unsafe IntPtr GetUserData()
    {
        void* data;
        var result = _handle.GetUserData(&data);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)data;
    }

    private unsafe void SetUserData(IntPtr userData)
    {
        var result = _handle.SetUserData((void*)userData);
        FmodException.ThrowIfFailed(result);
    }

    #endregion
}