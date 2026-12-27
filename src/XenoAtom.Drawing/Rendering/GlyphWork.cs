// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// Finds what the glyphs of a run cost that are no simple outlines. A font can come from a stranger too, with outlines of many thousand points, or with
/// paintings of thousands of layers.
/// </summary>
/// <remarks>
/// To know what a glyph costs, somebody has to read it from its font. A picture finds its price before anybody pays, so for this price, only a part of each font is read.
/// What is left is only read by a frame that has paid for all glyphs before.
/// </remarks>
internal static class GlyphWork
{
    // Glyphs of normal fonts have fewer lines and curves. WorkPrices.Glyph is for them.
    private const int MaxEdgesOfGlyph = 128;

    // What the glyphs of a font that nobody has paid for can cost together. After that, nobody reads another one of this font without paying. It is about a million
    // edges, which are read in some milliseconds. The simple glyphs do not count.
    private const double MaxFreeWork = 1 << 30;

    // A source can keep the file of a font open, so nothing here holds it.
    private static readonly ConditionalWeakTable<GlyphSource, Source> s_sources = [];

    // Most runs have only simple glyphs.
    private static readonly object s_simple = new();

    // A run with a glyph that nobody could read for free
    private static readonly object s_unread = new();

    /// <summary>Gets what a run costs more than a run of simple glyphs with the same size. The run keeps it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="work">Gets the price in the space of the run. It is <see cref="Work.Endless"/> if somebody has to pay before the glyphs are read.</param>
    /// <returns><c>false</c> if all its glyphs are simple.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryGet(GlyphRun run, out Work work)
    {
        var known = run.WorkOfGlyphs ?? Find(run, Matrix3x2F64.Identity, double.PositiveInfinity, isPaid: false);
        work = known is Work value ? value : Work.Endless;
        return known != s_simple;
    }

    /// <summary>The same after <see cref="TryRead"/>, also for glyphs that somebody has paid for.</summary>
    /// <param name="run">The run.</param>
    /// <param name="work">Gets the price in the space of the run.</param>
    /// <returns><c>false</c> if all its glyphs are simple.</returns>
    public static bool TryGetRead(GlyphRun run, out Work work)
    {
        if (run.WorkOfGlyphs is PaidWork paid)
        {
            work = paid.Work;
            return true;
        }
        return TryGet(run, out work);
    }

    /// <summary>
    /// Reads the glyphs of a run, one after the other, as long as somebody can pay for them. Then <see cref="TryGetRead"/> knows their price. <see cref="TryGet"/> still does
    /// not, so that a picture has the same price each time it is recorded.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="matrix">Moves the run to pixels.</param>
    /// <param name="left">How much work is left.</param>
    /// <returns><c>false</c> if they cost more.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryRead(GlyphRun run, in Matrix3x2F64 matrix, double left)
        => (run.WorkOfGlyphs ?? Find(run, Matrix3x2F64.Identity, double.PositiveInfinity, isPaid: false)) != s_unread || Find(run, matrix, left, isPaid: true) != s_unread;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object Find(GlyphRun run, in Matrix3x2F64 matrix, double left, bool isPaid)
    {
        var (source, sum) = (s_sources.GetOrCreateValue(run.Source), default(Work));
        foreach (var glyph in run.Glyphs)
        {
            if (!source.TryGet(run.Source, glyph, isPaid, out var work))
            {
                return run.WorkOfGlyphs = s_unread;
            }
            if (work == default)
            {
                continue;
            }
            sum += work;

            // The frame decides with the price of the whole command, which can have other roundings. What costs twice as much as there is never fits.
            if (isPaid && !(GetWork(sum, run.Size).Transform(matrix).Total <= 2 * left))
            {
                return s_unread;
            }
        }
        return run.WorkOfGlyphs = isPaid ? new PaidWork(GetWork(sum, run.Size)) : sum == default ? s_simple : GetWork(sum, run.Size);
    }

    private static Work GetWork(in Work sum, double size) => new(sum.Things, sum.Lengths * size, sum.Areas * size * size);

    private sealed class PaidWork(Work work)
    {
        public Work Work { get; } = work;
    }

    /// <summary>What is known of the glyphs of a source.</summary>
    [SuppressMessage("Performance", "CA1812", Justification = "The table creates it.")]
    private sealed class Source
    {
        // A run can have any numbers, also ones that the font does not have.
        private const int MaxCount = 1 << 16;

        private readonly Lock _lock = new();
        private UnsafeDictionary<uint, (Work Work, bool IsPaid)> _glyphs = new();
        private double _freeWork = MaxFreeWork;

        public bool TryGet(GlyphSource source, uint glyph, bool isPaid, out Work work)
        {
            lock (_lock)
            {
                if (_glyphs.TryGetValue(glyph, out var known))
                {
                    work = known.Work;
                    return isPaid || !known.IsPaid; // It is not free later, or the price of a picture would change
                }
                if (!isPaid && !(_freeWork > 0))
                {
                    work = default;
                    return false;
                }
            }

            // The source is code of others. It can take long, or come back to this class.
            work = Find(source, glyph);
            lock (_lock)
            {
                if (_glyphs.Count >= MaxCount)
                {
                    _glyphs.Clear();
                }
                _glyphs[glyph] = (work, isPaid);
                _freeWork -= isPaid ? 0 : work.Things;
            }
            return true;
        }

        private static Work Find(GlyphSource source, uint glyph)
        {
            switch (source.GetKind(glyph))
            {
                case GlyphKind.Outline:
                    var outline = new PathBuilder();
                    return source.TryGetOutline(glyph, outline) && PathData.GetSize(outline.Verbs, outline.Points) is { EdgeCount: > MaxEdgesOfGlyph } size
                        ? new(size.EdgeCount * WorkPrices.Edge, size.Length * WorkPrices.EdgePixel, 0)
                        : default;
                case GlyphKind.Painting:
                    // To decode a bitmap takes much longer than all else here, and its file says how many pixels it has
                    var painter = new GlyphPainter { ReadsPixels = false };
                    return painter.TryRecord(source, glyph, Colors.Black, out var picture)
                        ? PictureWork.Get(picture).Total + new Work(painter.PixelsOfBitmaps * WorkPrices.FontPixel, 0, 0)
                        : default;
                default:
                    return default;
            }
        }
    }
}
