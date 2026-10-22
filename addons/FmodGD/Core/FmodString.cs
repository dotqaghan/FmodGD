using System;
using System.Runtime.InteropServices;
using System.Text;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     A utility class for passing strings to the FMOD API.
/// </summary>
public ref struct FmodString
{
    private IntPtr _allocatedMemory;

    /// <summary>
    ///     Gets the ReadOnlySpan representation of the null-terminated UTF-8 string.
    /// </summary>
    public ReadOnlySpan<sbyte> Span { get; private set; }

    /// <summary>
    ///     Creates an FmodString from a standard C# string.
    /// </summary>
    public FmodString(string? str)
    {
        _allocatedMemory = IntPtr.Zero;

        if (str == null)
        {
            Span = ReadOnlySpan<sbyte>.Empty;
            return;
        }

        if (str.Length == 0)
        {
            unsafe
            {
                var pMem = (sbyte*)NativeMemory.Alloc(1);
                _allocatedMemory = (IntPtr)pMem;
                pMem[0] = 0;
                Span = new ReadOnlySpan<sbyte>(pMem, 1);
            }

            return;
        }

        var exactBytes = Encoding.UTF8.GetByteCount(str);
        unsafe
        {
            var pMem = (byte*)NativeMemory.Alloc((nuint)(exactBytes + 1));
            _allocatedMemory = (IntPtr)pMem;
            Encoding.UTF8.GetBytes(str.AsSpan(), new Span<byte>(pMem, exactBytes));
            pMem[exactBytes] = 0;
            Span = new ReadOnlySpan<sbyte>((sbyte*)pMem, exactBytes + 1);
        }
    }

    /// <summary>
    ///     Creates an FmodString from a UTF-8 span of signed bytes.
    ///     Does not allocate native memory if the span is already null-terminated.
    /// </summary>
    public FmodString(ReadOnlySpan<sbyte> utf8Span)
    {
        _allocatedMemory = IntPtr.Zero;

        if (utf8Span.IsEmpty)
        {
            Span = ReadOnlySpan<sbyte>.Empty;
            return;
        }

        // If already null-terminated, wrap directly (zero copy)
        if (utf8Span[^1] == 0)
        {
            Span = utf8Span;
            return;
        }

        unsafe
        {
            var pMem = (sbyte*)NativeMemory.Alloc((nuint)(utf8Span.Length + 1));
            _allocatedMemory = (IntPtr)pMem;
            fixed (sbyte* pSrc = utf8Span)
            {
                Buffer.MemoryCopy(pSrc, pMem, utf8Span.Length + 1, utf8Span.Length);
            }

            pMem[utf8Span.Length] = 0;
            Span = new ReadOnlySpan<sbyte>(pMem, utf8Span.Length + 1);
        }
    }

    /// <summary>
    ///     Creates an FmodString from a direct UTF-8 span.
    ///     Does not allocate native memory if the span is already null-terminated.
    /// </summary>
    public FmodString(ReadOnlySpan<byte> utf8Span)
    {
        _allocatedMemory = IntPtr.Zero;

        if (utf8Span.IsEmpty)
        {
            Span = ReadOnlySpan<sbyte>.Empty;
            return;
        }

        // If already null-terminated, safely cast to signed bytes without unpinning
        if (utf8Span[^1] == 0)
        {
            Span = MemoryMarshal.Cast<byte, sbyte>(utf8Span);
            return;
        }

        unsafe
        {
            var pMem = (sbyte*)NativeMemory.Alloc((nuint)(utf8Span.Length + 1));
            _allocatedMemory = (IntPtr)pMem;
            fixed (byte* pSrc = utf8Span)
            {
                Buffer.MemoryCopy(pSrc, pMem, utf8Span.Length + 1, utf8Span.Length);
            }

            pMem[utf8Span.Length] = 0;
            Span = new ReadOnlySpan<sbyte>(pMem, utf8Span.Length + 1);
        }
    }

    /// <summary>
    ///     Releases any allocated native memory.
    /// </summary>
    public void Dispose()
    {
        if (_allocatedMemory != IntPtr.Zero)
        {
            unsafe
            {
                NativeMemory.Free((void*)_allocatedMemory);
            }

            _allocatedMemory = IntPtr.Zero;
        }

        Span = ReadOnlySpan<sbyte>.Empty;
    }
}