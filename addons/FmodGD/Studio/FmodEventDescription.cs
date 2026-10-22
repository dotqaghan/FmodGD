using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Addons.FmodGD.Core;
using Addons.FmodGD.Interop;

namespace Addons.FmodGD.Studio;

/// <summary>
///     Managed callback signature for event instance notifications.
/// </summary>
/// <param name="type">The type of callback being triggered.</param>
/// <param name="instance">The <see cref="FmodEventInstance" /> that triggered the callback.</param>
/// <param name="parameters">Pointer to callback-specific parameter data.</param>
/// <returns><see cref="Fmod.Result.Ok" /> on success, or an appropriate error code.</returns>
public delegate Fmod.Result EventCallback(Fmod.Studio.EventCallbackType type, FmodEventInstance instance,
    IntPtr parameters);

/// <summary>
///     The description for an FMOD Studio event.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.Studio.EventDescription" />.
/// </remarks>
public class FmodEventDescription : IEquatable<FmodEventDescription>
{
    private static readonly ConcurrentDictionary<IntPtr, FmodEventDescription> _descriptionRegistry = new();

    private readonly Fmod.Studio.EventDescription _handle;

    private EventCallback? _managedCallback;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.Studio.EventDescription" /> handle.
    /// </summary>
    /// <param name="handle">Underlying FMOD Studio EventDescription struct handle.</param>
    public FmodEventDescription(Fmod.Studio.EventDescription handle)
    {
        _handle = handle;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.Studio.EventDescription" /> struct.
    /// </summary>
    public Fmod.Studio.EventDescription Native => _handle;

    public bool Equals(FmodEventDescription? other)
    {
        if (ReferenceEquals(null, other)) return false;
        if (ReferenceEquals(this, other)) return true;
        return _handle == other._handle;
    }

    public override bool Equals(object? obj) => Equals(obj as FmodEventDescription);

    public override int GetHashCode() => _handle.GetHashCode();

    public static bool operator ==(FmodEventDescription? left, FmodEventDescription? right) => Equals(left, right);

    public static bool operator !=(FmodEventDescription? left, FmodEventDescription? right) => !Equals(left, right);

    public static implicit operator Fmod.Studio.EventDescription(FmodEventDescription? description)
    {
        return description?._handle ?? default;
    }

    #region Instances

    /// <summary>
    ///     Retrieves the number of instances.
    /// </summary>
    /// <returns>
    ///     Number of active instances.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="GetInstanceList" /> to enumerate the instances of this event.
    /// </remarks>
    public int InstanceCount => GetInstanceCount();

    private int GetInstanceCount()
    {
        int count;
        unsafe
        {
            var result = _handle.GetInstanceCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Creates a playable instance.
    /// </summary>
    /// <returns>
    ///     The newly created <see cref="FmodEventInstance" /> object.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         When an event instance is created, any required non-streaming sample data is loaded asynchronously.
    ///     </para>
    ///     <para>
    ///         Use <see cref="SampleLoadingState" /> to check the loading status.
    ///     </para>
    ///     <para>
    ///         Sample data can be loaded ahead of time with <see cref="LoadSampleData" /> or
    ///         <see cref="FmodBank.LoadSampleData" />. See Sample Data Loading for more information.
    ///     </para>
    /// </remarks>
    public FmodEventInstance CreateInstance()
    {
        Fmod.Studio.EventInstance instHandle = default;
        unsafe
        {
            var result = _handle.CreateInstance(&instHandle);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodEventInstance(instHandle);
    }

    /// <summary>
    ///     Retrieves a list of the instances.
    /// </summary>
    /// <returns>
    ///     Array of active <see cref="FmodEventInstance" /> objects.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         This function returns a maximum of <c>capacity</c> instances. If more than <c>capacity</c> instances have been
    ///         created then additional instances will be silently ignored.
    ///     </para>
    ///     <para>
    ///         May be used in conjunction with <see cref="InstanceCount" /> to enumerate the instances of this event.
    ///     </para>
    /// </remarks>
    public FmodEventInstance[] GetInstanceList()
    {
        var count = InstanceCount;
        if (count <= 0) return [];

        var rawArray = new Fmod.Studio.EventInstance[count];
        int actualCount;
        unsafe
        {
            fixed (Fmod.Studio.EventInstance* pArray = rawArray)
            {
                var result = _handle.GetInstanceList(pArray, count, &actualCount);
                FmodException.ThrowIfFailed(result);
            }
        }

        var instances = new FmodEventInstance[actualCount];
        for (var i = 0; i < actualCount; i++)
            instances[i] = new FmodEventInstance(rawArray[i], false);

        return instances;
    }

    /// <summary>
    ///     Releases all instances.
    /// </summary>
    /// <remarks>
    ///     This function immediately stops and releases all instances of the event.
    /// </remarks>
    public void ReleaseAllInstances()
    {
        var result = _handle.ReleaseAllInstances();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Sample Data

    /// <summary>
    ///     Retrieves the sample data loading state.
    /// </summary>
    /// <returns>
    ///     Sample loading state.
    /// </returns>
    /// <remarks>
    ///     If the event is invalid, then the state is set to <see cref="Fmod.Studio.LoadingState.Unloaded" /> and this
    ///     function returns
    ///     <see cref="Fmod.Result.ErrInvalidHandle" />.
    /// </remarks>
    /// <seealso cref="LoadSampleData" />
    /// <seealso cref="FmodBank.LoadSampleData" />
    /// <seealso cref="CreateInstance" />
    public Fmod.Studio.LoadingState SampleLoadingState => GetSampleLoadingState();

    private Fmod.Studio.LoadingState GetSampleLoadingState()
    {
        Fmod.Studio.LoadingState state;
        unsafe
        {
            var result = _handle.GetSampleLoadingState(&state);
            FmodException.ThrowIfFailed(result);
        }

        return state;
    }

    /// <summary>
    ///     Loads non-streaming sample data used by the event.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function will load all non-streaming sample data required by the event and any referenced events.
    ///     </para>
    ///     <para>
    ///         Sample data is loaded asynchronously, <see cref="SampleLoadingState" /> may be used to poll the loading state.
    ///     </para>
    /// </remarks>
    /// <seealso cref="UnloadSampleData" />
    public void LoadSampleData()
    {
        var result = _handle.LoadSampleData();
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Unloads all non-streaming sample data.
    /// </summary>
    /// <remarks>
    ///     Sample data will not be unloaded until all instances of the event are released.
    /// </remarks>
    /// <seealso cref="LoadSampleData" />
    public void UnloadSampleData()
    {
        var result = _handle.UnloadSampleData();
        FmodException.ThrowIfFailed(result);
    }

    #endregion

    #region Parameters

    /// <summary>
    ///     Retrieves the number of parameters in the event.
    /// </summary>
    /// <returns>
    ///     Number of parameters exposed by the event.
    /// </returns>
    /// <remarks>
    ///     May be used in conjunction with <see cref="GetParameterDescriptionByIndex" /> to enumerate event parameters.
    /// </remarks>
    public int ParameterDescriptionCount => GetParameterDescriptionCount();

    private int GetParameterDescriptionCount()
    {
        int count;
        unsafe
        {
            var result = _handle.GetParameterDescriptionCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Retrieves an event parameter description by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <returns>
    ///     Parameter description structure (<see cref="FmodParameterDescription" />).
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         May be used in combination with <see cref="ParameterDescriptionCount" /> to enumerate event parameters.
    ///     </para>
    ///     <para>
    ///         The order of parameters is not necessarily the same as what is shown in the FMOD Studio event editor.
    ///     </para>
    /// </remarks>
    public FmodParameterDescription GetParameterDescriptionByIndex(int index)
    {
        Fmod.Studio.ParameterDescription desc;
        unsafe
        {
            var result = _handle.GetParameterDescriptionByIndex(index, &desc);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodParameterDescription(desc);
    }

    /// <summary>
    ///     Retrieves an event parameter description by name, including the path if needed.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive).
    /// </param>
    /// <returns>
    ///     Parameter description structure (<see cref="FmodParameterDescription" />).
    /// </returns>
    public FmodParameterDescription GetParameterDescriptionByName(string name)
    {
        using var nativeName = new FmodString(name);
        Fmod.Studio.ParameterDescription desc;
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.GetParameterDescriptionByName(pName, &desc);
                FmodException.ThrowIfFailed(result);
            }
        }

        return new FmodParameterDescription(desc);
    }

    /// <summary>
    ///     Retrieves an event parameter description by id.
    /// </summary>
    /// <param name="id">
    ///     Parameter id. (<see cref="Fmod.Studio.ParameterId" />)
    /// </param>
    /// <returns>
    ///     Parameter description structure (<see cref="FmodParameterDescription" />).
    /// </returns>
    public FmodParameterDescription GetParameterDescriptionById(Fmod.Studio.ParameterId id)
    {
        Fmod.Studio.ParameterDescription desc;
        unsafe
        {
            var result = _handle.GetParameterDescriptionById(id, &desc);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodParameterDescription(desc);
    }

    /// <summary>
    ///     Retrieves an event parameter label by index.
    /// </summary>
    /// <param name="index">
    ///     Parameter index.
    /// </param>
    /// <param name="labelIndex">
    ///     Label index to retrieve. Range: [0, FMOD_STUDIO_PARAMETER_DESCRIPTION::maximum].
    /// </param>
    /// <returns>
    ///     Parameter label name.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         May be used in combination with <see cref="ParameterDescriptionCount" /> to enumerate event parameters.
    ///     </para>
    ///     <para>
    ///         The order of parameters is not necessarily the same as what is shown in the FMOD Studio event editor.
    ///     </para>
    /// </remarks>
    public string GetParameterLabelByIndex(int index, int labelIndex)
    {
        var retrieved = 0;
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(32);
        try
        {
            unsafe
            {
                Fmod.Result result;
                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetParameterLabelByIndex(index, labelIndex, pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    pool.Return(buffer);
                    buffer = pool.Rent(retrieved);
                    fixed (sbyte* pBuf = buffer)
                    {
                        result = _handle.GetParameterLabelByIndex(index, labelIndex, pBuf, buffer.Length, &retrieved);
                    }
                }

                FmodException.ThrowIfFailed(result);
                fixed (sbyte* pBuf = buffer)
                {
                    var len = Math.Max(0, retrieved - 1);
                    while (len > 0 && pBuf[len - 1] == 0) len--;
                    return new string(pBuf, 0, len, Encoding.UTF8);
                }
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    /// <summary>
    ///     Retrieves an event parameter label by name, including the path if needed.
    /// </summary>
    /// <param name="name">
    ///     Parameter name, including the path if needed (case-insensitive).
    /// </param>
    /// <param name="labelIndex">
    ///     Label index to retrieve. Range: [0, FMOD_STUDIO_PARAMETER_DESCRIPTION::maximum].
    /// </param>
    /// <returns>
    ///     Parameter label name.
    /// </returns>
    /// <remarks>
    ///     <c>name</c> can be the short name (such as 'Wind') or the full path (such as 'parameter:/Ambience/Wind'). Path
    ///     lookups only succeed if the strings bank has been loaded.
    /// </remarks>
    public string GetParameterLabelByName(string name, int labelIndex)
    {
        using var nativeName = new FmodString(name);
        var retrieved = 0;
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(32);
        try
        {
            unsafe
            {
                Fmod.Result result;
                fixed (sbyte* pName = nativeName.Span)
                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetParameterLabelByName(pName, labelIndex, pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    pool.Return(buffer);
                    buffer = pool.Rent(retrieved);
                    fixed (sbyte* pName = nativeName.Span)
                    fixed (sbyte* pBuf = buffer)
                    {
                        result = _handle.GetParameterLabelByName(pName, labelIndex, pBuf, buffer.Length, &retrieved);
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

    /// <summary>
    ///     Retrieves an event parameter label by ID.
    /// </summary>
    /// <param name="id">
    ///     Parameter ID. (<see cref="Fmod.Studio.ParameterId" />)
    /// </param>
    /// <param name="labelIndex">
    ///     Label index to retrieve. Range: [0, FMOD_STUDIO_PARAMETER_DESCRIPTION::maximum].
    /// </param>
    /// <returns>
    ///     Parameter label name.
    /// </returns>
    public string GetParameterLabelById(Fmod.Studio.ParameterId id, int labelIndex)
    {
        var retrieved = 0;
        var pool = ArrayPool<sbyte>.Shared;
        var buffer = pool.Rent(32);
        try
        {
            unsafe
            {
                Fmod.Result result;
                fixed (sbyte* pBuf = buffer)
                {
                    result = _handle.GetParameterLabelById(id, labelIndex, pBuf, buffer.Length, &retrieved);
                }

                if (result == Fmod.Result.ErrTruncated)
                {
                    pool.Return(buffer);
                    buffer = pool.Rent(retrieved);
                    fixed (sbyte* pBuf = buffer)
                    {
                        result = _handle.GetParameterLabelById(id, labelIndex, pBuf, buffer.Length, &retrieved);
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

    /// <summary>
    ///     Retrieves all label names for a labeled parameter.
    /// </summary>
    public string[] GetParameterLabels(FmodParameterDescription paramDesc)
    {
        if (!paramDesc.IsLabeled) return [];
        var count = (int)paramDesc.Maximum + 1;
        var labels = new string[count];
        for (var i = 0; i < count; i++)
        {
            try
            {
                labels[i] = GetParameterLabelById(paramDesc.Id, i);
            }
            catch
            {
                labels[i] = $"Label {i}";
            }
        }
        return labels;
    }

    /// <summary>
    ///     Retrieves all label names for a labeled parameter by name.
    /// </summary>
    public string[] GetParameterLabels(string name)
    {
        try
        {
            var desc = GetParameterDescriptionByName(name);
            return GetParameterLabels(desc);
        }
        catch
        {
            return [];
        }
    }

    #endregion

    #region User Properties

    /// <summary>
    ///     Retrieves the number of user properties attached to the event.
    /// </summary>
    /// <returns>
    ///     Number of user properties.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         May be used in combination with <see cref="GetUserPropertyByIndex" /> to enumerate event user properties.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetUserProperty" />
    public int UserPropertyCount => GetUserPropertyCount();

    private int GetUserPropertyCount()
    {
        int count;
        unsafe
        {
            var result = _handle.GetUserPropertyCount(&count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Retrieves a user property by index.
    /// </summary>
    /// <param name="index">
    ///     User property index.
    /// </param>
    /// <returns>
    ///     User property structure (<see cref="FmodUserProperty" />).
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         May be used in combination with <see cref="UserPropertyCount" /> to enumerate event user properties.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetUserProperty" />
    public FmodUserProperty GetUserPropertyByIndex(int index)
    {
        Fmod.Studio.UserProperty prop;
        unsafe
        {
            var result = _handle.GetUserPropertyByIndex(index, &prop);
            FmodException.ThrowIfFailed(result);
        }

        return new FmodUserProperty(prop);
    }

    /// <summary>
    ///     Retrieves a user property by name.
    /// </summary>
    /// <param name="name">
    ///     User property name.
    /// </param>
    /// <returns>
    ///     User property structure (<see cref="FmodUserProperty" />).
    /// </returns>
    /// <seealso cref="UserPropertyCount" />
    /// <seealso cref="GetUserPropertyByIndex" />
    public FmodUserProperty GetUserProperty(string name)
    {
        using var nativeName = new FmodString(name);
        Fmod.Studio.UserProperty prop;
        unsafe
        {
            fixed (sbyte* pName = nativeName.Span)
            {
                var result = _handle.GetUserProperty(pName, &prop);
                FmodException.ThrowIfFailed(result);
            }
        }

        return new FmodUserProperty(prop);
    }

    #endregion

    #region Property Queries

    /// <summary>
    ///     Retrieves the length of the timeline.
    /// </summary>
    /// <returns>
    ///     Timeline length in milliseconds.
    /// </returns>
    /// <remarks>
    ///     A timeline's length is the largest of any logic markers, transition lead-outs and the end of any trigger boxes on
    ///     the timeline.
    /// </remarks>
    public int Length => GetLength();

    /// <summary>
    ///     Retrieves the minimum and maximum distances for 3D attenuation.
    /// </summary>
    /// <returns>
    ///     A tuple containing the minimum distance and maximum distance.
    /// </returns>
    public (float Min, float Max) MinMaxDistance => GetMinMaxDistance();

    /// <summary>
    ///     Retrieves the sound size for 3D panning.
    /// </summary>
    /// <returns>
    ///     Sound size for 3D panning.
    /// </returns>
    /// <remarks>
    ///     Retrieves the largest Sound Size value of all Spatializers and 3D Object Spatializers on the event's master
    ///     track. Returns zero if there are no Spatializers or 3D Object Spatializers.
    /// </remarks>
    /// <seealso cref="Is3D" />
    public float SoundSize => GetSoundSize();

    /// <summary>
    ///     Retrieves the event's 3D status.
    /// </summary>
    /// <returns>
    ///     True if the event is 3D, false otherwise.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         An event is considered 3D if any of these conditions are met:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 The event has a Spatializer, 3D Object Spatializer, Scatterer, or a 3rd party spatializer on
    ///                 its master track.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>The event contains an automatic parameter that depends on the event's 3D attributes: Distance</description>
    ///         </item>
    ///         <item>
    ///             <description>Event Cone Angle</description>
    ///         </item>
    ///         <item>
    ///             <description>Event Orientation</description>
    ///         </item>
    ///         <item>
    ///             <description>Direction</description>
    ///         </item>
    ///         <item>
    ///             <description>Elevation</description>
    ///         </item>
    ///         <item>
    ///             <description>Speed</description>
    ///         </item>
    ///         <item>
    ///             <description>Speed (Absolute)</description>
    ///         </item>
    ///     </list>
    ///     <para>
    ///         If the event contains any nested event built to a different bank than the parent event using any version of
    ///         FMOD Studio prior to 2.00.10, and any of the nested events' banks are not loaded, this function may fail to
    ///         correctly determine the event's 3D status.
    ///     </para>
    ///     <para>
    ///         If an event contains a Scatterer, the event is considered 3D regardless of the contents of the Scatterer's
    ///         playlist. This includes cases where the Scatterer instrument's playlist only contains 2D events.
    ///     </para>
    /// </remarks>
    public bool Is3D => Is3DMethod();

    /// <summary>
    ///     Retrieves the event's one-shot status.
    /// </summary>
    /// <returns>
    ///     True if the event is a one-shot, false otherwise.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         An event is considered one-shot if it is guaranteed to terminate without intervention in bounded time after
    ///         being started. Instances of such events can be played in a fire-and-forget fashion by calling
    ///         <see cref="FmodEventInstance.Start" /> immediately followed by <see cref="FmodEventInstance.Release" />.
    ///     </para>
    ///     <para>
    ///         If the event contains any nested event built to a different bank than the parent event, and any of the nested
    ///         events' banks are not loaded, this function may fail to correctly determine the event's one-shot status.
    ///     </para>
    /// </remarks>
    public bool IsOneShot => IsOneShotMethod();

    /// <summary>
    ///     Retrieves the event's snapshot status.
    /// </summary>
    /// <returns>
    ///     True if the event is a snapshot, false otherwise.
    /// </returns>
    public bool IsSnapshot => IsSnapshotMethod();

    /// <summary>
    ///     Retrieves the event's stream status.
    /// </summary>
    /// <returns>
    ///     True if the event is a stream, false otherwise.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         If the event contains any nested event built to a different bank than the parent event, and any of the nested
    ///         events' banks are not loaded, this function may fail to correctly determine the event's stream status.
    ///     </para>
    /// </remarks>
    public bool IsStream => IsStreamMethod();

    /// <summary>
    ///     Retrieves the event's doppler status.
    /// </summary>
    /// <returns>
    ///     True if doppler is enabled, false otherwise.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Note: If the event is in a bank built using any version of FMOD Studio older than 2.01.09, this function
    ///         returns false regardless of the event's doppler state.
    ///     </para>
    /// </remarks>
    public bool IsDopplerEnabled => IsDopplerEnabledMethod();

    /// <summary>
    ///     Retrieves whether the event has any sustain points.
    /// </summary>
    /// <returns>
    ///     True if the event has a sustain point, false otherwise.
    /// </returns>
    public bool HasSustainPoint => HasSustainPointMethod();

    private int GetLength()
    {
        int len;
        unsafe
        {
            var result = _handle.GetLength(&len);
            FmodException.ThrowIfFailed(result);
        }

        return len;
    }

    /// <summary>
    ///     Retrieves the minimum and maximum audible distance for 3D sound.
    /// </summary>
    /// <param name="includeOverrides">
    ///     If true, evaluates distance overrides from spatializer DSPs on the event's master track (FMOD 2.04+).
    /// </param>
    public (float Min, float Max) GetMinMaxDistance(bool includeOverrides = false)
    {
        float min, max;
        unsafe
        {
            var result = _handle.GetMinMaxDistance(&min, &max, includeOverrides);
            FmodException.ThrowIfFailed(result);
        }

        return (min, max);
    }

    private float GetSoundSize()
    {
        float size;
        unsafe
        {
            var result = _handle.GetSoundSize(&size);
            FmodException.ThrowIfFailed(result);
        }

        return size;
    }

    private bool Is3DMethod()
    {
        bool is3D;
        unsafe
        {
            var result = _handle.Is3D(&is3D);
            FmodException.ThrowIfFailed(result);
        }

        return is3D;
    }

    private bool IsOneShotMethod()
    {
        bool oneShot;
        unsafe
        {
            var result = _handle.IsOneshot(&oneShot);
            FmodException.ThrowIfFailed(result);
        }

        return oneShot;
    }

    private bool IsSnapshotMethod()
    {
        bool snapshot;
        unsafe
        {
            var result = _handle.IsSnapshot(&snapshot);
            FmodException.ThrowIfFailed(result);
        }

        return snapshot;
    }

    private bool IsStreamMethod()
    {
        bool isStream;
        unsafe
        {
            var result = _handle.IsStream(&isStream);
            FmodException.ThrowIfFailed(result);
        }

        return isStream;
    }

    private bool IsDopplerEnabledMethod()
    {
        bool doppler;
        unsafe
        {
            var result = _handle.IsDopplerEnabled(&doppler);
            FmodException.ThrowIfFailed(result);
        }

        return doppler;
    }

    private bool HasSustainPointMethod()
    {
        bool sustainPoint;
        unsafe
        {
            var result = _handle.HasSustainPoint(&sustainPoint);
            FmodException.ThrowIfFailed(result);
        }

        return sustainPoint;
    }

    #endregion

    #region Callbacks

    /// <summary>
    ///     Sets the event user data.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This function allows arbitrary user data to be attached to this object. See the User Data section of the
    ///         glossary for an example of how to get and set user data.
    ///     </para>
    /// </remarks>
    /// <seealso cref="UserData" />
    public IntPtr UserData { get => GetUserData(); set => SetUserData(value); }

    private unsafe IntPtr GetUserData()
    {
        void* userData;
        var result = _handle.GetUserData(&userData);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)userData;
    }

    private unsafe void SetUserData(IntPtr userData)
    {
        var result = _handle.SetUserData((void*)userData);
        FmodException.ThrowIfFailed(result);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fmod.Result NativeEventCallback(Fmod.Studio.EventCallbackType type,
        Fmod.Studio.EventInstance instanceHandle, void* parameters)
    {
        try
        {
            if (instanceHandle.Handle == null) return Fmod.Result.Ok;

            Fmod.Studio.EventDescription descHandle = default;
            var descResult = instanceHandle.GetDescription(&descHandle);
            if (descResult != Fmod.Result.Ok || descHandle.Handle == null)
                return Fmod.Result.Ok;

            if (_descriptionRegistry.TryGetValue((IntPtr)descHandle.Handle, out var desc) &&
                desc._managedCallback != null)
            {
                var instance = new FmodEventInstance(instanceHandle, false);
                return desc._managedCallback(type, instance, (IntPtr)parameters);
            }

            return Fmod.Result.Ok;
        }
        catch
        {
            return Fmod.Result.ErrInternal;
        }
    }

    /// <summary>
    ///     Sets the user callback.
    /// </summary>
    /// <param name="callback">
    ///     User callback. (<see cref="EventCallback" />)
    /// </param>
    /// <param name="mask">
    ///     A bitfield specifying which callback types are required. Defaults to
    ///     <see cref="Fmod.Studio.EventCallbackType.All" />.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         This function sets a user callback which will be assigned to all event instances subsequently created from the
    ///         event. The callback for individual instances can be set with Studio::EventInstance::setCallback.
    ///     </para>
    ///     <para>
    ///         See Event Callbacks for more information about when callbacks occur.
    ///     </para>
    /// </remarks>
    public void SetCallback(EventCallback? callback,
        Fmod.Studio.EventCallbackType mask = Fmod.Studio.EventCallbackType.All)
    {
        _managedCallback = callback;
        unsafe
        {
            if (callback == null)
            {
                if (_handle.Handle != null) _descriptionRegistry.TryRemove((IntPtr)_handle.Handle, out _);
                var result = _handle.SetCallback(null, mask);
                FmodException.ThrowIfFailed(result);
            }
            else
            {
                if (_handle.Handle != null) _descriptionRegistry[(IntPtr)_handle.Handle] = this;
                var result = _handle.SetCallback(&NativeEventCallback, mask);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    #endregion

    #region General

    /// <summary>
    ///     Retrieves the GUID associated with the event.
    /// </summary>
    /// <returns>
    ///     The 128-bit GUID.
    /// </returns>
    public Fmod.Guid Id => GetId();

    /// <summary>
    ///     Retrieves the path.
    /// </summary>
    /// <returns>
    ///     The event path.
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
    ///     Checks that the EventDescription reference is valid.
    /// </summary>
    /// <returns>
    ///     True if this event description reference is valid, false otherwise.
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
        var buffer = pool.Rent(64);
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

/// <summary>
///     Managed representation of unmanaged FMOD parameter metadata descriptions.
/// </summary>
public readonly struct FmodParameterDescription
{
    /// <summary>The name of the parameter.</summary>
    public readonly string Name;

    /// <summary>The unique identifier of the parameter.</summary>
    public readonly Fmod.Studio.ParameterId Id;

    /// <summary>The minimum value of the parameter.</summary>
    public readonly float Minimum;

    /// <summary>The maximum value of the parameter.</summary>
    public readonly float Maximum;

    /// <summary>The default value of the parameter.</summary>
    public readonly float DefaultValue;

    /// <summary>The type of the parameter (e.g. continuous, discrete).</summary>
    public readonly Fmod.Studio.ParameterType Type;

    /// <summary>The behavior flags of the parameter.</summary>
    public readonly Fmod.Studio.ParameterFlags Flags;

    /// <summary>Whether this is a global parameter.</summary>
    public readonly bool IsGlobal => (Flags & Fmod.Studio.ParameterFlags.Global) != 0;

    /// <summary>Whether this is a discrete parameter.</summary>
    public readonly bool IsDiscrete => (Flags & Fmod.Studio.ParameterFlags.Discrete) != 0;

    /// <summary>Whether this is a labeled parameter.</summary>
    public readonly bool IsLabeled => (Flags & Fmod.Studio.ParameterFlags.Labeled) != 0;

    /// <summary>Whether this is a read-only parameter.</summary>
    public readonly bool IsReadOnly => (Flags & Fmod.Studio.ParameterFlags.ReadOnly) != 0;

    /// <summary>Whether this is an automatic parameter.</summary>
    public readonly bool IsAutomatic => (Flags & Fmod.Studio.ParameterFlags.Automatic) != 0;

    /// <summary>The parameter's GUID.</summary>
    public readonly Fmod.Guid Guid;

    /// <summary>
    ///     Creates a managed parameter description from the unmanaged struct.
    /// </summary>
    public FmodParameterDescription(Fmod.Studio.ParameterDescription desc)
    {
        unsafe
        {
            Name = desc.Name != null
                ? Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)desc.Name))
                : string.Empty;
        }

        Id = desc.Id;
        Minimum = desc.Minimum;
        Maximum = desc.Maximum;
        DefaultValue = desc.DefaultValue;
        Type = desc.Type;
        Flags = desc.Flags;
        Guid = desc.Guid;
    }
}

/// <summary>
///     Managed representation of unmanaged FMOD Studio user properties.
/// </summary>
public readonly struct FmodUserProperty
{
    /// <summary>The name of the user property.</summary>
    public readonly string Name;

    /// <summary>The type of the user property.</summary>
    public readonly Fmod.Studio.UserPropertyType Type;

    /// <summary>Integer value. Only valid when type is Integer.</summary>
    public readonly int IntValue;

    /// <summary>Boolean value. Only valid when type is Boolean.</summary>
    public readonly bool BoolValue;

    /// <summary>Floating point value. Only valid when type is Float.</summary>
    public readonly float FloatValue;

    /// <summary>String value. Only valid when type is String.</summary>
    public readonly string StringValue;

    /// <summary>
    ///     Creates a managed user property from the unmanaged struct.
    /// </summary>
    public FmodUserProperty(Fmod.Studio.UserProperty prop)
    {
        unsafe
        {
            Name = prop.Name != null
                ? Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)prop.Name))
                : string.Empty;
            StringValue = prop.Type == Fmod.Studio.UserPropertyType.String && prop.Union.StringValue != null
                ? Encoding.UTF8.GetString(
                    MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)prop.Union.StringValue))
                : string.Empty;
        }

        Type = prop.Type;
        IntValue = prop.Union.IntValue;
        BoolValue = prop.Union.BoolValue != 0;
        FloatValue = prop.Union.FloatValue;
    }
}
