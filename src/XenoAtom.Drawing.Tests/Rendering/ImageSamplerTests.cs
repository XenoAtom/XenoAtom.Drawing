using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests.Rendering;

[TestClass]
public sealed class ImageSamplerTests
{
    private const int TileSize = TileBuilder.TileSize;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AlignedEnds_DoNotGuaranteeAnAlignedMiddleOnAnOddMip(bool encoded)
    {
        // At level one, rounding to 1/256 gives places 0, 1 + 1/256 and 2. Only the last texel has red.
        var bytes = new byte[7 * 2 * 4];
        bytes[5 * 4] = bytes[6 * 4] = bytes[12 * 4] = bytes[13 * 4] = 255;
        var pyramid = new ImagePyramid(new(bytes, new(7, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), isLive: true);
        pyramid.Prepare(1, false, new(), new());
        var image = new GpuImage
        {
            Matrix = new(7f / 3, 0, 0, 2),
            Offset = new(0.004557058f, 0),
            Level = 1,
            End = GpuImage.Pack(3, 1),
            Flags = GpuImage.CreateFlags(GpuImageFilter.Linear, ImageColors.Srgb, encoded ? GpuPaintTarget.Encoded : 0),
        };
        var whole = Sample(pyramid, image, new(0, 0, 2, 0));
        var middle = Sample(pyramid, image, new(1, 0, 1, 0));
        Assert.IsGreaterThan(0f, middle[4 * TileSize]);
        Assert.AreEqual(middle[4 * TileSize], whole[4 * TileSize]);
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded)]
    public void ClippedExtendedPaint_ClipsLightAboveAlpha(BitmapFormat format, BitmapAlpha alpha)
    {
        var pyramid = new ImagePyramid(new([255, 0, 255, 128], new(1, 1), format, alpha), isLive: true);
        var image = new GpuImage
        {
            Matrix = new(1, 0, 0, 1),
            End = GpuImage.Pack(1, 1),
            Flags = GpuImage.CreateFlags(GpuImageFilter.Nearest, ImageColors.Extended, GpuPaintTarget.Clipped),
        };
        var cell = Sample(pyramid, image, TileBox.All);
        Assert.AreEqual(cell[3 * TileSize], cell[0]);
        Assert.AreEqual(cell[3 * TileSize], cell[2 * TileSize]);
    }

    [TestMethod]
    public void ClippingFollowsTheMixOfTheTwoLevels()
    {
        // Full red at half alpha rounds up in the premultiplied sRGB bytes of the smaller level.
        var pyramid = new ImagePyramid(new([255, 0, 0, 128, 255, 0, 0, 128], new(2, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), isLive: true);
        pyramid.Prepare(0, true, new(), new());
        var image = new GpuImage
        {
            Matrix = new(1.75f, 0, 0, 1),
            End = GpuImage.Pack(2, 1),
            NextEnd = GpuImage.Pack(1, 1),
            NextShare = 0.5f,
            Flags = GpuImage.CreateFlags(GpuImageFilter.Linear, ImageColors.Extended, GpuPaintTarget.Clipped),
        };
        var cell = Sample(pyramid, image, TileBox.All);
        Assert.AreEqual(cell[3 * TileSize], cell[0]);
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb)]
    [DataRow(BitmapFormat.Bgra8Srgb)]
    public void DirectEncoding_MatchesLinearSamplingThenEncoding(BitmapFormat format)
    {
        // Each channel visits every byte. The fourth byte must be ignored.
        var bytes = new byte[256 * 4];
        for (var i = 0; i < 256; i++)
        {
            bytes[i * 4] = (byte)i;
            bytes[i * 4 + 1] = (byte)(255 - i);
            bytes[i * 4 + 2] = (byte)(i ^ 85);
        }
        var pyramid = new ImagePyramid(new(bytes, new(16, 16), format, BitmapAlpha.Opaque), isLive: true);
        var image = new GpuImage { Matrix = new(1, 0, 0, 1), End = GpuImage.Pack(16, 16), Size = GpuImage.Pack(16, 16) };
        Compare(GpuImageFilter.Linear, ImageTile.Clamp, ImageTile.Clamp, TileBox.All);
        Compare(GpuImageFilter.Nearest, ImageTile.Clamp, ImageTile.Clamp, TileBox.All, GpuPaintTarget.DisplayP3);
        image.Offset = new(-2e9f, 2e9f);
        Compare(GpuImageFilter.Linear, ImageTile.Clamp, ImageTile.Clamp, TileBox.All);

        image.First = GpuImage.Pack(2, 1);
        image.End = GpuImage.Pack(9, 6);
        image.Size = GpuImage.Pack(7, 5);
        var box = new TileBox(1, 2, 14, 12);
        foreach (var x in Enum.GetValues<ImageTile>())
        {
            foreach (var y in Enum.GetValues<ImageTile>())
            {
                image.Offset = new(-5, -4);
                image.Matrix = new(1, 0, 0, 1);
                Compare(GpuImageFilter.Linear, x, y, box);
                image.Offset = new(9, 8);
                image.Matrix = new(-1, 0, 0, -1);
                Compare(GpuImageFilter.Nearest, x, y, box);
                Compare(GpuImageFilter.Linear, x, y, box);
                image.Matrix = new(0, -1, -1, 0);
                Compare(GpuImageFilter.Nearest, x, y, box);
            }
        }

        // Both mixes must finish in linear light before encoding.
        image.Matrix = new(0.5f, 0, 0, 0.5f);
        image.Offset = new(0.125f, 0.125f);
        image.NextFirst = image.NextEnd = 2;
        Compare(GpuImageFilter.Pixelated, ImageTile.Repeat, ImageTile.Mirror, box);
        pyramid.Prepare(0, true, new(), new());
        image.Matrix = new(1, 0, 0, 1);
        image.Offset = default;
        image.NextFirst = GpuImage.Pack(1, 1);
        image.NextEnd = GpuImage.Pack(4, 3);
        image.NextShare = 0.5f;
        Compare(GpuImageFilter.Linear, ImageTile.Clamp, ImageTile.Clamp, box);

        void Compare(GpuImageFilter filter, ImageTile x, ImageTile y, TileBox area, GpuPaintTarget target = GpuPaintTarget.None)
        {
            image.Flags = GpuImage.CreateFlags(filter, ImageColors.Srgb, target, x, y);
            var expected = Sample(pyramid, image, area);
            GradientKernels.ToTarget(expected, area, GpuPaintTarget.Encoded);
            image.Flags = GpuImage.CreateFlags(filter, ImageColors.Srgb, target | GpuPaintTarget.Encoded, x, y);
            var actual = Sample(pyramid, image, area);
            CollectionAssert.AreEqual(expected, actual, $"{filter}, {x}, {y}, {image.Matrix}");
        }
    }

    private static float[] Sample(ImagePyramid pyramid, GpuImage image, TileBox box)
    {
        var table = new PaintTable(1 << 20, new());
        var index = table.Add(ImagePaints.AsPaint(image));
        var cell = new float[TileBlendKernels.CellLength];
        new ImageSampler().Compute(table, index, [pyramid], 1, 0, 0, box, cell);
        return cell;
    }
}
