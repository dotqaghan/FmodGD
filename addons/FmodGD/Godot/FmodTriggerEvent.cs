// ReSharper disable once CheckNamespace

namespace Addons.FmodGD;

/// <summary>
///     Specifies engine lifecycle, physics, or UI events that can activate FMOD triggers or emitters.
/// </summary>
public enum FmodTriggerEvent
{
    /// <summary>
    ///     Do not trigger automatically; trigger manually via script or signal.
    /// </summary>
    None = 0,

    /// <summary>
    ///     Triggers when the node is ready in the scene tree (_Ready).
    /// </summary>
    Ready,

    /// <summary>
    ///     Triggers when entering the scene tree (_EnterTree).
    /// </summary>
    TreeEntered,

    /// <summary>
    ///     Triggers when exiting the scene tree (_ExitTree).
    /// </summary>
    TreeExiting,

    /// <summary>
    ///     Triggers when a physics body enters an Area3D / Area2D / RigidBody.
    /// </summary>
    BodyEntered,

    /// <summary>
    ///     Triggers when a physics body exits an Area3D / Area2D.
    /// </summary>
    BodyExited,

    /// <summary>
    ///     Triggers when an Area enters an Area3D / Area2D.
    /// </summary>
    AreaEntered,

    /// <summary>
    ///     Triggers when an Area exits an Area3D / Area2D.
    /// </summary>
    AreaExited,

    /// <summary>
    ///     Triggers when mouse cursor enters a Control or CollisionObject.
    /// </summary>
    MouseEntered,

    /// <summary>
    ///     Triggers when mouse cursor exits a Control or CollisionObject.
    /// </summary>
    MouseExited,

    /// <summary>
    ///     Triggers when a BaseButton (Button, CheckBox, etc.) is pressed.
    /// </summary>
    Pressed,

    /// <summary>
    ///     Triggers when a BaseButton is toggled.
    /// </summary>
    Toggled,

    /// <summary>
    ///     Triggers when a Range (HSlider, VSlider, SpinBox) value changes.
    /// </summary>
    ValueChanged
}