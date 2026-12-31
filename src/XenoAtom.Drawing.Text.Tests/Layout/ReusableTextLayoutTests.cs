using System.Globalization;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests.Layout;

/// <summary>Tests a layout that is filled again. What it must be is what <see cref="TextLayoutBuilder.Build(TextLayoutOptions)"/> gives.</summary>
[TestClass]
public sealed class ReusableTextLayoutTests
{
    private static readonly FontCollection s_fonts = TextLayoutRandomTests.s_fonts;
    private static readonly TextStyle s_latin = new(new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16));
    private static readonly TextStyle s_wide = s_latin with { LetterSpacing = 1.5, WordSpacing = 2, Decorations = TextDecorations.Underline | TextDecorations.Strikethrough };
    private static readonly TextStyle s_arabic = new(new Font(ShapingCase.GetFace(TestFonts.Arabic), 20), Colors.Red);

    // A small cache loses the glyphs of a text while the builder still works on it, so their memory waits until the next text.
    [TestMethod]
    [DataRow(0L, 1)]
    [DataRow(9000L, 2)]
    [DataRow(12_000L, 3)]
    [DataRow(4L << 20, 4)]
    public void Build_GivesTheSameAsANewLayout(long budget, int seed)
    {
        var random = new Random(seed);
        using var builder = new TextLayoutBuilder(s_fonts, budget);
        using var other = new TextLayoutBuilder(s_fonts);
        var layouts = Enumerable.Range(0, 4).Select(_ => new ReusableTextLayout()).ToArray();
        var expected = new TextLayout?[layouts.Length];
        for (var i = 0; i < 1000; i++)
        {
            var textSeed = random.Next();
            var description = TextLayoutRandomTests.AddText(builder, new Random(textSeed));
            TextLayoutRandomTests.AddText(other, new Random(textSeed));
            for (var j = 0; j < 4; j++)
            {
                var options = TextLayoutRandomTests.CreateOptions(random);
                var message = $"Text {i}.{j}: {description} {options}";
                var index = random.Next(layouts.Length);
                expected[index] = other.Build(options);
                if (j == 2)
                {
                    builder.Build(options); // What a new layout has must not change either.
                }
                builder.Build(options, layouts[index]);
                AssertSame(expected[index]!, layouts[index], message);
                AssertSameAnswers(expected[index]!, layouts[index], random, message);
            }
            for (var j = 0; j < layouts.Length; j++)
            {
                if (expected[j] is { } last)
                {
                    AssertSame(last, layouts[j], $"Layout {j} after text {i}, which another layout has"); // It does not depend on the builder.
                }
            }
        }
    }

    [TestMethod]
    public void NewLayouts_DoNotChange_WhenTheBuilderUsesItsMemoryAgain()
    {
        var random = new Random(5);
        using var builder = new TextLayoutBuilder(s_fonts, 9000);
        var layouts = new List<(TextLayout Layout, string Format)>();
        var reused = new ReusableTextLayout();
        for (var i = 0; i < 300; i++)
        {
            TextLayoutRandomTests.AddText(builder, random);
            var layout = builder.Build(TextLayoutRandomTests.CreateOptions(random));
            layouts.Add((layout, LayoutFormatter.Format(layout)));
            builder.Build(TextLayoutRandomTests.CreateOptions(random), reused);
        }
        foreach (var (layout, format) in layouts)
        {
            Assert.AreEqual(format, LayoutFormatter.Format(layout));
        }
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(32L << 10)]
    public void Build_AllocatesNothing_WithNewTexts(long budget)
    {
        using var builder = new TextLayoutBuilder(s_fonts, budget);
        var layout = new ReusableTextLayout();
        var plain = new TextLayoutOptions { MaxWidth = 150 };
        var narrow = new TextLayoutOptions { MaxWidth = 60, MaxLines = 3, Ellipsis = "\u2026", Alignment = TextAlignment.Justify };
        var backwards = new TextLayoutOptions { MaxWidth = 90, Direction = TextDirection.RightToLeft, Alignment = TextAlignment.Center };
        var number = 0;
        AssertAllocatesNothing(() => Fill(200));

        void Fill(int count)
        {
            Span<char> text = stackalloc char[16];
            for (var i = 0; i < count; i++)
            {
                (++number).TryFormat(text, out var length, "0000000", CultureInfo.InvariantCulture);
                var digits = text[..length];
                builder.Clear().Append("Clicked ", s_latin).Append(digits, s_latin).Append(" times", s_latin).Build(TextLayoutOptions.Default, layout);
                Assert.AreEqual(1, layout.Lines.Length);

                // Marks, a ligature, a soft hyphen, spaces, tabs, a box, other fonts, both directions, and a text that is cut
                builder.Clear().Append(digits, s_wide).Append(" office e\u0301 co\u00ADoperation\tand\n", s_wide).AppendInlineBox(new SizeF64(10, 12), 9, s_latin)
                    .Append("\u65E5\u672C\u8A9E \u05E9\u05DC\u05D5\u05DD ", s_latin).Append(digits, s_arabic).Append(" \u0627\u0644\u0633\u0644\u0627\u0645 \u0639\u0644\u064A\u0643\u0645", s_arabic)
                    .Append(" \U0001F44D\U0001F3FD \u0915\u094D\u0937", s_latin);
                builder.Build(plain, layout);
                builder.Build(narrow, layout);
                builder.Build(backwards, layout);
                if (i % 50 == 0)
                {
                    // Much longer, and then short again
                    builder.Clear();
                    for (var j = 0; j < 200; j++)
                    {
                        builder.Append("many words and ", s_latin).Append(digits, s_wide);
                    }
                    builder.Build(plain, layout);
                }
            }
        }
    }

    // As when a window changes its size: only the lines are made again. The pieces at their ends are shaped, and this text has never left the builder.
    [TestMethod]
    [DataRow(0L)]
    [DataRow(9000L)]
    public void Build_AllocatesNothing_WithOtherWidths(long budget)
    {
        using var builder = new TextLayoutBuilder(s_fonts, budget);
        using var other = new TextLayoutBuilder(s_fonts);
        var options = Enumerable.Range(0, 60).Select(i => new TextLayoutOptions { MaxWidth = 10 + 3 * i, Ellipsis = i % 2 == 0 ? "\u2026" : null, MaxLines = i % 3 == 0 ? 2 : 100 }).ToArray();
        foreach (var target in new[] { builder, other })
        {
            target.Append("office a\tb co\u00ADoperation \u0633\u0644\u0627\u0645\u0639\u0644\u064A\u0643\u0645 ", s_latin).Append("affine \u05E9\u05DC\u05D5\u05DD", s_wide);
        }
        var layout = new ReusableTextLayout();
        AssertAllocatesNothing(() =>
        {
            foreach (var item in options)
            {
                builder.Measure(item);
                builder.Build(item, layout);
            }
        });
        for (var i = 0; i < 3 * options.Length; i++)
        {
            builder.Build(options[i % options.Length], layout);
            AssertSame(other.Build(options[i % options.Length]), layout, $"Width {options[i % options.Length].MaxWidth}");
        }
    }

    [TestMethod]
    public void Draw_Throws_WhenTheTargetFillsTheLayout()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var layout = new ReusableTextLayout();
        builder.Append("a", s_latin).Append("c", s_latin with { Color = Colors.Red }).Build(TextLayoutOptions.Default, layout);
        var target = new FillingTarget(() => builder.Clear().Append("b", s_latin).Append("d", s_arabic).Build(TextLayoutOptions.Default, layout));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.Draw(target, default(PointF64)));
        Assert.AreEqual(1, target.Count);
        Assert.AreEqual("bd", layout.Text.ToString());
    }

    [TestMethod]
    public void AnEmptySpan_DrawsNothing()
    {
        ITextTarget target = new OldTarget(), recorder = new PictureRecorder();
        target.DrawGlyphs(default(GlyphSpan), Colors.Black, Matrix3x2F64.Identity);
        recorder.DrawGlyphs(default(GlyphSpan), Colors.Black, Matrix3x2F64.Identity);
        Assert.IsEmpty(((OldTarget)target).Runs);
        Assert.IsTrue(((PictureRecorder)recorder).Finish().Bounds.IsEmpty);
    }

    [TestMethod]
    public void QuestionsAndDrawing_AllocateNothing()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var layout = new ReusableTextLayout();
        builder.Append("One two \u05E9\u05DC\u05D5\u05DD ", s_wide).Append("three", s_latin).Build(new TextLayoutOptions { MaxWidth = 60 }, layout);
        var recorder = new PictureRecorder();
        var target = recorder.CreateTextTarget(new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue));
        TextLayoutBase common = layout;
        AssertAllocatesNothing(Ask);

        void Ask()
        {
            Span<RectF64> area = stackalloc RectF64[8];
            for (var i = 0; i < 20; i++)
            {
                recorder.Clear();
                common.Draw(recorder, new PointF64(1, 2));
                common.Draw(recorder, new PointF64(1, 2), Colors.Teal);
                common.Draw(target, new PointF64(1, 2));
                var place = common.HitTest(new PointF64(i, i)).Position;
                common.GetCaret(place);
                common.GetPositionLeftOf(place);
                common.GetPositionRightOf(place);
                common.GetWord(place.Index);
                common.GetSelection(new TextRange(0, common.Text.Length), area);
            }
        }
    }

    [TestMethod]
    public void CommonBaseType_WorksForBothLayouts()
    {
        // Closed hierarchy: nobody outside the library can derive from TextLayoutBase.
        Assert.IsTrue(typeof(TextLayoutBase).IsAbstract);
        Assert.IsEmpty(typeof(TextLayoutBase).GetConstructors(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .Where(static ctor => ctor.IsPublic || ctor.IsFamily || ctor.IsFamilyOrAssembly).ToArray());
        Assert.IsTrue(typeof(TextLayout).IsSealed);
        Assert.IsTrue(typeof(ReusableTextLayout).IsSealed);

        using var builder = new TextLayoutBuilder(s_fonts);
        var options = new TextLayoutOptions { MaxWidth = 120, MaxLines = 2, Ellipsis = "\u2026" };
        builder.Append("Hello ", s_wide).AppendInlineBox(new SizeF64(12, 12), 10, s_latin).Append(" world \u05E9\u05DC\u05D5\u05DD extra words", s_latin);
        var fixedLayout = builder.Build(options);
        var reusableLayout = new ReusableTextLayout();
        builder.Build(options, reusableLayout);

        Check(fixedLayout, reusableLayout);

        static void Check(TextLayoutBase expected, TextLayoutBase actual)
        {
            Assert.IsTrue(expected.Text.SequenceEqual(actual.Text));
            Assert.AreEqual((expected.Width, expected.Height, expected.IsTruncated), (actual.Width, actual.Height, actual.IsTruncated));
            Assert.IsTrue(expected.Lines.SequenceEqual(actual.Lines));
            Assert.IsTrue(expected.InlineBoxes.SequenceEqual(actual.InlineBoxes));
            Assert.IsTrue(expected.Decorations.SequenceEqual(actual.Decorations));

            var hitPoint = new PointF64(24, 8);
            var hit = expected.HitTest(hitPoint);
            Assert.AreEqual(hit, actual.HitTest(hitPoint));
            Assert.AreEqual(expected.GetCaret(hit.Position), actual.GetCaret(hit.Position));
            Assert.AreEqual(expected.GetCaret(hit.Position, 2), actual.GetCaret(hit.Position, 2));
            Assert.AreEqual(expected.GetLineIndex(hit.Position), actual.GetLineIndex(hit.Position));
            Assert.AreEqual(expected.GetPositionLeftOf(hit.Position), actual.GetPositionLeftOf(hit.Position));
            Assert.AreEqual(expected.GetPositionRightOf(hit.Position), actual.GetPositionRightOf(hit.Position));
            Assert.AreEqual(expected.GetCharacter(hit.Position.Index), actual.GetCharacter(hit.Position.Index));
            Assert.AreEqual(expected.GetWord(hit.Position.Index), actual.GetWord(hit.Position.Index));

            var range = new TextRange(0, expected.Text.Length);
            CollectionAssert.AreEqual(expected.GetSelection(range), actual.GetSelection(range));

            var expectedPath = new PathBuilder();
            var actualPath = new PathBuilder();
            expected.AddOutline(expectedPath);
            actual.AddOutline(actualPath);
            var expectedBuilt = expectedPath.Build();
            var actualBuilt = actualPath.Build();
            CollectionAssert.AreEqual(expectedBuilt.Verbs.ToArray(), actualBuilt.Verbs.ToArray());
            CollectionAssert.AreEqual(expectedBuilt.Points.ToArray(), actualBuilt.Points.ToArray());

            var r1 = new PictureRecorder();
            var r2 = new PictureRecorder();
            expected.Draw(r1, new PointF64(4, 6));
            actual.Draw(r2, new PointF64(4, 6));
            CollectionAssert.AreEqual(Render(r1), Render(r2));

            r1.Clear();
            r2.Clear();
            expected.Draw(r1, new PointF64(4, 6), Colors.Teal);
            actual.Draw(r2, new PointF64(4, 6), Colors.Teal);
            CollectionAssert.AreEqual(Render(r1), Render(r2));
        }
    }

    [TestMethod]
    public void UnfilledReusable_ThrowsOnAllQueries_AndAddOutlineIsEmpty()
    {
        TextLayoutBase layout = new ReusableTextLayout();
        var path = new PathBuilder();
        layout.AddOutline(path);
        Assert.IsTrue(path.Build().IsEmpty);
        Assert.ThrowsExactly<ArgumentNullException>(() => layout.AddOutline(null!));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.GetSelection(default));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.GetSelection(default, Span<RectF64>.Empty));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.GetLineIndex(default));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.GetPositionLeftOf(default));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.GetPositionRightOf(default));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.GetCharacter(0));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.GetWord(0));
    }

    [TestMethod]
    public void AFailure_LeavesTheOldText()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var layout = new ReusableTextLayout();
        var expected = builder.Append("Before", s_latin).Build();
        builder.Build(TextLayoutOptions.Default, layout);
        builder.Clear().Append("\u0E17\u0E35\u0E48 after", s_latin);
        Assert.ThrowsExactly<NotSupportedException>(() => builder.Build(new TextLayoutOptions { Segmenter = new BrokenSegmenter() }, layout));
        AssertSame(expected, layout, "");

        // And the builder still works.
        var after = builder.Build();
        builder.Build(TextLayoutOptions.Default, layout);
        AssertSame(after, layout, "");
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var layout = new ReusableTextLayout();
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build(TextLayoutOptions.Default, layout));
        builder.Append("a", s_latin);
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Build(null!, layout));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Build(TextLayoutOptions.Default, null!));
        Assert.ThrowsExactly<ArgumentException>(() => builder.Build(new TextLayoutOptions { IncludeTextInGlyphs = true }, layout));

        // Nothing is in it yet.
        Assert.IsTrue(layout.Lines.IsEmpty);
        Assert.AreEqual((0.0, 0.0, 0), (layout.Width, layout.Height, layout.Text.Length));
        layout.Draw(new PictureRecorder(), default(PointF64));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.HitTest(default));
        Assert.ThrowsExactly<InvalidOperationException>(() => layout.GetCaret(default));

        builder.Build(TextLayoutOptions.Default, layout);
        Assert.ThrowsExactly<ArgumentNullException>(() => layout.Draw(null!, default(PointF64)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetWord(2));
        builder.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => builder.Build(TextLayoutOptions.Default, layout));
        Assert.AreEqual("a", layout.Text.ToString());
    }

    [TestMethod]
    public void Build_DefaultOptionsOverload_MatchesDefaultBuild()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var layout = new ReusableTextLayout();
        var expected = builder.Append("Hello world", s_latin).Build();
        builder.Build(layout);
        AssertSame(expected, layout, "Build(ReusableTextLayout)");

        Assert.AreEqual(new OpenTypeTag("wght"), OpenTypeTag.Parse("wght".AsSpan()));
        Assert.ThrowsExactly<ArgumentException>(() => OpenTypeTag.Parse("".AsSpan()));
        Assert.IsFalse(FontFace.TryLoad(ReadOnlyMemory<byte>.Empty, out _));
        Assert.IsFalse(FontFace.TryLoad(ReadOnlyMemory<byte>.Empty, 0, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontFace.TryLoad(ReadOnlyMemory<byte>.Empty, -1, out _));
    }

    [TestMethod]
    public void ATargetThatOnlyKnowsRuns_GetsRunsOfItsOwn()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var layout = new ReusableTextLayout();
        var expected = builder.Append("One", s_latin).Append(" two", s_wide).Build();
        builder.Build(TextLayoutOptions.Default, layout);
        OldTarget first = new(), second = new();
        expected.Draw(first, new PointF64(3, 4));
        layout.Draw(second, new PointF64(3, 4));
        builder.Clear().Append("XYZ and more", s_arabic).Build(TextLayoutOptions.Default, layout);

        Assert.HasCount(first.Runs.Count, second.Runs);
        foreach (var (run, other) in first.Runs.Zip(second.Runs))
        {
            CollectionAssert.AreEqual(run.Glyphs.ToArray(), other.Glyphs.ToArray());
            CollectionAssert.AreEqual(run.Positions.ToArray(), other.Positions.ToArray());
        }
    }

    [TestMethod]
    public void WhatIsRecorded_DoesNotChange_WhenTheLayoutIsFilledAgain()
    {
        using var builder = new TextLayoutBuilder(s_fonts, 0);
        var layout = new ReusableTextLayout();
        var random = new Random(8);
        RedrawHistory history = new(), expectedHistory = new();
        var options = new RenderOptions();
        var changed = 0;
        for (var i = 0; i < 60; i++)
        {
            TextLayoutRandomTests.AddText(builder, random);
            var layoutOptions = new TextLayoutOptions { MaxWidth = 140 };
            builder.Build(layoutOptions, layout);
            var expected = new PictureRecorder();
            builder.Build(layoutOptions).Draw(expected, new PointF64(4, 4));
            var pixels = Render(expected.Finish());

            PictureRecorder recorder = new(), first = new(), nested = new();
            layout.Draw(first, new PointF64(4, 4));
            layout.Draw(recorder, new PointF64(4, 4));
            nested.Draw(first);
            var picture = first.Finish();

            builder.Clear().Append($"Something else {i}", s_wide).Build(layoutOptions, layout);
            var other = new PictureRecorder();
            layout.Draw(other, new PointF64(4, 4));
            CollectionAssert.AreEqual(pixels, Render(picture), $"Picture {i}");
            CollectionAssert.AreEqual(pixels, Render(recorder), $"Recorder {i}");
            CollectionAssert.AreEqual(pixels, Render(nested), $"Recorder in a recorder {i}");

            // A history finds the change of a layout that is the same object.
            history.Update(recorder, options);
            history.GetArea(new Size32(160, 120), 1);
            history.EndFrame(default);
            history.Update(other, options);
            var area = history.GetArea(new Size32(160, 120), 1);
            changed += area.IsEmpty ? 0 : 1;
            history.EndFrame(default);
            Assert.IsFalse(area.IsEmpty, $"Text {i} has changed");
            history.Update(other, options);
            Assert.IsTrue(history.GetArea(new Size32(160, 120), 1).IsEmpty, $"Text {i} is the same");
            history.EndFrame(default);
        }
        Assert.AreEqual(60, changed);
    }

    /// <summary>One thread fills the layout and records it, and the other one draws what the first one recorded before, as in XenoAtom.UI.</summary>
    [TestMethod]
    public void OneThreadFills_WhileAnotherOneDraws()
    {
        const int Count = 400;
        using var builder = new TextLayoutBuilder(s_fonts, 9000);
        var options = new TextLayoutOptions { MaxWidth = 140 };
        string[] texts = ["Clicked 1 time", "12.5 office AV", "\u05E9\u05DC\u05D5\u05DD one two three four five six", "\u0633\u0644\u0627\u0645 a", "\u65E5\u672C\u8A9E"];
        var expected = texts.Select(text =>
        {
            var recorder = new PictureRecorder();
            TextLayout.Create(text, s_latin, options).Draw(recorder, new PointF64(4, 4));
            using var other = new TextLayoutBuilder(s_fonts);
            recorder.Clear();
            other.Append(text, s_latin).Build(options).Draw(recorder, new PointF64(4, 4));
            return Render(recorder);
        }).ToArray();

        // Two recorders that change their place, as with a window that is drawn while the next frame is recorded
        using var free = new SemaphoreSlim(2);
        using var ready = new SemaphoreSlim(0);
        var recorders = new[] { new PictureRecorder(), new PictureRecorder() };
        var drawn = 0;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                for (var i = 0; i < Count; i++)
                {
                    ready.Wait();
                    CollectionAssert.AreEqual(expected[i % texts.Length], Render(recorders[i % 2]), $"Frame {i}");
                    drawn++;
                    free.Release();
                }
            }
            catch (Exception exception)
            {
                failure = exception;
                free.Release(Count);
            }
        });
        thread.Start();
        var layout = new ReusableTextLayout();
        for (var i = 0; i < Count; i++)
        {
            free.Wait();
            if (failure is not null)
            {
                break;
            }
            builder.Clear().Append(texts[i % texts.Length], s_latin).Build(options, layout);
            recorders[i % 2].Clear();
            layout.Draw(recorders[i % 2], new PointF64(4, 4));
            ready.Release();

            // The other thread draws now, and the layout already gets the next text.
            for (var j = 1; j < 4; j++)
            {
                builder.Clear().Append(texts[(i + j) % texts.Length], s_wide).Build(options, layout);
            }
        }
        thread.Join();
        Assert.IsNull(failure, failure?.ToString());
        Assert.AreEqual(Count, drawn);
    }

    /// <summary>Runs an action until it allocates nothing. Code that the JIT has not optimized yet still puts some values into objects.</summary>
    private static void AssertAllocatesNothing(Action action)
    {
        var allocated = 0L;
        Assert.IsTrue(SpinWait.SpinUntil(() => (allocated = AllocatedBytes.Count(action, action)) == 0, TimeSpan.FromSeconds(60)), $"{allocated} bytes");
    }

    private static byte[] Render(Picture picture)
    {
        var recorder = new PictureRecorder();
        recorder.Draw(picture);
        return Render(recorder);
    }

    private static byte[] Render(PictureRecorder recorder)
    {
        var pixels = new byte[160 * 120 * 4];
        new BitmapRenderer { MaxThreads = 1 }.Render(new BitmapSpan(new Size32(160, 120), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, pixels), recorder);
        return pixels;
    }

    private static void AssertSame(TextLayout expected, ReusableTextLayout actual, string message)
    {
        Assert.IsTrue(actual.Text.SequenceEqual(expected.Text), message);
        Assert.AreEqual((expected.Width, expected.Height, expected.IsTruncated), (actual.Width, actual.Height, actual.IsTruncated), message);
        Assert.IsTrue(expected.Lines.SequenceEqual(actual.Lines), message);
        Assert.IsTrue(expected.InlineBoxes.SequenceEqual(actual.InlineBoxes), message);
        Assert.IsTrue(expected.Decorations.SequenceEqual(actual.Decorations), message);
        Assert.AreEqual(expected.Runs.Length, actual.Runs.Length, message);
        for (var i = 0; i < expected.Runs.Length; i++)
        {
            var run = expected.Runs[i];
            Assert.AreEqual(run with { Glyphs = null }, actual.Runs[i], message);
            var glyphs = actual.GetGlyphs(i);
            Assert.AreEqual(run.Glyphs?.Count ?? 0, glyphs.Glyphs.Length, message);
            if (run.Glyphs is { } expectedGlyphs)
            {
                Assert.AreSame(expectedGlyphs.Source, glyphs.Source, message);
                Assert.AreEqual(expectedGlyphs.Size, glyphs.Size, message);
                Assert.IsTrue(expectedGlyphs.Glyphs.SequenceEqual(glyphs.Glyphs), message);
                Assert.IsTrue(expectedGlyphs.Positions.SequenceEqual(glyphs.Positions), message);
            }
        }
    }

    private static void AssertSameAnswers(TextLayout expected, ReusableTextLayout actual, Random random, string message)
    {
        var point = new PointF64(random.Next(-10, 200), random.Next(-10, 100));
        Assert.AreEqual(expected.HitTest(point), actual.HitTest(point), message);
        var position = new TextPosition(random.Next(expected.Text.Length + 1)) { IsAfterPrevious = random.Next(2) == 0 };
        Assert.AreEqual(expected.GetCaret(position), actual.GetCaret(position), message);
        Assert.AreEqual(expected.GetCaret(position, 2), actual.GetCaret(position, 2), message);
        Assert.AreEqual(expected.GetLineIndex(position), actual.GetLineIndex(position), message);
        Assert.AreEqual(expected.GetPositionLeftOf(position), actual.GetPositionLeftOf(position), message);
        Assert.AreEqual(expected.GetPositionRightOf(position), actual.GetPositionRightOf(position), message);
        Assert.AreEqual(expected.GetCharacter(position.Index), actual.GetCharacter(position.Index), message);
        Assert.AreEqual(expected.GetWord(position.Index), actual.GetWord(position.Index), message);
        var range = new TextRange(position.Index, random.Next(expected.Text.Length + 1));
        var area = new RectF64[100];
        CollectionAssert.AreEqual(expected.GetSelection(range), area[..actual.GetSelection(range, area)], message);
    }

    private sealed class OldTarget : ITextTarget
    {
        public List<GlyphRun> Runs { get; } = [];

        public void DrawGlyphs(GlyphRun glyphs, Color color, in Matrix3x2F64 transform) => Runs.Add(glyphs);

        public void FillRect(RectF64 rect, Color color, in Matrix3x2F64 transform)
        {
        }
    }

    private sealed class FillingTarget(Action fill) : ITextTarget
    {
        public int Count { get; private set; }

        public void DrawGlyphs(GlyphRun glyphs, Color color, in Matrix3x2F64 transform)
        {
            Count++;
            fill();
        }

        public void FillRect(RectF64 rect, Color color, in Matrix3x2F64 transform)
        {
        }
    }

    private sealed class BrokenSegmenter : IWordSegmenter
    {
        public bool TryFindWords(ReadOnlySpan<char> text, UnicodeScript script, string? language, Span<bool> isWordStart) => throw new NotSupportedException();
    }
}
