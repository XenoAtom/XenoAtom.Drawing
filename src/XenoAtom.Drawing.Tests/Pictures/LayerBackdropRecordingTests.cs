// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests what a picture has of a <see cref="LayerOptions.BackdropFilter"/>. <c>LayerBackdropRenderingTests</c> compares the pixels.</summary>
[TestClass]
public sealed class LayerBackdropRecordingTests
{
    private static readonly RectF64 s_rect = new(10, 20, 110, 70);
    private static readonly RoundedRectF64 s_area = new(new(0, 0, 200, 100), 8);
    private static readonly BlurFilter s_blur = new(4);

    [TestMethod]
    public void AGroup_HasItsBackdropAsTheFirstCommand()
    {
        var picture = Record(new() { BackdropFilter = s_blur, BackdropArea = s_area, IsCutOnce = true });
        var content = picture.Content;
        Assert.AreEqual("Layer", GetKinds(content));
        ref readonly var layer = ref content.GetLayer(content.Commands[0]);
        Assert.AreEqual("BackdropOfLayer, Rect", GetKinds(content.GetContent(layer)));
        Assert.IsTrue(content.TryGetBackdropOfLayer(layer, out var backdrop));
        Assert.AreEqual(s_area.Rect, content.GetRect(backdrop.Shape));
        var graph = content.GetFilterGraph(content.GetBackdrop(backdrop.Shape), out var numbers);
        Assert.AreSame(s_blur.Graph, graph);
        CollectionAssert.AreEqual((double[])[4, 4], numbers.ToArray());
        Assert.AreEqual(s_area.Rect, picture.Bounds);
    }

    /// <summary>Most panels need no picture of their own. Then the backdrop is drawn over what it has read, and the content over that.</summary>
    [TestMethod]
    public void ALayerThatIsNoGroup_IsNotThere()
    {
        var recorder = new PictureRecorder();
        var matrix = Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(5, 6);
        var inner = Matrix3x2F64.CreateRotation(0.3);
        foreach (var transform in (Matrix3x2F64[])[Matrix3x2F64.Identity, matrix])
        {
            using (recorder.Clip(new RectF64(0, 0, 400, 300)))
            using (recorder.Layer(new LayerOptions { BackdropFilter = s_blur, BackdropArea = s_area }, transform))
            {
                recorder.FillRect(s_rect, Colors.Red);
                recorder.FillRect(s_rect, Colors.Gold, inner);
                using var clip = recorder.Clip(new RectF64(20, 30, 40, 50), inner);
                recorder.FillEllipse(s_rect, Colors.Teal);
            }
            var picture = recorder.Finish();
            var content = picture.Content;
            Assert.AreEqual("Backdrop, Rect, Rect, Ellipse", GetKinds(content));
            Matrix3x2F64[] expected = [transform, transform, inner * transform, transform];
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], GetTransform(content, content.Commands[i].Transform), $"Command {i}");
            }

            // The first clip is around the layer, and the other ones are in it.
            Matrix3x2F64[] ofClips = [Matrix3x2F64.Identity, transform, inner * transform];
            CollectionAssert.AreEqual(ofClips, content.Clips.ToArray().Select(clip => GetTransform(picture.Content, clip.Transform)).ToArray());
            Assert.AreEqual(1, content.Clips[content.Commands[1].Clip - 1].Parent + 1);
            Assert.AreEqual(RectF64.Intersect(transform.TransformBounds(s_area.Rect), new(0, 0, 400, 300)), content.Clips[content.Commands[0].Clip - 1].Bounds);
            Assert.AreEqual(RectF64.Intersect(RectF64.Union(transform.TransformBounds(s_area.Rect), (inner * transform).TransformBounds(s_rect)), new(0, 0, 400, 300)), picture.Bounds);
        }

        static Matrix3x2F64 GetTransform(in PictureContent content, int index) => index == 0 ? Matrix3x2F64.Identity : content.Transforms[index - 1];
    }

    [TestMethod]
    public void AnOptionOfAGroup_KeepsTheLayer()
    {
        foreach (var options in (LayerOptions[])[new() { Opacity = 0.5 }, new() { Blur = 3 }, new() { Filter = s_blur }, new() { BlendMode = BlendMode.Multiply }, new() { IsCutOnce = true }, new() { ColorMatrix = ColorMatrix.CreateSepia(1) }])
        {
            var content = Record(options with { BackdropFilter = s_blur, BackdropArea = s_area }).Content;
            Assert.AreEqual("Layer", GetKinds(content), $"{options}");
            Assert.AreEqual("BackdropOfLayer, Rect", GetKinds(content.GetContent(content.GetLayer(content.Commands[0]))));
        }
    }

    [TestMethod]
    public void Effects_SayThatTheLayerReadsWhatIsBelow()
    {
        // The mode of a layer around it has to know that, and a renderer has to keep what is below.
        const PictureEffects backdrop = PictureEffects.HasBackdrop | PictureEffects.HasBlurredBackdrop | PictureEffects.Blends;
        var colors = new ColorMatrixFilter(ColorMatrix.CreateInversion(1));
        foreach (var isGroup in (bool[])[false, true])
        {
            Assert.AreEqual(backdrop, Record(new() { BackdropFilter = s_blur, BackdropArea = s_area, IsCutOnce = isGroup }).Content.Effects & backdrop);
            Assert.AreEqual(backdrop & ~PictureEffects.HasBlurredBackdrop, Record(new() { BackdropFilter = colors, BackdropArea = s_area, IsCutOnce = isGroup }).Content.Effects & backdrop);
        }

        // The blur of the layer reads the backdrop beside a pixel.
        Assert.AreEqual(backdrop, Record(new() { BackdropFilter = colors, BackdropArea = s_area, Blur = 2 }).Content.Effects & backdrop);
        Assert.AreEqual(PictureEffects.None, Record(new() { IsCutOnce = true }).Content.Effects & backdrop);

        // In a layer around it, nobody else sees it. A renderer still has to find it there for a part of a frame.
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Opacity = 0.5 }))
        {
            recorder.Draw(Record(new() { BackdropFilter = s_blur, BackdropArea = s_area }));
        }
        Assert.AreEqual(PictureEffects.HasBlurredBackdrop, recorder.Finish().Content.Effects & backdrop);
    }

    [TestMethod]
    public void WithoutAnArea_ItIsAnError()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Red);
        foreach (var filter in (LayerFilter[])[s_blur, LayerFilter.Source])
        {
            Assert.AreEqual("options", Assert.ThrowsExactly<ArgumentException>(() => recorder.Layer(new LayerOptions { BackdropFilter = filter })).ParamName);
            Assert.AreEqual("options", Assert.ThrowsExactly<ArgumentException>(() => recorder.Layer(new LayerOptions { BackdropFilter = filter }, Matrix3x2F64.Identity)).ParamName);
        }
        Assert.AreEqual("Rect", GetKinds(recorder.Finish().Content)); // It has not started a layer

        // An area alone has no effect.
        Assert.AreEqual("Rect", GetKinds(Record(new() { BackdropArea = s_area }).Content));
    }

    [TestMethod]
    public void AnEmptyArea_HasNoBackdrop()
    {
        foreach (var area in (RoundedRectF64[])[default, new(new(10, 10, 10, 50), 0), new(new(double.NaN, 0, 10, 50), 0)])
        {
            Assert.AreEqual("Rect", GetKinds(Record(new() { BackdropFilter = s_blur, BackdropArea = area }).Content), $"{area}");
            var content = Record(new() { BackdropFilter = s_blur, BackdropArea = area, Opacity = 0.5, Blur = 1 }).Content;
            Assert.AreEqual("Rect", GetKinds(content.GetContent(content.GetLayer(content.Commands[0]))), $"{area}");
        }
    }

    [TestMethod]
    public void TheSourceAsABackdrop_IsAGroup()
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BackdropFilter = LayerFilter.Source, BackdropArea = s_area }))
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillEllipse(s_rect, Colors.Gold);
        }
        var picture = recorder.Finish();
        Assert.AreEqual("Layer", GetKinds(picture.Content));
        Assert.AreEqual("Rect, Ellipse", GetKinds(picture.Content.GetContent(picture.Content.GetLayer(picture.Content.Commands[0]))));
        Assert.AreEqual(s_rect, picture.Bounds);
    }

    [TestMethod]
    public void AChange_CountsForBothGraphs()
    {
        var shadow = new DropShadowFilter(new(1, 2), 3, Colors.Teal) { Input = s_blur };
        var options = new LayerOptions { BackdropFilter = shadow, BackdropArea = s_area, Filter = s_blur };
        Check(Record(options), [4, 4], [4, 4, 1, 2, 3, 3]);
        Check(Record(options, new FilterChange(s_blur, 9)), [9, 9], [9, 9, 1, 2, 3, 3]);
        Check(Record(options, new FilterChange(s_blur, 9), new FilterChange(shadow, new(7, 8), 5, Colors.Red), new FilterChange(s_blur, 6)), [6, 6], [6, 6, 7, 8, 5, 5]);

        var recorder = new PictureRecorder();
        foreach (var filters in (LayerOptions[])[options, options with { Filter = null }, options with { BackdropFilter = LayerFilter.Source }])
        {
            Assert.AreEqual("changes", Assert.ThrowsExactly<ArgumentException>(() => recorder.Layer(filters, [new(new BlurFilter(4), 9)])).ParamName);
        }
        Assert.AreEqual((0, 0), (recorder.Content.Numbers.Length, recorder.Content.Objects.Length));

        static void Check(Picture picture, double[] ofLayer, double[] ofBackdrop)
        {
            var content = picture.Content;
            ref readonly var layer = ref content.GetLayer(content.Commands[0]);
            content.GetFilterGraph(layer.Style.Filter, out var numbers);
            CollectionAssert.AreEqual(ofLayer, numbers.ToArray());
            Assert.IsTrue(content.TryGetBackdropOfLayer(layer, out var backdrop));
            content.GetFilterGraph(content.GetBackdrop(backdrop.Shape), out var numbersBelow);
            CollectionAssert.AreEqual(ofBackdrop, numbersBelow[..ofBackdrop.Length].ToArray());
        }
    }

    [TestMethod]
    public void NumbersThatAreNotFinite_DrawNothingOfTheLayer()
    {
        foreach (var wrong in (double[])[double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            var options = new LayerOptions { BackdropFilter = s_blur, BackdropArea = s_area };
            foreach (var picture in (Picture[])[
                Record(options, new FilterChange(s_blur, wrong)), Record(options with { BackdropFilter = new BlurFilter(wrong) }), Record(options with { Filter = new BlurFilter(wrong) }),
                Record(options with { Blur = wrong }), Record(options with { BackdropFilter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(wrong)), IsCutOnce = true })])
            {
                Assert.AreEqual("", GetKinds(picture.Content));
                Assert.IsTrue(picture.Bounds.IsEmpty);
            }
        }
    }

    [TestMethod]
    public void Bounds_HaveTheAreaAndTheReachOfTheLayer()
    {
        const double reach = 0.5 * 3.5 * 6;
        Assert.AreEqual(s_area.Rect.Inflate(reach), Record(new() { BackdropFilter = s_blur, BackdropArea = s_area, Blur = 6 }).Bounds);
        Assert.AreEqual(s_area.Rect.Offset(new(50, 0)), Record(new() { BackdropFilter = s_blur, BackdropArea = new(s_area.Rect.Offset(new(50, 0)), 0), Opacity = 0.5 }, hasShape: false).Bounds);
        Assert.AreEqual(RectF64.Union(s_rect, s_rect.Offset(new(500, 0))), Record(new() { BackdropFilter = s_blur, BackdropArea = new(s_rect.Offset(new(500, 0)), 0) }).Bounds);
    }

    [TestMethod]
    public void Options_CompareTheirBackdrop()
    {
        var options = new LayerOptions { BackdropFilter = s_blur, BackdropArea = s_area };
        Assert.AreEqual(options, new LayerOptions { BackdropFilter = s_blur, BackdropArea = s_area });
        Assert.AreEqual(options.GetHashCode(), new LayerOptions { BackdropFilter = s_blur, BackdropArea = s_area }.GetHashCode());
        foreach (var other in (LayerOptions[])[options with { BackdropFilter = null }, options with { BackdropFilter = new BlurFilter(4) }, options with { BackdropArea = null }, options with { BackdropArea = s_rect }])
        {
            Assert.AreNotEqual(options, other);
        }
    }

    [TestMethod]
    public void Frames_AllocateNothing()
    {
        var recorder = new PictureRecorder();
        Assert.AreEqual(0, AllocatedBytes.Count(() => Draw(3), () => Draw(20)));

        void Draw(int count)
        {
            for (var i = 0; i < count; i++)
            {
                recorder.Clear();
                using (recorder.Layer(new LayerOptions { BackdropFilter = s_blur, BackdropArea = s_area, Opacity = 0.5 }, [new(s_blur, i)]))
                {
                    recorder.FillRect(s_rect, Colors.Red);
                }
                using var layer = recorder.Layer(new LayerOptions { BackdropFilter = s_blur, BackdropArea = s_area }, Matrix3x2F64.CreateTranslation(i, 0), [new(s_blur, i)]);
                recorder.FillRect(s_rect, Colors.Red);
            }
        }
    }

    private static Picture Record(LayerOptions options, params ReadOnlySpan<FilterChange> changes) => Record(options, hasShape: true, changes);

    private static Picture Record(LayerOptions options, bool hasShape, params ReadOnlySpan<FilterChange> changes)
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(options, changes))
        {
            if (hasShape)
            {
                recorder.FillRect(s_rect, Colors.Red);
            }
        }
        return recorder.Finish();
    }

    private static string GetKinds(in PictureContent content) => string.Join(", ", content.Commands.ToArray().Select(static command => command.Kind));
}
