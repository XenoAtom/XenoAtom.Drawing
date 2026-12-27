// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;
using static XenoAtom.Interop.harfbuzz;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>Gets the paintings of color glyphs from HarfBuzz: layers and graphs of the table <c>COLR</c>, and bitmaps.</summary>
/// <remarks>
/// HarfBuzz gives everything in the units of the scale of the font, with y pointing up. What a damaged font makes of it, such as a gradient
/// without a length, is left out here, so that a painter only gets what it can draw. The graph of a font can contain itself. HarfBuzz ends
/// that, version 15 after 16,384 steps, but each step can have several calls, a large outline and many colors. So there are limits for these here.
/// </remarks>
internal static unsafe class PaintingReader
{
    /// <summary>Most color lines have fewer stops than this.</summary>
    private const int StopsOnStack = 16;

    // The largest glyphs of the color font of Noto need 16,603 calls, a depth of 10, 80,582 points and 203 stops. The font of macOS, which has
    // four axes, needs 128 numbers for a value.

    /// <summary>How many calls a painting can have, with the transform into the space of the font and a clip around the glyph.</summary>
    public const int MaximumCalls = 32_768;

    /// <summary>How many transforms, clips and groups can be open at the same time, with the same two.</summary>
    public const int MaximumDepth = 64;

    /// <summary>How many points the outlines of a painting can have together.</summary>
    public const int MaximumPoints = 262_144;

    /// <summary>How many color stops the gradients of a painting can have together.</summary>
    public const int MaximumStops = 8_192;

    /// <summary>
    /// How many numbers HarfBuzz can read to find how far one value of a graph is from its default: for each region of the space of the axes,
    /// the range on each axis.
    /// </summary>
    public const int MaximumRegionValues = 1_024;

    /// <summary>
    /// How long HarfBuzz can take for the outlines of a painting. The number of points does not show the work behind them: a glyph of a few
    /// kilobytes with a thousand parts and variations takes 25 ms, and can end without a point.
    /// </summary>
    private static readonly TimeSpan s_maximumOutlineTime = TimeSpan.FromMilliseconds(100);

    /// <summary>Outlines that take less than this cannot reach the limit together, because each one has at least two calls, a push and a pop.</summary>
    private static readonly TimeSpan s_shortOutlineTime = s_maximumOutlineTime / (MaximumCalls / 2);

    // One for the process, which nothing frees.
    private static readonly hb_paint_funcs_t s_functions = CreateFunctions();

    /// <summary>Tests whether a font has a painting for a glyph. It can still be damaged.</summary>
    public static bool HasPainting(hb_font_t font, uint glyph)
    {
        var face = hb_font_get_face(font);
        if (hb_ot_color_glyph_has_paint(face, glyph) || hb_ot_color_glyph_get_layers(face, glyph, 0, null, null) > 0)
        {
            return true;
        }

        var bitmap = hb_ot_color_glyph_reference_png(font, glyph);
        var hasBitmap = hb_blob_get_length(bitmap) > 0;
        hb_blob_destroy(bitmap);
        return hasBitmap;
    }

    /// <summary>
    /// Tests whether the values of the graphs can follow the axes of a variable font in a reasonable time. HarfBuzz reads all regions again for
    /// each value, and nothing can stop it on the way.
    /// </summary>
    public static bool CanVary(hb_face_t face)
    {
        var table = hb_face_reference_table(face, HB_TAG('C', 'O', 'L', 'R'));
        var length = 0u;
        var data = hb_blob_get_data(table, &length);
        var values = CountRegionValues(new ReadOnlySpan<byte>(data, (int)Math.Min(length, int.MaxValue)));
        hb_blob_destroy(table);
        return values <= MaximumRegionValues;
    }

    /// <summary>Finds the most numbers that HarfBuzz reads for one value. It does not use what is outside of the table.</summary>
    private static long CountRegionValues(ReadOnlySpan<byte> table)
    {
        const int StoreOffset = 30; // In the header of version 1
        var store = table.Length >= StoreOffset + 4 && Read16(table, 0) > 0 ? From(table, StoreOffset) : default;
        var regions = From(store, 2);
        var (axisCount, most) = (Read16(regions, 0), 0);
        for (var i = 0; i < Read16(store, 6); i++)
        {
            most = Math.Max(most, Read16(From(store, 8 + 4 * i), 4));
        }
        return (long)axisCount * most;

        static int Read16(ReadOnlySpan<byte> data, int place) => data.Length >= place + 2 ? BinaryPrimitives.ReadUInt16BigEndian(data[place..]) : 0;

        // What an offset at a place refers to.
        static ReadOnlySpan<byte> From(ReadOnlySpan<byte> data, int place)
        {
            var offset = data.Length >= place + 4 ? BinaryPrimitives.ReadUInt32BigEndian(data[place..]) : 0;
            return offset > 0 && offset < data.Length ? data[(int)offset..] : default;
        }
    }

    /// <summary>Draws a glyph that has a painting.</summary>
    /// <param name="font">The font.</param>
    /// <param name="glyph">The glyph.</param>
    /// <param name="scale">What to multiply the units of the font with.</param>
    /// <param name="palette">The number of the palette. The first one is used for a number that the font does not have.</param>
    /// <param name="paletteColors">All colors of the palette, or <see langword="null"/> to take those of the font.</param>
    /// <param name="painter">What draws it.</param>
    /// <param name="clock">
    /// What measures the time for the outlines, or <see langword="null"/> if it does not count, because the painting was read before and was not over a
    /// limit.
    /// </param>
    /// <returns><see langword="false"/> if the painting is over a limit. The painter gets the pops of its pushes then, and not the rest.</returns>
    public static bool TryRead(hb_font_t font, uint glyph, double scale, int palette, Color[]? paletteColors, IGlyphPainter painter, TimeProvider? clock)
    {
        var sink = new Sink(painter, scale, clock) { PaletteColors = paletteColors, IsSlantNext = hb_font_get_synthetic_slant(font) != 0 };

        // With an opaque color of the text, the alpha that comes back is the one of the painting.
        hb_font_paint_glyph(font, glyph, s_functions, Unsafe.AsPointer(ref sink), (uint)palette, HB_COLOR(0, 0, 0, 255));
        if (sink.Error is { } error)
        {
            ExceptionDispatchInfo.Throw(error);
        }
        if (sink.HasSpace)
        {
            painter.PopTransform();
        }
        return !sink.IsTooLarge;
    }

    private static hb_paint_funcs_t CreateFunctions()
    {
        var functions = hb_paint_funcs_create();
        hb_paint_funcs_set_push_transform_func(functions, new(&PushTransform), null, default);
        hb_paint_funcs_set_pop_transform_func(functions, new(&PopTransform), null, default);
        hb_paint_funcs_set_push_clip_glyph_func(functions, new(&PushClipGlyph), null, default);
        hb_paint_funcs_set_push_clip_rectangle_func(functions, new(&PushClipRectangle), null, default);
        hb_paint_funcs_set_pop_clip_func(functions, new(&PopClip), null, default);
        hb_paint_funcs_set_push_group_func(functions, new(&PushGroup), null, default);
        hb_paint_funcs_set_pop_group_func(functions, new(&PopGroup), null, default);
        hb_paint_funcs_set_color_func(functions, new(&Fill), null, default);
        hb_paint_funcs_set_linear_gradient_func(functions, new(&FillLinear), null, default);
        hb_paint_funcs_set_radial_gradient_func(functions, new(&FillRadial), null, default);
        hb_paint_funcs_set_sweep_gradient_func(functions, new(&FillSweep), null, default);
        hb_paint_funcs_set_image_func(functions, new(&DrawImage), null, default);
        hb_paint_funcs_set_custom_palette_color_func(functions, new(&GetPaletteColor), null, default);
        hb_paint_funcs_make_immutable(functions);
        return functions;
    }

    /// <summary>What the functions below work on. It is on the stack of the caller, so its address stays the same.</summary>
    private struct Sink
    {
        public readonly IGlyphPainter Painter;
        public readonly double Scale;

        /// <summary>What measures the time for the outlines, or <see langword="null"/> if it does not count.</summary>
        private readonly TimeProvider? _clock;

        /// <summary>All colors of the palette, or <see langword="null"/> to take those of the font.</summary>
        public Color[]? PaletteColors { get; init; }

        /// <summary>What the painter has thrown. An exception must not go through the native code.</summary>
        public Exception? Error;

        /// <summary>Whether the painter is in the space of HarfBuzz. A bitmap does not need it.</summary>
        public bool HasSpace;

        /// <summary>Whether the next transform is the one with which HarfBuzz slants the whole painting. It is the first one, if the font is slanted.</summary>
        public bool IsSlantNext;

        /// <summary>Whether a limit was reached.</summary>
        public bool IsTooLarge;

        private int _calls;
        private int _points;
        private int _stops;
        private TimeSpan _outlineTime;

        /// <summary>Where the outlines are read, one after the other.</summary>
        private PathBuilder? _outline;

        /// <summary>How many transforms, clips and groups are open.</summary>
        private int _depth;

        /// <summary>How deep the first push is that the painter did not get, or 0. It gets nothing of what is inside, and not its pop.</summary>
        private int _skippedDepth;

        /// <summary>For each open transform, what goes from its space to that of the glyph.</summary>
        private UnsafeList<Matrix3x2F64>.N64 _transforms;

        public Sink(IGlyphPainter painter, double scale, TimeProvider? clock)
        {
            Painter = painter;
            Scale = scale;
            _clock = clock;

            // The transform into the space of HarfBuzz, and the clip that some paintings need around them.
            _depth = 2;
            _calls = 2 * _depth;
            _transforms = new();
            _transforms.Add(Matrix3x2F64.CreateScale(scale, -scale));
        }

        /// <summary>Counts a push, and its pop too, so that the painter always gets both.</summary>
        /// <returns>Whether the painter gets it.</returns>
        public bool Push()
        {
            _depth++;
            if (_skippedDepth == 0 && (_depth > MaximumDepth || !Call(2)))
            {
                IsTooLarge = true;
                _skippedDepth = _depth;
            }
            return _skippedDepth == 0 && Error is null;
        }

        /// <summary>Goes back to what was there before a push.</summary>
        /// <inheritdoc cref="Push"/>
        public bool Pop()
        {
            var isPushed = _skippedDepth == 0;
            if (_skippedDepth == _depth)
            {
                _skippedDepth = 0;
            }
            _depth--;
            return isPushed && Error is null;
        }

        /// <summary>Counts something that is drawn.</summary>
        /// <inheritdoc cref="Push"/>
        public bool Draw() => _skippedDepth == 0 && Call(1) && Error is null;

        /// <summary>Reads the outline of a clip after its push, and counts its points and its time.</summary>
        /// <param name="font">The font.</param>
        /// <param name="glyph">The glyph.</param>
        /// <param name="path">The outline.</param>
        /// <inheritdoc cref="Push"/>
        public bool ReadOutline(hb_font_t font, uint glyph, out GeometryPath path)
        {
            var outline = _outline ??= new PathBuilder();
            var time = Read(_clock);
            if (time > s_shortOutlineTime)
            {
                // The time can have a wait for the file of the font in it, or a pause of the process. Only the work is there again.
                var again = Read(_clock);
                time = again < time ? again : time;
            }
            path = outline.Build();
            _outlineTime += time;
            _points += path.Points.Length;
            if (_points > MaximumPoints || _outlineTime > s_maximumOutlineTime)
            {
                IsTooLarge = true;
                _skippedDepth = _depth;
            }
            return !IsTooLarge;

            TimeSpan Read(TimeProvider? clock)
            {
                var start = clock?.GetTimestamp() ?? 0;
                OutlineReader.Read(font, glyph, 1, 1, outline.Clear());
                return clock?.GetElapsedTime(start) ?? default;
            }
        }

        /// <summary>Counts the stops of a gradient, before they are read.</summary>
        /// <inheritdoc cref="Push"/>
        public bool AddStops(int count)
        {
            _stops += count;
            IsTooLarge |= _stops > MaximumStops;
            return !IsTooLarge;
        }

        /// <summary>Goes into the space of HarfBuzz before the first step.</summary>
        public void Start()
        {
            if (!HasSpace)
            {
                HasSpace = true;
                Painter.PushTransform(_transforms[0]);
            }
        }

        /// <summary>Gives the painter a transform after its push. Without an inverse, everything inside of it has no area and is left out.</summary>
        public void PushTransform(in Matrix3x2F64 transform)
        {
            // Each one can have an inverse and all of them together none.
            var toGlyph = transform * _transforms.Peek();
            if (!transform.TryInvert(out _) || !toGlyph.TryInvert(out _))
            {
                _skippedDepth = _depth;
                return;
            }
            _transforms.Add(toGlyph);
            Painter.PushTransform(transform);
        }

        /// <summary>Gives the painter the slant of the whole painting. It stays in the space of the glyph, because a bitmap is not in the one of HarfBuzz.</summary>
        public void PushSlant(double slant)
        {
            IsSlantNext = false;
            _transforms.Add(new Matrix3x2F64(1, 0, slant, 1, 0, 0) * _transforms.Peek());
            Painter.PushTransform(new Matrix3x2F64(1, 0, -slant, 1, 0, 0));
        }

        public void PopTransform()
        {
            _transforms.Pop();
            Painter.PopTransform();
        }

        /// <summary>Gets a color that HarfBuzz has given. It can be the place in <see cref="PaletteColors"/>: see <see cref="GetPaletteColor"/>.</summary>
        public readonly GlyphColor GetColor(bool isTextColor, hb_color_t color)
        {
            var alpha = hb_color_get_alpha(color);
            if (isTextColor)
            {
                return GlyphColor.FromText(alpha / 255f);
            }
            if (PaletteColors is { } colors)
            {
                var place = hb_color_get_red(color) | hb_color_get_green(color) << 8;
                return new GlyphColor(place < colors.Length ? colors[place].WithAlpha(colors[place].A * (alpha / 255f)) : default);
            }
            return new GlyphColor(Color.FromSrgb(hb_color_get_red(color), hb_color_get_green(color), hb_color_get_blue(color), alpha));
        }

        private bool Call(int count)
        {
            _calls += count;
            IsTooLarge |= _calls > MaximumCalls;
            return !IsTooLarge;
        }
    }

    /// <summary>Reads the colors of a gradient in the order of their offsets.</summary>
    /// <param name="sink">What counts the stops.</param>
    /// <param name="line">What HarfBuzz gives.</param>
    /// <param name="start">Which offset becomes 0.</param>
    /// <param name="buffer">Memory for the stops, if it is enough.</param>
    /// <param name="colors">The colors.</param>
    /// <returns><see langword="false"/> if nothing can be drawn with them.</returns>
    private static bool TryGetColors(ref Sink sink, hb_color_line_t* line, double start, Span<GlyphColorStop> buffer, out GlyphColorLine colors)
    {
        colors = default;
        var count = (int)hb_color_line_get_color_stops(line, 0, null, null);
        if (count <= 0 || !sink.AddStops(count))
        {
            return false;
        }

        var stops = count <= buffer.Length ? buffer[..count] : new GlyphColorStop[count];
        var isInOrder = true;
        for (var i = 0; i < count; i++)
        {
            hb_color_stop_t stop;
            var length = 1u;
            hb_color_line_get_color_stops(line, (uint)i, &length, &stop);
            if (length != 1 || !float.IsFinite(stop.offset))
            {
                return false;
            }
            stops[i] = new GlyphColorStop(stop.offset - start, sink.GetColor(stop.is_foreground, stop.color));
            isInOrder &= i == 0 || stops[i - 1].Offset <= stops[i].Offset;
        }
        if (!isInOrder)
        {
            // The axes of a variable font can change the order. Two with the same offset keep theirs, which Span.Sort does not promise.
            stops = stops.ToArray().OrderBy(static stop => stop.Offset).ToArray();
        }

        var spread = hb_color_line_get_extend(line) switch
        {
            hb_paint_extend_t.HB_PAINT_EXTEND_REPEAT => GradientSpread.Repeat,
            hb_paint_extend_t.HB_PAINT_EXTEND_REFLECT => GradientSpread.Reflect,
            _ => GradientSpread.Pad,
        };
        if (spread != GradientSpread.Pad && stops[0].Offset == stops[^1].Offset)
        {
            return false; // Nothing to repeat.
        }
        colors = new GlyphColorLine(stops, spread);
        return true;
    }

    private static BlendMode GetMode(hb_paint_composite_mode_t mode) => mode switch
    {
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_CLEAR => BlendMode.Clear,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_SRC => BlendMode.Source,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_DEST => BlendMode.Destination,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_SRC_OVER => BlendMode.SourceOver,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_DEST_OVER => BlendMode.DestinationOver,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_SRC_IN => BlendMode.SourceIn,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_DEST_IN => BlendMode.DestinationIn,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_SRC_OUT => BlendMode.SourceOut,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_DEST_OUT => BlendMode.DestinationOut,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_SRC_ATOP => BlendMode.SourceAtop,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_DEST_ATOP => BlendMode.DestinationAtop,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_XOR => BlendMode.Xor,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_PLUS => BlendMode.Plus,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_SCREEN => BlendMode.Screen,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_OVERLAY => BlendMode.Overlay,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_DARKEN => BlendMode.Darken,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_LIGHTEN => BlendMode.Lighten,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_COLOR_DODGE => BlendMode.ColorDodge,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_COLOR_BURN => BlendMode.ColorBurn,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_HARD_LIGHT => BlendMode.HardLight,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_SOFT_LIGHT => BlendMode.SoftLight,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_DIFFERENCE => BlendMode.Difference,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_EXCLUSION => BlendMode.Exclusion,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_MULTIPLY => BlendMode.Multiply,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_HSL_HUE => BlendMode.Hue,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_HSL_SATURATION => BlendMode.Saturation,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_HSL_COLOR => BlendMode.Color,
        hb_paint_composite_mode_t.HB_PAINT_COMPOSITE_MODE_HSL_LUMINOSITY => BlendMode.Luminosity,
        _ => BlendMode.Clear, // The specification of COLR wants this for a number that it does not have.
    };

    // HarfBuzz has colors of 8 bits in sRGB. So it gets the place in the palette in the place of red and green, and only multiplies the alpha.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static hb_bool_t GetPaletteColor(hb_paint_funcs_t functions, void* data, uint place, hb_color_t* color, void* user)
    {
        if (Unsafe.AsRef<Sink>(data).PaletteColors is null)
        {
            return false;
        }
        *color = HB_COLOR(0, (byte)(place >> 8), (byte)place, 255);
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void PushTransform(hb_paint_funcs_t functions, void* data, float xx, float yx, float xy, float yy, float dx, float dy, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Push())
        {
            return;
        }
        try
        {
            if (sink.IsSlantNext)
            {
                sink.PushSlant(xy);
                return;
            }
            sink.Start();
            sink.PushTransform(new Matrix3x2F64(xx, yx, xy, yy, dx, dy));
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void PopTransform(hb_paint_funcs_t functions, void* data, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Pop())
        {
            return;
        }
        try
        {
            sink.PopTransform();
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void PushClipGlyph(hb_paint_funcs_t functions, void* data, uint glyph, hb_font_t font, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Push())
        {
            return;
        }
        try
        {
            sink.Start();
            if (sink.ReadOutline(font, glyph, out var path))
            {
                sink.Painter.PushClip(path.IsFinite ? path : GeometryPath.Empty);
            }
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void PushClipRectangle(hb_paint_funcs_t functions, void* data, float left, float bottom, float right, float top, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Push())
        {
            return;
        }
        try
        {
            sink.Start();
            var rect = new RectF64(left, bottom, right, top); // Its smaller y comes first, which is the lower side here.
            sink.Painter.PushClip(rect.IsFinite && !rect.IsEmpty ? rect : default);
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void PopClip(hb_paint_funcs_t functions, void* data, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Pop())
        {
            return;
        }
        try
        {
            sink.Painter.PopClip();
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void PushGroup(hb_paint_funcs_t functions, void* data, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Push())
        {
            return;
        }
        try
        {
            sink.Start();
            sink.Painter.PushGroup();
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void PopGroup(hb_paint_funcs_t functions, void* data, hb_paint_composite_mode_t mode, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Pop())
        {
            return;
        }
        try
        {
            sink.Painter.PopGroup(GetMode(mode));
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Fill(hb_paint_funcs_t functions, void* data, hb_bool_t isTextColor, hb_color_t color, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Draw())
        {
            return;
        }
        try
        {
            sink.Start();
            sink.Painter.Fill(sink.GetColor(isTextColor, color));
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void FillLinear(
        hb_paint_funcs_t functions, void* data, hb_color_line_t* line, float x0, float y0, float x1, float y1, float x2, float y2, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Draw())
        {
            return;
        }
        try
        {
            // The colors are the same in the direction from the first to the third point, so only the way across it counts.
            var start = new PointF64(x0, y0);
            var way = new PointF64(x1, y1) - start;
            var across = new SizeF64(y0 - (double)y2, x2 - (double)x0);
            var length = SizeF64.Dot(way, across) / across.LengthSquared;
            var end = start + across * length;
            if (length != 0 && end.IsFinite && end != start && TryGetColors(ref sink, line, 0, stackalloc GlyphColorStop[StopsOnStack], out var colors))
            {
                sink.Start();
                sink.Painter.FillLinear(start, end, colors);
            }
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void FillRadial(
        hb_paint_funcs_t functions, void* data, hb_color_line_t* line, float x0, float y0, float radius0, float x1, float y1, float radius1, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Draw())
        {
            return;
        }
        try
        {
            var (center0, center1) = (new PointF64(x0, y0), new PointF64(x1, y1));
            if (!center0.IsFinite || !center1.IsFinite || !float.IsFinite(radius0) || !float.IsFinite(radius1)
                || radius0 == radius1 && (radius0 <= 0 || center0 == center1))
            {
                return;
            }

            // The axes of a variable font can make a radius negative. Two other circles of the same cone show the same: the smaller one gets the
            // radius 0, and the offsets move with them.
            var smallest = Math.Min(0.0, Math.Min(radius0, radius1));
            var offset = smallest < 0 ? smallest / (radius0 - (double)radius1) : 0;
            var way = (center1 - center0) * offset;
            if (TryGetColors(ref sink, line, offset, stackalloc GlyphColorStop[StopsOnStack], out var colors))
            {
                sink.Start();
                sink.Painter.FillRadial(center0 + way, radius0 - smallest, center1 + way, radius1 - smallest, colors);
            }
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void FillSweep(hb_paint_funcs_t functions, void* data, hb_color_line_t* line, float x, float y, float startAngle, float endAngle, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Draw())
        {
            return;
        }
        try
        {
            var center = new PointF64(x, y);
            if (!center.IsFinite || !float.IsFinite(startAngle) || !float.IsFinite(endAngle)
                || !TryGetColors(ref sink, line, 0, stackalloc GlyphColorStop[StopsOnStack], out var colors))
            {
                return;
            }
            if (startAngle != endAngle)
            {
                sink.Start();
                sink.Painter.FillSweep(center, startAngle, endAngle, colors);
            }
            else if (colors.Spread == GradientSpread.Pad)
            {
                // The first color ends at the angle and the last one starts there. A painter wants a second angle, which can be any.
                sink.Start();
                sink.Painter.FillSweep(center, startAngle, startAngle + 1.0, new GlyphColorLine([new(0, colors.Stops[0].Color), new(0, colors.Stops[^1].Color)], GradientSpread.Pad));
            }
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static hb_bool_t DrawImage(
        hb_paint_funcs_t functions, void* data, hb_blob_t image, uint width, uint height, hb_tag_t format, float slant, hb_glyph_extents_t* extents, void* user)
    {
        // A bitmap is a painting of its own and not a part of a graph.
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (!sink.Draw() || sink.HasSpace || extents is null)
        {
            return false;
        }
        try
        {
            var length = 0u;
            var bytes = hb_blob_get_data(image, &length);
            var file = new ReadOnlySpan<byte>(bytes, (int)Math.Min(length, int.MaxValue));
            var (left, top) = (extents->x_bearing * sink.Scale, -extents->y_bearing * sink.Scale);
            var bounds = new RectF64(left, top, left + extents->width * sink.Scale, top - extents->height * sink.Scale);
            if (file.IsEmpty || bounds.IsEmpty)
            {
                return false;
            }

            if (format.Value == HB_PAINT_IMAGE_FORMAT_PNG)
            {
                sink.Painter.DrawBitmap(GlyphBitmap.FromFile(file, bounds));
                return true;
            }
            if (format.Value == HB_PAINT_IMAGE_FORMAT_BGRA && width - 1 < 1 << 14 && height - 1 < 1 << 14 && file.Length == width * height * 4)
            {
                sink.Painter.DrawBitmap(GlyphBitmap.FromBgra8PremultipliedEncoded(file, new Size32((int)width, (int)height), bounds));
                return true;
            }
        }
        catch (Exception e)
        {
            sink.Error = e;
        }
        return false;
    }
}
