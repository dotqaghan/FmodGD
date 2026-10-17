namespace Addons.FmodGD.Interop;

public static partial class Fmod
{
    static Fmod()
    {
        FmodNativeLibraryResolver.EnsureRegistered();
    }

    public static partial class Studio
    {
        static Studio()
        {
            FmodNativeLibraryResolver.EnsureRegistered();
        }
    }
}
