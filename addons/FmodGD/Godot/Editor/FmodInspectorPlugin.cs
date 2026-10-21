#if TOOLS
using System;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     EditorInspectorPlugin for bank lists, references, events, parameter triggers, and initial parameters.
/// </summary>
[Tool]
public partial class FmodInspectorPlugin : EditorInspectorPlugin
{
    public override bool _CanHandle(GodotObject @object)
    {
        return true;
    }

    public override void _ParseBegin(GodotObject @object)
    {
        if (@object is IFmodEventEmitter emitter)
        {
            var previewBar = CreatePreviewBar(emitter);
            if (previewBar != null) AddCustomControl(previewBar);
        }
    }

    public override bool _ParseProperty(GodotObject @object, Variant.Type type, string name,
        PropertyHint hintType, string hintString, PropertyUsageFlags usageFlags, bool wide)
    {
        // 1. Addon-Specific Node Handlers (Emitters, BankLoader, Triggers)
        switch (@object)
        {
            case IFmodEventEmitter emitter:
                if (name is "EventPath" or "EventGuid")
                    return true; // Suppress legacy raw fields

                if (name == "InitialParameters")
                {
                    AddPropertyEditor(name, new FmodEditorPropertyInitialParameters());
                    return true;
                }

                // Conditionally hide collision filter fields if neither trigger uses collisions
                if (!IsCollisionTrigger(emitter.Playback.PlayOn) && !IsCollisionTrigger(emitter.Playback.StopOn))
                {
                    if (name is "TriggerSource" or "TargetGroup" or "TargetNode")
                        return true;
                }

                break;

            case FmodBankLoader:
                switch (name)
                {
                    case "bank_paths":
                        AddPropertyEditorForMultipleProperties(
                            "Banks", ["bank_paths", "bank_guids"], new FmodEditorPropertyBankList());
                        return true;
                    case "bank_guids":
                        return true;
                }

                break;

            case FmodParameterTriggerBase trigger when name == "Parameter":
                var isGlobal = trigger is FmodGlobalParameterTrigger;
                AddPropertyEditor(name, new FmodEditorPropertyParameterReference(
                    FmodEditorPropertyParameterReference.ParameterPropertyMode.Name, isGlobal));
                return true;
        }

        switch (type)
        {
            // 2. Resource Export: FmodEventReference
            case Variant.Type.Object:
            {
                if (!hintString.Contains(nameof(FmodEventReference)) &&
                    (@object is not IFmodEventEmitter || name != "Event"))
                {
                    return false;
                }

                AddPropertyEditor(name,
                    new FmodEditorPropertyEventReference(FmodEditorPropertyEventReference.EventPropertyMode.Resource));
                return true;
            }

            // 3. String Export Hints (Events, Banks, Parameters)
            case Variant.Type.String when !string.IsNullOrEmpty(hintString):
            {
                var editor = CreateStringEditor(hintString);
                if (editor == null) return false;

                AddPropertyEditor(name, editor);
                return true;
            }
        }

        return false;
    }

    private static bool IsCollisionTrigger(FmodTriggerEvent trigger) =>
        trigger is FmodTriggerEvent.BodyEntered or FmodTriggerEvent.BodyExited
            or FmodTriggerEvent.AreaEntered or FmodTriggerEvent.AreaExited;

    private static Control? CreatePreviewBar(IFmodEventEmitter emitter)
    {
        var box = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        box.AddThemeConstantOverride("separation", 8);

        var playBtn = new Button
        {
            Text = "Preview Event",
            ThemeTypeVariation = "InspectorActionButton",
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = "Audition this FMOD event inside the editor"
        };

        var stopBtn = new Button
        {
            Text = "Stop",
            ThemeTypeVariation = "InspectorActionButton",
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = "Stop preview playback"
        };

        var baseControl = EditorInterface.Singleton?.GetBaseControl();
        if (baseControl != null)
        {
            playBtn.Icon = baseControl.GetThemeIcon("MainPlay", "EditorIcons");
            stopBtn.Icon = baseControl.GetThemeIcon("Stop", "EditorIcons");
        }

        playBtn.Pressed += () =>
        {
            if (emitter.IsPlaying())
                emitter.Stop(false);
            emitter.Play();
        };

        stopBtn.Pressed += () => emitter.Stop(false);

        box.AddChild(playBtn);
        box.AddChild(stopBtn);

        return box;
    }

    private static EditorProperty? CreateStringEditor(string hintString)
    {
        // Global Parameters (check ID before general prefix)
        if (hintString.StartsWith(FmodPropertyHints.GlobalParameterId, StringComparison.OrdinalIgnoreCase))
        {
            return new FmodEditorPropertyParameterReference(
                FmodEditorPropertyParameterReference.ParameterPropertyMode.Id, globalOnly: true);
        }

        if (hintString.StartsWith(FmodPropertyHints.GlobalParameter, StringComparison.OrdinalIgnoreCase))
        {
            return new FmodEditorPropertyParameterReference(
                FmodEditorPropertyParameterReference.ParameterPropertyMode.Name, globalOnly: true);
        }

        // Local Parameters (check ID before general prefix)
        if (hintString.StartsWith(FmodPropertyHints.ParameterId, StringComparison.OrdinalIgnoreCase))
        {
            return new FmodEditorPropertyParameterReference(
                FmodEditorPropertyParameterReference.ParameterPropertyMode.Id);
        }

        if (hintString.StartsWith(FmodPropertyHints.Parameter, StringComparison.OrdinalIgnoreCase))
        {
            return new FmodEditorPropertyParameterReference(
                FmodEditorPropertyParameterReference.ParameterPropertyMode.Name);
        }

        // Events
        if (hintString.StartsWith(FmodPropertyHints.EventPath, StringComparison.OrdinalIgnoreCase))
        {
            return new FmodEditorPropertyEventReference(FmodEditorPropertyEventReference.EventPropertyMode.Path);
        }

        if (hintString.StartsWith(FmodPropertyHints.EventId, StringComparison.OrdinalIgnoreCase) ||
            hintString.StartsWith("FmodEventGuid", StringComparison.OrdinalIgnoreCase))
        {
            return new FmodEditorPropertyEventReference(FmodEditorPropertyEventReference.EventPropertyMode.Id);
        }

        // Banks
        if (hintString.StartsWith(FmodPropertyHints.Bank, StringComparison.OrdinalIgnoreCase))
        {
            return new FmodEditorPropertyBankReference();
        }

        return null;
    }
}
#endif