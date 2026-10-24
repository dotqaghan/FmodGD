using System;
using System.Collections.Generic;
using Godot;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;

namespace Addons.FmodGD;

/// <summary>
/// Manages FMOD multi-listener allocation (indices 0..7), weights, transforms, and synchronizes StudioSystem.NumListeners.
/// </summary>
public sealed class FmodListenerManager
{
    private readonly Func<FmodStudioSystem?> _studioProvider;
    private readonly System.Threading.Lock _lock = new();
    private readonly HashSet<int> _activeListenerIndices = new();
    private readonly Vector3[] _listenerPositions = new Vector3[8];
    private readonly bool[] _listenerActive = new bool[8];

    public FmodListenerManager(Func<FmodStudioSystem?> studioProvider)
    {
        _studioProvider = studioProvider;
    }

    private FmodStudioSystem? Studio => _studioProvider();

    public int ActiveCount
    {
        get
        {
            lock (_lock)
            {
                return _activeListenerIndices.Count;
            }
        }
    }

    /// <summary>
    /// Registers a listener. If <paramref name="requestedIndex"/> is negative, automatically reserves the
    /// lowest available index in 0..7. Updates StudioSystem.NumListeners and applies initial weight.
    /// </summary>
    public int Register(int requestedIndex = -1, float weight = 1.0f)
    {
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return -1;

        int assignedIndex = -1;
        lock (_lock)
        {
            if (requestedIndex < 0)
            {
                for (int i = 0; i < 8; i++)
                {
                    if (!_activeListenerIndices.Contains(i))
                    {
                        assignedIndex = i;
                        break;
                    }
                }
                if (assignedIndex < 0)
                {
                    FmodDiagnostics.LogError("Maximum number of listeners (8) exceeded!");
                    return -1;
                }
            }
            else
            {
                assignedIndex = requestedIndex;
            }

            _activeListenerIndices.Add(assignedIndex);
            if (assignedIndex >= 0 && assignedIndex < 8)
            {
                _listenerActive[assignedIndex] = true;
            }
            UpdateNumListenersLocked(studio);
        }

        SetWeight(assignedIndex, weight);
        return assignedIndex;
    }

    /// <summary>
    /// Sets the relative volume weight of a listener (0.0 to 1.0).
    /// </summary>
    public void SetWeight(int index, float weight)
    {
        if (index < 0) return;
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return;

        try
        {
            studio.SetListenerWeight(index, weight);
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set listener weight for index {index}: {ex.Message}");
        }
    }

    /// <summary>
    /// Unregisters a listener index, zeroing its weight and shrinking StudioSystem.NumListeners if appropriate.
    /// </summary>
    public void Unregister(int index)
    {
        if (index < 0) return;
        lock (_lock)
        {
            if (_activeListenerIndices.Remove(index))
            {
                if (index < 8)
                {
                    _listenerActive[index] = false;
                    _listenerPositions[index] = Vector3.Zero;
                }

                var studio = Studio;
                if (studio != null && !studio.IsDisposed)
                {
                    try
                    {
                        studio.SetListenerWeight(index, 0f);
                        UpdateNumListenersLocked(studio);
                    }
                    catch (Exception ex)
                    {
                        FmodDiagnostics.LogError($"Failed to update FMOD listener count on unregister: {ex.Message}");
                    }
                }
            }
        }
    }

    /// <summary>
    /// Dispatches 3D transform and optional attenuation override position to FMOD and caches listener world position.
    /// </summary>
    public void SetAttributes(int index, ref Fmod._3DAttributes attributes, Fmod.Vector? attenuationPosition = null)
    {
        if (index < 0) return;
        var studio = Studio;
        if (studio == null || studio.IsDisposed) return;

        if (index < 8)
        {
            lock (_lock)
            {
                _listenerPositions[index] = attenuationPosition.HasValue
                    ? new Vector3(attenuationPosition.Value.X, attenuationPosition.Value.Y, attenuationPosition.Value.Z)
                    : new Vector3(attributes.Position.X, attributes.Position.Y, attributes.Position.Z);
                _listenerActive[index] = true;
            }
        }

        try
        {
            studio.SetListenerAttributes(index, ref attributes, attenuationPosition);
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set listener attributes for index {index}: {ex.Message}");
        }
    }

    /// <summary>
    /// Dispatches Godot Transform3D, velocity, and optional attenuation position to FMOD.
    /// </summary>
    public void SetAttributes(int index, Transform3D transform, Vector3 velocity = default, Vector3? attenuationPosition = null)
    {
        var attr = transform.ToFmodAttributes(velocity);
        Fmod.Vector? attPos = attenuationPosition.HasValue ? attenuationPosition.Value.AsFmodVector() : null;
        SetAttributes(index, ref attr, attPos);
    }

    /// <summary>
    /// Dispatches Godot Transform2D, velocity, and optional attenuation position mapped to FMOD 3D space.
    /// </summary>
    public void SetAttributes(int index, Transform2D transform, float pixelsPerMeter = 100.0f, Vector2 velocity = default, Vector2? attenuationPosition = null)
    {
        var attr = transform.ToFmodAttributes(pixelsPerMeter, velocity);
        var ppm = pixelsPerMeter > 0f ? pixelsPerMeter : 100.0f;
        Fmod.Vector? attPos = attenuationPosition.HasValue
            ? new Fmod.Vector { X = attenuationPosition.Value.X / ppm, Y = 0, Z = attenuationPosition.Value.Y / ppm }
            : null;
        SetAttributes(index, ref attr, attPos);
    }

    /// <summary>
    /// Gets whether any FMOD listeners are currently registered and active.
    /// </summary>
    public bool HasActiveListeners
    {
        get
        {
            lock (_lock)
            {
                return _activeListenerIndices.Count > 0;
            }
        }
    }

    /// <summary>
    /// Calculates the squared Euclidean distance in FMOD world units (meters) to the nearest active listener.
    /// If no listeners are currently active, returns 0.0f so sounds are not prematurely culled.
    /// </summary>
    public float DistanceSquaredToNearestListener(Vector3 position)
    {
        lock (_lock)
        {
            if (_activeListenerIndices.Count == 0) return 0f;

            float minDistanceSq = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                if (_listenerActive[i])
                {
                    float distSq = position.DistanceSquaredTo(_listenerPositions[i]);
                    if (distSq < minDistanceSq)
                    {
                        minDistanceSq = distSq;
                    }
                }
            }

            return minDistanceSq == float.MaxValue ? 0f : minDistanceSq;
        }
    }

    /// <summary>
    /// Calculates the Euclidean distance in FMOD world units (meters) to the nearest active listener.
    /// </summary>
    public float DistanceToNearestListener(Vector3 position) => Mathf.Sqrt(DistanceSquaredToNearestListener(position));

    /// <summary>
    /// Calculates the squared Euclidean distance from a Godot 2D position (converted to FMOD space via PixelsPerMeter)
    /// to the nearest active listener.
    /// </summary>
    public float DistanceSquaredToNearestListener(Vector2 position2D)
    {
        var ppm = FmodServerConfig.PixelsPerMeter;
        if (ppm <= 0f) ppm = 100f;
        // Godot 2D (X, Y) maps to FMOD 3D (X / ppm, 0, Y / ppm)
        var fmodPos = new Vector3(position2D.X / ppm, 0, position2D.Y / ppm);
        return DistanceSquaredToNearestListener(fmodPos);
    }

    /// <summary>
    /// Calculates the Euclidean distance from a Godot 2D position (converted to FMOD space via PixelsPerMeter)
    /// to the nearest active listener.
    /// </summary>
    public float DistanceToNearestListener(Vector2 position2D) => Mathf.Sqrt(DistanceSquaredToNearestListener(position2D));

    private void UpdateNumListenersLocked(FmodStudioSystem studio)
    {
        int maxIndex = -1;
        foreach (var idx in _activeListenerIndices)
        {
            if (idx > maxIndex) maxIndex = idx;
        }
        var targetCount = Mathf.Max(1, maxIndex + 1);
        try
        {
            studio.NumListeners = targetCount;
        }
        catch (Exception ex)
        {
            FmodDiagnostics.LogError($"Failed to set FMOD listener count to {targetCount}: {ex.Message}");
        }
    }

    internal void Clear()
    {
        lock (_lock)
        {
            _activeListenerIndices.Clear();
            Array.Clear(_listenerActive);
            Array.Clear(_listenerPositions);
        }
    }
}
