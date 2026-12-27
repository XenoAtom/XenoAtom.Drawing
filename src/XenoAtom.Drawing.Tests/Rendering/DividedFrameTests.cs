// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Tests for a frame without a GPU that has too little memory. It is divided if its parts need less, and not if they need as much.</summary>
[TestClass]
public sealed class DividedFrameTests
{
    private static readonly Size32 s_size = new(512, 256);

    private readonly PictureRecorder _recorder = new();
    private RenderResult _result;

    /// <summary>Each part draws only what it shows of a page, and no page is drawn before all of them have a place.</summary>
    [TestMethod]
    public void PlanesOverTheWholeTarget_AreDividedOnlyAFewTimes()
    {
        for (var i = 0; i < 12; i++)
        {
            AddPlane(new(-40, -20, 552, 276), i);
        }
        var expected = Render(CellLimits.Default, out var divisions);
        Assert.IsTrue(_result.IsComplete);
        Assert.AreEqual(0, divisions);

        // There is room for about five of them
        var actual = Render(CellLimits.Default with { SurfacePixels = 1 << 20 }, out divisions);
        Assert.IsTrue(_result.IsComplete, $"{_result}");
        Assert.IsLessThanOrEqualTo(4, divisions);
        CheckEqual(expected, actual, 0);
    }

    /// <summary>Many small planes on one place need as much in each part of it. What is beside them still has room.</summary>
    [TestMethod]
    public void APileOfPlanes_IsNotDividedForNothing()
    {
        for (var i = 0; i < 400; i++)
        {
            AddPlane(new(60, 100, 124, 148), i);
        }
        for (var i = 0; i < 8; i++)
        {
            AddPlane(new(380, 40, 500, 200), i);
        }
        var expected = Render(CellLimits.Default, out _);
        Assert.IsTrue(_result.IsComplete);
        var actual = Render(CellLimits.Default with { SurfacePixels = 1 << 19 }, out var divisions);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, _result);
        Assert.IsLessThanOrEqualTo(8, divisions);
        CheckEqual(expected, actual, 256);
    }

    /// <summary>
    /// A pile of blurs needs the same surfaces in each part that has all of it. The first attempt does not know this before the surfaces are used up. After that,
    /// the blurs of a part are counted before they are drawn.
    /// </summary>
    [TestMethod]
    public void APileOfBlurs_IsNotDrawnAgainForEachDivision()
    {
        for (var i = 0; i < 400; i++)
        {
            using var layer = _recorder.Layer(new LayerOptions { Blur = 3 });
            _recorder.FillRect(new(76, 76, 116, 116), Color.FromSrgb((byte)i, 120, 90, 60));
        }
        var limits = CellLimits.Default with { SurfacePixels = 1 << 19 };
        var once = new BitmapRenderer(limits with { Divisions = 0 });
        Render(once);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, _result);
        var renderer = new BitmapRenderer(limits);
        Render(renderer);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, _result);
        Assert.IsLessThanOrEqualTo(limits.Divisions - 2, renderer.DivisionsLeft);
        Assert.IsLessThanOrEqualTo(2 * once.PixelsOfPictures, renderer.PixelsOfPictures);
    }

    /// <summary>The shapes over the whole target are in each part of it. Lines are only in some columns, and small shapes only in some cells.</summary>
    [TestMethod]
    [DataRow("whole", false)]
    [DataRow("columns", true)]
    [DataRow("rows", true)]
    [DataRow("small", true)]
    public void TooManyShapes_AreDividedIfItHelps(string shapes, bool isComplete)
    {
        for (var i = 0; i < 3000; i++)
        {
            var (x, y) = (i * 37 % 1021 * 0.5, i * 53 % 509 * 0.5);
            _recorder.FillRect(shapes switch
            {
                "whole" => new(i % 7, i % 5, 512 - i % 3, 256 - i % 11),
                "columns" => new(x, 0, x + 1.5, 256),
                "rows" => new(0, y, 512, y + 1.5),
                _ => RectF64.FromSize(x, y, 3, 3),
            }, Color.FromSrgb((byte)i, (byte)(i * 7), 90, 20));
        }
        var expected = Render(CellLimits.Default, out _);
        var actual = Render(CellLimits.Default with { Items = 1000 }, out var divisions);
        if (isComplete)
        {
            Assert.IsTrue(_result.IsComplete, $"{_result}");
            Assert.IsLessThanOrEqualTo(16, divisions);
            CheckEqual(expected, actual, 0);
        }
        else
        {
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, _result);
            Assert.AreEqual(0, divisions);
        }
    }

    /// <summary>
    /// The shapes are over the whole target, so their number is no reason to divide it. But the backdrops at each side have a place in one half only. Each limit
    /// ends the items at another one, and one of them ends with the first backdrop that has no surface.
    /// </summary>
    [TestMethod]
    public void TooManyShapes_DoNotHideThatBackdropsHaveAPlaceInTheHalves()
    {
        const int shapes = 900;
        for (var i = 0; i < shapes; i++)
        {
            _recorder.FillRect(new(i % 7, i % 5, 512 - i % 3, 256 - i % 11), Color.FromSrgb((byte)i, (byte)(i * 7), 90, 20));
        }
        for (var i = 0; i < 12; i++)
        {
            _recorder.DrawBackdrop(RectF64.FromSize(i % 2 == 0 ? 20 : 312, 28 + i, 180, 180), new Backdrop { Blur = 3 });
        }
        for (var items = shapes + 1; items <= shapes + 16; items++)
        {
            Render(CellLimits.Default with { Items = items, SurfacePixels = 3 << 17 }, out var divisions); // For about eight of the backdrops
            Assert.AreEqual(RenderLimitKinds.None, _result.OmittedBy & ~RenderLimitKinds.Shapes, $"{items}");
            Assert.IsLessThanOrEqualTo(3, divisions, $"{items}");
        }
    }

    /// <summary>
    /// What a wide shadow reads around a single cell has more pixels than a surface can have. So the filter is halved, and the layer is not missing. A smaller part of
    /// the frame would not help.
    /// </summary>
    [TestMethod]
    public void AWideShadowOnALargeTarget_IsHalved()
    {
        using (_recorder.Layer(new LayerOptions { Filter = new DropShadowFilter(new SizeF64(20, 20), new SizeF64(800, 800), Color.FromSrgb(20, 20, 90)) }))
        {
            _recorder.FillRect(new(-9000, -9000, 9000, 9000), Color.FromSrgb(20, 120, 130));
        }
        var (size, area, renderer) = (new Size32(7680, 4320), Rect32.FromSize(4000, 2000, 16, 16), new BitmapRenderer());
        var pixels = GC.AllocateUninitializedArray<byte>(size.Width * size.Height * 4); // Only the area is written
        var result = renderer.Render(new BitmapSpan(pixels, size, size.Width * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), _recorder, new RenderOptions { Area = area, Background = Color.FromSrgb(255, 255, 255) });
        Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.LayerPixels }, result);
        Assert.AreEqual(CellLimits.Default.Divisions, renderer.DivisionsLeft);
        var place = ((area.Top + 8) * size.Width + area.Left + 8) * 4;
        byte[] expected = [20, 120, 130, 255];
        for (var i = 0; i < 4; i++)
        {
            Assert.AreEqual(expected[i], pixels[place + i], 1, $"{i}"); // The pattern against bands takes one step from a few pixels
        }
    }

    // A card that turns around its middle
    private void AddPlane(RectF64 bounds, int index)
    {
        var (x, y) = ((bounds.Left + bounds.Right) / 2, (bounds.Top + bounds.Bottom) / 2);
        var matrix = Matrix4x4F64.CreateTranslation(-x, -y, 0) * Matrix4x4F64.CreateRotationY(0.2 + index % 12 * 0.02) * Matrix4x4F64.CreatePerspective(900) * Matrix4x4F64.CreateTranslation(x, y, 0);
        using var plane = _recorder.Plane(matrix);
        _recorder.FillRect(bounds, Color.FromSrgb((byte)(index * 9), 120, 200, 60));
        _recorder.FillEllipse(bounds.Inflate(-10), Color.FromSrgb(200, (byte)(index * 9), 60, 90));
    }

    private byte[] Render(CellLimits limits, out int divisions)
    {
        var renderer = new BitmapRenderer(limits);
        var pixels = Render(renderer);
        divisions = limits.Divisions - renderer.DivisionsLeft;
        return pixels;
    }

    private byte[] Render(BitmapRenderer renderer)
    {
        var pixels = new byte[s_size.Width * s_size.Height * 4];
        _result = renderer.Render(new BitmapSpan(pixels, s_size, s_size.Width * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), _recorder, default);
        return pixels;
    }

    private static void CheckEqual(byte[] expected, byte[] actual, int left)
    {
        for (var y = 0; y < s_size.Height; y++)
        {
            for (var x = left; x < s_size.Width; x++)
            {
                var place = (y * s_size.Width + x) * 4;
                Assert.IsTrue(expected.AsSpan(place, 4).SequenceEqual(actual.AsSpan(place, 4)), $"Pixel {x}, {y}");
            }
        }
    }
}
