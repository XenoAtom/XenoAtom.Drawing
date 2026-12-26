// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using static XenoAtom.Interop.harfbuzz;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>
/// A face at one place on its axes, with one palette. All fonts with the same ones share it, whatever their size: the numbers it gives are parts of
/// a unit of the font. It is immutable, and several threads can use it.
/// </summary>
internal sealed unsafe class FontInstance : GlyphSource
{
    /// <summary>The bytes that an instance takes, about: 2 KB of HarfBuzz, and the <see cref="GlyphInfo"/> of the first glyphs.</summary>
    public const int EstimatedSize = 8 * 1024;

    /// <summary>How many parts a unit of the font has. The advances of a variable font are not whole units.</summary>
    private const int PartsPerUnit = 64;

    /// <summary>How many glyphs share an array of <see cref="GlyphInfo"/>.</summary>
    private const int PageLength = 128;

    private readonly hb_font_t _font;
    private Metrics? _metrics;
    private LetterHeights? _letterHeights;
    private StyleValue? _style;

    private readonly bool _hasColor;

    // What is known of the glyphs, because somebody asked for them.
    private readonly GlyphInfo[]?[] _pages;

    public FontInstance(FontFace face, hb_face_t nativeFace, FontInstanceKey key)
    {
        Face = face;
        Key = key;
        _font = hb_font_create(nativeFace);
        PartsPerEm = face.UnitsPerEm * PartsPerUnit;
        hb_font_set_scale(_font, PartsPerEm, PartsPerEm);
        if (key.Coordinates.Length > 0)
        {
            hb_font_set_var_coords_design(_font, key.Coordinates);
        }
        if (key.PointSize > 0)
        {
            hb_font_set_ptem(_font, key.PointSize);
        }
        hb_font_make_immutable(_font);
        _hasColor = face.HasColorGlyphs && PaintingReader.CanVary(nativeFace);
        _pages = new GlyphInfo[]?[(face.GlyphCount + PageLength - 1) / PageLength];
    }

    ~FontInstance() => hb_font_destroy(_font);

    public FontFace Face { get; }

    public FontInstanceKey Key { get; }

    /// <summary>Gets how many parts the size of the font has. An advance times the size, divided by this number, has the unit of the size.</summary>
    public int PartsPerEm { get; }

    /// <summary>Gets the font of HarfBuzz. The caller keeps this object alive until the call has returned, with <see cref="GC.KeepAlive"/>.</summary>
    public hb_font_t Handle => _font;

    /// <summary>Gets the measures of the font for a size of 1.</summary>
    public ref readonly FontMetrics UnitMetrics => ref (_metrics ??= new Metrics(ReadMetrics())).Value;

    /// <inheritdoc />
    public override double XHeight => Heights.X;

    /// <inheritdoc />
    public override double CapHeight => Heights.H;

    // Those of the letters. The numbers in the tables of a font can be other ones.
    private LetterHeights Heights => _letterHeights ??= new(GetHeight('x'), GetHeight('H'));

    public bool HasCharacter(int codePoint) => TryGetGlyph(codePoint, out _);

    public bool HasCharacter(int codePoint, int variationSelector)
    {
        var hasGlyph = hb_font_get_variation_glyph(_font, (uint)codePoint, (uint)variationSelector, out var glyph) != 0 && glyph < (uint)Face.GlyphCount;
        GC.KeepAlive(this);
        return hasGlyph;
    }

    private bool TryGetGlyph(int codePoint, out uint glyph)
    {
        var hasGlyph = hb_font_get_nominal_glyph(_font, (uint)codePoint, out glyph) != 0 && glyph < (uint)Face.GlyphCount;
        GC.KeepAlive(this);
        return hasGlyph;
    }

    // 0 if the font does not have the character.
    private double GetHeight(char character) => TryGetGlyph(character, out var glyph) && GetInfo(glyph) is { Kind: GlyphKind.Outline } info ? Math.Max(-info.Bounds.Top, 0) : 0;

    /// <inheritdoc />
    public override GlyphKind GetKind(uint glyph) => GetInfo(glyph).Kind;

    /// <inheritdoc />
    public override RectF64 GetBounds(uint glyph) => GetInfo(glyph).Bounds;

    /// <inheritdoc />
    public override bool TryGetOutline(uint glyph, PathBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (!GetInfo(glyph).HasOutline)
        {
            return false;
        }

        OutlineReader.Read(_font, glyph, Scale, -Scale, builder);
        GC.KeepAlive(this);
        return true;
    }

    /// <inheritdoc />
    public override bool TryPaint(uint glyph, IGlyphPainter painter)
    {
        ArgumentNullException.ThrowIfNull(painter);
        var info = GetInfo(glyph);
        if (info.Kind != GlyphKind.Painting)
        {
            return false;
        }

        if (info.NeedsClip)
        {
            // It must not cut what is drawn, or a pixel at the edge would be cut twice. So it is a unit larger on each side.
            painter.PushClip(info.Bounds.Inflate(1));
        }
        PaintingReader.TryRead(_font, glyph, Scale, Key.Palette, painter, clock: null);
        if (info.NeedsClip)
        {
            painter.PopClip();
        }
        GC.KeepAlive(this);
        return true;
    }

    /// <summary>Gets what goes from the units of HarfBuzz to the space of a glyph.</summary>
    private double Scale => 1.0 / PartsPerEm;

    private GlyphInfo GetInfo(uint glyph)
    {
        if (glyph >= (uint)Face.GlyphCount)
        {
            return default;
        }

        ref var page = ref _pages[glyph / PageLength];
        var infos = Volatile.Read(ref page) ?? Interlocked.CompareExchange(ref page, new GlyphInfo[PageLength], null) ?? page;
        ref var info = ref infos[glyph % PageLength];
        if (!Volatile.Read(ref info.IsKnown))
        {
            var hasOutline = OutlineReader.TryMeasure(_font, glyph, out var parts);
            var bounds = parts.IsEmpty ? default : new RectF64(parts.Left * Scale, -parts.Bottom * Scale, parts.Right * Scale, -parts.Top * Scale);
            var kind = hasOutline ? GlyphKind.Outline : GlyphKind.Empty;
            var needsClip = false;
            if (_hasColor && PaintingReader.HasPainting(_font, glyph))
            {
                var painting = new PaintingBounds();
                if (PaintingReader.TryRead(_font, glyph, Scale, Key.Palette, painting, TimeProvider.System) && !painting.Bounds.IsEmpty)
                {
                    (kind, bounds, needsClip) = (GlyphKind.Painting, painting.Bounds, painting.NeedsClip);
                }
            }
            GC.KeepAlive(this);
            lock (infos)
            {
                // Another thread can have done the same. The first answer stays, because a limit of time can give two.
                if (!info.IsKnown)
                {
                    info.Bounds = bounds;
                    info.Kind = kind;
                    info.HasOutline = hasOutline;
                    info.NeedsClip = needsClip;
                    Volatile.Write(ref info.IsKnown, true);
                }
            }
        }
        return info;
    }

    /// <summary>Gets the weight, the slant and the width.</summary>
    public FontStyle Style => (_style ??= new StyleValue(ReadStyle())).Value;

    private FontStyle ReadStyle()
    {
        var weight = (FontWeight)Math.Clamp((int)MathF.Round(hb_style_get_value(_font, hb_style_tag_t.HB_STYLE_TAG_WEIGHT)), 1, 1000);
        var width = hb_style_get_value(_font, hb_style_tag_t.HB_STYLE_TAG_WIDTH);
        width = width > 0 ? width : 100;
        var isItalic = hb_style_get_value(_font, hb_style_tag_t.HB_STYLE_TAG_ITALIC) > 0;
        var degrees = 0.0 - hb_style_get_value(_font, hb_style_tag_t.HB_STYLE_TAG_SLANT_ANGLE); // A font counts the other way round.
        GC.KeepAlive(this);
        return isItalic || degrees == 0
            ? new FontStyle(weight, isItalic ? FontSlant.Italic : FontSlant.Upright, width)
            : FontStyle.CreateOblique(weight, Math.Clamp(degrees, -90, 90), width);
    }

    private FontMetrics ReadMetrics()
    {
        var hasExtents = hb_font_get_h_extents(_font, out var extents) != 0 && (extents.ascender != 0 || extents.descender != 0);
        var metrics = new FontMetrics
        {
            // Without extents: the usual parts of a line, as browsers have them.
            Ascent = hasExtents ? (double)extents.ascender / PartsPerEm : 0.8,
            Descent = hasExtents ? -(double)extents.descender / PartsPerEm : 0.2,
            LineGap = hasExtents ? Math.Max(0, (double)extents.line_gap / PartsPerEm) : 0,
            XHeight = Read(hb_ot_metrics_tag_t.HB_OT_METRICS_TAG_X_HEIGHT),
            CapHeight = Read(hb_ot_metrics_tag_t.HB_OT_METRICS_TAG_CAP_HEIGHT),
            UnderlinePosition = -Read(hb_ot_metrics_tag_t.HB_OT_METRICS_TAG_UNDERLINE_OFFSET),
            UnderlineThickness = Read(hb_ot_metrics_tag_t.HB_OT_METRICS_TAG_UNDERLINE_SIZE),
            StrikeoutPosition = Read(hb_ot_metrics_tag_t.HB_OT_METRICS_TAG_STRIKEOUT_OFFSET),
            StrikeoutThickness = Read(hb_ot_metrics_tag_t.HB_OT_METRICS_TAG_STRIKEOUT_SIZE),
        };
        GC.KeepAlive(this);
        return metrics;

        double Read(hb_ot_metrics_tag_t tag)
        {
            hb_ot_metrics_get_position_with_fallback(_font, tag, out var position);
            return (double)position / PartsPerEm;
        }
    }

    /// <summary>What a glyph shows.</summary>
    private struct GlyphInfo
    {
        /// <summary>The place of its control points or of its painting, in the space of the glyph.</summary>
        public RectF64 Bounds;
        public GlyphKind Kind;

        /// <summary>Whether it has an outline, which a painting can have too.</summary>
        public bool HasOutline;

        /// <summary>Whether its painting has a fill without a clip.</summary>
        public bool NeedsClip;

        /// <summary>Whether the other fields are set. It is written last.</summary>
        public bool IsKnown;
    }

    /// <summary>A class, so that another thread sees all values or none.</summary>
    private sealed class Metrics(FontMetrics value)
    {
        public readonly FontMetrics Value = value;
    }

    /// <inheritdoc cref="Metrics" />
    private sealed class StyleValue(FontStyle value)
    {
        public readonly FontStyle Value = value;
    }

    /// <inheritdoc cref="Metrics" />
    private sealed class LetterHeights(double x, double h)
    {
        public readonly double X = x;
        public readonly double H = h;
    }
}
