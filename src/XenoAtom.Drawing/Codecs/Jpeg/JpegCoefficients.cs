// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>The coefficients of a whole image, for files that send them in several scans.</summary>
internal sealed class JpegCoefficients
{
    private readonly JpegComponent[] _components;
    private readonly short[][] _blocks;

    /// <summary>Allocates the coefficients, which are all 0.</summary>
    /// <exception cref="BitmapDecodeException">An array cannot have so many.</exception>
    public JpegCoefficients(JpegReader reader)
    {
        _components = reader.Components;
        _blocks = Array.ConvertAll(_components, static component => GetLength(component) is var length && length <= Array.MaxLength
            ? new short[length]
            : throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, "A JPEG file that sends its pixels in several scans cannot be so large."));
    }

    /// <summary>Gets the number of bytes that the coefficients need.</summary>
    public static long GetMemory(JpegReader reader)
    {
        long count = 0;
        foreach (var component in reader.Components)
        {
            count += GetLength(component);
        }
        return count * sizeof(short);
    }

    private static long GetLength(JpegComponent component) => (long)component.AllBlocks.Width * component.AllBlocks.Height * 64;

    /// <summary>Gets a block of 64 coefficients, in the order of rows.</summary>
    public Span<short> GetBlock(int componentIndex, int x, int y) => _blocks[componentIndex].AsSpan((y * _components[componentIndex].AllBlocks.Width + x) * 64, 64);

    /// <summary>Turns all coefficients into pixels. They stay as they are. Each component needs the factors of its first scan.</summary>
    public void Transform(JpegOutput output, RowSink sink, CancellationToken cancellationToken)
    {
        output.Restart();
        for (var unitRow = 0; unitRow < output.UnitRowCount; unitRow++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var i = 0; i < _components.Length; i++)
            {
                var component = _components[i];
                var plane = output.Planes[i];
                var samples = plane.Samples;
                var (stride, size) = (plane.Stride, plane.BlockSize);
                for (var y = 0; y < component.Vertical; y++)
                {
                    // The blocks that only fill up units are not visible.
                    var x = 0;
                    if (Avx512BW.IsSupported && size == 8)
                    {
                        for (; x + 1 < component.Blocks.Width; x += 2)
                        {
                            var block0 = GetBlock(i, x, unitRow * component.Vertical + y);
                            var block1 = GetBlock(i, x + 1, unitRow * component.Vertical + y);
                            JpegInverseTransform.TransformTwo(block0, block1, component.Quantization!, FindLast(block0), FindLast(block1), samples[((y * stride + x) * 8)..], stride);
                        }
                    }
                    for (; x < component.Blocks.Width; x++)
                    {
                        var block = GetBlock(i, x, unitRow * component.Vertical + y);
                        JpegInverseTransform.Transform(block, component.Quantization!, FindLast(block), size, samples[((y * stride + x) * size)..], stride);
                    }
                }
            }
            output.EndUnitRow(sink);
        }
    }

    // Not the exact index, but what makes a difference for the transform: 0 if there is only the first one, or 9 if all are in the upper left quarter.
    private static int FindLast(ReadOnlySpan<short> block)
    {
        var rows = MemoryMarshal.Cast<short, Vector128<short>>(block);
        var upper = rows[0] | rows[1] | rows[2] | rows[3];
        var lower = rows[4] | rows[5] | rows[6] | rows[7];
        if (lower != Vector128<short>.Zero || upper.AsUInt64().GetElement(1) != 0)
        {
            return 63;
        }
        return ((rows[1] | rows[2] | rows[3]) | rows[0].WithElement(0, (short)0)) == Vector128<short>.Zero ? 0 : 9;
    }
}
