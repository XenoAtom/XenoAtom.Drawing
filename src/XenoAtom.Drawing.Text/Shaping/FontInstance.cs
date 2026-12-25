// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using static XenoAtom.Interop.harfbuzz;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>
/// A face at one place on its axes. All fonts with the same place share it, whatever their size: the numbers it gives are parts of
/// a unit of the font. It is immutable, and several threads can use it.
/// </summary>
internal sealed unsafe class FontInstance : GlyphSource
{
    /// <summary>How many parts a unit of the font has. The advances of a variable font are not whole units.</summary>
    private const int PartsPerUnit = 64;

    /// <summary>How many glyphs share an array of <see cref="GlyphInfo"/>.</summary>
    private const int PageLength = 128;

    private readonly hb_font_t _font;
    private Metrics? _metrics;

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

    public bool HasCharacter(int codePoint)
    {
        var hasGlyph = hb_font_get_nominal_glyph(_font, (uint)codePoint, out var glyph) != 0 && glyph < (uint)Face.GlyphCount;
        GC.KeepAlive(this);
        return hasGlyph;
    }

    /// <inheritdoc />
    public override GlyphKind GetKind(uint glyph) => GetInfo(glyph).Kind;

    /// <inheritdoc />
    public override RectF64 GetBounds(uint glyph)
    {
        var bounds = GetInfo(glyph).Bounds;
        var scale = 1.0 / PartsPerEm;
        return bounds.IsEmpty ? default : new RectF64(bounds.Left * scale, -bounds.Bottom * scale, bounds.Right * scale, -bounds.Top * scale);
    }

    /// <inheritdoc />
    public override bool TryGetOutline(uint glyph, PathBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (GetInfo(glyph).Kind != GlyphKind.Outline)
        {
            return false;
        }

        OutlineReader.Read(_font, glyph, 1.0 / PartsPerEm, builder);
        GC.KeepAlive(this);
        return true;
    }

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
            // Several threads can do this at the same time, but they write the same.
            info.Kind = OutlineReader.TryMeasure(_font, glyph, out var bounds) ? GlyphKind.Outline : GlyphKind.Empty;
            info.Bounds = bounds;
            GC.KeepAlive(this);
            Volatile.Write(ref info.IsKnown, true);
        }
        return info;
    }

    public FontStyle ReadStyle() => ReadStyle(out _);

    public FontStyle ReadStyle(out float angle)
    {
        var weight = hb_style_get_value(_font, hb_style_tag_t.HB_STYLE_TAG_WEIGHT);
        var width = hb_style_get_value(_font, hb_style_tag_t.HB_STYLE_TAG_WIDTH);
        var isItalic = hb_style_get_value(_font, hb_style_tag_t.HB_STYLE_TAG_ITALIC) > 0;
        angle = hb_style_get_value(_font, hb_style_tag_t.HB_STYLE_TAG_SLANT_ANGLE);
        GC.KeepAlive(this);
        return new FontStyle(
            (FontWeight)Math.Clamp((int)MathF.Round(weight), 1, 1000),
            isItalic ? FontSlant.Italic : angle != 0 ? FontSlant.Oblique : FontSlant.Upright,
            width > 0 ? width : 100);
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
        /// <summary>The place of its control points, in parts of a unit of the font, with y pointing up.</summary>
        public RectF32 Bounds;
        public GlyphKind Kind;

        /// <summary>Whether the other fields are set. It is written last.</summary>
        public bool IsKnown;
    }

    /// <summary>A class, so that another thread sees all values or none.</summary>
    private sealed class Metrics(FontMetrics value)
    {
        public readonly FontMetrics Value = value;
    }
}
