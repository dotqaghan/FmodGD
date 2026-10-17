using System;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Encapsulates signal binding, event dispatching, and filtering for FMOD triggers and emitters.
/// </summary>
public class FmodTriggerHelper(Node owner)
{
    private Node? _boundSource;
    private bool _hasTriggeredOnce;

    private bool _subBodyEntered;
    private bool _subBodyExited;
    private bool _subAreaEntered;
    private bool _subAreaExited;
    private bool _subPressed;
    private bool _subToggled;
    private bool _subValueChanged;
    private bool _subMouseEntered;
    private bool _subMouseExited;

    public Node? TriggerSource { get; set; }
    public FmodTriggerEvent TriggerOn { get; set; } = FmodTriggerEvent.None;
    public FmodTriggerEvent ResetOn { get; set; } = FmodTriggerEvent.None;

    public string TargetGroup { get; set; } = "";
    public Node? TargetNode { get; set; }
    public bool TriggerOnce { get; set; }

    public Action<float?>? OnTrigger { get; init; }
    public Action<float?>? OnReset { get; init; }

    /// <summary>
    ///     Resolves the active trigger source node.
    ///     If <see cref="TriggerSource"/> is set, returns it; otherwise returns the parent of the owner node.
    /// </summary>
    public Node? ResolveSource()
    {
        return TriggerSource ?? owner.GetParent();
    }

    /// <summary>
    ///     Binds signal listeners to the resolved trigger source.
    /// </summary>
    public void Bind()
    {
        Unbind();

        if (Engine.IsEditorHint()) return;

        var source = ResolveSource();
        if (source == null || !GodotObject.IsInstanceValid(source)) return;

        _boundSource = source;

        switch (source)
        {
            case Area3D area3D:
            {
                if (TriggerOn == FmodTriggerEvent.BodyEntered || ResetOn == FmodTriggerEvent.BodyEntered)
                {
                    area3D.BodyEntered += HandleBodyEntered;
                    _subBodyEntered = true;
                }
                if (TriggerOn == FmodTriggerEvent.BodyExited || ResetOn == FmodTriggerEvent.BodyExited)
                {
                    area3D.BodyExited += HandleBodyExited;
                    _subBodyExited = true;
                }
                if (TriggerOn == FmodTriggerEvent.AreaEntered || ResetOn == FmodTriggerEvent.AreaEntered)
                {
                    area3D.AreaEntered += HandleAreaEntered;
                    _subAreaEntered = true;
                }
                if (TriggerOn == FmodTriggerEvent.AreaExited || ResetOn == FmodTriggerEvent.AreaExited)
                {
                    area3D.AreaExited += HandleAreaExited;
                    _subAreaExited = true;
                }

                break;
            }
            case Area2D area2D:
            {
                if (TriggerOn == FmodTriggerEvent.BodyEntered || ResetOn == FmodTriggerEvent.BodyEntered)
                {
                    area2D.BodyEntered += HandleBodyEntered;
                    _subBodyEntered = true;
                }
                if (TriggerOn == FmodTriggerEvent.BodyExited || ResetOn == FmodTriggerEvent.BodyExited)
                {
                    area2D.BodyExited += HandleBodyExited;
                    _subBodyExited = true;
                }
                if (TriggerOn == FmodTriggerEvent.AreaEntered || ResetOn == FmodTriggerEvent.AreaEntered)
                {
                    area2D.AreaEntered += HandleAreaEntered;
                    _subAreaEntered = true;
                }
                if (TriggerOn == FmodTriggerEvent.AreaExited || ResetOn == FmodTriggerEvent.AreaExited)
                {
                    area2D.AreaExited += HandleAreaExited;
                    _subAreaExited = true;
                }

                break;
            }
            case RigidBody3D rb3D:
            {
                if (TriggerOn == FmodTriggerEvent.BodyEntered || ResetOn == FmodTriggerEvent.BodyEntered)
                {
                    rb3D.BodyEntered += HandleBodyEntered;
                    _subBodyEntered = true;
                }

                break;
            }
            case RigidBody2D rb2D:
            {
                if (TriggerOn == FmodTriggerEvent.BodyEntered || ResetOn == FmodTriggerEvent.BodyEntered)
                {
                    rb2D.BodyEntered += HandleBodyEntered;
                    _subBodyEntered = true;
                }

                break;
            }
            case BaseButton button:
            {
                if (TriggerOn == FmodTriggerEvent.Pressed || ResetOn == FmodTriggerEvent.Pressed)
                {
                    button.Pressed += HandlePressed;
                    _subPressed = true;
                }
                if (TriggerOn == FmodTriggerEvent.Toggled || ResetOn == FmodTriggerEvent.Toggled)
                {
                    button.Toggled += HandleToggled;
                    _subToggled = true;
                }

                break;
            }
            case Godot.Range range:
            {
                if (TriggerOn == FmodTriggerEvent.ValueChanged || ResetOn == FmodTriggerEvent.ValueChanged)
                {
                    range.ValueChanged += HandleValueChanged;
                    _subValueChanged = true;
                }

                break;
            }
            case Control control:
            {
                if (TriggerOn == FmodTriggerEvent.MouseEntered || ResetOn == FmodTriggerEvent.MouseEntered)
                {
                    control.MouseEntered += HandleMouseEntered;
                    _subMouseEntered = true;
                }
                if (TriggerOn == FmodTriggerEvent.MouseExited || ResetOn == FmodTriggerEvent.MouseExited)
                {
                    control.MouseExited += HandleMouseExited;
                    _subMouseExited = true;
                }

                break;
            }
            case CollisionObject3D col3D:
            {
                if (TriggerOn == FmodTriggerEvent.MouseEntered || ResetOn == FmodTriggerEvent.MouseEntered)
                {
                    col3D.MouseEntered += HandleMouseEntered;
                    _subMouseEntered = true;
                }
                if (TriggerOn == FmodTriggerEvent.MouseExited || ResetOn == FmodTriggerEvent.MouseExited)
                {
                    col3D.MouseExited += HandleMouseExited;
                    _subMouseExited = true;
                }

                break;
            }
            case CollisionObject2D col2D:
            {
                if (TriggerOn == FmodTriggerEvent.MouseEntered || ResetOn == FmodTriggerEvent.MouseEntered)
                {
                    col2D.MouseEntered += HandleMouseEntered;
                    _subMouseEntered = true;
                }
                if (TriggerOn == FmodTriggerEvent.MouseExited || ResetOn == FmodTriggerEvent.MouseExited)
                {
                    col2D.MouseExited += HandleMouseExited;
                    _subMouseExited = true;
                }

                break;
            }
        }
    }

    /// <summary>
    ///     Unbinds signal listeners from the previously bound source.
    /// </summary>
    public void Unbind()
    {
        if (_boundSource == null || !GodotObject.IsInstanceValid(_boundSource))
        {
            _boundSource = null;
            ResetFlags();
            return;
        }

        if (_boundSource is Area3D area3D)
        {
            if (_subBodyEntered) area3D.BodyEntered -= HandleBodyEntered;
            if (_subBodyExited) area3D.BodyExited -= HandleBodyExited;
            if (_subAreaEntered) area3D.AreaEntered -= HandleAreaEntered;
            if (_subAreaExited) area3D.AreaExited -= HandleAreaExited;
        }
        else if (_boundSource is Area2D area2D)
        {
            if (_subBodyEntered) area2D.BodyEntered -= HandleBodyEntered;
            if (_subBodyExited) area2D.BodyExited -= HandleBodyExited;
            if (_subAreaEntered) area2D.AreaEntered -= HandleAreaEntered;
            if (_subAreaExited) area2D.AreaExited -= HandleAreaExited;
        }
        else if (_boundSource is RigidBody3D rb3D)
        {
            if (_subBodyEntered) rb3D.BodyEntered -= HandleBodyEntered;
        }
        else if (_boundSource is RigidBody2D rb2D)
        {
            if (_subBodyEntered) rb2D.BodyEntered -= HandleBodyEntered;
        }

        if (_boundSource is BaseButton button)
        {
            if (_subPressed) button.Pressed -= HandlePressed;
            if (_subToggled) button.Toggled -= HandleToggled;
        }

        if (_boundSource is Godot.Range range)
        {
            if (_subValueChanged) range.ValueChanged -= HandleValueChanged;
        }

        if (_boundSource is Control control)
        {
            if (_subMouseEntered) control.MouseEntered -= HandleMouseEntered;
            if (_subMouseExited) control.MouseExited -= HandleMouseExited;
        }
        else if (_boundSource is CollisionObject3D col3D)
        {
            if (_subMouseEntered) col3D.MouseEntered -= HandleMouseEntered;
            if (_subMouseExited) col3D.MouseExited -= HandleMouseExited;
        }
        else if (_boundSource is CollisionObject2D col2D)
        {
            if (_subMouseEntered) col2D.MouseEntered -= HandleMouseEntered;
            if (_subMouseExited) col2D.MouseExited -= HandleMouseExited;
        }

        _boundSource = null;
        ResetFlags();
    }

    private void ResetFlags()
    {
        _subBodyEntered = false;
        _subBodyExited = false;
        _subAreaEntered = false;
        _subAreaExited = false;
        _subPressed = false;
        _subToggled = false;
        _subValueChanged = false;
        _subMouseEntered = false;
        _subMouseExited = false;
    }

    public bool MatchesFilter(Node node)
    {
        if (!string.IsNullOrEmpty(TargetGroup) && !node.IsInGroup(TargetGroup))
            return false;

        if (TargetNode != null && node != TargetNode)
            return false;

        return true;
    }

    public void CheckLifecycleEvent(FmodTriggerEvent evt)
    {
        if (TriggerOn == evt)
        {
            FireTrigger();
        }
        else if (ResetOn == evt)
        {
            FireReset();
        }
    }

    private void FireTrigger(float? dynamicValue = null)
    {
        if (TriggerOnce && _hasTriggeredOnce) return;
        _hasTriggeredOnce = true;

        OnTrigger?.Invoke(dynamicValue);

        if (TriggerOnce)
        {
            Unbind();
        }
    }

    private void FireReset(float? dynamicValue = null)
    {
        OnReset?.Invoke(dynamicValue);
    }

    private void HandleBodyEntered(Node body)
    {
        if (!MatchesFilter(body)) return;

        if (TriggerOn == FmodTriggerEvent.BodyEntered)
            FireTrigger();
        else if (ResetOn == FmodTriggerEvent.BodyEntered)
            FireReset();
    }

    private void HandleBodyExited(Node body)
    {
        if (!MatchesFilter(body)) return;

        if (TriggerOn == FmodTriggerEvent.BodyExited)
            FireTrigger();
        else if (ResetOn == FmodTriggerEvent.BodyExited)
            FireReset();
    }

    private void HandleAreaEntered(Area3D area) => HandleAreaEnteredInternal(area);
    private void HandleAreaEntered(Area2D area) => HandleAreaEnteredInternal(area);

    private void HandleAreaEnteredInternal(Node area)
    {
        if (!MatchesFilter(area)) return;

        if (TriggerOn == FmodTriggerEvent.AreaEntered)
            FireTrigger();
        else if (ResetOn == FmodTriggerEvent.AreaEntered)
            FireReset();
    }

    private void HandleAreaExited(Area3D area) => HandleAreaExitedInternal(area);
    private void HandleAreaExited(Area2D area) => HandleAreaExitedInternal(area);

    private void HandleAreaExitedInternal(Node area)
    {
        if (!MatchesFilter(area)) return;

        if (TriggerOn == FmodTriggerEvent.AreaExited)
            FireTrigger();
        else if (ResetOn == FmodTriggerEvent.AreaExited)
            FireReset();
    }

    private void HandlePressed()
    {
        if (TriggerOn == FmodTriggerEvent.Pressed)
            FireTrigger();
        else if (ResetOn == FmodTriggerEvent.Pressed)
            FireReset();
    }

    private void HandleToggled(bool toggledOn)
    {
        if (TriggerOn == FmodTriggerEvent.Toggled)
            FireTrigger(toggledOn ? 1.0f : 0.0f);
        else if (ResetOn == FmodTriggerEvent.Toggled)
            FireReset(toggledOn ? 1.0f : 0.0f);
    }

    private void HandleValueChanged(double value)
    {
        var floatVal = (float)value;
        if (TriggerOn == FmodTriggerEvent.ValueChanged)
            FireTrigger(floatVal);
        else if (ResetOn == FmodTriggerEvent.ValueChanged)
            FireReset(floatVal);
    }

    private void HandleMouseEntered()
    {
        if (TriggerOn == FmodTriggerEvent.MouseEntered)
            FireTrigger();
        else if (ResetOn == FmodTriggerEvent.MouseEntered)
            FireReset();
    }

    private void HandleMouseExited()
    {
        if (TriggerOn == FmodTriggerEvent.MouseExited)
            FireTrigger();
        else if (ResetOn == FmodTriggerEvent.MouseExited)
            FireReset();
    }
}
