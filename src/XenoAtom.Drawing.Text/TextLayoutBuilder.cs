// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Layout;
using XenoAtom.Drawing.Text.Shaping;

namespace XenoAtom.Drawing.Text;

/// <summary>Collects text with its styles, and makes lines of it.</summary>
/// <remarks>
/// <para>
/// Keep a builder and use it for one text after the other: it remembers the last texts and their fonts, so a text that comes again takes much less time.
/// The text stays until <see cref="Clear"/>, so that <see cref="Build(TextLayoutOptions)"/> can make lines of another width.
/// </para>
/// <para>
/// For a text that changes often, <see cref="Build(TextLayoutOptions, ReusableTextLayout)"/> fills the same layout again and allocates nothing. The builder
/// needs its memory first, and the cache of its last texts grows with each new text until it is full. With a small <c>cacheBudget</c>, this is soon.
/// </para>
/// <para>One thread at a time can use a builder. The layouts that it made do not depend on it.</para>
/// </remarks>
public sealed class TextLayoutBuilder : IDisposable
{
    /// <summary>After a text of more characters, the buffers are given back instead of kept.</summary>
    private const int MaximumKeptLength = 1 << 16;

    private readonly ShapedGlyphsPool? _glyphsPool;
    private readonly TextShaper _shaper;
    private readonly TextContent _content = new();
    private readonly ContentAnalysis _analysis;
    private readonly LineComposer _composer;
    private TextDirection? _analyzedDirection;
    private IWordSegmenter? _analyzedSegmenter;

    /// <summary>Creates a builder that takes characters which a font does not have from <see cref="FontCollection.System"/>.</summary>
    public TextLayoutBuilder()
        : this(FontCollection.System)
    {
    }

    /// <summary>Creates a builder.</summary>
    /// <param name="fallback">The fonts for characters that the font of a style does not have. With <see cref="FontCollection.Empty"/>, they are shown as missing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fallback"/> is <see langword="null"/>.</exception>
    public TextLayoutBuilder(FontCollection fallback) : this(fallback, TextShaper.DefaultCacheBudget)
    {
    }

    /// <summary>Creates a builder with system fallback fonts and a budget for shaped text.</summary>
    /// <param name="cacheBudget">About how many bytes of shaped text to cache. Zero disables the shaper cache.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cacheBudget"/> is negative.</exception>
    public TextLayoutBuilder(long cacheBudget) : this(FontCollection.System, cacheBudget)
    {
    }

    /// <summary>Creates a builder with a budget for shaped text.</summary>
    /// <param name="fallback">The fonts to try for characters missing from a style's font.</param>
    /// <param name="cacheBudget">About how many bytes of shaped text to cache. Zero disables the shaper cache.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fallback"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cacheBudget"/> is negative.</exception>
    public TextLayoutBuilder(FontCollection fallback, long cacheBudget)
        : this(fallback, cacheBudget, new ShapedGlyphsPool())
    {
    }

    /// <summary>Creates a builder.</summary>
    /// <param name="fallback">The fonts to try for characters missing from a style's font.</param>
    /// <param name="cacheBudget">About how many bytes of shaped text to cache.</param>
    /// <param name="glyphsPool">Keeps memory for the next texts, or <see langword="null"/> for a builder of a single text.</param>
    internal TextLayoutBuilder(FontCollection fallback, long cacheBudget, ShapedGlyphsPool? glyphsPool)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        _glyphsPool = glyphsPool;
        _shaper = new(cacheBudget, glyphsPool);
        _analysis = new ContentAnalysis(_content, fallback, _shaper);
        _composer = new LineComposer(_analysis);
    }

    internal TextShaper Shaper => _shaper;

    internal ContentAnalysis Analysis => _analysis;

    /// <summary>Gets the number of UTF-16 units of the text. An inline box counts as one.</summary>
    public int Length => _content.Text.Count;

    /// <summary>Adds a text at the end.</summary>
    /// <param name="text">The text. A line break or a paragraph separator in it starts a new line.</param>
    /// <param name="style">Its style. An empty text sets the style of the line in which nothing is written yet.</param>
    /// <returns>The builder.</returns>
    /// <remarks>What a reader takes for one character, such as a letter and an accent, has the style of its first part.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public TextLayoutBuilder Append(ReadOnlySpan<char> text, TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        _analyzedDirection = null;
        _content.SetStyle(style);
        _content.AddText(text);
        return this;
    }

    /// <summary>Adds a place for something that is not text, such as an image. <see cref="TextLayoutBase.InlineBoxes"/> says where it is.</summary>
    /// <param name="size">The size.</param>
    /// <param name="baseline">The distance from the top of the box down to the baseline of the text. It is the height for a box that stands on the baseline.</param>
    /// <param name="style">The style of the text around, which the height of the line depends on.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is negative, or a number is not finite.</exception>
    public TextLayoutBuilder AppendInlineBox(SizeF64 size, double baseline, TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (!(size.IsFinite && size.Width >= 0 && size.Height >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size must be finite and not negative.");
        }
        if (!double.IsFinite(baseline))
        {
            throw new ArgumentOutOfRangeException(nameof(baseline), baseline, "The baseline must be a finite number.");
        }

        _analyzedDirection = null;
        _content.SetStyle(style);
        _content.Boxes.Add(new TextContent.Box(_content.Text.Count, size, baseline));
        _content.Text.Add(TextContent.BoxCharacter);
        return this;
    }

    /// <summary>Removes the text, to start with another one.</summary>
    /// <returns>The builder.</returns>
    public TextLayoutBuilder Clear()
    {
        _analyzedDirection = null;
        if (_content.Text.Count > MaximumKeptLength)
        {
            _content.Trim();
            _analysis.Trim();
            _composer.Trim();
        }
        _content.Clear();
        return this;
    }

    /// <summary>Makes a layout whose lines end only where the text has a line break.</summary>
    /// <returns>The layout.</returns>
    /// <exception cref="InvalidOperationException">Nothing was added, so that there is no font.</exception>
    /// <exception cref="ObjectDisposedException">The builder is disposed.</exception>
    public TextLayout Build() => Build(TextLayoutOptions.Default);

    /// <summary>Makes a layout. The text stays, for a layout with other options.</summary>
    /// <param name="options">The width of the lines and all that belongs to it.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Nothing was added, so that there is no font.</exception>
    /// <exception cref="ObjectDisposedException">The builder is disposed.</exception>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)] // So Build(new() { ... }) picks TextLayoutOptions
    public TextLayout Build(TextLayoutOptions options)
    {
        Analyze(options);
        return _composer.Compose(options);
    }

    /// <summary>Fills a layout that already exists using <see cref="TextLayoutOptions.Default"/>. The text of the builder stays.</summary>
    /// <inheritdoc cref="Build(TextLayoutOptions, ReusableTextLayout)" path="/remarks" />
    /// <param name="layout">The layout to fill. What was in it is gone. Pictures and recorders in which it was drawn have a copy and do not change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Nothing was added, so that there is no font.</exception>
    /// <exception cref="ObjectDisposedException">The builder is disposed.</exception>
    public void Build(ReusableTextLayout layout) => Build(TextLayoutOptions.Default, layout);

    /// <summary>Fills a layout that already exists, such as for a label whose text changes. The text of the builder stays.</summary>
    /// <remarks>
    /// <para>
    /// The layout is the same as that of <see cref="Build(TextLayoutOptions)"/>. It uses its memory again, so this allocates nothing when the layout and the
    /// builder have had a text of this length and this kind before.
    /// </para>
    /// <para>These still allocate:</para>
    /// <list type="bullet">
    /// <item><description>A <see cref="TextStyle"/> object, a font, a size or a language that the builder has not seen lately, and the first characters that need
    /// another font. So keep the styles.</description></item>
    /// <item><description>A new text, until the cache of the builder is full. A builder with a small <c>cacheBudget</c> is full soon, and with 0 at once.</description></item>
    /// <item><description>A text of more than 65,536 UTF-16 units, one with more than 1,024 changes of its style, and one with more than eight kinds of characters
    /// from other fonts.</description></item>
    /// </list>
    /// <para>If this method throws, the layout keeps what it had.</para>
    /// </remarks>
    /// <param name="options">The width of the lines and all that belongs to it.</param>
    /// <param name="layout">The layout to fill. What was in it is gone. Pictures and recorders in which it was drawn have a copy and do not change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="TextLayoutOptions.IncludeTextInGlyphs"/> is set. Only a <see cref="TextLayout"/> can have this text.</exception>
    /// <exception cref="InvalidOperationException">Nothing was added, so that there is no font.</exception>
    /// <exception cref="ObjectDisposedException">The builder is disposed.</exception>
    public void Build(TextLayoutOptions options, ReusableTextLayout layout)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(layout);
        if (options.IncludeTextInGlyphs)
        {
            throw new ArgumentException("The glyphs of a layout that is filled again cannot have their text. Build a TextLayout for this.", nameof(options));
        }
        Analyze(options);
        _composer.Compose(options, layout);
    }

    /// <summary>Gets the size of the text when its lines end only where it has a line break.</summary>
    /// <returns>The <see cref="TextLayoutBase.Width"/> and <see cref="TextLayoutBase.Height"/> of the layout that <see cref="Build()"/> makes.</returns>
    /// <exception cref="InvalidOperationException">Nothing was added, so that there is no font.</exception>
    /// <exception cref="ObjectDisposedException">The builder is disposed.</exception>
    public SizeF64 Measure() => Measure(TextLayoutOptions.Default);

    /// <summary>Gets the size of the text without a layout, such as for an interface that tries several widths.</summary>
    /// <remarks>
    /// This is faster than <see cref="Build(TextLayoutOptions)"/>, and a second call with the same text and the same options allocates nothing. The text
    /// stays, to build it with the options that were chosen.
    /// </remarks>
    /// <param name="options">The width of the lines and all that belongs to it.</param>
    /// <returns>
    /// The <see cref="TextLayoutBase.Width"/> and <see cref="TextLayoutBase.Height"/> of the layout that <see cref="Build(TextLayoutOptions)"/> makes with the same
    /// options. They are exactly the same numbers.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Nothing was added, so that there is no font.</exception>
    /// <exception cref="ObjectDisposedException">The builder is disposed.</exception>
    public SizeF64 Measure(TextLayoutOptions options)
    {
        Analyze(options);
        return _composer.Measure(options);
    }

    /// <summary>Frees the memory of the native library. The layouts stay as they are.</summary>
    public void Dispose() => _shaper.Dispose();

    /// <summary>Checks that there is a text, and finds its characters and its glyphs if that was not done for this direction and segmenter.</summary>
    private void Analyze(TextLayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _shaper.ThrowIfDisposed(this);
        if (_content.Styles.Count == 0)
        {
            throw new InvalidOperationException("The builder has no text and no style. Add a text before, which can be empty.");
        }

        if (_analyzedDirection != options.Direction || !ReferenceEquals(_analyzedSegmenter, options.Segmenter))
        {
            _analyzedDirection = null; // Until it is done.
            _composer.ForgetGlyphs();
            _analysis.ForgetGlyphs();
            _glyphsPool?.Reclaim();
            _analysis.Analyze(options.Direction, options.Segmenter);
            _analysis.HoldGlyphs();
            (_analyzedDirection, _analyzedSegmenter) = (options.Direction, options.Segmenter);
        }

        // Only the paragraph remains of the last lines.
        _composer.ForgetGlyphs();
        _glyphsPool?.Reclaim();
    }
}
