// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Memory of the shared pool for values without references. It contains anything at first.</summary>
/// <remarks>
/// <para>
/// All types share the pool of bytes. .NET has a pool for each type, and an array of one is never used for another type.
/// </para>
/// <para>
/// The memory belongs to the variable or the field that has rented it, and only this one gives it back: a variable with <c>using</c> for one call, or a field
/// of a class, which is not <c>readonly</c>, in the <c>Dispose</c> of the class. A second <see cref="Dispose"/> does nothing. After an exception, there is
/// the memory from before or nothing, so <see cref="Dispose"/> is always right.
/// </para>
/// <para>
/// A copy does not know that the memory was given back. If it did so again, two others would later get the same array. So other code gets the
/// <see cref="Span"/>, or this by <c>ref</c>. An assignment moves the memory, and the old variable is not used any more. Two fields can be swapped.
/// </para>
/// <para>
/// <see cref="Span"/> reads the array and the length each time, so a loop gets it once before it begins.
/// </para>
/// </remarks>
/// <typeparam name="T">The type of the values.</typeparam>
internal struct PooledBuffer<T> : IDisposable where T : unmanaged
{
    private byte[]? _bytes;

    /// <inheritdoc cref="Rent" />
    public PooledBuffer(int length) => Rent(length);

    /// <summary>Gets the largest number of values that one array has room for.</summary>
    public static int MaxLength => Array.MaxLength / Unsafe.SizeOf<T>();

    /// <summary>Gets the number of values.</summary>
    public int Length { get; private set; }

    /// <summary>Gets the values, <see cref="Length"/> of them.</summary>
    public readonly Span<T> Span
    {
        // The array always has room for this length. A cast of its span would divide and check again each time. Without the attribute, NativeAOT makes a call.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _bytes is null ? default : MemoryMarshal.CreateSpan(ref Unsafe.As<byte, T>(ref MemoryMarshal.GetArrayDataReference(_bytes)), Length);
    }

    /// <summary>Gets memory for a number of values. The values from before are lost, but their array is used again if it is long enough.</summary>
    /// <param name="length">The number of values.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is negative, or larger than <see cref="MaxLength"/>.</exception>
    public void Rent(int length)
    {
        RentAtLeast(length);
        Length = length;
    }

    /// <summary>Does the same as <see cref="Rent"/>, but <see cref="Length"/> is the number of values that the array has room for.</summary>
    /// <param name="minLength">The number of values that are needed.</param>
    /// <inheritdoc cref="Rent" path="/exception" />
    public void RentAtLeast(int minLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minLength, MaxLength);
        var byteCount = minLength * Unsafe.SizeOf<T>();
        if (_bytes is null || _bytes.Length < byteCount)
        {
            Dispose();
            _bytes = ArrayPool<byte>.Shared.Rent(byteCount);
        }
        Length = _bytes.Length / Unsafe.SizeOf<T>();
    }

    /// <summary>Gets longer memory for a list that is full: at least two times as long, if one array has room for so many.</summary>
    /// <param name="values">The values of the list. They are copied to the start. They can be in this memory or somewhere else.</param>
    /// <param name="minLength">The number of values that are needed.</param>
    /// <inheritdoc cref="Rent" path="/exception" />
    public void Grow(ReadOnlySpan<T> values, int minLength)
    {
        var larger = new PooledBuffer<T>();
        larger.RentAtLeast((int)Math.Max(minLength, Math.Min(2L * values.Length, MaxLength)));
        values.CopyTo(larger.Span);
        Dispose();
        this = larger;
    }

    /// <summary>Gives the memory back. Nothing is left then, so a second call does nothing. New memory can be rented.</summary>
    public void Dispose()
    {
        if (_bytes is not null)
        {
            ArrayPool<byte>.Shared.Return(_bytes);
            _bytes = null;
            Length = 0;
        }
    }
}
