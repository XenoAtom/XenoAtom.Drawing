using System.Buffers;

namespace XenoAtom.Drawing.Processes.Tests;

[TestClass]
public sealed class LifetimeTests
{
    [TestMethod]
    public void ResourceTablesAgreeAfterEveryMessage()
    {
        var writer = new PictureWriter();
        var loader = new PictureLoader();
        var bytes = new ArrayBufferWriter<byte>();
        var recorder = new PictureRecorder();
        var random = new Random(463);
        var fonts = new[] { new ResourceTests.Icons(), new ResourceTests.Icons(), new ResourceTests.Icons() };
        var writable = new WritableBitmap(new(8, 8), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var slot = new ImageSlot(writable.Size);
        var pictures = new Picture[96];
        var images = new ImageSource[pictures.Length];
        for (var i = 0; i < pictures.Length; i++)
        {
            var path = new PathBuilder().MoveTo(new(1, 0)).LineTo(new(4, 2)).LineTo(new(3, 5)).Close().Build();
            var paint = new LinearGradient(new(0, 0), new(1, 1), Colors.Blue, Colors.Gold);
            var stroke = new Stroke(1) { Dashes = [2, i + 1] };
            recorder.Stroke(path, stroke, paint);
            var inner = recorder.Finish();
            var bitmap = new Bitmap(new(8, 8), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[64]);
            ImageSource image = i % 2 == 0 ? new PictureImage(inner, new(0, 0, 8, 8), bitmap.Size) : bitmap;
            images[i] = image;
            var blur = new BlurFilter(2);
            var filter = new MergeFilter(blur, new PictureFilter(inner), new OffsetFilter(new(1, 1)) { Input = blur });
            using (recorder.Layer(new LayerOptions { Filter = filter }, [new FilterChange(blur, 1)]))
            {
                recorder.Draw(inner);
                recorder.DrawImage(image, new(0, 0, 8, 8));
                recorder.FillRect(new(0, 0, 7, 7), new ImagePattern(slot));
                var run = new GlyphRun(fonts[i % fonts.Length], 10, [2, (uint)i], [new(0, 10), new(9, 10)], [], "xy", [new(0, 1), new(1, 2)]);
                recorder.DrawGlyphs(run, paint);
            }
            pictures[i] = recorder.Finish();
        }

        for (var frame = 0; frame < 3000; frame++)
        {
            if (frame % 3 == 0)
            {
                slot.SetContent(random.Next(5) switch
                {
                    0 => null,
                    1 => slot,
                    2 => writable,
                    _ => images[random.Next(images.Length)],
                });
            }
            if (frame % 7 == 0)
            {
                writable.Write(new(1, 1, 2, 2), [unchecked((byte)frame)], 1);
            }
            var root = frame % 500 >= 350 ? Picture.Empty : pictures[random.Next(pictures.Length)];
            bytes.ResetWrittenCount();
            writer.Write(root, bytes);
            if (!loader.TryLoad(bytes.WrittenSpan, out _, out var error))
            {
                Assert.Fail($"Frame {frame} failed with {error}.");
            }

            var sent = writer.Table;
            var received = loader.Table;
            Assert.AreEqual(sent.Count, received.Count);
            Assert.AreEqual(sent.Count, sent.Active.Length + sent.Idle.Length);
            Compare(sent.Active, received.Active, frame);
            Compare(sent.Idle, received.Idle, frame);
        }

        static void Compare(ReadOnlySpan<MessageResource> sent, ReadOnlySpan<MessageResource> received, int frame)
        {
            Assert.AreEqual(sent.Length, received.Length);
            for (var i = 0; i < sent.Length; i++)
            {
                var a = sent[i];
                var b = received[i];
                if (a.Id != b.Id || a.Kind != b.Kind || a.Bytes != b.Bytes || a.LastUse != b.LastUse)
                {
                    Assert.Fail($"Frame {frame}, index {i}. Sent {a.Id} {a.Kind} {a.Bytes}, received {b.Id} {b.Kind} {b.Bytes}.");
                }
            }
        }
    }
}
