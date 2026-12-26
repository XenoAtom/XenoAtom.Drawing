// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests what a picture has of a <see cref="LayerOptions.Filter"/>. <c>FilterGraphRenderingTests</c> compares the pixels.</summary>
[TestClass]
public sealed class FilterGraphRecordingTests
{
    private static readonly RectF64 s_rect = new(10, 20, 110, 70);

    [TestMethod]
    public void AStep_HasWhatItsConstructorSays()
    {
        var blur = new BlurFilter(8);
        Assert.AreEqual((new SizeF64(8, 8), null, LayerFilter.Source), (blur.Blur, blur.Space, blur.Input));
        Assert.AreEqual(new SizeF64(3, 0), new BlurFilter(new SizeF64(3, 0)).Blur);
        var gray = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { Input = blur, Space = BlendSpace.EncodedSrgb };
        Assert.AreEqual((ColorMatrix.CreateGrayscale(1), BlendSpace.EncodedSrgb, (LayerFilter)blur), (gray.Matrix, gray.Space, gray.Input));
        var shadow = new DropShadowFilter(new(1, 2), 3, Colors.Teal) { Input = gray };
        Assert.AreEqual((new SizeF64(1, 2), new SizeF64(3, 3), Colors.Teal, (LayerFilter)gray), (shadow.Offset, shadow.Blur, shadow.Color, shadow.Input));
        Assert.ThrowsExactly<ArgumentNullException>(() => new BlurFilter(1) { Input = null! });
    }

    [TestMethod]
    public void AGraph_HasItsStepsInOrder()
    {
        var blur = new BlurFilter(new SizeF64(8, 4)) { Space = (BlendSpace)77, Edges = ImageTile.Mirror };
        var gray = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { Input = blur, Space = BlendSpace.EncodedSrgb };
        var shadow = new DropShadowFilter(new(1, 2), 3, Colors.Teal) { Input = gray };
        var graph = shadow.Graph;
        Assert.AreSame(graph, shadow.Graph);
        FilterNode[] expected =
        [
            new(FilterNodeKind.Source, null, 0, 0, ImageTile.None), new(FilterNodeKind.Blur, BlendSpace.Linear, 0, 0, ImageTile.Mirror),
            new(FilterNodeKind.ColorMatrix, BlendSpace.EncodedSrgb, 1, 2, ImageTile.None), new(FilterNodeKind.DropShadow, null, 2, 22, ImageTile.None),
        ];
        CollectionAssert.AreEqual(expected, graph.Nodes.ToArray());
        CollectionAssert.AreEqual((double[])[8, 4], graph.Numbers[..2].ToArray());
        CollectionAssert.AreEqual((double[])[1, 2, 3, 3], graph.Numbers[22..26].ToArray());
        Assert.AreEqual(30, graph.Numbers.Length);
        Assert.AreEqual((true, true, false), (graph.Blurs, graph.HasEdges, graph.Repeats));
        graph = new ColorMatrixFilter(ColorMatrix.Identity).Graph;
        Assert.AreEqual((false, false, false), (graph.Blurs, graph.HasEdges, graph.Repeats));
        Assert.IsTrue(new ColorMatrixFilter(ColorMatrix.Identity) { Input = new BlurFilter(3) { Edges = ImageTile.Repeat } }.Graph.Repeats);

        // An edge that does not exist is the default one.
        Assert.AreEqual((ImageTile.None, false), (new BlurFilter(3).Edges, new BlurFilter(3) { Edges = (ImageTile)77 }.Graph.HasEdges));
    }

    [TestMethod]
    public void BothForms_AreAnError()
    {
        var filter = new BlurFilter(3);
        var recorder = new PictureRecorder();
        foreach (var options in (LayerOptions[])[new() { Blur = 2 }, new() { ColorMatrix = ColorMatrix.Identity }, new() { TintColor = Colors.Red }])
        {
            Assert.AreEqual("options", Assert.ThrowsExactly<ArgumentException>(() => recorder.Layer(options with { Filter = filter })).ParamName);
            Assert.AreEqual("options", Assert.ThrowsExactly<ArgumentException>(() => recorder.Layer(options with { Filter = LayerFilter.Source })).ParamName);
        }

        // It has not started a layer.
        recorder.FillRect(s_rect, Colors.Red);
        Assert.AreEqual("Rect", GetKinds(recorder.Finish()));
    }

    [TestMethod]
    public void AChangeForAnotherStep_IsAnErrorThatLeavesNothing()
    {
        var blur = new BlurFilter(3);
        var filter = new DropShadowFilter(new(1, 2), 3, Colors.Teal) { Input = blur };
        FilterChange known = new(blur, 5), other = new(new BlurFilter(3), 5);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_rect, Colors.Red);
        var (numbers, objects) = (recorder.Content.Numbers.Length, recorder.Content.Objects.Length);
        foreach (var (last, changes) in ((LayerFilter?, FilterChange[])[])[(filter, [other]), (filter, [known, other]), (filter, [default]), (null, [known]), (LayerFilter.Source, [known]), (blur, [new(filter, default, 1, Colors.Red)])])
        {
            Assert.AreEqual("changes", Assert.ThrowsExactly<ArgumentException>(() => recorder.Layer(new LayerOptions { Filter = last }, changes)).ParamName);
            Assert.AreEqual((numbers, objects), (recorder.Content.Numbers.Length, recorder.Content.Objects.Length));
        }
        Assert.AreEqual("Rect", GetKinds(recorder.Finish()));
    }

    [TestMethod]
    public void AChange_CountsForItsLayerOnly()
    {
        var blur = new BlurFilter(3);
        var shadow = new DropShadowFilter(new(1, 2), 3, Colors.Teal) { Input = blur };
        var recorder = new PictureRecorder();
        Draw(shadow, []);
        Draw(shadow, [new(blur, 5), new(shadow, new(7, 8), new SizeF64(9, 10), Colors.Red), new(blur, new SizeF64(6, 4))]); // The last one for the blur
        Draw(blur, [new(blur, 11)]); // The step ends a graph of its own too
        Draw(shadow, []);
        var content = recorder.Finish().Content;
        double[][] expected = [[3, 3, 1, 2, 3, 3], [6, 4, 7, 8, 9, 10], [11, 11], [3, 3, 1, 2, 3, 3]];
        for (var i = 0; i < expected.Length; i++)
        {
            var graph = content.GetFilterGraph(content.GetLayer(content.Commands[i]).Style.Filter, out var numbers);
            Assert.AreSame(i == 2 ? blur.Graph : shadow.Graph, graph);
            CollectionAssert.AreEqual(expected[i], numbers[..expected[i].Length].ToArray(), $"Layer {i}");
        }

        void Draw(LayerFilter filter, ReadOnlySpan<FilterChange> changes)
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter }, changes);
            recorder.FillRect(s_rect, Colors.Red);
        }
    }

    [TestMethod]
    public void NumbersThatAreNotFinite_DrawNothingOfTheLayer()
    {
        var blur = new BlurFilter(3);
        var matrix = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { Input = blur };
        var shadow = new DropShadowFilter(new(1, 2), 3, Colors.Teal) { Input = matrix };
        foreach (var wrong in (double[])[double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            foreach (var change in (FilterChange[])[
                new(blur, wrong), new(blur, new SizeF64(1, wrong)), new(matrix, ColorMatrix.CreateBrightness(wrong)), new(shadow, new(wrong, 0), 1, Colors.Red),
                new(shadow, new(0, wrong), 1, Colors.Red), new(shadow, default, wrong, Colors.Red), new(shadow, default, 1, Color.FromLinear((float)wrong, 0, 0))])
            {
                var picture = Record(new() { Filter = shadow }, change);
                Assert.AreEqual("", GetKinds(picture));
                Assert.IsTrue(picture.Bounds.IsEmpty);

                // As if the layer were empty: this mode removes what is below it.
                Assert.AreEqual("Layer", GetKinds(Record(new() { Filter = shadow, BlendMode = BlendMode.SourceIn }, change)));
            }
            Assert.AreEqual("", GetKinds(Record(new() { Filter = new BlurFilter(wrong) })));
        }

        // The numbers of a step that is replaced do not matter.
        var unset = new BlurFilter(double.NaN);
        Assert.AreEqual("Layer", GetKinds(Record(new() { Filter = unset }, new FilterChange(unset, 2))));
    }

    [TestMethod]
    public void TheSourceAsAFilter_IsAGroup()
    {
        // As with IsCutOnce, a layer with one shape needs no picture of its own.
        Assert.AreEqual("Rect", GetKinds(Record(new() { Filter = LayerFilter.Source })));
        Assert.AreEqual("Rect", GetKinds(Record(new() { IsCutOnce = true })));
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Filter = LayerFilter.Source }))
        {
            recorder.FillRect(s_rect, Colors.Red);
            recorder.FillEllipse(s_rect, Colors.Gold);
        }
        var picture = recorder.Finish();
        Assert.AreEqual("Layer", GetKinds(picture));
        ref readonly var layer = ref picture.Content.GetLayer(picture.Content.Commands[0]);
        Assert.AreEqual(default, layer.Style.Filter);
        Assert.AreEqual((s_rect, s_rect), (picture.Bounds, picture.Content.GetOuterBounds(layer)));
    }

    [TestMethod]
    public void Bounds_HaveAllThatAStepCanReach()
    {
        const double reach = 0.5 * 3.5; // Of a blur with the length of 1
        var blur = new BlurFilter(new SizeF64(8, 2));
        Check(s_rect.Inflate(new InsetsF64(8 * reach, 2 * reach)), blur);
        Check(s_rect.Inflate(new InsetsF64(10 * reach, 4 * reach)), new BlurFilter(2) { Input = blur });
        Check(s_rect, new ColorMatrixFilter(ColorMatrix.CreateInversion(1)));
        Check(s_rect, new BlurFilter(-4));

        // The picture and its shadow
        Check(new(s_rect.Left, s_rect.Top, s_rect.Right + 100 + 4 * reach, s_rect.Bottom + 4 * reach), new DropShadowFilter(new(100, 0), 4, Colors.Black) { Input = LayerFilter.Source }, s_rect.Top - 4 * reach);
        Check(RectF64.Union(s_rect, s_rect.Offset(new(-5, 300))), new DropShadowFilter(new(-5, 300), 0, Colors.Black));

        // A step that gives a color to what is empty fills the clip around the layer, and a blur after it moves it no farther than the clip.
        var fill = new ColorMatrixFilter(new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f)));
        RectF64 clip = new(-30, 0, 60, 200);
        var recorder = new PictureRecorder();
        foreach (var filter in (LayerFilter[])[fill, new BlurFilter(5) { Input = fill }, new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { Input = fill }])
        {
            using (recorder.Clip(clip))
            using (recorder.Layer(new LayerOptions { Filter = filter }))
            {
            }
            Assert.AreEqual(clip, recorder.Finish().Bounds);
        }

        static void Check(RectF64 expected, LayerFilter filter, double? top = null)
        {
            expected = new(expected.Left, top ?? expected.Top, expected.Right, expected.Bottom);
            var bounds = Record(new() { Filter = filter }).Bounds;
            Assert.IsTrue(Math.Abs(expected.Left - bounds.Left) + Math.Abs(expected.Top - bounds.Top) + Math.Abs(expected.Right - bounds.Right) + Math.Abs(expected.Bottom - bounds.Bottom) < 1e-9, $"{bounds} instead of {expected}");
        }
    }

    [TestMethod]
    public void AGraph_HasALimit()
    {
        var steps = CreateChain(LayerFilter.MaxSteps);
        Assert.AreEqual("Input", Assert.ThrowsExactly<ArgumentException>(() => new BlurFilter(1) { Input = steps[^1] }).ParamName);
        Assert.AreEqual(LayerFilter.MaxSteps + 1, steps[^1].Graph.Nodes.Length);
    }

    /// <summary>All steps of the longest graph move in each frame. Each change is found without a walk over the graph.</summary>
    [TestMethod]
    public void ManyChanges_AreQuickAndAllocateNothing()
    {
        var steps = CreateChain(LayerFilter.MaxSteps);
        var changes = new FilterChange[steps.Length];
        var recorder = new PictureRecorder();
        var options = new LayerOptions { Filter = steps[^1] };
        var bytes = AllocatedBytes.Count(() => Draw(3), () => Draw(20));
        Assert.AreEqual(0, bytes);
        var start = Stopwatch.GetTimestamp();
        Draw(100);
        Assert.IsLessThan(2000, Stopwatch.GetElapsedTime(start).TotalMilliseconds); // It needs about 5 ms

        void Draw(int count)
        {
            for (var i = 0; i < count; i++)
            {
                for (var j = 0; j < changes.Length; j++)
                {
                    changes[j] = new((ColorMatrixFilter)steps[j], ColorMatrix.CreateBrightness(i * 0.01 + j * 0.001));
                }
                recorder.Clear();
                using var layer = recorder.Layer(options, changes);
                recorder.FillRect(s_rect, Colors.Red);
            }
        }
    }

    /// <summary>Most layers have no graph, and need no place for one.</summary>
    [TestMethod]
    public void ALayerWithoutAGraph_IsNotLarger()
    {
        Assert.AreEqual(64, Unsafe.SizeOf<PictureLayerFilter>());
        Assert.AreEqual(5 + 2, Record(new() { Filter = new BlurFilter(3) }).Content.Numbers.Length - Record(new() { Blur = 3 }).Content.Numbers.Length);
    }

    private static LayerFilter[] CreateChain(int count)
    {
        var steps = new LayerFilter[count];
        for (var i = 0; i < count; i++)
        {
            steps[i] = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.9)) { Input = i == 0 ? LayerFilter.Source : steps[i - 1] };
        }
        return steps;
    }

    private static Picture Record(LayerOptions options, params ReadOnlySpan<FilterChange> changes)
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(options, changes))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        return recorder.Finish();
    }

    private static string GetKinds(Picture picture) => string.Join(", ", picture.Content.Commands.ToArray().Select(command => command.Kind));
}
