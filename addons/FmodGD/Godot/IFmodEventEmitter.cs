using Godot;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Defines a common contract for FMOD Studio event emitter nodes (non-spatial, 2D, and 3D).
/// </summary>
public interface IFmodEventEmitter
{
    FmodEventInstance? FmodEventInstance { get; }
    FmodEventPlayback Playback { get; }
    StringName Name { get; }

    FmodEventReference? Event { get; set; }
    string EventPath { get; set; }
    string EventGuid { get; set; }

    void Play();
    void Stop(bool allowFadeOut = true);
    void Stop(Fmod.Studio.StopMode mode);
    void KeyOff();
    void SetParameter(string name, float value, bool ignoreSeekSpeed = false);
    float GetParameter(string name);
    void SetParameter(ulong id, float value, bool ignoreSeekSpeed = false);
    float GetParameter(ulong id);
    Fmod.Result GetEventDescription(out FmodEventDescription desc);
    bool TryGetEventDescription(out FmodEventDescription? desc);

    bool OverrideAttenuation { get; set; }
    float OverrideMinDistance { get; set; }
    float OverrideMaxDistance { get; set; }
    bool GetMinMaxDistance(out float min, out float max, out bool is3D);

    float Volume { get; set; }
    bool AutoRelease { get; set; }
    bool PreloadEvent { get; set; }
    bool AllowFadeout { get; set; }
    bool IsPlaying();
    Fmod.Studio.PlaybackState GetPlaybackState();
}

