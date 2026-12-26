using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the passes of a frame with layers. No GPU is needed.</summary>
[TestClass]
public sealed class LayerPlanTests
{
    private static readonly Size32 s_target = new(200, 100);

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
        plan.Begin(s_target);
        var draw = 0;
        Assert.IsTrue(plan.TryBeginLayer(s_target, draw, isSeamless: true, out var outer, out _));
        for (var i = 0; i < children; i++)
        {
            Assert.IsTrue(plan.TryBeginLayer(s_target, ++draw, isSeamless: false, out var page, out var place));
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
        plan.Begin(s_target);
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

        plan.Begin(s_target);
        var count = 0;
        for (; count < 1000 && plan.TryBeginLayer(s_target, count, isSeamless: false, out _, out _); count++)
        {
            plan.EndLayer(count + 1);
        }
        Assert.AreEqual(64, count);
        Assert.AreEqual(RenderLimitKinds.LayerPixels, plan.OmittedBy);
        plan.Complete(count + 1);

        // The next frame starts again.
        plan.Begin(s_target);
        Assert.AreEqual(RenderLimitKinds.None, plan.OmittedBy);
        Assert.IsTrue(plan.TryBeginLayer(s_target, 0, isSeamless: false, out _, out _));
        plan.EndLayer(1);
        plan.Complete(2);
        Assert.AreEqual(2, plan.Passes.Length);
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
        var input = builder.GetInstances(pass, isBackdrop ? builder.Instances.AsSpan() : builder.Solids.AsSpan());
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
            plan.ReadBelow(0);
            plan.EndLayer(++draw);
            plan.EndLayer(++draw);
            draw++;
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(4)]
    public void RandomLayers_AreCompleteWhenTheyAreRead(int maxPages)
    {
        // Runs the passes as a GPU would, and looks at each place when it is read: it must have all draws of its layer, and nothing else.
        var random = new RandomNumbers(maxPages);
        var plan = new LayerPlan { MaxPagesPerLevel = maxPages };
        var mostPasses = 0;
        for (var i = 0; i < 1000; i++)
        {
            plan.Begin(s_target);
            var layers = new List<Layer> { new() };
            var readers = new Dictionary<int, Layer>();
            var backdrops = new Dictionary<int, (Layer Layer, int Count)>();
            var isLarge = random.NextInt(2) == 0;
            var (draw, left) = (0, random.NextInt(80));
            AddLayers(layers[0], 0);
            plan.Complete(draw);
            CheckPasses(plan, layers, readers, backdrops, draw, $"Frame {i}");
            mostPasses = Math.Max(mostPasses, plan.Passes.Length);

            void AddLayers(Layer layer, int depth)
            {
                for (var count = random.NextInt(8); count > 0 && left > 0; count--)
                {
                    left--;
                    if (depth == 6 || random.NextInt(3) == 0)
                    {
                        layer.Draws.Add(draw++);
                        continue;
                    }
                    if (layer.Draws.Count > 0 && !plan.IsSeamless(plan.Level) && random.NextInt(4) == 0)
                    {
                        AddBackdrop(layer);
                        continue;
                    }
                    var isSeamless = random.NextInt(4) == 0;
                    var size = isLarge ? new Size32(100 + random.NextInt(101), 50 + random.NextInt(51)) : new(1 + random.NextInt(60), 1 + random.NextInt(40));
                    Assert.IsTrue(plan.TryBeginLayer(size, draw, isSeamless, out var page, out var place));
                    var inner = new Layer { Page = page, Place = Rect32.FromSize(place.X, place.Y, size.Width, size.Height) };
                    AddLayers(inner, depth + 1);
                    plan.EndLayer(draw);
                    layers.Add(inner);
                    if (inner.Draws.Count > 0 && random.NextInt(10) > 0)
                    {
                        readers.Add(draw, inner);
                        layer.Draws.Add(draw++);
                    }
                }
            }

            // Each step is a layer in the one after it, and the first one reads all that the layer around them has.
            void AddBackdrop(Layer layer)
            {
                var level = plan.Level;
                if (layer.Draws.Count > layer.FinishedCount)
                {
                    Assert.IsTrue(plan.TryInterrupt(level, draw));
                    layer.FinishedCount = layer.Draws.Count;
                }
                Assert.IsTrue(plan.HasDrawsBefore(level));
                var steps = new Layer[1 + random.NextInt(3)];
                foreach (ref var step in steps.AsSpan())
                {
                    var size = new Size32(1 + random.NextInt(60), 1 + random.NextInt(40));
                    Assert.IsTrue(plan.TryBeginLayer(size, draw, isSeamless: false, out var page, out var place));
                    step = new() { Page = page, Place = Rect32.FromSize(place.X, place.Y, size.Width, size.Height) };
                    layers.Add(step);
                }
                plan.ReadBelow(level);
                backdrops.Add(draw, (layer, layer.Draws.Count));
                for (var i = steps.Length - 1; i >= 0; i--)
                {
                    steps[i].Draws.Add(draw++);
                    plan.EndLayer(draw);
                    readers.Add(draw, steps[i]);
                }
                layer.Draws.Add(draw++);
            }
        }
        Assert.IsGreaterThan(maxPages == 1 ? 20 : 10, mostPasses);
    }

    private static void CheckPasses(LayerPlan plan, List<Layer> layers, Dictionary<int, Layer> readers, Dictionary<int, (Layer Layer, int Count)> backdrops, int drawCount, string message)
    {
        var done = new int[drawCount];
        Array.Fill(done, -1);
        var isNew = new HashSet<LayerPage>();
        var alive = new HashSet<LayerPage>();
        var passes = plan.Passes;
        for (var i = 0; i < passes.Length; i++)
        {
            var page = passes[i].Page;
            Assert.AreEqual(i == passes.Length - 1, page is null && i == passes.Length - 1, message);
            if (page is not null)
            {
                Assert.AreEqual(isNew.Add(page), page.FirstPass == i, message);
                alive.Add(page);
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
                    if (readers.TryGetValue(draw, out var layer))
                    {
                        Assert.AreNotSame(page, layer.Page, message);
                        Assert.IsTrue(alive.Contains(layer.Page!), message);
                        Assert.IsTrue(layer.Draws.TrueForAll(inner => done[inner] >= 0), message);
                    }
                    if (backdrops.TryGetValue(draw, out var below))
                    {
                        // What was drawn before it is there, and nothing of what comes later.
                        Assert.AreNotSame(page, below.Layer.Page, message);
                        Assert.IsTrue(below.Layer.Page is null || alive.Contains(below.Layer.Page), message);
                        for (var j = 0; j < below.Layer.Draws.Count; j++)
                        {
                            Assert.AreEqual(j < below.Count, done[below.Layer.Draws[j]] >= 0, message);
                        }
                    }
                }
            }
            for (var old = passes[i].LastPages; old is not null; old = old.NextLastPage)
            {
                Assert.AreEqual(i, old.LastPass, message);
                Assert.IsTrue(alive.Remove(old), message);
            }
        }
        Assert.IsEmpty(alive, message);

        // Each draw is in the target of its layer, in the right order, and no two layers have the same pixels.
        foreach (var layer in layers)
        {
            var last = -1;
            foreach (var draw in layer.Draws)
            {
                Assert.AreSame(layer.Page, passes[done[draw]].Page, message);
                Assert.IsGreaterThanOrEqualTo(last, done[draw], message);
                last = done[draw];
            }
        }
        foreach (var page in layers.Skip(1).GroupBy(layer => layer.Page))
        {
            var places = page.Select(layer => layer.Place).ToArray();
            for (var i = 0; i < places.Length; i++)
            {
                Assert.IsTrue(places[i].Right <= page.Key!.Size.Width && places[i].Bottom <= page.Key.Size.Height && places[i].Right <= s_target.Width && places[i].Bottom <= s_target.Height, message);
                for (var j = 0; j < i; j++)
                {
                    Assert.IsTrue(Rect32.Intersect(places[i], places[j]).IsEmpty, message);
                }
            }
        }
    }

    private sealed class Layer
    {
        public LayerPage? Page { get; init; }

        public Rect32 Place { get; init; }

        public List<int> Draws { get; } = [];

        /// <summary>How many of the draws a backdrop can read without another interruption.</summary>
        public int FinishedCount { get; set; }
    }
}
