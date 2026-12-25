// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using static XenoAtom.Interop.harfbuzz;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>Gets the outlines of glyphs from HarfBuzz.</summary>
internal static unsafe class OutlineReader
{
    // One for the process, which nothing frees.
    private static readonly hb_draw_funcs_t s_functions = CreateFunctions();

    /// <summary>Finds a rectangle around the control points of an outline, in the units of the scale of the font, with y pointing up.</summary>
    /// <returns><see langword="false"/> if there is no outline, or one that a damaged font gave numbers without an end.</returns>
    public static bool TryMeasure(hb_font_t font, uint glyph, out RectF32 bounds)
    {
        var sink = new Sink
        {
            Left = float.PositiveInfinity, Top = float.PositiveInfinity, Right = float.NegativeInfinity, Bottom = float.NegativeInfinity, IsFinite = true,
        };
        hb_font_draw_glyph(font, glyph, s_functions, Unsafe.AsPointer(ref sink));
        var hasOutline = sink.HasPoints && sink.IsFinite;
        bounds = hasOutline ? new RectF32(sink.Left, sink.Top, sink.Right, sink.Bottom) : default;
        return hasOutline;
    }

    /// <summary>Adds an outline to a path.</summary>
    /// <param name="font">The font.</param>
    /// <param name="glyph">The glyph.</param>
    /// <param name="scaleX">What to multiply x with.</param>
    /// <param name="scaleY">What to multiply y with, which points up in the font.</param>
    /// <param name="builder">The path.</param>
    public static void Read(hb_font_t font, uint glyph, double scaleX, double scaleY, PathBuilder builder)
    {
        var sink = new Sink { Builder = builder, ScaleX = scaleX, ScaleY = scaleY };
        hb_font_draw_glyph(font, glyph, s_functions, Unsafe.AsPointer(ref sink));
        if (sink.Error is { } error)
        {
            ExceptionDispatchInfo.Throw(error);
        }
    }

    private static hb_draw_funcs_t CreateFunctions()
    {
        var functions = hb_draw_funcs_create();
        hb_draw_funcs_set_move_to_func(functions, new(&MoveTo), null, default);
        hb_draw_funcs_set_line_to_func(functions, new(&LineTo), null, default);
        hb_draw_funcs_set_quadratic_to_func(functions, new(&QuadraticTo), null, default);
        hb_draw_funcs_set_cubic_to_func(functions, new(&CubicTo), null, default);
        hb_draw_funcs_set_close_path_func(functions, new(&ClosePath), null, default);
        hb_draw_funcs_make_immutable(functions);
        return functions;
    }

    /// <summary>What the functions below work on. It is on the stack of the caller, so its address stays the same.</summary>
    private struct Sink
    {
        /// <summary>The path, or <see langword="null"/> to find the bounds.</summary>
        public PathBuilder? Builder;
        public double ScaleX;
        public double ScaleY;

        /// <summary>What the path has thrown. An exception must not go through the native code.</summary>
        public Exception? Error;

        public float Left;
        public float Top;
        public float Right;
        public float Bottom;
        public bool HasPoints;
        public bool IsFinite;

        public readonly PointF64 ToPoint(float x, float y) => new(x * ScaleX, y * ScaleY);

        public void Include(float x, float y)
        {
            Left = Math.Min(Left, x);
            Top = Math.Min(Top, y);
            Right = Math.Max(Right, x);
            Bottom = Math.Max(Bottom, y);
            HasPoints = true;
            IsFinite &= float.IsFinite(x) && float.IsFinite(y);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void MoveTo(hb_draw_funcs_t functions, void* data, hb_draw_state_t* state, float x, float y, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (sink.Builder is null)
        {
            sink.Include(x, y);
        }
        else if (sink.Error is null)
        {
            try
            {
                sink.Builder.MoveTo(sink.ToPoint(x, y));
            }
            catch (Exception e)
            {
                sink.Error = e;
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void LineTo(hb_draw_funcs_t functions, void* data, hb_draw_state_t* state, float x, float y, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (sink.Builder is null)
        {
            sink.Include(x, y);
        }
        else if (sink.Error is null)
        {
            try
            {
                sink.Builder.LineTo(sink.ToPoint(x, y));
            }
            catch (Exception e)
            {
                sink.Error = e;
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void QuadraticTo(hb_draw_funcs_t functions, void* data, hb_draw_state_t* state, float controlX, float controlY, float x, float y, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (sink.Builder is null)
        {
            sink.Include(controlX, controlY);
            sink.Include(x, y);
        }
        else if (sink.Error is null)
        {
            try
            {
                sink.Builder.QuadraticTo(sink.ToPoint(controlX, controlY), sink.ToPoint(x, y));
            }
            catch (Exception e)
            {
                sink.Error = e;
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void CubicTo(
        hb_draw_funcs_t functions, void* data, hb_draw_state_t* state, float control1X, float control1Y, float control2X, float control2Y, float x, float y, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (sink.Builder is null)
        {
            sink.Include(control1X, control1Y);
            sink.Include(control2X, control2Y);
            sink.Include(x, y);
        }
        else if (sink.Error is null)
        {
            try
            {
                sink.Builder.CubicTo(sink.ToPoint(control1X, control1Y), sink.ToPoint(control2X, control2Y), sink.ToPoint(x, y));
            }
            catch (Exception e)
            {
                sink.Error = e;
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void ClosePath(hb_draw_funcs_t functions, void* data, hb_draw_state_t* state, void* user)
    {
        ref var sink = ref Unsafe.AsRef<Sink>(data);
        if (sink.Error is null)
        {
            try
            {
                sink.Builder?.Close();
            }
            catch (Exception e)
            {
                sink.Error = e;
            }
        }
    }
}
