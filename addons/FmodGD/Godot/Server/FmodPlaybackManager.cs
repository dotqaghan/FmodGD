using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Godot;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;

namespace Addons.FmodGD;

/// <summary>
/// Handles one-shot audio event playback (unattached and attached 2D/3D),
/// parameter assignment, and spatial tracking registration.
/// </summary>
public sealed class FmodPlaybackManager
{
    private readonly Func<bool> _isSuspendedProvider;
    private readonly FmodEventCache _cache;
    private readonly FmodSpatialTracker _tracker;
    private readonly FmodListenerManager? _listeners;

    internal FmodPlaybackManager(
        Func<bool> isSuspendedProvider,
        FmodEventCache cache,
        FmodSpatialTracker tracker,
        FmodListenerManager? listeners = null)
    {
        _isSuspendedProvider = isSuspendedProvider;
        _cache = cache;
        _tracker = tracker;
        _listeners = listeners;
    }

    private bool IsSuspended => _isSuspendedProvider();

    private void ApplyParameters(FmodEventInstance instance, FmodEventDescription desc, IDictionary<string, float>? parameters)
    {
        if (parameters == null) return;
        foreach (var (paramName, val) in parameters)
        {
            try
            {
                var pResult = _cache.GetParameterId(desc, paramName, out var paramId);
                if (pResult == Fmod.Result.Ok)
                    instance.SetParameterById(paramId, val);
                else
                    instance.SetParameterByName(paramName, val);
            }
            catch (Exception ex)
            {
                FmodDiagnostics.LogWarning($"Failed to set parameter '{paramName}': {ex.Message}");
            }
        }
    }

    private static void ReportMissingEvent(string eventIdentifier, Fmod.Result result)
    {
        var message = $"Event not found: {eventIdentifier}. ({Fmod.ErrorString(result)})";
        switch (FmodServerConfig.MissingAssetBehavior)
        {
            case MissingAssetBehavior.Error:
                FmodDiagnostics.LogError(message);
                break;
            case MissingAssetBehavior.Warning:
                FmodDiagnostics.LogWarning(message);
                break;
            case MissingAssetBehavior.Silent:
                break;
        }
    }

    private static void ReportPlaybackError(string message, Node? target = null)
    {
        FmodDiagnostics.LogError(message, target);
    }

    public FmodEventInstance? CreateInstance(string eventPath)
    {
        if (IsSuspended) return null;

        var result = _cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventPath, result);
            return null;
        }

        return CreateInstance(desc);
    }

    public FmodEventInstance? CreateInstance(Fmod.Guid eventGuid)
    {
        if (IsSuspended) return null;

        var result = _cache.GetEventDescription(eventGuid, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventGuid.ToFormattedString(), result);
            return null;
        }

        return CreateInstance(desc);
    }

    public FmodEventInstance? CreateInstance(System.Guid eventGuid) => CreateInstance(eventGuid.ToFmodGuid());

    public FmodEventInstance? CreateInstance(FmodEventReference? eventRef)
    {
        if (IsSuspended || eventRef == null || eventRef.IsNull) return null;

        var result = _cache.GetEventDescription(eventRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to CreateInstance '{eventRef}': {Fmod.ErrorString(result)}");
            return null;
        }

        return CreateInstance(desc);
    }

    public FmodEventInstance? CreateInstance(FmodEventDescription? desc)
    {
        if (desc == null || IsSuspended) return null;
        try
        {
            return desc.CreateInstance();
        }
        catch (Exception ex)
        {
            ReportPlaybackError($"Failed to CreateInstance: {ex.Message}");
            return null;
        }
    }

    public bool TryCreateInstance(string eventPath, [NotNullWhen(true)] out FmodEventInstance? instance)
    {
        instance = CreateInstance(eventPath);
        return instance != null;
    }

    public bool TryCreateInstance(Fmod.Guid eventGuid, [NotNullWhen(true)] out FmodEventInstance? instance)
    {
        instance = CreateInstance(eventGuid);
        return instance != null;
    }

    public bool TryCreateInstance(System.Guid eventGuid, [NotNullWhen(true)] out FmodEventInstance? instance) =>
        TryCreateInstance(eventGuid.ToFmodGuid(), out instance);

    public bool TryCreateInstance(FmodEventReference? eventRef, [NotNullWhen(true)] out FmodEventInstance? instance)
    {
        instance = CreateInstance(eventRef);
        return instance != null;
    }

    public bool TryCreateInstance(FmodEventDescription? desc, [NotNullWhen(true)] out FmodEventInstance? instance)
    {
        instance = CreateInstance(desc);
        return instance != null;
    }

    public void PlayOneShot(string eventPath)
    {
        if (IsSuspended) return;

        var result = _cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventPath, result);
            return;
        }

        PlayOneShot(desc);
    }

    public void PlayOneShot(string eventPath, Vector3 position)
    {
        if (IsSuspended) return;

        var result = _cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventPath, result);
            return;
        }

        PlayOneShot(desc, position);
    }

    public void PlayOneShot(string eventPath, IDictionary<string, float>? parameters)
    {
        if (IsSuspended) return;

        var result = _cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventPath, result);
            return;
        }

        PlayOneShot(desc, parameters);
    }

    public void PlayOneShot(string eventPath, Vector3 position, IDictionary<string, float>? parameters)
    {
        if (IsSuspended) return;

        var result = _cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventPath, result);
            return;
        }

        PlayOneShot(desc, position, parameters);
    }

    public void PlayOneShot(Fmod.Guid eventGuid)
    {
        if (IsSuspended) return;

        var result = _cache.GetEventDescription(eventGuid, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventGuid.ToFormattedString()}': {Fmod.ErrorString(result)}");
            return;
        }

        PlayOneShot(desc);
    }

    public void PlayOneShot(Fmod.Guid eventGuid, Vector3 position)
    {
        if (IsSuspended) return;

        var result = _cache.GetEventDescription(eventGuid, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventGuid.ToFormattedString()}' at pos: {Fmod.ErrorString(result)}");
            return;
        }

        PlayOneShot(desc, position);
    }

    public void PlayOneShot(Fmod.Guid eventGuid, IDictionary<string, float>? parameters)
    {
        if (IsSuspended) return;

        var result = _cache.GetEventDescription(eventGuid, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventGuid.ToFormattedString()}' with params: {Fmod.ErrorString(result)}");
            return;
        }

        PlayOneShot(desc, parameters);
    }

    public void PlayOneShot(Fmod.Guid eventGuid, Vector3 position, IDictionary<string, float>? parameters)
    {
        if (IsSuspended) return;

        var result = _cache.GetEventDescription(eventGuid, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventGuid.ToFormattedString()}' with params at pos: {Fmod.ErrorString(result)}");
            return;
        }

        PlayOneShot(desc, position, parameters);
    }

    public void PlayOneShot(System.Guid eventGuid) => PlayOneShot(eventGuid.ToFmodGuid());
    public void PlayOneShot(System.Guid eventGuid, Vector3 position) => PlayOneShot(eventGuid.ToFmodGuid(), position);
    public void PlayOneShot(System.Guid eventGuid, IDictionary<string, float>? parameters) => PlayOneShot(eventGuid.ToFmodGuid(), parameters);
    public void PlayOneShot(System.Guid eventGuid, Vector3 position, IDictionary<string, float>? parameters) => PlayOneShot(eventGuid.ToFmodGuid(), position, parameters);

    public void PlayOneShot(FmodEventReference? eventRef)
    {
        if (IsSuspended || eventRef == null || eventRef.IsNull) return;

        var result = _cache.GetEventDescription(eventRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventRef}': {Fmod.ErrorString(result)}");
            return;
        }

        PlayOneShot(desc);
    }

    public void PlayOneShot(FmodEventReference? eventRef, Vector3 position)
    {
        if (IsSuspended || eventRef == null || eventRef.IsNull) return;

        var result = _cache.GetEventDescription(eventRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventRef}' at pos: {Fmod.ErrorString(result)}");
            return;
        }

        PlayOneShot(desc, position);
    }

    public void PlayOneShot(FmodEventReference? eventRef, IDictionary<string, float>? parameters)
    {
        if (IsSuspended || eventRef == null || eventRef.IsNull) return;

        var result = _cache.GetEventDescription(eventRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventRef}' with params: {Fmod.ErrorString(result)}");
            return;
        }

        PlayOneShot(desc, parameters);
    }

    public void PlayOneShot(FmodEventReference? eventRef, Vector3 position, IDictionary<string, float>? parameters)
    {
        if (IsSuspended || eventRef == null || eventRef.IsNull) return;

        var result = _cache.GetEventDescription(eventRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventRef}' with params at pos: {Fmod.ErrorString(result)}");
            return;
        }

        PlayOneShot(desc, position, parameters);
    }

    public void PlayOneShot(FmodEventDescription desc, IDictionary<string, float>? parameters = null)
    {
        if (desc == null || IsSuspended) return;
        try
        {
            var instance = desc.CreateInstance();
            ApplyParameters(instance, desc, parameters);
            instance.Start();
            instance.Dispose();
        }
        catch (Exception ex)
        {
            ReportPlaybackError($"Failed to PlayOneShot: {ex.Message}");
        }
    }

    private bool ShouldStopOutsideMaxDistance(FmodEventDescription desc, Vector3 position)
    {
        if (!FmodServerConfig.StopEventsOutsideMaxDistance || _listeners == null || !_listeners.HasActiveListeners)
            return false;

        try
        {
            if (!desc.Is3D) return false;
            var (_, max) = desc.MinMaxDistance;
            return max > 0f && _listeners.DistanceSquaredToNearestListener(position) > max * max;
        }
        catch
        {
            return false;
        }
    }

    private bool ShouldStopOutsideMaxDistance(FmodEventDescription desc, Vector2 position2D)
    {
        if (!FmodServerConfig.StopEventsOutsideMaxDistance || _listeners == null || !_listeners.HasActiveListeners)
            return false;

        try
        {
            if (!desc.Is3D) return false;
            var (_, max) = desc.MinMaxDistance;
            return max > 0f && _listeners.DistanceSquaredToNearestListener(position2D) > max * max;
        }
        catch
        {
            return false;
        }
    }

    public void PlayOneShot(FmodEventDescription desc, Vector3 position, IDictionary<string, float>? parameters = null)
    {
        if (desc == null || IsSuspended) return;
        if (ShouldStopOutsideMaxDistance(desc, position)) return;

        try
        {
            var instance = desc.CreateInstance();
            var attr = Transform3D.Identity with { Origin = position };
            instance.Attributes3D = attr.ToFmodAttributes();
            ApplyParameters(instance, desc, parameters);
            instance.Start();
            instance.Dispose();
        }
        catch (Exception ex)
        {
            ReportPlaybackError($"Failed to PlayOneShot at pos: {ex.Message}");
        }
    }

    public void PlayOneShot(FmodEventDescription desc, Vector2 position, IDictionary<string, float>? parameters = null)
    {
        if (desc == null || IsSuspended) return;
        if (ShouldStopOutsideMaxDistance(desc, position)) return;

        try
        {
            var instance = desc.CreateInstance();
            var ppm = FmodServerConfig.PixelsPerMeter;
            if (ppm <= 0f) ppm = 100.0f;
            var attr = new Fmod._3DAttributes
            {
                Position = new Fmod.Vector { X = position.X / ppm, Y = 0, Z = position.Y / ppm },
                Forward = new Fmod.Vector { X = 0, Y = 0, Z = -1 },
                Up = new Fmod.Vector { X = 0, Y = 1, Z = 0 },
                Velocity = default
            };
            instance.Attributes3D = attr;
            ApplyParameters(instance, desc, parameters);
            instance.Start();
            instance.Dispose();
        }
        catch (Exception ex)
        {
            ReportPlaybackError($"Failed to PlayOneShot at 2D pos: {ex.Message}");
        }
    }

    public void PlayOneShot(string eventPath, Vector2 position, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended) return;
        var result = _cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventPath, result);
            return;
        }
        PlayOneShot(desc, position, parameters);
    }

    public void PlayOneShot(Fmod.Guid eventGuid, Vector2 position, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended) return;
        var result = _cache.GetEventDescription(eventGuid, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventGuid.ToFormattedString()}' at 2D pos: {Fmod.ErrorString(result)}");
            return;
        }
        PlayOneShot(desc, position, parameters);
    }

    public void PlayOneShot(System.Guid eventGuid, Vector2 position, IDictionary<string, float>? parameters = null) =>
        PlayOneShot(eventGuid.ToFmodGuid(), position, parameters);

    public void PlayOneShot(FmodEventReference? eventRef, Vector2 position, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended || eventRef == null || eventRef.IsNull) return;
        var result = _cache.GetEventDescription(eventRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventRef}' at 2D pos: {Fmod.ErrorString(result)}");
            return;
        }
        PlayOneShot(desc, position, parameters);
    }

    public void PlayOneShot(FmodEventDescription desc, Transform3D transform, Vector3 velocity = default, IDictionary<string, float>? parameters = null)
    {
        if (desc == null || IsSuspended) return;
        if (ShouldStopOutsideMaxDistance(desc, transform.Origin)) return;

        try
        {
            var instance = desc.CreateInstance();
            instance.Attributes3D = transform.ToFmodAttributes(velocity);
            ApplyParameters(instance, desc, parameters);
            instance.Start();
            instance.Dispose();
        }
        catch (Exception ex)
        {
            ReportPlaybackError($"Failed to PlayOneShot with transform: {ex.Message}");
        }
    }

    public void PlayOneShot(string eventPath, Transform3D transform, Vector3 velocity = default, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended) return;
        var result = _cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventPath, result);
            return;
        }
        PlayOneShot(desc, transform, velocity, parameters);
    }

    public void PlayOneShot(Fmod.Guid eventGuid, Transform3D transform, Vector3 velocity = default, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended) return;
        var result = _cache.GetEventDescription(eventGuid, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventGuid.ToFormattedString()}' with transform: {Fmod.ErrorString(result)}");
            return;
        }
        PlayOneShot(desc, transform, velocity, parameters);
    }

    public void PlayOneShot(System.Guid eventGuid, Transform3D transform, Vector3 velocity = default, IDictionary<string, float>? parameters = null) =>
        PlayOneShot(eventGuid.ToFmodGuid(), transform, velocity, parameters);

    public void PlayOneShot(FmodEventReference? eventRef, Transform3D transform, Vector3 velocity = default, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended || eventRef == null || eventRef.IsNull) return;
        var result = _cache.GetEventDescription(eventRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportPlaybackError($"Failed to PlayOneShot '{eventRef}' with transform: {Fmod.ErrorString(result)}");
            return;
        }
        PlayOneShot(desc, transform, velocity, parameters);
    }

    public FmodEventInstance? PlayOneShotAttached(string eventPath, Node3D target, PhysicsBody3D? physicsBody = null, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended || !GodotObject.IsInstanceValid(target)) return null;

        var result = _cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventPath, result);
            return null;
        }

        return PlayOneShotAttached(desc, target, physicsBody, parameters);
    }

    public FmodEventInstance? PlayOneShotAttached(Fmod.Guid eventGuid, Node3D target, PhysicsBody3D? physicsBody = null, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended || !GodotObject.IsInstanceValid(target)) return null;

        var result = _cache.GetEventDescription(eventGuid, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventGuid.ToFormattedString(), result);
            return null;
        }

        return PlayOneShotAttached(desc, target, physicsBody, parameters);
    }

    public FmodEventInstance? PlayOneShotAttached(System.Guid eventGuid, Node3D target, PhysicsBody3D? physicsBody = null, IDictionary<string, float>? parameters = null) =>
        PlayOneShotAttached(eventGuid.ToFmodGuid(), target, physicsBody, parameters);

    public FmodEventInstance? PlayOneShotAttached(FmodEventReference? eventRef, Node3D target, PhysicsBody3D? physicsBody = null, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended || !GodotObject.IsInstanceValid(target) || eventRef == null || eventRef.IsNull) return null;

        var result = _cache.GetEventDescription(eventRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventRef.ToString(), result);
            return null;
        }

        return PlayOneShotAttached(desc, target, physicsBody, parameters);
    }

    public FmodEventInstance? PlayOneShotAttached(FmodEventDescription desc, Node3D target, PhysicsBody3D? physicsBody = null, IDictionary<string, float>? parameters = null)
    {
        if (desc == null || IsSuspended || !GodotObject.IsInstanceValid(target)) return null;

        var targetPos = target.IsInsideTree() ? target.GlobalPosition : target.Position;
        if (ShouldStopOutsideMaxDistance(desc, targetPos)) return null;

        try
        {
            var instance = desc.CreateInstance();

            physicsBody ??= FmodSpatialHelper.FindPhysicsBody3D(target);
            var velocity = FmodSpatialHelper.GetVelocity(physicsBody);

            var transform = target.IsInsideTree() ? target.GlobalTransform : target.Transform;
            instance.Attributes3D = transform.ToFmodAttributes(velocity);
            ApplyParameters(instance, desc, parameters);
            instance.Start();

            _tracker.Track3D(instance, target, physicsBody, velocity, autoRelease: true, stopTrackingWhenStopped: true);
            return instance;
        }
        catch (Exception ex)
        {
            ReportPlaybackError($"Failed to PlayOneShotAttached on '{target.Name}': {ex.Message}", target);
            return null;
        }
    }

    public FmodEventInstance? PlayOneShotAttached(string eventPath, Node2D target, PhysicsBody2D? physicsBody = null, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended || !GodotObject.IsInstanceValid(target)) return null;

        var result = _cache.GetEventDescription(eventPath, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventPath, result);
            return null;
        }

        return PlayOneShotAttached(desc, target, physicsBody, parameters);
    }

    public FmodEventInstance? PlayOneShotAttached(Fmod.Guid eventGuid, Node2D target, PhysicsBody2D? physicsBody = null, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended || !GodotObject.IsInstanceValid(target)) return null;

        var result = _cache.GetEventDescription(eventGuid, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventGuid.ToFormattedString(), result);
            return null;
        }

        return PlayOneShotAttached(desc, target, physicsBody, parameters);
    }

    public FmodEventInstance? PlayOneShotAttached(System.Guid eventGuid, Node2D target, PhysicsBody2D? physicsBody = null, IDictionary<string, float>? parameters = null) =>
        PlayOneShotAttached(eventGuid.ToFmodGuid(), target, physicsBody, parameters);

    public FmodEventInstance? PlayOneShotAttached(FmodEventReference? eventRef, Node2D target, PhysicsBody2D? physicsBody = null, IDictionary<string, float>? parameters = null)
    {
        if (IsSuspended || !GodotObject.IsInstanceValid(target) || eventRef == null || eventRef.IsNull) return null;

        var result = _cache.GetEventDescription(eventRef, out var desc);
        if (result != Fmod.Result.Ok || desc == null)
        {
            ReportMissingEvent(eventRef.ToString(), result);
            return null;
        }

        return PlayOneShotAttached(desc, target, physicsBody, parameters);
    }

    public FmodEventInstance? PlayOneShotAttached(FmodEventDescription desc, Node2D target, PhysicsBody2D? physicsBody = null, IDictionary<string, float>? parameters = null)
    {
        if (desc == null || IsSuspended || !GodotObject.IsInstanceValid(target)) return null;

        var targetPos = target.IsInsideTree() ? target.GlobalPosition : target.Position;
        if (ShouldStopOutsideMaxDistance(desc, targetPos)) return null;

        try
        {
            var instance = desc.CreateInstance();

            physicsBody ??= FmodSpatialHelper.FindPhysicsBody2D(target);
            var velocity = FmodSpatialHelper.GetVelocity(physicsBody);

            var ppm = FmodServerConfig.PixelsPerMeter;
            var transform = target.IsInsideTree() ? target.GlobalTransform : target.Transform;
            instance.Attributes3D = transform.ToFmodAttributes(ppm, velocity);
            ApplyParameters(instance, desc, parameters);
            instance.Start();

            _tracker.Track2D(instance, target, physicsBody, velocity, autoRelease: true, stopTrackingWhenStopped: true);
            return instance;
        }
        catch (Exception ex)
        {
            ReportPlaybackError($"Failed to PlayOneShotAttached on '{target.Name}': {ex.Message}", target);
            return null;
        }
    }

    public bool AttachInstance(
        FmodEventInstance? instance,
        Node3D target,
        PhysicsBody3D? physicsBody = null,
        bool stopTrackingWhenStopped = true)
    {
        if (instance == null || instance.IsDisposed || !GodotObject.IsInstanceValid(target))
            return false;

        physicsBody ??= FmodSpatialHelper.FindPhysicsBody3D(target);
        var velocity = FmodSpatialHelper.GetVelocity(physicsBody);

        try
        {
            var transform = target.IsInsideTree() ? target.GlobalTransform : target.Transform;
            instance.Attributes3D = transform.ToFmodAttributes(velocity);
        }
        catch (Exception ex)
        {
            ReportPlaybackError($"Failed to set initial 3D attributes on '{target.Name}': {ex.Message}", target);
            return false;
        }

        _tracker.Track3D(instance, target, physicsBody, velocity, autoRelease: false, stopTrackingWhenStopped);
        return true;
    }

    public bool AttachInstance(
        FmodEventInstance? instance,
        Node2D target,
        PhysicsBody2D? physicsBody = null,
        bool stopTrackingWhenStopped = true)
    {
        if (instance == null || instance.IsDisposed || !GodotObject.IsInstanceValid(target))
            return false;

        physicsBody ??= FmodSpatialHelper.FindPhysicsBody2D(target);
        var velocity = FmodSpatialHelper.GetVelocity(physicsBody);

        var ppm = FmodServerConfig.PixelsPerMeter;
        try
        {
            var transform = target.IsInsideTree() ? target.GlobalTransform : target.Transform;
            instance.Attributes3D = transform.ToFmodAttributes(ppm, velocity);
        }
        catch (Exception ex)
        {
            ReportPlaybackError($"Failed to set initial 2D attributes on '{target.Name}': {ex.Message}", target);
            return false;
        }

        _tracker.Track2D(instance, target, physicsBody, velocity, autoRelease: false, stopTrackingWhenStopped);
        return true;
    }

    public bool DetachInstance(FmodEventInstance? instance) => _tracker.DetachInstance(instance);

    public int DetachInstances(Node? target) => _tracker.DetachInstances(target);

    public void DetachAllInstances() => _tracker.DetachAllInstances();

    public bool IsInstanceAttached(FmodEventInstance? instance) => _tracker.IsInstanceAttached(instance);
    public bool IsInstanceOrphaned(FmodEventInstance? instance) => _tracker.IsInstanceOrphaned(instance);
}
