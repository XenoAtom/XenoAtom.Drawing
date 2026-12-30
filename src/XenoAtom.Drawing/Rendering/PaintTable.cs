// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>The paints of a frame that are not one color, as the shaders read them. It knows no object of the GPU.</summary>
/// <param name="maxBufferSize">How many bytes a shader can read from a buffer.</param>
/// <param name="pieces">What finds the colors of gradients again. It begins its frames for itself, because one frame can fill this table several times.</param>
internal sealed partial class PaintTable(uint maxBufferSize, GradientPiecesCache pieces)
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
    private readonly int _maxCountOfFrame = Math.Min((int)(maxBufferSize / (uint)Unsafe.SizeOf<GpuPaint>()), 1 << 24);
    private readonly int _maxStopsOfFrame = (int)Math.Min(maxBufferSize / (uint)Unsafe.SizeOf<GpuGradientStop>(), MaxStops);
    private int _maxCount;
    private int _maxStops;
    private bool _hasNoPlace;
    private BlendSpace _blendSpace;
    private UnsafeList<GpuPaint> _paints = new();
    private UnsafeDictionary<GradientKey, int> _firstStops = new();

    /// <summary>Gets what finds the colors of gradients again.</summary>
    public GradientPiecesCache Pieces { get; } = pieces;

    /// <summary>Gets or sets what the target gets: the one of the frame, or a layer.</summary>
    public GpuPaintTarget Target { get; set; }

    /// <summary>Gets whether there is a gradient. A shadow is none.</summary>
    public bool HasGradients { get; private set; }

    /// <summary>Gets whether there is a paint that only the shader for all paints knows: <see cref="GpuPaint.IsRare"/>.</summary>
    public bool HasRarePaints { get; private set; }

    /// <summary>Gets what the shaders read. Only <see cref="Add(in GpuPaint)"/> adds to it.</summary>
    public Span<GpuPaint> Paints => _paints.AsSpan();

    /// <summary>The <see cref="GradientPieces"/> of the gradients, and the numbers of shadows, filters and tints.</summary>
    public UnsafeList<GpuGradientStop> Stops = new();

    /// <summary>Gets whether there is no place for another paint.</summary>
    public bool IsFull => _hasNoPlace || _paints.Count >= _maxCount;

    /// <summary>Gets whether there is a place for an image in nine parts.</summary>
    public bool HasPlaceForParts => _paints.Count <= _maxCount - PaintsOfParts;

    /// <summary>Gets whether there is a stop for another tint.</summary>
    public bool HasPlaceForTint => Stops.Count < _maxStops;

    /// <summary>Leaves a part of the table for what comes after a picture with a limit: see <see cref="PictureReserve"/>.</summary>
    /// <returns>What <see cref="EndPicture"/> needs.</returns>
    public (int MaxCount, int MaxStops, bool HasNoPlace) BeginPicture()
    {
        var before = (_maxCount, _maxStops, _hasNoPlace);
        (_maxCount, _maxStops) = (PictureReserve.GetMax(_maxCount, _paints.Count), PictureReserve.GetMax(_maxStops, Stops.Count));
        return before;
    }

    /// <summary>Gives the rest of the table to what comes now.</summary>
    /// <param name="before">What <see cref="BeginPicture"/> returned.</param>
    public void EndPicture((int MaxCount, int MaxStops, bool HasNoPlace) before)
        => (_maxCount, _maxStops, _hasNoPlace) = (before.MaxCount, before.MaxStops, _hasNoPlace && before.HasNoPlace);

    /// <summary>Starts with an empty table.</summary>
    /// <param name="blendSpace">What the target mixes.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    /// <param name="bits">How many bits the final target has for a number, if gradients need a pattern against bands: 8, 10 or 0.</param>
    public void Begin(BlendSpace blendSpace, bool isClipped, int bits)
    {
        Clear();
        (_maxCount, _maxStops) = (_maxCountOfFrame, _maxStopsOfFrame);
        Target = bits switch { 8 => GpuPaintTarget.Dithered8, 10 => GpuPaintTarget.Dithered10, _ => 0 };
        SetMixing(new(blendSpace, isClipped));
    }

    /// <summary>Changes what the colors of the next paints are for. The pattern against bands stays.</summary>
    public void SetMixing(ColorMixing mixing)
    {
        _blendSpace = mixing.BlendSpace;
        Target = (Target & GpuPaintTarget.Dithered) | mixing.BlendSpace.ToTargetFlag() | (mixing.IsClipped ? GpuPaintTarget.Clipped : 0);
    }

    /// <summary>Forgets all paints, because nobody sees them. What a picture with a limit leaves for others stays.</summary>
    public void Clear()
    {
        _paints.Clear();
        Stops.Clear();
        _firstStops.Clear();
        _firstTaps.Clear();
        (_hasNoPlace, HasGradients, HasRarePaints) = (false, false, false);
    }

    /// <summary>Gets the colors of a gradient as the numbers of the <see cref="Target"/>.</summary>
    public GradientPieces GetPieces(Gradient gradient) => Pieces.GetPieces(gradient, _blendSpace);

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
        return _hasNoPlace ? -1 : Add(paint);
    }

    /// <summary>Adds a paint, or an image, a layer or a filter in the form of one.</summary>
    /// <returns>Its index.</returns>
    public int Add(in GpuPaint paint)
    {
        HasRarePaints |= GpuPaint.IsRare(paint.Flags);
        _paints.AddByRef(paint);
        return _paints.Count - 1;
    }

    /// <summary>Adds a perspective plane paint.</summary>
    /// <returns>Its index.</returns>
    public int Add(in GpuPlanePaint plane) => Add(Unsafe.BitCast<GpuPlanePaint, GpuPaint>(plane));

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
        var firstStop = (uint)Stops.Count;
        Stops.Add(new(radiusX, 0));
        Stops.Add(new(radiusY, 0));
        return Add(new GpuPaint
        {
            Matrix = new((float)toPaint.M11, (float)toPaint.M12, (float)toPaint.M21, (float)toPaint.M22),
            Offset = new((float)toPaint.M31, (float)toPaint.M32),
            Flags = GpuPaint.CreateFlags(kind, GradientSpread.Pad, Target),
            FirstStop = firstStop,
            Start = color,
            End = new(halfSize, 0, 0),
        });
    }

    /// <summary>Adds the color of an image that has only one: <see cref="GpuImage.SetTint"/>.</summary>
    /// <param name="color">What the target gets where the image is opaque.</param>
    /// <param name="stop">The index of its stop.</param>
    /// <returns>Whether there is a place for it.</returns>
    public bool TryAddTint(Vector4 color, out int stop)
    {
        stop = Stops.Count;
        if (!HasPlaceForTint)
        {
            _hasNoPlace = true;
            return false;
        }
        // A window or nine parts can get their tint after their paints have been added.
        HasRarePaints = true;
        Stops.Add(new(color, 0));
        return true;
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
        return Create(GpuPaintKind.LinearStops, gradient, toPaint, default, gradient.Spread);
    }

    private GpuPaint Create(RadialGradient gradient, in Matrix3x2F64 matrix)
    {
        // In the space of the paint, the first center is (0, 0), the second one is on the axis of x, and the larger one of the way between the
        // centers and the difference of the radii is 1.
        var way = gradient.EndCenter - gradient.StartCenter;
        var (length, growth) = (gradient.CenterDistance, gradient.EndRadius - gradient.StartRadius);
        var scale = Math.Max(length, Math.Abs(growth));
        var (cos, sin) = length > 0 ? (way.Width / length, way.Height / length) : (1, 0);
        var toShape = new Matrix3x2F64(cos * scale, sin * scale, -sin * scale, cos * scale, gradient.StartCenter.X, gradient.StartCenter.Y);
        if (!(gradient.StartRadius < scale * MaxRadius) || !TryInvert(toShape * gradient.Transform * matrix, out var toPaint))
        {
            return CreateLastColor(gradient);
        }
        (length, growth) = (length / scale, growth / scale);
        if (length == 0)
        {
            // The growth is 1 or -1, so a division by it is a multiplication.
            return Create(GpuPaintKind.CircleStops, gradient, toPaint, new((float)growth, (float)(-gradient.StartRadius / scale * growth), 0, 0), gradient.Spread);
        }

        // Circles that almost touch do it, because the shader could not tell where they do not. No opaque gradient has such circles.
        var factor = (length - growth) * (length + growth);
        if (Math.Abs(factor) < RadialGradient.MinDistance * 0.1)
        {
            factor = 0;
        }
        return Create(GpuPaintKind.RadialStops, gradient, toPaint,
            new((float)length, (float)growth, (float)(gradient.StartRadius / scale), (float)factor), gradient.Spread);
    }

    private GpuPaint Create(SweepGradient gradient, in Matrix3x2F64 matrix)
    {
        // The shader has the angle in turns. In the space of the paint, it counts from the start, and grows to the end.
        var way = gradient.EndAngle - gradient.StartAngle;
        var (scale, offset, toShape) = (Math.Tau / Math.Abs(way), 0.0, Matrix3x2F64.CreateTranslation(gradient.Center.X, gradient.Center.Y));
        if (gradient.CountsFromZero)
        {
            (scale, offset) = (Math.Tau / way, -gradient.StartAngle / way);
        }
        else
        {
            toShape = Matrix3x2F64.CreateScale(1, way < 0 ? -1 : 1) * Matrix3x2F64.CreateRotation(gradient.StartAngle) * toShape;
        }
        if (!(Math.Abs(scale) < MaxValue && Math.Abs(offset) < MaxValue) || !TryInvert(toShape * gradient.Transform * matrix, out var toPaint))
        {
            return CreateLastColor(gradient);
        }
        return Create(GpuPaintKind.SweepStops, gradient, toPaint, new((float)scale, (float)offset, 0, 0), gradient.Spread);
    }

    // Many shapes can have the same gradients, and take turns with them.
    private GpuPaint Create(GpuPaintKind kind, Gradient gradient, in Matrix3x2F64 toPaint, Vector4 geometry, GradientSpread spread)
    {
        var pieces = GetPieces(gradient);
        var (hasMean, isClipped) = (IsFinerThanPixels(kind, toPaint, geometry, spread), (Target & GpuPaintTarget.Clipped) != 0);
        var key = new GradientKey(gradient, _blendSpace, hasMean, hasMean && isClipped);
        if (!_firstStops.TryGetValue(key, out var first))
        {
            var count = hasMean ? GradientPieces.RecordsOfPiece : pieces.RecordCount;
            if (count > _maxStops - Stops.Count)
            {
                _hasNoPlace = true;
                return default;
            }
            first = Stops.Count;
            _firstStops.Add(key, first);
            Stops.UnsafeSetCount(first + count);
            if (hasMean)
            {
                pieces.WriteMean(Stops.AsSpan()[first..], isClipped);
            }
            else
            {
                pieces.WriteRecords(Stops.AsSpan()[first..]);
            }
        }
        return new()
        {
            Matrix = new((float)toPaint.M11, (float)toPaint.M12, (float)toPaint.M21, (float)toPaint.M22),
            Offset = new((float)toPaint.M31, (float)toPaint.M32),
            Flags = GpuPaint.CreateFlags(kind, spread, Target),
            FirstStop = (uint)first,
            Start = geometry,
            End = new(hasMean ? 1 : pieces.Pieces.Length, 0, 0, 0),
        };
    }

    // Gets whether a gradient repeats all of its colors from each pixel to the next one. Then a pixel would have any of them, so it gets the mean. A sweep is
    // only so fine close to its center.
    private static bool IsFinerThanPixels(GpuPaintKind kind, in Matrix3x2F64 toPaint, Vector4 geometry, GradientSpread spread)
    {
        if (spread == GradientSpread.Pad || kind == GpuPaintKind.SweepStops)
        {
            return false;
        }

        // How far the place moves with a pixel: along the line, or where the circles are farthest apart
        var minSlope = spread == GradientSpread.Reflect ? 2 : 1;
        if (kind == GpuPaintKind.LinearStops)
        {
            return double.Hypot(toPaint.M11, toPaint.M21) >= minSlope;
        }
        var squares = toPaint.M11 * toPaint.M11 + toPaint.M12 * toPaint.M12 + toPaint.M21 * toPaint.M21 + toPaint.M22 * toPaint.M22;
        var area = Math.Abs(toPaint.M11 * toPaint.M22 - toPaint.M12 * toPaint.M21);
        var slope = area / Math.Sqrt((squares + Math.Sqrt(Math.Max(squares * squares - 4 * area * area, 0))) * 0.5);
        return kind == GpuPaintKind.CircleStops ? slope >= minSlope
            : slope >= minSlope * (geometry.X + Math.Abs(geometry.Y)) || AreCirclesCloserThan(1.0 / minSlope, toPaint, geometry.X, Math.Abs(geometry.Y));
    }

    // Gets whether no point of a circle is farther from the same point of the next circle. The centers move by the length, and the radius grows. The largest
    // distance can be at any angle, because the matrix can stretch the circles in another direction than the one in which they move.
    private static bool AreCirclesCloserThan(double distance, in Matrix3x2F64 toPaint, double length, double growth)
    {
        if (!toPaint.TryInvert(out var toPixels) || !IsCloser(1, 0) || !IsCloser(-1, 0))
        {
            return false;
        }
        const int count = 64;
        for (var i = 1; i < count; i++)
        {
            var (sin, cos) = Math.SinCos(i * (Math.Tau / count));
            if (!IsCloser(cos, sin))
            {
                return false;
            }
        }
        return true;

        bool IsCloser(double cos, double sin)
        {
            var (x, y) = (length + growth * cos, growth * sin);
            return double.Hypot(x * toPixels.M11 + y * toPixels.M21, x * toPixels.M12 + y * toPixels.M22) <= distance;
        }
    }

    // Without a length, every place is behind the last stop. Nothing repeats there.
    private GpuPaint CreateLastColor(Gradient gradient)
        => Create(GpuPaintKind.LinearStops, gradient, new(0, 0, 0, 0, GradientPieces.MaxPlace, 0), default, GradientSpread.Pad);

    /// <summary>Gets whether the shaders can compute with a matrix. The answer is no if it has a NaN.</summary>
    public static bool IsSmall(in Matrix3x2F64 matrix)
        => Math.Abs(matrix.M11) < MaxValue && Math.Abs(matrix.M12) < MaxValue && Math.Abs(matrix.M21) < MaxValue && Math.Abs(matrix.M22) < MaxValue
           && Math.Abs(matrix.M31) < MaxValue && Math.Abs(matrix.M32) < MaxValue;

    private static bool TryInvert(in Matrix3x2F64 matrix, out Matrix3x2F64 result) => matrix.TryInvert(out result) && IsSmall(result);

    private readonly struct GradientKey(Gradient gradient, BlendSpace blendSpace, bool hasMean, bool isClipped) : IEquatable<GradientKey>
    {
        private readonly Gradient _gradient = gradient;
        private readonly BlendSpace _blendSpace = blendSpace;
        private readonly bool _hasMean = hasMean;
        private readonly bool _isClipped = isClipped;

        public bool Equals(GradientKey other) => ReferenceEquals(_gradient, other._gradient) && _blendSpace == other._blendSpace && _hasMean == other._hasMean && _isClipped == other._isClipped;

        public override bool Equals(object? obj) => obj is GradientKey other && Equals(other);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(_gradient);
    }
}
