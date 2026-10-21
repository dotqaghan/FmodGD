using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

public class FmodEventPlayback
{
    private string _eventPath = "";
    private FmodEventReference? _event;

    public FmodEventReference? Event
    {
        get
        {
            if (_event == null && (!string.IsNullOrEmpty(_eventPath) || !string.IsNullOrEmpty(_eventGuid)))
            {
                _event = new FmodEventReference(_eventPath, _eventGuid);
            }
            return _event;
        }
        set
        {
            var newPath = value?.Path ?? "";
            var newGuid = value?.Guid ?? "";
            var changed = _eventPath != newPath || _eventGuid != newGuid;

            _event = value;
            _eventPath = newPath;
            _eventGuid = newGuid;

            if (string.IsNullOrWhiteSpace(_eventPath) && string.IsNullOrWhiteSpace(_eventGuid))
            {
                DestroyInstance();
                _playbackQueued = false;
                if (FmodServer.Instance != null)
                {
                    FmodServer.Instance.BankLoaded -= OnBankLoaded;
                }
            }
            else if (changed && FmodEventInstance != null)
            {
                DestroyInstance();
            }
        }
    }

    public string EventPath
    {
        get
        {
            if (string.IsNullOrEmpty(_eventPath) && !string.IsNullOrEmpty(EventGuid) && FmodServer.HasInstance && FmodServer.Instance!.IsInitialized)
            {
                ResolvePathFromGuid();
            }
            return _eventPath;
        }
        set
        {
            if (_eventPath != value)
            {
                _eventPath = value;
                if (_event != null)
                    _event.Path = value;

                if (FmodEventInstance != null)
                {
                    DestroyInstance();
                }
            }
        }
    }

    private string _eventGuid = "";
    public string EventGuid
    {
        get => _eventGuid;
        set
        {
            if (_eventGuid != value)
            {
                _eventGuid = value;
                if (_event != null)
                    _event.Guid = value;

                if (FmodEventInstance != null)
                {
                    DestroyInstance();
                }
            }
        }
    }
    public float Volume { get; set; } = 1.0f;
    public bool AutoRelease { get; set; }
    public bool PreloadEvent { get; set; } = true;
    public string ProgrammerSoundKey { get; set; } = "";
    private FmodSound? ProgrammerSound { get; set; }

    public void SetProgrammerSound(string key)
    {
        ProgrammerSoundKey = key;
        ProgrammerSound = null;
        if (FmodEventInstance is { IsDisposed: false })
        {
            FmodEventInstance.SetProgrammerSound(key);
        }
    }

    public void SetProgrammerSound(FmodSound sound)
    {
        ProgrammerSound = sound;
        ProgrammerSoundKey = "";
        if (FmodEventInstance is { IsDisposed: false })
        {
            FmodEventInstance.SetProgrammerSound(sound);
        }
    }

    public void PlayDialogue(string? key = null)
    {
        if (!string.IsNullOrEmpty(key))
            ProgrammerSoundKey = key;

        Play();
    }

    private bool _preloadSamples;
    public bool PreloadSamples
    {
        get => _preloadSamples;
        set
        {
            if (_preloadSamples == value) return;
            _preloadSamples = value;
            if (_ownerNode.IsInsideTree() && !Engine.IsEditorHint())
            {
                if (GetEventDescription(out var desc) == Fmod.Result.Ok)
                {
                    if (value)
                    {
                        try { desc.LoadSampleData(); } catch (FmodException) { }
                    }
                    else
                    {
                        try { desc.UnloadSampleData(); } catch (FmodException) { }
                    }
                }
            }
        }
    }

    private bool _isVirtual;
    public bool IsVirtual => _isVirtual;

    public bool AllowFadeout { get; set; } = true;

    private FmodTriggerEvent _playOn = FmodTriggerEvent.None;
    public FmodTriggerEvent PlayOn
    {
        get => _playOn;
        set
        {
            _playOn = value;
            _triggerHelper.TriggerOn = value;
        }
    }

    private FmodTriggerEvent _stopOn = FmodTriggerEvent.None;
    public FmodTriggerEvent StopOn
    {
        get => _stopOn;
        set
        {
            _stopOn = value;
            _triggerHelper.ResetOn = value;
        }
    }

    public bool Autoplay
    {
        get => PlayOn == FmodTriggerEvent.Ready;
        set => PlayOn = value ? FmodTriggerEvent.Ready : FmodTriggerEvent.None;
    }

    public FmodEventInstance? FmodEventInstance { get; private set; }

    private bool _overrideAttenuation;
    private float _overrideMinDistance = -1.0f;
    private float _overrideMaxDistance = -1.0f;

    public bool OverrideAttenuation
    {
        get => _overrideAttenuation;
        set
        {
            _overrideAttenuation = value;
            if (value && _overrideMinDistance < 0 && _overrideMaxDistance < 0)
            {
                if (GetEventDescription(out var desc) == Fmod.Result.Ok)
                {
                    var (defMin, defMax) = desc.MinMaxDistance;
                    _overrideMinDistance = defMin;
                    _overrideMaxDistance = defMax;
                }
            }
            if (FmodEventInstance != null)
                ApplyAttenuationOverrides(FmodEventInstance);
        }
    }

    public float OverrideMinDistance
    {
        get => _overrideMinDistance;
        set
        {
            _overrideMinDistance = value;
            if (FmodEventInstance != null && _overrideAttenuation && value >= 0f)
                FmodEventInstance.SetProperty(Fmod.Studio.EventProperty.MinimumDistance, value);
        }
    }

    public float OverrideMaxDistance
    {
        get => _overrideMaxDistance;
        set
        {
            _overrideMaxDistance = value;
            if (FmodEventInstance != null && _overrideAttenuation && value >= 0f)
                FmodEventInstance.SetProperty(Fmod.Studio.EventProperty.MaximumDistance, value);
        }
    }

    private void ApplyAttenuationOverrides(FmodEventInstance instance)
    {
        if (!_overrideAttenuation) return;
        if (_overrideMinDistance >= 0f)
            instance.SetProperty(Fmod.Studio.EventProperty.MinimumDistance, _overrideMinDistance);
        if (_overrideMaxDistance >= 0f)
            instance.SetProperty(Fmod.Studio.EventProperty.MaximumDistance, _overrideMaxDistance);
    }

    public bool GetMinMaxDistance(out float min, out float max, out bool is3D)
    {
        min = 0f;
        max = 0f;
        is3D = false;

        if (GetEventDescription(out var desc) != Fmod.Result.Ok)
            return false;

        is3D = desc.Is3D;
        var (dMin, dMax) = desc.MinMaxDistance;

        if (_overrideAttenuation)
        {
            min = _overrideMinDistance >= 0f ? _overrideMinDistance : dMin;
            max = _overrideMaxDistance >= 0f ? _overrideMaxDistance : dMax;
        }
        else
        {
            min = dMin;
            max = dMax;
        }

        return true;
    }

    public event Action<Fmod.Studio.EventCallbackType, FmodEventInstance>? OnEventCallback;
    public event Action<Fmod.Studio.EventCallbackType, FmodEventInstance, IntPtr>? OnAudioThreadEventCallback;
    public event Action<FmodEventInstance>? OnInstanceCreated;

    // Timeline events
    public event Action<int, int, int, float, int, int>? OnTimelineBeat;
    public event Action<string, int>? OnTimelineMarker;
    public event Action<int>? OnEventStateChanged;

    private GCHandle _gcHandle;
    private bool _playbackQueued;
    private bool _hasStarted;

    private struct DeferredCallback
    {
        public Fmod.Studio.EventCallbackType Type;
        public string? MarkerName;
        public int MarkerPosition;
        public int BeatBar;
        public int BeatBeat;
        public int BeatPosition;
        public float BeatTempo;
        public int BeatTimeSignatureUpper;
        public int BeatTimeSignatureLower;
    }

    private struct DeferredEvent
    {
        public Fmod.Studio.EventCallbackType Type;
        public Fmod.Studio.EventInstance InstanceHandle;
    }

    private readonly ConcurrentQueue<DeferredCallback> _deferredCallbacks = new();
    private readonly ConcurrentQueue<DeferredEvent> _deferredGeneralEvents = new();
    private readonly Dictionary<string, float> _parameterValues = new();
    private readonly Dictionary<string, Fmod.Studio.ParameterId> _parameterIds = new();
    private readonly HashSet<string> _globalParameterNames = new();

    private readonly Node _ownerNode;
    private readonly FmodTriggerHelper _triggerHelper;

    public FmodTriggerHelper TriggerHelper => _triggerHelper;

    public FmodEventPlayback(Node ownerNode)
    {
        _ownerNode = ownerNode;
        _triggerHelper = new FmodTriggerHelper(ownerNode)
        {
            TriggerOn = _playOn,
            ResetOn = _stopOn,
            OnTrigger = _ => Play(),
            OnReset = _ => Stop(AllowFadeout ? Fmod.Studio.StopMode.AllowFadeOut : Fmod.Studio.StopMode.Immediate)
        };
    }

    private void OnBankLoaded(string bankPath)
    {
        if (_playbackQueued)
        {
            FmodDiagnostics.Log($"Retrying setup for queued event '{EventPath}' after bank load.", _ownerNode);
            SetupInstance();
            if (FmodEventInstance != null)
            {
                if (FmodServer.Instance != null)
                {
                    FmodServer.Instance.BankLoaded -= OnBankLoaded;
                }

                if (_hasStarted)
                {
                    FmodEventInstance?.Start();
                }
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fmod.Result FmodEventCallback(Fmod.Studio.EventCallbackType type, Fmod.Studio.EventInstance eventPtr, void* parameters)
    {
        try
        {
            void* userData = null;
            var result = eventPtr.GetUserData(&userData);
            if (result != Fmod.Result.Ok || userData == null)
                return Fmod.Result.Ok;

            var gcHandle = GCHandle.FromIntPtr(new IntPtr(userData));
            if (gcHandle is { IsAllocated: true, Target: FmodEventPlayback playback })
            {
                playback.ProcessCallback(type, eventPtr, (IntPtr)parameters);
            }
        }
        catch
        {
            // Suppress exception on unmanaged audio thread to prevent runtime abort
        }

        return Fmod.Result.Ok;
    }

    private unsafe void ProcessCallback(Fmod.Studio.EventCallbackType type, Fmod.Studio.EventInstance instanceHandle, IntPtr parameters)
    {
        // 0. Forward to EventInstance for internal programmer sound, marker, and event dispatch
        FmodEventInstance?.DispatchEventCallback(type, parameters);

        // 1. Invoke low-latency audio-thread callback (UNSAFE)
        if (OnAudioThreadEventCallback != null)
        {
            var instance = FmodEventInstance ?? new FmodEventInstance(instanceHandle, owner: false);
            OnAudioThreadEventCallback.Invoke(type, instance, parameters);
        }

        // 2. Queue for safe main-thread execution (zero GC allocation)
        _deferredGeneralEvents.Enqueue(new DeferredEvent { Type = type, InstanceHandle = instanceHandle });

        switch (type)
        {
            case Fmod.Studio.EventCallbackType.TimelineMarker:
                if (parameters != IntPtr.Zero)
                {
                    var props = *(Fmod.Studio.TimelineMarkerProperties*)parameters;
                    var markerName = props.Name != null
                        ? Marshal.PtrToStringUTF8((IntPtr)props.Name) ?? string.Empty
                        : string.Empty;

                    _deferredCallbacks.Enqueue(new DeferredCallback
                    {
                        Type = type,
                        MarkerName = markerName,
                        MarkerPosition = props.Position
                    });
                }
                break;

            case Fmod.Studio.EventCallbackType.TimelineBeat:
                if (parameters != IntPtr.Zero)
                {
                    var props = *(Fmod.Studio.TimelineBeatProperties*)parameters;
                    _deferredCallbacks.Enqueue(new DeferredCallback
                    {
                        Type = type,
                        BeatBar = props.Bar,
                        BeatBeat = props.Beat,
                        BeatPosition = props.Position,
                        BeatTempo = props.Tempo,
                        BeatTimeSignatureUpper = props.TimeSignatureUpper,
                        BeatTimeSignatureLower = props.TimeSignatureLower
                    });
                }
                break;
        }
    }

    private bool TryGetParameterId(string name, out Fmod.Studio.ParameterId id)
    {
        if (_parameterIds.TryGetValue(name, out id))
            return true;

        if (FmodEventInstance != null)
        {
            try
            {
                var desc = FmodEventInstance.Description;
                var paramDesc = desc.GetParameterDescriptionByName(name);
                id = paramDesc.Id;
                _parameterIds[name] = id;
                if (paramDesc.IsGlobal)
                {
                    _globalParameterNames.Add(name);
                }
                return true;
            }
            catch
            {
                // ignore
            }
        }
        id = default;
        return false;
    }

    public void SetupInstance(string? eventPath = null)
    {
        if (eventPath != null)
            EventPath = eventPath;

        if (string.IsNullOrWhiteSpace(EventPath) && string.IsNullOrWhiteSpace(EventGuid))
        {
            _playbackQueued = false;
            if (FmodServer.Instance != null)
            {
                FmodServer.Instance.BankLoaded -= OnBankLoaded;
            }
            DestroyInstance();
            return;
        }

        if (FmodServer.Instance == null)
        {
            FmodDiagnostics.LogError("FmodServer Instance is absent.", _ownerNode);
            return;
        }

        if (!FmodServer.Instance.AreBanksLoaded)
        {
            _playbackQueued = true;
            FmodServer.Instance.BankLoaded -= OnBankLoaded;
            FmodServer.Instance.BankLoaded += OnBankLoaded;
            return;
        }

        var result = GetEventDescription(out var desc);
        if (result != Fmod.Result.Ok)
        {
            if (result == Fmod.Result.ErrEventNotFound && (!string.IsNullOrWhiteSpace(EventPath) || !string.IsNullOrWhiteSpace(EventGuid)))
            {
                FmodDiagnostics.Log($"Event '{EventPath}' not found, possibly bank is still loading. Deferring setup.", _ownerNode);
                _playbackQueued = true;
                FmodServer.Instance.BankLoaded -= OnBankLoaded;
                FmodServer.Instance.BankLoaded += OnBankLoaded;
                return;
            }

            if (!string.IsNullOrWhiteSpace(EventPath) || !string.IsNullOrWhiteSpace(EventGuid))
            {
                FmodDiagnostics.LogError($"Could not find event (Path: {EventPath}, GUID: {EventGuid}): {Fmod.ErrorString(result)}", _ownerNode);
            }
            return;
        }

        try
        {
            if (FmodEventInstance != null)
            {
                DestroyInstance();
            }

            var instance = desc.CreateInstance();
            FmodEventInstance = instance;
            FmodEventInstance.Volume = Volume;

            if (_gcHandle.IsAllocated)
            {
                _gcHandle.Free();
                _gcHandle = default;
            }
            _gcHandle = GCHandle.Alloc(this);

            unsafe
            {
                var pHandle = GCHandle.ToIntPtr(_gcHandle);
                FmodEventInstance.Native.SetUserData(pHandle.ToPointer());
                FmodEventInstance.Native.SetCallback(&FmodEventCallback, Fmod.Studio.EventCallbackType.All);
            }

            if (!string.IsNullOrEmpty(ProgrammerSoundKey))
            {
                FmodEventInstance.SetProgrammerSound(ProgrammerSoundKey);
            }
            else if (ProgrammerSound != null)
            {
                FmodEventInstance.SetProgrammerSound(ProgrammerSound);
            }

            foreach (var kvp in _parameterValues)
            {
                if (FmodGodotExtensions.TryParseParameterId(kvp.Key, out var fmodId))
                {
                    FmodEventInstance.SetParameterById(fmodId, kvp.Value);
                    continue;
                }

                if (TryGetParameterId(kvp.Key, out var id))
                {
                    if (_globalParameterNames.Contains(kvp.Key))
                    {
                        FmodServer.Parameters.Set(id, kvp.Value);
                    }
                    else
                    {
                        FmodEventInstance.SetParameterById(id, kvp.Value);
                    }
                }
                else
                {
                    FmodEventInstance.SetParameterByName(kvp.Key, kvp.Value);
                }
            }

            // Notify spatial parent/listener for 3D attributes initialization
            OnInstanceCreated?.Invoke(instance);
            ApplyAttenuationOverrides(instance);

            // Setup succeeded; unsubscribe from future bank loading events
            FmodServer.Instance.BankLoaded -= OnBankLoaded;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to create/initialize event instance: {ex.Message}", _ownerNode);
        }
    }

    private bool ShouldCullDistance()
    {
        if (!FmodServerConfig.StopEventsOutsideMaxDistance || !FmodServer.HasInstance || FmodServer.Instance?.IsInitialized != true)
            return false;

        var listeners = FmodServer.Listeners;
        if (!listeners.HasActiveListeners)
            return false;

        if (!GetMinMaxDistance(out _, out var maxDistance, out bool is3D) || !is3D || maxDistance <= 0f)
            return false;

        float distSq;
        if (_ownerNode is Node3D node3D)
        {
            var pos = node3D.IsInsideTree() ? node3D.GlobalPosition : node3D.Position;
            distSq = listeners.DistanceSquaredToNearestListener(pos);
        }
        else if (_ownerNode is Node2D node2D)
        {
            var pos = node2D.IsInsideTree() ? node2D.GlobalPosition : node2D.Position;
            distSq = listeners.DistanceSquaredToNearestListener(pos);
        }
        else
        {
            return false;
        }

        return distSq > maxDistance * maxDistance;
    }

    public void Play()
    {
        if (string.IsNullOrWhiteSpace(EventPath) && string.IsNullOrWhiteSpace(EventGuid))
        {
            _playbackQueued = false;
            return;
        }

        _hasStarted = true;

        if (ShouldCullDistance())
        {
            _isVirtual = true;
            _playbackQueued = false;
            if (FmodEventInstance != null)
            {
                DestroyInstance();
            }
            return;
        }

        _isVirtual = false;
        if (FmodEventInstance == null) SetupInstance();

        if (FmodEventInstance != null)
        {
            Stop();
            _playbackQueued = false;
            FmodEventInstance?.Start();
        }
    }

    public void Stop(bool allowFadeOut = true) => Stop(allowFadeOut ? Fmod.Studio.StopMode.AllowFadeOut : Fmod.Studio.StopMode.Immediate);

    public void Stop(Fmod.Studio.StopMode mode)
    {
        _isVirtual = false;
        if (!AutoRelease)
        {
            _hasStarted = false;
        }
        FmodEventInstance?.Stop(mode);
    }

    public void KeyOff()
    {
        FmodEventInstance?.KeyOff();
    }

    public void DestroyInstance()
    {
        if (FmodEventInstance == null) return;

        unsafe
        {
            FmodEventInstance.Native.SetCallback(null, Fmod.Studio.EventCallbackType.All);
            FmodEventInstance.Native.SetUserData(null);
        }

        if (_gcHandle.IsAllocated)
        {
            _gcHandle.Free();
            _gcHandle = default;
        }

        FmodEventInstance.Dispose();
        FmodEventInstance = null;
        _parameterIds.Clear();
        _globalParameterNames.Clear();
    }

    public void SetParameter(string name, float value, bool ignoreSeekSpeed = false)
    {
        _parameterValues[name] = value;
        if (FmodEventInstance != null)
        {
            if (name.Length == 16 && ulong.TryParse(name, System.Globalization.NumberStyles.HexNumber, null, out var hexNumericId))
            {
                SetParameter(hexNumericId, value, ignoreSeekSpeed);
                return;
            }

            if (TryGetParameterId(name, out var id))
            {
                if (_globalParameterNames.Contains(name))
                {
                    FmodServer.Parameters.Set(id, value, ignoreSeekSpeed);
                }
                else
                {
                    FmodEventInstance.SetParameterById(id, value, ignoreSeekSpeed);
                }
            }
            else
            {
                FmodEventInstance.SetParameterByName(name, value, ignoreSeekSpeed);
            }
        }
    }

    public float GetParameter(string name)
    {
        if (_parameterValues.TryGetValue(name, out var val))
            return val;

        if (FmodEventInstance != null)
        {
            if (name.Length == 16 && ulong.TryParse(name, System.Globalization.NumberStyles.HexNumber, null, out var hexNumericId))
            {
                return GetParameter(hexNumericId);
            }

            try
            {
                var valCurrent = FmodEventInstance.GetParameterByName(name).Value;
                _parameterValues[name] = valCurrent;
                return valCurrent;
            }
            catch
            {
                // ignore
            }
        }

        return 0.0f;
    }

    public void SetParameter(ulong id, float value, bool ignoreSeekSpeed = false)
    {
        var hexKey = $"{id:x16}";
        _parameterValues[hexKey] = value;
        if (FmodEventInstance != null)
        {
            FmodEventInstance.SetParameterById(id.ToFmodParameterId(), value, ignoreSeekSpeed);
        }
    }

    public float GetParameter(ulong id)
    {
        var hexKey = $"{id:x16}";
        if (FmodEventInstance != null)
        {
            try
            {
                var value = FmodEventInstance.GetParameterById(id.ToFmodParameterId()).Value;
                _parameterValues[hexKey] = value;
                return value;
            }
            catch
            {
                // ignore
            }
        }

        return _parameterValues.GetValueOrDefault(hexKey);
    }

    public Fmod.Studio.PlaybackState GetPlaybackState()
    {
        if (_isVirtual)
            return Fmod.Studio.PlaybackState.Playing;

        if (FmodEventInstance == null)
            return Fmod.Studio.PlaybackState.Stopped;

        try
        {
            return FmodEventInstance.PlaybackState;
        }
        catch
        {
            return Fmod.Studio.PlaybackState.Stopped;
        }
    }

    public bool IsPlaying()
    {
        if (_isVirtual) return true;
        var state = GetPlaybackState();
        return state is Fmod.Studio.PlaybackState.Playing
                     or Fmod.Studio.PlaybackState.Starting
                     or Fmod.Studio.PlaybackState.Sustaining;
    }

    public Fmod.Result GetEventDescription(out FmodEventDescription desc)
    {
        desc = null!;
        if (!FmodServer.HasInstance || !FmodServer.Instance!.IsInitialized)
            return Fmod.Result.ErrInvalidHandle;

        if (string.IsNullOrWhiteSpace(EventPath) && string.IsNullOrWhiteSpace(EventGuid))
            return Fmod.Result.ErrInvalidParam;

        if (!string.IsNullOrEmpty(EventGuid))
        {
            if (Fmod.Guid.TryParse(EventGuid, out var guid))
            {
                try
                {
                    desc = FmodServer.Instance.FmodStudioSystem.GetEventById(guid);
                    return Fmod.Result.Ok;
                }
                catch (FmodException ex)
                {
                    return ex.Result;
                }
            }
            return Fmod.Result.ErrInvalidParam;
        }

        if (!string.IsNullOrEmpty(EventPath))
        {
            try
            {
                desc = FmodServer.Instance.FmodStudioSystem.GetEvent(EventPath);
                return Fmod.Result.Ok;
            }
            catch (FmodException ex)
            {
                return ex.Result;
            }
        }

        return Fmod.Result.ErrEventNotFound;
    }

    public bool TryGetEventDescription([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FmodEventDescription? desc)
    {
        var res = GetEventDescription(out var d);
        desc = res == Fmod.Result.Ok ? d : null;
        return res == Fmod.Result.Ok;
    }

    public bool Update(double delta)
    {
        // 1. Process deferred general callbacks on main thread
        while (_deferredGeneralEvents.TryDequeue(out var evt))
        {
            var instance = FmodEventInstance ?? new FmodEventInstance(evt.InstanceHandle, owner: false);
            OnEventCallback?.Invoke(evt.Type, instance);
            OnEventStateChanged?.Invoke((int)evt.Type);
        }

        // 2. Process deferred timeline callbacks on main thread
        while (_deferredCallbacks.TryDequeue(out var callbackInfo))
        {
            switch (callbackInfo.Type)
            {
                case Fmod.Studio.EventCallbackType.TimelineBeat:
                    OnTimelineBeat?.Invoke(
                        callbackInfo.BeatBar,
                        callbackInfo.BeatBeat,
                        callbackInfo.BeatPosition,
                        callbackInfo.BeatTempo,
                        callbackInfo.BeatTimeSignatureUpper,
                        callbackInfo.BeatTimeSignatureLower);
                    break;
                case Fmod.Studio.EventCallbackType.TimelineMarker:
                    OnTimelineMarker?.Invoke(
                        callbackInfo.MarkerName ?? string.Empty,
                        callbackInfo.MarkerPosition);
                    break;
                default:
                    OnEventStateChanged?.Invoke((int)callbackInfo.Type);
                    break;
            }
        }

        // 3. Virtualization & distance culling
        if (_hasStarted && FmodServerConfig.StopEventsOutsideMaxDistance)
        {
            bool outside = ShouldCullDistance();
            if (outside)
            {
                if (!_isVirtual)
                {
                    _isVirtual = true;
                    DestroyInstance();
                }
            }
            else
            {
                if (_isVirtual)
                {
                    _isVirtual = false;
                    SetupInstance();
                    FmodEventInstance?.Start();
                }
            }
        }

        // 4. Check auto release
        if (_hasStarted && AutoRelease && GetPlaybackState() == Fmod.Studio.PlaybackState.Stopped)
        {
            _hasStarted = false;
            _ownerNode.QueueFree();
            return true; // Node was queued for freeing
        }

        // 5. Wait until banks are loaded, then play if queued
        if (_playbackQueued && FmodServer.Instance != null && FmodServer.Instance.AreBanksLoaded)
        {
            _playbackQueued = false;
            if (!string.IsNullOrWhiteSpace(EventPath) || !string.IsNullOrWhiteSpace(EventGuid))
            {
                Play();
            }
        }

        return false;
    }

    public void OnEnterTree()
    {
        _triggerHelper.CheckLifecycleEvent(FmodTriggerEvent.TreeEntered);
    }

    public void OnReady()
    {
        if (!string.IsNullOrWhiteSpace(EventPath) || !string.IsNullOrWhiteSpace(EventGuid))
        {
            if (PreloadSamples)
            {
                if (GetEventDescription(out var desc) == Fmod.Result.Ok)
                {
                    try { desc.LoadSampleData(); } catch (FmodException) { }
                }
            }

            if (PreloadEvent || PlayOn == FmodTriggerEvent.Ready)
            {
                SetupInstance();
            }
            if (PlayOn == FmodTriggerEvent.Ready)
            {
                _playbackQueued = true;
            }
        }
        else
        {
            _playbackQueued = false;
        }

        _triggerHelper.TriggerOn = PlayOn;
        _triggerHelper.ResetOn = StopOn;
        _triggerHelper.Bind();
        _triggerHelper.CheckLifecycleEvent(FmodTriggerEvent.Ready);
    }

    public void OnExitTree()
    {
        _triggerHelper.CheckLifecycleEvent(FmodTriggerEvent.TreeExiting);
        _triggerHelper.Unbind();

        if (FmodServer.Instance != null)
        {
            FmodServer.Instance.BankLoaded -= OnBankLoaded;
        }
        Stop(AllowFadeout ? Fmod.Studio.StopMode.AllowFadeOut : Fmod.Studio.StopMode.Immediate);
        if (PreloadSamples)
        {
            if (GetEventDescription(out var desc) == Fmod.Result.Ok)
            {
                try { desc.UnloadSampleData(); } catch (FmodException) { }
            }
        }
        DestroyInstance();
    }

    public void OnNotification(int what)
    {
        switch (what)
        {
            case (int)Node.NotificationPaused:
                FmodEventInstance?.Paused = true;
                break;
            case (int)Node.NotificationUnpaused:
                if (IsPlaying() && FmodEventInstance != null)
                    FmodEventInstance.Paused = false;
                break;
            case (int)GodotObject.NotificationPredelete:
                DestroyInstance();
                break;
        }
    }

    public Dictionary<string, float> GetParameterValues() => _parameterValues;

    #region Inspector Property Reflection Helpers

    public void HandleGetPropertyList(Godot.Collections.Array<Godot.Collections.Dictionary> properties)
    {
        if (FmodServer.HasInstance)
        {
            var result = GetEventDescription(out var desc);
            if (result != Fmod.Result.Ok) return;

            properties.Add(new Godot.Collections.Dictionary
            {
                { "name", "FMOD Parameters" },
                { "type", (int)Variant.Type.Nil },
                { "hint_string", "FMOD Parameters/" },
                { "usage", (int)PropertyUsageFlags.Group }
            });

            try
            {
                int count = desc.ParameterDescriptionCount;
                for (var i = 0; i < count; i++)
                {
                    var paramDesc = desc.GetParameterDescriptionByIndex(i);
                    string paramName = paramDesc.Name;

                    properties.Add(new Godot.Collections.Dictionary
                    {
                        { "name", $"FMOD Parameters/{paramName}" },
                        { "type", (int)Variant.Type.Float },
                        { "hint", (int)PropertyHint.Range },
                        { "hint_string", $"{paramDesc.Minimum},{paramDesc.Maximum},0.01" },
                        { "usage", (int)PropertyUsageFlags.Default }
                    });
                }
            }
            catch
            {
                // Ignore
            }
        }
    }

    public bool HandleGet(StringName property, out Variant value)
    {
        var propName = property.ToString();
        if (propName == "Event")
        {
            value = Event != null ? Variant.From(Event) : default;
            return true;
        }
        if (propName == "EventPath")
        {
            value = EventPath;
            return true;
        }
        if (propName == "EventGuid")
        {
            value = EventGuid;
            return true;
        }

        if (propName.StartsWith("FMOD Parameters/"))
        {
            var paramName = propName.Replace("FMOD Parameters/", "");
            if (_parameterValues.TryGetValue(paramName, out var val))
            {
                value = val;
                return true;
            }

            if (!FmodServer.HasInstance)
            {
                value = 0.0f;
                return true;
            }
            var result = GetEventDescription(out var desc);
            if (result != Fmod.Result.Ok)
            {
                value = 0.0f;
                return true;
            }
            try
            {
                var paramDesc = desc.GetParameterDescriptionByName(paramName);
                value = paramDesc.DefaultValue;
                return true;
            }
            catch
            {
                value = 0.0f;
                return true;
            }
        }

        value = default;
        return false;
    }

    public bool HandleSet(StringName property, Variant value, Action onPropertyChanged)
    {
        var propName = property.ToString();
        if (propName == "Event")
        {
            Event = value.As<FmodEventReference>();
            if (Engine.IsEditorHint())
            {
                _parameterValues.Clear();
                onPropertyChanged();
            }
            return true;
        }
        if (propName == "EventPath")
        {
            EventPath = value.AsString();
            if (string.IsNullOrWhiteSpace(EventPath) && string.IsNullOrWhiteSpace(EventGuid))
            {
                DestroyInstance();
                _playbackQueued = false;
                if (FmodServer.Instance != null)
                {
                    FmodServer.Instance.BankLoaded -= OnBankLoaded;
                }
            }
            if (Engine.IsEditorHint())
            {
                _parameterValues.Clear();
                ResolveGuidFromPath(onPropertyChanged);
            }
            return true;
        }
        if (propName == "EventGuid")
        {
            EventGuid = value.AsString();
            if (string.IsNullOrWhiteSpace(EventPath) && string.IsNullOrWhiteSpace(EventGuid))
            {
                DestroyInstance();
                _playbackQueued = false;
                if (FmodServer.Instance != null)
                {
                    FmodServer.Instance.BankLoaded -= OnBankLoaded;
                }
            }
            if (Engine.IsEditorHint())
            {
                _parameterValues.Clear();
                ResolvePathFromGuid(onPropertyChanged);
            }
            return true;
        }

        if (propName.StartsWith("FMOD Parameters/"))
        {
            var paramName = propName.Replace("FMOD Parameters/", "");
            var val = value.AsSingle();
            SetParameter(paramName, val);
            return true;
        }
        return false;
    }

    public void ResolveGuidFromPath(Action? notifyChanged = null)
    {
        if (string.IsNullOrWhiteSpace(EventPath))
        {
            if (string.IsNullOrEmpty(EventGuid)) return;
            EventGuid = "";
            notifyChanged?.Invoke();
            return;
        }

        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
        {
            FmodDiagnostics.LogError("FmodServer Instance is not initialized!", _ownerNode);
            return;
        }

        try
        {
            var guid = FmodServer.Instance.FmodStudioSystem.LookupId(EventPath);
            var guidStr = guid.ToFormattedString();
            FmodDiagnostics.Log($"ResolveGuidFromPath: Resolved '{EventPath}' to '{guidStr}'", _ownerNode);
            if (EventGuid != guidStr)
            {
                EventGuid = guidStr;
                notifyChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogWarning($"Unable to resolve event path '{EventPath}' to GUID: {ex.Message}", _ownerNode);
            // Do not erase existing EventGuid if resolving fails (e.g. bank offline or not yet loaded)
        }
    }

    public void ResolvePathFromGuid(Action? notifyChanged = null)
    {
        if (string.IsNullOrWhiteSpace(EventGuid)) return;
        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
        {
            return;
        }

        if (Fmod.Guid.TryParse(EventGuid, out var guid))
        {
            string? path = null;
            try
            {
                path = FmodServer.Instance.FmodStudioSystem.LookUpPath(guid);
            }
            catch
            {
                try
                {
                    var res = FmodServer.Cache.GetEventDescription(new FmodEventReference("", EventGuid), out var desc);
                    if (res == Fmod.Result.Ok)
                    {
                        path = desc.Path;
                    }
                }
                catch (FmodException) { }
            }

            if (!string.IsNullOrEmpty(path))
            {
                FmodDiagnostics.Log($"ResolvePathFromGuid: Resolved '{EventGuid}' to '{path}'", _ownerNode);
                if (_eventPath != path)
                {
                    _eventPath = path;
                    if (_event != null)
                    {
                        _event.Path = path;
                    }
                    notifyChanged?.Invoke();
                }
            }
        }
    }

    #endregion
}
