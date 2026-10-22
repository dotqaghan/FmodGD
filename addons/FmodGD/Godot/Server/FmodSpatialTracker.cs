using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using Addons.FmodGD.Studio;
using Addons.FmodGD.Interop;

namespace Addons.FmodGD;

using Interop_Fmod = Interop.Fmod;

/// <summary>
/// Manages spatial tracking for 2D and 3D attached audio event instances, including
/// velocity smoothing, Doppler teleport protection, orphan detection, and zero-allocation object pooling.
/// </summary>
internal sealed class FmodSpatialTracker
{
    private sealed class AttachedInstance3D
    {
        public FmodEventInstance Instance = null!;
        public Node3D? Target;
        public PhysicsBody3D? PhysicsBody;
        public FmodVelocityTracker3D VelocityTracker;
        public bool IsOrphaned;
        public bool AutoRelease;
        public bool StopTrackingWhenStopped;
        public bool HasStarted;

        public void Reset()
        {
            Instance = null!;
            Target = null;
            PhysicsBody = null;
            VelocityTracker.Reset();
            IsOrphaned = false;
            AutoRelease = false;
            StopTrackingWhenStopped = true;
            HasStarted = false;
        }

        public Vector3 GetVelocity(double delta)
        {
            if (Target != null && GodotObject.IsInstanceValid(Target))
            {
                var pos = Target.IsInsideTree() ? Target.GlobalPosition : Target.Position;
                return VelocityTracker.CalculateVelocity(pos, delta, PhysicsBody);
            }
            return Vector3.Zero;
        }
    }

    private sealed class AttachedInstance2D
    {
        public FmodEventInstance Instance = null!;
        public Node2D? Target;
        public PhysicsBody2D? PhysicsBody;
        public FmodVelocityTracker2D VelocityTracker;
        public bool IsOrphaned;
        public bool AutoRelease;
        public bool StopTrackingWhenStopped;
        public bool HasStarted;

        public void Reset()
        {
            Instance = null!;
            Target = null;
            PhysicsBody = null;
            VelocityTracker.Reset();
            IsOrphaned = false;
            AutoRelease = false;
            StopTrackingWhenStopped = true;
            HasStarted = false;
        }

        public Vector2 GetVelocity(double delta, float pixelsPerMeter)
        {
            if (Target != null && GodotObject.IsInstanceValid(Target))
            {
                var pos = Target.IsInsideTree() ? Target.GlobalPosition : Target.Position;
                return VelocityTracker.CalculateVelocity(pos, delta, PhysicsBody, pixelsPerMeter);
            }
            return Vector2.Zero;
        }
    }

    private readonly System.Threading.Lock _lock = new();
    private readonly List<AttachedInstance3D> _attachedInstances3D = new();
    private readonly Stack<AttachedInstance3D> _pool3D = new();
    private readonly List<AttachedInstance2D> _attachedInstances2D = new();
    private readonly Stack<AttachedInstance2D> _pool2D = new();

    public int ActiveInstancesCount
    {
        get
        {
            lock (_lock)
                return _attachedInstances3D.Count + _attachedInstances2D.Count;
        }
    }

    internal void Track3D(
        FmodEventInstance instance,
        Node3D target,
        PhysicsBody3D? physicsBody,
        Vector3 initialVelocity,
        bool autoRelease = false,
        bool stopTrackingWhenStopped = true)
    {
        lock (_lock)
        {
            var targetPos = target.IsInsideTree() ? target.GlobalPosition : target.Position;

            // Find existing instance to update in-place
            for (int i = 0; i < _attachedInstances3D.Count; i++)
            {
                var existing = _attachedInstances3D[i];
                if (existing.Instance == instance)
                {
                    existing.Target = target;
                    existing.PhysicsBody = physicsBody;
                    existing.AutoRelease = autoRelease;
                    existing.StopTrackingWhenStopped = stopTrackingWhenStopped;
                    existing.HasStarted = autoRelease;
                    existing.IsOrphaned = false;
                    existing.VelocityTracker.Reset(targetPos);
                    existing.VelocityTracker.SmoothedVelocity = initialVelocity;
                    return;
                }
            }

            DetachInstance2DInternal(instance);

            var attached = _pool3D.Count > 0 ? _pool3D.Pop() : new AttachedInstance3D();
            attached.Instance = instance;
            attached.Target = target;
            attached.PhysicsBody = physicsBody;
            attached.AutoRelease = autoRelease;
            attached.StopTrackingWhenStopped = stopTrackingWhenStopped;
            attached.HasStarted = autoRelease;
            attached.VelocityTracker.Reset(targetPos);
            attached.VelocityTracker.SmoothedVelocity = initialVelocity;
            attached.IsOrphaned = false;
            _attachedInstances3D.Add(attached);
        }
    }

    internal void Track2D(
        FmodEventInstance instance,
        Node2D target,
        PhysicsBody2D? physicsBody,
        Vector2 initialVelocity,
        bool autoRelease = false,
        bool stopTrackingWhenStopped = true)
    {
        lock (_lock)
        {
            var targetPos = target.IsInsideTree() ? target.GlobalPosition : target.Position;

            // Find existing instance to update in-place
            for (int i = 0; i < _attachedInstances2D.Count; i++)
            {
                var existing = _attachedInstances2D[i];
                if (existing.Instance == instance)
                {
                    existing.Target = target;
                    existing.PhysicsBody = physicsBody;
                    existing.AutoRelease = autoRelease;
                    existing.StopTrackingWhenStopped = stopTrackingWhenStopped;
                    existing.HasStarted = autoRelease;
                    existing.IsOrphaned = false;
                    existing.VelocityTracker.Reset(targetPos);
                    existing.VelocityTracker.SmoothedVelocity = initialVelocity;
                    return;
                }
            }

            DetachInstance3DInternal(instance);

            var attached = _pool2D.Count > 0 ? _pool2D.Pop() : new AttachedInstance2D();
            attached.Instance = instance;
            attached.Target = target;
            attached.PhysicsBody = physicsBody;
            attached.AutoRelease = autoRelease;
            attached.StopTrackingWhenStopped = stopTrackingWhenStopped;
            attached.HasStarted = autoRelease;
            attached.VelocityTracker.Reset(targetPos);
            attached.VelocityTracker.SmoothedVelocity = initialVelocity;
            attached.IsOrphaned = false;
            _attachedInstances2D.Add(attached);
        }
    }

    internal bool DetachInstance(FmodEventInstance? instance)
    {
        if (instance == null) return false;
        lock (_lock)
        {
            bool detached = DetachInstance3DInternal(instance);
            detached |= DetachInstance2DInternal(instance);
            return detached;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RemoveAtSwap3D(int index)
    {
        int last = _attachedInstances3D.Count - 1;
        _attachedInstances3D[index] = _attachedInstances3D[last];
        _attachedInstances3D.RemoveAt(last);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RemoveAtSwap2D(int index)
    {
        int last = _attachedInstances2D.Count - 1;
        _attachedInstances2D[index] = _attachedInstances2D[last];
        _attachedInstances2D.RemoveAt(last);
    }

    private bool DetachInstance3DInternal(FmodEventInstance instance)
    {
        for (int i = 0; i < _attachedInstances3D.Count; i++)
        {
            var item = _attachedInstances3D[i];
            if (item.Instance == instance)
            {
                item.Reset();
                _pool3D.Push(item);
                RemoveAtSwap3D(i);
                return true;
            }
        }
        return false;
    }

    private bool DetachInstance2DInternal(FmodEventInstance instance)
    {
        for (int i = 0; i < _attachedInstances2D.Count; i++)
        {
            var item = _attachedInstances2D[i];
            if (item.Instance == instance)
            {
                item.Reset();
                _pool2D.Push(item);
                RemoveAtSwap2D(i);
                return true;
            }
        }
        return false;
    }

    internal int DetachInstances(Node? target)
    {
        if (target == null) return 0;
        int detachedCount = 0;
        lock (_lock)
        {
            for (int i = _attachedInstances3D.Count - 1; i >= 0; i--)
            {
                var item = _attachedInstances3D[i];
                if (item.Target == target)
                {
                    item.Reset();
                    _pool3D.Push(item);
                    RemoveAtSwap3D(i);
                    detachedCount++;
                }
            }

            for (int i = _attachedInstances2D.Count - 1; i >= 0; i--)
            {
                var item = _attachedInstances2D[i];
                if (item.Target == target)
                {
                    item.Reset();
                    _pool2D.Push(item);
                    RemoveAtSwap2D(i);
                    detachedCount++;
                }
            }
        }
        return detachedCount;
    }

    internal bool IsInstanceAttached(FmodEventInstance? instance)
    {
        if (instance == null) return false;
        lock (_lock)
        {
            for (int i = 0; i < _attachedInstances3D.Count; i++)
            {
                if (_attachedInstances3D[i].Instance == instance) return true;
            }
            for (int i = 0; i < _attachedInstances2D.Count; i++)
            {
                if (_attachedInstances2D[i].Instance == instance) return true;
            }
            return false;
        }
    }

    internal bool IsInstanceOrphaned(FmodEventInstance? instance)
    {
        if (instance == null) return false;
        lock (_lock)
        {
            for (int i = 0; i < _attachedInstances3D.Count; i++)
            {
                if (_attachedInstances3D[i].Instance == instance) return _attachedInstances3D[i].IsOrphaned;
            }
            for (int i = 0; i < _attachedInstances2D.Count; i++)
            {
                if (_attachedInstances2D[i].Instance == instance) return _attachedInstances2D[i].IsOrphaned;
            }
            return false;
        }
    }

    internal void Update(double delta, float pixelsPerMeter)
    {
        lock (_lock)
        {
            // 1. Process attached 3D instances
            for (int i = _attachedInstances3D.Count - 1; i >= 0; i--)
            {
                var item = _attachedInstances3D[i];
                if (item.Instance == null || item.Instance.IsDisposed)
                {
                    item.Reset();
                    _pool3D.Push(item);
                    RemoveAtSwap3D(i);
                    continue;
                }

                Interop_Fmod.Studio.PlaybackState state;
                try
                {
                    state = item.Instance.PlaybackState;
                }
                catch
                {
                    if (item.AutoRelease)
                    {
                        item.Instance.Dispose();
                    }
                    item.Reset();
                    _pool3D.Push(item);
                    RemoveAtSwap3D(i);
                    continue;
                }

                if (state == Interop_Fmod.Studio.PlaybackState.Playing || state == Fmod.Studio.PlaybackState.Starting)
                {
                    item.HasStarted = true;
                }

                if (state == Fmod.Studio.PlaybackState.Stopped)
                {
                    if (item.AutoRelease)
                    {
                        item.Instance.Dispose();
                        item.Reset();
                        _pool3D.Push(item);
                        RemoveAtSwap3D(i);
                        continue;
                    }

                    if (item.StopTrackingWhenStopped && item.HasStarted)
                    {
                        // Stop tracking user instance without disposing native handle
                        item.Reset();
                        _pool3D.Push(item);
                        RemoveAtSwap3D(i);
                        continue;
                    }

                    // Keep in list if instance hasn't started yet or StopTrackingWhenStopped == false
                }

                if (!item.IsOrphaned)
                {
                    if (!GodotObject.IsInstanceValid(item.Target))
                    {
                        if (item.AutoRelease)
                        {
                            item.IsOrphaned = true;
                        }
                        else
                        {
                            // Target freed for user instance: stop tracking, DO NOT dispose
                            item.Reset();
                            _pool3D.Push(item);
                            RemoveAtSwap3D(i);
                            continue;
                        }
                    }
                    else
                    {
                        var velocity = item.GetVelocity(delta);
                        var transform = item.Target.IsInsideTree() ? item.Target.GlobalTransform : item.Target.Transform;
                        try
                        {
                            item.Instance.Attributes3D = transform.ToFmodAttributes(velocity);
                        }
                        catch (Exception ex)
                        {
                            FmodDiagnostics.LogWarning($"Failed to update 3D attributes on '{item.Target?.Name}': {ex.Message}");
                            item.IsOrphaned = true;
                        }
                    }
                }
            }

            // 2. Process attached 2D instances
            for (int i = _attachedInstances2D.Count - 1; i >= 0; i--)
            {
                var item = _attachedInstances2D[i];
                if (item.Instance == null || item.Instance.IsDisposed)
                {
                    item.Reset();
                    _pool2D.Push(item);
                    RemoveAtSwap2D(i);
                    continue;
                }

                Interop_Fmod.Studio.PlaybackState state;
                try
                {
                    state = item.Instance.PlaybackState;
                }
                catch
                {
                    if (item.AutoRelease)
                    {
                        item.Instance.Dispose();
                    }
                    item.Reset();
                    _pool2D.Push(item);
                    RemoveAtSwap2D(i);
                    continue;
                }

                if (state == Fmod.Studio.PlaybackState.Playing || state == Fmod.Studio.PlaybackState.Starting)
                {
                    item.HasStarted = true;
                }

                if (state == Fmod.Studio.PlaybackState.Stopped)
                {
                    if (item.AutoRelease)
                    {
                        item.Instance.Dispose();
                        item.Reset();
                        _pool2D.Push(item);
                        RemoveAtSwap2D(i);
                        continue;
                    }

                    if (item.StopTrackingWhenStopped && item.HasStarted)
                    {
                        // Stop tracking user instance without disposing native handle
                        item.Reset();
                        _pool2D.Push(item);
                        RemoveAtSwap2D(i);
                        continue;
                    }

                    // Keep in list if instance hasn't started yet or StopTrackingWhenStopped == false
                }

                if (!item.IsOrphaned)
                {
                    if (!GodotObject.IsInstanceValid(item.Target))
                    {
                        if (item.AutoRelease)
                        {
                            item.IsOrphaned = true;
                        }
                        else
                        {
                            // Target freed for user instance: stop tracking, DO NOT dispose
                            item.Reset();
                            _pool2D.Push(item);
                            RemoveAtSwap2D(i);
                            continue;
                        }
                    }
                    else
                    {
                        var velocity = item.GetVelocity(delta, pixelsPerMeter);
                        var transform = item.Target.IsInsideTree() ? item.Target.GlobalTransform : item.Target.Transform;
                        try
                        {
                            item.Instance.Attributes3D = transform.ToFmodAttributes(pixelsPerMeter, velocity);
                        }
                        catch (Exception ex)
                        {
                            FmodDiagnostics.LogWarning($"Failed to update 2D attributes on '{item.Target?.Name}': {ex.Message}");
                            item.IsOrphaned = true;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Detaches all tracked instances across both 2D and 3D.
    /// Auto-release instances are disposed; user-managed instances remain valid.
    /// Pooled structures are recycled.
    /// </summary>
    internal void DetachAllInstances()
    {
        lock (_lock)
        {
            for (int i = _attachedInstances3D.Count - 1; i >= 0; i--)
            {
                var item = _attachedInstances3D[i];
                if (item.AutoRelease && item.Instance != null && !item.Instance.IsDisposed)
                {
                    item.Instance.Dispose();
                }
                item.Reset();
                _pool3D.Push(item);
            }
            _attachedInstances3D.Clear();

            for (int i = _attachedInstances2D.Count - 1; i >= 0; i--)
            {
                var item = _attachedInstances2D[i];
                if (item.AutoRelease && item.Instance != null && !item.Instance.IsDisposed)
                {
                    item.Instance.Dispose();
                }
                item.Reset();
                _pool2D.Push(item);
            }
            _attachedInstances2D.Clear();
        }
    }

    internal void Clear()
    {
        lock (_lock)
        {
            DetachAllInstances();
            _pool3D.Clear();
            _pool2D.Clear();
        }
    }
}
