// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>What files say about the density of their pixels, and about the size in which a web page shows them.</summary>
[TestClass]
public sealed class ExifTests
{
    private static readonly Size32 s_size = new(40, 20);
    private static readonly byte[] s_png = new Bitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, new byte[40 * 20 * 4]).Encode(PngEncodeOptions.Default);

    [TestMethod]
    public void NaturalSize_ComesFromDensityAndPixelSize()
    {
        foreach (var isLittleEndian in (bool[])[false, true])
        {
            var info = Read(new Exif { X = (288, 2), Y = (72, 1), Unit = 2, PixelSize = new(20, 20), IsLittleEndian = isLittleEndian });
            Assert.AreEqual(new SizeF64(144, 72), info.Density);
            Assert.AreEqual(new Size32(20, 20), info.NaturalSize);
            Assert.AreEqual(s_size, info.Size);

            // Both belong to the upright image
            info = Read(new Exif { Orientation = BitmapOrientation.Rotate90, X = (144, 1), Y = (72, 1), Unit = 2, PixelSize = new(20, 20), IsLittleEndian = isLittleEndian });
            Assert.AreEqual(new SizeF64(72, 144), info.Density);
            Assert.AreEqual(new Size32(20, 20), info.NaturalSize);
            info = Read(new Exif { Orientation = BitmapOrientation.Rotate90, X = (144, 1), Y = (144, 1), Unit = 2, PixelSize = new(20, 10), IsLittleEndian = isLittleEndian });
            Assert.AreEqual(new Size32(20, 40), info.Size);
            Assert.AreEqual(new Size32(10, 20), info.NaturalSize);
        }

        // Rounded: 20 * 72 / 100 is 14.4.
        Assert.AreEqual(new Size32(29, 14), Read(new Exif { X = (100, 1), Y = (100, 1), Unit = 2, PixelSize = new(29, 14) }).NaturalSize);
    }

    // The standard of HTML names these conditions, because many programs write wrong numbers.
    [TestMethod]
    public void NaturalSize_IsTheSize_IfTheNumbersDoNotFit()
    {
        var right = new Exif { X = (144, 1), Y = (144, 1), Unit = 2, PixelSize = new(20, 10) };
        Assert.AreEqual(new Size32(20, 10), Read(right).NaturalSize);
        foreach (var exif in (Exif[])[right with { PixelSize = new(21, 10) }, right with { PixelSize = new(20, 11) }, right with { PixelSize = null }, right with { PixelSize = default(Size32) },
            right with { Unit = null }, right with { Unit = 3 }, right with { Unit = 1 }, right with { X = null }, right with { X = (0, 1) }, right with { X = (144, 0) }])
        {
            Assert.AreEqual(s_size, Read(exif).NaturalSize, exif.ToString());
        }
    }

    [TestMethod]
    public void Density_HasSeveralUnits()
    {
        Assert.AreEqual(new SizeF64(300, 150), Read(new Exif { X = (300, 1), Y = (150, 1) }).Density);
        Assert.AreEqual(new SizeF64(254, 127), Read(new Exif { X = (100, 1), Y = (50, 1), Unit = 3 }).Density);
        Assert.IsNull(Read(new Exif { X = (300, 1), Y = (150, 1), Unit = 1 }).Density);
        Assert.IsNull(Read(new Exif { X = (300, 1) }).Density);
        Assert.IsNull(Read(new Exif()).Density);
        Assert.IsNull(BitmapInfo.Read(s_png).Density);
    }

    [TestMethod]
    public void Formats_HaveADensityOfTheirOwn()
    {
        // PNG has pixels per meter, or only the shape of a pixel.
        byte[] meters = [0, 0, 0x27, 0x10, 0, 0, 0x13, 0x88, 1];
        var png = PngTests.InsertChunk(s_png, "pHYs"u8, meters);
        Assert.AreEqual(new SizeF64(254, 127), BitmapInfo.Read(png).Density);
        Assert.IsNull(BitmapInfo.Read(PngTests.InsertChunk(s_png, "pHYs"u8, [.. meters.AsSpan(0, 8), 0])).Density);
        Assert.IsNull(BitmapInfo.Read(PngTests.InsertChunk(s_png, "pHYs"u8, meters.AsSpan(0, 8))).Density);

        // What the EXIF data says counts more. Without a density there, both belong together.
        Assert.AreEqual(new SizeF64(72, 96), BitmapInfo.Read(PngTests.InsertChunk(png, "eXIf"u8, Write(new() { X = (72, 1), Y = (96, 1) }))).Density);
        Assert.AreEqual(new SizeF64(127, 254), BitmapInfo.Read(PngTests.InsertChunk(png, "eXIf"u8, Write(new() { Orientation = BitmapOrientation.Rotate90 }))).Density);

        // JFIF has pixels per inch or per centimeter, or only the shape too.
        var jpeg = TestFiles.Read("Jpeg", "420.jpg");
        foreach (var (unit, expected) in ((byte, SizeF64?)[])[(0, null), (1, new(300, 100)), (2, new(762, 254)), (3, null)])
        {
            byte[] file = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, .. "JFIF\0"u8, 1, 2, unit, 1, 44, 0, 100, 0, 0, .. jpeg.AsSpan(2 + 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(4)))];
            Assert.AreEqual(expected, BitmapInfo.Read(file).Density);
        }
    }

    [TestMethod]
    public void EachPrefix_AndRandomChanges_AreRead()
    {
        var data = Write(new() { Orientation = BitmapOrientation.Rotate90, X = (144, 1), Y = (144, 1), Unit = 2, PixelSize = new(20, 10) });
        for (var length = 0; length < data.Length; length++)
        {
            BitmapInfo.Read(PngTests.InsertChunk(s_png, "eXIf"u8, data.AsSpan(0, length)));
        }

        var random = new Random(1);
        for (var i = 0; i < 20_000; i++)
        {
            var changed = data.ToArray();
            for (var j = random.Next(1, 5); j > 0; j--)
            {
                changed[random.Next(changed.Length)] = random.Next(3) switch { 0 => 0, 1 => 255, _ => (byte)random.Next(256) };
            }
            var info = BitmapInfo.Read(PngTests.InsertChunk(s_png, "eXIf"u8, changed));
            Assert.IsTrue(info.NaturalSize is { Width: > 0, Height: > 0 });
            Assert.IsTrue(info.Density is null or { Width: > 0, Height: > 0 });
        }
    }

    private static BitmapInfo Read(Exif exif) => BitmapInfo.Read(PngTests.InsertChunk(s_png, "eXIf"u8, Write(exif)));

    private sealed record Exif
    {
        public BitmapOrientation Orientation { get; init; } = BitmapOrientation.Normal;
        public (uint Above, uint Below)? X { get; init; }
        public (uint Above, uint Below)? Y { get; init; }
        public ushort? Unit { get; init; }
        public Size32? PixelSize { get; init; }
        public bool IsLittleEndian { get; init; }
    }

    // Two directories: the one of the image, and that of the camera with the size.
    private static byte[] Write(Exif exif)
    {
        const int FirstStart = 8;
        const int FractionsStart = FirstStart + 2 + 5 * 12 + 4;
        const int SecondStart = FractionsStart + 16;
        var data = new byte[SecondStart + 2 + 2 * 12 + 4];
        (exif.IsLittleEndian ? "II"u8 : "MM"u8).CopyTo(data);
        Write16(2, 42);
        Write32(4, FirstStart);

        var count = 0;
        AddShort(FirstStart, 0x0112, (ushort)exif.Orientation);
        if (exif.X is { } x)
        {
            AddLong(FirstStart, 0x011A, 5, FractionsStart);
            Write32(FractionsStart, x.Above);
            Write32(FractionsStart + 4, x.Below);
        }
        if (exif.Y is { } y)
        {
            AddLong(FirstStart, 0x011B, 5, FractionsStart + 8);
            Write32(FractionsStart + 8, y.Above);
            Write32(FractionsStart + 12, y.Below);
        }
        if (exif.Unit is { } unit)
        {
            AddShort(FirstStart, 0x0128, unit);
        }
        if (exif.PixelSize is { } size)
        {
            AddLong(FirstStart, 0x8769, 4, SecondStart);
            count = 0;
            AddShort(SecondStart, 0xA002, (ushort)size.Width);
            AddLong(SecondStart, 0xA003, 4, (uint)size.Height);
        }
        return data;

        void AddShort(int directory, ushort tag, ushort value) => Write16(AddEntry(directory, tag, 3), value);
        void AddLong(int directory, ushort tag, ushort type, uint value) => Write32(AddEntry(directory, tag, type), value);

        int AddEntry(int directory, ushort tag, ushort type)
        {
            var position = directory + 2 + count * 12;
            Write16(position, tag);
            Write16(position + 2, type);
            Write32(position + 4, 1);
            Write16(directory, (ushort)++count);
            return position + 8;
        }

        void Write16(int position, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(position), exif.IsLittleEndian ? value : BinaryPrimitives.ReverseEndianness(value));
        void Write32(int position, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(position), exif.IsLittleEndian ? value : BinaryPrimitives.ReverseEndianness(value));
    }
}
