// File contains the static constructor for the Fmod class and also an IEquatable implementation for the Guid struct
// cause I decided against putting it on a separate file.

using System;
using System.Runtime.CompilerServices;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Interop;

public static partial class Fmod
{
    static Fmod()
    {
        FmodNativeLibraryResolver.EnsureRegistered();
    }

    public partial struct Guid : IEquatable<Guid>
    {
        public bool Equals(Guid other)
        {
            var g1 = Unsafe.As<Guid, global::System.Guid>(ref this);
            var g2 = Unsafe.As<Guid, global::System.Guid>(ref other);
            return g1 == g2;
        }

        public override bool Equals(object? obj) => obj is Guid other && Equals(other);

        public override int GetHashCode()
        {
            var g = Unsafe.As<Guid, global::System.Guid>(ref this);
            return g.GetHashCode();
        }

        public static bool operator ==(Guid left, Guid right) => left.Equals(right);
        
        public static bool operator !=(Guid left, Guid right) => !left.Equals(right);
    }

    public static partial class Studio
    {
        static Studio()
        {
            FmodNativeLibraryResolver.EnsureRegistered();
        }
    }
}