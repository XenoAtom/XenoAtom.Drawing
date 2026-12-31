using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>A picture that a step of a filter draws, against the same picture in the layer.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class PictureFilterTests
{
    private const int Width = 128;
    private const int Height = 96;

    private static readonly Size32 s_size = new(Width, Height);
    private static readonly RectF64 s_region = new(20, 12, 100, 80);

    private const RandomSceneParts Parts = RandomSceneParts.All | RandomSceneParts.FilterGraphs | RandomSceneParts.LayerBackdrops;

    /// <summary>The steps after it cannot know where their input comes from. So all of them give the same pixels.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void APictureOfAStep_LooksLikeTheContentOfTheLayer(PainterKind kind, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        Func<LayerFilter, LayerFilter>[] filters =
        [
            static input => new CropFilter(s_region) { Input = input },
            static input => new OffsetFilter(new(9, -5)) { Input = input },
            static input => new OffsetFilter(new(-3.25, 4.5)) { Input = input, Region = s_region },
            static input => new BlurFilter(4) { Input = input },
            static input => new BlurFilter(5) { Input = new CropFilter(s_region) { Input = input }, Edges = ImageTile.Mirror },
            static input => new DropShadowFilter(new(6, 5), 3, Colors.Black) { Input = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(0.8f)) { Input = input } },
            static input => new MergeFilter(input, new OffsetFilter(new(20, 10)) { Input = input }),
            static input => new BlendFilter(BlendMode.Multiply, new FloodFilter(Colors.Gold) { Region = s_region }) { Input = input },
            static input => new TileFilter { Input = new CropFilter(new RectF64(30, 20, 70, 50)) { Input = input } },
        ];
        Matrix3x2F64[] transforms = [Matrix3x2F64.Identity, Matrix3x2F64.CreateScale(1.5), Matrix3x2F64.CreateRotation(0.1)];
        for (var i = 0; i < 4 * filters.Length; i++)
        {
            var (picture, filter) = (CreateScene(i), filters[i % filters.Length]);
            var options = new RenderOptions { Background = Colors.SeaGreen, BlendSpace = space, Transform = transforms[i % transforms.Length] };
            var expected = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = filter(LayerFilter.Source) });
                recorder.Draw(picture);
            }, options);
            var result = painter.Result;
            var actual = painter.Draw(recorder => recorder.Layer(new LayerOptions { Filter = filter(new PictureFilter(picture)) }).Dispose(), options);
            Check(expected, actual, $"Scene {i}, {filter(LayerFilter.Source)}");
            Assert.AreEqual(result, painter.Result, $"Scene {i}");
        }
    }

    /// <summary>
    /// The page of a plane is drawn before the frame, and needs the matrix with which the picture is drawn: also if a region turns the pixels of its filter, or if
    /// a wide blur has larger ones.
    /// </summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void APlaneInThePicture_LooksLikeOneInTheLayer(PainterKind kind, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        Func<LayerFilter, LayerFilter>[] filters =
        [
            static input => new OffsetFilter(new(9, -5)) { Input = input },
            static input => new OffsetFilter(new(3, 4)) { Input = input, Region = s_region },
            static input => new BlurFilter(3) { Input = new CropFilter(s_region) { Input = input } },
            static input => new BlurFilter(30) { Input = input },
            static input => new MergeFilter(input, new OffsetFilter(new(20, 10)) { Input = input }),
        ];
        Matrix3x2F64[] transforms = [Matrix3x2F64.Identity, Matrix3x2F64.CreateScale(1.25), Matrix3x2F64.CreateRotation(0.15)];
        for (var i = 0; i < 3 * filters.Length; i++)
        {
            var (picture, filter) = (CreatePlanes(i), filters[i % filters.Length]);
            var options = new RenderOptions { Background = Colors.SeaGreen, BlendSpace = space, Transform = transforms[i / filters.Length] };
            foreach (var place in Enum.GetValues<PlaceOfPicture>())
            {
                var message = $"Scene {i}, {place}, {filter(LayerFilter.Source)}";
                var expected = painter.Draw(recorder => Record(recorder, place, isStep: false), options);
                CheckPlanes(painter, message);
                var actual = painter.Draw(recorder => Record(recorder, place, isStep: true), options);
                CheckPlanes(painter, message);
                if (place == PlaceOfPicture.Layer || i / filters.Length < 2) // The steps of a backdrop are not turned, so its regions are other ones
                {
                    Check(expected, actual, message, tolerance: 0.004f);
                }

                // The pages are the same ones for each part, but the numbers of a blur are added up from another pixel.
                var recording = new PictureRecorder();
                Record(recording, place, isStep: true);
                foreach (var area in (Rect32[])[new(30, 20, 60, 44), new(64, 48, 65, 49)])
                {
                    Check(actual, painter.DrawOver(recording, options with { Area = area }), $"{message}, {area}", tolerance: 1f / 512);
                    CheckPlanes(painter, message);
                }
            }

            void Record(PictureRecorder recorder, PlaceOfPicture place, bool isStep)
            {
                LayerOptions? outer = place switch
                {
                    PlaceOfPicture.BackdropInABlur => new() { Filter = new BlurFilter(30) },
                    PlaceOfPicture.BackdropOfALayerWithAFilter => new() { Filter = new OffsetFilter(new(-4, 3)) },
                    _ => null,
                };
                if (place == PlaceOfPicture.Layer)
                {
                    using var layer = recorder.Layer(isStep ? new() { Filter = filter(new PictureFilter(picture)) } : new() { Filter = filter(LayerFilter.Source) });
                    if (!isStep)
                    {
                        recorder.Draw(picture);
                    }
                }
                else if (isStep)
                {
                    using var layer = recorder.Layer(outer.GetValueOrDefault() with { BackdropFilter = filter(new PictureFilter(picture)), BackdropArea = s_region });
                }
                else
                {
                    using var layer = outer is { } options ? recorder.Layer(options) : default;
                    using var clip = recorder.Clip(s_region);
                    using var inner = recorder.Layer(new LayerOptions { Filter = filter(new CropFilter(s_region)) });
                    recorder.Draw(picture);
                }
            }
        }

        // Turned, scaled, in each other, in a layer with a filter, and below a backdrop that moves them
        static Picture CreatePlanes(int seed)
        {
            var (random, recorder) = (new RandomNumbers(seed), new PictureRecorder());
            for (var i = 0; i < 3; i++)
            {
                var matrix = Matrix4x4F64.CreateRotationX(random.Next(-0.7, 0.7)) * Matrix4x4F64.CreateRotationY(random.Next(-0.7, 0.7)) * Matrix4x4F64.CreatePerspective(200)
                    * Matrix4x4F64.CreateTranslation(random.Next(20, 100), random.Next(20, 76), 0);
                using var layer = recorder.Layer(new LayerOptions { Blur = (seed + i) % 4 == 0 ? 2 : 0, Opacity = 0.9 });
                using var plane = recorder.Plane(matrix, new PlaneOptions { Scale = (seed + i) % 5 == 0 ? 1.5 : null });
                recorder.FillRect(new(-30, -20, 30, 20), Colors.Crimson);
                recorder.FillEllipse(new(-20, -15, 25, 10), Colors.Gold.WithAlpha(0.75f));
                if (i == 1)
                {
                    using var inner = recorder.Plane(Matrix4x4F64.CreateRotationY(0.6) * Matrix4x4F64.CreatePerspective(150));
                    recorder.FillRect(new(-12, -12, 12, 12), Colors.RoyalBlue);
                }
            }
            if (seed % 3 == 1)
            {
                recorder.Layer(new LayerOptions { BackdropFilter = new OffsetFilter(new(30, 6)), BackdropArea = new RectF64(40, 20, 100, 80) }).Dispose();
            }
            return recorder.Finish();
        }

        static void CheckPlanes(TestPainter painter, string message)
        {
            Assert.AreEqual(0, painter.Renderer?.MissedPlanes ?? 0, message);
            Assert.IsTrue(painter.Result.IsComplete, $"{message}: {painter.Result}");
        }
    }

    private enum PlaceOfPicture
    {
        Layer,
        Backdrop,
        BackdropOfALayerWithAFilter,
        BackdropInABlur,
    }

    /// <summary>A slot in the picture, and in a plane there, shows another picture image from time to time. Only its pixels are drawn again.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AnImageThatChanges_IsDrawnAgain(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        using var window = new TestPainter(kind, Width, Height);
        var slot = new ImageSlot(new(20, 20));
        var recorder = new PictureRecorder();
        recorder.DrawImage(slot, new(20, 16, 40, 36));
        using (recorder.Plane(Matrix4x4F64.CreateRotationY(0.6) * Matrix4x4F64.CreatePerspective(150) * Matrix4x4F64.CreateTranslation(60, 50, 0)))
        {
            recorder.DrawImage(slot, new(-10, -10, 10, 10));
        }
        var picture = recorder.Finish();
        LayerFilter[] filters = [new PictureFilter(picture), new BlurFilter(2) { Input = new PictureFilter(picture) }, new OffsetFilter(new(12, 5)) { Input = new PictureFilter(picture), Region = s_region }];
        var options = new RenderOptions { Background = Colors.SeaGreen };
        foreach (var filter in filters)
        {
            foreach (var isBackdrop in (bool[])[false, true])
            {
                var (history, before) = (new RedrawHistory(), default(Vector4[]));
                for (var frame = 0; frame < 6; frame++)
                {
                    if (frame % 2 == 0)
                    {
                        recorder.Clear();
                        recorder.FillRect(new(0, 0, 20, 20), frame % 4 == 0 ? Colors.Crimson : Colors.Gold);
                        slot.SetContent(new PictureImage(recorder.Finish(), new(0, 0, 20, 20), new(20, 20)));
                    }
                    recorder.Clear();
                    recorder.Layer(isBackdrop ? new LayerOptions { BackdropFilter = filter, BackdropArea = s_region } : new LayerOptions { Filter = filter }).Dispose();
                    history.Update(recorder, options);
                    var area = history.GetArea(s_size, 1);
                    history.EndFrame(default);
                    var message = $"{filter}, {isBackdrop}, frame {frame}, {area}";
                    var expected = painter.Draw(recorder, options);
                    Check(expected, window.DrawOver(recorder, options with { Area = area }), message);
                    Assert.AreEqual(0, window.Renderer?.MissedPlanes ?? 0, message);
                    if (before is not null)
                    {
                        Assert.AreEqual(frame % 2 != 0, area.IsEmpty, message);
                        Assert.IsFalse(area.IsEverything, message);
                        Assert.AreEqual(frame % 2 != 0, expected.AsSpan().SequenceEqual(before), message);
                    }
                    before = expected;
                }
            }
        }
    }

    /// <summary>
    /// Behind an element, it is the picture itself, which ends at the area as at a region: a backdrop in it can read what is beside it. What is below stays.
    /// </summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APictureInABackdrop_EndsAtItsArea(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        Func<LayerFilter, LayerFilter>[] filters =
        [
            static input => new BlurFilter(12) { Input = input },
            static input => new BlurFilter(3) { Input = new CropFilter(s_region) { Input = input } },
            static input => new OffsetFilter(new(9, -5)) { Input = input },
            static input => new MorphologyFilter(new(3, 2)) { Input = input },
        ];
        for (var i = 0; i < 12; i++)
        {
            var picture = CreateScene(i);
            var options = new RenderOptions { Background = Colors.SeaGreen };
            var expected = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = new CropFilter(s_region) });
                recorder.Draw(picture);
            }, options);
            var backdrop = new LayerOptions { BackdropFilter = new MergeFilter(LayerFilter.Source, new PictureFilter(picture)), BackdropArea = s_region };
            Check(expected, painter.Draw(recorder => recorder.Layer(backdrop).Dispose(), options), $"Scene {i}");
            Check(expected, painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(backdrop with { Filter = new OffsetFilter(new(0, 0)), IsCutOnce = true });
                recorder.FillRect(new(-10, -10, -5, -5), Colors.Red);
            }, options), $"Scene {i}, with a filter");

            foreach (var filter in filters)
            {
                expected = painter.Draw(recorder =>
                {
                    using var layer = recorder.Layer(new LayerOptions { Filter = new CropFilter(s_region) { Input = filter(new CropFilter(s_region)) } });
                    recorder.Draw(picture);
                }, options);
                backdrop = new LayerOptions { BackdropFilter = new MergeFilter(LayerFilter.Source, filter(new PictureFilter(picture))), BackdropArea = s_region };
                Check(expected, painter.Draw(recorder => recorder.Layer(backdrop).Dispose(), options), $"Scene {i}, {filter(LayerFilter.Source)}");
            }
        }
    }

    /// <summary>A backdrop in the picture mixes pixels that the region of a step then cuts from the result.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Cpu, true)]
    public void ABackdropInThePicture_SeesBeyondARegion(PainterKind kind, bool isBackdrop)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (all, recorder) = (new RectF64(0, 0, Width, Height), new PictureRecorder());
        for (var i = 0; i < Width; i += 8)
        {
            recorder.FillRect(new(i, 0, i + 4, Height), Colors.Red);
        }
        recorder.FillRect(new(0, 0, Width, s_region.Top), Colors.Blue);
        recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(5), BackdropArea = all }).Dispose();
        var picture = recorder.Finish();
        var options = new RenderOptions { Background = Colors.SeaGreen };
        var expected = Draw(new PictureFilter(picture), default);
        foreach (var filter in (LayerFilter[])[new PictureFilter(picture) { Region = s_region }, new CropFilter(s_region) { Input = new OffsetFilter(new(0, 0)) { Input = new PictureFilter(picture) } }])
        {
            CheckRegion(Draw(filter, default), $"{filter}");
            CheckRegion(Draw(filter, new Rect32(30, 14, 50, 40)), $"{filter}, a part");
        }

        Vector4[] Draw(LayerFilter filter, Rect32 area)
        {
            recorder.Clear();
            recorder.Layer(isBackdrop ? new LayerOptions { BackdropFilter = filter, BackdropArea = all } : new LayerOptions { Filter = filter }).Dispose();
            return area.IsEmpty ? painter.Draw(recorder, options) : painter.DrawOver(recorder, options with { Area = new(area) });
        }

        void CheckRegion(Vector4[] actual, string message)
        {
            for (var y = (int)s_region.Top; y < (int)s_region.Bottom; y++)
            {
                var row = new Range(y * Width + (int)s_region.Left, y * Width + (int)s_region.Right);
                Check(expected[row], actual[row], $"{message}, row {y}", tolerance: 1f / 512);
            }
        }
    }

    /// <summary>
    /// The second backdrop shows in the region what the first one shows beside it, which is from still farther away. All that must be there, also in a part of a
    /// frame, and if it is an image that is drawn before the frame. The area of a backdrop is a region too.
    /// </summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void WhatARegionCuts_IsThereForBackdrops(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (all, region, recorder) = (new RectF64(0, 0, Width, Height), new RectF64(72, 0, 96, 32), new PictureRecorder());
        recorder.FillRect(all, Colors.Blue);
        var image = new PictureImage(recorder.Finish(), all, s_size);
        var move = new OffsetFilter(new(32, 0));
        foreach (var hasImage in (bool[])[false, true])
        {
            recorder.FillRect(all, Colors.Red);
            if (hasImage)
            {
                recorder.DrawImage(image, new(0, 0, 16, Height));
            }
            else
            {
                recorder.FillRect(new(0, 0, 16, Height), Colors.Blue);
            }
            recorder.Layer(new LayerOptions { BackdropFilter = move, BackdropArea = new RectF64(0, 0, 48, Height) }).Dispose();
            recorder.Layer(new LayerOptions { BackdropFilter = move, BackdropArea = new RectF64(40, 0, 96, Height) }).Dispose();
            var picture = recorder.Finish();
            foreach (var place in Enum.GetValues<Place>())
            {
                using (recorder.Layer(place switch
                {
                    Place.Content => new LayerOptions { Filter = new CropFilter(region) },
                    Place.Filter => new LayerOptions { Filter = new PictureFilter(picture) { Region = region } },
                    Place.Area => new LayerOptions { BackdropFilter = new PictureFilter(picture), BackdropArea = region },
                    _ => new LayerOptions { BackdropFilter = new PictureFilter(picture) { Region = region }, BackdropArea = all },
                }))
                {
                    if (place == Place.Content)
                    {
                        recorder.Draw(picture);
                    }
                }
                var options = new RenderOptions { Background = Colors.SeaGreen };
                var expected = painter.Draw(recorder, options);
                Assert.IsLessThan(0.002f, Vector4.Distance(new(0, 0, 1, 1), expected[16 * Width + 76]), $"{hasImage}, {place}: {expected[16 * Width + 76]}");
                Check(expected, painter.DrawOver(recorder, options with { Area = new Rect32(76, 16, 77, 17) }), $"{hasImage}, {place}");
                recorder.Clear();
            }
        }
    }

    private enum Place
    {
        Content,
        Filter,
        Backdrop,
        Area,
    }

    /// <summary>The area of a backdrop can be beside the target. Then it has no steps, and the ones of the filter are of no use for it.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ABackdropThatNobodySees_ChangesNothing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (first, second) = (CreateScene(1), CreateScene(2));
        var options = new LayerOptions { Filter = new MergeFilter(new OffsetFilter(new(0, 0)), new PictureFilter(first)) };
        var expected = Draw(options);
        Check(expected, Draw(options with { BackdropFilter = new PictureFilter(second), BackdropArea = new RectF64(160, 0, 180, 20) }), "Beside the target");
        Assert.IsTrue(painter.Result.IsComplete, $"{painter.Result}");

        Vector4[] Draw(LayerOptions options) => painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(options);
            recorder.FillRect(new(10, 10, 60, 50), Colors.Gold);
        }, new RenderOptions { Background = Colors.SeaGreen });
    }

    /// <summary>
    /// Which side of a plane faces the viewer depends only on the plane's own matrix, so mirroring a layer or its filter leaves the same sides visible.
    /// </summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ASideOfAPlane_IsTheOneOfTheFinishedPixels(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 6; i++)
        {
            var matrix = i % 3 == 2 ? Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(200) : Matrix4x4F64.Identity;
            matrix = (i < 3 ? Matrix4x4F64.Identity : Matrix4x4F64.CreateRotationY(Math.PI)) * matrix * Matrix4x4F64.CreateTranslation(GetPlace(i).X, GetPlace(i).Y, 0);
            using var plane = recorder.Plane(matrix, new PlaneOptions { IsBackHidden = true, Scale = i % 3 == 1 ? 1 : null });
            recorder.FillRect(new(-7, -7, 7, 7), Colors.Red);
        }
        var (picture, region) = (recorder.Finish(), new RectF64(-40, -30, 40, 30));
        foreach (var isMirrored in (bool[])[false, true])
        {
            var transform = Matrix3x2F64.CreateScale(isMirrored ? -1 : 1, 1) * Matrix3x2F64.CreateRotation(0.2) * Matrix3x2F64.CreateTranslation(64, 48);
            for (var place = 0; place < 5; place++)
            {
                using (recorder.Layer(new LayerOptions { Filter = place switch { 0 => null, 2 => new PictureFilter(picture) { Region = region }, _ => new CropFilter(region) } }))
                {
                    if (place < 2)
                    {
                        recorder.Draw(picture);
                    }
                    else if (place > 2)
                    {
                        recorder.FillRect(region, Colors.Blue);
                        recorder.Layer(place == 3 ? new LayerOptions { Filter = new PictureFilter(picture) }
                            : new LayerOptions { BackdropFilter = new MergeFilter(LayerFilter.Source, new PictureFilter(picture)), BackdropArea = region }).Dispose();
                    }
                }
                var pixels = painter.Draw(recorder, new RenderOptions { Background = Colors.Blue, Transform = transform });
                Assert.AreEqual(0, painter.Renderer?.MissedPlanes ?? 0, $"{isMirrored}, {place}");
                recorder.Clear();
                for (var i = 0; i < 6; i++)
                {
                    var center = transform.Transform(GetPlace(i));
                    var pixel = pixels[(int)center.Y * Width + (int)center.X];
                    Assert.AreEqual(i < 3, pixel.X > 0.5f, $"{(isMirrored ? "Mirrored" : "Turned")}, place {place}, plane {i}: {pixel}");
                }
            }
        }

        static PointF64 GetPlace(int index) => new(-24 + index % 3 * 24, index < 3 ? -14 : 14);
    }

    /// <summary>Each halving of a filter makes the error of a rounded number twice as large, so the page of a plane is found with the matrix as it is.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void APlaneInAFilterWithHugePixels_HasItsPage(PainterKind kind)
    {
        const double far = 1 << 22;
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1.0 / 64 })) // The scale gives it a page
        {
            recorder.FillRect(new(-16384, -16384, 16384, 16384), Colors.Red);
        }
        var picture = recorder.Finish();
        using (recorder.Layer(new LayerOptions { Filter = new MergeFilter(LayerFilter.Source, new OffsetFilter(new(far, far)), new PictureFilter(picture)) }))
        {
            recorder.FillRect(new(-far, -far, 8192, 8192), Colors.Blue);
        }
        for (var i = 1; i < 8; i++)
        {
            var pixels = painter.Draw(recorder, new RenderOptions { Transform = Matrix3x2F64.CreateTranslation(i / 512.0, 0) });
            Assert.AreEqual(RenderLimitKinds.LayerPixels, painter.Result.ReducedBy);
            foreach (var pixel in pixels)
            {
                Assert.IsLessThan(0.002f, Vector4.Distance(new(1, 0, 0, 1), pixel), $"{i}: {pixel}");
            }
        }
    }

    /// <summary>What is recorded in a scope with sharp edges has them, also in a layer. A finished picture keeps its own edges, in a filter as elsewhere.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APictureInASharpScope_KeepsItsOwnEdges(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        var white = Color.FromLinear(1, 1, 1);
        recorder.FillEllipse(new(4.3, 4.3, 40.6, 40.6), white);
        using (recorder.Plane(Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(200) * Matrix4x4F64.CreateTranslation(64, 24, 0)))
        {
            recorder.FillEllipse(new(-16, -16, 16, 16), white);
        }
        using (recorder.SharpEdges())
        {
            recorder.FillEllipse(new(84.3, 4.3, 120.6, 40.6), white);
        }
        var picture = recorder.Finish();
        foreach (var isBackdrop in (bool[])[false, true])
        {
            var filter = new PictureFilter(picture);
            var options = isBackdrop ? new LayerOptions { BackdropFilter = filter, BackdropArea = new RectF64(0, 0, Width, Height) } : new LayerOptions { Filter = new MergeFilter(LayerFilter.Source, filter) };
            foreach (var transform in (Matrix3x2F64[])[Matrix3x2F64.Identity, Matrix3x2F64.CreateRotation(0.1, new(64, 48))])
            {
                var actual = Draw(isLayerInScope: true);
                Check(Draw(isLayerInScope: false), actual, $"{isBackdrop}, {transform}");
                if (transform.IsIdentity)
                {
                    Assert.IsGreaterThan(40, CountMixed(actual, new(0, 0, 44, 44)));
                    Assert.IsGreaterThan(20, CountMixed(actual, new(44, 0, 82, 44)));
                    Assert.AreEqual(0, CountMixed(actual, new(82, 0, Width, Height)));
                    Assert.AreEqual(0, CountMixed(actual, new(0, 48, 44, Height)));
                }

                Vector4[] Draw(bool isLayerInScope)
                {
                    var pixels = painter.Draw(recorder =>
                    {
                        using var outer = isLayerInScope ? recorder.SharpEdges() : default;
                        using var layer = recorder.Layer(options);
                        using var inner = isLayerInScope ? default : recorder.SharpEdges();
                        recorder.FillEllipse(new(4.3, 50.3, 40.6, 90.6), white);
                        using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(200) * Matrix4x4F64.CreateTranslation(64, 72, 0));
                        recorder.FillEllipse(new(-16, -16, 16, 16), white);
                    }, new RenderOptions { Transform = transform });
                    Assert.AreEqual(0, painter.Renderer?.MissedPlanes ?? 0);
                    return pixels;
                }
            }
        }

        static int CountMixed(Vector4[] pixels, Rect32 area)
        {
            var count = 0;
            for (var y = area.Top; y < area.Bottom; y++)
            {
                for (var x = area.Left; x < area.Right; x++)
                {
                    count += pixels[y * Width + x].W is > 0.001f and < 0.999f ? 1 : 0;
                }
            }
            return count;
        }
    }

    /// <summary>A part of an image that repeats can need smaller copies of its own, also if only the picture of a step has it.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APartOfAnImageInThePicture_Repeats(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(5);
        var bitmap = Bitmap.Create(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, random, static (pixels, random) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)(i % 4 == 3 ? 255 : random.NextInt(256));
            }
        });
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, new(0, 0, 64, 64));
        var image = new PictureImage(recorder.Finish(), new(0, 0, 64, 64), new(64, 64));
        var (slot, slotOfPicture) = (new ImageSlot(new(64, 64)), new ImageSlot(new(64, 64)));
        slot.SetContent(bitmap);
        slotOfPicture.SetContent(image);
        foreach (var source in (ImageSource[])[bitmap, image, slot, slotOfPicture])
        {
            foreach (var scale in (double[])[0.23, 0.6, 1.7])
            {
                recorder.FillRect(new(4, 4, 90, 70), new ImagePattern(source)
                {
                    Source = new(11, 9, 32, 27),
                    TileX = ImageTile.Repeat,
                    TileY = ImageTile.Mirror,
                    Transform = Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateRotation(0.2),
                });
                var picture = recorder.Finish();
                foreach (var filter in (Func<LayerFilter, LayerFilter>[])[static input => new OffsetFilter(new(3, 5)) { Input = input }, static input => new BlurFilter(2) { Input = input }])
                {
                    var message = $"{source.GetType().Name}, {scale}, {filter(LayerFilter.Source)}";
                    var expected = painter.Draw(recorder =>
                    {
                        using var layer = recorder.Layer(new LayerOptions { Filter = filter(LayerFilter.Source) });
                        recorder.Draw(picture);
                    });
                    Assert.IsGreaterThan(3000, expected.Count(static pixel => pixel.W > 0.99f), message);
                    Check(expected, painter.Draw(recorder => recorder.Layer(new LayerOptions { Filter = filter(new PictureFilter(picture)) }).Dispose()), message);
                    Assert.IsTrue(painter.Result.IsComplete, $"{message}: {painter.Result}");
                }
            }
        }
    }

    /// <summary>What the picture has can be beside all pixels that are needed of it. Then it is as transparent as a fill without a color.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APictureWithNothingInARegion_IsTransparent(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 10, Height), Colors.Red);
        recorder.FillRect(new(100, 0, 110, Height), Colors.Red);
        var picture = recorder.Finish();
        var region = new RectF64(40, 20, 60, 70);
        var (empty, full) = (new PictureFilter(picture) { Region = region }, new PictureFilter(picture) { Region = new(0, 0, 50, 80) });
        var none = new FloodFilter(Colors.Red.WithAlpha(0)) { Region = region };
        Func<LayerFilter, LayerFilter>[] filters =
        [
            static input => input,
            static input => new BlurFilter(3) { Input = input },
            static input => new OffsetFilter(new(9.5, -5)) { Input = input },
            static input => new ColorMatrixFilter(new ColorMatrix([1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0.5, 0, 0, 0, 1, 0.5])) { Input = input },
            static input => new MorphologyFilter(new(3, 3)) { IsDilation = true, Input = input },
            static input => new TileFilter { Input = input },
            static input => new MergeFilter(LayerFilter.Source, input),
            static input => new MergeFilter(new FloodFilter(Colors.Gold) { Region = s_region }, input),
            static input => new BlendFilter(BlendMode.Multiply, LayerFilter.Source) { Input = input },
            static input => new DisplacementFilter(input, 20) { Input = LayerFilter.Source },
            input => new MergeFilter(input, new BlurFilter(2) { Input = full }),
        ];
        foreach (var filter in filters)
        {
            foreach (var isBackdrop in (bool[])[false, true])
            {
                foreach (var mode in (BlendMode[])[BlendMode.SourceOver, BlendMode.DestinationIn])
                {
                    foreach (var area in (Rect32[])[default, new(30, 10, 70, 50)])
                    {
                        var message = $"{filter(empty)}, {isBackdrop}, {mode}, {area}";
                        var (expected, result) = (Draw(filter(none), isBackdrop, mode, area), painter.Result);
                        Check(expected, Draw(filter(empty), isBackdrop, mode, area), message);
                        Assert.AreEqual(result, painter.Result, message);
                    }
                }
            }
        }

        Vector4[] Draw(LayerFilter filter, bool isBackdrop, BlendMode mode, Rect32 area)
        {
            recorder.Clear();
            recorder.FillRect(new(0, 0, Width, 40), Colors.SkyBlue);
            using (recorder.Layer(isBackdrop ? new LayerOptions { BackdropFilter = filter, BackdropArea = s_region } : new LayerOptions { Filter = filter, BlendMode = mode }))
            {
                recorder.FillEllipse(new(45, 25, 80, 60), Colors.Orange);
            }
            var options = new RenderOptions { Background = Colors.SeaGreen };
            return area.IsEmpty ? painter.Draw(recorder, options) : painter.DrawOver(recorder, options with { Area = new(area) });
        }
    }

    /// <summary>A font can end a frame while the picture of a step is drawn. The next frame must not show what was there by then.</summary>
    [TestMethod]
    public void AfterAnException_TheNextFrameHasItsOwnPictures()
    {
        var (renderer, recorder, bitmap) = (new BitmapRenderer(), new PictureRecorder(), new WritableBitmap(s_size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear));
        recorder.FillRect(new(60, 10, 90, 50), Colors.Blue);
        var picture = Record(recorder.Finish());
        var options = new RenderOptions { Background = Colors.White };
        renderer.Render(bitmap, picture, options);
        var expected = GetPixels();
        var count = 0;
        for (var calls = 0; ; calls++, count++)
        {
            Assert.IsLessThan(100, count);
            recorder.FillRect(new(0, 0, Width, Height), Colors.Red);
            var source = new ThrowingSource();
            recorder.DrawGlyphs(new GlyphRun(source, 20, [1], [new PointF64(10, 50)]), Colors.Black);
            var wrong = Record(recorder.Finish());
            source.CallsLeft = calls; // Only the renderer gets the exception
            try
            {
                renderer.Render(bitmap, wrong, options);
                break;
            }
            catch (NotSupportedException)
            {
            }
            renderer.Render(bitmap, picture, options);
            Check(expected, GetPixels(), $"After {calls} calls");
        }
        Assert.IsGreaterThan(0, count);

        // The first picture is complete when the second one ends the frame.
        Picture Record(Picture last)
        {
            var other = new PictureRecorder();
            other.FillRect(new(20, 20, 40, 70), Colors.Green);
            var filter = new MergeFilter(new BlurFilter(2) { Input = new PictureFilter(other.Finish()) }, new BlurFilter(3) { Input = new PictureFilter(last) });
            other.Layer(new LayerOptions { Filter = filter }).Dispose();
            return other.Finish();
        }

        Vector4[] GetPixels()
        {
            using var read = bitmap.LockRead();
            var pixels = new Vector4[Width * Height];
            for (var i = 0; i < pixels.Length; i++)
            {
                var color = MemoryMarshal.Cast<byte, Half>(read.GetRow(i / Width)).Slice(i % Width * 4, 4);
                pixels[i] = new((float)color[0], (float)color[1], (float)color[2], (float)color[3]);
            }
            return pixels;
        }
    }

    /// <summary>A part of a frame must not depend on what is beside it, also if the picture has a backdrop that reads that.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APartOfAFrame_HasTheSamePixels(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (random, recorder) = (new RandomNumbers(7), new PictureRecorder());
        for (var i = 0; i < 40; i++)
        {
            var steps = new PictureFilter(CreateScene(i));
            LayerFilter filter = (i % 4) switch
            {
                0 => steps,
                1 => new BlurFilter(4) { Input = new CropFilter(s_region) { Input = steps } },
                2 => new MergeFilter(new OffsetFilter(new(-20, 11)) { Input = steps }, LayerFilter.Source),
                _ => new DropShadowFilter(new(7, 8), 2, Colors.Black) { Input = steps },
            };
            recorder.Clear();
            using (recorder.Layer(i % 3 == 0 ? new LayerOptions { BackdropFilter = filter, BackdropArea = s_region } : new LayerOptions { Filter = filter }))
            {
                recorder.FillEllipse(new(50, 30, 90, 60), Colors.Orange);
            }
            var options = new RenderOptions { Background = Colors.SeaGreen, Transform = i % 5 == 4 ? Matrix3x2F64.CreateRotation(0.1) : Matrix3x2F64.Identity };
            var expected = painter.Draw(recorder, options);
            for (var j = 0; j < 6; j++)
            {
                var area = Rect32.FromSize((int)random.Next(0, Width - 8), (int)random.Next(0, Height - 8), (int)random.Next(1, 60), (int)random.Next(1, 50));

                // A blurred content adds up its numbers from another pixel, so the last bit of a page can differ
                Check(expected, painter.DrawOver(recorder, options with { Area = new(area) }), $"Scene {i}, {area}, {filter}", tolerance: 1f / 1024);
            }
        }
    }

    /// <summary>Each picture draws the one before it ten times. A frame ends all the same, and says that something is missing.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PicturesInEachOther_AreCounted(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10, 10, 60, 60), Colors.Red);
        var picture = recorder.Finish();
        for (var i = 0; i < 12; i++)
        {
            var step = picture;
            recorder.Layer(new LayerOptions { Filter = new MergeFilter([.. Enumerable.Range(0, 10).Select(index => new OffsetFilter(new(index, 0)) { Input = new PictureFilter(step) })]) }).Dispose();
            picture = recorder.Finish();
        }
        var watch = Stopwatch.StartNew();
        recorder.Draw(picture);
        painter.Draw(recorder);
        Assert.AreNotEqual(RenderLimitKinds.None, painter.Result.OmittedBy);
        Assert.IsLessThan(20, watch.Elapsed.TotalSeconds);
    }

    /// <summary>
    /// Without a GPU, all of the layer is missing if it has too many commands. Nothing comes after it that could find out that there are none left. With a GPU, the first
    /// shapes are drawn, and the size of its buffers decides if all of them have a place.
    /// </summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AMissingPicture_IsInTheResult(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10, 10, 11, 11), Colors.Red);
        var picture = recorder.Finish();
        for (var i = 0; i < 22; i++)
        {
            recorder.Draw(picture);
            recorder.Draw(picture);
            picture = recorder.Finish();
        }
        var pixels = painter.Draw(recorder => recorder.Layer(new LayerOptions { Filter = new PictureFilter(picture) }).Dispose());
        var isDrawn = kind != PainterKind.Cpu;
        Assert.AreEqual(isDrawn, pixels[(10 * Width) + 10] == new Vector4(1, 0, 0, 1));
        Assert.IsTrue(painter.Result.OmittedBy == RenderLimitKinds.Shapes || (isDrawn && painter.Result.OmittedBy == RenderLimitKinds.None), $"{painter.Result}");
    }

    /// <summary>The pages and the lists for its picture are the ones of the last frame.</summary>
    [TestMethod]
    [DataRow(BlurQuality.Exact)]
    [DataRow(BlurQuality.Fast)]
    public void SteadyFrames_AllocateNothing(BlurQuality quality)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var bitmapRenderer = new BitmapRenderer { MaxThreads = 1 };
        var bitmap = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new(10, 10, 60, 60), Colors.Red);
        recorder.FillRect(new(40, 30, 90, 70), Colors.Blue.WithAlpha(0.5f));
        var blur = new BlurFilter(3) { Input = new PictureFilter(recorder.Finish()), Quality = quality };
        var options = new LayerOptions { Filter = new BlendFilter(BlendMode.DestinationIn, LayerFilter.Source) { Input = blur }, BackdropFilter = new MergeFilter(LayerFilter.Source, blur), BackdropArea = s_region };
        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames));
        GpuDevice.CheckMessages();

        void DrawFrames()
        {
            for (var frame = 0; frame < 30; frame++)
            {
                recorder.Clear();
                recorder.FillRect(new(0, 0, Width, Height), Colors.White);
                using (recorder.Layer(options, [new(blur, 3 + frame % 5)]))
                {
                    recorder.FillRect(new(frame, 0, 100, 80), Colors.Gold);
                }
                target.Commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(target.Commands, target.Framebuffer, recorder, default);
                target.Commands.End();
                GpuTarget.Device.Submit(target.Commands).Wait();
                bitmapRenderer.Render(bitmap, recorder, default);
            }
        }
    }

    private sealed class ThrowingSource : GlyphSource
    {
        public int CallsLeft { get; set; } = int.MaxValue;

        public override GlyphKind GetKind(uint glyph) => Count(GlyphKind.Outline);

        public override RectF64 GetBounds(uint glyph) => Count(new RectF64(0, -1, 1, 0));

        public override bool TryGetOutline(uint glyph, PathBuilder builder)
        {
            builder.MoveTo(new(0, 0)).LineTo(new(1, 0)).LineTo(new(1, -1)).Close();
            return Count(true);
        }

        private T Count<T>(T value) => CallsLeft-- > 0 ? value : throw new NotSupportedException();
    }

    private static Picture CreateScene(int seed)
    {
        var recorder = new PictureRecorder();
        for (; ; seed += 1000)
        {
            new RandomScene(seed, s_size, 8, Parts).Record(recorder);
            var picture = recorder.Finish();
            if (!picture.Bounds.IsEmpty)
            {
                return picture;
            }
        }
    }

    private static void Check(Vector4[] expected, Vector4[] actual, string message, float tolerance = 0.002f)
    {
        var worst = Enumerable.Range(0, expected.Length).MaxBy(i => Vector4.Distance(expected[i], actual[i]));
        Assert.IsLessThan(tolerance, Vector4.Distance(expected[worst], actual[worst]), $"{message}, pixel {worst % Width}, {worst / Width}: {actual[worst]} instead of {expected[worst]}");
    }
}
