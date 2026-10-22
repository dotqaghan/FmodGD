using System;
using System.Buffers;
using System.Text;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     Container for sample data that can be played on a <see cref="FmodChannel" />.
/// </summary>
/// <remarks>
///     <para>
///         Wrapper around <see cref="Fmod.Sound" />.
///     </para>
/// </remarks>
public class FmodSound : FmodResource
{
    private Fmod.Sound _handle;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.Sound" /> handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD Sound struct handle.
    /// </param>
    /// <param name="owner">
    ///     If true, this instance will release the native handle when disposed.
    /// </param>
    public FmodSound(Fmod.Sound handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.Sound" /> struct.
    /// </summary>
    public Fmod.Sound Native => _handle;

    public static implicit operator Fmod.Sound(FmodSound? sound)
    {
        sound?.ThrowIfDisposed();
        return sound?._handle ?? default;
    }

    #region Format information

    /// <summary>
    ///     Retrieves the name of a sound.
    /// </summary>
    public string Name => GetName();

    /// <summary>
    ///     Returns format information about the sound.
    /// </summary>
    /// <returns>
    ///     A tuple containing the type of sound, sound format, number of channels, and number of bits per sample.
    /// </returns>
    /// <seealso cref="Fmod.SoundType" />
    /// <seealso cref="Fmod.SoundFormat" />
    public (Fmod.SoundType Type, Fmod.SoundFormat Format, int Channels, int Bits) Format => GetFormat();

    /// <summary>
    ///     Retrieves the number of metadata tags.
    /// </summary>
    /// <returns>
    ///     A tuple containing the total number of tags and the number of tags updated since this function was last called.
    /// </returns>
    /// <seealso cref="GetTag" />
    /// <seealso cref="Fmod.Tag" />
    public (int NumTags, int NumTagsUpdated) NumTags => GetNumTags();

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

    private (Fmod.SoundType Type, Fmod.SoundFormat Format, int Channels, int Bits) GetFormat()
    {
        ThrowIfDisposed();
        Fmod.SoundType type;
        Fmod.SoundFormat format;
        int channels;
        int bits;
        unsafe
        {
            var result = _handle.GetFormat(&type, &format, &channels, &bits);
            FmodException.ThrowIfFailed(result);
        }

        return (type, format, channels, bits);
    }

    private (int NumTags, int NumTagsUpdated) GetNumTags()
    {
        ThrowIfDisposed();
        int numTags;
        int numTagsUpdated;
        unsafe
        {
            var result = _handle.GetNumTags(&numTags, &numTagsUpdated);
            FmodException.ThrowIfFailed(result);
        }

        return (numTags, numTagsUpdated);
    }

    /// <summary>
    ///     Retrieves the length using the specified time unit.
    /// </summary>
    /// <param name="lengthType">
    ///     Time unit type. (<see cref="Fmod.TimeUnit" />)
    /// </param>
    /// <returns>
    ///     Length of the sound.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         A sound created with the <see cref="Fmod.Mode.CreateSample" /> flag will calculate its length upon creation, so
    ///         this function will return immediately. A sound created with the <see cref="Fmod.Mode.CreateStream" /> flag may
    ///         have to seek to determine the length, which may take some time.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Fmod.TimeUnit" />
    public uint GetLength(Fmod.TimeUnit lengthType = Fmod.TimeUnit.Ms)
    {
        ThrowIfDisposed();
        uint len;
        unsafe
        {
            var result = _handle.GetLength(&len, lengthType);
            FmodException.ThrowIfFailed(result);
        }

        return len;
    }

    /// <summary>
    ///     Retrieves a metadata tag.
    /// </summary>
    /// <param name="name">
    ///     Tag name. Specify null to ignore name matching and use index only.
    /// </param>
    /// <param name="index">
    ///     Tag index. If <paramref name="name" /> is specified, this is the index of the tag with that name.
    /// </param>
    /// <returns>
    ///     Tag data. (<see cref="Fmod.Tag" />)
    /// </returns>
    /// <seealso cref="NumTags" />
    /// <seealso cref="Fmod.Tag" />
    public Fmod.Tag GetTag(string? name, int index)
    {
        ThrowIfDisposed();
        Fmod.Tag tag;
        using var nativeName = new FmodString(name);
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.GetTag(name != null ? pName : null, index, &tag);
                FmodException.ThrowIfFailed(result);
            }
        }

        return tag;
    }

    #endregion

    #region Defaults when played

    /// <summary>
    ///     The angles and attenuation levels of a 3D cone shape, for simulated occlusion which is based on direction.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When a 3D sound is played, these settings will be applied to the <see cref="FmodChannel" /> by default.
    ///     </para>
    /// </remarks>
    /// <seealso cref="MinMaxDistance3D" />
    public (float InsideConeAngle, float OutsideConeAngle, float OutsideVolume) ConeSettings3D
    {
        get => Get3DConeSettings();
        set => Set3DConeSettings(value.InsideConeAngle, value.OutsideConeAngle, value.OutsideVolume);
    }

    /// <summary>
    ///     The minimum and maximum audible distance for a 3D sound.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When a 3D sound is played, these settings will be applied to the <see cref="FmodChannel" /> by default.
    ///     </para>
    /// </remarks>
    /// <seealso cref="ConeSettings3D" />
    /// <seealso cref="CustomRolloff3D" />
    public (float Min, float Max) MinMaxDistance3D
    {
        get => Get3DMinMaxDistance();
        set => Set3DMinMaxDistance(value.Min, value.Max);
    }

    /// <summary>
    ///     The custom roll-off shape for 3D distance attenuation.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When a 3D sound is played, these settings will be applied to the <see cref="FmodChannel" /> by default.
    ///     </para>
    /// </remarks>
    /// <seealso cref="MinMaxDistance3D" />
    public Fmod.Vector[] CustomRolloff3D
    {
        get => Get3DCustomRolloff();
        set => Set3DCustomRolloff(value);
    }

    /// <summary>
    ///     A sound's default playback attributes.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When a sound is played, these settings will be applied to the <see cref="FmodChannel" /> by default.
    ///     </para>
    /// </remarks>
    public (float Frequency, int Priority) Defaults
    {
        get => GetDefaults();
        set => SetDefaults(value.Frequency, value.Priority);
    }

    /// <summary>
    ///     The mode bits of a sound.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When a sound is played, these settings will be applied to the <see cref="FmodChannel" /> by default.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Fmod.Mode" />
    public Fmod.Mode Mode
    {
        get => GetMode();
        set => SetMode(value);
    }

    /// <summary>
    ///     The number of times the sound loops before stopping if the playback mode is set to looping.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When a sound is played, this setting will be applied to the <see cref="FmodChannel" /> by default.
    ///     </para>
    /// </remarks>
    /// <seealso cref="Mode" />
    /// <seealso cref="SetLoopPoints" />
    /// <seealso cref="GetLoopPoints" />
    public int LoopCount
    {
        get => GetLoopCount();
        set => SetLoopCount(value);
    }

    private void Set3DConeSettings(float insideConeAngle, float outsideConeAngle, float outsideVolume)
    {
        ThrowIfDisposed();
        var result = _handle.Set3DConeSettings(insideConeAngle, outsideConeAngle, outsideVolume);
        FmodException.ThrowIfFailed(result);
    }

    private (float InsideConeAngle, float OutsideConeAngle, float OutsideVolume) Get3DConeSettings()
    {
        ThrowIfDisposed();
        float inside;
        float outside;
        float volume;
        unsafe
        {
            var result = _handle.Get3DConeSettings(&inside, &outside, &volume);
            FmodException.ThrowIfFailed(result);
        }

        return (inside, outside, volume);
    }

    private void Set3DCustomRolloff(ReadOnlySpan<Fmod.Vector> points)
    {
        ThrowIfDisposed();
        if (points.Length == 0)
        {
            unsafe
            {
                var result = _handle.Set3DCustomRolloff(null, 0);
                FmodException.ThrowIfFailed(result);
            }

            return;
        }

        unsafe
        {
            fixed (Fmod.Vector* pPoints = points)
            {
                var result = _handle.Set3DCustomRolloff(pPoints, points.Length);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    private Fmod.Vector[] Get3DCustomRolloff()
    {
        ThrowIfDisposed();
        unsafe
        {
            Fmod.Vector* pPoints;
            int numPoints;
            var result = _handle.Get3DCustomRolloff(&pPoints, &numPoints);
            FmodException.ThrowIfFailed(result);
            if (numPoints <= 0 || pPoints == null)
                return [];

            var arr = new Fmod.Vector[numPoints];
            fixed (Fmod.Vector* pArr = arr)
            {
                Buffer.MemoryCopy(pPoints, pArr, numPoints * sizeof(Fmod.Vector), numPoints * sizeof(Fmod.Vector));
            }

            return arr;
        }
    }

    private void Set3DMinMaxDistance(float min, float max)
    {
        ThrowIfDisposed();
        var result = _handle.Set3DMinMaxDistance(min, max);
        FmodException.ThrowIfFailed(result);
    }

    private (float Min, float Max) Get3DMinMaxDistance()
    {
        ThrowIfDisposed();
        float min;
        float max;
        unsafe
        {
            var result = _handle.Get3DMinMaxDistance(&min, &max);
            FmodException.ThrowIfFailed(result);
        }

        return (min, max);
    }

    private void SetDefaults(float frequency, int priority)
    {
        ThrowIfDisposed();
        var result = _handle.SetDefaults(frequency, priority);
        FmodException.ThrowIfFailed(result);
    }

    private (float Frequency, int Priority) GetDefaults()
    {
        ThrowIfDisposed();
        float frequency;
        int priority;
        unsafe
        {
            var result = _handle.GetDefaults(&frequency, &priority);
            FmodException.ThrowIfFailed(result);
        }

        return (frequency, priority);
    }

    private void SetMode(Fmod.Mode mode)
    {
        ThrowIfDisposed();
        var result = _handle.SetMode(mode);
        FmodException.ThrowIfFailed(result);
    }

    private Fmod.Mode GetMode()
    {
        ThrowIfDisposed();
        Fmod.Mode mode;
        unsafe
        {
            var result = _handle.GetMode(&mode);
            FmodException.ThrowIfFailed(result);
        }

        return mode;
    }

    private void SetLoopCount(int loopCount)
    {
        ThrowIfDisposed();
        var result = _handle.SetLoopCount(loopCount);
        FmodException.ThrowIfFailed(result);
    }

    private int GetLoopCount()
    {
        ThrowIfDisposed();
        int loopCount;
        unsafe
        {
            var result = _handle.GetLoopCount(&loopCount);
            FmodException.ThrowIfFailed(result);
        }

        return loopCount;
    }

    /// <summary>
    ///     Sets the loop points within a sound.
    /// </summary>
    /// <param name="loopStart">
    ///     The loop start point.
    /// </param>
    /// <param name="loopStartType">
    ///     The time unit for <paramref name="loopStart" />. (<see cref="Fmod.TimeUnit" />)
    /// </param>
    /// <param name="loopEnd">
    ///     The loop end point.
    /// </param>
    /// <param name="loopEndType">
    ///     The time unit for <paramref name="loopEnd" />. (<see cref="Fmod.TimeUnit" />)
    /// </param>
    /// <remarks>
    ///         When a sound is played, these settings will be applied to the <see cref="FmodChannel" /> by default.
    /// </remarks>
    /// <seealso cref="GetLoopPoints" />
    /// <seealso cref="LoopCount" />
    /// <seealso cref="Mode" />
    public void SetLoopPoints(uint loopStart, Fmod.TimeUnit loopStartType, uint loopEnd, Fmod.TimeUnit loopEndType)
    {
        ThrowIfDisposed();
        var result = _handle.SetLoopPoints(loopStart, loopStartType, loopEnd, loopEndType);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the loop points for a sound.
    /// </summary>
    /// <param name="loopStartType">
    ///     The time unit for loop start point. (<see cref="Fmod.TimeUnit" />)
    /// </param>
    /// <param name="loopEndType">
    ///     The time unit for loop end point. (<see cref="Fmod.TimeUnit" />)
    /// </param>
    /// <returns>
    ///     A tuple containing the loop start point and loop end point.
    /// </returns>
    /// <seealso cref="SetLoopPoints" />
    /// <seealso cref="LoopCount" />
    /// <seealso cref="Mode" />
    public (uint LoopStart, uint LoopEnd) GetLoopPoints(Fmod.TimeUnit loopStartType, Fmod.TimeUnit loopEndType)
    {
        ThrowIfDisposed();
        uint start;
        uint end;
        unsafe
        {
            var result = _handle.GetLoopPoints(&start, loopStartType, &end, loopEndType);
            FmodException.ThrowIfFailed(result);
        }

        return (start, end);
    }

    #endregion

    #region Relationship management

    /// <summary>
    ///     Moves the sound from its existing SoundGroup to the specified sound group, or retrieves its current sound group.
    /// </summary>
    /// <seealso cref="SoundGroup" />
    public FmodSoundGroup SoundGroup
    {
        get => GetSoundGroup();
        set => SetSoundGroup(value);
    }

    /// <summary>
    ///     Retrieves the number of subsounds stored within a sound.
    /// </summary>
    /// <seealso cref="GetSubsound" />
    /// <seealso cref="SubsoundParent" />
    public int NumSubsounds => GetNumSubsounds();

    /// <summary>
    ///     Retrieves the parent Sound object that contains this subsound.
    /// </summary>
    /// <seealso cref="GetSubsound" />
    /// <seealso cref="NumSubsounds" />
    public FmodSound? SubsoundParent => GetSubsoundParent();

    private void SetSoundGroup(FmodSoundGroup soundGroup)
    {
        ThrowIfDisposed();
        var result = _handle.SetSoundGroup(soundGroup.Native);
        FmodException.ThrowIfFailed(result);
    }

    private FmodSoundGroup GetSoundGroup()
    {
        ThrowIfDisposed();
        Fmod.SoundGroup grp;
        unsafe
        {
            var result = _handle.GetSoundGroup(&grp);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodSoundGroup(grp, false);
    }

    private int GetNumSubsounds()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _handle.GetNumSubsounds(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    private unsafe FmodSound? GetSubsoundParent()
    {
        ThrowIfDisposed();
        Fmod.Sound parentHandle = default;
        var result = _handle.GetSubsoundParent(&parentHandle);
        FmodException.ThrowIfFailed(result);

        return parentHandle.Handle != null ? new FmodSound(parentHandle, false) : null;
    }

    /// <summary>
    ///     Retrieves a handle to a Sound object that is contained within the parent sound.
    /// </summary>
    /// <param name="index">
    ///     Index of the subsound to retrieve.
    /// </param>
    /// <returns>
    ///     The subsound. (<see cref="FmodSound" />)
    /// </returns>
    /// <remarks>
    ///         Subsound lifetimes are tied to the parent sound, so the returned instance will not release the underlying
    ///         handle on dispose.
    /// </remarks>
    /// <seealso cref="NumSubsounds" />
    /// <seealso cref="SubsoundParent" />
    public unsafe FmodSound GetSubsound(int index)
    {
        ThrowIfDisposed();
        Fmod.Sound soundHandle = default;
        var result = _handle.GetSubsound(index, &soundHandle);
        FmodException.ThrowIfFailed(result);

        return new FmodSound(soundHandle, false);
    }

    #endregion

    #region Data reading

    /// <summary>
    ///     Retrieves the state a sound is in after being opened with the non-blocking flag, or the current state of the
    ///     streaming buffer.
    /// </summary>
    /// <seealso cref="Fmod.OpenState" />
    public (Fmod.OpenState OpenState, uint PercentBuffered, bool Starving, bool DiskBusy) OpenState => GetOpenState();

    private (Fmod.OpenState OpenState, uint PercentBuffered, bool Starving, bool DiskBusy) GetOpenState()
    {
        ThrowIfDisposed();
        Fmod.OpenState openState;
        uint percentBuffered;
        bool starving;
        bool diskBusy;
        unsafe
        {
            var result = _handle.GetOpenState(&openState, &percentBuffered, &starving, &diskBusy);
            FmodException.ThrowIfFailed(result);
        }

        return (openState, percentBuffered, starving, diskBusy);
    }

    /// <summary>
    ///     Reads data from an opened sound to a specified buffer, using FMOD's internal codecs.
    /// </summary>
    /// <param name="buffer">
    ///     Memory destination for the sound data.
    /// </param>
    /// <param name="length">
    ///     Bytes to read.
    /// </param>
    /// <returns>
    ///     Bytes read.
    /// </returns>
    /// <seealso cref="SeekData" />
    public unsafe uint ReadData(IntPtr buffer, uint length)
    {
        ThrowIfDisposed();
        uint read;
        var result = _handle.ReadData((void*)buffer, length, &read);
        FmodException.ThrowIfFailed(result);
        return read;
    }

    /// <summary>
    ///     Seeks a sound for use with data reading, using FMOD's internal codecs.
    /// </summary>
    /// <param name="pcm">
    ///     Offset in PCM samples to seek to.
    /// </param>
    /// <seealso cref="ReadData" />
    public void SeekData(uint pcm)
    {
        ThrowIfDisposed();
        var result = _handle.SeekData(pcm);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Gives access to a portion or all the sample data of a sound for direct manipulation.
    /// </summary>
    /// <param name="offset">
    ///     Offset in bytes to the position you want to lock in the sample buffer.
    /// </param>
    /// <param name="length">
    ///     Number of bytes you want to lock in the sample buffer.
    /// </param>
    /// <returns>
    ///     A tuple containing pointers and lengths for the locked sample data blocks.
    /// </returns>
    /// <seealso cref="Unlock" />
    public (IntPtr Ptr1, IntPtr Ptr2, uint Len1, uint Len2) Lock(uint offset, uint length)
    {
        ThrowIfDisposed();
        unsafe
        {
            void* ptr1, ptr2 = null;
            uint len1 = 0, len2 = 0;
            var result = _handle.Lock(offset, length, &ptr1, &ptr2, &len1, &len2);
            FmodException.ThrowIfFailed(result);
            return ((IntPtr)ptr1, (IntPtr)ptr2, len1, len2);
        }
    }

    /// <summary>
    ///     Finalizes a previous sample data lock and submits it back to the Sound object.
    /// </summary>
    /// <param name="ptr1">
    ///     Pointer to the first locked block of sample data from <see cref="Lock" />.
    /// </param>
    /// <param name="ptr2">
    ///     Pointer to the second locked block of sample data from <see cref="Lock" />.
    /// </param>
    /// <param name="len1">
    ///     Length of the first locked block of sample data in bytes.
    /// </param>
    /// <param name="len2">
    ///     Length of the second locked block of sample data in bytes.
    /// </param>
    /// <seealso cref="Lock" />
    public void Unlock(IntPtr ptr1, IntPtr ptr2, uint len1, uint len2)
    {
        ThrowIfDisposed();
        unsafe
        {
            var result = _handle.Unlock((void*)ptr1, (void*)ptr2, len1, len2);
            FmodException.ThrowIfFailed(result);
        }
    }

    #endregion

    #region Music

    /// <summary>
    ///     Gets the number of music channels inside a MOD/S3M/XM/IT/MIDI file.
    /// </summary>
    /// <seealso cref="GetMusicChannelVolume" />
    /// <seealso cref="SetMusicChannelVolume" />
    public int MusicNumChannels => GetMusicNumChannels();

    /// <summary>
    ///     The relative speed of MOD/S3M/XM/IT/MIDI music.
    /// </summary>
    /// <remarks>
    ///         Default is 1.0. 0.5 is half speed, 2.0 is double speed.
    /// </remarks>
    public float MusicSpeed
    {
        get => GetMusicSpeed();
        set => SetMusicSpeed(value);
    }

    private int GetMusicNumChannels()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _handle.GetMusicNumChannels(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    private void SetMusicSpeed(float speed)
    {
        ThrowIfDisposed();
        var result = _handle.SetMusicSpeed(speed);
        FmodException.ThrowIfFailed(result);
    }

    private float GetMusicSpeed()
    {
        ThrowIfDisposed();
        float speed;
        unsafe
        {
            var result = _handle.GetMusicSpeed(&speed);
            FmodException.ThrowIfFailed(result);
        }

        return speed;
    }

    /// <summary>
    ///     Sets the volume of a MOD/S3M/XM/IT/MIDI music channel volume.
    /// </summary>
    /// <param name="channel">
    ///     MOD/S3M/XM/IT/MIDI music subchannel to set the volume for.
    /// </param>
    /// <param name="volume">
    ///     Volume of the channel from 0.0 to 1.0. Default is 1.0.
    /// </param>
    /// <seealso cref="GetMusicChannelVolume" />
    /// <seealso cref="MusicNumChannels" />
    public void SetMusicChannelVolume(int channel, float volume)
    {
        ThrowIfDisposed();
        var result = _handle.SetMusicChannelVolume(channel, volume);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the volume of a MOD/S3M/XM/IT/MIDI music channel volume.
    /// </summary>
    /// <param name="channel">
    ///     MOD/S3M/XM/IT/MIDI music subchannel to retrieve the volume for.
    /// </param>
    /// <returns>
    ///     Volume of the channel from 0.0 to 1.0.
    /// </returns>
    /// <seealso cref="SetMusicChannelVolume" />
    /// <seealso cref="MusicNumChannels" />
    public float GetMusicChannelVolume(int channel)
    {
        ThrowIfDisposed();
        float vol;
        unsafe
        {
            var result = _handle.GetMusicChannelVolume(channel, &vol);
            FmodException.ThrowIfFailed(result);
        }

        return vol;
    }

    #endregion

    #region Synchronization / markers

    /// <summary>
    ///     Retrieves the number of sync points stored within a sound.
    /// </summary>
    /// <seealso cref="GetSyncPoint" />
    /// <seealso cref="GetSyncPointInfo" />
    /// <seealso cref="AddSyncPoint" />
    /// <seealso cref="DeleteSyncPoint" />
    public int NumSyncPoints => GetNumSyncPoints();

    private int GetNumSyncPoints()
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _handle.GetNumSyncPoints(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Retrieve a sync point.
    /// </summary>
    /// <param name="index">
    ///     Index of the sync point.
    /// </param>
    /// <returns>
    ///     Sync point handle. (<see cref="Fmod.SyncPoint" />)
    /// </returns>
    /// <seealso cref="NumSyncPoints" />
    /// <seealso cref="GetSyncPointInfo" />
    /// <seealso cref="AddSyncPoint" />
    /// <seealso cref="DeleteSyncPoint" />
    public Fmod.SyncPoint GetSyncPoint(int index)
    {
        ThrowIfDisposed();
        Fmod.SyncPoint pt;
        unsafe
        {
            var result = _handle.GetSyncPoint(index, &pt);
            FmodException.ThrowIfFailed(result);
        }

        return pt;
    }

    /// <summary>
    ///     Retrieves information on an embedded sync point.
    /// </summary>
    /// <param name="point">
    ///     Sync point.
    /// </param>
    /// <param name="offsetType">
    ///     Time unit type.
    /// </param>
    /// <returns>
    ///     A tuple containing the name of the sync point and its offset in the specified time unit.
    /// </returns>
    /// <seealso cref="GetSyncPoint" />
    /// <seealso cref="AddSyncPoint" />
    /// <seealso cref="DeleteSyncPoint" />
    public (string Name, uint Offset) GetSyncPointInfo(Fmod.SyncPoint point, Fmod.TimeUnit offsetType)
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
                    uint offset;
                    var result = _handle.GetSyncPointInfo(point, pBuf, buffer.Length, &offset, offsetType);
                    FmodException.ThrowIfFailed(result);
                    var len = 0;
                    while (len < buffer.Length && pBuf[len] != 0) len++;
                    return (new string(pBuf, 0, len, Encoding.UTF8), offset);
                }
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    /// <summary>
    ///     Adds a sync point at a specific time within the sound.
    /// </summary>
    /// <param name="offset">
    ///     Offset value.
    /// </param>
    /// <param name="offsetType">
    ///     Offset unit type. (<see cref="Fmod.TimeUnit" />)
    /// </param>
    /// <param name="name">
    ///     Sync point name.
    /// </param>
    /// <returns>
    ///     Sync point. (<see cref="Fmod.SyncPoint" />)
    /// </returns>
    /// <seealso cref="GetSyncPoint" />
    /// <seealso cref="GetSyncPointInfo" />
    /// <seealso cref="DeleteSyncPoint" />
    /// <seealso cref="NumSyncPoints" />
    public Fmod.SyncPoint AddSyncPoint(uint offset, Fmod.TimeUnit offsetType, string name)
    {
        ThrowIfDisposed();
        Fmod.SyncPoint pt;
        using var nativeName = new FmodString(name);
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.AddSyncPoint(offset, offsetType, pName, &pt);
                FmodException.ThrowIfFailed(result);
            }
        }

        return pt;
    }

    /// <summary>
    ///     Deletes a sync point within the sound.
    /// </summary>
    /// <param name="point">
    ///     Sync point. (<see cref="Fmod.SyncPoint" />)
    /// </param>
    /// <seealso cref="AddSyncPoint" />
    /// <seealso cref="GetSyncPoint" />
    /// <seealso cref="NumSyncPoints" />
    public void DeleteSyncPoint(Fmod.SyncPoint point)
    {
        ThrowIfDisposed();
        var result = _handle.DeleteSyncPoint(point);
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region General

    /// <summary>
    ///     A user value associated with this object.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This property allows arbitrary user data to be attached to or retrieved from this object.
    ///     </para>
    /// </remarks>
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

    /// <summary>
    ///     Frees a sound object.
    /// </summary>
    protected override unsafe void ReleaseNative()
    {
        if (_handle.Handle == null) return;
        var result = _handle.Release();
        FmodException.ThrowIfFailed(result);
        _handle = default;
    }
}