using System;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD;

/// <summary>
///     A Godot Resource wrapper for EventReference, allowing typed Resource exports in the Godot inspector.
/// </summary>
[GlobalClass, Tool]
public partial class FmodEventReference : Resource, IEquatable<FmodEventReference>
{
    [Export] public string Path { get; set; } = "";
    [Export] public string Guid { get; set; } = "";

    public bool IsNull => string.IsNullOrEmpty(Path) && string.IsNullOrEmpty(Guid);
    public bool IsEmpty => IsNull;

    public FmodEventReference() { }

    public FmodEventReference(string? path, string? guid = "")
    {
        Path = path ?? "";
        Guid = guid ?? "";
    }

    public static implicit operator FmodEventReference(string path) => new(path);

    public override string ToString()
    {
        if (string.IsNullOrEmpty(Guid)) return Path;
        
        return string.IsNullOrEmpty(Path) 
            ? Guid 
            : $"{Path} ({Guid})";
    }

    public bool Equals(FmodEventReference? other)
    {
        if (ReferenceEquals(null, other)) return false;
        if (ReferenceEquals(this, other)) return true;
        return string.Equals(Path, other.Path, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(Guid, other.Guid, StringComparison.OrdinalIgnoreCase);
    }

    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || (obj is FmodEventReference other && Equals(other));
    }

    // I don't know what can be done for this warning.
    // ReSharper disable NonReadonlyMemberInGetHashCode
    public override int GetHashCode()
    {
        return HashCode.Combine(
            Path.GetHashCode(StringComparison.OrdinalIgnoreCase),
            Guid.GetHashCode(StringComparison.OrdinalIgnoreCase)
        );
    }
    // ReSharper restore NonReadonlyMemberInGetHashCode

    public static bool operator ==(FmodEventReference? left, FmodEventReference? right)
    {
        return Equals(left, right);
    }

    public static bool operator !=(FmodEventReference? left, FmodEventReference? right)
    {
        return !Equals(left, right);
    }
}
