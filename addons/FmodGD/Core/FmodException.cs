using System;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     Exception thrown when an FMOD operation fails.
/// </summary>
public class FmodException : Exception
{
    /// <summary>
    ///     The FMOD Result code that caused this exception.
    /// </summary>
    public Fmod.Result Result { get; }

    /// <summary>
    ///     Creates a new FmodException for the given result code.
    /// </summary>
    public FmodException(Fmod.Result result) : base($"FMOD Error ({result}): {Fmod.ErrorString(result)}")
    {
        Result = result;
    }

    /// <summary>
    ///     Helper method to throw an FmodException if the result is not Ok.
    /// </summary>
    public static void ThrowIfFailed(Fmod.Result result)
    {
        if (result != Fmod.Result.Ok) throw new FmodException(result);
    }
}