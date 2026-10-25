#if TOOLS
using System;
using System.Collections.Generic;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Gizmo's for FmodEventEmitter3D nodes. Renders an icon, wireframe spheres for Min/Max attenuation distances, and
///     handles for when OverrideAttenuation is enabled.
/// </summary>
[Tool]
public partial class FmodEventEmitter3DGizmoPlugin : EditorNode3DGizmoPlugin
{
    private static readonly Color MinColor = new(0.2f, 0.85f, 1.0f, 0.85f);
    private static readonly Color MaxColor = new(1.0f, 0.65f, 0.15f, 0.65f);

    public FmodEventEmitter3DGizmoPlugin()
    {
        if (Engine.IsEditorHint() && Engine.HasSingleton("EditorInterface")) InitializeMaterials();
    }

    private void InitializeMaterials()
    {
        var iconTex = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodEventEmitter3D.svg");
        if (iconTex != null) CreateIconMaterial("fmod_emitter_icon", iconTex);

        CreateMaterial("min_distance", MinColor);
        CreateMaterial("max_distance", MaxColor);
        CreateHandleMaterial("handles");
    }

    public override bool _HasGizmo(Node3D node)
    {
        return node is FmodEventEmitter3D;
    }

    public override string _GetGizmoName()
    {
        return "FmodEventEmitter3D";
    }

    public override int _GetPriority()
    {
        return 1;
    }

    public override void _Redraw(EditorNode3DGizmo gizmo)
    {
        gizmo.Clear();
        if (gizmo.GetNode3D() is not FmodEventEmitter3D emitter) return;

        // 1. Icon billboard
        var iconMat = GetMaterial("fmod_emitter_icon", gizmo);
        if (iconMat != null) gizmo.AddUnscaledBillboard(iconMat, 0.05f);

        // 2. Attenuation wireframe spheres
        if (!emitter.GetMinMaxDistance(out var min, out var max, out var is3D) || !is3D)
            return;

        if (min > 0.001f)
        {
            var minMat = GetMaterial("min_distance", gizmo);
            if (minMat != null) gizmo.AddLines(BuildSphereLines(min), minMat);
        }

        if (max > 0.001f)
        {
            var maxMat = GetMaterial("max_distance", gizmo);
            if (maxMat != null) gizmo.AddLines(BuildSphereLines(max), maxMat);
        }

        // 3. Interactive radius handles if attenuation is overridden
        if (emitter.OverrideAttenuation)
        {
            var h0 = new Vector3(Mathf.Max(0.01f, min), 0f, 0f);
            var h1 = new Vector3(Mathf.Max(0.01f, max), 0f, 0f);

            var handleMat = GetMaterial("handles", gizmo);
            if (handleMat is BaseMaterial3D bMat)
            {
                bMat.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                gizmo.AddHandles(new[] { h0, h1 }, bMat, new[] { 0, 1 }, false, true);
            }
        }
    }

    public override string _GetHandleName(EditorNode3DGizmo gizmo, int id, bool secondary)
    {
        return id == 0 ? "Min Distance" : "Max Distance";
    }

    public override Variant _GetHandleValue(EditorNode3DGizmo gizmo, int id, bool secondary)
    {
        if (gizmo.GetNode3D() is FmodEventEmitter3D emitter)
            return Variant.From(id == 0 ? emitter.OverrideMinDistance : emitter.OverrideMaxDistance);
        return Variant.From(0f);
    }

    public override void _SetHandle(EditorNode3DGizmo gizmo, int handleId, bool secondary, Camera3D camera,
        Vector2 screenPos)
    {
        if (gizmo.GetNode3D() is not FmodEventEmitter3D emitter) return;

        var gt = emitter.GlobalTransform;
        var rayFrom = camera.GlobalPosition;
        var rayDir = camera.ProjectRayNormal(screenPos);

        // Camera-facing plane through emitter origin for stable dragging
        var planeNorm = -camera.GlobalTransform.Basis.Z;
        var plane = new Plane(planeNorm, gt.Origin.Dot(planeNorm));

        var hit = plane.IntersectsRay(rayFrom, rayDir);
        if (hit == null) return;

        var dist = Mathf.Max(0.05f, (hit.Value - gt.Origin).Length());

        if (handleId == 0)
        {
            var maxBound = emitter.OverrideMaxDistance > 0f ? emitter.OverrideMaxDistance : dist;
            emitter.OverrideMinDistance = Mathf.Min(dist, maxBound);
        }
        else
        {
            var minBound = emitter.OverrideMinDistance > 0f ? emitter.OverrideMinDistance : 0f;
            emitter.OverrideMaxDistance = Mathf.Max(dist, minBound);
        }
    }

    public override void _CommitHandle(EditorNode3DGizmo gizmo, int id, bool secondary, Variant restore, bool cancel)
    {
        if (gizmo.GetNode3D() is not FmodEventEmitter3D emitter) return;

        var prop = id == 0 ? "OverrideMinDistance" : "OverrideMaxDistance";
        if (cancel)
        {
            emitter.Set(prop, restore);
            return;
        }

        var ur = EditorInterface.Singleton?.GetEditorUndoRedo();
        if (ur == null) return;
        ur.CreateAction(id == 0 ? "Change Emitter Min Distance" : "Change Emitter Max Distance");
        ur.AddDoProperty(emitter, prop, emitter.Get(prop));
        ur.AddUndoProperty(emitter, prop, restore);
        ur.CommitAction(false);
    }

    private static Vector3[] BuildSphereLines(float radius, int segments = 48)
    {
        var lines = new List<Vector3>(segments * 6);
        for (var i = 0; i < segments; i++)
        {
            var a0 = (float)i / segments * Mathf.Tau;
            var a1 = (float)(i + 1) / segments * Mathf.Tau;

            var cos0 = Mathf.Cos(a0) * radius;
            var sin0 = Mathf.Sin(a0) * radius;
            var cos1 = Mathf.Cos(a1) * radius;
            var sin1 = Mathf.Sin(a1) * radius;

            // XY circle
            lines.Add(new Vector3(cos0, sin0, 0f));
            lines.Add(new Vector3(cos1, sin1, 0f));

            // XZ circle
            lines.Add(new Vector3(cos0, 0f, sin0));
            lines.Add(new Vector3(cos1, 0f, sin1));

            // YZ circle
            lines.Add(new Vector3(0f, cos0, sin0));
            lines.Add(new Vector3(0f, cos1, sin1));
        }

        return [.. lines];
    }
}
#endif