using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>A color for each library, so that no frame has to convert it. The one for Skia is beside its canvas.</summary>
internal readonly partial struct SceneColor(ColorRgba8 color)
{
    public readonly Color Color = color;
    public readonly ColorRgba8 Srgb = color;

    public static implicit operator SceneColor(ColorRgba8 color) => new(color);
}

/// <summary>A font of the tests, which remembers its file for the other library.</summary>
internal sealed class SceneFont
{
    private static readonly ConditionalWeakTable<FontFace, string> s_files = [];

    public SceneFont(string name)
    {
        var file = TestFonts.GetPath(name);
        Face = FontFace.Load(file);
        s_files.Add(Face, file);
    }

    public FontFace Face { get; }

    /// <summary>Gets the file of a face that a scene has loaded.</summary>
    public static string GetFile(FontFace face) => s_files.TryGetValue(face, out var file) ? file : throw new ArgumentException("No scene has loaded this font.", nameof(face));
}

/// <summary>The calls that a scene makes, either to our recorder or to Skia.</summary>
internal abstract class SceneCanvas
{
    public abstract void FillRect(RectF64 rect, in SceneColor color, in Matrix3x2F64 matrix);
    public abstract void FillRoundedRect(RectF64 rect, double radius, in SceneColor color, in Matrix3x2F64 matrix);

    /// <summary>Fills a rounded rectangle, or one without a radius. The gradient belongs to the scene, which keeps it from frame to frame.</summary>
    public abstract void FillRoundedRect(RectF64 rect, double radius, Gradient gradient, in Matrix3x2F64 matrix);

    /// <summary>Fills a rectangle with an image, which usually repeats.</summary>
    public abstract void FillTiles(RectF64 rect, ImagePattern tiles, in Matrix3x2F64 matrix);

    /// <summary>Draws a rounded rectangle after a blur with a standard deviation, but not in a layer.</summary>
    public abstract void DrawShadow(RectF64 rect, double radius, double deviation, in SceneColor color, in Matrix3x2F64 matrix);

    public abstract void StrokeRoundedRect(RectF64 rect, double radius, double width, in SceneColor color, in Matrix3x2F64 matrix);
    public abstract void FillEllipse(RectF64 bounds, in SceneColor color, in Matrix3x2F64 matrix);
    public abstract void StrokeLine(PointF64 from, PointF64 to, double width, in SceneColor color, in Matrix3x2F64 matrix);
    public abstract void Fill(GeometryPath path, in SceneColor color, in Matrix3x2F64 matrix);
    public abstract void Fill(GeometryPath path, Gradient gradient, in Matrix3x2F64 matrix);

    /// <summary>Draws a path with round joins and caps.</summary>
    public abstract void Stroke(GeometryPath path, double width, in SceneColor color, in Matrix3x2F64 matrix);

    /// <summary>Draws a path with the joins, caps and dashes of a stroke.</summary>
    public abstract void Stroke(GeometryPath path, in Stroke stroke, in SceneColor color, in Matrix3x2F64 matrix);

    /// <summary>Draws a text with the colors of its styles. All of its fonts are from <see cref="SceneFont"/>.</summary>
    public abstract void DrawText(TextLayout layout, in Matrix3x2F64 matrix);

    /// <summary>Draws a text with a gradient in place of its colors.</summary>
    public abstract void DrawText(TextLayout layout, Gradient gradient, in Matrix3x2F64 matrix);

    /// <summary>Draws all of an image. If it gets smaller, smaller copies of it are used.</summary>
    public abstract void DrawImage(Bitmap image, RectF64 destination, in Matrix3x2F64 matrix);

    /// <summary>Draws a part of an image, and keeps its pixels as they are, for pixel art.</summary>
    public abstract void DrawSprite(Bitmap image, RectF64 source, RectF64 destination, in Matrix3x2F64 matrix);

    /// <summary>Draws what <see cref="CreatePicture"/> gave.</summary>
    public abstract void Draw(object picture, in Matrix3x2F64 matrix);

    public abstract void BeginClip(RectF64 rect, double radius);
    public abstract void BeginClip(RectF64 rect, double radius, in Matrix3x2F64 matrix);
    public abstract void BeginClip(GeometryPath path, in Matrix3x2F64 matrix);

    /// <summary>Cuts a hole into all that is drawn until <see cref="EndClip"/>.</summary>
    public abstract void BeginClipOut(RectF64 rect, double radius, in Matrix3x2F64 matrix);

    public abstract void EndClip();

    public abstract void BeginLayer(float opacity, BlendMode mode = BlendMode.SourceOver);

    /// <summary>Starts a layer and says where its content is, as an engine for web pages does. Ours finds it by itself, and Skia needs it.</summary>
    public abstract void BeginLayer(RectF64 bounds, float opacity, BlendMode mode, in Matrix3x2F64 matrix);

    /// <summary>Starts a layer that changes how strong its colors are: 0 makes them gray, and 1 changes nothing.</summary>
    public abstract void BeginSaturatedLayer(RectF64 bounds, double saturation, in Matrix3x2F64 matrix);

    public abstract void EndLayer();

    /// <summary>Starts a layer that gets a blur with a standard deviation. With a color, all of its pixels get this one.</summary>
    public abstract void BeginBlurredLayer(double deviation, SceneColor? color = null);

    /// <summary>Does the same, and says where the content of the layer is before the blur. The matrix does not change the deviation.</summary>
    public abstract void BeginBlurredLayer(RectF64 bounds, double deviation, SceneColor? color, in Matrix3x2F64 matrix);

    /// <summary>Blurs what is below a rounded rectangle, with a standard deviation.</summary>
    public abstract void DrawBackdrop(RectF64 rect, double radius, double deviation);

    /// <summary>Does the same, and then changes how strong the colors are.</summary>
    public abstract void DrawBackdrop(RectF64 rect, double radius, double deviation, double saturation);

    /// <summary>Starts a layer in which shapes that share an edge leave no seam between them.</summary>
    public abstract void BeginSeamlessLayer();

    /// <summary>Records what a function draws.</summary>
    public abstract object CreatePicture(Action<SceneCanvas> draw);

    /// <summary>
    /// Frees what a scene got since the last call, before it is loaded again and draws none of it any more. The first call frees nothing: the picture
    /// of the first load is drawn in all other frames.
    /// </summary>
    public virtual void FreeLastLoad()
    {
    }
}
