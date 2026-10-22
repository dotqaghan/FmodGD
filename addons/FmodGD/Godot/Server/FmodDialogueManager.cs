using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Addons.FmodGD.Core;
using Godot;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;

namespace Addons.FmodGD;

/// <summary>
/// Domain manager responsible for dialogue playback, programmer sound injection,
/// main-thread subtitle/timeline marker dispatch, and runtime localization orchestration.
/// </summary>
public sealed class FmodDialogueManager(
    Func<FmodStudioSystem?> studioProvider,
    Func<FmodSystem?> coreProvider,
    FmodPlaybackManager playback,
    FmodBankManager banks,
    FmodEventCache cache)
{
    private readonly ConcurrentQueue<(FmodEventInstance Instance, string MarkerName, int PositionMs)> _markerQueue = new();

    /// <summary>
    /// Raised on the Godot main thread whenever a dialogue event instance hits a named timeline marker
    /// (ideal for subtitle display, lip sync, and animation cues).
    /// </summary>
    public event Action<FmodEventInstance, string, int>? MarkerHit;

    private FmodStudioSystem? Studio => studioProvider();
    private FmodSystem? Core => coreProvider();

    #region Localization Facade

    /// <summary>
    /// Gets the current active audio locale.
    /// </summary>
    public string CurrentLocale => banks.CurrentLocale;

    /// <summary>
    /// Gets the list of supported locales configured in ProjectSettings.
    /// </summary>
    public IReadOnlyList<string> SupportedLocales => banks.SupportedLocales;

    /// <summary>
    /// Event fired whenever the audio locale is changed.
    /// </summary>
    public event Action<string>? LocaleChanged
    {
        add => banks.LocaleChanged += value;
        remove => banks.LocaleChanged -= value;
    }

    /// <summary>
    /// Switches the active audio locale, automatically unloading previous localized banks
    /// and loading matching localized banks for the new locale.
    /// </summary>
    /// <param name="locale">Language/locale code (e.g. "ja", "en", "tr").</param>
    /// <returns>True if successfully switched.</returns>
    public bool SetLocale(string locale) => banks.SetLocale(locale);

    #endregion

    #region Dialogue Playback Methods

    /// <summary>
    /// Plays a dialogue event instance resolved by audio table key.
    /// </summary>
    public FmodEventInstance? Play(string eventPath, string dialogueKey, IDictionary<string, float>? parameters = null)
    {
        var instance = playback.CreateInstance(eventPath);
        if (instance == null) return null;

        instance.SetProgrammerSound(dialogueKey);
        ApplyParameters(instance, eventPath, parameters);
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a dialogue event instance using an EventReference and audio table key.
    /// </summary>
    public FmodEventInstance? Play(FmodEventReference eventRef, string dialogueKey, IDictionary<string, float>? parameters = null)
    {
        var instance = playback.CreateInstance(eventRef);
        if (instance == null) return null;

        instance.SetProgrammerSound(dialogueKey);
        ApplyParameters(instance, eventRef.Path ?? "", parameters);
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a dialogue event attached to a 3D target node with spatial tracking and auto-release.
    /// </summary>
    public FmodEventInstance? PlayAttached(string eventPath, string dialogueKey, Node3D target, IDictionary<string, float>? parameters = null)
    {
        if (target == null || !GodotObject.IsInstanceValid(target)) return null;

        var instance = playback.CreateInstance(eventPath);
        if (instance == null) return null;

        instance.SetProgrammerSound(dialogueKey);
        ApplyParameters(instance, eventPath, parameters);
        playback.AttachInstance(instance, target);
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a dialogue event attached to a 3D target node using an EventReference with spatial tracking and auto-release.
    /// </summary>
    public FmodEventInstance? PlayAttached(FmodEventReference eventRef, string dialogueKey, Node3D target, IDictionary<string, float>? parameters = null)
    {
        if (target == null || !GodotObject.IsInstanceValid(target)) return null;

        var instance = playback.CreateInstance(eventRef);
        if (instance == null) return null;

        instance.SetProgrammerSound(dialogueKey);
        ApplyParameters(instance, eventRef.Path ?? "", parameters);
        playback.AttachInstance(instance, target);
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a dialogue event attached to a 2D target node with spatial tracking and auto-release.
    /// </summary>
    public FmodEventInstance? PlayAttached2D(string eventPath, string dialogueKey, Node2D target, IDictionary<string, float>? parameters = null)
    {
        if (target == null || !GodotObject.IsInstanceValid(target)) return null;

        var instance = playback.CreateInstance(eventPath);
        if (instance == null) return null;

        instance.SetProgrammerSound(dialogueKey);
        ApplyParameters(instance, eventPath, parameters);
        playback.AttachInstance(instance, target);
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a dialogue event attached to a 2D target node using an EventReference with spatial tracking and auto-release.
    /// </summary>
    public FmodEventInstance? PlayAttached2D(FmodEventReference eventRef, string dialogueKey, Node2D target, IDictionary<string, float>? parameters = null)
    {
        if (target == null || !GodotObject.IsInstanceValid(target)) return null;

        var instance = playback.CreateInstance(eventRef);
        if (instance == null) return null;

        instance.SetProgrammerSound(dialogueKey);
        ApplyParameters(instance, eventRef.Path ?? "", parameters);
        playback.AttachInstance(instance, target);
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a dialogue event with an explicit Sound handle (loose file, procedurally generated audio, TTS, etc.).
    /// </summary>
    public FmodEventInstance? PlayWithSound(string eventPath, FmodSound sound, Node3D? target = null, bool autoReleaseSound = false)
    {
        var instance = playback.CreateInstance(eventPath);
        if (instance == null) return null;

        instance.SetProgrammerSound(sound, autoReleaseSound);
        if (target != null && GodotObject.IsInstanceValid(target))
        {
            playback.AttachInstance(instance, target);
        }
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a dialogue event with an explicit Sound handle (loose file, procedurally generated audio, TTS, etc.).
    /// </summary>
    public FmodEventInstance? PlayWithSound(FmodEventReference eventRef, FmodSound sound, Node3D? target = null, bool autoReleaseSound = false)
    {
        var instance = playback.CreateInstance(eventRef);
        if (instance == null) return null;

        instance.SetProgrammerSound(sound, autoReleaseSound);
        if (target != null && GodotObject.IsInstanceValid(target))
        {
            playback.AttachInstance(instance, target);
        }
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a 2D dialogue event with an explicit Sound handle.
    /// </summary>
    public FmodEventInstance? PlayWithSound2D(string eventPath, FmodSound sound, Node2D? target = null, bool autoReleaseSound = false)
    {
        var instance = playback.CreateInstance(eventPath);
        if (instance == null) return null;

        instance.SetProgrammerSound(sound, autoReleaseSound);
        if (target != null && GodotObject.IsInstanceValid(target))
        {
            playback.AttachInstance(instance, target);
        }
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a 2D dialogue event with an explicit Sound handle.
    /// </summary>
    public FmodEventInstance? PlayWithSound2D(FmodEventReference eventRef, FmodSound sound, Node2D? target = null, bool autoReleaseSound = false)
    {
        var instance = playback.CreateInstance(eventRef);
        if (instance == null) return null;

        instance.SetProgrammerSound(sound, autoReleaseSound);
        if (target != null && GodotObject.IsInstanceValid(target))
        {
            playback.AttachInstance(instance, target);
        }
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a dialogue event using an external audio file (from res://, user://, or OS path).
    /// Sound is automatically loaded and released upon finish.
    /// </summary>
    public FmodEventInstance? PlayWithFile(string eventPath, string filePath, Node3D? target = null)
    {
        var instance = playback.CreateInstance(eventPath);
        if (instance == null) return null;

        instance.SetProgrammerSoundFile(filePath);
        if (target != null && GodotObject.IsInstanceValid(target))
        {
            playback.AttachInstance(instance, target);
        }
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a dialogue event using an external audio file (from res://, user://, or OS path).
    /// Sound is automatically loaded and released upon finish.
    /// </summary>
    public FmodEventInstance? PlayWithFile(FmodEventReference eventRef, string filePath, Node3D? target = null)
    {
        var instance = playback.CreateInstance(eventRef);
        if (instance == null) return null;

        instance.SetProgrammerSoundFile(filePath);
        if (target != null && GodotObject.IsInstanceValid(target))
        {
            playback.AttachInstance(instance, target);
        }
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a 2D dialogue event using an external audio file (from res://, user://, or OS path).
    /// Sound is automatically loaded and released upon finish.
    /// </summary>
    public FmodEventInstance? PlayWithFile2D(string eventPath, string filePath, Node2D? target = null)
    {
        var instance = playback.CreateInstance(eventPath);
        if (instance == null) return null;

        instance.SetProgrammerSoundFile(filePath);
        if (target != null && GodotObject.IsInstanceValid(target))
        {
            playback.AttachInstance(instance, target);
        }
        instance.Start();
        return instance;
    }

    /// <summary>
    /// Plays a 2D dialogue event using an external audio file (from res://, user://, or OS path).
    /// Sound is automatically loaded and released upon finish.
    /// </summary>
    public FmodEventInstance? PlayWithFile2D(FmodEventReference eventRef, string filePath, Node2D? target = null)
    {
        var instance = playback.CreateInstance(eventRef);
        if (instance == null) return null;

        instance.SetProgrammerSoundFile(filePath);
        if (target != null && GodotObject.IsInstanceValid(target))
        {
            playback.AttachInstance(instance, target);
        }
        instance.Start();
        return instance;
    }

    private void ApplyParameters(FmodEventInstance instance, string eventPath, IDictionary<string, float>? parameters)
    {
        if (parameters == null || parameters.Count == 0) return;
        var result = cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null) return;

        foreach (var (paramName, val) in parameters)
        {
            try
            {
                var pResult = cache.GetParameterId(desc, paramName, out var paramId);
                if (pResult == Fmod.Result.Ok)
                    instance.SetParameterById(paramId, val);
                else
                    instance.SetParameterByName(paramName, val);
            }
            catch (FmodException) { }
        }
    }

    #endregion

    #region Main-Thread Marker Queue

    internal void EnqueueMarker(FmodEventInstance instance, string markerName, int positionMs)
    {
        _markerQueue.Enqueue((instance, markerName, positionMs));
    }

    /// <summary>
    /// Drains queued timeline markers and dispatches them on the Godot main thread.
    /// Called automatically during <see cref="FmodServer._Process" />.
    /// </summary>
    internal void Update(double delta)
    {
        while (_markerQueue.TryDequeue(out var marker))
        {
            try
            {
                marker.Instance.DispatchMarkerHit(marker.MarkerName, marker.PositionMs);
                MarkerHit?.Invoke(marker.Instance, marker.MarkerName, marker.PositionMs);
            }
            catch (Exception ex)
            {
                FmodDiagnostics.LogError($"Exception during MarkerHit callback: {ex.Message}");
            }
        }
    }

    internal void Cleanup()
    {
        _markerQueue.Clear();
    }

    #endregion
}
