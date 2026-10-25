#if TOOLS
using System;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
/// 3D Viewport gizmo plugin for FmodListener3D nodes.
/// Renders an unscaled billboard icon and visualizes the connection line
/// to any assigned decoupled AttenuationObject.
/// </summary>
[Tool]
public partial class FmodListener3DGizmoPlugin : EditorNode3DGizmoPlugin
{
    private static readonly Color LineColor = new(0.7f, 0.4f, 1.0f, 0.85f);

    public FmodListener3DGizmoPlugin()
    {
        if (Engine.IsEditorHint() && Engine.HasSingleton("EditorInterface")) 
            InitializeMaterials();
    }

    private void InitializeMaterials()
    {
        var iconTex = GD.Load<Texture2D>("res://addons/FmodGD/icons/FmodListener.svg");
        if (iconTex != null) CreateIconMaterial("fmod_listener_icon", iconTex);

        CreateMaterial("attenuation_line", LineColor);
    }

    public override bool _HasGizmo(Node3D node)
    {
        return node is FmodListener3D;
    }

    public override string _GetGizmoName()
    {
        return "FmodListener3D";
    }

    public override int _GetPriority()
    {
        return 1;
    }

    public override void _Redraw(EditorNode3DGizmo gizmo)
    {
        gizmo.Clear();
        if (gizmo.GetNode3D() is not FmodListener3D listener) return;

        // 1. Icon billboard
        var iconMat = GetMaterial("fmod_listener_icon", gizmo);
        if (iconMat != null) gizmo.AddUnscaledBillboard(iconMat, 0.05f);

        // 2. Line to AttenuationObject if decoupled
        if (listener.AttenuationObject == null || !GodotObject.IsInstanceValid(listener.AttenuationObject)) return;
        var lineMat = GetMaterial("attenuation_line", gizmo);
        if (lineMat == null) return;
        
        // Local coordinate of the attenuation target
        var targetLocal = listener.ToLocal(listener.AttenuationObject.GlobalPosition);
        Vector3[] line = [Vector3.Zero, targetLocal];
        gizmo.AddLines(line, lineMat);

        // Small cross indicator at target
        const float s = 0.2f;
        Vector3[] cross =
        [
            targetLocal + new Vector3(-s, 0, 0), targetLocal + new Vector3(s, 0, 0),
            targetLocal + new Vector3(0, -s, 0), targetLocal + new Vector3(0, s, 0),
            targetLocal + new Vector3(0, 0, -s), targetLocal + new Vector3(0, 0, s)
        ];
        gizmo.AddLines(cross, lineMat);
    }
}
#endif
