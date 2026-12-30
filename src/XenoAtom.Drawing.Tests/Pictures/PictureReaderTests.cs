using System.Diagnostics;
using XenoAtom.Drawing.Testing;
using static XenoAtom.Drawing.PictureItemKind;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors;
using Picture = XenoAtom.Drawing.Picture;

[TestClass]
public sealed class PictureReaderTests
{
    private static readonly RectF64 s_rect = new(0, 0, 70, 60);
    private static readonly RoundedRectF64 s_card = new(s_rect, 1, 2, 3, 4);
    private static readonly GeometryPath s_path = new PathBuilder().AddPolygon(new(10, 10), new(30, 20), new(20, 40)).Build();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void EmptyAndWrongItems()
    {
        Assert.IsFalse(default(PictureReader).MoveNext());
        Assert.IsFalse(Picture.Empty.Read().MoveNext());
        Assert.IsFalse(default(FilterChangeReader).MoveNext());
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = default(FilterChangeReader).Current);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = Picture.Empty.Read().Rect);

        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Red);
        var picture = recorder.Finish();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var r = picture.Read();
            r.MoveNext();
            _ = r.Stroke;
        });
        var reader = picture.Read();
        Next(ref reader, FillRect);
        Assert.IsFalse(reader.MoveNext());
        Assert.IsFalse(reader.MoveNext());
        Assert.AreEqual(None, reader.Kind);
    }

    [TestMethod]
    public void ShapesKeepTheEffectivePaintStrokeAndTransform()
    {
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(1, 2), new(2, 3), Colors.Red, Colors.Blue) { Gamut = ColorSpace.DisplayP3 };
        var move = Matrix3x2F64.CreateTranslation(2, 3);
        var stroke = new Stroke(2) { Dashes = [2, 3, 4, 5], DashOffset = -3, Cap = LineCap.Round, Join = LineJoin.Bevel };
        var builder = new PathBuilder().AddRect(s_rect);
        using (recorder.Layer(new LayerOptions { Opacity = 0.5 }, move))
        {
            recorder.Fill(builder, FillRule.EvenOdd, new Paint(gradient).MultiplyOpacity(0.5));
        }
        recorder.Stroke(builder, move, stroke, Colors.Blue);
        builder.Clear();
        recorder.FillRect(default, Colors.Red);
        var r = recorder.Finish().Read();
        Next(ref r, FillRect);
        Assert.AreEqual((s_rect, move, new Paint(gradient).MultiplyOpacity(0.25)), (r.Rect, r.Transform, r.Paint));
        Next(ref r, PictureItemKind.Stroke);
        Assert.AreEqual(stroke, r.Stroke);
        Assert.AreEqual(move.TransformBounds(s_rect), r.Path.Bounds);
        Assert.AreEqual(Matrix3x2F64.Identity, r.Transform);
        Assert.IsFalse(r.MoveNext());
    }

    [TestMethod]
    public void ClipChangesCloseOnlyTheBranchesThatEnd()
    {
        var recorder = new PictureRecorder();
        var shift = Matrix3x2F64.CreateTranslation(3, 4);
        var first = new ClipShape(s_path) { FillRule = FillRule.EvenOdd, Transform = shift };
        var second = new ClipShape(new PathBuilder().AddRect(s_rect));
        using (recorder.Clip(s_rect))
        {
            recorder.Clip(s_card).Dispose(); // No visible draw
            using (recorder.Clip([first, second], shift))
            using (recorder.ClipOut(s_path, FillRule.EvenOdd))
            {
                recorder.ClearRect(s_rect);
            }
            using (recorder.ClipOut(s_card))
            {
                recorder.FillEllipse(s_rect, Colors.Teal);
            }
        }
        var picture = recorder.Finish();
        var r = picture.Read();
        Next(ref r, ClipRect);
        Next(ref r, ClipUnion);
        Assert.AreEqual(2, r.ClipShapeCount);
        Assert.AreEqual(first with { Transform = shift * shift }, r.GetClipShape(0));
        Assert.AreEqual(s_rect, r.GetClipShape(1).Path!.Bounds);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            var reader = picture.Read();
            reader.MoveNext();
            reader.MoveNext();
            reader.GetClipShape(2);
        });
        Next(ref r, ClipPath);
        Assert.IsTrue(r.IsClipOut);
        Assert.AreSame(s_path, r.Path);
        Assert.AreEqual(FillRule.EvenOdd, r.FillRule);
        Next(ref r, ClipRect);
        Next(ref r, Layer);
        Assert.AreEqual(BlendMode.Clear, r.LayerOptions.BlendMode);
        Next(ref r, EndLayer);
        Next(ref r, EndClip);
        Next(ref r, EndClip);
        Next(ref r, EndClip);
        Next(ref r, ClipRoundedRect);
        Assert.IsTrue(r.IsClipOut);
        Assert.AreEqual(s_card, r.RoundedRect);
        Next(ref r, FillEllipse);
        Next(ref r, EndClip);
        Next(ref r, EndClip);
        Assert.IsFalse(r.MoveNext());
    }

    [TestMethod]
    public void ALayer_GivesItsSpace()
    {
        foreach (var space in (BlendSpace?[])[null, BlendSpace.Linear, BlendSpace.EncodedSrgb, BlendSpace.EncodedDisplayP3])
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { BlendSpace = space, Opacity = 0.5 }))
            {
                recorder.FillRect(s_rect, Colors.Red);
                recorder.FillRect(s_rect, Colors.Blue);
            }
            var original = recorder.Finish();
            var reader = original.Read();
            Next(ref reader, Layer);
            Assert.AreEqual(space, reader.LayerOptions.BlendSpace);
            using (recorder.Layer(reader.LayerOptions, reader.Transform))
            {
                recorder.FillRect(s_rect, Colors.Red);
                recorder.FillRect(s_rect, Colors.Blue);
            }
            Assert.IsTrue(new PictureComparer().Compare(original.Content, recorder.Finish().Content, Matrix3x2F64.Identity).IsEmpty, $"{space}");
        }
    }

    [TestMethod]
    public void DiscardedDrawsLeaveNoEffectsOnTheEmptyLayer()
    {
        var recorder = new PictureRecorder();
        var options = new LayerOptions { BlendMode = BlendMode.Clear, IsCutOnce = true, IsOpenToBackdrops = true };
        using (recorder.Layer(options))
        {
            recorder.FillRect(s_rect, new LinearGradient(new(1, 2), new(3, 4), Colors.Red, Colors.Blue));
            recorder.ClearRect(s_rect);
            recorder.DrawBackdrop(s_card, new Backdrop { Blur = 4 });
            using (recorder.Layer(new LayerOptions { Filter = new OffsetFilter(new(1, 2)) }))
            using (recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 }))
            {
                recorder.FillRect(s_rect, Colors.Gold);
            }
        }
        var original = recorder.Finish();
        Assert.AreEqual(PictureEffects.None, original.Content.GetLayer(original.Content.Commands[0]).Style.Effects);
        var reader = original.Read();
        Next(ref reader, Layer);
        recorder.Layer(reader.LayerOptions, reader.Transform).Dispose();
        Next(ref reader, EndLayer);
        Assert.IsFalse(reader.MoveNext());
        var copy = recorder.Finish();
        Assert.IsTrue(new PictureComparer().Compare(original.Content, copy.Content, Matrix3x2F64.Identity).IsEmpty);
    }

    [TestMethod]
    public void FoldingCanHideAClipWithoutChangingItsRectangle()
    {
        var recorder = new PictureRecorder();
        var hidden = new RectF64(20, 0, 30, 10);
        using (recorder.Clip(new RectF64(0, 0, 10, 10)))
        using (recorder.Layer(1))
        {
            recorder.FillRect(s_rect, Colors.Blue);
            using var clip = recorder.Clip(hidden);
            recorder.FillRect(hidden, Colors.Red);
        }
        var reader = recorder.Finish().Read();
        Next(ref reader, ClipRect);
        Next(ref reader, FillRect);
        Next(ref reader, ClipRect);
        Assert.AreEqual(hidden, reader.Rect);
    }

    [TestMethod]
    public void TransparentSupportOfADiscardedLayerDoesNotDraw()
    {
        var recorder = new PictureRecorder();
        recorder.Layer(new LayerOptions
        {
            BackdropFilter = new FloodFilter(Colors.Green),
            BackdropArea = new RectF64(0, 0, 10, 10),
            Filter = new CropFilter(new RectF64(20, 20, 30, 30)),
        }).Dispose();
        var picture = recorder.Finish();
        Assert.IsFalse(picture.Read().MoveNext());
        Assert.IsTrue(picture.ToBitmap(new(32, 32)).Pixels.SequenceEqual(Picture.Empty.ToBitmap(new(32, 32)).Pixels));
    }

    [TestMethod]
    public void AutomaticClipsAndTransparentRectanglesBelongToTheirCalls()
    {
        var recorder = new PictureRecorder();
        var shadow = new Shadow { Color = Colors.Red, Blur = 7, Offset = new(1, -3), Spread = 5, IsInner = true };
        var backdrop = new Backdrop { Blur = 6, ColorMatrix = new ColorMatrix(default, default, default, default, new(0, 1, 0, 1)) };
        var filter = new FloodFilter(Colors.Green);
        using (recorder.Clip(s_path))
        {
            recorder.DrawShadow(s_card, shadow);
            recorder.DrawShadow(s_card, shadow with { IsInner = false });
            recorder.DrawBackdrop(s_card, backdrop);
            using (recorder.Layer(new LayerOptions { BackdropFilter = filter, BackdropArea = s_card }))
            {
                recorder.FillRect(s_rect, Colors.Red);
            }
            recorder.Layer(new LayerOptions { Filter = filter }).Dispose();
        }
        var r = recorder.Finish().Read();
        Next(ref r, ClipPath);
        Next(ref r, PictureItemKind.Shadow);
        Assert.AreEqual((s_card, shadow), (r.RoundedRect, r.Shadow));
        Next(ref r, PictureItemKind.Shadow);
        Assert.AreEqual(shadow with { IsInner = false, Spread = 0, Offset = default }, r.Shadow);
        Assert.AreEqual(s_rect.Inflate(5).Offset(shadow.Offset), r.RoundedRect.Rect);
        Next(ref r, PictureItemKind.Backdrop);
        Assert.AreEqual((s_card, backdrop), (r.RoundedRect, r.Backdrop));
        Next(ref r, Layer);
        Assert.AreEqual(new LayerOptions { BackdropFilter = filter, BackdropArea = s_card }, r.LayerOptions);
        Next(ref r, EndLayer);
        Next(ref r, FillRect);
        Next(ref r, Layer);
        Assert.AreSame(filter, r.LayerOptions.Filter);
        Next(ref r, EndLayer);
        Next(ref r, EndClip);
        Assert.IsFalse(r.MoveNext());
    }

    [TestMethod]
    public void APlaneKeepsTheMatrixAfterItsProjection()
    {
        var recorder = new PictureRecorder();
        var projection = Matrix4x4F64.CreateTranslation(3, 5, 0);
        var move = Matrix3x2F64.CreateTranslation(7, 9);
        var local = Matrix3x2F64.CreateTranslation(1, 2);
        var options = new PlaneOptions { Scale = 1, IsBackHidden = true };
        var expected = s_rect.Offset(new SizeF64(11, 16));
        using (recorder.Plane(projection, options, move))
        using (recorder.SharpEdges(local))
        {
            recorder.FillRect(s_rect, Colors.Blue);
            Assert.AreEqual(expected, recorder.Bounds);
        }
        var picture = recorder.Finish();
        Assert.AreEqual(expected, picture.Bounds);
        var reader = picture.Read();
        Next(ref reader, Plane);
        Assert.AreEqual((projection, options, move), (reader.PlaneTransform, reader.PlaneOptions, reader.Transform));
        Next(ref reader, PictureItemKind.SharpEdges);
        Assert.AreEqual(local, reader.Transform);
        Next(ref reader, FillRect);
        Next(ref reader, EndSharpEdges);
        Next(ref reader, EndPlane);
        Assert.IsFalse(reader.MoveNext());
        recorder.Plane(projection, options, Matrix3x2F64.CreateScale(double.NaN));
        recorder.FillRect(s_rect, Colors.Red);
        Assert.IsTrue(recorder.Finish().IsEmpty);
    }

    [TestMethod]
    public void GainMapIsTheImageForBothCalls()
    {
        var bitmap = new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, [80, 90, 100, 255]);
        var map = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [128]);
        var channel = new GainMapChannel { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 };
        var image = new GainMapImage(bitmap, map, new GainMapMetadata { Red = channel, Green = channel, Blue = channel, AlternateHeadroom = 4 });
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, s_rect);
        recorder.FillRect(s_rect, new ImagePattern(image));
        var reader = recorder.Finish().Read();
        Next(ref reader, PictureItemKind.Image);
        Assert.AreSame(image, reader.Image);
        Next(ref reader, FillRect);
        Assert.AreSame(image, ((ImagePattern)reader.Paint.Source!).Image);
        Assert.IsFalse(reader.MoveNext());
    }

    [TestMethod]
    public void ResourceReferencesAndCopiedRuns()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Gold);
        var nested = recorder.Finish();
        var image = new PictureImage(nested, s_rect, new(70, 60));
        var slot = new ImageSlot(new(35, 30));
        var area = new Rect32(1, 2, 30, 20);
        slot.SetContent(image, area);
        Assert.AreSame(image, slot.GetContent(out var valid));
        Assert.AreEqual(area, valid);
        var pattern = new ImagePattern(slot) { TileX = ImageTile.Mirror, TileY = ImageTile.Repeat };
        var options = new ImageOptions { NineSliceCenter = s_rect, NineSlicePixelsPerUnit = 2, Filter = ImageFilter.Cubic, ReadsBesideSource = true, TintColor = Colors.Teal, Opacity = 0.5 };
        recorder.DrawImage(slot, s_rect, options);
        var font = new InventedFont().Add(2, s_path);
        var run = new GlyphRun(font, 16, [2], [new(10, 10)], [new GlyphRotation(1)], "a", [new(0, 1)]) { IsVertical = true };
        var glyphOptions = new GlyphOptions { IsExact = true, IsGray = true };
        recorder.DrawGlyphs(run, pattern, glyphOptions, Matrix3x2F64.Identity);
        recorder.DrawGlyphs(new GlyphSpan(font, 16, run.Glyphs, run.Positions, run.Rotations) { IsVertical = true }, Colors.Blue);
        recorder.Draw(nested);
        recorder.Draw(nested, 123_456_789_012, Matrix3x2F64.Identity);
        using (recorder.Layer(new LayerOptions { Filter = new PictureFilter(nested) }))
        {
            recorder.DrawImage(image, s_rect);
        }
        var picture = recorder.Finish();
        slot.SetContent(null);
        var r = picture.Read();
        Next(ref r, PictureItemKind.Image);
        Assert.AreSame(slot, r.Image);
        var full = new RectF64(0, 0, 35, 30);
        Assert.AreEqual(options with { Source = full, NineSliceCenter = full }, r.ImageOptions);
        Next(ref r, Glyphs);
        Assert.AreSame(run, r.Glyphs);
        Assert.AreEqual(glyphOptions, r.GlyphOptions);
        Assert.AreSame(pattern, r.Paint.Source);
        Next(ref r, Glyphs);
        Assert.IsTrue(r.Glyphs.IsVertical);
        Assert.IsTrue(r.Glyphs.Rotations.SequenceEqual(run.Rotations));
        Assert.AreSame(font, r.Glyphs.Source);
        Next(ref r, PictureItemKind.Picture);
        Assert.AreSame(nested, r.Picture);
        Assert.IsNull(r.MaxWork);
        Next(ref r, PictureItemKind.Picture);
        Assert.AreSame(nested, r.Picture);
        Assert.AreEqual(123_456_789_012, r.MaxWork);
        Next(ref r, Layer);
        Assert.AreSame(nested, ((PictureFilter)r.LayerOptions.Filter!).Picture);
        Next(ref r, PictureItemKind.Image);
        Assert.AreSame(image, r.Image);
        Next(ref r, EndLayer);
        Assert.IsFalse(r.MoveNext());
    }

    [TestMethod]
    public void OptionsOfAnImage_AreTheRecordedOnes()
    {
        var recorder = new PictureRecorder();
        var slot = new ImageSlot(new(35, 30));
        var source = new RectF64(0, 0, 35, 30);
        var all = new List<ImageOptions>();
        foreach (var center in (RectF64?[])[null, new RectF64(5, 6, 20, 21)])
        {
            foreach (var tint in (Color?[])[null, Colors.Teal])
            {
                foreach (var headroom in (double?[])[null, 1, 2.5])
                {
                    all.Add(new() { Source = source, NineSliceCenter = center, TintColor = tint, MaxHeadroom = headroom, ReadsBesideSource = headroom is null, Opacity = 0.5 });
                }
            }
        }
        foreach (var options in all)
        {
            recorder.DrawImage(slot, s_rect, options);
        }
        var reader = recorder.Finish().Read();
        foreach (var options in all)
        {
            Next(ref reader, PictureItemKind.Image);
            Assert.AreEqual(options, reader.ImageOptions);
        }
        Assert.IsFalse(reader.MoveNext());
    }

    [TestMethod]
    public void EffectiveChangesAreSharedAndTyped()
    {
        var blur = new BlurFilter(2) { Region = s_rect };
        var shadow = new DropShadowFilter(default, 0, Colors.Blue) { Input = blur };
        var matrix = new ColorMatrixFilter(ColorMatrix.Identity);
        var offset = new OffsetFilter(default);
        var flood = new FloodFilter(Colors.Red);
        var arithmetic = new ArithmeticFilter(0, 0, 0, 0, flood);
        var morphology = new MorphologyFilter(default);
        var noise = new NoiseFilter(default);
        var map = new DisplacementFilter(noise, 1);
        var light = LightSource.CreateSpot(new(1, 2), 3, new(4, 5), 6, 7, 8);
        var diffuse = new DiffuseLightFilter(default);
        var specular = new SpecularLightFilter(default);
        var filter = new MergeFilter(shadow, matrix, offset, arithmetic, morphology, map, diffuse);
        var below = new MergeFilter(blur, specular);
        var card = s_card.Rect.Inflate(2);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Filter = filter, BackdropFilter = below, BackdropArea = s_card },
            [new(blur, 9), new(blur, card), new(blur, 4), new(shadow, new(1, 2), 3, Colors.Gold), new(matrix, ColorMatrix.AlphaOnly),
            new(offset, new SizeF64(-0.0, 0)), new(flood, Colors.Teal), new(arithmetic, 1, 2, 3, 4), new(morphology, new SizeF64(5, 6)),
            new(noise, new SizeF64(7, 8)), new(map, -2), new(diffuse, light), new(specular, light)]))
        {
            recorder.FillRect(s_rect, Colors.Blue);
        }
        var picture = recorder.Finish();
        var reader = picture.Read();
        Next(ref reader, Layer);
        var changes = reader.ReadFilterChanges();
        var items = new List<FilterChange>();
        while (changes.MoveNext())
        {
            items.Add(changes.Current);
        }
        Assert.AreEqual(12, items.Count);
        Assert.AreSame(blur, items[0].Step);
        Assert.AreEqual(new SizeF64(4, 4), items[0].GetBlur());
        Assert.IsTrue(items[1].IsRegion);
        Assert.AreEqual(card, items[1].GetRegion());
        Assert.ThrowsExactly<InvalidOperationException>(() => items[1].GetBlur());
        Assert.AreEqual((new SizeF64(1, 2), new SizeF64(3, 3), Colors.Gold), (items[2].GetOffset(), items[2].GetBlur(), items[2].GetColor()));
        Assert.AreEqual(ColorMatrix.AlphaOnly, items[3].GetMatrix());
        Assert.IsTrue(double.IsNegative(items[4].GetOffset().Width));
        Assert.AreEqual(Colors.Teal, items[5].GetColor());
        Assert.AreEqual((1.0, 2.0, 3.0, 4.0), items[6].GetFactors());
        Assert.AreEqual(new SizeF64(5, 6), items[7].GetRadius());
        Assert.AreEqual(new SizeF64(7, 8), items[8].GetFrequency());
        Assert.AreEqual(-2.0, items[9].GetScale());
        Assert.AreEqual(light, items[10].GetLight());
        Assert.AreEqual(light, items[11].GetLight());
        Assert.AreEqual(LightSourceKind.Spot, light.Kind);
        Assert.AreEqual(light, LightSource.CreateSpot(light.Position, light.Height, light.Target, light.TargetHeight, light.Exponent, light.ConeDegrees));
        var sun = LightSource.CreateDistant(35, 20);
        Assert.AreEqual(sun, LightSource.CreateDistant(sun.AzimuthDegrees, sun.ElevationDegrees));
        var curve = ColorCurve.CreateTable(0, 0.1, 1);
        Assert.AreEqual(ColorCurveKind.Table, curve.Kind);
        Assert.AreEqual(curve, ColorCurve.CreateTable(curve.Values));
        var power = ColorCurve.CreatePower(2, 3, 4);
        Assert.AreEqual(power, ColorCurve.CreatePower(power.Factor, power.Exponent, power.Start));
        CheckAllocation(picture, 15);
    }

    [TestMethod]
    public void BranchesDeeperThanTheInlineStackReturnToTheRightDraw()
    {
        var recorder = new PictureRecorder();
        const int count = 1000;
        for (var i = 0; i < count; i++)
        {
            using var branch = recorder.SharpEdges();
            for (var depth = 1; depth < 17; depth++)
            {
                recorder.SharpEdges();
            }
            recorder.FillRect(s_rect.Offset(new SizeF64(i, 0)), Colors.Gold);
        }
        var reader = recorder.Finish().Read();
        var index = 0;
        while (reader.MoveNext())
        {
            if (reader.Kind == FillRect)
            {
                Assert.AreEqual((double)index++, reader.Rect.Left);
            }
        }
        Assert.AreEqual(count, index);
    }

    [TestMethod]
    public void SpacesUseTheClipsOfEachChildAndKeepTheProjection()
    {
        var space = Matrix3x2F64.CreateTranslation(5, 6);
        var projection = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(300);
        var move = Matrix3x2F64.CreateTranslation(3, 4);
        var options = new PlaneOptions { Scale = 1.25, IsBackHidden = true };
        var recorder = new PictureRecorder();
        using (recorder.Space(space))
        {
            using (recorder.Clip(s_rect))
            {
                recorder.FillRect(s_rect, Colors.Gold);
                using (recorder.ClipOut(s_path))
                {
                    recorder.FillEllipse(s_rect, Colors.Blue);
                }
            }
            using (recorder.Clip(s_card, move))
            using (recorder.Plane(projection, options, move))
            {
                recorder.FillRect(s_rect, Colors.Red);
            }
            using (recorder.Clip(s_path, FillRule.EvenOdd))
            {
                recorder.FillRect(s_rect, Colors.Green);
            }
        }
        var picture = recorder.Finish();
        var r = picture.Read();
        Next(ref r, Space);
        Assert.AreEqual(space, r.Transform);
        Next(ref r, ClipRect);
        Assert.AreEqual(s_rect, r.Rect);
        Next(ref r, FillRect);
        Next(ref r, ClipPath);
        Assert.IsTrue(r.IsClipOut);
        Next(ref r, FillEllipse);
        Next(ref r, EndClip);
        Next(ref r, EndClip);
        Next(ref r, ClipRoundedRect);
        Assert.AreEqual((s_card, move), (r.RoundedRect, r.Transform));
        Next(ref r, Plane);
        Assert.AreEqual(projection * (Matrix4x4F64)move, r.PlaneTransform);
        Assert.AreEqual(Matrix3x2F64.Identity, r.Transform);
        Assert.AreEqual(options, r.PlaneOptions);
        Next(ref r, FillRect);
        Next(ref r, EndPlane);
        Next(ref r, EndClip);
        Next(ref r, ClipPath);
        Assert.AreSame(s_path, r.Path);
        Assert.AreEqual(FillRule.EvenOdd, r.FillRule);
        Next(ref r, FillRect);
        Next(ref r, EndClip);
        Next(ref r, EndSpace);
        Assert.IsFalse(r.MoveNext());
        CheckAllocation(picture, 16);
    }

    [TestMethod]
    public void DeepSpacesResumeTheEnclosingRunWithoutAllocation()
    {
        const int depth = 32;
        var recorder = new PictureRecorder();
        for (var i = 0; i < depth; i++)
        {
            recorder.Space();
            recorder.Clip(s_rect);
            recorder.Mark(i);
        }
        recorder.FillRect(s_rect, Colors.Red);
        var picture = recorder.Finish();
        CheckAllocation(picture, 6 * depth + 1);
        var r = picture.Read();
        for (var i = 0; i < depth; i++)
        {
            Next(ref r, Space);
            Assert.IsTrue(r.MoveNext());
            Assert.AreEqual((PictureItemKind.Mark, i), (r.Kind, r.MarkId));
            Next(ref r, ClipRect);
        }
        Next(ref r, FillRect);
        for (var i = depth - 1; i >= 0; i--)
        {
            Next(ref r, EndClip);
            Assert.IsTrue(r.MoveNext());
            Assert.AreEqual((PictureItemKind.EndMark, i), (r.Kind, r.MarkId));
            Next(ref r, EndSpace);
        }
        Assert.IsFalse(r.MoveNext());
    }

    [TestMethod]
    [DataRow("clips")]
    [DataRow("layers")]
    [DataRow("siblings")]
    [DataRow("wide")]
    [DataRow("gaps")]
    [DataRow("empty gaps")]
    public void DeepScopes(string kind)
    {
        const int count = 10_000;
        var recorder = new PictureRecorder();
        var depth = kind == "wide" ? 20 : count;
        var expected = 2 * depth;
        for (var i = 0; i < depth; i++)
        {
            if (kind is "layers" or "wide")
            {
                recorder.Layer(new LayerOptions { IsCutOnce = true });
            }
            else
            {
                if (kind is "gaps" or "empty gaps")
                {
                    using var side = recorder.Clip(new RectF64(0, 0, 2, 2));
                    if (kind == "gaps")
                    {
                        recorder.FillRect(s_rect, Colors.Blue);
                        expected += 3;
                    }
                }
                recorder.Clip(s_rect);
            }
        }
        if (kind == "wide")
        {
            for (var i = 0; i < count; i++)
            {
                using var layer = recorder.Layer(0.5);
                recorder.FillRect(s_rect, Colors.Red);
                recorder.FillEllipse(s_rect, Colors.Blue);
                expected += 4;
            }
        }
        else if (kind == "siblings")
        {
            for (var i = 0; i < count; i++)
            {
                using var clip = recorder.Clip(i % 2 == 0 ? s_card : new RoundedRectF64(s_rect, 3));
                recorder.FillRect(s_rect, Colors.Red);
                expected += 3;
            }
        }
        else
        {
            recorder.FillRect(s_rect, Colors.Red);
            expected++;
            if (kind == "layers")
            {
                recorder.FillRect(s_rect, Colors.Blue); // Keep the innermost layer.
                expected++;
            }
        }
        var picture = recorder.Finish();
        CheckAllocation(picture, expected);
        var start = Stopwatch.GetTimestamp();
        var rounds = kind == "empty gaps" ? 3 : 50;
        for (var i = 0; i < rounds; i++)
        {
            Assert.AreEqual(expected, Count(picture));
        }
        TestContext.WriteLine(FormattableString.Invariant($"{kind} {Stopwatch.GetElapsedTime(start).TotalMilliseconds / rounds:F4} ms per read"));
    }

    private static void CheckAllocation(Picture picture, int expected)
    {
        Assert.AreEqual(expected, Count(picture));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var actual = Count(picture);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(expected, actual);
        Assert.AreEqual(0L, bytes);
    }

    private static int Count(Picture picture)
    {
        var r = picture.Read();
        var count = 0;
        while (r.MoveNext())
        {
            count++;
            if (r.Kind == Layer)
            {
                foreach (var change in r.ReadFilterChanges())
                {
                    if (change.Step is not null)
                    {
                        count++;
                    }
                }
            }
        }
        return count;
    }

    [TestMethod]
    public void PictureIsComplete_ReflectsDepthLimitInPicturesAndFilters()
    {
        Assert.IsTrue(Picture.Empty.IsComplete);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Red);
        var picture = recorder.Finish();
        Assert.IsTrue(picture.IsComplete);

        for (var i = 1; i < Picture.MaxDepth; i++)
        {
            recorder.Draw(picture);
            picture = recorder.Finish();
            Assert.IsTrue(picture.IsComplete, $"Depth {i + 1}");
        }

        recorder.Draw(picture);
        var dropped = recorder.Finish();
        Assert.IsFalse(dropped.IsComplete);

        recorder.Draw(dropped);
        Assert.IsFalse(recorder.Finish().IsComplete);

        using (recorder.Layer(new LayerOptions { Filter = new PictureFilter(picture) }))
        {
            recorder.FillRect(s_rect, Colors.Blue);
        }
        Assert.IsFalse(recorder.Finish().IsComplete);

        using (recorder.Layer(new LayerOptions { Filter = new PictureFilter(dropped) }))
        {
            recorder.FillRect(s_rect, Colors.Blue);
        }
        Assert.IsFalse(recorder.Finish().IsComplete);
    }

    private static void Next(ref PictureReader reader, PictureItemKind kind)
    {
        Assert.IsTrue(reader.MoveNext());
        Assert.AreEqual(kind, reader.Kind);
        Assert.IsFalse(reader.CanSkip);
    }
}
