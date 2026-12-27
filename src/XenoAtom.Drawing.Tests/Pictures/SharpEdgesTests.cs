using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>
/// Tests how <see cref="PictureRecorder.SharpEdges"/> is recorded, compared and drawn without a GPU. <c>SharpEdgeRenderingTests</c> compares the pixels of both
/// renderers with exact ones.
/// </summary>
[TestClass]
public sealed class SharpEdgesTests
{
    private const int Width = 120;
    private const int Height = 90;

    private static readonly RectF64 s_rect = new(10.3, 20.6, 70.4, 60.2);

    [TestMethod]
    public void AScope_KeepsWhatIsInIt()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Teal);
        using (recorder.SharpEdges())
        {
            recorder.FillEllipse(s_rect, Colors.Red);
            using (recorder.SharpEdges()) // It changes nothing
            {
                recorder.FillRect(new(80, 20, 90, 30), Colors.Red);
            }
        }
        recorder.FillRect(s_rect, Colors.Blue);
        Assert.AreEqual(new RectF64(10.3, 20, 90, 60.2), recorder.Bounds);
        var content = recorder.Finish().Content;
        CollectionAssert.AreEqual(new[] { PictureCommandKind.Rect, PictureCommandKind.Layer, PictureCommandKind.Rect }, content.Commands.ToArray().Select(static command => command.Kind).ToArray());
        ref readonly var layer = ref content.GetLayer(content.Commands[1]);
        Assert.IsTrue(layer.Style.HasSharpEdges);
        Assert.IsTrue(content.IsOnlyMoved(content.Commands[1]));
        Assert.AreEqual(new RectF64(10.3, 20, 90, 60.2), layer.Bounds);
        Assert.AreEqual(2, content.GetContent(layer).Commands.Length);
    }

    [TestMethod]
    public void AFilterInASharpScope_KeepsItsLayerEvenForOneShape()
    {
        var recorder = new PictureRecorder();
        using (recorder.SharpEdges())
        using (recorder.Layer(new LayerOptions { Filter = new BlurFilter(3) }))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        var content = recorder.Finish().Content;
        var inner = content.GetContent(content.GetLayer(content.Commands[0]));
        Assert.AreEqual(PictureCommandKind.Layer, inner.Commands[0].Kind);
        Assert.IsTrue(inner.GetLayer(inner.Commands[0]).Style.Filter.HasGraph);
        Assert.IsFalse(inner.IsOnlyMoved(inner.Commands[0]));
    }

    [TestMethod]
    public void AScopeWithNothing_IsNothing()
    {
        var recorder = new PictureRecorder();
        recorder.SharpEdges().Dispose();
        using (recorder.SharpEdges())
        using (recorder.Clip(new RectF64(200, 200, 210, 210)))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        Assert.IsTrue(recorder.IsEmpty);
        Assert.AreEqual(0, recorder.Content.Commands.Length);
        Assert.AreEqual(default, recorder.Bounds);
    }

    [TestMethod]
    public void Effects_LeaveTheScope()
    {
        // The scope is no group. So what changes the pixels below it changes those outside of the scope.
        foreach (var isSharp in new[] { false, true })
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, Width, Height), Colors.Yellow);
            using (isSharp ? recorder.SharpEdges() : default)
            {
                using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
                {
                    recorder.FillRect(new(10, 10, 50, 50), Colors.Cyan);
                }
                recorder.DrawBackdrop((RoundedRectF64)new RectF64(60, 10, 100, 50), new Backdrop { ColorMatrix = ColorMatrix.CreateSaturation(0) });
            }
            var picture = recorder.Finish();
            Assert.IsTrue(picture.Content.Effects.HasFlag(PictureEffects.HasBackdrop));
            var bitmap = picture.ToBitmap(new(Width, Height));
            Assert.AreEqual("00FF00FF", GetPixel(bitmap, 20, 20));
            Assert.AreEqual("FFFF00FF", GetPixel(bitmap, 5, 5));
            var gray = GetPixel(bitmap, 80, 20);
            Assert.AreEqual((gray[..2], gray[..2]), (gray[2..4], gray[4..6]));

            // In a layer, they stay in it.
            var outer = new PictureRecorder();
            outer.FillRect(new(0, 0, Width, Height), Colors.Yellow);
            using (outer.Layer(0.5))
            using (isSharp ? outer.SharpEdges() : default)
            using (outer.Layer(new LayerOptions { BlendMode = BlendMode.Clear }))
            {
                outer.FillRect(new(10, 10, 50, 50), Colors.Cyan);
            }
            Assert.AreEqual("FFFF00FF", GetPixel(outer.ToBitmap(new(Width, Height)), 20, 20));
        }
    }

    [TestMethod]
    public void AModeThatReachesOut_LeavesTheScopeToo()
    {
        // It removes all pixels that it does not cover, in an open scope as after it.
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.Yellow);
        var scope = recorder.SharpEdges();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.SourceIn }))
        {
            recorder.FillRect(new(10, 10, 50, 50), Colors.Cyan);
        }
        var open = recorder.ToBitmap(new(Width, Height));
        scope.Dispose();
        foreach (var bitmap in new[] { open, recorder.ToBitmap(new(Width, Height)), recorder.Finish().ToBitmap(new(Width, Height)) })
        {
            Assert.AreEqual(("00FFFFFF", "00000000"), (GetPixel(bitmap, 20, 20), GetPixel(bitmap, 5, 5)));
        }
    }

    [TestMethod]
    public void AnOpenScope_CanBeDrawn()
    {
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new(0, 0, 30.5, 30.5), Colors.Teal);
        var scope = recorder.SharpEdges();
        recorder.FillEllipse(s_rect, Colors.Red);
        var layer = recorder.Layer(0.5);
        recorder.Stroke(new PathBuilder().AddEllipse(s_rect), new Stroke(3), Colors.Black);
        var open = recorder.ToBitmap(new(Width, Height)).Pixels.ToArray();
        Assert.IsFalse(recorder.IsEmpty);
        layer.Dispose();
        scope.Dispose();
        CollectionAssert.AreEqual(open, recorder.ToBitmap(new(Width, Height)).Pixels.ToArray());
        CollectionAssert.AreEqual(open, recorder.Finish().ToBitmap(new(Width, Height)).Pixels.ToArray());
    }

    [TestMethod]
    public void AChange_IsFound()
    {
        var first = Draw(true, s_rect, 5);
        Assert.IsTrue(Compare(Draw(true, s_rect, 5)).IsEmpty);
        Assert.IsTrue(Compare(Draw(true, s_rect, 5).Finish()).IsEmpty);
        Assert.IsFalse(Compare(Draw(false, s_rect, 5)).IsEmpty);
        var area = Compare(Draw(true, s_rect, 6));
        Assert.IsFalse(area.IsEmpty);
        Assert.IsFalse(area.IsEverything);

        // Only the small one has changed, and not all of the scope.
        for (var i = 0; i < area.Count; i++)
        {
            Assert.IsTrue(new Rect32(0, 0, 20, 20).Contains(area[i]), $"{area[i]}");
        }

        PixelArea Compare(object other)
            => new PictureComparer().Compare(first.Content, other is Picture picture ? picture.Content : ((PictureRecorder)other).Content, Matrix3x2F64.Identity);

        static PictureRecorder Draw(bool isSharp, RectF64 rect, double size)
        {
            var recorder = new PictureRecorder();
            using (isSharp ? recorder.SharpEdges() : default)
            {
                recorder.FillEllipse(rect, Colors.Red);
                recorder.FillEllipse(new(3, 3, 3 + size, 3 + size), Colors.Red);
            }
            return recorder;
        }
    }

    [TestMethod]
    public void AFrame_AllocatesNothing() => NewThread.Run(() =>
    {
        var (recorder, renderer, history, builder) = (new PictureRecorder(), new BitmapRenderer { MaxThreads = 1 }, new RedrawHistory(), new PathBuilder());
        var target = new WritableBitmap(new(Width, Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        Assert.AreEqual(0, AllocatedBytes.Count(() => DrawFrames(0), () => DrawFrames(1)));

        void DrawFrames(int first)
        {
            for (var frame = first; frame < 40; frame += 2)
            {
                recorder.Clear();
                var matrix = Matrix3x2F64.CreateRotation(frame * 0.05, new(60, 45));
                builder.Clear().AddEllipse(s_rect);
                using (recorder.SharpEdges())
                using (recorder.Clip(builder, matrix))
                {
                    recorder.FillRect(new(0, 0, Width, Height), Colors.Teal, matrix);
                    recorder.Stroke(builder, Matrix3x2F64.CreateScale(1, 0.5), new Stroke(0.4), Colors.Red, matrix);
                    recorder.Stroke(builder, new Stroke(0.4), Colors.Red, Matrix3x2F64.CreateScale(1, 0.2)); // Its pen is wider in one direction
                    recorder.StrokeLine(new(10, 10), new(60, 10), new Stroke(1), Colors.Red);
                }
                history.Update(recorder, default);
                renderer.Render(target, recorder, new RenderOptions { Area = history.GetArea(target.Size, 1), Background = Colors.White });
                history.EndFrame(default);
            }
        }
    });

    private static string GetPixel(Bitmap bitmap, int x, int y) => Convert.ToHexString(bitmap.Pixels.Slice(y * bitmap.Stride + x * 4, 4));
}
