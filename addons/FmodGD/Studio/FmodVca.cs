using System.Buffers;
using System.Text;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;

namespace Addons.FmodGD.Studio;

/// <summary>
///     Represents a global mixer VCA.
/// </summary>
/// <remarks>
///     <para>
///         Wrapper around <see cref="Fmod.Studio.Vca" />.
///     </para>
/// </remarks>
public class FmodVca
{
    private readonly Fmod.Studio.Vca _handle;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.Studio.Vca" /> handle.
    /// </summary>
    /// <param name="handle">Underlying FMOD Studio Vca struct handle.</param>
    public FmodVca(Fmod.Studio.Vca handle)
    {
        _handle = handle;
    }

    /// <summary>
    ///     Gets the underlying raw <see cref="Fmod.Studio.Vca" /> struct.
    /// </summary>
    public Fmod.Studio.Vca Native => _handle;

    public static implicit operator Fmod.Studio.Vca(FmodVca? vca)
    {
        return vca?._handle ?? default;
    }

    #region Volume

    /// <summary>
    ///     Sets the volume level.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The VCA volume level is used to linearly modulate the levels of the buses and VCAs which it controls.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Volume" />
    public float Volume
    {
        get => GetVolume().Volume;
        set => SetVolume(value);
    }

    /// <summary>
    ///     Retrieves the volume level.
    /// </summary>
    /// <returns>
    ///     The final combined volume level.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The final combined volume returned in <c>finalvolume</c> combines the user value set using
    ///         <see cref="Volume" /> with the result of any automation or modulation applied to the VCA. The final combined
    ///         volume is calculated asynchronously when the Studio system updates.
    ///     </para>
    /// </remarks>
    public float FinalVolume => GetVolume().FinalVolume;

    private void SetVolume(float volume)
    {
        var result = _handle.SetVolume(volume);
        FmodException.ThrowIfFailed(result);
    }

    private (float Volume, float FinalVolume) GetVolume()
    {
        float vol, finalVol;
        unsafe
        {
            var result = _handle.GetVolume(&vol, &finalVol);
            FmodException.ThrowIfFailed(result);
        }

        return (vol, finalVol);
    }

    #endregion

    #region General

    /// <summary>
    ///     Retrieves the VCA's GUID.
    /// </summary>
    /// <returns>
    ///     The 128-bit GUID.
    /// </returns>
    public Fmod.Guid Id => GetId();

    /// <summary>
    ///     Retrieves the path.
    /// </summary>
    /// <returns>
    ///     The path of the VCA.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The strings bank must be loaded prior to calling this function, otherwise
    ///         <see cref="Fmod.Result.ErrEventNotFound" /> is returned.
    ///     </para>
    ///     <para>
    ///         If the path is longer than <c>size</c> then it is truncated and this function returns FMOD_ERR_TRUNCATED.
    ///     </para>
    ///     <para>
    ///         The <c>retrieved</c> parameter can be used to get the buffer size required to hold the full path.
    ///     </para>
    /// </remarks>
    public string Path => GetPath();

    /// <summary>
    ///     Checks that the VCA reference is valid.
    /// </summary>
    /// <returns>
    ///     True if this VCA reference is valid, false otherwise.
    /// </returns>
    public bool IsValid => _handle.IsValid();

    private Fmod.Guid GetId()
    {
        Fmod.Guid gid;
        unsafe
        {
            var result = _handle.GetId(&gid);
            FmodException.ThrowIfFailed(result);
        }

        return gid;
    }

    private string GetPath()
    {
        var retrieved = 0;
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(256);
        try
        {
            unsafe
            {
                Fmod.Result result;
                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetPath(pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    pool.Return(buffer);
                    buffer = pool.Rent(retrieved);
                    fixed (sbyte* pBuf = buffer)
                    {
                        result = _handle.GetPath(pBuf, buffer.Length, &retrieved);
                    }
                }

                FmodException.ThrowIfFailed(result);
                fixed (sbyte* pBuf = buffer)
                {
                    var len = retrieved - 1;

                    return new string(pBuf, 0, len, Encoding.UTF8);
                }
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    #endregion
}