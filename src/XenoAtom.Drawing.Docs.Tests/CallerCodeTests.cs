namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>
/// Code that somebody writes with the first release, compiled against the libraries of today. A new overload can make a short form ambiguous, and a new
/// field can take away what a type could be used for. If this fails, the change breaks callers: change the API in another way, and not this code.
/// </summary>
[TestClass]
public sealed class CallerCodeTests
{
    [TestMethod]
    public void ShortForms_Compile() => Assert.AreEqual("", Compile("""
        recorder.Layer(new() { Opacity = 0.5 }).Dispose();
        recorder.Layer(0.5).Dispose();
        recorder.Layer(1).Dispose();
        recorder.Layer(default).Dispose();
        recorder.Clip(card).Dispose();
        recorder.Clip(leaf).Dispose();

        recorder.DrawImage(photo, card);
        recorder.DrawImage(photo, new(0, 0, 10, 10));
        recorder.DrawImage(photo, card, default);
        recorder.DrawImage(photo, card, matrix);
        recorder.DrawImage(photo, card, new() { Opacity = 0.5 });
        recorder.DrawShadow(new(card, 8), new() { Color = Colors.Black, Blur = 8 });
        recorder.DrawBackdrop(new(card, 8), new() { Blur = 8 });

        recorder.FillRect(new(0, 0, 10, 10), Colors.Red);
        recorder.FillRect(card, new LinearGradient(new(0, 0), new(9, 9), Colors.Red, Colors.Blue));
        recorder.FillRect(card, new LinearGradient(new(0, 0), new(9, 9), [new(0, Colors.Red), new(1, Colors.Blue)]));
        recorder.Fill(leaf, Colors.Red);
        recorder.Fill(leaf, FillRule.EvenOdd, Colors.Red);
        recorder.Stroke(leaf, new(2), Colors.Red);

        var source = layout.Runs[0].Glyphs!.Source;
        var run = new GlyphRun(source, 12, [1, 2], [default, new(5, 0)]);
        var span = new GlyphSpan(source, 12, [1, 2], [default, new(5, 0)]);
        recorder.DrawGlyphs(new(source, 12, [1, 2], [default, new(5, 0)]), Colors.Red);
        recorder.DrawGlyphs(new(source, 12, [1, 2], [default, new(5, 0)], [default, new(1)]), Colors.Red);
        recorder.DrawGlyphs(run, Colors.Red, default);
        recorder.DrawGlyphs(run, Colors.Red, matrix);
        recorder.DrawGlyphs(run, Colors.Red, new() { IsGray = true });
        recorder.DrawGlyphs(run, Colors.Red, new GlyphOptions { IsExact = true }, matrix);
        recorder.DrawGlyphs(span, Colors.Red, default);
        recorder.DrawGlyphs(span, Colors.Red, matrix);
        recorder.DrawGlyphs(span, Colors.Red, new() { IsGray = true });
        recorder.DrawGlyphs(span, Colors.Red, new GlyphOptions { IsExact = true }, matrix);
        recorder.Draw(picture, 100_000);
        recorder.Draw(picture, 100_000, matrix);
        layout.Draw(recorder, center);
        layout.Draw(recorder, matrix);
        layout.Draw(recorder, center, Colors.Red);

        Font[] fonts = [new(face, 12), new(face, 12, new() { Palette = 0 }), new(face, 12, default)];
        var stroke = new Stroke(1) { Dashes = [4, 2] };
        var style = new FontStyle(FontWeight.Bold);

        // The result of a frame is new, and nobody has to look at it.
        Action[] actions = [() => renderer.Render(commands, sceneFramebuffer, picture, options), () => new BitmapRenderer().Render(plot, picture, default)];
        Bitmap[] images = [picture.ToBitmap(new(10, 10)), picture.ToBitmap(new(10, 10), new() { Background = Colors.White }), picture.ToBitmap(new(10, 10), options, out var result)];
        """));

    [TestMethod]
    [DataRow("LayerOptions")]
    [DataRow("RenderOptions")]
    public void OptionsWithObjects_AreNotUnmanaged(string type)
    {
        Assert.Contains("CS0208", Compile($"Span<{type}> many = stackalloc {type}[2];"));
        Assert.Contains("CS8377", Compile($"Read<{type}>();\n\nstatic void Read<T>() where T : unmanaged {{ }}"));
    }

    private static string Compile(string code) => string.Join('\n', CodeCompiler.Compile([new CodeExample("caller", 1, code, null)]));
}
