using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using Addons.FmodGD.Core;
using Godot;
using Addons.FmodGD.Studio;
using Addons.FmodGD.Interop;
using FileAccess = Godot.FileAccess;

namespace Addons.FmodGD;

/// <summary>
/// Production-grade virtual file system bridge for FMOD Core &amp; Studio that routes all
/// soundbank and streaming audio file I/O through Godot's <see cref="FileAccess"/>.
/// Enables reading soundbanks directly from Godot .pck archives, embedded PCKs, and loose files
/// across all platforms (Windows, Linux, macOS, Android APK, iOS, Web WASM).
/// </summary>
internal sealed class GodotFileSystem : IFmodFileSystem, IDisposable
{
    private sealed class GodotFileStreamEntry(FileAccess file, uint length, string resolvedPath) : IDisposable
    {
        public readonly FileAccess File = file;
        public readonly object Lock = new();
        public readonly uint Length = length;
        public readonly string ResolvedPath = resolvedPath;
        private bool _disposed;

        public void Dispose()
        {
            lock (Lock)
            {
                if (_disposed) return;
                _disposed = true;
                try
                {
                    File.Close();
                    File.Dispose();
                }
                catch (Exception ex)
                {
                    if (FmodServerConfig.EnableVfsErrorLogging)
                    {
                        FmodDiagnostics.LogError($"Error disposing FileAccess for '{ResolvedPath}': {ex.Message}");
                    }
                }
            }
        }
    }

    private readonly ConcurrentDictionary<object, GodotFileStreamEntry> _activeHandles = new();
    private long _totalBytesRead;
    private bool _isDisposed;

    internal int ActiveFileCount => _activeHandles.Count;
    internal long TotalBytesRead => Interlocked.Read(ref _totalBytesRead);

    /// <summary>
    /// Resolves a requested file path into a valid Godot virtual file path (res://, user://, or OS path).
    /// </summary>
    public static string? ResolveFilePath(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;

        var normalized = name.Replace('\\', '/');

        // 1. If path is already a Godot virtual URI
        if (normalized.StartsWith("res://", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("user://", StringComparison.OrdinalIgnoreCase))
        {
            if (FileAccess.FileExists(normalized))
            {
                return normalized;
            }
        }

        // 2. Resolve relative to configured BanksPath (e.g. companion banks like Master.assets.bank)
        var banksBase = FmodServerConfig.BanksPath.TrimEnd('/');
        var candidateInBanks = $"{banksBase}/{normalized}";
        if (FileAccess.FileExists(candidateInBanks))
        {
            return candidateInBanks;
        }

        // 3. Resolve if normalized path itself exists under res://
        var candidateInRes = normalized.StartsWith('/') ? $"res:/{normalized}" : $"res://{normalized}";
        if (FileAccess.FileExists(candidateInRes))
        {
            return candidateInRes;
        }

        // 4. Check if directly accessible as loose OS path
        if (FileAccess.FileExists(normalized))
        {
            return normalized;
        }

        // 5. Check desktop fallback (e.g. AppContext.BaseDirectory/audio)
        var desktopFallback = Path.Combine(AppContext.BaseDirectory, "audio", Path.GetFileName(normalized)).Replace('\\', '/');
        if (FileAccess.FileExists(desktopFallback))
        {
            return desktopFallback;
        }

        return null;
    }

    /// <inheritdoc />
    public Fmod.Result Open(string name, out uint fileSize, out object? fileHandle)
    {
        fileSize = 0;
        fileHandle = null;

        if (_isDisposed) return Fmod.Result.ErrInternal;
        if (string.IsNullOrWhiteSpace(name)) return Fmod.Result.ErrInvalidParam;

        try
        {
            var resolvedPath = ResolveFilePath(name);
            if (resolvedPath == null)
            {
                return Fmod.Result.ErrFileNotFound;
            }

            var file = FileAccess.Open(resolvedPath, FileAccess.ModeFlags.Read);
            if (file == null || !file.IsOpen())
            {
                var err = FileAccess.GetOpenError();
                return err == Error.FileNotFound ? Fmod.Result.ErrFileNotFound : Fmod.Result.ErrFileBad;
            }

            var len = (uint)file.GetLength();
            fileSize = len;

            var entry = new GodotFileStreamEntry(file, len, resolvedPath);
            _activeHandles[entry] = entry;
            fileHandle = entry;

            return Fmod.Result.Ok;
        }
        catch (Exception ex)
        {
            if (FmodServerConfig.EnableVfsErrorLogging)
            {
                FmodDiagnostics.LogError($"Exception in GodotFileSystem.Open('{name}'): {ex.Message}");
            }
            return Fmod.Result.ErrFileBad;
        }
    }

    /// <inheritdoc />
    public Fmod.Result Close(object? fileHandle)
    {
        if (fileHandle == null) return Fmod.Result.ErrInvalidParam;

        try
        {
            if (_activeHandles.TryRemove(fileHandle, out var entry))
            {
                entry.Dispose();
                return Fmod.Result.Ok;
            }

            if (fileHandle is IDisposable disp)
            {
                disp.Dispose();
                return Fmod.Result.Ok;
            }

            return Fmod.Result.ErrFileBad;
        }
        catch (Exception ex)
        {
            if (FmodServerConfig.EnableVfsErrorLogging)
            {
                FmodDiagnostics.LogError($"Exception in GodotFileSystem.Close: {ex.Message}");
            }
            return Fmod.Result.ErrFileBad;
        }
    }

    /// <inheritdoc />
    public Fmod.Result Read(object? fileHandle, Span<byte> destination, out uint bytesRead)
    {
        bytesRead = 0;
        if (fileHandle == null) return Fmod.Result.ErrInvalidParam;

        if (!_activeHandles.TryGetValue(fileHandle, out var entry))
        {
            return Fmod.Result.ErrFileBad;
        }

        try
        {
            lock (entry.Lock)
            {
                if (destination.Length == 0)
                {
                    return Fmod.Result.Ok;
                }

                var chunk = entry.File.GetBuffer(destination.Length);
                var count = (uint)chunk.Length;
                bytesRead = count;

                if (count > 0)
                {
                    chunk.CopyTo(destination);
                    Interlocked.Add(ref _totalBytesRead, count);
                }

                // FMOD contract: if bytes read is less than requested, EOF must be returned
                if (count < (uint)destination.Length)
                {
                    return Fmod.Result.ErrFileEof;
                }

                return Fmod.Result.Ok;
            }
        }
        catch (Exception ex)
        {
            if (FmodServerConfig.EnableVfsErrorLogging)
            {
                FmodDiagnostics.LogError($"Exception in GodotFileSystem.Read('{entry.ResolvedPath}'): {ex.Message}");
            }
            return Fmod.Result.ErrFileBad;
        }
    }

    /// <inheritdoc />
    public Fmod.Result Seek(object? fileHandle, uint position)
    {
        if (fileHandle == null) return Fmod.Result.ErrInvalidParam;

        if (!_activeHandles.TryGetValue(fileHandle, out var entry))
        {
            return Fmod.Result.ErrFileBad;
        }

        try
        {
            lock (entry.Lock)
            {
                entry.File.Seek(position);
                return Fmod.Result.Ok;
            }
        }
        catch (Exception ex)
        {
            if (FmodServerConfig.EnableVfsErrorLogging)
            {
                FmodDiagnostics.LogError($"Exception in GodotFileSystem.Seek('{entry.ResolvedPath}'): {ex.Message}");
            }
            return Fmod.Result.ErrFileBad;
        }
    }

    private void CloseAll()
    {
        foreach (var kvp in _activeHandles)
        {
            kvp.Value.Dispose();
        }
        _activeHandles.Clear();
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        CloseAll();
    }
}
