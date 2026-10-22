using System;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     High-level managed file system interface for custom resource and sound loading in FMOD.
/// </summary>
public interface IFmodFileSystem
{
    /// <summary>
    ///     Opens a file resource by name or identifier.
    /// </summary>
    /// <param name="name">Name or path of the file to open.</param>
    /// <param name="fileSize">Output total size of the file in bytes.</param>
    /// <param name="fileHandle">Opaque managed file handle (e.g., Godot.FileAccess, <see cref="System.IO.Stream"/> or custom reader object) returned on success.</param>
    /// <returns><see cref="Fmod.Result.Ok"/> on success, or an appropriate FMOD error code.</returns>
    Fmod.Result Open(string name, out uint fileSize, out object? fileHandle);

    /// <summary>
    ///     Closes an opened file resource.
    /// </summary>
    /// <param name="fileHandle">Managed file handle returned by <see cref="Open"/>.</param>
    /// <returns><see cref="Fmod.Result.Ok"/> on success, or an appropriate FMOD error code.</returns>
    Fmod.Result Close(object? fileHandle);

    /// <summary>
    ///     Reads data synchronously into the destination buffer.
    /// </summary>
    /// <param name="fileHandle">Managed file handle returned by <see cref="Open"/>.</param>
    /// <param name="destination">Destination memory buffer to read data into.</param>
    /// <param name="bytesRead">Number of bytes actually read from the file.</param>
    /// <returns>
    ///     <see cref="Fmod.Result.Ok"/> on full read success, <see cref="Fmod.Result.ErrFileEof"/> if fewer bytes than requested
    ///     were read due to reaching end of file, or an appropriate FMOD error code.
    /// </returns>
    Fmod.Result Read(object? fileHandle, Span<byte> destination, out uint bytesRead);

    /// <summary>
    ///     Seeks to a byte position within the file.
    /// </summary>
    /// <param name="fileHandle">Managed file handle returned by <see cref="Open"/>.</param>
    /// <param name="position">Byte offset position to seek to from the beginning of the file.</param>
    /// <returns><see cref="Fmod.Result.Ok"/> on success, or an appropriate FMOD error code.</returns>
    Fmod.Result Seek(object? fileHandle, uint position);
}

/// <summary>
///     Extended file system interface with asynchronous read support.
/// </summary>
public interface IFmodAsyncFileSystem : IFmodFileSystem
{
    /// <summary>
    ///     Initiates an asynchronous read request.
    /// </summary>
    /// <param name="asyncReadInfo">Native async read info handle.</param>
    /// <returns><see cref="Fmod.Result.Ok"/> on success, or an appropriate FMOD error code.</returns>
    Fmod.Result AsyncRead(IntPtr asyncReadInfo);

    /// <summary>
    ///     Cancels a pending asynchronous read request.
    /// </summary>
    /// <param name="asyncReadInfo">Native async read info handle.</param>
    /// <returns><see cref="Fmod.Result.Ok"/> on success, or an appropriate FMOD error code.</returns>
    Fmod.Result AsyncCancel(IntPtr asyncReadInfo);
}
