using System.Globalization;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>
/// Small files with all kinds of sizes, scans and colors. The file samples.txt has the pixels that libjpeg-turbo decodes from them, at 8, 4, 2
/// and 1 eighths of their size. The script make.sh beside it has made them all.
/// </summary>
[TestClass]
public sealed class JpegSamplesTests
{
    private static readonly string[] s_lines = File.ReadAllLines(TestFiles.GetPath("Jpeg", "samples.txt"));

    [TestMethod]
    public void Pixels_AreThoseOfLibjpeg()
    {
        Assert.HasCount(200, s_lines);
        var failures = new List<string>();
        var count = 0;
        var previousSize = default(Size32);
        foreach (var line in s_lines.Reverse())
        {
            // From the smallest scale to the largest one.
            var fields = line.Split(' ');
            var scale = int.Parse(fields[1], CultureInfo.InvariantCulture);
            var numbers = fields[2].Split('x').Select(text => int.Parse(text, CultureInfo.InvariantCulture)).ToArray();
            var size = new Size32(numbers[0], numbers[1]);
            if (scale is 2 or 4 && size == previousSize)
            {
                // The smaller scale is enough for this size.
                continue;
            }
            previousSize = size;

            var data = TestFiles.Read("Jpeg", fields[0]);
            var bitmap = Bitmap.Decode(data, new BitmapDecodeOptions { MinimumSize = scale == 8 ? default : size });
            Assert.AreEqual(size, bitmap.Size, line);
            Assert.AreEqual(BitmapAlpha.Opaque, bitmap.Alpha, line);
            if (TestFiles.Hash(GetRgb(bitmap)) != fields[3])
            {
                failures.Add($"{fields[0]} {scale}");
            }
            count++;
        }
        Assert.IsEmpty(failures, string.Join(", ", failures));
        Assert.IsGreaterThan(150, count);
    }

    private static byte[] GetRgb(Bitmap bitmap) => bitmap.Pixels.ToArray().Where((_, i) => i % 4 != 3).ToArray();
}
