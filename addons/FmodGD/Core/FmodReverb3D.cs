using System;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     An interface that manages virtual 3D reverb spheres.
/// </summary>
/// <remarks>
///     <para>
///         Wrapper around <see cref="Fmod.Reverb3D" />.
///     </para>
/// </remarks>
public class FmodReverb3D : FmodResource
{
    private Fmod.Reverb3D _handle;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.Reverb3D" /> handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD Reverb3D struct handle.
    /// </param>
    /// <param name="owner">
    ///     If true, this instance will release the native handle when disposed.
    /// </param>
    public FmodReverb3D(Fmod.Reverb3D handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.Reverb3D" /> struct.
    /// </summary>
    public Fmod.Reverb3D Native => _handle;

    public static implicit operator Fmod.Reverb3D(FmodReverb3D? reverb)
    {
        reverb?.ThrowIfDisposed();
        return reverb?._handle ?? default;
    }

    /// <summary>
    ///     Releases the memory for a reverb object and makes it inactive.
    /// </summary>
    /// <remarks>
    ///     If you release all Reverb3D objects and have not added a new Reverb3D object,
    ///     <see cref="FmodSystem.SetReverbProperties" /> should be called to reset the reverb properties.
    /// </remarks>
    /// <seealso cref="FmodSystem.CreateReverb3D" />
    protected override unsafe void ReleaseNative()
    {
        if (_handle.Handle == null) return;
        var result = _handle.Release();
        FmodException.ThrowIfFailed(result);
        _handle = default;
    }

    #region General

    /// <summary>
    ///     The active state of the reverb sphere.
    /// </summary>
    public bool Active
    {
        get => GetActive();
        set => SetActive(value);
    }

    /// <summary>
    ///     The 3D attributes of a reverb sphere.
    /// </summary>
    /// <remarks>
    ///     When the position of the listener is less than <c>MaxDistance</c> away from the position of one or more reverb
    ///     objects, the listener's 3D reverb properties are a weighted combination of those reverb objects. Otherwise, the
    ///     reverb DSP will use the global reverb settings.
    /// </remarks>
    public (Fmod.Vector Position, float MinDistance, float MaxDistance) Attributes3D
    {
        get => Get3DAttributes();
        set => Set3DAttributes(value.Position, value.MinDistance, value.MaxDistance);
    }

    /// <summary>
    ///     The environmental properties of a reverb sphere.
    /// </summary>
    public Fmod.ReverbProperties Properties
    {
        get => GetProperties();
        set => SetProperties(value);
    }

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

    private void Set3DAttributes(in Fmod.Vector position, float minDistance, float maxDistance)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (Fmod.Vector* pPos = &position)
            {
                var result = _handle.Set3DAttributes(pPos, minDistance, maxDistance);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    private (Fmod.Vector Position, float MinDistance, float MaxDistance) Get3DAttributes()
    {
        ThrowIfDisposed();
        Fmod.Vector pos;
        float minD;
        float maxD;
        unsafe
        {
            var result = _handle.Get3DAttributes(&pos, &minD, &maxD);
            FmodException.ThrowIfFailed(result);
        }

        return (pos, minD, maxD);
    }

    private void SetProperties(in Fmod.ReverbProperties properties)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (Fmod.ReverbProperties* pProps = &properties)
            {
                var result = _handle.SetProperties(pProps);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    private Fmod.ReverbProperties GetProperties()
    {
        ThrowIfDisposed();
        Fmod.ReverbProperties props;
        unsafe
        {
            var result = _handle.GetProperties(&props);
            FmodException.ThrowIfFailed(result);
        }

        return props;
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

    #endregion
}