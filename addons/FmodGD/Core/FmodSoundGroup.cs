using System;
using System.Buffers;
using System.Text;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     An interface that manages Sound Groups.
/// </summary>
/// <remarks>
///     <para>
///         Wrapper around <see cref="Fmod.SoundGroup" />.
///     </para>
/// </remarks>
public class FmodSoundGroup : FmodResource
{
    private Fmod.SoundGroup _handle;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.SoundGroup" /> handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD SoundGroup struct handle.
    /// </param>
    /// <param name="owner">
    ///     If true, this instance will release the native handle when disposed.
    /// </param>
    public FmodSoundGroup(Fmod.SoundGroup handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.SoundGroup" /> struct.
    /// </summary>
    public Fmod.SoundGroup Native => _handle;

    public static implicit operator Fmod.SoundGroup(FmodSoundGroup? soundGroup)
    {
        soundGroup?.ThrowIfDisposed();
        return soundGroup?._handle ?? default;
    }

    /// <summary>
    ///     Releases a SoundGroup object and returns all sounds back to the master sound group.
    /// </summary>
    protected override unsafe void ReleaseNative()
    {
        if (_handle.Handle != null)
        {
            var result = _handle.Release();
            FmodException.ThrowIfFailed(result);
            _handle = default;
        }
    }

    #region Group Functions

    /// <summary>
    ///     The maximum number of playbacks to be audible at once in a sound group.
    /// </summary>
    /// <seealso cref="MaxAudibleBehavior" />
    /// <seealso cref="MuteFadeSpeed" />
    public int MaxAudible
    {
        get => GetMaxAudible();
        set => SetMaxAudible(value);
    }

    /// <summary>
    ///     The way the sound playback behaves when too many sounds are playing in a SoundGroup.
    /// </summary>
    /// <remarks>
    ///     When using <see cref="Fmod.SoundGroupBehavior.Mute" />, <see cref="MuteFadeSpeed" /> can be used to stop a
    ///     sudden transition. Instead, the time specified will be used to cross-fade between the sounds that go silent and
    ///     the ones that become audible.
    /// </remarks>
    /// <seealso cref="MaxAudible" />
    /// <seealso cref="MuteFadeSpeed" />
    /// <seealso cref="Fmod.SoundGroupBehavior" />
    public Fmod.SoundGroupBehavior MaxAudibleBehavior
    {
        get => GetMaxAudibleBehavior();
        set => SetMaxAudibleBehavior(value);
    }

    /// <summary>
    ///     A mute fade time in seconds.
    /// </summary>
    /// <remarks>
    ///     When using <see cref="Fmod.SoundGroupBehavior.Mute" />, this property can be used to stop a sudden transition.
    ///     Instead, the time specified will be used to cross-fade between the sounds that go silent and the ones that become
    ///     audible.
    /// </remarks>
    /// <seealso cref="MaxAudibleBehavior" />
    /// <seealso cref="MaxAudible" />
    public float MuteFadeSpeed
    {
        get => GetMuteFadeSpeed();
        set => SetMuteFadeSpeed(value);
    }

    /// <summary>
    ///     The volume of the sound group.
    /// </summary>
    /// <remarks>
    ///     0.0 = silent, 1.0 = normal volume. Negative volume inverts the signal.
    /// </remarks>
    public float Volume
    {
        get => GetVolume();
        set => SetVolume(value);
    }

    private void SetMaxAudible(int maxAudible)
    {
        ThrowIfDisposed();
        var result = _handle.SetMaxAudible(maxAudible);
        FmodException.ThrowIfFailed(result);
    }

    private int GetMaxAudible()
    {
        ThrowIfDisposed();
        int maxAudible;
        unsafe
        {
            var result = _handle.GetMaxAudible(&maxAudible);
            FmodException.ThrowIfFailed(result);
        }

        return maxAudible;
    }

    private void SetMaxAudibleBehavior(Fmod.SoundGroupBehavior behavior)
    {
        ThrowIfDisposed();
        var result = _handle.SetMaxAudibleBehavior(behavior);
        FmodException.ThrowIfFailed(result);
    }

    private Fmod.SoundGroupBehavior GetMaxAudibleBehavior()
    {
        ThrowIfDisposed();
        Fmod.SoundGroupBehavior behavior;
        unsafe
        {
            var result = _handle.GetMaxAudibleBehavior(&behavior);
            FmodException.ThrowIfFailed(result);
        }

        return behavior;
    }

    private void SetMuteFadeSpeed(float speed)
    {
        ThrowIfDisposed();
        var result = _handle.SetMuteFadeSpeed(speed);
        FmodException.ThrowIfFailed(result);
    }

    private float GetMuteFadeSpeed()
    {
        ThrowIfDisposed();
        float speed;
        unsafe
        {
            var result = _handle.GetMuteFadeSpeed(&speed);
            FmodException.ThrowIfFailed(result);
        }

        return speed;
    }

    private void SetVolume(float volume)
    {
        ThrowIfDisposed();
        var result = _handle.SetVolume(volume);
        FmodException.ThrowIfFailed(result);
    }

    private float GetVolume()
    {
        ThrowIfDisposed();
        float volume;
        unsafe
        {
            var result = _handle.GetVolume(&volume);
            FmodException.ThrowIfFailed(result);
        }

        return volume;
    }

    #endregion

    #region Sound Functions

    /// <summary>
    ///     Retrieves the current number of sounds in this sound group.
    /// </summary>
    /// <seealso cref="GetSound" />
    /// <seealso cref="NumPlaying" />
    public int NumSounds => GetNumSounds();

    /// <summary>
    ///     Retrieves the number of currently playing Channels for the SoundGroup.
    /// </summary>
    /// <seealso cref="NumSounds" />
    /// <seealso cref="Stop" />
    public int NumPlaying => GetNumPlaying();

    private int GetNumSounds()
    {
        ThrowIfDisposed();
        int numSounds;
        unsafe
        {
            var result = _handle.GetNumSounds(&numSounds);
            FmodException.ThrowIfFailed(result);
        }

        return numSounds;
    }

    private int GetNumPlaying()
    {
        ThrowIfDisposed();
        int numPlaying;
        unsafe
        {
            var result = _handle.GetNumPlaying(&numPlaying);
            FmodException.ThrowIfFailed(result);
        }

        return numPlaying;
    }

    /// <summary>
    ///     Retrieves a sound.
    /// </summary>
    /// <param name="index">
    ///     Index of the sound within the sound group.
    /// </param>
    /// <returns>
    ///     Sound object. (<see cref="FmodSound" />)
    /// </returns>
    /// <seealso cref="NumSounds" />
    public FmodSound GetSound(int index)
    {
        ThrowIfDisposed();
        Fmod.Sound soundHandle;
        unsafe
        {
            var result = _handle.GetSound(index, &soundHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSound(soundHandle, false);
    }

    /// <summary>
    ///     Retrieves an array of all sounds in this sound group.
    /// </summary>
    /// <returns>
    ///     An array of <see cref="FmodSound" /> objects in this sound group.
    /// </returns>
    /// <seealso cref="GetSound" />
    /// <seealso cref="NumSounds" />
    public FmodSound[] GetSounds()
    {
        var count = NumSounds;
        if (count <= 0) return [];

        var sounds = new FmodSound[count];
        for (var i = 0; i < count; i++) sounds[i] = GetSound(i);

        return sounds;
    }

    /// <summary>
    ///     Stops all sounds within this SoundGroup.
    /// </summary>
    /// <seealso cref="NumPlaying" />
    public void Stop()
    {
        ThrowIfDisposed();
        var result = _handle.Stop();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region General

    /// <summary>
    ///     Retrieves the name of the sound group.
    /// </summary>
    public string Name => GetName();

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

    private string GetName()
    {
        ThrowIfDisposed();
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(256);
        try
        {
            unsafe
            {
                fixed (sbyte* pBuf = buffer)
                {
                    var result = _handle.GetName(pBuf, buffer.Length);
                    FmodException.ThrowIfFailed(result);
                    var len = 0;
                    while (len < buffer.Length && pBuf[len] != 0) len++;
                    return new string(pBuf, 0, len, Encoding.UTF8);
                }
            }
        }
        finally
        {
            pool.Return(buffer);
        }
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
        void* userData;
        var result = _handle.GetUserData(&userData);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)userData;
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
        Fmod.System sysHandle;
        unsafe
        {
            var result = _handle.GetSystemObject(&sysHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSystem(sysHandle, false);
    }

    #endregion
}