using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Tracks 3D position over time and computes smoothed velocity with teleport detection,
///     maximum speed clamping, and physics body integration. Zero GC allocations.
/// </summary>
public struct FmodVelocityTracker3D
{
    public Vector3 LastPosition;
    public Vector3 SmoothedVelocity;
    public bool HasLastPosition;

    public void Reset()
    {
        LastPosition = Vector3.Zero;
        SmoothedVelocity = Vector3.Zero;
        HasLastPosition = false;
    }

    public void Reset(Vector3 initialPosition)
    {
        LastPosition = initialPosition;
        SmoothedVelocity = Vector3.Zero;
        HasLastPosition = true;
    }

    /// <summary>
    ///     Calculates smoothed velocity for the current frame.
    ///     Uses physics body velocity if valid; otherwise computes displacement-based velocity.
    ///     Teleports (> 20m in a frame) reset velocity to zero to avoid violent audio Doppler spikes.
    ///     Velocities above 50 m/s are clamped.
    /// </summary>
    public Vector3 CalculateVelocity(
        Vector3 currentPosition,
        double delta,
        PhysicsBody3D? physicsBody = null,
        float maxDisplacementSquared = 400f, // > 20m
        float maxSpeedSquared = 2500f, // > 50 m/s
        float maxSpeed = 50f,
        float smoothingSpeed = 10f)
    {
        if (physicsBody != null && GodotObject.IsInstanceValid(physicsBody))
            return FmodSpatialHelper.GetVelocity(physicsBody);

        var velocity = Vector3.Zero;
        if (delta > 0 && HasLastPosition)
        {
            var diff = currentPosition - LastPosition;
            if (diff.LengthSquared() > maxDisplacementSquared)
            {
                velocity = Vector3.Zero;
                SmoothedVelocity = Vector3.Zero;
            }
            else
            {
                velocity = diff / (float)delta;
                if (velocity.LengthSquared() > maxSpeedSquared) velocity = velocity.Normalized() * maxSpeed;
            }
        }

        LastPosition = currentPosition;
        HasLastPosition = true;

        SmoothedVelocity = SmoothedVelocity.Lerp(velocity, Mathf.Min(1.0f, (float)delta * smoothingSpeed));
        return SmoothedVelocity;
    }
}

/// <summary>
///     Tracks 2D position over time and computes smoothed velocity in pixel coordinates with teleport detection,
///     maximum speed clamping, and physics body integration. Zero GC allocations.
/// </summary>
public struct FmodVelocityTracker2D
{
    public Vector2 LastPosition;
    public Vector2 SmoothedVelocity;
    public bool HasLastPosition;

    public void Reset()
    {
        LastPosition = Vector2.Zero;
        SmoothedVelocity = Vector2.Zero;
        HasLastPosition = false;
    }

    public void Reset(Vector2 initialPosition)
    {
        LastPosition = initialPosition;
        SmoothedVelocity = Vector2.Zero;
        HasLastPosition = true;
    }

    /// <summary>
    ///     Calculates smoothed velocity in pixel coordinates for the current frame.
    ///     Teleports (> 2000px or > 20m) reset velocity to zero.
    ///     Velocities above 50 m/s (in pixels) are clamped.
    /// </summary>
    public Vector2 CalculateVelocity(
        Vector2 currentPosition,
        double delta,
        PhysicsBody2D? physicsBody = null,
        float pixelsPerMeter = 100.0f,
        float smoothingSpeed = 10f)
    {
        if (physicsBody != null && GodotObject.IsInstanceValid(physicsBody))
            return FmodSpatialHelper.GetVelocity(physicsBody);

        var velocity = Vector2.Zero;
        if (delta > 0 && HasLastPosition)
        {
            var diff = currentPosition - LastPosition;
            var teleportThresholdPx = 20f * pixelsPerMeter;
            if (diff.LengthSquared() > teleportThresholdPx * teleportThresholdPx)
            {
                velocity = Vector2.Zero;
                SmoothedVelocity = Vector2.Zero;
            }
            else
            {
                velocity = diff / (float)delta;
                var maxSpeedPx = 50f * pixelsPerMeter;
                if (velocity.LengthSquared() > maxSpeedPx * maxSpeedPx) velocity = velocity.Normalized() * maxSpeedPx;
            }
        }

        LastPosition = currentPosition;
        HasLastPosition = true;

        SmoothedVelocity = SmoothedVelocity.Lerp(velocity, Mathf.Min(1.0f, (float)delta * smoothingSpeed));
        return SmoothedVelocity;
    }
}

/// <summary>
///     Helper utilities for spatial audio calculations and physics hierarchy queries.
/// </summary>
public static class FmodSpatialHelper
{
    /// <summary>
    ///     Traverses the parent hierarchy upward from <paramref name="startNode" /> to find the nearest
    ///     <see cref="PhysicsBody3D" /> (such as <see cref="CharacterBody3D" /> or <see cref="RigidBody3D" />).
    /// </summary>
    public static PhysicsBody3D? FindPhysicsBody3D(Node? startNode)
    {
        var current = startNode;
        while (current != null)
        {
            if (current is PhysicsBody3D pb) return pb;
            current = current.GetParent();
        }

        return null;
    }

    /// <summary>
    ///     Traverses the parent hierarchy upward from <paramref name="startNode" /> to find the nearest
    ///     <see cref="PhysicsBody2D" /> (such as <see cref="CharacterBody2D" /> or <see cref="RigidBody2D" />).
    /// </summary>
    public static PhysicsBody2D? FindPhysicsBody2D(Node? startNode)
    {
        var current = startNode;
        while (current != null)
        {
            if (current is PhysicsBody2D pb) return pb;
            current = current.GetParent();
        }

        return null;
    }

    /// <summary>
    ///     Extracts linear velocity from a <see cref="PhysicsBody3D" />, whether it is a
    ///     <see cref="CharacterBody3D" /> or <see cref="RigidBody3D" />.
    /// </summary>
    public static Vector3 GetVelocity(PhysicsBody3D? body)
    {
        if (body == null || !GodotObject.IsInstanceValid(body)) return Vector3.Zero;
        if (body is CharacterBody3D cb) return cb.Velocity;
        if (body is RigidBody3D rb) return rb.LinearVelocity;
        return Vector3.Zero;
    }

    /// <summary>
    ///     Extracts linear velocity from a <see cref="PhysicsBody2D" />, whether it is a
    ///     <see cref="CharacterBody2D" /> or <see cref="RigidBody2D" />.
    /// </summary>
    public static Vector2 GetVelocity(PhysicsBody2D? body)
    {
        if (body == null || !GodotObject.IsInstanceValid(body)) return Vector2.Zero;
        if (body is CharacterBody2D cb) return cb.Velocity;
        if (body is RigidBody2D rb) return rb.LinearVelocity;
        return Vector2.Zero;
    }
}