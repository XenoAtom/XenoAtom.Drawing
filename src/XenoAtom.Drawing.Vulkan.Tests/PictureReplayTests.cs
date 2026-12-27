using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using Gallery;
using ReadPicture;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Processes;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>The sample records a picture again using only public calls. Compare the two recordings on each renderer separately.</summary>
[TestClass]
public sealed class PictureReplayTests
{
    [TestMethod]
    public void GradientGamutSurvivesReplay()
    {
        var fitted = Record(ColorSpace.EncodedSrgb);
        var full = Record(null);
        Assert.IsFalse(fitted.ToBitmap(32, 16).Pixels.SequenceEqual(full.ToBitmap(32, 16).Pixels));
        CheckSmall(fitted);

        static Picture Record(ColorSpace? gamut)
        {
            // Both stops fit in sRGB. Some colors between them do not.
            var gradient = new LinearGradient(default, new(32, 0), Color.Parse("#1a1"), Color.Parse("#23f"))
            {
                Interpolation = ColorSpace.Oklch,
                Gamut = gamut,
            };
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, 32, 16), gradient);
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void FoldingAMatrixCanTightenBounds()
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Opacity = 0.5 }, Matrix3x2F64.CreateRotation(0.5)))
        {
            recorder.FillRect(new(2, 2, 12, 12), Colors.Gold, Matrix3x2F64.CreateRotation(-0.5));
        }
        var picture = recorder.Finish();
        var copy = PictureReplay.Copy(picture);
        Assert.IsTrue(picture.Bounds.Contains(copy.Bounds));
        Assert.IsTrue(picture.Bounds.Width > copy.Bounds.Width);
        CheckSmall(picture);
    }

    [TestMethod]
    public void AnUnusedClipLeavesNoReachOnReplay()
    {
        var recorder = new PictureRecorder();
        recorder.Clip(new RectF64(0, 0, 5, 5)).Dispose();
        recorder.FillRect(new(0, 0, 15, 15), Colors.Teal);
        var picture = recorder.Finish();
        Assert.AreEqual(ClipReach.OfClip, picture.ClipReach);
        Assert.AreEqual(default, PictureReplay.Copy(picture).ClipReach);
        CheckSmall(picture);
    }

    [TestMethod]
    public void ADrawOutsideTheClipAfterFoldingDisappears()
    {
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(0, 0, 10, 10)))
        using (recorder.Layer(1))
        {
            recorder.FillRect(new(0, 0, 10, 10), Colors.Teal);
            recorder.FillRect(new(20, 0, 30, 10), Colors.Red);
        }
        var picture = recorder.Finish();
        Assert.AreEqual(2, picture.Content.Commands.Length);
        Assert.AreEqual(1, PictureReplay.Copy(picture).Content.Commands.Length);
        CheckSmall(picture);
    }

    private static void CheckSmall(Picture picture, bool edge = false)
    {
        using var target = new GpuTarget(32, 16);
        using var rented = RendererPool.Rent(out var renderer);
        Check(picture, new(32, 16), target, renderer, default, nameof(CheckSmall));
        if (edge)
        {
            // Both examples have a fractional left edge in the first column and no other fractional edge.
            var replay = PictureReplay.Copy(picture);
            var first = picture.ToBitmap(32, 16);
            var second = replay.ToBitmap(32, 16);
            var a = target.Draw(c => renderer.Render(c, target.Framebuffer, picture, default(RenderOptions)));
            var b = target.Draw(c => renderer.Render(c, target.Framebuffer, replay, default(RenderOptions)));
            for (var i = 0; i < a.Length; i++)
            {
                if (i % 32 != 0 || i / 32 >= 10)
                {
                    Assert.AreEqual(a[i], b[i]);
                    Assert.IsTrue(first.Pixels.Slice(i * 4, 4).SequenceEqual(second.Pixels.Slice(i * 4, 4)));
                }
            }
        }
    }

    [TestMethod]
    public void MarksSurviveReplayWithoutChangingTheFrame()
    {
        using var target = new GpuTarget(64, 64);
        using var rented = RendererPool.Rent(out var renderer);
        var plain = Record(false);
        var marked = Record(true);
        var replay = PictureReplay.Copy(marked);
        Check(marked, new(64, 64), target, renderer, default, nameof(MarksSurviveReplayWithoutChangingTheFrame));
        Assert.IsTrue(Damage(plain, marked, Matrix3x2F64.Identity).IsEmpty);
        Assert.IsTrue(plain.ToBitmap(64, 64).Pixels.SequenceEqual(marked.ToBitmap(64, 64).Pixels));
        var first = target.Draw(c => renderer.Render(c, target.Framebuffer, plain, default(RenderOptions)));
        var second = target.Draw(c => renderer.Render(c, target.Framebuffer, marked, default(RenderOptions)));
        Assert.IsTrue(MemoryMarshal.AsBytes(first.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(second.AsSpan())));
        foreach (var picture in new[] { marked, replay })
        {
            var r = picture.Read();
            var items = new List<string>();
            while (r.MoveNext())
            {
                items.Add(r.CanSkip ? FormattableString.Invariant($"{r.Kind}({r.MarkId})") : r.Kind.ToString());
            }
            Assert.AreEqual("Mark(1) Layer Plane Mark(2) SharpEdges Mark(3) FillRect EndMark(3) EndSharpEdges EndMark(2) EndPlane "
                + "Mark(4) FillEllipse EndMark(4) EndLayer EndMark(1)", string.Join(" ", items));
        }

        static Picture Record(bool marks)
        {
            var recorder = new PictureRecorder();
            using (marks ? recorder.Mark(1) : default)
            using (recorder.Layer(0.75))
            {
                using (recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 }))
                using (marks ? recorder.Mark(2) : default)
                using (recorder.SharpEdges())
                using (marks ? recorder.Mark(3) : default)
                {
                    recorder.FillRect(new(2, 2, 48, 48), Colors.Red);
                }
                using (marks ? recorder.Mark(4) : default)
                {
                    recorder.FillEllipse(new(30, 30, 60, 60), Colors.Blue);
                }
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow("picture")]
    [DataRow("filter")]
    [DataRow("plane")]
    [DataRow("space")]
    public void CrossingPlanesAndFlatRuns(string parent)
    {
        var recorder = new PictureRecorder();
        var card = new RectF64(-30, -22, 30, 22);
        var center = Matrix3x2F64.CreateTranslation(48, 48);
        var move = Matrix3x2F64.CreateTranslation(2, 1);
        var blur = new BlurFilter(0);
        using (recorder.Mark(1))
        using (parent switch
        {
            "filter" => recorder.Layer(new LayerOptions { Filter = blur }, [new FilterChange(blur, 2)]),
            "plane" => recorder.Plane(Matrix4x4F64.CreateRotationX(0.2) * Matrix4x4F64.CreatePerspective(400)),
            "space" => recorder.Space(),
            _ => default,
        })
        using (recorder.Mark(2))
        using (recorder.Space(center))
        using (recorder.Clip(new RoundedRectF64(card.Inflate(5), 6)))
        using (recorder.Mark(3))
        {
            recorder.FillRect(card, Colors.Teal);
            DrawCard(0.75, Colors.Crimson, 4);
            using (recorder.ClipOut(new RectF64(-6, -6, 6, 6)))
            {
                recorder.FillEllipse(card, Colors.Gold);
                using (recorder.Mark(5))
                using (recorder.SharpEdges())
                {
                    recorder.FillRect(new(-10, -20, 10, 20), Colors.Blue);
                }
                recorder.FillRect(new(-30, -15, 30, -10), Colors.White);
            }
            DrawCard(-0.75, Colors.SteelBlue, 6);
            recorder.StrokeRect(card, new Stroke(2), Colors.Black);
        }
        var picture = recorder.Finish();
        var copy = PictureReplay.Copy(picture);
        Assert.IsTrue(Damage(picture, copy, Matrix3x2F64.Identity).IsEmpty, parent);
        foreach (var item in new[] { picture, copy })
        {
            var reader = item.Read();
            var marks = new List<int>();
            while (reader.MoveNext())
            {
                if (reader.CanSkip)
                {
                    marks.Add(reader.Kind == PictureItemKind.Mark ? reader.MarkId : -reader.MarkId);
                }
            }
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 14, -14, -4, 5, -5, 6, 16, -16, -6, -3, -2, -1 }, marks);
        }
        using var target = new GpuTarget(96, 96);
        using var rented = RendererPool.Rent(out var renderer);
        Check(picture, new(96, 96), target, renderer, default, parent);

        void DrawCard(double angle, Color color, int id)
        {
            var projection = Matrix4x4F64.CreateRotationY(angle) * Matrix4x4F64.CreatePerspective(240);
            using (recorder.Mark(id))
            using (recorder.Clip(card))
            using (recorder.Plane(projection, default, move))
            using (recorder.Clip(new RoundedRectF64(card, 4)))
            using (recorder.Mark(id + 10))
            {
                recorder.FillRect(card, color);
            }
        }
    }

    [TestMethod]
    public void APlaneFromAFoldedLayerStaysInItsFlatRun()
    {
        var recorder = new PictureRecorder();
        var tilt = Matrix4x4F64.CreateRotationX(0.6) * Matrix4x4F64.CreatePerspective(200);
        using (recorder.Space(Matrix3x2F64.CreateTranslation(32, 32)))
        {
            using (recorder.Layer(1))
            using (recorder.Plane(tilt))
            {
                recorder.FillRect(new(-20, -20, 20, 20), Colors.Red);
            }
            using (recorder.Plane(Matrix4x4F64.CreateRotationY(0.4)))
            {
                recorder.FillRect(new(-20, -20, 20, 20), Colors.Green);
            }
        }
        using var target = new GpuTarget(64, 64);
        using var rented = RendererPool.Rent(out var renderer);
        Check(recorder.Finish(), new(64, 64), target, renderer, default, nameof(APlaneFromAFoldedLayerStaysInItsFlatRun));
    }

    [TestMethod]
    public void ADiscardedPlaneStillSeparatesTwoFlatRuns()
    {
        var recorder = new PictureRecorder();
        using (recorder.Space())
        {
            recorder.FillRect(new(0, 0, 30, 30), Colors.Red);
            recorder.Plane(Matrix4x4F64.Identity).Dispose();
            recorder.ClearRect(new(0, 0, 16, 16));
            recorder.FillRect(new(20, 20, 30, 30), Colors.Blue);
        }
        using var target = new GpuTarget(32, 32);
        using var rented = RendererPool.Rent(out var renderer);
        var picture = recorder.Finish();
        Assert.IsTrue(picture.ToBitmap(32, 32).Pixels.SequenceEqual(PictureReplay.Copy(picture).ToBitmap(32, 32).Pixels));
        Check(picture, new(32, 32), target, renderer, default, nameof(ADiscardedPlaneStillSeparatesTwoFlatRuns));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFoldedClipCanMoveTheGridOfAPlane(bool inSpace)
    {
        var recorder = new PictureRecorder();
        using (inSpace ? recorder.Space() : default)
        using (recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 }))
        {
            recorder.FillRect(new(10, 10, 20, 20), Colors.Red);
            using (recorder.Layer(default, new Matrix3x2F64(1, 1, -1, 1, 32, 28)))
            using (recorder.Clip(new RectF64(0, 0, 4, 4)))
            {
                recorder.FillRect(new(0, 0, 4, 4), Colors.Blue);
            }
        }
        var picture = recorder.Finish();
        var copy = PictureReplay.Copy(picture);
        Assert.IsTrue(PlaneBounds(picture).Contains(PlaneBounds(copy)));
        Assert.AreNotEqual(PlaneBounds(picture), PlaneBounds(copy));
        using var target = new GpuTarget(48, 48);
        using var rented = RendererPool.Rent(out var renderer);
        Check(picture, new(48, 48), target, renderer, default, nameof(AFoldedClipCanMoveTheGridOfAPlane));

        static RectF64 PlaneBounds(Picture picture)
            => picture.Content.GetPlaneLayer(picture.Content.Layers!.Planes!.Planes[0]).Bounds;
    }

    [TestMethod]
    public void GalleryPages()
    {
        var size = new Size32((int)Page.Width, (int)Page.Height);
        using var target = new GpuTarget(size.Width, size.Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        foreach (var (name, create) in PageList.All)
        {
            using var page = create();
            page.Draw(recorder, PageDrawer.Seconds);
            Check(recorder.Finish(), size, target, renderer, new() { Background = page.Background }, name);
        }
    }

    [TestMethod]
    public void BenchmarkScenes()
    {
        var size = new Size32(Scene.Width / 4, Scene.Height / 4);
        using var target = new GpuTarget(size.Width, size.Height);
        using var rented = RendererPool.Rent(out var renderer);
        foreach (var scene in Scene.CreateAll())
        {
            var canvas = new RecorderCanvas();
            scene.Load(canvas);
            scene.Draw(canvas, default);
            Check(canvas.Recorder.Finish(), size, target, renderer, new() { Transform = Matrix3x2F64.CreateScale(0.25) }, scene.Name);
        }
        var board = new PictureRecorder();
        Board.Draw(board);
        Check(board.Finish(), size, target, renderer, new() { Transform = Matrix3x2F64.CreateScale(0.25) }, nameof(Board));
    }

    // FeaturePairTests checks each of its pictures. Here exercise three features together.
    [TestMethod]
    public void Triples()
    {
        var size = new Size32(128, 96);
        using var target = new GpuTarget(size.Width, size.Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        var features = Enum.GetValues<RandomSceneParts>().Where(part => BitOperations.IsPow2((int)part)
            && (RandomSceneParts.All | RandomSceneParts.TextLooks | RandomSceneParts.FilterGraphs | RandomSceneParts.LayerBackdrops).HasFlag(part)).ToArray();
        var index = 0;
        foreach (var parts in from a in features from b in features from c in features where a < b && b < c select a | b | c)
        {
            for (var seed = 0; ; seed++)
            {
                Assert.IsLessThan(1000, seed, parts.ToString());
                var scene = new RandomScene(seed, size, 14, parts);
                if (scene.Used.HasFlag(parts))
                {
                    scene.Record(recorder);
                    var picture = recorder.Finish();
                    var name = $"{parts}, seed {seed}";
                    if (index++ % 8 == 0)
                    {
                        Check(picture, size, target, renderer, default, name);
                    }
                    else
                    {
                        CheckRecordings(picture, Matrix3x2F64.Identity, name);
                    }
                    break;
                }
            }
        }
    }

    [TestMethod]
    public void RandomPictures()
    {
        var size = new Size32(128, 96);
        using var target = new GpuTarget(size.Width, size.Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        var random = new Random(531);
        var blur = new BlurFilter(2);
        var shift = new OffsetFilter(default) { Input = blur };
        for (var i = 0; i < 100; i++)
        {
            var box = new RoundedRectF64(new RectF64(4, 5, 96, 80), random.Next(12), random.Next(16), 0, 7);
            var move = Matrix3x2F64.CreateTranslation(random.NextDouble() * 10, random.NextDouble() * 5);
            var projection = Matrix4x4F64.CreateRotationY(random.NextDouble()) * Matrix4x4F64.CreatePerspective(400);
            recorder.FillRect(new(0, 0, 112, 90), Colors.Orange);
            using (recorder.Clip(box))
            using (recorder.Layer(new LayerOptions { BackdropFilter = shift, BackdropArea = box, Opacity = i % 2 == 0 ? 1 : 0.6 }, move,
                [new FilterChange(blur, 5 * random.NextDouble()), new FilterChange(shift, new SizeF64(-2, i % 4))]))
            {
                using (recorder.Plane(projection, default, move))
                using (recorder.SharpEdges(move))
                {
                    recorder.FillEllipse(box.Rect, Colors.Blue);
                    recorder.ClearRect(new(30, 30, 50, 60), move);
                }
                recorder.DrawShadow(box, new Shadow { Color = Colors.Red, IsInner = true, Spread = i % 5 - 2, Offset = new(i % 7, 3), Blur = 7 });
            }
            Check(recorder.Finish(), size, target, renderer, default, $"Picture {i}");
        }
    }

    [TestMethod]
    public void CoincidentClipsCanFoldAfterCulling()
    {
        var recorder = new PictureRecorder();
        var box = new RectF64(0.5, 0, 10, 10);
        using (recorder.Clip(box))
        using (recorder.Layer(0.5))
        using (recorder.Clip(box))
        using (recorder.Layer(1))
        {
            recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
            recorder.FillRect(new(20, 0, 30, 10), Colors.Blue);
        }
        var original = recorder.Finish();
        Assert.AreEqual(PictureCommandKind.Layer, original.Content.Commands[0].Kind);
        Assert.AreEqual(PictureCommandKind.Rect, PictureReplay.Copy(original).Content.Commands[0].Kind);
        CheckSmall(original, edge: true);
    }

    [TestMethod]
    public void AUnionCanBecomeOneRectangleAfterCulling()
    {
        var recorder = new PictureRecorder();
        var left = new PathBuilder().AddRect(new(0.0999, 0, 8, 10));
        var right = new PathBuilder().AddRect(new(20, 0, 30, 10));
        using (recorder.Clip(new RectF64(0, 0, 10, 10)))
        using (recorder.Layer(1))
        using (recorder.Clip([new(left), new(right)]))
        {
            recorder.FillRect(new(0, 0, 10, 10), Colors.Black);
        }
        var original = recorder.Finish();
        Assert.AreEqual(PictureCommandKind.Paths, original.Content.Clips[1].ShapeKind);
        Assert.AreEqual(PictureCommandKind.Rect, PictureReplay.Copy(original).Content.Clips[1].ShapeKind);
        CheckSmall(original, edge: true);
    }

    [TestMethod]
    public void ATransformedIntersectionCanGiveAnotherBox()
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(default, new Matrix3x2F64(1, 1, -1, 1, 16, 0)))
        using (recorder.Clip(new RectF64(0, 0, 10, 10)))
        {
            recorder.FillRect(new(9, 9, 19, 19), Colors.Black);
        }
        var original = recorder.Finish();
        Assert.AreEqual(new RectF64(15, 18, 17, 20), original.Bounds);
        Assert.AreEqual(new RectF64(6, 18, 26, 20), PictureReplay.Copy(original).Bounds);
        using var target = new GpuTarget(32, 32);
        using var rented = RendererPool.Rent(out var renderer);
        Check(original, new(32, 32), target, renderer, default, nameof(ATransformedIntersectionCanGiveAnotherBox));
    }

    private static Picture Transfer(Picture picture)
    {
        var images = new List<ImageSource>();
        var writer = new PictureWriter
        {
            GetImageId = image =>
            {
                images.Add(image);
                return (ulong)images.Count;
            },
        };
        var loader = new PictureLoader { GetImage = id => images[checked((int)id - 1)] };
        var buffer = new ArrayBufferWriter<byte>();
        writer.Write(picture, buffer);
        if (!loader.TryLoad(buffer.WrittenSpan, out var loaded, out var error))
        {
            throw new InvalidDataException(error);
        }
        return loaded;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void StillWebPageKeepsTheSamePicture(bool change)
    {
        const int Frames = 60 * 3600;
        var scene = new Benchmarks.Scenes.Web.WebArticleScene();
        var canvas = new RecorderCanvas();
        scene.Load(canvas);
        scene.Draw(canvas, default);
        var pixel = new WritableBitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        if (change)
        {
            canvas.Recorder.DrawImage(pixel, new RectF64(0, 0, 4, 4));
        }
        var page = canvas.Recorder.Finish();
        var writer = new PictureWriter();
        var loader = new PictureLoader();
        var buffer = new ArrayBufferWriter<byte>();
        writer.Write(page, buffer);
        if (!loader.TryLoad(buffer.WrittenSpan, out var first, out var error))
        {
            throw new InvalidDataException(error);
        }
        WritableBitmap? remote = null;
        if (change)
        {
            var reader = first.Read();
            while (reader.MoveNext())
            {
                if (reader.Kind == PictureItemKind.Image && reader.Image is WritableBitmap live)
                {
                    remote = live;
                }
            }
            Assert.IsNotNull(remote);
            pixel.Write(new(0, 0, 1, 1), [255], 1);
            buffer.ResetWrittenCount();
            writer.Write(page, buffer);
            if (!loader.TryLoad(buffer.WrittenSpan, out _, out error))
            {
                Assert.Fail(error);
            }
        }

        long writeBytes = 0, loadBytes = 0, initial = 0;
        for (var i = 1; i <= Frames; i++)
        {
            var edit = change && i % 250 == 0;
            if (edit)
            {
                using var write = pixel.LockWrite();
                write.GetRow(0)[0] = unchecked((byte)(i / 250));
            }
            buffer.ResetWrittenCount();
            var before = GC.GetAllocatedBytesForCurrentThread();
            writer.Write(page, buffer);
            var between = GC.GetAllocatedBytesForCurrentThread();
            if (!loader.TryLoad(buffer.WrittenSpan, out var copy, out var reason))
            {
                Assert.Fail(reason);
            }
            var after = GC.GetAllocatedBytesForCurrentThread();
            if (copy != first)
            {
                Assert.Fail("A still frame returned a different picture.");
            }
            if (!edit && buffer.WrittenCount != 29)
            {
                Assert.Fail("Unexpected data on a still frame.");
            }
            if (edit && remote is not null)
            {
                using var read = remote.LockRead();
                Assert.AreEqual(unchecked((byte)(i / 250)), read.Pixels[0]);
            }
            writeBytes += between - before;
            loadBytes += after - between;
            if (i == 1000)
            {
                initial = GC.GetTotalMemory(true);
            }
        }
        var final = GC.GetTotalMemory(true);
        GC.KeepAlive(page);
        GC.KeepAlive(buffer);
        GC.KeepAlive(writer);
        GC.KeepAlive(loader);
        Console.WriteLine(FormattableString.Invariant($"frames={Frames} changes={(change ? Frames / 250 : 0)} writerBytes={writeBytes} loaderBytes={loadBytes} heap1000={initial} heapEnd={final}"));
        Assert.AreEqual(0L, writeBytes);
        Assert.AreEqual(0L, loadBytes);
    }

    [TestMethod]
    public void ScrollingAnImportedPictureKeepsEdgesAndTextures()
    {
        using var target = new GpuTarget(256, 256);
        using var rented = RendererPool.Rent(out var renderer);
        renderer.ForgetTiles();
        var writer = new PictureWriter();
        var loader = new PictureLoader();
        var output = new ArrayBufferWriter<byte>();
        var recorder = new PictureRecorder();
        var path = new PathBuilder().AddPolygon(new(8, 8), new(156, 105), new(162, 162), new(2, 145)).Build();
        var gradient = new LinearGradient(new(0, 0), new(150, 100), Colors.Red, Colors.Blue);
        var image = new Bitmap(new(32, 32), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[32 * 32]);
        recorder.Fill(path, gradient);
        recorder.DrawImage(image, new(175, 0, 240, 65));
        var panel = recorder.Finish();
        var first = Draw(0);
        Assert.IsGreaterThan(0, renderer.NewEdgeCount);
        var textures = renderer.ImageCache.Pages.SelectMany(static page => page.Textures).ToArray();
        Assert.IsGreaterThan(0, textures.Length);
        var second = Draw(7);
        Assert.AreSame(first, second);
        Assert.AreEqual(0, renderer.NewEdgeCount);
        CollectionAssert.AreEqual(textures, renderer.ImageCache.Pages.SelectMany(static page => page.Textures).ToArray());

        Picture Draw(int scroll)
        {
            recorder.Draw(panel, Matrix3x2F64.CreateTranslation(0, scroll));
            output.ResetWrittenCount();
            writer.Write(recorder.Finish(), output);
            if (!loader.TryLoad(output.WrittenSpan, out var frame, out var error))
            {
                throw new InvalidDataException(error);
            }
            target.Draw(commands => renderer.Render(commands, target.Framebuffer, frame, default(RenderOptions)));
            var reader = frame.Read();
            Assert.IsTrue(reader.MoveNext());
            return reader.Picture;
        }
    }

    internal static void Check(Picture picture, Size32 size, GpuTarget? target, VulkanRenderer renderer, RenderOptions options, string name)
    {
        var (copy, again, reduced, turned, gridChanged) = CheckRecordings(picture, options.Transform, name);
        var compareEdges = reduced && picture.Content.Layers?.Planes is null;
        var loaded = Transfer(picture);
        var loadedAgain = Transfer(loaded);
        var bounds = copy.GetBoundsInPixels(options.Transform).RoundOut();
        var checkOutside = turned && !bounds.Contains(new Rect32(Point32.Zero, size));
        var replay = copy.ToBitmap(size.Width, size.Height, options);
        var repeated = again.ToBitmap(size.Width, size.Height, options);
        var imported = loaded.ToBitmap(size.Width, size.Height, options);
        Assert.IsTrue(replay.Pixels.SequenceEqual(imported.Pixels), $"{name}, CPU on load");
        Assert.IsTrue(imported.Pixels.SequenceEqual(loadedAgain.ToBitmap(size.Width, size.Height, options).Pixels), $"{name}, CPU on second load");
        Assert.IsTrue(replay.Pixels.SequenceEqual(repeated.Pixels), $"{name}, CPU on second replay");
        // A plane page fits its content bounds. A different box gives a different sampling grid for the same commands.
        if (!gridChanged)
        {
            var original = picture.ToBitmap(size.Width, size.Height, options);
            if (compareEdges)
            {
                CompareEdges(original.Pixels, replay.Pixels, name);
            }
            else
            {
                Assert.IsTrue(original.Pixels.SequenceEqual(replay.Pixels), $"{name}, CPU");
            }
        }
        if (checkOutside)
        {
            var empty = Picture.Empty.ToBitmap(size.Width, size.Height, options);
            Outside(replay.Pixels, empty.Pixels, 4);
        }
        if (target is null)
        {
            return;
        }

        var after = Render(copy);
        var last = Render(again);
        var remote = Render(loaded);
        Assert.IsTrue(MemoryMarshal.AsBytes(after.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(remote.AsSpan())), $"{name}, Vulkan on load");
        Assert.IsTrue(MemoryMarshal.AsBytes(remote.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(Render(loadedAgain).AsSpan())), $"{name}, Vulkan on second load");
        Assert.IsTrue(MemoryMarshal.AsBytes(after.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(last.AsSpan())), $"{name}, Vulkan on second replay");
        if (!gridChanged)
        {
            var before = Render(picture);
            if (compareEdges)
            {
                CompareEdges(Srgb(before), Srgb(after), name);
            }
            else
            {
                Assert.IsTrue(MemoryMarshal.AsBytes(before.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(after.AsSpan())), $"{name}, Vulkan");
            }
        }
        if (checkOutside)
        {
            Outside(MemoryMarshal.AsBytes(after.AsSpan()), MemoryMarshal.AsBytes(Render(Picture.Empty).AsSpan()), 16);
        }

        Vector4[] Render(Picture subject)
        {
            renderer.ForgetTiles();
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, subject, options));
        }

        static byte[] Srgb(Vector4[] values)
        {
            var bytes = new byte[values.Length * 4];
            var colors = new Color[values.Length];
            for (var i = 0; i < values.Length; i++)
            {
                var pixel = values[i];
                if (pixel.W > 0)
                {
                    pixel = (pixel / pixel.W) with { W = pixel.W };
                }
                colors[i] = Color.FromLinear(pixel);
            }
            Color.ToSrgb(colors, MemoryMarshal.Cast<byte, ColorRgba8>(bytes));
            return bytes;
        }

        void Outside(ReadOnlySpan<byte> pixels, ReadOnlySpan<byte> empty, int stride)
        {
            var width = size.Width * stride;
            var left = Math.Clamp(bounds.Left, 0, size.Width) * stride;
            var right = Math.Clamp(bounds.Right, 0, size.Width) * stride;
            for (var y = 0; y < size.Height; y++)
            {
                var row = pixels.Slice(y * width, width);
                var blank = empty.Slice(y * width, width);
                if (y < bounds.Top || y >= bounds.Bottom ? !row.SequenceEqual(blank)
                    : !row[..left].SequenceEqual(blank[..left]) || !row[right..].SequenceEqual(blank[right..]))
                {
                    Assert.Fail($"{name}, a pixel outside {bounds} changed in row {y}");
                }
            }
        }
    }

    private static void CompareEdges(ReadOnlySpan<byte> original, ReadOnlySpan<byte> replay, string name)
    {
        var count = 0;
        var largest = 0;
        for (var i = 0; i < original.Length; i += 4)
        {
            var difference = 0;
            for (var j = 0; j < 4; j++)
            {
                difference = Math.Max(difference, Math.Abs(original[i + j] - replay[i + j]));
            }
            if (difference > 1)
            {
                count++;
            }
            largest = Math.Max(largest, difference);
        }
        Assert.IsLessThanOrEqualTo(FeaturePairTests.MaxDifferentPixels, count, name);
        Assert.IsLessThanOrEqualTo(FeaturePairTests.MaxDifference, largest, name);
    }

    private static (Picture Copy, Picture Again, bool Reduced, bool Turned, bool GridChanged) CheckRecordings(Picture original, Matrix3x2F64 transform, string name)
    {
        var copy = PictureReplay.Copy(original);
        var again = PictureReplay.Copy(copy);
        var turned = HasTurn(original.Content);
        if (!turned)
        {
            CheckBounds(original.Bounds, copy.Bounds, name);
            CheckBounds(original.OuterBounds, copy.OuterBounds, name);
        }
        var before = Counts(original);
        var after = Counts(copy);
        Assert.IsTrue(after.Layers <= before.Layers && after.Clips <= before.Clips && after.Draws <= before.Draws, name);
        var reduced = after != before;
        var gridChanged = false;
        var changedBox = CheckCommands(original.Content, copy.Content, turned, name, ref gridChanged);
        if (gridChanged)
        {
            CheckScopes(original, copy, name);
        }
        var self = Damage(original, original, transform);
        var change = Damage(original, copy, transform);
        var copySelf = Damage(copy, copy, transform);
        if (!reduced && !changedBox)
        {
            Assert.AreEqual(self, change, name);
            Assert.AreEqual(copySelf, change, name);
        }
        Assert.AreEqual(copySelf, Damage(copy, again, transform), name);
        Assert.AreEqual(copySelf, Damage(again, again, transform), name);
        Assert.AreEqual(copy.Bounds, again.Bounds, name);
        Assert.AreEqual(copy.OuterBounds, again.OuterBounds, name);
        Assert.AreEqual(copy.ClipReach, again.ClipReach, name);
        Assert.AreEqual(copy.Effects, again.Effects, name);
        var changedAgain = false;
        Assert.IsFalse(CheckCommands(copy.Content, again.Content, false, name, ref changedAgain), name);
        Assert.AreEqual(after, Counts(again), name);
        return (copy, again, reduced, turned, gridChanged);
    }

    // CheckCommands compares the draws. When a plane uses another grid, also check the public scopes,
    // including the clip matrices, which are outside the commands.
    private static void CheckScopes(Picture original, Picture copy, string name)
    {
        var a = original.Read();
        var b = copy.Read();
        while (a.MoveNext())
        {
            Assert.IsTrue(b.MoveNext(), name);
            Assert.AreEqual(a.Kind, b.Kind, name);
            switch (a.Kind)
            {
                case PictureItemKind.Mark or PictureItemKind.EndMark:
                    Assert.AreEqual(a.MarkId, b.MarkId, name);
                    continue;
                case PictureItemKind.EndClip or PictureItemKind.EndLayer or PictureItemKind.EndPlane or PictureItemKind.EndSharpEdges or PictureItemKind.EndSpace:
                    continue;
                case PictureItemKind.ClipRect:
                    Assert.AreEqual((a.IsClipOut, a.Rect), (b.IsClipOut, b.Rect), name);
                    break;
                case PictureItemKind.ClipRoundedRect:
                    Assert.AreEqual((a.IsClipOut, a.RoundedRect), (b.IsClipOut, b.RoundedRect), name);
                    break;
                case PictureItemKind.ClipPath:
                    Assert.AreEqual((a.IsClipOut, a.Path, a.FillRule), (b.IsClipOut, b.Path, b.FillRule), name);
                    break;
                case PictureItemKind.ClipUnion:
                    Assert.AreEqual(a.ClipShapeCount, b.ClipShapeCount, name);
                    for (var i = 0; i < a.ClipShapeCount; i++)
                    {
                        Assert.AreEqual(a.GetClipShape(i), b.GetClipShape(i), name);
                    }
                    break;
                case PictureItemKind.Layer:
                    Assert.AreEqual(a.LayerOptions, b.LayerOptions, name);
                    break;
                case PictureItemKind.Plane:
                    Assert.AreEqual((a.PlaneTransform, a.PlaneOptions), (b.PlaneTransform, b.PlaneOptions), name);
                    break;
            }
            Assert.AreEqual(a.Transform, b.Transform, name);
        }
        Assert.IsFalse(b.MoveNext(), name);
    }

    private static bool HasTurn(PictureContent content)
    {
        foreach (ref readonly var transform in content.Transforms)
        {
            if (transform.M12 != 0 || transform.M21 != 0)
            {
                return true;
            }
        }
        return content.Layers is { PlanesCount: > 0 };
    }

    // Only clips that actually surround draws count. An unused slot in a private array has no item.
    private static (int Layers, int Clips, int Draws) Counts(Picture picture)
    {
        var reader = picture.Read();
        var clips = 0;
        while (reader.MoveNext())
        {
            clips += reader.Kind switch
            {
                PictureItemKind.ClipUnion => reader.ClipShapeCount,
                PictureItemKind.ClipRect or PictureItemKind.ClipRoundedRect or PictureItemKind.ClipPath => 1,
                _ => 0,
            };
        }
        var layers = picture.Content.Layers;
        var count = layers?.Layers.Count ?? 0;
        return (count, clips, picture.Content.Commands.Length + (layers?.Commands.Count ?? 0) - count);
    }

    private static PixelArea Damage(Picture first, Picture second, Matrix3x2F64 transform)
    {
        var comparer = new PictureComparer();
        comparer.Read(first.Content); // Establish the revisions of live images.
        return comparer.Compare(first.Content, second.Content, transform);
    }

    private static void CheckBounds(RectF64 original, RectF64 replay, string name)
    {
        if (!replay.IsEmpty && !original.Contains(replay))
        {
            Assert.Fail($"{name}, bounds grew from {original} to {replay}");
        }
    }

    // The comparer can skip an entire offscreen layer. Check the operands there too, including the changed filter numbers.
    private static void CheckOperands(PictureContent first, PictureCommand a, PictureContent second, PictureCommand b, string name)
    {
        if (a.HasSource)
        {
            Assert.AreSame(first.Objects[a.Source], second.Objects[b.Source], name);
        }
        if (a.Stroke != 0 || b.Stroke != 0)
        {
            Assert.IsTrue(a.Stroke != 0 && b.Stroke != 0 && first.GetStroke(a.Stroke) == second.GetStroke(b.Stroke), name);
        }
        switch (a.Kind)
        {
            case PictureCommandKind.Layer:
                var left = first.GetLayer(a).Style;
                var right = second.GetLayer(b).Style;
                Assert.AreEqual(left.BlendMode, right.BlendMode, name);
                Assert.AreEqual(left.IsSeamless, right.IsSeamless, name);
                Assert.AreEqual(left.HasSharpEdges, right.HasSharpEdges, name);
                CheckFilter(first, left.Filter, second, right.Filter, name);
                break;
            case PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer:
                Assert.AreEqual(first.GetRect(a.Shape), second.GetRect(b.Shape), name);
                CheckFilter(first, first.GetBackdrop(a.Shape), second, second.GetBackdrop(b.Shape), name);
                break;
            case PictureCommandKind.Plane:
                var p = first.GetPlane(a);
                var q = second.GetPlane(b);
                Assert.AreEqual(p.Transform, q.Transform, name);
                Assert.AreEqual(p.Options, q.Options, name);
                break;
            case PictureCommandKind.Space:
                Assert.AreEqual(first.GetSpace(a).ChildCount, second.GetSpace(b).ChildCount, name);
                break;
            case PictureCommandKind.Picture or PictureCommandKind.Glyphs or PictureCommandKind.Path:
                Assert.AreSame(first.Objects[a.Shape], second.Objects[b.Shape], name);
                break;
            case PictureCommandKind.Image or PictureCommandKind.ImageInParts:
                Assert.IsTrue(first.GetNumbersOfImage(a).SequenceEqual(second.GetNumbersOfImage(b)), name);
                break;
            case PictureCommandKind.Shadow:
                Assert.AreEqual(first.GetShadow(a.Shape), second.GetShadow(b.Shape), name);
                Assert.AreEqual(first.GetRect(a.Shape), second.GetRect(b.Shape), name);
                break;
            case PictureCommandKind.Line:
                Assert.AreEqual(first.GetLine(a.Shape), second.GetLine(b.Shape), name);
                break;
            case PictureCommandKind.Rect or PictureCommandKind.Ellipse:
                Assert.AreEqual(first.GetRect(a.Shape), second.GetRect(b.Shape), name);
                break;
            case PictureCommandKind.RoundedRect or PictureCommandKind.UniformRoundedRect:
                Assert.AreEqual(first.GetRoundedRect(a.Kind, a.Shape), second.GetRoundedRect(b.Kind, b.Shape), name);
                break;
            default:
                Assert.Fail($"{name}, untested command {a.Kind}");
                break;
        }

        static void CheckFilter(PictureContent first, PictureLayerFilter left, PictureContent second, PictureLayerFilter right, string name)
        {
            Assert.AreEqual(left with { Matrix = 0 }, right with { Matrix = 0 }, name);
            Assert.AreEqual(Math.Sign(left.Matrix), Math.Sign(right.Matrix), name);
            if (left.HasGraph)
            {
                Assert.AreSame(first.GetFilterGraph(left, out var a), second.GetFilterGraph(right, out var b), name);
                Assert.IsTrue(MemoryMarshal.AsBytes(a).SequenceEqual(MemoryMarshal.AsBytes(b)), name);
            }
            else if (left.Matrix > 0)
            {
                Assert.AreEqual(first.GetColorMatrix(left), second.GetColorMatrix(right), name);
            }
        }
    }

    private static bool CheckCommands(PictureContent first, PictureContent second, bool turned, string name, ref bool gridChanged)
    {
        Assert.AreEqual(first.ClipReach, ClipReach.Union(first.ClipReach, second.ClipReach), name);
        var changed = first.ClipReach != second.ClipReach;
        var index = 0;
        foreach (ref readonly var command in first.Commands)
        {
            if (command.Kind == PictureCommandKind.Layer && index < second.Commands.Length && second.Commands[index].Kind != PictureCommandKind.Layer)
            {
                // A layer with only one visible draw left can fold its opacity into it.
                var inner = first.GetContent(first.GetLayer(command));
                var visible = 0;
                foreach (ref readonly var child in inner.Commands)
                {
                    if (!Hidden(inner, child))
                    {
                        Assert.AreEqual(child.Kind, second.Commands[index].Kind, name);
                        Assert.AreEqual(child.Opacity * command.Opacity, second.Commands[index].Opacity, name);
                        visible++;
                    }
                }
                Assert.AreEqual(1, visible, name);
                index++;
                changed = true;
                continue;
            }
            if (index >= second.Commands.Length || !command.HasSameValues(second.Commands[index])
                || first.GetTransform(command.Transform) != second.GetTransform(second.Commands[index].Transform))
            {
                Assert.IsTrue(Hidden(first, command), $"{name}, lost {command.Kind} before command {index}");
                changed = true;
                continue;
            }
            ref readonly var other = ref second.Commands[index++];
            CheckOperands(first, command, second, other, name);
            if (command.Kind == PictureCommandKind.Space)
            {
                var left = first.GetSpace(command);
                var right = second.GetSpace(other);
                var a = first.GetSpaceChildren(left);
                var b = second.GetSpaceChildren(right);
                for (var i = 0; i < a.Length; i++)
                {
                    Assert.AreEqual(a[i].IsExplicitPlane, b[i].IsExplicitPlane, name);
                    changed |= a[i].Bounds != b[i].Bounds;
                    gridChanged |= !a[i].IsExplicitPlane && a[i].Bounds != b[i].Bounds;
                    changed |= CheckCommands(Child(first, left, a[i]), Child(second, right, b[i]), turned, name, ref gridChanged);
                }
            }
            if (command.Kind is PictureCommandKind.Layer or PictureCommandKind.Plane)
            {
                var a = command.Kind == PictureCommandKind.Layer ? first.GetLayer(command) : first.GetPlaneLayer(first.GetPlane(command));
                var b = other.Kind == PictureCommandKind.Layer ? second.GetLayer(other) : second.GetPlaneLayer(second.GetPlane(other));
                if (!turned)
                {
                    CheckBounds(a.Bounds, b.Bounds, name);
                }
                changed |= a.Bounds != b.Bounds;
                gridChanged |= command.Kind == PictureCommandKind.Plane && a.Bounds != b.Bounds;
                changed |= CheckCommands(first.GetContent(a), second.GetContent(b), turned, name, ref gridChanged);
            }
        }
        Assert.AreEqual(second.Commands.Length, index, name);
        return changed;

        static PictureContent Child(PictureContent content, PictureSpace space, PictureSpaceChild child)
        {
            if (!child.IsExplicitPlane)
            {
                return content.GetSpaceChildContent(space, child);
            }
            var layer = content.GetContent(content.GetSpaceLayer(space));
            return layer with { Commands = layer.Commands.Slice(child.FirstCommand, 1) };
        }

        static bool Hidden(PictureContent content, PictureCommand command)
            => command.Clip != 0 && !content.GetClip(command.Clip).Bounds.IntersectsWith(content.GetBoundsInPixels(command, Matrix3x2F64.Identity));
    }
}
