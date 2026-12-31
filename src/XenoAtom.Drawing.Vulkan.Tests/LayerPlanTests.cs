using XenoAtom.Collections;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the passes of a frame with layers. No GPU is needed.</summary>
[TestClass]
[TestCategory("Part2")]
public sealed class LayerPlanTests
{
    private static readonly Size32 s_target = new(200, 100);

    // The smallest one whose layers have no more pixels because it is small.
    private static readonly Size32 s_window = new(1024, 1024);

    [TestMethod]
    public void WithoutLayers_ThereIsOnePass()
    {
        var plan = new LayerPlan();
        for (var i = 0; i < 2; i++)
        {
            plan.Begin(s_target);
            plan.Complete(7);
            Assert.IsFalse(plan.HasLayers);
            Assert.AreEqual(1, plan.Passes.Length);
            Assert.IsNull(plan.Passes[0].Page);
            Assert.AreEqual(new DrawRange(0, 7), plan.GetRanges(plan.Passes[0])[0]);
        }
    }

    [TestMethod]
    public void ManyLayers_NeedOnePassForEachDepth()
    {
        // 20 small layers with two in each: one page for each depth, whatever the order is.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var draw = 0;
        for (var i = 0; i < 20; i++)
        {
            draw++;
            Assert.IsTrue(plan.TryBeginLayer(new(10, 10), draw, isSeamless: false, out _, out _));
            for (var j = 0; j < 2; j++)
            {
                Assert.IsTrue(plan.TryBeginLayer(new(5, 5), draw, isSeamless: false, out _, out _));
                draw++;
                plan.EndLayer(draw);
                draw++;
            }
            plan.EndLayer(draw);
            draw++;
        }
        plan.Complete(draw);
        Assert.AreEqual(3, plan.Passes.Length);
        Assert.AreEqual(40, plan.GetRanges(plan.Passes[0]).Length);
        Assert.IsNull(plan.Passes[2].Page);
    }

    [TestMethod]
    public void SmallLayersInASeamlessLayer_ShareOnePage()
    {
        var plan = new LayerPlan();
        plan.Begin(s_target);
        Assert.IsTrue(plan.TryBeginLayer(s_target, 0, isSeamless: true, out var outer, out _));
        for (var i = 0; i < 200; i++)
        {
            Assert.IsTrue(plan.TryBeginLayer(new(10, 10), i * 2, isSeamless: false, out var page, out var place));
            Assert.AreEqual(1, page.Index);
            Assert.AreEqual(new Point32(i % 20 * 10, i / 20 * 10), place);
            plan.EndLayer(i * 2 + 1);
        }
        plan.EndLayer(400);
        plan.Complete(401);
        Assert.AreEqual(3, plan.Passes.Length); // One page for all 200, one for the seamless layer, then the target.
        Assert.AreEqual(1, plan.Passes[0].Page!.Index);
        Assert.AreSame(outer, plan.Passes[1].Page);
        Assert.IsNull(plan.Passes[2].Page);
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(63)]
    public void PagesInASeamlessLayer_ShareItsBudgetAndNeverSplitIt(int children)
    {
        var plan = new LayerPlan();
        plan.Begin(s_window);
        var draw = 0;
        Assert.IsTrue(plan.TryBeginLayer(s_window, draw, isSeamless: true, out var outer, out _));
        for (var i = 0; i < children; i++)
        {
            Assert.IsTrue(plan.TryBeginLayer(s_window, ++draw, isSeamless: false, out var page, out var place));
            Assert.AreEqual((i + 1, Point32.Zero), (page.Index, place));
            plan.EndLayer(++draw);
        }
        if (children == 63)
        {
            Assert.IsFalse(plan.TryBeginLayer(new(1, 1), draw, isSeamless: false, out _, out _));
        }
        plan.EndLayer(++draw);
        plan.Complete(draw + 1);

        Assert.AreEqual(children + 2, plan.Passes.Length);
        for (var i = 0; i < children; i++)
        {
            Assert.AreEqual(i + 1, plan.Passes[i].Page!.Index);
        }
        Assert.AreSame(outer, plan.Passes[children].Page);
        Assert.IsTrue(plan.Passes[children].IsSeamless);
        Assert.IsNull(plan.Passes[^1].Page);
    }

    [TestMethod]
    public void LayersThatAreTooDeepOrTooMany_HaveNoPlace()
    {
        var plan = new LayerPlan();
        plan.Begin(s_window);
        for (var i = 0; i < LayerPlan.MaxDepth; i++)
        {
            Assert.IsTrue(plan.TryBeginLayer(new(1, 1), i, isSeamless: false, out _, out _));
        }
        Assert.AreEqual(RenderLimitKinds.None, plan.OmittedBy);
        Assert.IsFalse(plan.TryBeginLayer(new(1, 1), 100, isSeamless: false, out _, out _));
        Assert.AreEqual(RenderLimitKinds.Nesting, plan.OmittedBy);
        for (var i = 0; i < LayerPlan.MaxDepth; i++)
        {
            plan.EndLayer(101 + i);
        }
        plan.Complete(200);
        Assert.AreEqual(LayerPlan.MaxDepth + 1, plan.Passes.Length);

        plan.Begin(s_window);
        var count = 0;
        for (; count < 1000 && plan.TryBeginLayer(s_window, count, isSeamless: false, out _, out _); count++)
        {
            plan.EndLayer(count + 1);
        }
        Assert.AreEqual(64, count);
        Assert.AreEqual(RenderLimitKinds.LayerPixels, plan.OmittedBy);
        plan.Complete(count + 1);

        // The next frame starts again.
        plan.Begin(s_window);
        Assert.AreEqual(RenderLimitKinds.None, plan.OmittedBy);
        Assert.IsTrue(plan.TryBeginLayer(s_window, 0, isSeamless: false, out _, out _));
        plan.EndLayer(1);
        plan.Complete(2);
        Assert.AreEqual(2, plan.Passes.Length);
    }

    /// <summary>A pass that reads more than 64 pixels for each one of its own counts them, so there is room for fewer.</summary>
    [TestMethod]
    [DataRow(0, 64)]
    [DataRow(64, 64)]
    [DataRow(65, 63)]
    [DataRow(1024, 4)]
    [DataRow(1025, 3)]
    public void PassesThatReadMuch_CountMore(int reads, int expected)
    {
        var plan = new LayerPlan();
        plan.Begin(s_window);
        var count = 0;
        for (; count < 1000 && plan.TryBeginResult(s_window, count, isSeamless: false, [], out _, out _, reads); count++)
        {
            plan.EndResult(count + 1);
        }
        Assert.AreEqual(expected, count);
        Assert.AreEqual(RenderLimitKinds.LayerPixels, plan.OmittedBy);
    }

    [TestMethod]
    [DataRow(16, 1024)] // Each one needs a page, and a pass
    [DataRow(300, 745)] // As a step of a blur, which is larger than the target
    [DataRow(1024, 64)]
    public void SmallTarget_HasTheLayersOfAWindow(int length, int expected)
    {
        var plan = new LayerPlan();
        plan.Begin(new(16, 16));
        var count = 0;
        for (; count < 5000 && plan.TryBeginLayer(new(length, length), count, isSeamless: false, out _, out _); count++)
        {
            plan.EndLayer(count + 1);
        }
        Assert.AreEqual(expected, count);
        Assert.AreEqual(RenderLimitKinds.LayerPixels, plan.OmittedBy);
        plan.Complete(count + 1);
    }

    [TestMethod]
    [DataRow(-60, 0, false)]
    [DataRow(200, 0, false)]
    [DataRow(0, -60, false)]
    [DataRow(0, 100, false)]
    [DataRow(-49, 0, true)]
    [DataRow(199, 0, true)]
    [DataRow(0, -49, true)]
    [DataRow(0, 99, true)]
    public void OnlyLayersInTheWindow_HaveAPlace(double x, double y, bool isVisible)
    {
        // Alone, in a picture, and in another layer that is visible.
        var recorder = new PictureRecorder();
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(new(0, 0, 50, 50), Colors.Red);
            recorder.FillRect(new(0, 0, 50, 50), Colors.Blue);
        }
        var picture = recorder.Finish();
        var builder = new FrameBuilder(new TileCache(new()));
        Assert.AreEqual(isVisible, Build(picture.Content, Matrix3x2F64.CreateTranslation(x, y)).HasLayers);

        recorder.Draw(picture, Matrix3x2F64.CreateTranslation(x, y));
        Assert.AreEqual(isVisible, Build(recorder.Content, Matrix3x2F64.Identity).HasLayers);

        recorder.Clear();
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(new(0, 0, 200, 100), Colors.Red);
            recorder.Draw(picture, Matrix3x2F64.CreateTranslation(x, y));
        }
        var plan = Build(recorder.Content, Matrix3x2F64.Identity);
        Assert.AreEqual(isVisible ? 3 : 2, plan.Passes.Length);
        Assert.AreEqual(isVisible ? new Size32(x == 0 ? 50 : 1, y == 0 ? 50 : 1) : s_target, plan.Passes[0].Page!.Size);

        LayerPlan Build(PictureContent content, Matrix3x2F64 matrix)
        {
            builder.Build(content, matrix, new(0, 0, s_target.Width, s_target.Height), hasDepth: true);
            builder.Layers.Complete(builder.Draws.Count);
            return builder.Layers;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AColorMatrix_LeavesRoomForEveryPixelOfTheLargestTarget(bool isBackdrop)
    {
        // Without a device the builder has a limit of 4096. Neither a copy nor a matrix reads outside its input.
        var view = new Rect32(0, 0, 4096, 8);
        var recorder = new PictureRecorder();
        if (isBackdrop)
        {
            recorder.FillRect(view, Colors.White);
            recorder.DrawBackdrop((RectF64)view, new Backdrop { ColorMatrix = ColorMatrix.LuminanceToAlpha });
        }
        else
        {
            using var layer = recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.LuminanceToAlpha });
            recorder.FillRect(view, Colors.White);
        }
        var builder = new FrameBuilder(new TileCache(new()));
        builder.Build(recorder.Content, Matrix3x2F64.Identity, view, hasDepth: true);
        builder.Layers.Complete(builder.Draws.Count);
        var pass = builder.Layers.Passes.ToArray().Single(pass => pass.Page is not null);
        Assert.IsLessThanOrEqualTo(view.Width, pass.Page!.Size.Width);
        Assert.IsFalse(pass.Page.HasDepth);
        var input = builder.GetInstances(pass, builder.Instances.AsSpan());
        Assert.AreEqual(view.Width, input[0].Bounds.Width);
    }

    [TestMethod]
    public void ALayerThatIsLeftOut_DoesNotTakeTheOneAroundIt()
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Screen }))
        {
            recorder.FillRect(new(0, 0, 50, 50), Colors.Red);
            using var inner = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Xor });
            recorder.FillRect(new(10, 10, 50, 50), Colors.Red);
            recorder.FillRect(new(10, 10, 50, 50), Colors.Blue);
        }
        var builder = new FrameBuilder(new TileCache(new()));
        builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, s_target.Width, s_target.Height), hasDepth: true);
        builder.Layers.Complete(builder.Draws.Count);
        builder.Layers.LeaveOut([Find(BlendMode.Xor).FirstDraw]);
        Assert.IsTrue(Find(BlendMode.Xor).IsLeftOut);
        Assert.IsFalse(Find(BlendMode.Screen).IsLeftOut);

        BlendUse Find(BlendMode mode)
        {
            foreach (ref readonly var pass in builder.Layers.Passes)
            {
                foreach (ref readonly var use in builder.Layers.GetUses(pass))
                {
                    if (use.Mode == mode)
                    {
                        return use;
                    }
                }
            }
            throw new AssertFailedException($"There is no {mode}.");
        }
    }

    [TestMethod]
    public void OnlyInterruptionsAfterEachOther_HaveALimit()
    {
        // 300 layers beside each other are interrupted three times each, together.
        var plan = new LayerPlan { MaxInterrupts = 3 };
        var draw = 0;
        plan.Begin(s_target);
        for (var i = 0; i < 300; i++)
        {
            AddLayer(new(5, 5), interrupts: 3);
        }
        Check(expectedPasses: 5);

        // While the frame goes on, there is time for the layers that it shows later: only the first two and the ones of the frame count.
        plan.MaxInterrupts = 4;
        plan.Begin(s_target);
        AddLayer(new(5, 5), interrupts: 2);
        Interrupt(0);
        AddLayer(new(5, 5), interrupts: 3);
        Interrupt(0);
        AddLayer(new(5, 5), interrupts: 4);
        Check(expectedPasses: 5 + 3);

        // An inner layer has the time of the parts before the one that shows it.
        plan.MaxInterrupts = 2;
        plan.Begin(s_target);
        AddLayer(new(20, 20), interrupts: 2, () => AddLayer(new(5, 5), interrupts: 1));
        Check(expectedPasses: 2 + 3 + 1);

        // Pages that share their memory cannot be drawn together.
        (plan.MaxInterrupts, plan.MaxPagesPerLevel) = (5, 1);
        plan.Begin(s_target);
        for (var i = 0; i < 5; i++)
        {
            AddLayer(s_target, interrupts: 1);
        }
        Check(expectedPasses: 15);

        void AddLayer(Size32 size, int interrupts, Action? addInner = null)
        {
            Assert.IsTrue(plan.TryBeginLayer(size, draw++, isSeamless: false, out _, out _));
            for (var i = 0; i < interrupts; i++)
            {
                Interrupt(plan.Level);
            }
            addInner?.Invoke();
            plan.EndLayer(draw++);
        }

        void Interrupt(int level) => Assert.IsTrue(plan.TryInterrupt(level, draw++));

        void Check(int expectedPasses)
        {
            Assert.AreEqual(RenderLimitKinds.None, plan.OmittedBy);
            Assert.IsFalse(plan.TryInterrupt(0, draw));
            Assert.AreEqual(RenderLimitKinds.Blending, plan.OmittedBy);
            plan.Complete(draw);
            Assert.AreEqual(expectedPasses, plan.Passes.Length);
        }
    }

    [TestMethod]
    public void BackdropsBesideEachOther_ShareTheirPasses()
    {
        // Something is drawn, and three backdrops read it with two steps each.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        Assert.IsFalse(plan.HasDrawsBefore(0));
        Assert.IsTrue(plan.TryInterrupt(0, 1));
        Assert.IsTrue(plan.HasDrawsBefore(0));
        var draw = 1;
        for (var i = 0; i < 3; i++)
        {
            AddBackdrop();
        }

        // The next one is over one of them.
        Assert.IsTrue(plan.TryInterrupt(0, draw));
        AddBackdrop();
        plan.Complete(draw);
        CollectionAssert.AreEqual(new[] { 0, 2, 1, 0, 2, 1, 0 }, plan.Passes.ToArray().Select(pass => pass.Page is null ? 0 : pass.Page.Index + 1).ToArray());
        Assert.AreEqual(new DrawRange(0, 1), plan.GetRanges(plan.Passes[0])[0]);
        Assert.AreEqual(3, plan.GetRanges(plan.Passes[1]).Length);

        void AddBackdrop()
        {
            Assert.IsTrue(plan.TryBeginLayer(new(20, 20), draw, isSeamless: false, out _, out _));
            Assert.IsTrue(plan.TryBeginLayer(new(10, 10), draw, isSeamless: false, out _, out _));
            plan.ReadBelow(0, draw);
            plan.EndLayer(++draw);
            plan.EndLayer(++draw);
            draw++;
        }
    }

    [TestMethod]
    public void AResult_StaysUntilItsLastReader()
    {
        // A chain of five steps. The target shows its end, and also the content at its beginning: only this one stays for so long.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var content = AddResult(plan, 0, []);
        var last = content;
        for (var step = 1; step <= 5; step++)
        {
            last = AddResult(plan, step, [last]);
        }
        plan.Read(content, 6);
        plan.Read(last, 6);
        plan.Complete(7);

        Assert.AreEqual(7, plan.Passes.Length);
        CollectionAssert.AreEqual(new[] { "", "", "1", "2", "3", "4", "0 5" }, GetLastPages(plan));
    }

    [TestMethod]
    public void AnUnusedResult_LeavesAtOnce()
    {
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var content = AddResult(plan, 0, []);
        AddResult(plan, 1, [content]);
        AddResult(plan, 2, []); // Nothing reads it, and nothing reads the one before it
        plan.Read(content, 3);
        plan.Complete(4);
        CollectionAssert.AreEqual(new[] { "", "", "1", "0" }, GetLastPages(plan)); // The first one and the last one have the same page
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AReaderThatIsInterrupted_KeepsAResultForItsLaterDraws(bool readsAgain)
    {
        // The target shows it, a blend mode reads the target, and then the target goes on.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var result = AddResult(plan, 0, []);
        plan.Read(result, 1);
        Assert.IsTrue(plan.TryInterrupt(0, 2));
        if (readsAgain)
        {
            plan.Read(result, 2);
        }
        plan.Complete(3);
        CollectionAssert.AreEqual(readsAgain ? ["", "", "0"] : new[] { "", "0", "" }, GetLastPages(plan));
    }

    [TestMethod]
    public void AResultWithABackdrop_IsCompleteForAllItsReaders()
    {
        // What is in it reads what was drawn before, so it has two parts.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        Assert.IsTrue(plan.TryBeginResult(new(50, 50), 0, isSeamless: false, [], out var page, out _));
        Assert.IsTrue(plan.TryInterrupt(1, 1));
        Assert.IsTrue(plan.TryBeginLayer(new(20, 20), 1, isSeamless: false, out var stepPage, out _));
        plan.ReadBelow(1, 1);
        plan.EndLayer(2);
        var result = plan.EndResult(3);
        var step = AddResult(plan, 3, [result]);
        plan.Read(result, 4);
        plan.Read(step, 4);
        plan.Complete(5);

        LayerPage?[] expected = [page, stepPage, page, plan.Passes[3].Page, null];
        CollectionAssert.AreEqual(expected, plan.Passes.ToArray().Select(pass => pass.Page).ToArray());
        CollectionAssert.AreEqual(new[] { "", "", "1", "", "0 2" }, GetLastPages(plan));
    }

    [TestMethod]
    public void WithPlaceForOnePage_AResultKeepsItsOwn()
    {
        // Each layer is as large as the target, so the pages before it are free again. The first one is read at the end, and must still be there.
        var plan = new LayerPlan { MaxPagesPerLevel = 1 };
        plan.Begin(s_target);
        var result = AddResult(plan, 0, [], s_target);
        var draw = 1;
        for (var i = 0; i < 3; i++)
        {
            Assert.IsTrue(plan.TryBeginLayer(s_target, draw++, isSeamless: false, out _, out _));
            plan.EndLayer(draw++);
        }
        plan.Read(result, draw);
        plan.Complete(draw + 1);

        // Each layer comes after the target has shown the one before it.
        CollectionAssert.AreEqual(new[] { "", "", "1", "", "2", "", "0 3" }, GetLastPages(plan));
    }

    [TestMethod]
    public void EqualGraphs_ShareTheirPages()
    {
        // 50 cards with three steps each, whose last one reads all others. They need as many passes as one card.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var draw = 0;
        for (var card = 0; card < 50; card++)
        {
            var results = new List<int>();
            for (var step = 0; step < 4; step++)
            {
                results.Add(AddResult(plan, draw++, step == 3 ? [.. results] : [.. results.TakeLast(1)], new(10, 10)));
            }
            plan.Read(results[^1], draw);
            draw++;
        }
        plan.Complete(draw);
        Assert.AreEqual(5, plan.Passes.Length);
        CollectionAssert.AreEqual(new[] { "", "", "", "0 1 2", "3" }, GetLastPages(plan));
    }

    [TestMethod]
    public void StepsBesideEachOther_AreNotDeep()
    {
        // Small ones, because all layers of a frame together have a limit for their pixels.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var last = AddResult(plan, 0, [], new(10, 10));
        for (var step = 1; step < 200; step++)
        {
            last = AddResult(plan, step, [last], new(10, 10));
        }
        plan.Read(last, 200);
        plan.Complete(201);
        Assert.AreEqual(RenderLimitKinds.None, plan.OmittedBy);
        Assert.AreEqual(201, plan.Passes.Length);

        // Two pages are alive at the same time: the one that is drawn, and the one that it reads.
        var alive = 0;
        foreach (ref readonly var pass in plan.Passes)
        {
            alive += pass.Page is null ? 0 : 1;
            Assert.IsLessThanOrEqualTo(2, alive);
            for (var page = pass.LastPages; page is not null; page = page.NextLastPage)
            {
                alive--;
            }
        }
        Assert.AreEqual(0, alive);
    }

    [TestMethod]
    public void AGraphInAStep_NeverSharesAPageWithTheStep()
    {
        // The second step of a graph draws the second step of another one, which begins in it. With the depth and the place in the graph as one sum, both would
        // have the same page.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var content = AddResult(plan, 0, [], new(10, 10));
        Assert.IsTrue(plan.TryBeginResult(new(10, 10), 1, isSeamless: false, [content], out var outer, out _));
        plan.Read(content, 1);
        var innerContent = AddResult(plan, 2, [], new(10, 10));
        Assert.IsTrue(plan.TryBeginResult(new(10, 10), 3, isSeamless: false, [innerContent], out var inner, out _));
        plan.Read(innerContent, 3);
        var step = plan.EndResult(4);
        Assert.AreNotSame(outer, inner);
        plan.Read(step, 4);
        plan.Read(plan.EndResult(5), 5);
        plan.Complete(6);
        CollectionAssert.AreEqual(new[] { 0, 0, 2, 1, -1 }, plan.Passes.ToArray().Select(pass => pass.Page?.Index ?? -1).ToArray());
    }

    [TestMethod]
    public void AReadOfTheSamePage_IsRefused()
    {
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var result = AddResult(plan, 0, []);
        Assert.IsTrue(plan.TryBeginResult(new(50, 50), 1, isSeamless: false, [], out _, out _));
        Assert.ThrowsExactly<InvalidOperationException>(() => plan.Read(result, 1)); // It is no source of this one, so both have the same page

        // A layer in it has another page. It is no result, and has no draws.
        Assert.IsTrue(plan.TryBeginLayer(new(50, 50), 1, isSeamless: false, out _, out _));
        plan.Read(result, 1);
        plan.EndLayer(2);
        var empty = plan.EndResult(2);
        Assert.ThrowsExactly<InvalidOperationException>(() => plan.Read(empty, 2));
    }

    [TestMethod]
    public void AReadWithoutAName_IsFoundOnAnyPage()
    {
        // The second result names the first one, so the third one has another page than the first. It named only the second.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var first = AddResult(plan, 0, []);
        var second = AddResult(plan, 1, [first]);
        Assert.IsTrue(plan.TryBeginResult(new(50, 50), 2, isSeamless: false, [second], out _, out _));
        plan.Read(second, 2);
        Assert.IsTrue(LayerPlan.ChecksSources);
        Assert.ThrowsExactly<InvalidOperationException>(() => plan.Read(first, 2));

        // Something interrupts it. It still knows its source, and what began in it before and after.
        var inner = AddResult(plan, 3, []);
        Assert.IsTrue(plan.TryInterrupt(1, 4));
        plan.Read(inner, 4);
        plan.Read(second, 4);
        plan.Read(AddResult(plan, 5, [inner]), 6);
        Assert.ThrowsExactly<InvalidOperationException>(() => plan.Read(first, 6));
        plan.EndResult(7);
        plan.Read(first, 7); // The target can read all
    }

    [TestMethod]
    public void LayersAroundAResult_CanShareAPageInTwoPasses()
    {
        // A is in a result, and B is as deep and reads this result. Their page is drawn, the result reads it, and then it is drawn again.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        Assert.IsTrue(plan.TryBeginResult(new(50, 50), 0, isSeamless: false, [], out var resultPage, out _));
        Assert.IsTrue(plan.TryBeginLayer(new(10, 10), 0, isSeamless: false, out var a, out var placeOfA));
        plan.EndLayer(1);
        var result = plan.EndResult(2);
        Assert.IsTrue(plan.TryBeginLayer(new(50, 50), 2, isSeamless: false, out var around, out _));
        Assert.IsTrue(plan.TryBeginLayer(new(10, 10), 2, isSeamless: false, out var b, out var placeOfB));
        plan.Read(result, 2);
        plan.EndLayer(3);
        plan.EndLayer(4);
        plan.Complete(5);

        Assert.AreSame(a, b);
        Assert.AreNotEqual(placeOfA, placeOfB);
        LayerPage?[] expected = [a, resultPage, a, around, null];
        CollectionAssert.AreEqual(expected, plan.Passes.ToArray().Select(pass => pass.Page).ToArray());
        Assert.IsTrue(plan.IsFirst(0));
        Assert.IsFalse(plan.IsFirst(2));
        CollectionAssert.AreEqual(new[] { "", "", $"{resultPage.Index}", $"{a.Index}", $"{around.Index}" }, GetLastPages(plan));
    }

    [TestMethod]
    public void APageThatIsDrawnAgain_KeepsWhatIsReadLater()
    {
        // Both contents have the same page. The first one is needed early for a chain, and again at the end. The second one is only drawn at the end.
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var first = AddResult(plan, 0, [], new(10, 10));
        var last = AddResult(plan, 2, [AddResult(plan, 1, [first], new(10, 10))], new(10, 10));
        var second = AddResult(plan, 3, [], new(10, 10));
        plan.Read(last, 4);
        plan.Read(first, 4);
        plan.Read(second, 4);
        plan.Complete(5);
        CollectionAssert.AreEqual(new[] { 0, 1, 0, 2, -1 }, plan.Passes.ToArray().Select(pass => pass.Page?.Index ?? -1).ToArray());
        Assert.IsFalse(plan.IsFirst(2)); // So it is not cleared
        CollectionAssert.AreEqual(new[] { "", "", "", "1", "0 2" }, GetLastPages(plan));
    }

    [TestMethod]
    public void EqualGraphsAtDifferentDepths_ShareTheirPages()
    {
        var plan = new LayerPlan();
        plan.Begin(s_target);
        var draw = 0;
        for (var depth = 0; depth < 5; depth++)
        {
            for (var i = 0; i < depth; i++)
            {
                Assert.IsTrue(plan.TryBeginLayer(new(10, 10), draw, isSeamless: false, out _, out _));
            }
            var last = AddResult(plan, draw++, [], new(10, 10));
            for (var step = 0; step < 3; step++)
            {
                last = AddResult(plan, draw++, [last], new(10, 10));
            }
            plan.Read(last, draw);
            draw++;
            for (var i = 0; i < depth; i++)
            {
                plan.EndLayer(draw++);
            }
        }
        plan.Complete(draw);
        Assert.AreEqual(4, plan.Passes.ToArray().Select(pass => pass.Page).Where(page => page?.Number > 0).Distinct().Count());
    }

    // A layer with one draw, which reads others.
    private static int AddResult(LayerPlan plan, int draw, int[] sources, Size32? size = null)
    {
        Assert.IsTrue(plan.TryBeginResult(size ?? new(50, 50), draw, isSeamless: false, sources, out _, out _));
        foreach (var input in sources)
        {
            plan.Read(input, draw);
        }
        return plan.EndResult(draw + 1);
    }

    // For each pass, the pages that are free after it.
    private static string[] GetLastPages(LayerPlan plan)
    {
        var result = new List<string>();
        foreach (ref readonly var pass in plan.Passes)
        {
            var pages = new List<int>();
            for (var page = pass.LastPages; page is not null; page = page.NextLastPage)
            {
                pages.Add(page.Index);
            }
            result.Add(string.Join(' ', pages.Order()));
        }
        return [.. result];
    }

    [TestMethod]
    public void AMode_WaitsForTheSolidTilesOfANewPath()
    {
        // The middle of this path is opaque. Its tiles become ready after the rectangle of the other card.
        var recorder = new PictureRecorder();
        recorder.Fill(new PathBuilder().AddPolygon(new(0, 0), new(240, 2), new(240, 240), new(2, 240)).Build(), Colors.Teal);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(new(100, 100, 120, 120), Colors.Red);
        }
        recorder.FillRect(new(300, 100, 320, 120), Colors.Teal);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(new(300, 100, 320, 120), Colors.Red);
        }
        var frame = new FrameBuilder(new TileCache(new()));
        frame.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 400, 300), hasDepth: true);
        var plan = frame.Layers;
        plan.Complete(frame.Draws.Count, frame);
        Assert.AreEqual(2, plan.Passes.Length);
        Assert.AreEqual(2, plan.Passes[1].UseCount);
        Assert.IsFalse(plan.SplitsLayer(0));
        Assert.IsFalse(plan.SplitsLayer(1));
        Assert.IsTrue(plan.SplitsLayer(2));
        Assert.IsTrue(plan.SplitsLayer(3));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DrawsWithOnePaint_StayInThePassWithTheirTexture(bool tiledClip)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(100, 100, 120, 120), Colors.Teal);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(new(100, 100, 120, 120), Colors.Red);
        }
        // Only the second draw touches the first card. The first draw binds the texture, even if it has no pixels.
        if (tiledClip)
        {
            using var clip = recorder.Clip(new PathBuilder().AddPolygon(new(0, 0), new(240, 2), new(240, 240), new(2, 240)).Build());
            using var layer = recorder.Layer(0.5f);
            recorder.FillRect(new(100, 100, 120, 120), Colors.Red);
            recorder.FillRect(new(100, 100, 120, 120), Colors.Blue);
        }
        else
        {
            var image = Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) => pixels.Fill(90));
            recorder.FillRoundedRect(new(new RectF64(0, 0, 240, 240), 12), new ImagePattern(image));
        }
        recorder.FillRect(new(300, 100, 320, 120), Colors.Teal);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(new(300, 100, 320, 120), Colors.Red);
        }
        var frame = new FrameBuilder(new TileCache(new())) { MinAreaPixels = 1 };
        frame.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 400, 300), hasDepth: true);
        var plan = frame.Layers;
        plan.Complete(frame.Draws.Count, frame);
        Assert.AreEqual(tiledClip ? 3 : 2, plan.Passes.Length);
        var draw = frame.Images.Uses[0].Draw;
        Assert.IsTrue(plan.GetRanges(plan.Passes[^1]).ToArray().Any(range => range.First <= draw && draw + 1 < range.End));
        if (!tiledClip)
        {
            var area = plan.GetUses(plan.Passes[^1])[1];
            Assert.AreEqual(BlendWay.Area, area.Way);
            Assert.AreEqual(draw + 1, area.FirstDraw);
        }
    }

    [TestMethod]
    public void AColorInATiledClip_ComesAfterTheModeBelowIt()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(100, 100, 220, 120), Colors.Teal);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(new(100, 100, 220, 120), Colors.Red);
        }

        // The clip cuts the right end of the rectangle, and its left end is inside. Not all of it is opaque, so its two draws have their instances in one list, and
        // the ones of the second draw come first.
        using (recorder.Clip(new PathBuilder().AddPolygon(new(0, 0), new(160, 0), new(170, 240), new(0, 240)).Build()))
        {
            recorder.FillRect(new(100, 100, 220, 120), Colors.Blue.WithAlpha(0.5f));
        }
        recorder.FillRect(new(300, 100, 320, 120), Colors.Teal);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(new(300, 100, 320, 120), Colors.Red);
        }
        var frame = new FrameBuilder(new TileCache(new()));
        frame.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 400, 300), hasDepth: true);
        var plan = frame.Layers;
        plan.Complete(frame.Draws.Count, frame);
        Assert.AreEqual(6, frame.Draws.Count);
        Assert.AreEqual(2, plan.Passes.Length);
        Assert.AreSequenceEqual(new DrawRange[] { new(0, 1), new(4, 5) }, plan.GetRanges(plan.Passes[0]).ToArray());
        Assert.AreSequenceEqual(new DrawRange[] { new(1, 4), new(5, 6) }, plan.GetRanges(plan.Passes[1]).ToArray());
    }

    [TestMethod]
    public void WhenBothGroupsMove_ABackdropStillReadsBeforeTheNextCard()
    {
        var plan = new LayerPlan { ContinuesTarget = true };
        var drawn = new DrawnPixels();
        var left = new Rect32(0, 0, 16, 16);
        var right = new Rect32(64, 0, 80, 16);
        plan.Begin(s_target);
        drawn.Pixels.Add(0, left);
        Assert.IsTrue(plan.TryBeginLayer(s_target, 1, isSeamless: false, out var page, out _));
        drawn.Pixels.Add(1, left);
        Assert.IsTrue(plan.TryInterrupt(1, 2));
        AddMode(2, left);
        plan.ReadBelow(0, 3); // Reads the right side of the continued target into the left of the layer.
        drawn.Pixels.Add(3, left);
        drawn.Pixels.Add(4, right);
        Assert.IsTrue(plan.TryInterrupt(1, 5));
        AddMode(5, right);
        Assert.IsTrue(plan.TryInterrupt(0, 6));
        plan.EndLayer(6);
        AddMode(6, left);
        drawn.Pixels.Add(7, right);
        Assert.IsTrue(plan.TryInterrupt(0, 8));
        AddMode(8, right);
        plan.Complete(9, drawn);

        Assert.AreEqual(4, plan.Passes.Length);
        Assert.AreSame(page, plan.Passes[0].Page);
        Assert.AreSame(page, plan.Passes[1].Page);
        Assert.AreEqual(3, page.LastPass);

        void AddMode(int draw, Rect32 pixels)
        {
            drawn.Pixels.Add(draw, pixels);
            plan.AddUse(new() { Mode = BlendMode.Difference, Way = BlendWay.Copy, FirstDraw = draw, EndDraw = draw + 1, Pixels = pixels });
        }
    }

    [TestMethod]
    [DataRow(1, 16158138396403798133ul)]
    [DataRow(2, 4769076078892903163ul)]
    [DataRow(4, 12177199066619518352ul)]
    public void RandomLayers_AreCompleteWhenTheyAreRead(int maxPages, ulong expectedHash)
    {
        // The hash is the one of the plan before it knew results: layers without them still have the same pages and passes.
        var (passes, _, _, hash) = CheckRandomFrames(maxPages, hasResults: false, isFull: false);
        Assert.IsGreaterThan(maxPages == 1 ? 20 : 10, passes.Max());
        Assert.AreEqual(expectedHash, hash);
    }

    [TestMethod]
    [DataRow(1, false, false)]
    [DataRow(4, false, false)]
    [DataRow(1, true, false)]
    [DataRow(2, true, false)]
    [DataRow(4, true, false)]
    [DataRow(2, true, true)]
    public void RandomModes_ReadWhatIsBelowThem(int maxPages, bool hasResults, bool isFull)
    {
        // The same frames, without and with draws that go into an earlier segment
        var before = CheckRandomFrames(maxPages, hasResults, isFull, hasModes: true);
        var after = CheckRandomFrames(maxPages, hasResults, isFull, hasModes: true, movesDraws: true);
        Assert.IsGreaterThan(isFull ? 5 : 250, CountLess(after.Passes, before.Passes));

        // The pages of the layers can be drawn at other times than before, so a few frames need more passes or textures
        Assert.IsLessThan(5, CountLess(before.Passes, after.Passes));
        Assert.IsLessThan(20, CountLess(before.Textures, after.Textures));

        // The limit for passes in a row was already checked when the segments were made
        Assert.AreEqual(0, CountLess(before.Rows, after.Rows));

        static int CountLess(List<int> left, List<int> right) => left.Zip(right).Count(frame => frame.First < frame.Second);
    }

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(2, false)]
    [DataRow(4, false)]
    [DataRow(1, true)]
    [DataRow(2, true)]
    public void RandomResults_AreCompleteForAllTheirReaders(int maxPages, bool isFull)
    {
        var (passes, _, _, _) = CheckRandomFrames(maxPages, hasResults: true, isFull);
        Assert.IsGreaterThan(20, passes.Max());
    }

    // Runs the passes of random frames as a GPU would, and looks at each place when it is read: it must have all draws of its layer, and nothing else. If it is
    // full, a page only has place for one layer. With modes, some draws read what is below their own pixels, and backdrops read a part of what is below them.
    private static (List<int> Passes, List<int> Rows, List<int> Textures, ulong Hash) CheckRandomFrames(int maxPages, bool hasResults, bool isFull, bool hasModes = false, bool movesDraws = false)
    {
        var (target, scale) = hasModes ? (new(1000, 600), 5) : (s_target, 1); // Enough for some cells beside each other
        var random = new RandomNumbers(maxPages);
        var plan = new LayerPlan { MaxPagesPerLevel = maxPages };
        var (passes, rows, textures, hash) = (new List<int>(), new List<int>(), new List<int>(), 14695981039346656037);
        for (var i = 0; i < 1000; i++)
        {
            plan.Begin(target);
            var layers = new List<Layer> { new() { Place = Rect32.FromSize(0, 0, target.Width, target.Height) } };
            var drawn = new DrawnPixels();
            var modes = new HashSet<int>();
            var open = new Stack<Layer>(layers);
            var readers = new Dictionary<int, Layer[]>();
            var results = new List<Layer>();
            var backdrops = new Dictionary<int, List<(Layer Layer, int Count, Rect32 Pixels)>>();
            var isLarge = random.NextInt(2) == 0;
            var (draw, left) = (0, random.NextInt(isFull ? 20 : hasModes ? 160 : 80)); // All layers together have a limit for their pixels
            AddLayers(layers[0], 0);
            ReadResult(layers[0]);
            if (movesDraws)
            {
                plan.Complete(draw, drawn);
            }
            else
            {
                plan.Complete(draw);
            }
            Assert.AreEqual(RenderLimitKinds.None, plan.OmittedBy);
            textures.Add(CheckPasses(plan, layers, readers, backdrops, modes, hasModes ? drawn : null, draw, target, $"Frame {i}"));
            passes.Add(plan.Passes.Length);
            rows.Add(plan.LongestRow);
            hash = AddToHash(plan, hash);

            // The next draw goes into a layer. Some have a mode that reads what is below, so it must be in a segment that has ended.
            void AddDraw(Layer layer, int level)
            {
                if (hasModes)
                {
                    var pixels = CreatePixels(layer.Place);
                    if (random.NextInt(2) == 0 && !plan.IsSeamless(level))
                    {
                        FinishBelow(layer, level, pixels);
                        modes.Add(draw);
                    }
                    drawn.Pixels.Add(draw, pixels);
                }
                layer.Draws.Add(draw);
            }

            // Draws it, when all layers that it shows have ended.
            void Draw()
            {
                if (modes.Contains(draw))
                {
                    plan.AddUse(new() { Mode = BlendMode.Difference, Way = BlendWay.Copy, FirstDraw = draw, EndDraw = draw + 1, Pixels = drawn.Pixels[draw] });
                }
                draw++;
            }

            // As in the renderer, only what is drawn in the cells of the pixels counts.
            void FinishBelow(Layer layer, int level, Rect32 pixels)
            {
                if (layer.Draws.Skip(layer.FinishedCount).Any(inner => TouchesCells(drawn.Pixels[inner], pixels)))
                {
                    Assert.IsTrue(plan.TryInterrupt(level, draw));
                    layer.FinishedCount = layer.Draws.Count;
                }
            }

            Rect32 CreatePixels(Rect32 place)
            {
                var (left, top) = (place.Left + random.NextInt(place.Width), place.Top + random.NextInt(place.Height));
                return new(left, top, left + 1 + random.NextInt(Math.Min(place.Right - left, 200)), top + 1 + random.NextInt(Math.Min(place.Bottom - top, 200)));
            }

            void AddLayers(Layer layer, int depth)
            {
                for (var count = random.NextInt(hasModes ? 24 : 8); count > 0 && left > 0; count--)
                {
                    left--;
                    if (depth == 6 || random.NextInt(3) == 0 == !hasModes)
                    {
                        AddDraw(layer, plan.Level);
                        Draw();
                        continue;
                    }
                    if (layer.Draws.Count > 0 && !plan.IsSeamless(plan.Level) && random.NextInt(4) == 0)
                    {
                        AddBackdrop(layer);
                        continue;
                    }
                    if (hasResults && random.NextInt(3) == 0)
                    {
                        switch (random.NextInt(3))
                        {
                            case 0:
                                AddGraph(layer, depth);
                                break;
                            case 1:
                                AddResult([.. results.Where(_ => random.NextInt(4) == 0)], depth);
                                break;
                            default:
                                ReadResult(layer);
                                break;
                        }
                        continue;
                    }
                    var inner = BeginLayer(sources: null);
                    AddLayers(inner, depth + 1);
                    var isShown = inner.Draws.Count > 0 && random.NextInt(10) > 0;
                    if (isShown)
                    {
                        AddDraw(layer, plan.Level - 1);
                    }
                    plan.EndLayer(draw);
                    open.Pop();
                    if (isShown)
                    {
                        readers.Add(draw, [inner]);
                        Draw();
                    }
                }
            }

            // With sources it is a result.
            Layer BeginLayer(Layer[]? sources)
            {
                var isSeamless = random.NextInt(4) == 0;
                var size = isLarge ? new Size32(100 + random.NextInt(101), 50 + random.NextInt(51)) : new(1 + random.NextInt(60), 1 + random.NextInt(40));
                size = isFull ? target : new(size.Width * scale, size.Height * scale);
                LayerPage page;
                Point32 place;
                Assert.IsTrue(sources is null
                    ? plan.TryBeginLayer(size, draw, isSeamless, out page, out place)
                    : plan.TryBeginResult(size, draw, isSeamless, Array.ConvertAll(sources, source => source.Result), out page, out place));
                var layer = new Layer { Page = page, Place = Rect32.FromSize(place.X, place.Y, size.Width, size.Height), Sources = sources?.ToList() };
                layers.Add(layer);
                open.Push(layer);
                return layer;
            }

            // Nobody may read an empty one, which has no texture. The results around it can read it, although they did not know it when they began.
            void EndResult(Layer layer)
            {
                Assert.AreEqual(layer.Draws.Count > 0, plan.HasDraws(draw));
                layer.Result = plan.EndResult(draw);
                Assert.AreSame(layer, open.Pop());
                if (layer.Draws.Count > 0)
                {
                    results.Add(layer);
                    foreach (var around in open)
                    {
                        around.Sources?.Add(layer);
                    }
                }
            }

            // It reads some of its sources, and has anything else, also other results.
            void AddResult(Layer[] sources, int depth)
            {
                var result = BeginLayer(sources);
                AddLayers(result, depth + 1);
                foreach (var source in sources)
                {
                    if (random.NextInt(2) == 0)
                    {
                        Read(result, source);
                        AddLayers(result, depth + 1);
                    }
                }
                EndResult(result);
            }

            // The target and other layers can read all results, however deep they are.
            void ReadResult(Layer layer)
            {
                if ((layer.Sources ?? results) is { Count: > 0 } sources)
                {
                    Read(layer, sources[random.NextInt(sources.Count)]);
                }
            }

            // The same one twice is no error.
            void Read(Layer layer, params Layer[] inputs)
            {
                AddDraw(layer, plan.Level);
                foreach (var input in inputs)
                {
                    plan.Read(input.Result, draw);
                }
                readers.Add(draw, inputs);
                Draw();
            }

            // Steps beside each other. Each one reads one or two of those before it, and can have layers and graphs of its own. The layer around them shows the
            // last one, and maybe others.
            void AddGraph(Layer layer, int depth)
            {
                var steps = new List<Layer>();
                for (var count = 1 + random.NextInt(6); count > 0; count--, left--)
                {
                    Layer[] inputs = steps.Count == 0 ? [] : [steps[random.NextInt(steps.Count)], steps[random.NextInt(steps.Count)]];
                    var step = BeginLayer(inputs);
                    if (inputs.Length > 0)
                    {
                        Read(step, inputs);
                    }
                    else
                    {
                        AddDraw(step, plan.Level);
                        Draw();
                    }
                    if (random.NextInt(3) == 0)
                    {
                        AddLayers(step, depth + 1);
                    }
                    EndResult(step);
                    steps.Add(step);
                }
                Read(layer, steps[^1]);
                for (var count = random.NextInt(3); count > 0; count--)
                {
                    Read(layer, steps[random.NextInt(steps.Count)]);
                }
            }

            // Each step is a layer in the one after it, and the first one reads all that the layer around them has. With modes, it reads some pixels of it, and
            // maybe also of the layers around that one.
            void AddBackdrop(Layer layer)
            {
                var (level, below) = (plan.Level, new List<(Layer Layer, int Count, Rect32 Pixels)>());
                var (around, levels) = (open.ToArray(), new List<int>());
                if (hasModes)
                {
                    var lowest = level;
                    while (lowest > 0 && !plan.IsSeamless(lowest - 1) && random.NextInt(3) > 0)
                    {
                        lowest--;
                    }
                    for (; lowest <= level; lowest++)
                    {
                        var other = around[level - lowest];
                        var pixels = CreatePixels(other.Place);
                        FinishBelow(other, lowest, pixels);
                        if (plan.HasDrawsBefore(lowest))
                        {
                            levels.Add(lowest);
                            below.Add((other, other.Draws.Count, pixels));
                        }
                    }
                    if (levels.Count == 0)
                    {
                        return;
                    }
                }
                else
                {
                    if (layer.Draws.Count > layer.FinishedCount)
                    {
                        Assert.IsTrue(plan.TryInterrupt(level, draw));
                        layer.FinishedCount = layer.Draws.Count;
                    }
                    Assert.IsTrue(plan.HasDrawsBefore(level));
                    levels.Add(level);
                    below.Add((layer, layer.Draws.Count, layer.Place));
                }
                var steps = new Layer[1 + random.NextInt(3)];
                foreach (ref var step in steps.AsSpan())
                {
                    var size = new Size32(1 + random.NextInt(60), 1 + random.NextInt(40));
                    size = isFull ? target : size;
                    Assert.IsTrue(plan.TryBeginLayer(size, draw, isSeamless: false, out var page, out var place));
                    step = new() { Page = page, Place = Rect32.FromSize(place.X, place.Y, size.Width, size.Height) };
                    layers.Add(step);
                }
                foreach (var other in levels)
                {
                    plan.ReadBelow(other, draw);
                }
                backdrops.Add(draw, below);
                for (var i = steps.Length - 1; i >= 0; i--)
                {
                    AddDraw(steps[i], plan.Level);
                    Draw();
                    if (i == 0)
                    {
                        AddDraw(layer, level); // Its mode can end the segment before the last step ends
                    }
                    plan.EndLayer(draw);
                    readers.Add(draw, [steps[i]]);
                }
                Draw();
            }
        }
        return (passes, rows, textures, hash);
    }

    private static bool TouchesCells(Rect32 left, Rect32 right) => GetCells(left).IntersectsWith(GetCells(right));

    private static Rect32 GetCells(Rect32 pixels) => new(pixels.Left >> 5, pixels.Top >> 5, (pixels.Right + 31) >> 5, (pixels.Bottom + 31) >> 5);

    // The pages, the draws and the end of the pages of all passes.
    private static ulong AddToHash(LayerPlan plan, ulong hash)
    {
        foreach (ref readonly var pass in plan.Passes)
        {
            Add(pass.Page?.Index ?? -1);
            Add(pass.Page?.Size.Width ?? 0);
            Add(pass.Page?.Size.Height ?? 0);
            foreach (var range in plan.GetRanges(pass))
            {
                Add(range.First);
                Add(range.End);
            }
            for (var page = pass.LastPages; page is not null; page = page.NextLastPage)
            {
                Add(page.Index);
            }
        }
        return hash;

        void Add(int value) => hash = (hash ^ (uint)value) * 1099511628211;
    }

    // The pixels are null if a draw changes all of its layer. Returns how many textures the pages need.
    private static int CheckPasses(LayerPlan plan, List<Layer> layers, Dictionary<int, Layer[]> readers, Dictionary<int, List<(Layer Layer, int Count, Rect32 Pixels)>> backdrops, HashSet<int> modes,
        DrawnPixels? drawn, int drawCount, Size32 target, string message)
    {
        var done = new int[drawCount];
        Array.Fill(done, -1);
        var isNew = new HashSet<LayerPage>();

        // The draws that the texture of a page has. As in LayerTargets, a page gets the texture of another one after its last pass.
        var alive = new Dictionary<LayerPage, HashSet<int>>();
        var free = new Stack<HashSet<int>>();
        var textureCount = 0;
        var passes = plan.Passes;
        for (var i = 0; i < passes.Length; i++)
        {
            var page = passes[i].Page;
            Assert.AreEqual(i == passes.Length - 1, page is null && i == passes.Length - 1, message);
            if (page is not null)
            {
                Assert.AreEqual(isNew.Add(page), page.FirstPass == i, message);
                Assert.AreEqual(page.FirstPass == i, plan.IsFirst(i), message);
                if (page.FirstPass == i)
                {
                    if (!free.TryPop(out var texture))
                    {
                        (texture, textureCount) = ([], textureCount + 1);
                    }
                    texture.Clear();
                    alive.Add(page, texture);
                }
                Assert.IsTrue(alive.ContainsKey(page), message); // Nothing is drawn after its last pass
            }
            var last = -1;
            foreach (var range in plan.GetRanges(passes[i]))
            {
                Assert.IsTrue(range.First > last && range.First < range.End || range == new DrawRange(0, 0), message);
                last = range.End;
                for (var draw = range.First; draw < range.End; draw++)
                {
                    Assert.AreEqual(-1, done[draw], message);
                    done[draw] = i;
                    if (page is not null)
                    {
                        alive[page].Add(draw);
                    }
                    foreach (var layer in readers.GetValueOrDefault(draw, []))
                    {
                        Assert.AreNotSame(page, layer.Page, message);
                        Assert.IsTrue(alive.TryGetValue(layer.Page!, out var texture), message);
                        Assert.IsTrue(layer.Draws.TrueForAll(inner => done[inner] >= 0 && done[inner] < i && texture!.Contains(inner)), message);
                    }
                    foreach (var below in backdrops.GetValueOrDefault(draw, []))
                    {
                        // What was drawn before it is there, and nothing of what comes later.
                        Assert.AreNotSame(page, below.Layer.Page, message);
                        Assert.IsTrue(below.Layer.Page is null || alive.ContainsKey(below.Layer.Page), message);
                        for (var j = 0; j < below.Layer.Draws.Count; j++)
                        {
                            var other = below.Layer.Draws[j];
                            if (drawn is null || drawn.Pixels[other].IntersectsWith(below.Pixels))
                            {
                                Assert.AreEqual(j < below.Count, done[other] >= 0, message);
                            }
                        }
                    }
                }
            }
            for (var old = passes[i].LastPages; old is not null; old = old.NextLastPage)
            {
                Assert.AreEqual(i, old.LastPass, message);
                Assert.IsTrue(alive.Remove(old, out var texture), message);
                free.Push(texture!);
            }
        }
        Assert.IsEmpty(alive, message);

        // Each draw is in the target of its layer, in the right order, and no two layers have the same pixels.
        foreach (var layer in layers)
        {
            for (var i = 0; i < layer.Draws.Count; i++)
            {
                var draw = layer.Draws[i];
                Assert.AreSame(layer.Page, passes[done[draw]].Page, message);
                for (var j = 0; j < i; j++)
                {
                    var before = layer.Draws[j];
                    if (drawn is null || drawn.Pixels[before].IntersectsWith(drawn.Pixels[draw]))
                    {
                        // A mode reads a copy that is made before its pass.
                        Assert.IsGreaterThanOrEqualTo(modes.Contains(draw) ? done[before] + 1 : done[before], done[draw], message);
                    }
                }
            }
        }
        foreach (var page in layers.Skip(1).GroupBy(layer => layer.Page))
        {
            var places = page.Select(layer => layer.Place).ToArray();
            for (var i = 0; i < places.Length; i++)
            {
                Assert.IsTrue(places[i].Right <= page.Key!.Size.Width && places[i].Bottom <= page.Key.Size.Height && places[i].Right <= target.Width && places[i].Bottom <= target.Height, message);
                for (var j = 0; j < i; j++)
                {
                    Assert.IsTrue(Rect32.Intersect(places[i], places[j]).IsEmpty, message);
                }
            }
        }
        return textureCount;
    }

    private sealed class DrawnPixels : IDrawnPixels
    {
        public Dictionary<int, Rect32> Pixels { get; } = [];

        public int GetPixels(int draw, ref UnsafeList<Rect32> pixels)
        {
            pixels.Add(Pixels[draw]);
            return draw + 1;
        }
    }

    private sealed class Layer
    {
        public LayerPage? Page { get; init; }

        public Rect32 Place { get; init; }

        public List<int> Draws { get; } = [];

        /// <summary>How many of the draws a backdrop can read without another interruption.</summary>
        public int FinishedCount { get; set; }

        /// <summary>What the plan calls it, if several draws can read it.</summary>
        public int Result { get; set; }

        /// <summary>If it is one of those, the results that its own draws can read. Null for others, which can read all.</summary>
        public List<Layer>? Sources { get; init; }
    }
}
