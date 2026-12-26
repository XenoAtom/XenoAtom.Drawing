// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>The paints of a frame that are not one color, as the shaders read them. It knows no object of the GPU.</summary>
/// <param name="maxBufferSize">How many bytes a shader can read from a buffer.</param>
/// <param name="hasPieces">
/// Whether gradients have their <see cref="GradientPieces"/> among the <see cref="Stops"/>, as the shaders for Vulkan read them. The renderer without a GPU
/// still reads the stops themselves. When it reads the pieces too, this parameter goes away.
/// </param>
internal sealed partial class PaintTable(uint maxBufferSize, bool hasPieces)
{
    /// <summary>An image in nine parts has a paint for each, and one that says where they are.</summary>
    public const int PaintsOfParts = 10;

    // Larger numbers could overflow in the shader.
    private const double MaxValue = 1e30;

    // From here on, a repeated gradient counts its place again from 0, because a float has too few digits. That moves nothing.
    private const double MaxPlace = 1024;

    // Two circles whose radius is so much larger than their difference are the same one for a float.
    private const double MaxRadius = 1e7;

    // The stops of a frame, 32 MB. This also limits the time for pictures that draw the same gradients again and again.
    private const int MaxStops = 1 << 20;

    // The index is a float in a draw.
    private readonly int _maxCount = Math.Min((int)(maxBufferSize / (uint)Unsafe.SizeOf<GpuPaint>()), 1 << 24);
    private readonly int _maxStops = (int)Math.Min(maxBufferSize / (uint)Unsafe.SizeOf<GpuGradientStop>(), MaxStops);
    private bool _hasNoPlace;
    private UnsafeDictionary<GradientKey, int> _firstStops = new();
    private readonly GradientPiecesCache _pieces = new();

    /// <summary>Gets or sets what the target gets: the one of the frame, or a layer.</summary>
    public GpuPaintTarget Target { get; set; }

    /// <summary>Gets whether there is a gradient. A shadow is none.</summary>
    public bool HasGradients { get; private set; }

    /// <summary>What the shaders read.</summary>
    public UnsafeList<GpuPaint> Paints = new();

    /// <summary>The colors of the gradients, or their pieces, and the numbers of shadows and filters.</summary>
    public UnsafeList<GpuGradientStop> Stops = new();

    /// <summary>Gets whether there is no place for another paint.</summary>
    public bool IsFull => _hasNoPlace || Paints.Count >= _maxCount;

    /// <summary>Gets whether there is a place for an image in nine parts.</summary>
    public bool HasPlaceForParts => Paints.Count <= _maxCount - PaintsOfParts;

    /// <summary>Starts a frame.</summary>
    /// <param name="isEncoded">Whether the target gets the numbers of sRGB, and not linear light.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    /// <param name="bits">How many bits the final target has for a number, if gradients need a pattern against bands: 8, 10 or 0.</param>
    public void Begin(bool isEncoded, bool isClipped, int bits)
    {
        Paints.Clear();
        Stops.Clear();
        _firstStops.Clear();
        _pieces.BeginFrame();
        _hasNoPlace = false;
        HasGradients = false;
        _firstTaps.Clear();
        Target = (isEncoded ? GpuPaintTarget.Encoded : 0) | (isClipped ? GpuPaintTarget.Clipped : 0)
            | bits switch { 8 => GpuPaintTarget.Dithered8, 10 => GpuPaintTarget.Dithered10, _ => 0 };
    }

    /// <summary>Gets the colors of a gradient as the numbers of the <see cref="Target"/>.</summary>
    public GradientPieces GetPieces(Gradient gradient) => _pieces.GetPieces(gradient, (Target & GpuPaintTarget.Encoded) != 0);

    /// <summary>Adds a paint.</summary>
    /// <param name="source">What has the colors. It is visible.</param>
    /// <param name="matrix">Moves the space of the shape to pixels.</param>
    /// <returns>Its index, or -1 if there is no place for its pieces.</returns>
    public int Add(PaintSource source, in Matrix3x2F64 matrix)
    {
        HasGradients = true;
        var paint = source switch
        {
            LinearGradient gradient => Create(gradient, matrix),
            RadialGradient gradient => Create(gradient, matrix),
            SweepGradient gradient => Create(gradient, matrix),
            _ => throw new NotSupportedException($"The renderer does not know {source.GetType()}."),
        };
        if (hasPieces && _hasNoPlace)
        {
            return -1;
        }
        Paints.Add(paint);
        return Paints.Count - 1;
    }

    /// <summary>Adds the shadow of a rounded rectangle.</summary>
    /// <param name="kind">Whether it is an inner one.</param>
    /// <param name="toPaint">Moves pixels to standard deviations from the middle of the rectangle. It is small.</param>
    /// <param name="halfSize">Half of its size in standard deviations.</param>
    /// <param name="radiusX">The widths of the corners: top left, top right, bottom right, bottom left.</param>
    /// <param name="radiusY">Their heights.</param>
    /// <param name="color">What the target gets where the shadow is complete.</param>
    /// <returns>The index of the paint, or -1 if there is no place.</returns>
    public int AddShadow(GpuPaintKind kind, in Matrix3x2F64 toPaint, Vector2 halfSize, Vector4 radiusX, Vector4 radiusY, Vector4 color)
    {
        if (_maxStops - Stops.Count < 2)
        {
            _hasNoPlace = true;
            return -1;
        }
        Paints.Add(new()
        {
            Matrix = new((float)toPaint.M11, (float)toPaint.M12, (float)toPaint.M21, (float)toPaint.M22),
            Offset = new((float)toPaint.M31, (float)toPaint.M32),
            Flags = GpuPaint.CreateFlags(kind, GradientSpread.Pad, GpuPaintSpace.Linear, Target),
            FirstStop = (uint)Stops.Count,
            Start = color,
            End = new(halfSize, 0, 0),
        });
        Stops.Add(new(radiusX, 0));
        Stops.Add(new(radiusY, 0));
        return Paints.Count - 1;
    }

    private GpuPaint Create(LinearGradient gradient, in Matrix3x2F64 matrix)
    {
        // In the space of the paint, the gradient goes from (0, 0) to (1, 0).
        var way = gradient.End - gradient.Start;
        var toShape = new Matrix3x2F64(way.Width, way.Height, -way.Height, way.Width, gradient.Start.X, gradient.Start.Y);
        if (!TryInvert(toShape * gradient.Transform * matrix, out var toPaint))
        {
            return CreateLastColor(gradient);
        }
        if (gradient.Spread != GradientSpread.Pad && Math.Abs(toPaint.M31) > MaxPlace)
        {
            toPaint *= Matrix3x2F64.CreateTranslation(-2 * Math.Round(toPaint.M31 * 0.5), 0);
        }
        return !hasPieces && gradient.Stops is [{ Offset: 0 }, { Offset: 1 }]
            ? CreateTwoColors(gradient, gradient.Values[0], gradient.Values[1], gradient.Spread, toPaint)
            : Create(GpuPaintKind.LinearStops, gradient, toPaint, default);
    }

    private GpuPaint Create(RadialGradient gradient, in Matrix3x2F64 matrix)
    {
        // In the space of the paint, the first center is (0, 0), the second one is on the axis of x, and the larger one of the way between the
        // centers and the difference of the radii is 1.
        var way = gradient.EndCenter - gradient.StartCenter;
        var (length, growth) = (Math.Sqrt(way.LengthSquared), gradient.EndRadius - gradient.StartRadius);
        var scale = Math.Max(length, Math.Abs(growth));
        var (cos, sin) = length > 0 ? (way.Width / length, way.Height / length) : (1, 0);
        var toShape = new Matrix3x2F64(cos * scale, sin * scale, -sin * scale, cos * scale, gradient.StartCenter.X, gradient.StartCenter.Y);
        if (!(gradient.StartRadius < scale * MaxRadius) || !TryInvert(toShape * gradient.Transform * matrix, out var toPaint))
        {
            return CreateLastColor(gradient);
        }
        (length, growth) = (length / scale, growth / scale);
        if (hasPieces && length == 0)
        {
            // The growth is 1 or -1, so a division by it is a multiplication.
            return Create(GpuPaintKind.CircleStops, gradient, toPaint, new((float)growth, (float)(-gradient.StartRadius / scale * growth), 0, 0));
        }

        // Circles that almost touch do it, because the shader could not tell where they do not. No opaque gradient has such circles.
        var factor = (length - growth) * (length + growth);
        if (Math.Abs(factor) < RadialGradient.MinDistance * 0.1)
        {
            factor = 0;
        }
        return Create(GpuPaintKind.RadialStops, gradient, toPaint,
            new((float)length, (float)growth, (float)(gradient.StartRadius / scale), (float)factor));
    }

    private GpuPaint Create(SweepGradient gradient, in Matrix3x2F64 matrix)
    {
        // The shader has the angle in turns.
        var (scale, offset) = (Math.Tau / (gradient.EndAngle - gradient.StartAngle), -gradient.StartAngle / (gradient.EndAngle - gradient.StartAngle));
        var toShape = Matrix3x2F64.CreateTranslation(gradient.Center.X, gradient.Center.Y);
        if (!(Math.Abs(scale) < MaxValue && Math.Abs(offset) < MaxValue) || !TryInvert(toShape * gradient.Transform * matrix, out var toPaint))
        {
            return CreateLastColor(gradient);
        }
        return Create(GpuPaintKind.SweepStops, gradient, toPaint, new((float)scale, (float)offset, 0, 0));
    }

    private GpuPaint Create(GpuPaintKind kind, Gradient gradient, in Matrix3x2F64 toPaint, Vector4 geometry)
    {
        if (hasPieces)
        {
            return CreateWithPieces(kind, gradient, toPaint, geometry, gradient.Spread);
        }

        // Many shapes can have the same gradients, and take turns with them.
        var stops = gradient.Stops;
        if (!_firstStops.TryGetValue(new(gradient), out var firstStop))
        {
            if (stops.Length > _maxStops - Stops.Count)
            {
                _hasNoPlace = true;
                return CreateLastColor(gradient);
            }
            firstStop = Stops.Count;
            _firstStops.Add(new(gradient), firstStop);
            for (var i = 0; i < stops.Length; i++)
            {
                Stops.Add(new(gradient.Values[i], (float)stops[i].Offset));
            }
        }
        var result = CreateTwoColors(gradient, geometry, new(stops.Length, 0, 0, 0), gradient.Spread, toPaint, kind);
        result.FirstStop = (uint)firstStop;
        return result;
    }

    private GpuPaint CreateWithPieces(GpuPaintKind kind, Gradient gradient, in Matrix3x2F64 toPaint, Vector4 geometry, GradientSpread spread)
    {
        var pieces = GetPieces(gradient);
        if (!_firstStops.TryGetValue(new(gradient), out var first))
        {
            var count = pieces.RecordCount;
            if (count > _maxStops - Stops.Count)
            {
                _hasNoPlace = true;
                return default;
            }
            first = Stops.Count;
            _firstStops.Add(new(gradient), first);
            Stops.UnsafeSetCount(first + count);
            pieces.WriteRecords(Stops.AsSpan()[first..]);
        }
        return new()
        {
            Matrix = new((float)toPaint.M11, (float)toPaint.M12, (float)toPaint.M21, (float)toPaint.M22),
            Offset = new((float)toPaint.M31, (float)toPaint.M32),
            Flags = GpuPaint.CreateFlags(kind, spread, GpuPaintSpace.Linear, Target),
            FirstStop = (uint)first,
            Start = geometry,
            End = new(pieces.Pieces.Length, 0, 0, 0),
        };
    }

    // Without a length, every place is behind the end. Nothing repeats there.
    private GpuPaint CreateLastColor(Gradient gradient) => hasPieces
        ? CreateWithPieces(GpuPaintKind.LinearStops, gradient, new(0, 0, 0, 0, 1, 0), default, GradientSpread.Pad)
        : CreateTwoColors(gradient, gradient.Values[^1], gradient.Values[^1], GradientSpread.Pad, default);

    private GpuPaint CreateTwoColors(Gradient gradient, Vector4 start, Vector4 end, GradientSpread spread, in Matrix3x2F64 toPaint, GpuPaintKind kind = GpuPaintKind.LinearGradient)
    {
        var space = gradient.Interpolation switch
        {
            ColorInterpolation.EncodedSrgb => GpuPaintSpace.Srgb,
            ColorInterpolation.Oklab => GpuPaintSpace.Oklab,
            _ => GpuPaintSpace.Linear,
        };
        return new()
        {
            Matrix = new((float)toPaint.M11, (float)toPaint.M12, (float)toPaint.M21, (float)toPaint.M22),
            Offset = new((float)toPaint.M31, (float)toPaint.M32),
            Flags = GpuPaint.CreateFlags(kind, spread, space, Target),
            Start = start,
            End = end,
        };
    }

    /// <summary>Gets whether the shaders can compute with a matrix. The answer is no if it has a NaN.</summary>
    public static bool IsSmall(in Matrix3x2F64 matrix)
        => Math.Abs(matrix.M11) < MaxValue && Math.Abs(matrix.M12) < MaxValue && Math.Abs(matrix.M21) < MaxValue && Math.Abs(matrix.M22) < MaxValue
           && Math.Abs(matrix.M31) < MaxValue && Math.Abs(matrix.M32) < MaxValue;

    private static bool TryInvert(in Matrix3x2F64 matrix, out Matrix3x2F64 result) => matrix.TryInvert(out result) && IsSmall(result);

    private readonly struct GradientKey(Gradient gradient) : IEquatable<GradientKey>
    {
        private readonly Gradient _gradient = gradient;

        public bool Equals(GradientKey other) => ReferenceEquals(_gradient, other._gradient);

        public override bool Equals(object? obj) => obj is GradientKey other && Equals(other);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(_gradient);
    }
}
