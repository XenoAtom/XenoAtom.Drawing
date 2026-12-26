using SkiaSharp;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>A color for each library, so that no frame has to convert it.</summary>
internal readonly struct SceneColor(ColorRgba8 color)
{
    public readonly Color Color = color;
    public readonly SKColor Skia = new(color.R, color.G, color.B, color.A);

    public static implicit operator SceneColor(ColorRgba8 color) => new(color);
}

/// <summary>A font for each library, from the same file.</summary>
internal sealed class SceneFont(string name)
{
    public readonly FontFace Face = FontFace.Load(TestFonts.GetPath(name));
    public readonly SKTypeface Skia = SKTypeface.FromFile(TestFonts.GetPath(name));
}

/// <summary>The calls that a scene makes, either to our recorder or to Skia.</summary>
internal abstract class SceneCanvas
{
    public abstract void FillRect(RectF64 rect, in SceneColor color, in Matrix3x2F64 matrix);
    public abstract void FillRoundedRect(RectF64 rect, double radius, in SceneColor color, in Matrix3x2F64 matrix);

    /// <summary>Draws a rounded rectangle after a blur with a standard deviation, but not in a layer.</summary>
    public abstract void DrawShadow(RectF64 rect, double radius, double deviation, in SceneColor color, in Matrix3x2F64 matrix);

    public abstract void StrokeRoundedRect(RectF64 rect, double radius, double width, in SceneColor color, in Matrix3x2F64 matrix);
    public abstract void FillEllipse(RectF64 bounds, in SceneColor color, in Matrix3x2F64 matrix);
    public abstract void StrokeLine(PointF64 from, PointF64 to, double width, in SceneColor color, in Matrix3x2F64 matrix);
    public abstract void Fill(GeometryPath path, in SceneColor color, in Matrix3x2F64 matrix);

    /// <summary>Draws a path with round joins and caps.</summary>
    public abstract void Stroke(GeometryPath path, double width, in SceneColor color, in Matrix3x2F64 matrix);

    /// <summary>Draws a text that has a single font.</summary>
    public abstract void DrawText(TextLayout layout, SceneFont font, in Matrix3x2F64 matrix);

    /// <summary>Draws what <see cref="CreatePicture"/> gave.</summary>
    public abstract void Draw(object picture, in Matrix3x2F64 matrix);

    public abstract void BeginClip(RectF64 rect, double radius);
    public abstract void BeginClip(GeometryPath path, in Matrix3x2F64 matrix);
    public abstract void EndClip();

    public abstract void BeginLayer(float opacity, BlendMode mode = BlendMode.SourceOver);
    public abstract void EndLayer();

    /// <summary>Starts a layer that gets a blur with a standard deviation. With a color, all of its pixels get this one.</summary>
    public abstract void BeginBlurredLayer(double deviation, SceneColor? color = null);

    /// <summary>Blurs what is below a rounded rectangle, with a standard deviation.</summary>
    public abstract void DrawBackdrop(RectF64 rect, double radius, double deviation);

    /// <summary>Starts a layer in which shapes that share an edge leave no seam between them.</summary>
    public abstract void BeginSeamlessLayer();

    /// <summary>Records what a function draws.</summary>
    public abstract object CreatePicture(Action<SceneCanvas> draw);
}
