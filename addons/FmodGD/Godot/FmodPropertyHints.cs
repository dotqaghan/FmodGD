// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     Defines canonical hint strings for Godot inspector exports.
///     Use these constants with <see cref="Godot.ExportAttribute"/> (e.g. <c>[Export(PropertyHint.None, FmodPropertyHints.EventPath)]</c>)
///     to enable custom FMOD picker inspectors for string properties.
/// </summary>
public static class FmodPropertyHints
{
    public const string EventPath = "FmodEventPath";
    public const string EventId = "FmodEventId";
    public const string Bank = "FmodBank";
    public const string Parameter = "FmodParam";
    public const string ParameterId = "FmodParamId";
    public const string GlobalParameter = "FmodGlobalParam";
    public const string GlobalParameterId = "FmodGlobalParamId";
}
