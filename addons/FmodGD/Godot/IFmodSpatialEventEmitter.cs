// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Defines a spatial (2D or 3D) contract for FMOD Studio event emitter nodes with attenuation and positioning.
/// </summary>
public interface IFmodSpatialEventEmitter : IFmodEventEmitter
{
    /// <summary>
    ///     Whether this emitter tracks its node's transform in the game world.
    /// </summary>
    bool Attached { get; set; }

    /// <summary>
    ///     Whether attenuation minimum and maximum distances are overridden for this emitter.
    /// </summary>
    bool OverrideAttenuation { get; set; }

    /// <summary>
    ///     Overridden minimum attenuation distance in meters.
    /// </summary>
    float OverrideMinDistance { get; set; }

    /// <summary>
    ///     Overridden maximum attenuation distance in meters.
    /// </summary>
    float OverrideMaxDistance { get; set; }

    /// <summary>
    ///     Retrieves current min/max attenuation distances and whether the sound is 3D.
    /// </summary>
    bool GetMinMaxDistance(out float min, out float max, out bool is3D);
}