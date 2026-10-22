using System;
using System.Runtime.CompilerServices;

namespace Addons.FmodGD.Interop;

public static partial class Fmod
{
    static Fmod()
    {
        FmodNativeLibraryResolver.EnsureRegistered();
    }

    public unsafe partial struct Guid : IEquatable<Guid>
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
