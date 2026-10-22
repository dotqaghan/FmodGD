using System;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     Base class for managed objects wrapping native FMOD handles with a managed lifetime.
///     Provides lifetime management, ownership tracking, and non-throwing disposal semantics.
/// </summary>
public abstract class FmodResource : IDisposable
{
    /// <summary>
    ///     Returns true if the native resources have been released.
    /// </summary>
    public bool IsDisposed { get; private set; }

    /// <summary>
    ///     Indicates whether this instance owns the underlying native handle.
    ///     When false, disposing will not trigger the native release function.
    /// </summary>
    public bool OwnsHandle { get; protected init; } = true;

    /// <summary>
    ///     Release the native resources associated with this object.
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Releases the native resources associated with this object.
    ///     Alias for <see cref="Dispose()" />.
    /// </summary>
    public void Release()
    {
        Dispose();
    }

    protected virtual void Dispose(bool disposing)
    {
        if (IsDisposed) return;

        if (OwnsHandle)
            try
            {
                ReleaseNative();
            }
            catch (Exception)
            {
                // Suppress exception during object disposal to ensure safe cleanup
            }

        IsDisposed = true;
    }

    /// <summary>
    ///     Calls the native FMOD release function for this object.
    /// </summary>
    protected abstract void ReleaseNative();

    protected void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
    }
}