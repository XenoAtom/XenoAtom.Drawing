// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// The price of everything that a picture can have, for <see cref="PictureRecorder.Draw(Picture, long, in Matrix3x2F64)"/>. A new kind of command, paint, filter
/// or image needs a price here. Without one, its method throws, and a test finds it.
/// </summary>
/// <remarks>
/// <para>
/// The unit is a pixel that is filled once with one color. The prices come from measurements with a GPU and without: for each kind of work, a picture that is as slow
/// as possible. So they say what something costs at worst, and not what it costs in most frames, where a renderer still has the edges, the glyphs and the images
/// of the last frame. A frame then has the same price with an empty cache and with a full one.
/// </para>
/// <para>
/// The same prices count for both renderers, although a GPU fills pixels faster and has more to do for each command. Otherwise a picture would be cut at
/// different places.
/// </para>
/// </remarks>
internal static class WorkPrices
{
    /// <summary>Each command, and each shape of a clip.</summary>
    public const double Command = 8192;

    /// <summary>A command or a clip that cannot be seen. A renderer still has to look at it.</summary>
    public const double HiddenCommand = 1024;

    /// <summary>A picture with a limit of its own. If it is cut, the frame needs new lists for it.</summary>
    public const double LimitedPicture = 65536;

    /// <summary>A layer, a backdrop or a plane, whose pixels are on a surface of their own.</summary>
    public const double Group = 32768;

    /// <summary>A step of a filter, which is a pass of its own on such a surface.</summary>
    public const double FilterStep = 8192;

    /// <summary>A line or a curve of a path.</summary>
    public const double Edge = 1024;

    /// <summary>A pixel of the length of an edge.</summary>
    public const double EdgePixel = 512;

    /// <summary>How many edges a stroke makes of one: two sides, and its joins or caps.</summary>
    public const double EdgesOfStroke = 4;

    /// <summary>A dash of a stroke.</summary>
    public const double Dash = 32768;

    /// <summary>A length in the pattern of a stroke with dashes.</summary>
    public const double DashLength = 64;

    /// <summary>A glyph with an outline of a normal size.</summary>
    public const double Glyph = 8192;

    /// <summary>A pixel of the size of a glyph, for its edges.</summary>
    public const double GlyphPixel = 1024;

    /// <summary>A glyph that cannot be seen, in a run that can.</summary>
    public const double HiddenGlyph = 64;

    /// <summary>A gradient, and each of its stops.</summary>
    public const double Gradient = 8192, GradientStop = 1024;

    /// <summary>A pixel that is read from an image. Each image is read once.</summary>
    public const double ImagePixel = 16;

    /// <summary>
    /// A pixel of an image with more than <see cref="MaxPixelsOfWholeImage"/> if something needs all of them, although only a part is drawn: see <see cref="GetWhole"/>.
    /// </summary>
    public const double PixelOfLargeImage = 8;

    /// <summary>
    /// A command in a picture that is drawn as an image, if there can be other images in it whose pixels change. A renderer looks for them in all commands, also in the ones
    /// that nobody sees or that a limit cuts, and compares them with the last frame.
    /// </summary>
    public const double LiveCommand = 1024;

    /// <summary>An image that shares a texture with others on a GPU. It needs a place there, and its pixels are copied on their own.</summary>
    public const double SmallImage = 8192;

    /// <summary>A texture for one image or for the page of a plane. To create it takes longer than to copy its pixels, if the image is not large.</summary>
    public const double Texture = 524288;

    /// <summary>A pixel of an image whose colors depend on the headroom of the screen, whether this screen changes them or not.</summary>
    public const double GainMapPixel = 64;

    /// <summary>A pixel of a bitmap in a font. The first time, a renderer decodes it.</summary>
    public const double FontPixel = 64;

    /// <summary>
    /// A pixel of the width and of the height of something that is drawn, and of a clip. Without a GPU, a renderer looks at cells of 16 x 16 pixels, also if a line has
    /// only a few pixels in each.
    /// </summary>
    public const double SidePixel = 64;

    /// <summary>
    /// Something in a row of cells below a backdrop. Without a GPU, a renderer looks at all that is in the row, however far it is from the backdrop.
    /// </summary>
    public const double ItemInRow = 32;

    /// <summary>A pixel in one shape of a clip that is not a simple rectangle.</summary>
    public const double ClipPixel = 4;

    /// <summary>A pixel of the page of a plane.</summary>
    public const double PlanePixel = 64;

    /// <summary>A pixel in which a plane can be seen. Its page can have fewer of them.</summary>
    public const double ShownPlanePixel = 32;

    /// <summary>A piece of a plane that the others of its space have cut. To find it takes longer than to draw it.</summary>
    public const double PlanePiece = 49152;

    /// <summary>A pixel of a blur.</summary>
    public const double BlurPixel = 64;

    /// <summary>A pixel whose color a filter changes on its own.</summary>
    public const double ColorPixel = 4;

    /// <summary>Gets the price of a pixel of a shape with one color.</summary>
    /// <param name="kind">The shape, of a command or of a clip.</param>
    /// <returns>The price, or 0 for a command that only has others in it.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double GetShapePixel(PictureCommandKind kind) => kind switch
    {
        PictureCommandKind.Rect or PictureCommandKind.Image or PictureCommandKind.ImageInParts => 1,
        PictureCommandKind.UniformRoundedRect or PictureCommandKind.RoundedRect or PictureCommandKind.Ellipse or PictureCommandKind.Line => 4,
        PictureCommandKind.Path or PictureCommandKind.PathCopy or PictureCommandKind.Paths => 4,
        PictureCommandKind.Glyphs or PictureCommandKind.GlyphsCopy => 4,
        PictureCommandKind.Shadow => 16,
        PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer => 4,
        PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Space => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of command has no price."),
    };

    /// <summary>Gets what a pixel costs more with a paint than with one color.</summary>
    /// <param name="source">The source of the paint.</param>
    public static double GetPaintPixel(PaintSource source) => source switch
    {
        LinearGradient or RadialGradient or SweepGradient => 15,
        ImagePattern pattern => GetImagePixel(pattern.Filter),
        _ => throw new ArgumentOutOfRangeException(nameof(source), source.GetType(), "This paint has no price."),
    };

    /// <summary>Gets what a paint costs once.</summary>
    /// <param name="source">The source of the paint.</param>
    public static double GetPaint(PaintSource source) => source is Gradient gradient ? Gradient + gradient.Stops.Length * GradientStop : Command;

    /// <summary>
    /// How many pixels an image can have that is read as a whole. A renderer only reads the parts that it draws of a larger one, so each draw pays for its own.
    /// </summary>
    public const long MaxPixelsOfWholeImage = 1 << 26;

    /// <summary>Gets what a pixel costs more with an image than with one color.</summary>
    /// <param name="filter">How the image is read.</param>
    public static double GetImagePixel(ImageFilter filter) => filter switch
    {
        ImageFilter.LinearMipmap or ImageFilter.Linear or ImageFilter.Nearest or ImageFilter.Pixelated => 15,
        ImageFilter.Cubic => 47,
        _ => throw new ArgumentOutOfRangeException(nameof(filter), filter, "This filter of images has no price."),
    };

    /// <summary>Gets the price of a pixel of a finished layer, without its filter.</summary>
    /// <param name="mode">How the layer is mixed with what is below it.</param>
    public static double GetModePixel(BlendMode mode) => mode == BlendMode.SourceOver ? 4 : 8;

    /// <summary>Gets the price of a pixel of a finished layer, with its filter.</summary>
    /// <param name="content">What has the layer.</param>
    /// <param name="style">How the layer is drawn.</param>
    public static double GetLayerPixel(in PictureContent content, in PictureLayerStyle style)
        => GetModePixel(style.BlendMode) + (style.Filter == default ? 0 : GetFilterPixel(content, style.Filter)) + (style.BlendSpace is null ? 0 : ColorPixel);

    /// <summary>Gets the price of a pixel of a filter, without the pictures that it draws.</summary>
    /// <param name="content">What has the filter.</param>
    /// <param name="filter">The filter of a layer or of a backdrop.</param>
    public static double GetFilterPixel(in PictureContent content, in PictureLayerFilter filter)
    {
        if (!filter.HasGraph)
        {
            return (filter.Deviation > 0 ? BlurPixel : 0) + (filter.Matrix > 0 ? ColorPixel : 0) + (filter.IsLuminanceMask ? ColorPixel : 0) + (filter.Color is null ? 0 : ColorPixel);
        }
        return content.GetFilterGraph(filter, out _).PricePerPixel;
    }

    /// <summary>Gets what the steps of a filter cost, whatever their size.</summary>
    /// <param name="content">What has the filter.</param>
    /// <param name="filter">The filter of a layer or of a backdrop.</param>
    public static double GetFilterSteps(in PictureContent content, in PictureLayerFilter filter)
        => filter == default ? 0 : filter.HasGraph ? content.GetFilterGraph(filter, out _).Nodes.Length * FilterStep : filter.Deviation > 0 ? 2 * FilterStep : 0;

    /// <summary>Gets the price of a pixel of all steps of a filter. The graph keeps it.</summary>
    /// <param name="graph">The filter.</param>
    public static double GetGraphPixel(FilterGraph graph)
    {
        var price = 0.0;
        foreach (ref readonly var node in graph.Nodes)
        {
            price += GetStepPixel(node);
        }
        return price;
    }

    /// <summary>Gets the price of a pixel of a step of a filter.</summary>
    /// <param name="node">The step.</param>
    public static double GetStepPixel(in FilterNode node) => node.Kind switch
    {
        FilterNodeKind.Source or FilterNodeKind.Crop => 1,
        FilterNodeKind.ColorMatrix or FilterNodeKind.Curves or FilterNodeKind.Offset or FilterNodeKind.Flood or FilterNodeKind.Picture => ColorPixel,
        FilterNodeKind.Merge => ColorPixel * Math.Max(1, node.InputCount),
        FilterNodeKind.Blend or FilterNodeKind.Arithmetic or FilterNodeKind.Tile => 8,
        FilterNodeKind.Displacement => 32,
        FilterNodeKind.Blur or FilterNodeKind.DropShadow => BlurPixel,
        FilterNodeKind.Light => 128,
        FilterNodeKind.Morphology => 512,
        FilterNodeKind.Convolution => node.Step is ConvolutionFilter filter ? 4.0 * filter.Columns * filter.Rows : 4,
        FilterNodeKind.Noise => node.Step is NoiseFilter filter ? 32.0 * filter.OctaveCount : 32,
        _ => throw new ArgumentOutOfRangeException(nameof(node), node.Kind, "This step of a filter has no price."),
    };

    /// <summary>Gets what the page of a plane costs, without what is drawn on it.</summary>
    /// <param name="pixels">How many pixels the page has.</param>
    /// <param name="seen">Where it can be seen.</param>
    /// <remarks>It has a texture for what is drawn, and one for its smaller copies.</remarks>
    public static double GetPage(double pixels, RectF64 seen) => Group + 2 * Texture + pixels * PlanePixel + seen.Width * seen.Height * ShownPlanePixel;

    /// <summary>Gets the price of a pixel that is read from an image, once in a frame for each <see cref="GetHeadroom"/>.</summary>
    /// <param name="image">An image that is not a slot.</param>
    public static double GetPixelOf(ImageSource image)
    {
        var price = DependsOnHeadroom(image) ? ImagePixel + GainMapPixel : ImagePixel;
        return image is GainMapImage { GainMap.Size: var map } ? price + ImagePixel * GetPixelCount(map) / GetPixelCount(image.Size) : price;
    }

    // Without a GPU, a video shows another image, but it has the same price.
    private static bool DependsOnHeadroom(ImageSource image) => image.DependsOnHeadroom || image.FallbackBitmap is { DependsOnHeadroom: true };

    /// <summary>Gets the limit for the headroom with which a command draws an image. A renderer has other pixels of the image for each.</summary>
    /// <param name="content">What has the command.</param>
    /// <param name="command">The command. It has an image, also in a pattern.</param>
    /// <param name="image">What it draws, which is not a slot.</param>
    /// <returns>The limit, infinite without one, or 0 for an image whose colors do not depend on it.</returns>
    public static double GetHeadroom(in PictureContent content, in PictureCommand command, ImageSource image)
        => !DependsOnHeadroom(image) ? 0 : (command.IsImage ? content.GetMaxHeadroom(command) : ((ImagePattern)content.GetSource(command)).MaxHeadroom) ?? double.PositiveInfinity;

    /// <summary>Gets what an image costs once in a frame for each <see cref="GetHeadroom"/>: a place for it, and all its pixels.</summary>
    /// <param name="image">An image that is not a slot.</param>
    public static double GetImage(ImageSource image) => GetPlace(image) + GetPixelCount(image.Size) * GetPixelOf(image);

    /// <summary>Gets what an image costs besides its pixels, however small it is.</summary>
    /// <param name="image">An image that is not a slot.</param>
    /// <remarks>
    /// Small images share textures if their pixels never change. One whose colors depend on the headroom has a texture for what it is made of, and one for the result.
    /// A picture is drawn on a surface of its own in a pass of its own, and then copied into its place.
    /// </remarks>
    public static double GetPlace(ImageSource image) => image switch
    {
        _ when DependsOnHeadroom(image) => 2 * Texture,
        Bitmap => GetPlace(image.Size),
        PictureImage { Picture.HasLiveImages: var isLive } => 3 * Group + (isLive ? Texture : GetPlace(image.Size)),
        _ => Texture,
    };

    private static double GetPlace(Size32 size) => ImageLevels.IsShared(size, isLive: false) ? SmallImage : Texture;

    /// <summary>Gets what a pattern costs once besides its image: a renderer can need a copy of the pixels that repeat.</summary>
    /// <param name="pattern">The pattern.</param>
    public static double GetPart(ImagePattern pattern)
        => pattern is { Source: not null, Image: Bitmap } && pattern.Part is var part
            ? GetPlace(new Size32((int)part.Width + 2, (int)part.Height + 2)) + GetPartOfImage(part.Width, part.Height, ImagePixel)
            : 0;

    /// <summary>Gets what it costs to read a part of an image, which begins and ends at whole pixels.</summary>
    /// <param name="width">The width of the part, in pixels of the image.</param>
    /// <param name="height">The height of the part.</param>
    /// <param name="pixel">The price of a pixel.</param>
    public static double GetPartOfImage(double width, double height, double pixel) => (width + 1) * (height + 1) * pixel;

    /// <summary>
    /// Gets what a large image costs once besides the parts that are drawn. Without a GPU, a renderer makes a smaller copy of all of it for a part that is drawn smaller, and
    /// changes all colors for a headroom.
    /// </summary>
    /// <param name="image">An image that is not a slot.</param>
    /// <param name="isSmaller">Whether the part is drawn with fewer pixels than it has.</param>
    public static double GetWhole(ImageSource image, bool isSmaller)
        => (DependsOnHeadroom(image) ? 3 * PixelOfLargeImage : isSmaller ? PixelOfLargeImage : 0) * GetPixelCount(image.Size); // It is paid once, so it has both for a headroom

    /// <summary>Gets how many pixels an image has.</summary>
    /// <param name="size">The size of the image.</param>
    public static double GetPixelCount(Size32 size) => (double)size.Width * size.Height;

    /// <summary>Gets the price of an area whose pixels all have the same price, in its own space.</summary>
    /// <param name="bounds">The area.</param>
    /// <param name="pixel">The price of a pixel.</param>
    /// <returns>The price. Also a narrow area touches a pixel all along its sides, and the cells there.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Work GetArea(RectF64 bounds, double pixel) => GetArea(bounds.Width, bounds.Height, pixel);

    /// <summary>Gets the price of an area whose pixels all have the same price, in its own space.</summary>
    /// <param name="width">The width of the area.</param>
    /// <param name="height">The height of the area.</param>
    /// <param name="pixel">The price of a pixel.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Work GetArea(double width, double height, double pixel) => new(pixel, (width + height) * (pixel + SidePixel), width * height * pixel);

    /// <summary>Gets the price of a path that is filled.</summary>
    /// <param name="size">How much there is of the path.</param>
    /// <param name="width">The width of its bounds.</param>
    /// <param name="height">The height of its bounds.</param>
    /// <param name="pixel">The price of a pixel.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Work GetFill(PathSize size, double width, double height, double pixel)
        => new(pixel + size.EdgeCount * Edge, (width + height) * pixel + size.Length * EdgePixel, width * height * pixel);

    /// <summary>Gets the price of a path that has a stroke.</summary>
    /// <param name="size">How much there is of the path.</param>
    /// <param name="stroke">The stroke.</param>
    /// <param name="pixel">The price of a pixel.</param>
    /// <param name="dashes">How many dashes it has: see <see cref="GetDashCount"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Work GetStroke(PathSize size, in Stroke stroke, double pixel, double dashes)
    {
        var corners = size.EdgeCount * stroke.Width * GetCornerLength(stroke);
        return new(
            pixel + size.EdgeCount * (EdgesOfStroke * Edge) + dashes * Dash,
            size.Length * 2 * (EdgePixel + pixel) + corners * EdgePixel,
            (size.Length + corners) * stroke.Width * pixel);
    }

    /// <summary>Gets the price of the part of a stroke that can be seen.</summary>
    /// <param name="size">How much there is of the path. All its edges count.</param>
    /// <param name="stroke">The stroke.</param>
    /// <param name="scale">How much longer the matrix makes a line, at most.</param>
    /// <param name="visible">How much of the path can be seen: its length in pixels and in the space of the path, and in how many pieces it is.</param>
    /// <param name="seen">The pixels in which it can be seen.</param>
    /// <param name="pixel">The price of a pixel.</param>
    public static double GetVisibleStroke(in PathSize size, in Stroke stroke, double scale, (double Pixels, double Length, double Pieces) visible, RectF64 seen, double pixel)
    {
        var width = stroke.Width * scale;
        var corners = size.EdgeCount * Math.Min(width * GetCornerLength(stroke), 2 * (seen.Width + seen.Height));
        return pixel + size.EdgeCount * (EdgesOfStroke * Edge) + GetDashCount(stroke, visible.Length, visible.Pieces, size.ContourCount) * Dash
            + visible.Pixels * 2 * (EdgePixel + pixel) + corners * EdgePixel
            + Math.Min((visible.Pixels + corners) * width, seen.Width * seen.Height) * pixel;
    }

    // A round join or a miter is about as long as the line is wide. Each edge has one, and two ends.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double GetCornerLength(in Stroke stroke) => stroke.Join == LineJoin.Miter ? Math.Max(2, stroke.MiterLimit) : 2;

    /// <summary>Gets how many dashes a stroke has on a path, at most.</summary>
    /// <param name="stroke">The stroke.</param>
    /// <param name="length">The length of the path, or of what can be seen of it.</param>
    /// <param name="pieces">In how many pieces this length is.</param>
    /// <param name="contourCount">How many contours the path has.</param>
    public static double GetDashCount(in Stroke stroke, double length, double pieces, double contourCount)
    {
        var dashes = stroke.Dashes;
        var sum = 0.0;
        foreach (var dash in dashes)
        {
            sum += dash;
        }

        // A dash is a length and the gap after it, and an odd number of lengths is used twice. All dashes can be at the start of the pattern. So a piece that is shorter
        // than the pattern can have all of them, and one that has begun before it. A renderer draws a line without dashes if the pattern or a contour would have too many.
        var inPattern = (dashes.Length & 1) == 0 ? dashes.Length / 2 : dashes.Length;
        return !(sum > 0) || inPattern > DashWalker.MaxDashesPerContour / 2 ? 0 : Math.Min(length / sum * dashes.Length * 0.5 + pieces * (inPattern + 1), contourCount * DashWalker.MaxDashesPerContour);
    }
}
