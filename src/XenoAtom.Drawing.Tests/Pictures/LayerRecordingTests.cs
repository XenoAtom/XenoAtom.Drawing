using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

[TestClass]
public sealed class LayerRecordingTests
{
    private static readonly RectF64 s_rect = new(10, 20, 110, 70);
    private static readonly GlyphRun s_glyphs = new(new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 500, 1000)).Build()), 10, [1, 1], [new(0, 20), new(5, 20)]);

    [TestMethod]
    public void Options_ChangeNothingByDefault()
    {
        Assert.AreEqual(1, default(LayerOptions).Opacity);
        Assert.AreEqual(1, new LayerOptions().Opacity);
        Assert.AreEqual(0, new LayerOptions { Opacity = 0 }.Opacity);
        Assert.IsFalse(default(LayerOptions).IsSeamless);
        Assert.IsFalse(default(LayerOptions).IsCutOnce);
        Assert.AreEqual(BlendMode.SourceOver, default(LayerOptions).BlendMode);
        Assert.AreEqual(1, new LayerOptions { IsSeamless = true }.Opacity);
        Assert.IsNull(default(LayerOptions).BlendSpace);
        Assert.AreNotEqual(default, new LayerOptions { BlendSpace = BlendSpace.Linear });
        Assert.AreNotEqual(new LayerOptions { BlendSpace = BlendSpace.EncodedSrgb }, new LayerOptions { BlendSpace = BlendSpace.Linear });
        Assert.AreEqual(new LayerOptions { BlendSpace = BlendSpace.EncodedSrgb }, new LayerOptions { BlendSpace = BlendSpace.EncodedSrgb });
    }

    [TestMethod]
    public void ALayer_KeepsItsCommandsApart()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 5, 5), Colors.Black);
        using (recorder.Clip(new RectF64(0, 0, 100, 100)))
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(s_rect, Colors.Red);
            using (recorder.Clip(new RectF64(0, 0, 50, 50)))
            {
                recorder.FillRect(s_rect, Colors.Blue);
            }
        }
        recorder.FillRect(s_rect, Colors.Lime);
        Assert.AreEqual(new RectF64(0, 0, 110, 70), recorder.Bounds);

        var content = recorder.Finish().Content;
        Assert.AreEqual("Rect, Layer, Rect", GetKinds(content));
        CollectionAssert.AreEqual(new[] { 0, 1, 0 }, Array.ConvertAll(content.Commands.ToArray(), command => command.Clip));
        Assert.AreEqual(1, content.Clips.Length);

        ref readonly var layer = ref content.GetLayer(content.Commands[1]);
        Assert.AreEqual((0.5f, s_rect), (content.Commands[1].Opacity, layer.Bounds));
        var inner = content.GetContent(layer);
        Assert.AreEqual("Rect, Rect", GetKinds(inner));
        Assert.AreEqual((0, 1), (inner.Commands[0].Clip, inner.Commands[1].Clip));
        Assert.AreEqual((0, new RectF64(0, 0, 50, 50)), (inner.GetClip(1).Parent, inner.GetClip(1).Bounds));
        Assert.AreEqual(s_rect, inner.GetRect(inner.Commands[1].Shape));
    }

    [TestMethod]
    [DataRow(1f)]
    [DataRow(2f)]
    [DataRow(float.PositiveInfinity)]
    public void ALayerThatChangesNothing_IsNotRecorded(float opacity)
    {
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(0, 0, 60, 60)))
        {
            using (recorder.Layer(opacity))
            using (recorder.Layer(default(LayerOptions)))
            {
                recorder.FillRect(s_rect, Colors.Red);
                recorder.FillRect(s_rect, Colors.Blue);
            }
            recorder.FillRect(s_rect, Colors.Lime);
        }
        Assert.AreEqual("Rect, Rect, Rect", GetKinds(recorder.Content));
        Assert.AreEqual(new RectF64(10, 20, 60, 60), recorder.Bounds);
        Assert.AreEqual(1, recorder.Content.Commands[2].Clip);
    }

    [TestMethod]
    public void ALayerThatIsCutOnce_StaysIfItHasSeveralShapes()
    {
        var options = new LayerOptions { IsCutOnce = true };
        Assert.AreEqual("Layer, Rect", GetKinds(Record(recorder =>
        {
            using (recorder.Layer(options))
            {
                recorder.FillRect(s_rect, Colors.Red);
                recorder.FillRect(s_rect, Colors.Blue);
            }
            recorder.FillRect(s_rect, Colors.Lime);
        }).Content));

        // The one in it is not cut by a clip, but this can come later: a picture can be drawn in one. What is around it is no group because of it.
        var picture = Record(recorder =>
        {
            using var outer = recorder.Layer(1);
            using var layer = recorder.Layer(options);
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRect(s_rect, Colors.Blue);
        });
        Assert.AreEqual("Layer", GetKinds(picture.Content));
        Assert.AreEqual(PictureEffects.None, picture.Content.Effects);
        Assert.AreEqual("Rect, Rect", GetKinds(picture.Content.GetContent(picture.Content.GetLayer(picture.Content.Commands[0]))));

        // One shape is cut once in any case, and nothing is cut in an empty one.
        Assert.AreEqual("Rect", GetKinds(Record(recorder =>
        {
            using var layer = recorder.Layer(options);
            recorder.FillRect(s_rect, Colors.Red);
        }).Content));
        Assert.AreEqual("", GetKinds(Record(recorder => recorder.Layer(options).Dispose()).Content));
    }

    [TestMethod]
    public void ALayerWithAMatrix_KeepsItsShapesInItsSpace()
    {
        // The layer stays although nothing else is special about it, so that the shapes keep their numbers wherever it goes.
        var matrix = Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(100, 50);
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(0, 0, 300, 100)))
        using (recorder.Layer(default, matrix))
        {
            recorder.FillRect(s_rect, Colors.Red);
            using var clip = recorder.Clip(new RectF64(0, 0, 50, 50));
            recorder.FillRect(s_rect, Colors.Blue, Matrix3x2F64.CreateTranslation(5, 0));
            Assert.AreEqual(new RectF64(120, 90, 300, 100), recorder.Bounds);
        }
        Assert.AreEqual(new RectF64(120, 90, 300, 100), recorder.Bounds);

        var content = recorder.Finish().Content;
        Assert.AreEqual("Layer", GetKinds(content));
        Assert.AreEqual((1f, 1, matrix), (content.Commands[0].Opacity, content.Commands[0].Clip, content.GetTransform(content.Commands[0].Transform)));
        Assert.IsTrue(content.IsOnlyMoved(content.Commands[0]));
        ref readonly var layer = ref content.GetLayer(content.Commands[0]);
        Assert.AreEqual(s_rect, layer.Bounds);
        var inner = content.GetContent(layer);
        Assert.AreEqual("Rect, Rect", GetKinds(inner));
        Assert.AreEqual((0, new RectF64(0, 0, 50, 50)), (inner.Commands[0].Transform, inner.GetClip(inner.Commands[1].Clip).Bounds));
        Assert.AreEqual(Matrix3x2F64.CreateTranslation(5, 0), inner.GetTransform(inner.Commands[1].Transform));

        // The identity is no matrix, and a layer with an effect does not only move.
        Assert.AreEqual("Rect, Rect", GetKinds(RecordTwo(default, Matrix3x2F64.Identity)));
        Assert.IsFalse(IsOnlyMoved(new() { Opacity = 0.5 }));
        Assert.IsFalse(IsOnlyMoved(new() { IsCutOnce = true }));
        Assert.IsFalse(IsOnlyMoved(new() { Blur = 1 }));

        bool IsOnlyMoved(LayerOptions options)
        {
            var content = RecordTwo(options, matrix);
            Assert.AreEqual("Layer", GetKinds(content));
            return content.IsOnlyMoved(content.Commands[0]);
        }

        static PictureContent RecordTwo(LayerOptions options, Matrix3x2F64 matrix) => Record(recorder =>
        {
            using var layer = recorder.Layer(options, matrix);
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRect(s_rect, Colors.Blue);
        }).Content;
    }

    [TestMethod]
    public void ASingleShape_GetsTheMatrixOfItsLayer()
    {
        var (first, second, third) = (Matrix3x2F64.CreateRotation(0.5), Matrix3x2F64.CreateScale(2, 3), Matrix3x2F64.CreateTranslation(100, 50));
        var content = Record(recorder =>
        {
            using (recorder.Clip(new RectF64(-1000, -1000, 1000, 1000)))
            using (recorder.Layer(new LayerOptions { Opacity = 0.5 }, third))
            using (recorder.Layer(new LayerOptions { Opacity = 0.5 }, second))
            {
                recorder.FillRect(s_rect, Colors.Red, first);
            }
            using (recorder.Layer(default, third))
            {
                recorder.FillRect(s_rect, Colors.Red);
            }
        }).Content;
        Assert.AreEqual("Rect, Rect", GetKinds(content));
        Assert.AreEqual((0.25f, 1), (content.Commands[0].Color.A, content.Commands[0].Clip));
        Assert.AreEqual(first * second * third, content.GetTransform(content.Commands[0].Transform));
        Assert.AreEqual((1f, 0, third), (content.Commands[1].Color.A, content.Commands[1].Clip, content.GetTransform(content.Commands[1].Transform)));
    }

    [TestMethod]
    public void ALayerWithoutAUsableMatrix_IsNotDrawn()
    {
        var recorder = new PictureRecorder();
        Matrix3x2F64[] matrices =
        [
            new(double.NaN, 0, 0, 1, 0, 0), new(1, 0, 0, 1, double.PositiveInfinity, 0), new(double.NegativeInfinity, 0, 0, 1, 0, 0), new(1e300, 0, 0, 1e300, 1e308, 0),
            default, Matrix3x2F64.CreateScale(0, 1),
        ];
        foreach (var (matrix, mode, count) in from a in matrices from b in new[] { BlendMode.SourceOver, BlendMode.Clear } from c in new[] { 1, 2 } select (a, b, c))
        {
            recorder.Layer(new LayerOptions { BlendMode = mode }, matrix);
            for (var i = 0; i < count; i++)
            {
                recorder.FillRect(new(1e10, 1e10, 2e10, 2e10), Colors.Red);
            }

            // A mode that also changes the pixels around the layer does this for any finite matrix, as with an empty layer.
            var isEmpty = mode == BlendMode.SourceOver || !matrix.IsFinite;
            Assert.IsTrue(recorder.Bounds.IsEmpty, $"{matrix}: {recorder.Bounds}");
            Assert.AreEqual(isEmpty ? "" : "Layer", GetKinds(recorder.Content), $"{matrix}, {mode}, {count}");
            Assert.AreEqual(isEmpty, recorder.Finish().IsEmpty, $"{matrix}, {mode}, {count}");
        }
    }

    [TestMethod]
    public void AMatrixThatFillsWhatIsEmpty_ReachesTheClipAroundTheLayer()
    {
        // The clip has other numbers in the space of the layer. Without a way back to it, there is no pixel either.
        var fill = new LayerOptions { ColorMatrix = new ColorMatrix(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f)) };
        var clip = new RectF64(100, 100, 300, 200);
        Assert.AreEqual(clip, Fill(Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(1000, 50)).Bounds);
        Assert.AreEqual(clip, Fill(Matrix3x2F64.CreateRotation(1)).Bounds);
        Assert.IsTrue(Fill(Matrix3x2F64.CreateScale(1, 0)).IsEmpty);

        Picture Fill(Matrix3x2F64 matrix) => Record(recorder =>
        {
            recorder.Clip(clip);
            recorder.Layer(fill, matrix);
        });
    }

    [TestMethod]
    public void ASeamlessLayer_IsRecorded()
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { IsSeamless = true, Opacity = 2 }))
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRect(s_rect, Colors.Blue);
            Assert.IsTrue(recorder.Content.GetLayer(recorder.Content.Commands[0]).Style.IsSeamless);
        }
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRect(s_rect, Colors.Blue);
        }

        // A single shape has no other one to join.
        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        var content = recorder.Finish().Content;
        Assert.AreEqual("Layer, Layer, Rect", GetKinds(content));
        Assert.AreEqual((1f, true), (content.Commands[0].Opacity, content.GetLayer(content.Commands[0]).Style.IsSeamless));
        Assert.IsFalse(content.GetLayer(content.Commands[1]).Style.IsSeamless);
    }

    [TestMethod]
    public void AMode_IsRecordedWithItsEffects()
    {
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            var picture = Record(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                recorder.FillRect(s_rect, Colors.Red);
            });
            if (mode is BlendMode.SourceOver or BlendMode.Destination)
            {
                // The one is a shape without its layer, and the other one changes nothing.
                Assert.AreEqual((mode == BlendMode.SourceOver ? "Rect" : "", PictureEffects.None), (GetKinds(picture.Content), picture.Effects), $"{mode}");
                continue;
            }
            var hasContent = mode != BlendMode.Clear;
            Assert.AreEqual("Layer", GetKinds(picture.Content), $"{mode}");
            Assert.AreEqual(mode.GetEffects(), picture.Effects, $"{mode}");
            Assert.AreEqual(hasContent ? s_rect : default, picture.Bounds, $"{mode}");
            ref readonly var layer = ref picture.Content.GetLayer(picture.Content.Commands[0]);
            Assert.AreEqual((mode, hasContent ? "Rect" : ""), (layer.Style.BlendMode, GetKinds(picture.Content.GetContent(layer))), $"{mode}");

            // A picture does the same as its commands, and a layer around it hides what it does.
            Assert.AreEqual(mode.GetEffects(), Record(recorder => recorder.Draw(picture)).Effects, $"{mode}");
            var group = Record(recorder =>
            {
                using var layer = recorder.Layer(1);
                recorder.Draw(picture);
            });
            Assert.AreEqual((hasContent ? "Layer" : "", PictureEffects.None), (GetKinds(group.Content), group.Effects), $"{mode}"); // An empty group stays empty
        }
    }

    [TestMethod]
    public void SlowChanges_AreKnownInEachLayerAroundThem()
    {
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        Check(true, recorder => recorder.FillRect(s_rect, gradient));
        Check(true, recorder => recorder.DrawShadow(s_rect, new Shadow { Color = Colors.Black, Blur = 10 }));
        Check(true, recorder => recorder.DrawBackdrop(s_rect, new Backdrop { Blur = 10 }));
        Check(true, recorder => DrawInLayer(recorder, new() { Blur = 10 }));
        Check(false, recorder => recorder.FillRect(s_rect, Colors.Red));
        Check(false, recorder => recorder.DrawShadow(s_rect, new Shadow { Color = Colors.Black }));
        Check(false, recorder => recorder.DrawBackdrop(s_rect, new Backdrop { ColorMatrix = ColorMatrix.LuminanceToAlpha }));
        Check(false, recorder => DrawInLayer(recorder, new() { ColorMatrix = ColorMatrix.LuminanceToAlpha }));

        static void DrawInLayer(PictureRecorder recorder, LayerOptions options)
        {
            using var layer = recorder.Layer(options);
            recorder.FillRect(s_rect, Colors.Red);
        }

        static void Check(bool expected, Action<PictureRecorder> draw)
        {
            foreach (var options in (LayerOptions[])[default, new() { Opacity = 0.5f }, new() { BlendMode = BlendMode.Multiply }, new() { IsSeamless = true }, new() { IsCutOnce = true }, new() { ColorMatrix = ColorMatrix.LuminanceToAlpha }])
            {
                var recorder = new PictureRecorder();
                var outer = recorder.Layer(0.5f);
                var layer = recorder.Layer(options);
                recorder.Draw(Record(draw));
                recorder.FillRect(s_rect, Colors.Red);
                Assert.AreEqual(expected, HasSlowChanges(recorder.Content.Effects), "Open");
                layer.Dispose();
                recorder.FillRect(s_rect, Colors.Red);
                outer.Dispose();
                var content = recorder.Content;
                Assert.AreEqual(expected, HasSlowChanges(content.Effects), "Finished");
                Assert.AreEqual(expected, HasSlowChanges(content.GetLayer(content.Commands[0]).Style.Effects), "In the layer");
            }
        }

        static bool HasSlowChanges(PictureEffects effects) => (effects & PictureEffects.HasSlowChanges) != 0;
    }

    [TestMethod]
    [DataRow((BlendMode)(-1))]
    [DataRow((BlendMode)28)]
    [DataRow((BlendMode)int.MaxValue)]
    public void AModeThatDoesNotExist_IsSourceOver(BlendMode mode) => Assert.AreEqual("Rect", GetKinds(Record(recorder =>
    {
        using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
        recorder.FillRect(s_rect, Colors.Red);
    }).Content));

    [TestMethod]
    [DataRow(BlendSpace.Linear, BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb, BlendSpace.EncodedSrgb)]
    [DataRow(BlendSpace.EncodedDisplayP3, BlendSpace.EncodedDisplayP3)]
    [DataRow((BlendSpace)77, BlendSpace.Linear)]
    [DataRow((BlendSpace)(-1), BlendSpace.Linear)]
    public void ASpace_IsRecorded(BlendSpace space, BlendSpace expected)
    {
        // The recorder does not know what is mixed around the layer. So it stays, unless it has nothing to mix.
        var content = Record(recorder => DrawTwo(recorder, new() { BlendSpace = space })).Content;
        Assert.AreEqual("Layer", GetKinds(content));
        var style = content.GetLayer(content.Commands[0]).Style;
        Assert.AreEqual(expected, style.BlendSpace);
        foreach (var around in Enum.GetValues<BlendSpace>())
        {
            Assert.AreEqual(around == expected, style.HasSpaceOf(around));
            Assert.AreEqual(around == expected, content.IsOnlyMoved(content.Commands[0], around));
        }
        Assert.IsFalse(content.IsOnlyMoved(content.Commands[0]));

        content = Record(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { BlendSpace = space, Opacity = 0.5 });
            recorder.FillRect(s_rect, Colors.Red);
        }).Content;
        Assert.AreEqual("Rect", GetKinds(content));
        Assert.AreEqual(0.5f, content.Commands[0].Color.A, 1e-6f);
        Assert.AreEqual("", GetKinds(Record(recorder => recorder.Layer(new LayerOptions { BlendSpace = space }).Dispose()).Content));

        // An empty one with a mode only clears, so its space is no difference between two pictures.
        content = Record(recorder => recorder.Layer(new LayerOptions { BlendSpace = space, BlendMode = BlendMode.Clear }).Dispose()).Content;
        Assert.IsNull(content.GetLayer(content.Commands[0]).Style.BlendSpace);
    }

    [TestMethod]
    public void ALayerWithASpace_CanBeOpen()
    {
        // Only a renderer knows whether the space is another one than the one around the layer, which closes it.
        foreach (var space in (BlendSpace?[])[null, BlendSpace.Linear, BlendSpace.EncodedSrgb])
        {
            var content = Record(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { BlendSpace = space, IsOpenToBackdrops = true, IsCutOnce = true });
                recorder.FillRect(s_rect, Colors.Red);
                recorder.DrawBackdrop(new(s_rect, 5), new Backdrop { Blur = 4 });
            }).Content;
            Assert.IsTrue(content.GetLayer(content.Commands[0]).Style.IsOpen);
        }
    }

    [TestMethod]
    public void ALayerWithASpaceAndOnlyABackdrop_IsOnlyMovedInThisSpace()
    {
        var content = Record(recorder => recorder.Layer(new LayerOptions { BlendSpace = BlendSpace.Linear, BackdropFilter = new BlurFilter(4), BackdropArea = new(s_rect, 5) }).Dispose()).Content;
        Assert.AreEqual("Layer", GetKinds(content));
        Assert.IsTrue(content.IsOnlyMoved(content.Commands[0], BlendSpace.Linear));
        Assert.IsFalse(content.IsOnlyMoved(content.Commands[0], BlendSpace.EncodedSrgb));
    }

    [TestMethod]
    public void ASingleShape_NeedsNoSpace()
    {
        // With a mode, the layer stays. Its shape is mixed directly then, which a conversion would prevent.
        var options = new LayerOptions { BlendSpace = BlendSpace.EncodedSrgb, BlendMode = BlendMode.Multiply };
        var content = Record(recorder => DrawOne(recorder, options, Colors.Red)).Content;
        Assert.AreEqual("Layer", GetKinds(content));
        Assert.IsNull(content.GetLayer(content.Commands[0]).Style.BlendSpace);

        // A gradient that repeats within a pixel is mixed there.
        foreach (var spread in Enum.GetValues<GradientSpread>())
        {
            foreach (var mode in (BlendMode[])[BlendMode.SourceOver, BlendMode.Multiply])
            {
                Check(new LinearGradient(new(0, 0), new(5, 0), Colors.Black, Colors.White) { Spread = spread }, mode, spread != GradientSpread.Pad);
                Check(new RadialGradient(new(0, 0), 5, Colors.Black, Colors.White) { Spread = spread }, mode, spread != GradientSpread.Pad);
                Check(new SweepGradient(new(0, 0), 0, 1, [new(0, Colors.Black), new(1, Colors.White)]) { Spread = spread }, mode, false); // It has no mean
            }
        }

        void Check(Gradient gradient, BlendMode mode, bool hasSpace)
        {
            var content = Record(recorder => DrawOne(recorder, options with { BlendMode = mode }, gradient)).Content;
            Assert.AreEqual(hasSpace || mode != BlendMode.SourceOver ? "Layer" : "Rect", GetKinds(content), $"{gradient}, {mode}");
            Assert.AreEqual(hasSpace, content.Commands[0].Kind == PictureCommandKind.Layer && content.GetLayer(content.Commands[0]).Style.BlendSpace is not null, $"{gradient}, {mode}");
        }

        static void DrawOne(PictureRecorder recorder, LayerOptions options, Paint paint)
        {
            using var layer = recorder.Layer(options);
            recorder.FillRect(s_rect, paint);
        }
    }

    private static void DrawTwo(PictureRecorder recorder, LayerOptions options)
    {
        using var layer = recorder.Layer(options);
        recorder.FillRect(s_rect, Colors.Red);
        recorder.FillRect(s_rect, Colors.Blue.WithAlpha(0.5f));
    }

    [TestMethod]
    public void AnEmptyLayer_IsRecordedIfItChangesSomething()
    {
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            var expected = mode.ReachesOut() ? "Layer" : "";
            Assert.AreEqual(expected, GetKinds(Record(recorder => recorder.Layer(new LayerOptions { BlendMode = mode }).Dispose()).Content), $"{mode}");

            // Nobody sees its content, but it is there. What would change its pixels has none.
            var hidden = Record(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { BlendMode = mode, Opacity = 0, ColorMatrix = ColorMatrix.LuminanceToAlpha, Blur = 8 });
                recorder.FillRect(s_rect, Colors.Red);
            });
            Assert.AreEqual(expected, GetKinds(hidden.Content), $"{mode}");
            Assert.AreEqual(0, hidden.Content.Numbers.Length, $"{mode}");
            if (expected != "")
            {
                Assert.AreEqual(default, hidden.Content.GetLayer(hidden.Content.Commands[0]).Style.Filter, $"{mode}");
            }
            Assert.IsTrue(hidden.Bounds.IsEmpty, $"{mode}");
            Assert.AreEqual(expected == "", hidden == Picture.Empty, $"{mode}");
            Assert.AreEqual(expected == "" ? "" : "Picture", GetKinds(Record(recorder => recorder.Draw(hidden)).Content), $"{mode}");

            // Nothing can change in an empty clip.
            Assert.AreEqual("", GetKinds(Record(recorder =>
            {
                using var clip = recorder.Clip(RectF64.Empty);
                recorder.Layer(new LayerOptions { BlendMode = mode }).Dispose();
                recorder.Draw(hidden);
            }).Content), $"{mode}");
        }
    }

    [TestMethod]
    public void ALayerAroundAMode_IsAGroup()
    {
        // The mode only sees what is in the layer around it, so this must stay, also if it has no opacity. The next one has nothing to hide.
        var content = Record(recorder =>
        {
            using (recorder.Layer(1))
            {
                recorder.FillRect(s_rect, Colors.Red);
                using var inner = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply });
                recorder.FillRect(s_rect, Colors.Blue);
                recorder.FillRect(s_rect, Colors.Lime);
            }
            using (recorder.Layer(1))
            {
                recorder.FillRect(s_rect, Colors.Red);
                using var inner = recorder.Layer(0.5f);
                recorder.FillRect(s_rect, Colors.Blue);
                recorder.FillRect(s_rect, Colors.Lime);
            }
        }).Content;
        Assert.AreEqual("Layer, Rect, Layer", GetKinds(content));
        Assert.AreEqual(PictureEffects.None, content.Effects);
        ref readonly var layer = ref content.GetLayer(content.Commands[0]);
        Assert.AreEqual(PictureEffects.Blends | PictureEffects.HasModes, layer.Style.Effects);
        Assert.AreEqual("Rect, Layer", GetKinds(content.GetContent(layer)));
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(-1f)]
    [DataRow(1e-40f)]
    [DataRow(float.NaN)]
    [DataRow(float.NegativeInfinity)]
    public void ALayerThatNobodySees_IsNotRecorded(float opacity)
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(opacity))
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRect(s_rect, Colors.Blue);

            // A frame while the layer is open does not have it either.
            Assert.IsTrue(recorder.Content.Commands.IsEmpty);
        }
        using (recorder.Layer(0.5f))
        {
        }
        using (recorder.Clip(new RectF64(500, 500, 600, 600)))
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRect(s_rect, Colors.Blue);
        }
        Assert.IsTrue(recorder.IsEmpty);
        Assert.IsTrue(recorder.Bounds.IsEmpty);
        Assert.AreSame(Picture.Empty, recorder.Finish());
    }

    [TestMethod]
    [DataRow("opacity")]
    [DataRow("clip")]
    [DataRow("mode")]
    [DataRow("faint")]
    public void ADiscardedLayer_LeavesNothingBehind(string reason)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Red);
        var deep = recorder.Finish();
        for (var depth = 1; depth < Picture.MaxDepth - 1; depth++)
        {
            recorder.Draw(deep);
            deep = recorder.Finish();
        }

        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        recorder.FillRect(s_rect, gradient);
        using (recorder.Clip(reason == "clip" ? new(5000, 5000, 5100, 5100) : new RectF64(-1000, -1000, 1000, 1000)))
        using (recorder.Layer(new LayerOptions
        {
            Opacity = reason switch { "opacity" => 0, "faint" => 1e-30f, _ => 0.5f },
            BlendMode = reason == "mode" ? BlendMode.Destination : BlendMode.SourceOver,
            ColorMatrix = reason == "faint" ? null : ColorMatrix.LuminanceToAlpha, // With a matrix, its only shape does not get its opacity
        }))
        {
            if (reason == "faint")
            {
                recorder.FillRect(new(0, 0, 500, 500), new Paint(new LinearGradient(new(0, 0), new(50, 0), Colors.Red, Colors.Blue)).MultiplyOpacity(1e-20f));
            }
            else
            {
                recorder.DrawImage(new WritableBitmap(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new RectF64(0, 0, 4, 4));
                recorder.StrokeRect(new(0, 0, 500, 500), new Stroke(3), Colors.Red, Matrix3x2F64.CreateScale(2));
                using (recorder.Layer(0.5f))
                {
                    recorder.Draw(deep);
                    recorder.FillEllipse(s_rect, new LinearGradient(new(0, 0), new(50, 0), Colors.Red, Colors.Blue));
                }
            }
        }
        recorder.FillEllipse(s_rect, gradient);
        Assert.AreEqual(s_rect, recorder.Bounds);

        var picture = recorder.Finish();
        Assert.AreEqual(1, picture.Depth);
        Assert.IsFalse(picture.HasImages);
        Assert.IsFalse(picture.HasLiveImages);
        CollectionAssert.AreEqual((object[])[gradient], picture.Content.Objects.ToArray());
        Assert.AreEqual(12, picture.Content.Numbers.Length); // Two shapes and the clip
        Assert.AreEqual(0, picture.Content.Transforms.Length);
        Assert.AreEqual(0, picture.Content.Strokes.Length);
        Assert.IsNull(picture.Content.Layers);

        // With the depth of the layer, this would be too deep.
        recorder.Draw(picture);
        Assert.IsFalse(recorder.IsEmpty);
    }

    [TestMethod]
    [DataRow("image")]
    [DataRow("nine parts")]
    [DataRow("pattern")]
    [DataRow("layer")]
    [DataRow("picture")]
    public void AnImageAnywhere_IsKnown(string place)
    {
        var bitmap = Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (_, _) => { });
        foreach (var (image, isLive) in new (ImageSource, bool)[] { (bitmap, false), (new WritableBitmap(bitmap), true) })
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_rect, new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue));
            Assert.AreEqual((false, false), (recorder.Content.HasImages, recorder.Content.HasLiveImages));
            using (place == "layer" ? recorder.Layer(0.5f) : default)
            {
                recorder.FillRect(s_rect, Colors.Red);
                if (place == "pattern")
                {
                    recorder.FillEllipse(s_rect, new ImagePattern(image));
                }
                else
                {
                    recorder.DrawImage(image, s_rect, new() { NineSliceCenter = place == "nine parts" ? new(1, 1, 3, 3) : null });
                }
            }
            if (place == "picture")
            {
                recorder.Draw(recorder.Finish());
            }
            Assert.AreEqual((true, isLive), (recorder.Content.HasImages, recorder.Content.HasLiveImages));
            var picture = recorder.Finish();
            Assert.AreEqual((true, isLive), (picture.HasImages, picture.HasLiveImages));
            Assert.AreEqual((false, false), (recorder.Content.HasImages, recorder.Content.HasLiveImages));
        }
    }

    [TestMethod]
    public void ASingleShape_GetsTheOpacity()
    {
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        using (recorder.Clip(new RectF64(0, 0, 60, 60)))
        {
            using (recorder.Layer(0.5f))
            using (recorder.Layer(0.5f))
            {
                recorder.FillEllipse(s_rect, Colors.Red.WithAlpha(0.8f));
            }
            using (recorder.Layer(0.25f))
            using (recorder.Layer(1))
            {
                recorder.FillRect(s_rect, gradient);
            }
        }
        var commands = recorder.Content.Commands;
        Assert.AreEqual("Ellipse, Rect", GetKinds(recorder.Content));
        Assert.AreEqual(0.2f, commands[0].Color.A, 1e-6f);
        Assert.IsTrue(commands[1].HasSource);
        Assert.AreEqual(0.25f, commands[1].Opacity);
        Assert.AreSame(gradient, recorder.Content.GetSource(commands[1]));
        Assert.AreEqual((1, 1), (commands[0].Clip, commands[1].Clip));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASingleShape_KeepsTheClipsOfItsLayer(bool hasMatrix)
    {
        var matrix = hasMatrix ? Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(10, 20) : Matrix3x2F64.Identity;
        var moved = Matrix3x2F64.CreateTranslation(3, 4);
        var content = Record(recorder =>
        {
            using var outer = recorder.Clip(new RectF64(0, 0, 70, 1000));
            using (recorder.Layer(new LayerOptions { Opacity = 0.5, IsCutOnce = true }, matrix))
            using (recorder.Clip(new RoundedRectF64(s_rect, 5), moved))
            using (recorder.ClipOut(new RectF64(15, 25, 20, 30)))
            {
                recorder.FillRect(s_rect, Colors.Red, moved);
            }
            using (recorder.Layer(new LayerOptions { Opacity = 0.5 }, matrix))
            using (recorder.ClipOut(default(RectF64)))
            {
                recorder.FillRect(s_rect, Colors.Blue);
            }
        }).Content;
        Assert.AreEqual("Rect, Rect", GetKinds(content));
        ref readonly var command = ref content.Commands[0];
        Assert.AreEqual((0.5f, moved * matrix), (command.Color.A, content.GetTransform(command.Transform)));

        // The clips around the shape, from the inner one to the outer one
        var hole = content.GetClip(command.Clip);
        var rounded = content.GetClip(hole.Parent);
        Assert.AreEqual((PictureClipKind.Outside, PictureCommandKind.Rect, matrix), (hole.Kind, hole.ShapeKind, content.GetTransform(hole.Transform)));
        Assert.AreEqual((PictureClipKind.Inside, PictureCommandKind.UniformRoundedRect, moved * matrix), (rounded.Kind, rounded.ShapeKind, content.GetTransform(rounded.Transform)));
        Assert.AreEqual(1, rounded.Parent);
        Assert.AreEqual(RectF64.Intersect((moved * matrix).TransformBounds(s_rect), new(0, 0, 70, 1000)), rounded.Bounds);
        Assert.AreEqual(rounded.Bounds, hole.Bounds);

        // One that hides nothing does not stay.
        Assert.AreEqual((1, 3), (content.Commands[1].Clip, content.Clips.Length));
    }

    [TestMethod]
    public void WhatCanOverlap_NeedsItsLayer()
    {
        var picture = Record(recorder => recorder.FillRect(s_rect, Colors.Red));
        Check("Layer", recorder => recorder.DrawGlyphs(s_glyphs, Colors.Red));
        Check("Layer", recorder => recorder.Draw(picture));
        Check("Rect", recorder => recorder.FillRect(s_rect, Colors.Red));

        static void Check(string expected, Action<PictureRecorder> draw) => Assert.AreEqual(expected, GetKinds(Record(recorder =>
        {
            using var layer = recorder.Layer(0.5f);
            draw(recorder);
        }).Content));
    }

    [TestMethod]
    public void Scopes_EndWhatIsInThem()
    {
        var recorder = new PictureRecorder();
        var outerClip = recorder.Clip(new RectF64(0, 0, 100, 100));
        var outer = recorder.Layer(0.5f);
        AddTwo();
        var clip = recorder.Clip(new RectF64(0, 0, 90, 90));
        var inner = recorder.Layer(0.25f);
        AddTwo();

        // The clip in the outer layer ends the inner one.
        clip.Dispose();
        AddTwo();
        inner.Dispose();
        clip.Dispose();
        AddTwo();
        Assert.AreEqual("Layer", GetKinds(recorder.Content));

        // The clip around the outer layer ends it.
        outerClip.Dispose();
        outer.Dispose();
        recorder.FillRect(s_rect, Colors.Lime);
        inner.Dispose();
        default(RecordingScope).Dispose();
        recorder.FillRect(s_rect, Colors.Lime);

        var content = recorder.Finish().Content;
        Assert.AreEqual("Layer, Rect, Rect", GetKinds(content));
        CollectionAssert.AreEqual(new[] { 1, 0, 0 }, Array.ConvertAll(content.Commands.ToArray(), command => command.Clip));
        content = content.GetContent(content.GetLayer(content.Commands[0]));
        Assert.AreEqual("Rect, Rect, Layer, Rect, Rect, Rect, Rect", GetKinds(content));
        CollectionAssert.AreEqual(new[] { 0, 0, 1, 0, 0, 0, 0 }, Array.ConvertAll(content.Commands.ToArray(), command => command.Clip));
        content = content.GetContent(content.GetLayer(content.Commands[2]));
        Assert.AreEqual("Rect, Rect", GetKinds(content));

        void AddTwo()
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRect(s_rect, Colors.Blue);
        }
    }

    [TestMethod]
    public void AScope_OfAnEarlierPicture_EndsNothing()
    {
        var recorder = new PictureRecorder();
        var old = recorder.Layer(0.5f);
        recorder.FillRect(s_rect, Colors.Red);
        recorder.Clear();
        Assert.IsTrue(recorder.IsEmpty);
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(s_rect, Colors.Red);
            old.Dispose();
            recorder.FillRect(s_rect, Colors.Red);
        }
        Assert.AreEqual("Layer", GetKinds(recorder.Content));
    }

    [TestMethod]
    public void OptionsWithoutTheNameOfTheirType_AreNoNumber()
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(new() { Opacity = 0.25 }))
        using (recorder.Layer(default))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        Assert.AreEqual(0.25f, recorder.Content.Commands[0].Opacity);
    }

    [TestMethod]
    public void OpenLayersWithoutContent_AreAsEmptyAsTheirPicture()
    {
        var recorder = new PictureRecorder();
        BlendMode[] modes = [BlendMode.SourceOver, BlendMode.Clear, BlendMode.SourceIn];
        RectF64?[] clips = [null, RectF64.Empty, s_rect];
        foreach (var (outer, outerClip, inner, innerClip) in from a in modes from b in clips from c in modes from d in clips select (a, b, c, d))
        {
            Open(outer, outerClip);
            Open(inner, innerClip);
            var isEmpty = recorder.IsEmpty;
            Assert.AreEqual(recorder.Finish().IsEmpty, isEmpty, $"{outer} in {outerClip}, {inner} in {innerClip}");
        }

        void Open(BlendMode mode, RectF64? clip)
        {
            if (clip is { } rect)
            {
                recorder.Clip(rect);
            }
            recorder.Layer(new LayerOptions { BlendMode = mode });
        }
    }

    [TestMethod]
    public void AnOpenLayer_CountsIfItsModeNeedsNoContent()
    {
        var recorder = new PictureRecorder();
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            using (recorder.Layer(new LayerOptions { BlendMode = mode }))
            {
                Assert.AreEqual(!mode.ReachesOut(), recorder.IsEmpty, $"{mode}");
                using (recorder.Layer(0.5))
                {
                    Assert.AreEqual(!mode.ReachesOut(), recorder.IsEmpty, $"{mode}");
                }
            }
            Assert.AreEqual(!mode.ReachesOut(), recorder.IsEmpty, $"{mode}");
            recorder.Clear();
        }
    }

    [TestMethod]
    public void OpenLayers_AreInTheContentAsIfTheyEnded()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 5, 5), Colors.Black);
        recorder.Clip(new RectF64(0, 0, 100, 60));
        recorder.Layer(0.5f);
        Assert.IsFalse(recorder.IsEmpty);
        Assert.AreEqual(new RectF64(0, 0, 5, 5), recorder.Bounds);
        recorder.FillRect(s_rect, Colors.Red);
        using (recorder.Layer(0.25f))
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillRect(s_rect, Colors.Lime);
        }
        recorder.Layer(0.75f);
        recorder.FillRect(new(50, 30, 200, 40), Colors.Red);
        recorder.FillRect(new(50, 30, 200, 40), Colors.Blue);

        // The frames change nothing, however many there are.
        for (var i = 0; i < 3; i++)
        {
            Assert.AreEqual(new RectF64(0, 0, 100, 60), recorder.Bounds);
            CheckContent(recorder.Content);
        }
        CheckContent(recorder.Finish().Content);
        Assert.IsTrue(recorder.IsEmpty);

        static void CheckContent(PictureContent content)
        {
            Assert.AreEqual("Rect, Layer", GetKinds(content));
            Assert.AreEqual(1, content.Commands[1].Clip);
            Assert.AreEqual(0.5f, content.Commands[1].Opacity);
            content = content.GetContent(content.GetLayer(content.Commands[1]));
            Assert.AreEqual("Rect, Layer, Layer", GetKinds(content));
            Assert.AreEqual(0.25f, content.Commands[1].Opacity);
            ref readonly var inner = ref content.GetLayer(content.Commands[2]);
            Assert.AreEqual((0.75f, new RectF64(50, 30, 200, 40)), (content.Commands[2].Opacity, inner.Bounds));
            Assert.AreEqual("Rect, Rect", GetKinds(content.GetContent(inner)));
        }
    }

    [TestMethod]
    public void RandomScopes_GiveTheSameAsATree()
    {
        // The recorder gets its calls in any order, and a simple model with a stack says what each shape is in.
        var random = new RandomNumbers(1);
        for (var i = 0; i < 300; i++)
        {
            var recorder = new PictureRecorder();
            var open = new List<(RecordingScope Scope, int Id, float Opacity, int Offset)>();
            var ended = new List<RecordingScope>();
            var (shapes, expected) = (0, new List<string>());
            for (var step = random.NextInt(60); step >= 0; step--)
            {
                switch (random.NextInt(5))
                {
                    case 0:
                        open.Add((recorder.Clip(new RectF64(0, 0, 1000, 1000 + open.Count)), 0, 1, 0));
                        break;
                    case 1:
                        var opacity = random.NextInt(4) == 0 ? 1 : (float)random.Next(0.5, 0.9);
                        var offset = random.NextInt(2) * random.NextInt(10);
                        open.Add((recorder.Layer(new LayerOptions { Opacity = opacity }, Matrix3x2F64.CreateTranslation(0, offset)), step + 1, opacity, offset));
                        break;
                    case 2 when open.Count > 0:
                        var index = open.Count - 1 - random.NextInt(Math.Min(open.Count, 3));
                        open[index].Scope.Dispose();
                        ended.AddRange(open.Skip(index).Select(item => item.Scope));
                        open.RemoveRange(index, open.Count - index);
                        break;
                    case 3 when ended.Count > 0:
                        ended[random.NextInt(ended.Count)].Dispose();
                        break;
                    default:
                        // What is in a layer with this shape: the product of the opacities, how many clips there are, and where the shape is.
                        recorder.FillRect(new(shapes++, 0, 1000, 1), Colors.Red);
                        expected.Add($"{open.Aggregate(1f, (product, item) => product * item.Opacity):F3} {open.Count(item => item.Id == 0)} {open.Sum(item => item.Offset)}");
                        break;
                }
                if (step % 7 == 0)
                {
                    CheckShapes(recorder.Content, expected);
                }
            }
            CheckShapes(recorder.Finish().Content, expected);
        }

        static void CheckShapes(PictureContent content, List<string> expected)
        {
            var actual = new List<string>();
            AddShapes(content, 1, 0, Matrix3x2F64.Identity, actual);
            CollectionAssert.AreEqual(expected, actual);
        }

        static void AddShapes(PictureContent content, float opacity, int clips, Matrix3x2F64 matrix, List<string> result)
        {
            foreach (ref readonly var command in content.Commands)
            {
                var transform = content.GetTransform(command.Transform) * matrix;
                var count = clips;
                for (var clip = command.Clip; clip != 0; clip = content.GetClip(clip).Parent)
                {
                    count += content.GetClip(clip).Kind == PictureClipKind.None ? 0 : 1;
                }
                if (command.Kind == PictureCommandKind.Layer)
                {
                    AddShapes(content.GetContent(content.GetLayer(command)), opacity * command.Opacity, count, transform, result);
                }
                else
                {
                    Assert.AreEqual(result.Count, content.GetRect(command.Shape).Left);
                    result.Add($"{opacity * command.Opacity:F3} {count} {transform.M32}");
                }
            }
        }
    }

    [TestMethod]
    public void Bounds_HaveRoomForSmallText()
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(0.5f))
        {
            recorder.DrawGlyphs(s_glyphs, Colors.Red);
        }
        var picture = recorder.Finish();
        Assert.IsTrue(picture.OuterBounds.Contains(picture.Bounds));
        Assert.AreNotEqual(picture.Bounds, picture.OuterBounds);
        Assert.AreEqual(picture.OuterBounds, picture.Content.GetLayer(picture.Content.Commands[0]).Bounds);
    }

    [TestMethod]
    public void APicture_DoesNotChangeWithItsRecorder()
    {
        var recorder = new PictureRecorder();
        var picture = Draw(0.5f, Colors.Red);
        Draw(0.25f, Colors.Blue);
        var content = picture.Content;
        Assert.AreEqual(0.5f, content.Commands[0].Opacity);
        Assert.AreEqual(Colors.Red, content.GetContent(content.GetLayer(content.Commands[0])).Commands[0].Color);
        Assert.IsNull(Record(recorder => recorder.FillRect(s_rect, Colors.Red)).Content.Layers);

        Picture Draw(float opacity, Color color)
        {
            using (recorder.Layer(opacity))
            {
                recorder.FillRect(s_rect, color);
                recorder.FillRect(s_rect, color);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void Recording_AllocatesNothing_OnceWarm()
    {
        var recorder = new PictureRecorder();
        Draw(3);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Draw(100);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Draw(int count)
        {
            for (var i = 0; i < count; i++)
            {
                recorder.Clear();
                for (var j = 0; j < 20; j++)
                {
                    using var layer = recorder.Layer(0.5f);
                    recorder.FillRect(s_rect, Colors.Red);
                    using var inner = recorder.Layer(new LayerOptions { Opacity = 0.5f }, Matrix3x2F64.CreateTranslation(i, j));
                    recorder.FillRect(s_rect, Colors.Red);
                    recorder.FillRect(s_rect, Colors.Red);
                    Assert.IsFalse(recorder.Content.Commands.IsEmpty);
                }
            }
        }
    }

    [TestMethod]
    public void Example_OfTheDocs()
    {
        // The code of site/docs/layers.md. Change both together.
        var recorder = new PictureRecorder();
        using (recorder.Layer(0.5))
        {
            recorder.FillEllipse(new RectF64(0, 0, 100, 100), Colors.Red);
            recorder.FillRect(new RectF64(50, 50, 150, 150), Colors.Blue);
        }
        Assert.AreEqual(new RectF64(0, 0, 150, 150), recorder.Bounds);
        Assert.AreEqual("Layer", GetKinds(recorder.Content));

        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            recorder.Fill(new PathBuilder().AddPolygon(new(0, 0), new(70, 0), new(30, 100), new(0, 100)).Build(), Colors.Teal);
            recorder.Fill(new PathBuilder().AddPolygon(new(70, 0), new(100, 0), new(100, 100), new(30, 100)).Build(), Colors.Orange);
        }
        Assert.AreEqual("Layer, Layer", GetKinds(recorder.Content));

        var list = recorder.Finish();
        recorder.FillRect(new RectF64(0, 0, 200, 100), Colors.Gold);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
        {
            recorder.FillEllipse(new RectF64(20, 20, 120, 80), Colors.LightSkyBlue);
        }
        using (recorder.Clip(new RectF64(0, 0, 200, 300)))
        using (recorder.Layer(1))
        {
            recorder.Draw(list);
            using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn }))
            {
                recorder.FillRect(new RectF64(0, 0, 200, 300), new LinearGradient(new(0, 250), new(0, 300), Colors.Black, Colors.Transparent));
            }
        }
        Assert.AreEqual("Rect, Layer, Layer", GetKinds(recorder.Content));
    }

    private static string GetKinds(PictureContent content) => string.Join(", ", content.Commands.ToArray().Select(command => command.Kind));

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }
}
