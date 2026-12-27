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
        var crop = new CropFilter(s_rect) { Input = shadow };
        Assert.AreEqual((s_rect, (LayerFilter)shadow), (crop.Region, crop.Input));
        var offset = new OffsetFilter(new(3, 4)) { Input = crop, Region = s_rect };
        Assert.AreEqual((new SizeF64(3, 4), s_rect, (LayerFilter)crop), (offset.Offset, offset.Region, offset.Input));
        Assert.AreEqual((Colors.Red, null), (new FloodFilter(Colors.Red).Color, new FloodFilter(Colors.Red).Region));
        var blend = new BlendFilter(BlendMode.Screen, blur) { Input = offset };
        Assert.AreEqual((BlendMode.Screen, (LayerFilter)blur, (LayerFilter)offset), (blend.Mode, blend.Below, blend.Input));
        var mix = new ArithmeticFilter(1, 2, 3, 4, blend) { Input = blur };
        Assert.AreEqual((1.0, 2.0, 3.0, 4.0, (LayerFilter)blend, (LayerFilter)blur), (mix.K1, mix.K2, mix.K3, mix.K4, mix.Below, mix.Input));
        var curves = new ColorCurveFilter { Input = mix, Red = ColorCurve.CreateLine(2, 1) };
        Assert.AreEqual((ColorCurve.CreateLine(2, 1), default, default, default, (LayerFilter)mix), (curves.Red, curves.Green, curves.Blue, curves.Alpha, curves.Input));

        // The inputs are copied.
        LayerFilter[] inputs = [blur, curves];
        var merge = new MergeFilter(inputs);
        inputs[0] = gray;
        CollectionAssert.AreEqual((LayerFilter[])[blur, curves], merge.Inputs.ToArray());

        Assert.ThrowsExactly<ArgumentNullException>(() => new BlurFilter(1) { Input = null! });
        Assert.AreEqual("inputs", Assert.ThrowsExactly<ArgumentNullException>(() => new MergeFilter(blur, null!)).ParamName);
        Assert.AreEqual("below", Assert.ThrowsExactly<ArgumentNullException>(() => new BlendFilter(BlendMode.Plus, null!)).ParamName);
        Assert.AreEqual("below", Assert.ThrowsExactly<ArgumentNullException>(() => new ArithmeticFilter(0, 1, 1, 0, null!)).ParamName);
    }

    /// <summary>What a step has without a number of its own, as the initial values of the attributes of SVG.</summary>
    [TestMethod]
    public void Defaults_AreTheOnesOfTheSpecification()
    {
        LayerFilter[] steps =
        [
            new BlurFilter(1), new ColorMatrixFilter(ColorMatrix.Identity), new ColorCurveFilter(), new DropShadowFilter(default, 1, Colors.Black), new OffsetFilter(default), new FloodFilter(Colors.Black),
            new MergeFilter(LayerFilter.Source), new BlendFilter(BlendMode.SourceOver, LayerFilter.Source), new ArithmeticFilter(0, 0, 0, 0, LayerFilter.Source),
        ];
        foreach (var step in steps)
        {
            Assert.AreEqual((null, null), (step.Region, step.Space), $"{step}");
            Assert.IsTrue(step.InputCount == 0 || step.GetInput(step.InputCount - 1) == LayerFilter.Source, $"{step}");
        }
        Assert.AreEqual(ImageTile.None, new BlurFilter(1).Edges); // edgeMode="none"
        foreach (var number in (double[])[0, 0.25, 1])
        {
            Assert.AreEqual(number, default(ColorCurve).GetValue(number)); // type="identity"
        }
    }

    [TestMethod]
    public void ACurve_HasTheValuesOfTheSpecification()
    {
        // Numbers below 0 and above 1 count as these, before the curve and after it.
        Check(ColorCurve.CreateLine(2, -0.5), 0, 0, 0.5, 1, 1);
        Check(ColorCurve.CreateLine(-1, 1), 1, 0.75, 0.5, 0.25, 0);
        Check(ColorCurve.CreatePower(1, 2, 0), 0, 0.0625, 0.25, 0.5625, 1);
        Check(ColorCurve.CreatePower(0.5, 0.5, 0.25), 0.25, 0.5, 0.25 + 0.5 * Math.Sqrt(0.5), 0.25 + 0.5 * Math.Sqrt(0.75), 0.75);
        Check(ColorCurve.CreatePower(0.1, -1, 0), 1, 0.4, 0.2, 0.1 / 0.75, 0.1);
        Check(ColorCurve.CreatePower(0.25, 0, 0.5), 0.75, 0.75, 0.75, 0.75, 0.75);
        Check(ColorCurve.CreateTable(0, 1, 0), 0, 0.5, 1, 0.5, 0);
        Check(ColorCurve.CreateTable(0.3), 0.3, 0.3, 0.3, 0.3, 0.3);
        Check(ColorCurve.CreateSteps(0.1, 0.9), 0.1, 0.1, 0.9, 0.9, 0.9);
        Check(ColorCurve.CreateSteps(1, 0, 0.5, 0.2), 1, 0, 0.5, 0.2, 0.2);
        Check(ColorCurve.CreateTable(), 0, 0.25, 0.5, 0.75, 1);
        Assert.AreEqual((default(ColorCurve), default), (ColorCurve.CreateTable(), ColorCurve.CreateSteps()));

        // A huge number is not all that counts: the power of 0 times a tiny factor, and the value at the other end of a table.
        Check(ColorCurve.CreatePower(1e-12, -1, 0), 1, 4e-12, 2e-12, 1e-12 / 0.75, 1e-12);
        Check(ColorCurve.CreateTable(1e10, 0.5), 1, 1, 1, 1, 0.5);

        // The values are copied, and have a limit.
        double[] values = [0, 1];
        var curve = ColorCurve.CreateTable(values);
        values[0] = 1;
        Assert.AreEqual(0, curve.GetValue(0));
        Assert.AreEqual(ColorCurve.CreateTable(0, 1), curve);
        Assert.AreEqual(ColorCurve.CreateTable(0, 1).GetHashCode(), curve.GetHashCode());
        Assert.AreNotEqual(ColorCurve.CreateSteps(0, 1), curve);
        Assert.AreEqual(1, ColorCurve.CreateSteps([.. new double[ColorCurve.MaxValueCount - 1], 1]).GetValue(1));
        Assert.AreEqual("values", Assert.ThrowsExactly<ArgumentException>(() => ColorCurve.CreateTable(new double[ColorCurve.MaxValueCount + 1])).ParamName);
        Assert.AreEqual("values", Assert.ThrowsExactly<ArgumentException>(() => ColorCurve.CreateSteps(new double[1_000_000])).ParamName);

        static void Check(ColorCurve curve, params ReadOnlySpan<double> expected)
        {
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], curve.GetValue(i * 0.25), 1e-12, $"{i * 0.25}");
            }
            Assert.AreEqual((expected[0], expected[^1]), (curve.GetValue(-3), curve.GetValue(7)));
        }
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
            new(LayerFilter.Source, FilterNodeKind.Source, null, 0, 0, 0, -1, ImageTile.None, false), new(blur, FilterNodeKind.Blur, BlendSpace.Linear, 0, 1, 0, -1, ImageTile.Mirror, false),
            new(gray, FilterNodeKind.ColorMatrix, BlendSpace.EncodedSrgb, 1, 1, 2, -1, ImageTile.None, false), new(shadow, FilterNodeKind.DropShadow, null, 2, 1, 22, -1, ImageTile.None, false),
        ];
        CollectionAssert.AreEqual(expected, graph.Nodes.ToArray());
        CollectionAssert.AreEqual((double[])[8, 4], graph.Numbers[..2].ToArray());
        CollectionAssert.AreEqual((double[])[1, 2, 3, 3], graph.Numbers[22..26].ToArray());
        Assert.AreEqual(30, graph.Numbers.Length);
        Assert.AreEqual((true, true), (graph.Blurs, graph.ReadsNeighbors));
        graph = new ColorMatrixFilter(ColorMatrix.Identity).Graph;
        Assert.AreEqual((false, false), (graph.Blurs, graph.ReadsNeighbors));
        graph = new OffsetFilter(new(1, 0)).Graph;
        Assert.AreEqual((false, true), (graph.Blurs, graph.ReadsNeighbors));

        // An edge that does not exist is the default one.
        Assert.AreEqual(ImageTile.None, new BlurFilter(3) { Edges = (ImageTile)77 }.Graph.Nodes[1].Edges);
    }

    [TestMethod]
    public void AGraphWithSeveralInputs_HasEachStepOnce()
    {
        var blur = new BlurFilter(4) { Region = s_rect };
        var flood = new FloodFilter(Color.FromLinear(1, 0.5f, 0.25f, 0.5f));
        var blend = new BlendFilter(BlendMode.SourceIn, blur) { Input = flood };
        var merge = new MergeFilter(blur, blend, LayerFilter.Source, blur);
        var graph = merge.Graph;
        CollectionAssert.AreEqual((LayerFilter[])[LayerFilter.Source, blur, flood, blend, merge], graph.Nodes.ToArray().Select(static node => node.Step).ToArray());
        CollectionAssert.AreEqual((int[])[0, 1, 2, 1, 3, 0, 1], graph.Inputs.ToArray());
        CollectionAssert.AreEqual((bool[])[true, true, false, false, false], graph.Nodes.ToArray().Select(static node => node.IsShared).ToArray());
        CollectionAssert.AreEqual((double[])[4, 4, s_rect.Left, s_rect.Top, s_rect.Right, s_rect.Bottom, 1, 0.5, 0.25, 0.5], graph.Numbers.ToArray());
        Assert.AreEqual(s_rect, FilterGraph.GetRegion(graph.Nodes[1], graph.Numbers));

        // The source is there also if nothing reads it, and a merge of nothing is empty.
        Assert.AreEqual(2, flood.Graph.Nodes.Length);
        Assert.AreEqual((2, 0), (new MergeFilter().Graph.Nodes.Length, new MergeFilter().Graph.Inputs.Length));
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

        // A region cannot come with a change, or the graph would be another one.
        Assert.AreEqual("step", Assert.ThrowsExactly<ArgumentException>(() => new FilterChange(blur, s_rect)).ParamName);
        Assert.AreEqual("step", Assert.ThrowsExactly<ArgumentNullException>(() => new FilterChange((LayerFilter)null!, s_rect)).ParamName);
        Assert.AreEqual("step", Assert.ThrowsExactly<ArgumentNullException>(() => new FilterChange((OffsetFilter)null!, new SizeF64(1, 2))).ParamName);
        Assert.AreEqual("step", Assert.ThrowsExactly<ArgumentNullException>(() => new FilterChange((FloodFilter)null!, Colors.Red)).ParamName);
        Assert.AreEqual("step", Assert.ThrowsExactly<ArgumentNullException>(() => new FilterChange((ArithmeticFilter)null!, 1, 2, 3, 4)).ParamName);
    }

    [TestMethod]
    public void EachNumberOfAStep_CanChange()
    {
        var offset = new OffsetFilter(new(1, 2)) { Region = new(0, 0, 10, 20) };
        var flood = new FloodFilter(Colors.Red) { Region = new(1, 1, 2, 2) };
        var mix = new ArithmeticFilter(1, 2, 3, 4, offset) { Input = flood };
        FilterChange[] changes =
        [
            new(offset, new RectF64(5, 6, 7, 8)), new(offset, new SizeF64(3, 4)), new(mix, 0.5, 0.25, -1, 0.125), new(flood, s_rect), new(flood, Color.FromLinear(0.5f, 0.25f, 1, 0.75f)),
        ];
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Filter = mix }, changes))
        {
            recorder.FillRect(s_rect, Colors.Red);
        }
        var content = recorder.Finish().Content;
        content.GetFilterGraph(content.GetLayer(content.Commands[0]).Style.Filter, out var numbers);
        CollectionAssert.AreEqual((double[])[3, 4, 5, 6, 7, 8, 0.5, 0.25, 1, 0.75, s_rect.Left, s_rect.Top, s_rect.Right, s_rect.Bottom, 0.5, 0.25, -1, 0.125], numbers[..18].ToArray());

        // The numbers of a region and the ones of the step are two changes.
        Assert.AreNotEqual(new FilterChange(offset, new RectF64(1, 2, 3, 4)), new FilterChange(offset, new SizeF64(1, 2)));
        Assert.AreEqual(new FilterChange(offset, new RectF64(1, 2, 3, 4)), new FilterChange(offset, new RectF64(1, 2, 3, 4)));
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

        // Also the ones of a step that can only be made of them, and the ones of a region.
        foreach (var filter in (LayerFilter[])[
            new ColorCurveFilter { Blue = ColorCurve.CreateLine(double.NaN, 0) }, new ColorCurveFilter { Alpha = ColorCurve.CreateTable(0, double.PositiveInfinity) },
            new ColorCurveFilter { Red = ColorCurve.CreatePower(0, double.NaN, 1) }, new ColorCurveFilter { Red = ColorCurve.CreatePower(0, double.PositiveInfinity, 1) }, new CropFilter(new(0, 0, double.NaN, 10)),
            new CropFilter(new(0, 0, double.PositiveInfinity, 10)), new OffsetFilter(new(double.NaN, 0)), new ArithmeticFilter(0, 0, 0, double.NaN, LayerFilter.Source)])
        {
            Assert.AreEqual("", GetKinds(Record(new() { Filter = filter })), $"{filter}");
            Assert.AreEqual("", GetKinds(Record(new() { Filter = new MergeFilter(filter, LayerFilter.Source) })), $"{filter}"); // Nothing of the layer is drawn, and not only one step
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

        // Steps with a region, and with several pictures
        RectF64 region = new(0, 0, 50, 60);
        Check(RectF64.Intersect(s_rect, region), new CropFilter(region));
        Check(region, new FloodFilter(Colors.Red) { Region = region });
        Check(RectF64.Union(s_rect, region), new MergeFilter(new FloodFilter(Colors.Red) { Region = region }, LayerFilter.Source));
        Check(s_rect.Offset(new(7, -3)), new OffsetFilter(new(7, -3)));
        Check(RectF64.Intersect(s_rect, region), new BlendFilter(BlendMode.SourceIn, LayerFilter.Source) { Input = new FloodFilter(Colors.Red) { Region = region } });
        Check(region, new BlendFilter(BlendMode.Source, LayerFilter.Source) { Input = new FloodFilter(Colors.Red) { Region = region } });
        Check(RectF64.Intersect(s_rect, region), new ArithmeticFilter(1, 0, 0, 0, LayerFilter.Source) { Input = new FloodFilter(Colors.Red) { Region = region } });
        Check(region, new BlurFilter(4) { Input = new CropFilter(region), Edges = ImageTile.Clamp });
        Check(new(0, 0, 200, 300), new BlurFilter(4) { Input = new CropFilter(region), Edges = ImageTile.Clamp, Region = new(0, 0, 200, 300) });
        Check(new(100, 0, 110, 5), new BlurFilter(2) { Input = new MergeFilter(new CropFilter(region)), Edges = ImageTile.Repeat, Region = new(100, 0, 110, 5) });
        foreach (var empty in (LayerFilter[])[
            new CropFilter(new(0, 0, 5, 5)), new CropFilter(new(50, 60, 40, 50)), new FloodFilter(Colors.Transparent), new BlendFilter(BlendMode.Clear, LayerFilter.Source), new MergeFilter(),
            new ArithmeticFilter(0, 0, 0, -1, LayerFilter.Source)])
        {
            Assert.IsTrue(Record(new() { Filter = empty }).Bounds.IsEmpty, $"{empty}");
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

        // Each step counts once, however many read it: 2^256 ways lead through this one.
        LayerFilter last = LayerFilter.Source;
        for (var i = 0; i < LayerFilter.MaxSteps; i++)
        {
            last = new MergeFilter(last, last);
        }
        Assert.AreEqual((LayerFilter.MaxSteps + 1, 2 * LayerFilter.MaxSteps), (last.Graph.Nodes.Length, last.Graph.Inputs.Length));
        Assert.AreEqual("inputs", Assert.ThrowsExactly<ArgumentException>(() => new MergeFilter(last)).ParamName);
        Assert.AreEqual("below", Assert.ThrowsExactly<ArgumentException>(() => new BlendFilter(BlendMode.Plus, last)).ParamName);
        Assert.AreEqual("Input", Assert.ThrowsExactly<ArgumentException>(() => new BlendFilter(BlendMode.Plus, LayerFilter.Source) { Input = last }).ParamName);

        // So do the inputs, or a graph with few steps could be slow.
        var all = new MergeFilter(Enumerable.Repeat(LayerFilter.Source, LayerFilter.MaxInputs).ToArray());
        Assert.AreEqual(LayerFilter.MaxInputs, all.Graph.Inputs.Length);
        Assert.AreEqual("inputs", Assert.ThrowsExactly<ArgumentException>(() => new MergeFilter(Enumerable.Repeat(LayerFilter.Source, LayerFilter.MaxInputs + 1).ToArray())).ParamName);
        Assert.AreEqual("Input", Assert.ThrowsExactly<ArgumentException>(() => new BlurFilter(1) { Input = all }).ParamName);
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
