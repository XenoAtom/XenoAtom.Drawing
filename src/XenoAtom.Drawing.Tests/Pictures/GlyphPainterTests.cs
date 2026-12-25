using XenoAtom.Drawing.Testing;
using static XenoAtom.Drawing.Testing.InventedFont;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

[TestClass]
public sealed class GlyphPainterTests
{
    private static readonly Color s_blue = Color.FromLinear(0, 0, 1, 0.5f);

    [TestMethod]
    public void Layers_AreFilledOutlines()
    {
        var font = CreateFont().Add(10, new Layers(new Shape(1, new Solid(0, 0.5f)), new Transformed(Matrix3x2F64.CreateTranslation(100, 0), new Shape(1, new Solid(TextColor, 0.5f)))));
        var painter = new GlyphPainter();
        Assert.IsTrue(painter.TryRecord(font, 10, s_blue, out var picture));
        Assert.IsTrue(painter.HasTextColor);
        Assert.IsGreaterThan(256, painter.Size);

        var commands = picture.Content.Commands;
        Assert.AreEqual(2, commands.Length);
        Assert.AreEqual(Color.FromLinear(1, 0, 0, 0.25f), commands[0].Color);
        Assert.AreEqual(Color.FromLinear(0, 0, 1, 0.25f), commands[1].Color);
        Assert.IsLessThan(1e-9, Math.Abs(picture.Bounds.Left) + Math.Abs(picture.Bounds.Right - 0.6) + Math.Abs(picture.Bounds.Top + 0.5) + Math.Abs(picture.Bounds.Bottom), $"{picture.Bounds}");
    }

    [TestMethod]
    public void AFillWithoutAnOutline_FillsTheClip()
    {
        // The box of the font is the only clip.
        var font = CreateFont().Add(10, new Solid(0, 1));
        var painter = new GlyphPainter();
        Assert.IsTrue(painter.TryRecord(font, 10, Colors.Black, out var picture));
        Assert.IsFalse(painter.HasTextColor);
        Assert.AreEqual(font.GetBounds(10), picture.Bounds);
        Assert.AreEqual(1, picture.Content.Clips.Length);
    }

    [TestMethod]
    public void WhatNeedsMore_IsNotRecorded()
    {
        var painter = new GlyphPainter();
        InventedFont.Paint[] graphs =
        [
            new Shape(1, new Linear(new(0, 0), new(1, 0), new(0, 1), GradientSpread.Pad, (0, 0, 1), (1, TextColor, 1))),
            new Shape(1, new Radial(new(0, 0), 0, new(0, 0), 1, GradientSpread.Pad, (0, 0, 1), (1, TextColor, 1))),
            new Shape(1, new Sweep(new(0, 0), 0, 90, GradientSpread.Pad, (0, 0, 1), (1, TextColor, 1))),
            new Shape(1, new Shape(1, new Solid(0, 1))),
            new Composite(new Solid(0, 1), BlendMode.SourceIn, new Solid(0, 1)),
        ];
        foreach (var graph in graphs)
        {
            Assert.IsFalse(painter.TryRecord(CreateFont().Add(10, graph), 10, Colors.Black, out var picture), $"{graph}");
            Assert.IsNull(picture);
        }
        Assert.IsFalse(painter.TryRecord(CreateFont(), 1, Colors.Black, out _), "An outline");

        // The next glyph starts again with nothing.
        Assert.IsTrue(painter.TryRecord(CreateFont().Add(10, new Shape(1, new Solid(0, 1))), 10, Colors.Black, out var last));
        Assert.AreEqual(1, last.Content.Commands.Length);
    }

    [TestMethod]
    public void Bitmaps_AreDecoded()
    {
        byte[] pixels = [255, 0, 0, 255, 0, 0, 128, 128];
        var bounds = new RectF64(0, -1, 2, 0);
        var painter = new GlyphPainter();
        Assert.IsTrue(painter.TryRecord(new BitmapFont(BitmapFont.Raw, pixels), 0, s_blue, out var picture));
        CheckImage(picture, BitmapFormat.Bgra8Srgb);

        using var file = new MemoryStream();
        new Bitmap(new(2, 1), BitmapFormat.Bgra8Srgb, BitmapAlpha.Premultiplied, pixels).Save(file, new PngEncodeOptions());
        Assert.IsTrue(painter.TryRecord(new BitmapFont(BitmapFont.File, file.ToArray()), 0, s_blue, out picture));
        CheckImage(picture, BitmapFormat.Rgba8Srgb);

        foreach (var damaged in (byte[][])[[], [1, 2, 3], file.ToArray()[..40]])
        {
            Assert.IsFalse(painter.TryRecord(new BitmapFont(BitmapFont.File, damaged), 0, s_blue, out _));
        }

        void CheckImage(Picture picture, BitmapFormat format)
        {
            var content = picture.Content;
            Assert.AreEqual(1, content.Commands.Length);
            Assert.AreEqual(bounds, picture.Bounds);
            Assert.AreEqual(0.5f, content.Commands[0].Opacity);
            var image = (Bitmap)content.GetImage(content.Commands[0]);
            Assert.AreEqual((new Size32(2, 1), format), (image.Size, image.Format));
        }
    }

    // Glyph 1 is a square with a side of half the font.
    private static InventedFont CreateFont() => new InventedFont(Color.FromLinear(1, 0, 0)).Add(1, new PathBuilder().AddRect(new(0, 0, 500, 500)).Build());

    private sealed class BitmapFont(bool isFile, byte[] data) : GlyphSource
    {
        public const bool File = true;
        public const bool Raw = false;

        public override GlyphKind GetKind(uint glyph) => GlyphKind.Painting;

        public override RectF64 GetBounds(uint glyph) => new(0, -1, 2, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => false;

        public override bool TryPaint(uint glyph, IGlyphPainter painter)
        {
            painter.DrawBitmap(isFile ? GlyphBitmap.FromFile(data, GetBounds(glyph)) : GlyphBitmap.FromPixels(data, new(2, 1), GetBounds(glyph)));
            return true;
        }
    }
}
