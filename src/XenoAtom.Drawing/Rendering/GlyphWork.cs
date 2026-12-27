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
internal static class GlyphWork
{
    // Glyphs of normal fonts have fewer lines and curves. WorkPrices.Glyph is for them.
    private const int MaxEdgesOfGlyph = 128;

    // A source can keep the file of a font open, so nothing here holds it.
    private static readonly ConditionalWeakTable<GlyphSource, Source> s_sources = [];

    // Most runs have only simple glyphs.
    private static readonly object s_simple = new();

    /// <summary>Gets what a run costs more than a run of simple glyphs with the same size. The run keeps it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="work">Gets the price in the space of the run.</param>
    /// <returns><c>false</c> if all its glyphs are simple.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryGet(GlyphRun run, out Work work)
    {
        var known = run.WorkOfGlyphs ??= Find(run);
        work = known is Work value ? value : default;
        return known != s_simple;
    }

    private static object Find(GlyphRun run)
    {
        var (source, sum) = (s_sources.GetOrCreateValue(run.Source), default(Work));
        foreach (var glyph in run.Glyphs)
        {
            sum += source.Get(run.Source, glyph);
        }
        return sum == default ? s_simple : new Work(sum.Things, sum.Lengths * run.Size, sum.Areas * run.Size * run.Size);
    }

    /// <summary>What is known of the glyphs of a source.</summary>
    [SuppressMessage("Performance", "CA1812", Justification = "The table creates it.")]
    private sealed class Source
    {
        // A run can have any numbers, also ones that the font does not have.
        private const int MaxCount = 1 << 16;

        private readonly Lock _lock = new();
        private UnsafeDictionary<uint, Work> _glyphs = new();

        public Work Get(GlyphSource source, uint glyph)
        {
            lock (_lock)
            {
                if (_glyphs.TryGetValue(glyph, out var known))
                {
                    return known;
                }
            }

            // The source is code of others. It can take long, or come back to this class.
            var work = Find(source, glyph);
            lock (_lock)
            {
                if (_glyphs.Count >= MaxCount)
                {
                    _glyphs.Clear();
                }
                _glyphs[glyph] = work;
            }
            return work;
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
                    return new GlyphPainter().TryRecord(source, glyph, Colors.Black, out var picture) ? PictureWork.Get(picture).Total : default;
                default:
                    return default;
            }
        }
    }
}
