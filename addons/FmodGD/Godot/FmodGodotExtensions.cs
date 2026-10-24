using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Addons.FmodGD.Interop;
using Addons.FmodGD.Studio;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Contains helper methods to convert between FMOD and Godot data types
/// </summary>
public static class FmodGodotExtensions
{
    extension(Vector3 v)
    {
        /// <summary>
        ///     Casts vector into a FMOD vector
        /// </summary>
        /// <returns>
        ///     The equivalent FMOD vector
        /// </returns>
        public Fmod.Vector AsFmodVector()
        {
            return Unsafe.As<Vector3, Fmod.Vector>(ref v);
        }
    }

    extension(Transform3D t)
    {
        /// <summary>
        ///     Converts the Transform3D into an FMOD Attributes_3D
        /// </summary>
        /// <returns>
        ///     The converted FMOD Attributes_3D
        /// </returns>
        public Fmod._3DAttributes ToFmodAttributes(Vector3 velocity = default)
        {
            var forward = t.Basis.Z.LengthSquared() > 0 ? -t.Basis.Z.Normalized() : -Vector3.Back;
            var up = t.Basis.Y.LengthSquared() > 0 ? t.Basis.Y.Normalized() : Vector3.Up;

            return new Fmod._3DAttributes
            {
                Position = t.Origin.AsFmodVector(),
                Forward = forward.AsFmodVector(),
                Up = up.AsFmodVector(),
                Velocity = velocity.AsFmodVector()
            };
        }
    }

    extension(Transform2D t)
    {
        /// <summary>
        ///     Converts the Transform2D into FMOD 3D Attributes mapped to the 2D plane (Godot X -> FMOD +X, Godot Y -> FMOD +Z).
        ///     Default forward direction in Godot 2D points towards screen top (-Y), which maps to FMOD -Z (forward in FMOD RHS).
        /// </summary>
        /// <returns>
        ///     The converted FMOD Attributes_3D
        /// </returns>
        public Fmod._3DAttributes ToFmodAttributes(float pixelsPerMeter = 100.0f, Vector2 velocity = default)
        {
            var ppm = pixelsPerMeter > 0f ? pixelsPerMeter : 100.0f;
            var f2d = t.Y.LengthSquared() > 0 ? -t.Y.Normalized() : Vector2.Up;

            return new Fmod._3DAttributes
            {
                Position = new Fmod.Vector { X = t.Origin.X / ppm, Y = 0, Z = t.Origin.Y / ppm },
                Forward = new Fmod.Vector { X = f2d.X, Y = 0, Z = f2d.Y },
                Up = new Fmod.Vector { X = 0, Y = 1, Z = 0 },
                Velocity = new Fmod.Vector { X = velocity.X / ppm, Y = 0, Z = velocity.Y / ppm }
            };
        }
    }

    extension(Fmod.Guid guid)
    {
        /// <summary>
        ///     Converts the FMOD Guid to a standard System.Guid.
        /// </summary>
        public Guid ToSystemGuid()
        {
            return Unsafe.As<Fmod.Guid, Guid>(ref guid);
        }

        /// <summary>
        ///     Helper method to convert GUID into a formatted string
        /// </summary>
        /// <returns>
        ///     The formatted string in standard format {xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx}
        /// </returns>
        public string ToFormattedString()
        {
            var systemGuid = Unsafe.As<Fmod.Guid, Guid>(ref guid);
            return systemGuid.ToString("B");
        }

        /// <summary>
        ///     Attempts to parse a formatted GUID string into an FMOD Guid.
        /// </summary>
        public static bool TryParse(string? guidStr, out Fmod.Guid parsedGuid)
        {
            parsedGuid = default;
            if (string.IsNullOrWhiteSpace(guidStr)) return false;
            if (Guid.TryParse(guidStr, out var systemGuid))
            {
                parsedGuid = Unsafe.As<Guid, Fmod.Guid>(ref systemGuid);
                return true;
            }

            return false;
        }
    }

    extension(Guid systemGuid)
    {
        /// <summary>
        ///     Converts the standard System.Guid to an FMOD Guid.
        /// </summary>
        public Fmod.Guid ToFmodGuid()
        {
            return Unsafe.As<Guid, Fmod.Guid>(ref systemGuid);
        }
    }

    extension(Fmod.Studio.ParameterId id)
    {
        /// <summary>
        ///     Converts the 64-bit parameter ID components into a single unsigned 64-bit integer.
        /// </summary>
        public ulong ToUInt64()
        {
            return ((ulong)id.Data1 << 32) | id.Data2;
        }

        /// <summary>
        ///     Formats the parameter ID as a 16-character hexadecimal string.
        /// </summary>
        public string ToHexString()
        {
            return id.ToUInt64().ToString("x16");
        }
    }

    extension(ulong numericId)
    {
        /// <summary>
        ///     Packs a 64-bit numeric parameter ID into an FMOD Studio ParameterId struct.
        /// </summary>
        public Fmod.Studio.ParameterId ToFmodParameterId()
        {
            return new Fmod.Studio.ParameterId
            {
                Data1 = (uint)(numericId >> 32),
                Data2 = (uint)(numericId & 0xFFFFFFFF)
            };
        }
    }

    /// <summary>
    ///     Attempts to parse a 16-character hexadecimal string into an FMOD Studio ParameterId.
    /// </summary>
    public static bool TryParseParameterId(string? str, out Fmod.Studio.ParameterId parsedId)
    {
        parsedId = default;
        if (string.IsNullOrEmpty(str) || str.Length != 16) return false;
        if (ulong.TryParse(str, NumberStyles.HexNumber, null, out var numericId))
        {
            parsedId = numericId.ToFmodParameterId();
            return true;
        }

        return false;
    }

    extension(Node3D node)
    {
        /// <summary>
        ///     Plays an FMOD one-shot event attached to this Node3D, tracking its position and velocity across frames.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(string eventPath, PhysicsBody3D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventPath, node, physicsBody, parameters);
        }

        /// <summary>
        ///     Plays an FMOD one-shot event attached to this Node3D using an FMOD GUID.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(Fmod.Guid eventGuid, PhysicsBody3D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventGuid, node, physicsBody, parameters);
        }

        /// <summary>
        ///     Plays an FMOD one-shot event attached to this Node3D using a standard System.Guid.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(Guid eventGuid, PhysicsBody3D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventGuid.ToFmodGuid(), node, physicsBody, parameters);
        }

        /// <summary>
        ///     Plays an FMOD one-shot event attached to this Node3D using an FmodEventReference.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(FmodEventReference? eventRef, PhysicsBody3D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventRef, node, physicsBody, parameters);
        }

        /// <summary>
        ///     Attaches an existing FMOD EventInstance to this Node3D for continuous position/velocity tracking.
        /// </summary>
        public bool AttachFmodInstance(FmodEventInstance? instance, PhysicsBody3D? physicsBody = null,
            bool stopTrackingWhenStopped = true)
        {
            return FmodServer.Playback.AttachInstance(instance, node, physicsBody, stopTrackingWhenStopped);
        }

        /// <summary>
        ///     Detaches all FMOD instances currently attached to this Node3D.
        /// </summary>
        public int DetachFmodInstances()
        {
            return FmodServer.Playback.DetachInstances(node);
        }

        /// <summary>
        ///     Creates an instance of an event by path and optionally attaches it to this Node3D.
        /// </summary>
        public FmodEventInstance? CreateFmodInstance(string eventPath, bool attach = false,
            PhysicsBody3D? physicsBody = null)
        {
            var inst = FmodServer.Playback.CreateInstance(eventPath);
            if (attach && inst != null) FmodServer.Playback.AttachInstance(inst, node, physicsBody);
            return inst;
        }

        /// <summary>
        ///     Creates an instance of an event using an FmodEventReference and optionally attaches it to this Node3D.
        /// </summary>
        public FmodEventInstance? CreateFmodInstance(FmodEventReference? eventRef, bool attach = false,
            PhysicsBody3D? physicsBody = null)
        {
            var inst = FmodServer.Playback.CreateInstance(eventRef);
            if (attach && inst != null) FmodServer.Playback.AttachInstance(inst, node, physicsBody);
            return inst;
        }
    }

    extension(Node2D node)
    {
        /// <summary>
        ///     Plays an FMOD one-shot event attached to this Node2D, tracking its position and velocity across frames.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(string eventPath, PhysicsBody2D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventPath, node, physicsBody, parameters);
        }

        /// <summary>
        ///     Plays an FMOD one-shot event attached to this Node2D using an FMOD GUID.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(Fmod.Guid eventGuid, PhysicsBody2D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventGuid, node, physicsBody, parameters);
        }

        /// <summary>
        ///     Plays an FMOD one-shot event attached to this Node2D using a standard System.Guid.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(Guid eventGuid, PhysicsBody2D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventGuid.ToFmodGuid(), node, physicsBody, parameters);
        }

        /// <summary>
        ///     Plays an FMOD one-shot event attached to this Node2D using an FmodEventReference.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(FmodEventReference? eventRef, PhysicsBody2D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventRef, node, physicsBody, parameters);
        }

        /// <summary>
        ///     Attaches an existing FMOD EventInstance to this Node2D for continuous position/velocity tracking.
        /// </summary>
        public bool AttachFmodInstance(FmodEventInstance? instance, PhysicsBody2D? physicsBody = null,
            bool stopTrackingWhenStopped = true)
        {
            return FmodServer.Playback.AttachInstance(instance, node, physicsBody, stopTrackingWhenStopped);
        }

        /// <summary>
        ///     Detaches all FMOD instances currently attached to this Node2D.
        /// </summary>
        public int DetachFmodInstances()
        {
            return FmodServer.Playback.DetachInstances(node);
        }

        /// <summary>
        ///     Creates an instance of an event by path and optionally attaches it to this Node2D.
        /// </summary>
        public FmodEventInstance? CreateFmodInstance(string eventPath, bool attach = false,
            PhysicsBody2D? physicsBody = null)
        {
            var inst = FmodServer.Playback.CreateInstance(eventPath);
            if (attach && inst != null) FmodServer.Playback.AttachInstance(inst, node, physicsBody);
            return inst;
        }

        /// <summary>
        ///     Creates an instance of an event using an FmodEventReference and optionally attaches it to this Node2D.
        /// </summary>
        public FmodEventInstance? CreateFmodInstance(FmodEventReference? eventRef, bool attach = false,
            PhysicsBody2D? physicsBody = null)
        {
            var inst = FmodServer.Playback.CreateInstance(eventRef);
            if (attach && inst != null) FmodServer.Playback.AttachInstance(inst, node, physicsBody);
            return inst;
        }
    }

    extension(FmodEventInstance? instance)
    {
        /// <summary>
        ///     Attaches this EventInstance to a Node3D for continuous position and velocity tracking.
        /// </summary>
        public bool AttachTo(Node3D target, PhysicsBody3D? physicsBody = null, bool stopTrackingWhenStopped = true)
        {
            return FmodServer.Playback.AttachInstance(instance, target, physicsBody, stopTrackingWhenStopped);
        }

        /// <summary>
        ///     Attaches this EventInstance to a Node2D for continuous position and velocity tracking.
        /// </summary>
        public bool AttachTo(Node2D target, PhysicsBody2D? physicsBody = null, bool stopTrackingWhenStopped = true)
        {
            return FmodServer.Playback.AttachInstance(instance, target, physicsBody, stopTrackingWhenStopped);
        }

        /// <summary>
        ///     Detaches this EventInstance from spatial tracking without destroying or disposing it.
        /// </summary>
        public bool Detach()
        {
            return FmodServer.Playback.DetachInstance(instance);
        }

        /// <summary>
        ///     Checks whether this EventInstance is currently being tracked spatially.
        /// </summary>
        public bool IsAttached()
        {
            return FmodServer.Playback.IsInstanceAttached(instance);
        }
    }

    extension(FmodEventReference eventRef)
    {
        /// <summary>
        ///     Creates an instance of this event.
        /// </summary>
        public FmodEventInstance? CreateInstance()
        {
            return FmodServer.Playback.CreateInstance(eventRef);
        }

        /// <summary>
        ///     Plays this event as an unattached one-shot.
        /// </summary>
        public void PlayOneShot(Vector3? position = null, IDictionary<string, float>? parameters = null)
        {
            if (position.HasValue)
                FmodServer.Playback.PlayOneShot(eventRef, position.Value, parameters);
            else
                FmodServer.Playback.PlayOneShot(eventRef, parameters);
        }

        /// <summary>
        ///     Plays this event as a one-shot attached to a Node3D.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(Node3D target, PhysicsBody3D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventRef, target, physicsBody, parameters);
        }

        /// <summary>
        ///     Plays this event as a one-shot attached to a Node2D.
        /// </summary>
        public FmodEventInstance? PlayOneShotAttached(Node2D target, PhysicsBody2D? physicsBody = null,
            IDictionary<string, float>? parameters = null)
        {
            return FmodServer.Playback.PlayOneShotAttached(eventRef, target, physicsBody, parameters);
        }
    }
}