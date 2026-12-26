// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The push constants of a draw call.</summary>
/// <param name="pixelToClipX">2 divided by the width of the target.</param>
/// <param name="pixelToClipY">2 divided by the height of the target.</param>
/// <param name="depthScale">The distance between the depths of two draws, or 0 if nothing is hidden by its depth.</param>
/// <param name="lastInstance">
/// The sum of the first and the last instance of the draw call, because opaque ones are drawn from the last to the first one.
/// </param>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuConstants(float pixelToClipX, float pixelToClipY, float depthScale, int lastInstance)
{
    public readonly float PixelToClipX = pixelToClipX;
    public readonly float PixelToClipY = pixelToClipY;
    public readonly float DepthScale = depthScale;
    public readonly int LastInstance = lastInstance;
}

/// <summary>The push constants of a draw call for one large area.</summary>
/// <param name="constants">The ones of each draw call.</param>
/// <param name="color">The <see cref="GpuDraw.Color"/> of the area. All its pixels have the same one, so the GPU reads their paint only once.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuAreaConstants(GpuConstants constants, Vector4 color)
{
    public readonly GpuConstants Constants = constants;
    public readonly Vector4 Color = color;

    // No shader reads this. It is there for a fault of the driver Lavapipe on x64, in Mesa 26.2.4. Its fast way for rectangles on targets with 8 bits makes a
    // byte of every constant of a shader, also of the offset of a push constant, which is then 0 (emit_load_const and emit_load_ubo in lp_bld_nir_aos.c). So
    // an area of one color had the constants of the vertex shader as its color. The driver does not take this way if a push constant is above 1
    // (lp_fs_linear_run in lp_linear.c). Remove it when all versions of Mesa that we support have a correction: AreasOfOneColor_HaveThisColor tests it.
    public readonly float NotForTheFastWayOfLavapipe = 2;
}

/// <summary>The push constants of the shaders that mix colors, after <see cref="GpuConstants"/>.</summary>
/// <param name="mode">A <see cref="BlendMode"/>.</param>
/// <param name="isFirst">1 if nothing is below yet, else 0.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuBlendConstants(int mode, int isFirst)
{
    public readonly int Mode = mode;
    public readonly int IsFirst = isFirst;
}

/// <summary>The constants of the shader that brings a finished picture into its target.</summary>
/// <param name="background">What replaces the pixels of the target, multiplied by its alpha, as the numbers of the picture.</param>
/// <param name="conversion">What happens to the numbers.</param>
/// <param name="hasBackground">1 if there is a background, else 0.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuConvertConstants(Vector4 background, ColorConversion conversion, int hasBackground)
{
    public readonly Vector4 Background = background;
    public readonly ColorConversion Conversion = conversion;
    public readonly int HasBackground = hasBackground;
}

/// <summary>What an instance draws. The shaders have the same numbers.</summary>
internal enum GpuInstanceKind : uint
{
    /// <summary>A rectangle of whole pixels that is completely inside of its shape.</summary>
    Solid = 0,

    /// <summary>A tile with its edges.</summary>
    Edges = 1,

    /// <summary>A tile with the coverage of its pixels.</summary>
    Coverage = 2,

    /// <summary>A tile whose coverage is in the atlas.</summary>
    Atlas = 3,

    /// <summary>A formula, in a rectangle of whole pixels.</summary>
    Shape = 4,

    /// <summary>A formula whose sides are not horizontal and vertical.</summary>
    TurnedShape = 5,

    /// <summary>A small glyph: a rectangle of whole pixels whose coverage is in the atlas.</summary>
    Glyph = 6,
}

/// <summary>A tile whose coverage the GPU computes and keeps in the atlas.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuAtlasTile
{
    private const uint FlagCoverage = 1 << 16;

    /// <summary>The <see cref="GpuInstance.Data"/> of the tile.</summary>
    public readonly uint Data;

    /// <summary>Its first edge.</summary>
    public readonly uint First;

    /// <summary>Its place in the atlas: x, and y in the upper 16 bits.</summary>
    public readonly uint Place;

    /// <summary>How many of its columns (8 bits) and rows (8) are written, and whether it has the coverage of its pixels in place of edges.</summary>
    public readonly uint Size;

    /// <summary>Creates a tile.</summary>
    /// <param name="tile">An instance with edges or with coverage.</param>
    /// <param name="firstEdge">What is added to its first edge.</param>
    /// <param name="place">Where it goes.</param>
    /// <param name="width">The number of columns.</param>
    /// <param name="height">The number of rows.</param>
    public GpuAtlasTile(in GpuInstance tile, int firstEdge, Point32 place, int width = TileBuilder.TileSize, int height = TileBuilder.TileSize)
    {
        Data = tile.Data;
        First = (uint)firstEdge + tile.First;
        Place = (uint)place.X | ((uint)place.Y << 16);
        Size = (uint)width | ((uint)height << 8) | (tile.Draw >> 24 == (uint)GpuInstanceKind.Coverage ? FlagCoverage : 0);
    }
}

/// <summary>A quad: a rectangle, a tile or a shape.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuInstance
{
    private const uint FlagEvenOdd = 2;
    private const uint FlagBox = 4;

    // The coverage of a single edge is as fast as a texture.
    private const int MinAtlasEdges = 2;

    /// <summary>The largest number of draws in a frame.</summary>
    public const int MaxDraws = 1 << 24;

    /// <summary>The upper left corner in pixels from the origin of the draw: x, and y in the upper 16 bits.</summary>
    public readonly uint Place;

    /// <summary>
    /// The size of a rectangle. For a tile, its winding number, or its <see cref="TileBox"/> if that is 0 (16 bits), the number of edges (8) and the
    /// flags (8). For a tile in the atlas, its box and its slot (16 bits each).
    /// </summary>
    public readonly uint Data;

    /// <summary>The first edge, the shape, or the place of an image in the atlas: x, and y in the upper 16 bits.</summary>
    public readonly uint First;

    /// <summary>The draw (24 bits) and the kind (8).</summary>
    public readonly uint Draw;

    /// <summary>Gets the draw without the kind.</summary>
    public int DrawIndex => (int)(Draw & (MaxDraws - 1));

    /// <summary>Gets a rectangle around its pixels, from the origin of the draw.</summary>
    public Rect32 Bounds
    {
        get
        {
            var hasSize = (GpuInstanceKind)(Draw >> 24) is GpuInstanceKind.Solid or GpuInstanceKind.Shape or GpuInstanceKind.TurnedShape or GpuInstanceKind.Glyph;
            var size = hasSize ? Data : TileBuilder.TileSize * 0x10001u;
            return Rect32.FromSize((int)(Place & 0xFFFF), (int)(Place >> 16), (int)(size & 0xFFFF), (int)(size >> 16));
        }
    }

    /// <summary>Gets the same without the pixels of a tile that nothing touches.</summary>
    public Rect32 PixelBounds
    {
        get
        {
            var kind = (GpuInstanceKind)(Draw >> 24);
            if (kind is GpuInstanceKind.Edges or GpuInstanceKind.Coverage && (Data >> 24 & FlagBox) != 0)
            {
                int x = (int)(Place & 0xFFFF), y = (int)(Place >> 16);
                return new(x + (int)(Data & 15), y + (int)(Data >> 4 & 15), x + (int)(Data >> 8 & 15) + 1, y + (int)(Data >> 12 & 15) + 1);
            }
            return Bounds;
        }
    }

    private GpuInstance(uint place, uint data, uint first, uint draw)
    {
        Place = place;
        Data = data;
        First = first;
        Draw = draw;
    }

    /// <summary>Copies instances of a cache into a frame.</summary>
    /// <param name="source">The instances.</param>
    /// <param name="destination">Where they go. It has a place for each of them.</param>
    /// <param name="firstEdge">What is added to their first edges.</param>
    /// <param name="draw">Their draw.</param>
    public static void PlaceAll(ReadOnlySpan<GpuInstance> source, Span<GpuInstance> destination, int firstEdge, int draw)
    {
        var from = MemoryMarshal.Cast<GpuInstance, Vector128<uint>>(source);
        var to = MemoryMarshal.Cast<GpuInstance, Vector128<uint>>(destination)[..from.Length];
        var added = Vector128.Create(0, 0, (uint)firstEdge, (uint)draw);
        for (var i = 0; i < from.Length; i++)
        {
            to[i] = from[i] + added;
        }
    }

    /// <summary>Copies the tiles of a cache that touch some pixels into a frame.</summary>
    /// <returns>The number of tiles.</returns>
    /// <param name="source">The tiles.</param>
    /// <param name="destination">Where they go. It has a place for each of them.</param>
    /// <param name="firstEdge">What is added to their first edges.</param>
    /// <param name="draw">Their draw.</param>
    /// <param name="visible">The pixels, counted from the origin of the draw.</param>
    public static int PlaceVisible(ReadOnlySpan<GpuInstance> source, Span<GpuInstance> destination, int firstEdge, int draw, Rect32 visible)
    {
        destination = destination[..source.Length];
        var added = Vector128.Create(0, 0, (uint)firstEdge, (uint)draw);
        var count = 0;
        foreach (ref readonly var instance in source)
        {
            int x = (int)(instance.Place & 0xFFFF), y = (int)(instance.Place >> 16);
            if (x < visible.Right && y < visible.Bottom && x + TileBuilder.TileSize > visible.Left && y + TileBuilder.TileSize > visible.Top)
            {
                Unsafe.As<GpuInstance, Vector128<uint>>(ref destination[count++]) = Unsafe.As<GpuInstance, Vector128<uint>>(ref Unsafe.AsRef(in instance)) + added;
            }
        }
        return count;
    }

    /// <summary>Copies one instance of a cache into a frame, as <see cref="PlaceAll"/>.</summary>
    public GpuInstance WithPlace(int firstEdge, int draw) => new(Place, Data, First + (uint)firstEdge, Draw + (uint)draw);

    public static GpuInstance CreateSolid(int x, int y, int width, int height, int draw)
        => new((uint)x | ((uint)y << 16), (uint)width | ((uint)height << 16), 0, (uint)draw);

    public static GpuInstance CreateShape(int x, int y, int width, int height, int shape, bool isTurned, int draw)
        => new((uint)x | ((uint)y << 16), (uint)width | ((uint)height << 16), (uint)shape, (uint)draw | ((uint)(isTurned ? GpuInstanceKind.TurnedShape : GpuInstanceKind.Shape) << 24));

    /// <summary>Creates a small glyph whose coverage is in the atlas.</summary>
    /// <param name="x">Its place from the origin of the draw.</param>
    /// <param name="y"><inheritdoc cref="CreateGlyph" path="/param[@name='x']"/></param>
    /// <param name="size">Its width, and its height in the upper 16 bits.</param>
    /// <param name="place">Its place in the atlas: x, and y in the upper 16 bits.</param>
    /// <param name="draw">The draw.</param>
    public static GpuInstance CreateGlyph(int x, int y, uint size, uint place, int draw)
        => new((uint)x | ((uint)y << 16), size, place, (uint)draw | ((uint)GpuInstanceKind.Glyph << 24));

    /// <summary>Gets whether this is a tile that takes the GPU so long that its coverage is worth a place in the atlas.</summary>
    public bool IsWorthAtlas => Draw >> 24 == (uint)GpuInstanceKind.Edges && ((Data >> 24 & (uint)TileFlags.MayOverlap) != 0 || (Data >> 16 & 0xFF) >= MinAtlasEdges);

    /// <summary>Creates the same tile, but with its coverage in the atlas.</summary>
    public GpuInstance WithSlot(int slot)
    {
        var box = (Data >> 24 & FlagBox) != 0 ? Data & 0xFFFF : TileBox.All.Value;
        return new(Place, box | ((uint)slot << 16), 0, (uint)GpuInstanceKind.Atlas << 24);
    }

    // Without a profile, this is a call. Its result then goes over the memory in pieces, and x64 waits until it can read them as a whole.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GpuInstance CreateTile(in PathTile tile, FillRule fillRule, int firstEdge, int draw)
    {
        const int size = TileBuilder.TileSize;
        var hasCoverage = (tile.Flags & TileFlags.HasCoverage) != 0;
        var flags = (uint)(tile.Flags & TileFlags.MayOverlap) | (fillRule == FillRule.EvenOdd ? FlagEvenOdd : 0) | (tile.Winding == 0 ? FlagBox : 0);
        var kind = hasCoverage ? GpuInstanceKind.Coverage : GpuInstanceKind.Edges;
        return new(
            (uint)tile.Column * size | ((uint)tile.Row * size << 16),
            (tile.Winding == 0 ? tile.Box.Value : (ushort)tile.Winding) | ((uint)tile.EdgeCount << 16) | (flags << 24),
            (uint)(firstEdge + tile.FirstEdge),
            (uint)draw | ((uint)kind << 24));
    }
}

/// <summary>What all instances of a shape have in common.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuDraw(Vector4 color, Point32 origin, int clip, uint weight = 0)
{
    /// <summary>In <see cref="Weight"/>: the glyphs have three images side by side, for red, green and blue.</summary>
    public const uint HasSubpixels = 1 << 8;

    /// <summary>
    /// The color, multiplied by its alpha. If the alpha is negative, it is the index of a <see cref="GpuPaint"/>, the place of the target in the
    /// page of a layer, and the opacity: (index, x, y, -opacity). The opacity is at least <see cref="Paint.MinAlpha"/>, so no GPU takes it as 0. A
    /// number of its own would make each pixel slower, also with a color.
    /// </summary>
    public readonly Vector4 Color = color;

    public readonly int X = origin.X;
    public readonly int Y = origin.Y;
    public readonly uint Clip = (uint)clip;

    /// <summary>
    /// For glyphs, how much their weight is corrected, from 0 to 255. With <see cref="HasSubpixels"/>, each color has a coverage of its own.
    /// </summary>
    public readonly uint Weight = weight;

    /// <summary>Creates the same draw at another place.</summary>
    public GpuDraw WithOrigin(Point32 origin) => new(Color, origin, (int)Clip, Weight);

    /// <summary>Creates the same draw with another clip.</summary>
    public GpuDraw WithClip(int clip) => new(Color, new(X, Y), clip, Weight);
}

/// <summary>A clip in pixels.</summary>
/// <param name="rect">Nothing outside is visible. It is rounded, so that it is the same at each place in the page of a layer.</param>
/// <param name="solid">Whole pixels in which the clip hides nothing.</param>
/// <param name="shape">The first <see cref="GpuShape"/> that hides something too, or <see cref="GpuShape.None"/>.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuClip(RectF64 rect, Rect32 solid, uint shape)
{
    private const double UnitsPerPixel = 1024;

    public readonly float Left = Round(rect.Left);
    public readonly float Top = Round(rect.Top);
    public readonly float Right = Round(rect.Right);
    public readonly float Bottom = Round(rect.Bottom);
    public readonly int SolidLeft = solid.Left;
    public readonly int SolidTop = solid.Top;
    public readonly int SolidRight = solid.Right;
    public readonly int SolidBottom = solid.Bottom;
    public readonly uint Shape = shape;
    public readonly uint Reserved0;
    public readonly uint Reserved1;
    public readonly uint Reserved2;

    private static float Round(double value) => (float)(Math.Round(value * UnitsPerPixel) / UnitsPerPixel);
}
