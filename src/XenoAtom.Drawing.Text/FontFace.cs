// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Shaping;
using static XenoAtom.Interop.harfbuzz;

namespace XenoAtom.Drawing.Text;

/// <summary>A font of a file, a stream or memory, without a size: its names, its style, its characters and its axes.</summary>
/// <remarks>
/// <para>
/// It reads fonts of the formats TrueType and OpenType (<c>.ttf</c>, <c>.otf</c>), and collections of them (<c>.ttc</c>, <c>.otc</c>). Those of web
/// pages (<c>.woff</c>, <c>.woff2</c>) are unpacked first, which takes memory: see <see cref="FontLoadOptions"/>.
/// </para>
/// <para>
/// A face does not change, and several threads can use it. Load a font once and share it: two faces of the same file are different ones, and
/// each has caches of its own. The garbage collector frees it together with its memory.
/// </para>
/// </remarks>
/// <seealso cref="Font"/>
[DebuggerDisplay("{FullName,nq}")]
public sealed unsafe class FontFace
{
    private static readonly OpenTypeTag s_opticalSize = new("opsz");
    private static readonly OpenTypeTag s_weight = new("wght");
    private static readonly OpenTypeTag s_width = new("wdth");
    private static readonly OpenTypeTag s_slant = new("slnt");
    private static readonly OpenTypeTag s_italic = new("ital");
    private static readonly OpenTypeTag s_tracking = new("trak");

    private static readonly OpenTypeTag[] s_glyphTables = [new("glyf"), new("CFF"), new("CFF2"), new("CBDT"), new("sbix")];

    private readonly hb_face_t _face;
    private readonly FontAxis[] _axes;
    private FontPalette[]? _palettes;
    private readonly bool _hasTracking;
    private readonly FontInstance _defaultInstance;
    private UnsafeDictionary<FontInstanceKey, WeakReference<FontInstance>> _instances = new();
    private readonly Lock _instancesLock = new();
    private int _instancesToClean = 16;

    private FontFace(hb_blob_t blob, int index, int count)
    {
        _face = hb_face_create(blob, (uint)index);
        try
        {
            FaceIndex = index;
            FaceCount = count;
            GlyphCount = (int)hb_face_get_glyph_count(_face);
            if (GlyphCount == 0)
            {
                throw new InvalidDataException("The font has no glyphs.");
            }

            UnitsPerEm = (int)hb_face_get_upem(_face);
            _axes = ReadAxes();
            _hasTracking = HasTable(s_tracking);
            hb_face_make_immutable(_face);
            _defaultInstance = GetInstance(default, 0);
        }
        catch
        {
            GC.SuppressFinalize(this);
            hb_face_destroy(_face);
            throw;
        }
    }

    /// <summary>Frees the native part of the face.</summary>
    ~FontFace() => hb_face_destroy(_face);

    /// <summary>Loads the first font of a file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The font.</returns>
    /// <remarks>
    /// The file is mapped into the memory and must not change while the font is in use. Only one in the format WOFF or WOFF2 is read at once, and
    /// then no longer used.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or not a path.</exception>
    /// <exception cref="IOException">The file does not exist or cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file must not be read, or is a folder.</exception>
    /// <exception cref="InvalidDataException">The file is not a supported font, or is larger than <see cref="FontLoadOptions.Default"/> allows.</exception>
    public static FontFace Load(string path) => Load(path, 0);

    /// <summary>Loads a font of a file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="index">The place of the font in a collection. It is 0 for a file with one font.</param>
    /// <returns>The font.</returns>
    /// <remarks>
    /// The file is mapped into the memory and must not change while the font is in use. Only one in the format WOFF or WOFF2 is read at once, and
    /// then no longer used.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or not a path.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or the file has not so many fonts.</exception>
    /// <exception cref="IOException">The file does not exist or cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file must not be read, or is a folder.</exception>
    /// <exception cref="InvalidDataException">The file is not a supported font, or is larger than <see cref="FontLoadOptions.Default"/> allows.</exception>
    public static FontFace Load(string path, int index) => Load(path, index, FontLoadOptions.Default);

    /// <summary>Loads a font of a file, with a limit for its memory.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="index">The place of the font in a collection. It is 0 for a file with one font.</param>
    /// <param name="options">How much the font may cost.</param>
    /// <returns>The font.</returns>
    /// <remarks>
    /// The file is mapped into the memory and must not change while the font is in use. Only one in the format WOFF or WOFF2 is read at once, and
    /// then no longer used.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or not a path.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or the file has not so many fonts.</exception>
    /// <exception cref="IOException">The file does not exist or cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file must not be read, or is a folder.</exception>
    /// <exception cref="InvalidDataException">The file is not a supported font, or is larger than allowed.</exception>
    public static FontFace Load(string path, int index, FontLoadOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(options);
        return Load(FontData.Create(path, options), index, out _);
    }

    /// <summary>Loads the first font of a stream.</summary>
    /// <param name="stream">The stream. It is read from its position to its end, and stays open.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The stream is closed.</exception>
    /// <exception cref="NotSupportedException">The stream does not support reading.</exception>
    /// <exception cref="IOException">An error occurred while reading the stream.</exception>
    /// <exception cref="InvalidDataException">The stream is not a supported font, or is larger than <see cref="FontLoadOptions.Default"/> allows.</exception>
    public static FontFace Load(Stream stream) => Load(stream, 0);

    /// <summary>Loads a font of a stream.</summary>
    /// <param name="stream">The stream. It is read from its position to its end, and stays open.</param>
    /// <param name="index">The place of the font in a collection. It is 0 for a stream with one font.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or the stream has not so many fonts.</exception>
    /// <exception cref="ObjectDisposedException">The stream is closed.</exception>
    /// <exception cref="NotSupportedException">The stream does not support reading.</exception>
    /// <exception cref="IOException">An error occurred while reading the stream.</exception>
    /// <exception cref="InvalidDataException">The stream is not a supported font, or is larger than <see cref="FontLoadOptions.Default"/> allows.</exception>
    public static FontFace Load(Stream stream, int index) => Load(stream, index, FontLoadOptions.Default);

    /// <summary>Loads a font of a stream, with a limit for its memory.</summary>
    /// <param name="stream">The stream. It is read from its position to its end, and stays open. The limit does not count for its own length.</param>
    /// <param name="index">The place of the font in a collection. It is 0 for a stream with one font.</param>
    /// <param name="options">How much the font may cost.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or the stream has not so many fonts.</exception>
    /// <exception cref="ObjectDisposedException">The stream is closed.</exception>
    /// <exception cref="NotSupportedException">The stream does not support reading.</exception>
    /// <exception cref="IOException">An error occurred while reading the stream.</exception>
    /// <exception cref="InvalidDataException">The stream is not a supported font, or is larger than allowed.</exception>
    public static FontFace Load(Stream stream, int index, FontLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(options);
        var data = new MemoryStream();
        stream.CopyTo(data);
        return Load(data.GetBuffer().AsMemory(0, (int)data.Length), index, options);
    }

    /// <summary>Loads the first font of a piece of memory.</summary>
    /// <param name="data">The bytes of the font.</param>
    /// <returns>The font.</returns>
    /// <remarks>
    /// The memory is kept without a copy for as long as the font is in use, and must not change or be returned to a pool (unlike <see cref="Load(Stream)"/>,
    /// which copies). Only bytes in the format WOFF or WOFF2 are unpacked at once and no longer used after the method returns.
    /// </remarks>
    /// <exception cref="InvalidDataException">The data is not a supported font, or is larger than <see cref="FontLoadOptions.Default"/> allows.</exception>
    public static FontFace Load(ReadOnlyMemory<byte> data) => Load(data, 0);

    /// <summary>Loads a font of a piece of memory.</summary>
    /// <param name="data">The bytes of the font.</param>
    /// <param name="index">The place of the font in a collection. It is 0 for data with one font.</param>
    /// <returns>The font.</returns>
    /// <remarks>
    /// The memory is kept without a copy for as long as the font is in use, and must not change or be returned to a pool (unlike <see cref="Load(Stream, int)"/>,
    /// which copies). Only bytes in the format WOFF or WOFF2 are unpacked at once and no longer used after the method returns.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or the data has not so many fonts.</exception>
    /// <exception cref="InvalidDataException">The data is not a supported font, or is larger than <see cref="FontLoadOptions.Default"/> allows.</exception>
    public static FontFace Load(ReadOnlyMemory<byte> data, int index) => Load(data, index, FontLoadOptions.Default);

    /// <summary>Loads a font of a piece of memory, with a limit for the memory that it needs besides.</summary>
    /// <param name="data">The bytes of the font.</param>
    /// <param name="index">The place of the font in a collection. It is 0 for data with one font.</param>
    /// <param name="options">How much the font may cost.</param>
    /// <returns>The font.</returns>
    /// <remarks>
    /// The memory is kept without a copy for as long as the font is in use, and must not change or be returned to a pool (unlike <see cref="Load(Stream, int, FontLoadOptions)"/>,
    /// which copies). Only bytes in the format WOFF or WOFF2 are unpacked at once and no longer used after the method returns.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or the data has not so many fonts.</exception>
    /// <exception cref="InvalidDataException">The data is not a supported font, or is larger than allowed.</exception>
    public static FontFace Load(ReadOnlyMemory<byte> data, int index, FontLoadOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(options);
        return Load(FontData.Create(data, options), index, out _);
    }

    /// <summary>Loads the first font of a piece of memory without throwing on invalid or oversized font data.</summary>
    /// <param name="data">The bytes of the font.</param>
    /// <param name="face">The loaded font when the method returns <see langword="true"/>, or <see langword="null"/> on failure.</param>
    /// <returns><see langword="true"/> if the font was loaded; <see langword="false"/> if the data is not a supported font or exceeds <see cref="FontLoadOptions.Default"/>.</returns>
    /// <remarks>
    /// The memory is kept without a copy for as long as the font is in use, and must not change or be returned to a pool (unlike <see cref="Load(Stream)"/>,
    /// which copies). Only bytes in the format WOFF or WOFF2 are unpacked at once and no longer used after the method returns. Invalid or oversized font data still costs an exception internally.
    /// </remarks>
    public static bool TryLoad(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out FontFace? face) => TryLoad(data, 0, FontLoadOptions.Default, out face);

    /// <summary>Loads a font of a piece of memory without throwing on invalid or oversized font data.</summary>
    /// <param name="data">The bytes of the font.</param>
    /// <param name="index">The place of the font in a collection. It is 0 for data with one font.</param>
    /// <param name="face">The loaded font when the method returns <see langword="true"/>, or <see langword="null"/> on failure.</param>
    /// <returns><see langword="true"/> if the font was loaded; <see langword="false"/> if the data is not a supported font or exceeds <see cref="FontLoadOptions.Default"/>.</returns>
    /// <remarks>
    /// The memory is kept without a copy for as long as the font is in use, and must not change or be returned to a pool (unlike <see cref="Load(Stream, int)"/>,
    /// which copies). Only bytes in the format WOFF or WOFF2 are unpacked at once and no longer used after the method returns. Invalid or oversized font data still costs an exception internally.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or the data has not so many fonts.</exception>
    public static bool TryLoad(ReadOnlyMemory<byte> data, int index, [NotNullWhen(true)] out FontFace? face) => TryLoad(data, index, FontLoadOptions.Default, out face);

    /// <summary>Loads a font of a piece of memory without throwing on invalid or oversized font data.</summary>
    /// <param name="data">The bytes of the font.</param>
    /// <param name="index">The place of the font in a collection. It is 0 for data with one font.</param>
    /// <param name="options">How much the font may cost.</param>
    /// <param name="face">The loaded font when the method returns <see langword="true"/>, or <see langword="null"/> on failure.</param>
    /// <returns><see langword="true"/> if the font was loaded; <see langword="false"/> if the data is not a supported font or exceeds the limit.</returns>
    /// <remarks>
    /// The memory is kept without a copy for as long as the font is in use, and must not change or be returned to a pool (unlike <see cref="Load(Stream, int, FontLoadOptions)"/>,
    /// which copies). Only bytes in the format WOFF or WOFF2 are unpacked at once and no longer used after the method returns. Invalid or oversized font data still costs an exception internally.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or the data has not so many fonts.</exception>
    public static bool TryLoad(ReadOnlyMemory<byte> data, int index, FontLoadOptions options, [NotNullWhen(true)] out FontFace? face)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            face = Load(FontData.Create(data, options), index, out _);
            return true;
        }
        catch (InvalidDataException)
        {
            face = null;
            return false;
        }
    }

    // This takes the reference of the blob. A collection can have a damaged first face, so the caller gets the count even if the face fails to load.
    internal static FontFace Load(hb_blob_t blob, int index, out int faceCount)
    {
        try
        {
            var count = (int)hb_face_count(blob);
            if (count == 0)
            {
                throw new InvalidDataException("The data is not a font of the format TrueType or OpenType.");
            }

            // The upper 16 bits of the index do not count for HarfBuzz: they name an instance of a variable font.
            if (count > 65_536)
            {
                throw new InvalidDataException("A collection cannot have more than 65,536 fonts.");
            }
            faceCount = count;
            if (index >= count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, $"The data has only this number of fonts: {count}.");
            }

            return new FontFace(blob, index, count);
        }
        finally
        {
            hb_blob_destroy(blob); // The face has a reference of its own.
        }
    }

    /// <summary>Gets the place of the font in its file. It is 0 for a file that is not a collection.</summary>
    public int FaceIndex { get; }

    /// <summary>Gets how many fonts the file has. It is 1 for a file that is not a collection.</summary>
    public int FaceCount { get; }

    /// <summary>Gets the name of the family, such as <c>Noto Sans</c>, in English if the font has it. It is empty when the font has no name.</summary>
    public string FamilyName => field ??= GetName(hb_ot_name_id_t.HB_OT_NAME_ID_TYPOGRAPHIC_FAMILY, hb_ot_name_id_t.HB_OT_NAME_ID_FONT_FAMILY);

    /// <summary>Gets the name of the font inside of its family, such as <c>Bold Italic</c>. It is empty when the font has no name.</summary>
    public string StyleName => field ??= GetName(hb_ot_name_id_t.HB_OT_NAME_ID_TYPOGRAPHIC_SUBFAMILY, hb_ot_name_id_t.HB_OT_NAME_ID_FONT_SUBFAMILY);

    /// <summary>Gets the name of the family and the style together, such as <c>Noto Sans Bold</c>. It is empty when the font has no name.</summary>
    public string FullName => field ??= GetName(hb_ot_name_id_t.HB_OT_NAME_ID_FULL_NAME, hb_ot_name_id_t.HB_OT_NAME_ID_FONT_FAMILY);

    /// <summary>Gets the name that PostScript and PDF use, such as <c>NotoSans-Bold</c>. It is empty when the font has no name.</summary>
    public string PostScriptName => field ??= GetName(hb_ot_name_id_t.HB_OT_NAME_ID_POSTSCRIPT_NAME, hb_ot_name_id_t.HB_OT_NAME_ID_POSTSCRIPT_NAME);

    /// <summary>Gets the weight, the slant and the width. For a variable font, these are the ones without a <see cref="FontVariation"/>.</summary>
    public FontStyle Style => _defaultInstance.Style;

    /// <summary>Gets all styles that the font can have. For a variable font, its axes for the weight, the width and the slant say it.</summary>
    public FontStyleRange StyleRange
    {
        get
        {
            var style = Style;
            var (weight, otherWeight, width, otherWidth) = (style.Weight, style.Weight, style.WidthPercent, style.WidthPercent);
            var hasItalic = style.Slant == FontSlant.Italic;
            var (hasAngles, angle, otherAngle) = (!hasItalic, style.ObliqueDegrees, style.ObliqueDegrees);
            foreach (var axis in _axes)
            {
                // A damaged font can have any numbers.
                if (axis.Tag == s_weight)
                {
                    (weight, otherWeight) = (GetWeight(axis.Minimum), GetWeight(axis.Maximum));
                }
                else if (axis.Tag == s_width)
                {
                    (width, otherWidth) = (Math.Max(axis.Minimum, 1.0 / 65536), Math.Max(axis.Maximum, 1.0 / 65536));
                }
                else if (axis.Tag == s_italic)
                {
                    hasItalic |= axis.Maximum >= 1;
                    hasAngles |= axis.Minimum <= 0;
                }
                else if (axis.Tag == s_slant)
                {
                    // The axis counts the other way round.
                    (hasAngles, angle, otherAngle) = (true, Math.Clamp(0 - axis.Maximum, -90, 90), Math.Clamp(0 - axis.Minimum, -90, 90));
                }
            }
            return new FontStyleRange(weight, otherWeight, width, otherWidth, angle, otherAngle, hasAngles, hasItalic);

            static FontWeight GetWeight(double value) => (FontWeight)(int)Math.Round(Math.Clamp(value, 1, 1000));
        }
    }

    /// <summary>Gets the size of the square in which the glyphs are designed, usually 1000 or 2048.</summary>
    public int UnitsPerEm { get; }

    /// <summary>Gets the number of glyphs.</summary>
    public int GlyphCount { get; }

    /// <summary>Gets the axes of a variable font. Other fonts have none.</summary>
    public ReadOnlySpan<FontAxis> Axes => _axes;

    /// <summary>Gets the places on the axes for a style, for <see cref="FontOptions.Variations"/>.</summary>
    /// <param name="style">The style. If the font does not have it, the places are those that come next to it.</param>
    /// <returns>A place for each axis of the weight, the width and the slant that the font has. It is empty for a font that is not variable.</returns>
    public FontVariation[] GetVariations(FontStyle style)
    {
        if (_axes.Length == 0)
        {
            return [];
        }
        var slant = StyleMatcher.FindSlant(StyleRange, style);
        var variations = new FontVariation[_axes.Length];
        var count = 0;
        foreach (var axis in _axes)
        {
            double? value =
                axis.Tag == s_weight ? (double)style.Weight
                : axis.Tag == s_width ? style.WidthPercent
                : axis.Tag == s_italic ? (slant.IsItalic ? 1 : 0)
                : axis.Tag == s_slant ? 0 - slant.Angle
                : null;
            if (value is { } place)
            {
                variations[count++] = new FontVariation(axis.Tag, Math.Clamp(place, axis.Minimum, axis.Maximum));
            }
        }
        return variations[..count];
    }

    /// <summary>Gets the palettes of a color font. Its glyphs have the colors of the first one, unless <see cref="Font.WithPalette"/> chooses another.</summary>
    /// <remarks>Fonts without colors have none, and neither have fonts whose glyphs are bitmaps.</remarks>
    public ReadOnlySpan<FontPalette> Palettes => _palettes ??= ReadPalettes();

    /// <summary>Tests whether the font has a glyph for a character.</summary>
    /// <param name="codePoint">The character, as a code point of Unicode.</param>
    /// <returns><see langword="true"/> if the font has a glyph. It is <see langword="false"/> for a number that is not a character.</returns>
    /// <remarks>
    /// What a reader takes for one character can be several ones, such as a letter with an accent or a family of emoji. A font that has
    /// each of them can still not have a glyph for all together.
    /// </remarks>
    public bool HasCharacter(int codePoint) => Rune.IsValid(codePoint) && _defaultInstance.HasCharacter(codePoint);

    /// <summary>Tests whether the font has a glyph for a character with a variation selector, which asks for another form of it.</summary>
    /// <param name="codePoint">The character, as a code point of Unicode.</param>
    /// <param name="variationSelector">The selector, such as U+FE0E for the form of a text, or U+E0100 for the first form of a Chinese character.</param>
    /// <returns>
    /// <see langword="true"/> if the font names the two together. It is <see langword="false"/> for a font that has the character and ignores the
    /// selector.
    /// </returns>
    public bool HasCharacter(int codePoint, int variationSelector) =>
        Rune.IsValid(codePoint) && Rune.IsValid(variationSelector) && _defaultInstance.HasCharacter(codePoint, variationSelector);

    /// <summary>Gets the length in bytes of the whole font file, after unpacking a web font.</summary>
    public int DataLength
    {
        get
        {
            var blob = hb_face_reference_blob(_face);
            try
            {
                return checked((int)hb_blob_get_length(blob));
            }
            finally
            {
                hb_blob_destroy(blob);
                GC.KeepAlive(this);
            }
        }
    }

    /// <summary>Copies the whole font file, after unpacking a web font. In a collection, <see cref="FaceIndex"/> selects this face.</summary>
    /// <param name="destination">The buffer that receives <see cref="DataLength"/> bytes.</param>
    /// <exception cref="ArgumentException">The buffer is too small.</exception>
    public void CopyDataTo(Span<byte> destination)
    {
        var blob = hb_face_reference_blob(_face);
        try
        {
            hb_blob_get_data(blob).CopyTo(destination);
        }
        finally
        {
            hb_blob_destroy(blob);
            GC.KeepAlive(this);
        }
    }

    /// <summary>Copies a table of the font, for a program that reads what this library does not, such as <c>MATH</c>.</summary>
    /// <param name="tag">The name of the table.</param>
    /// <returns>The bytes, or an empty array if the font does not have the table. Nobody has checked them: a damaged font can have any.</returns>
    public byte[] ReadTable(OpenTypeTag tag)
    {
        var table = hb_face_reference_table(_face, tag.Value);
        try
        {
            return hb_blob_get_data(table).ToArray();
        }
        finally
        {
            hb_blob_destroy(table);
            GC.KeepAlive(this);
        }
    }

    /// <summary>Returns <see cref="FullName"/>.</summary>
    public override string ToString() => FullName;

    /// <summary>Gets whether glyphs of the font have colors of their own, as layers or as bitmaps. Fonts for emoji have them.</summary>
    public bool HasColorGlyphs
    {
        get
        {
            var hasColor = hb_ot_color_has_paint(_face) != 0 || hb_ot_color_has_layers(_face) != 0 || hb_ot_color_has_png(_face) != 0;
            GC.KeepAlive(this);
            return hasColor;
        }
    }

    /// <summary>
    /// Gets whether the font has glyphs of a format that can be drawn. The Chinese font of macOS has its outlines in a table <c>hvgl</c>, which
    /// HarfBuzz does not read: its text would have a width and no picture.
    /// </summary>
    internal bool HasDrawableGlyphs
    {
        get
        {
            foreach (var tag in s_glyphTables)
            {
                if (HasTable(tag))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>Gets how many instances the face remembers, with those that nobody uses any more.</summary>
    internal int InstanceCount => _instances.Count;

    /// <summary>Gets the instance for what changes the glyphs. The same options give the same instance while somebody uses it.</summary>
    /// <param name="options">The options. The features and the metrics do not count here.</param>
    /// <param name="size">The size, which is also the place on the axis for the optical size, unless somebody chose another one.</param>
    internal FontInstance GetInstance(in FontOptions options, double size)
    {
        const double maximumSlant = 80;
        var coordinates = _axes.Length == 0 ? [] : new float[_axes.Length];
        for (var i = 0; i < coordinates.Length; i++)
        {
            var axis = _axes[i];
            var value = axis.Tag == s_opticalSize && size > 0 ? size : axis.Default;
            foreach (var variation in options.Variations)
            {
                if (variation.Tag == axis.Tag)
                {
                    value = variation.Value;
                }
            }
            coordinates[i] = (float)Math.Clamp(value, axis.Minimum, axis.Maximum);
        }

        var paletteColors = options.PaletteColorArray;
        var slant = options.SyntheticSlantDegrees == 0 ? 0 : Math.Tan(Math.Clamp(options.SyntheticSlantDegrees, -maximumSlant, maximumSlant) * Math.PI / 180);
        var key = new FontInstanceKey(
            coordinates, _hasTracking ? (float)Math.Min(size, 1 << 20) : 0, options.Palette, paletteColors.Length > 0 && !Palettes.IsEmpty ? paletteColors : [],
            (float)options.SyntheticBoldEm, (float)slant);
        return GetInstance(key);
    }

    /// <summary>Gets the instance for a key. The same key gives the same instance while somebody uses it.</summary>
    internal FontInstance GetInstance(in FontInstanceKey key)
    {
        lock (_instancesLock)
        {
            ref var reference = ref _instances.GetValueRefOrAddDefault(key, out _);
            if (reference is null || !reference.TryGetTarget(out var instance))
            {
                instance = new FontInstance(this, _face, key);
                reference = new WeakReference<FontInstance>(instance);
                CleanInstances();
            }
            GC.KeepAlive(this);
            return instance;
        }
    }

    /// <summary>Removes the instances that nobody uses any more, each time that the number has doubled.</summary>
    private void CleanInstances()
    {
        if (_instances.Count < _instancesToClean)
        {
            return;
        }

        foreach (var (key, reference) in _instances)
        {
            if (!reference.TryGetTarget(out _))
            {
                _instances.Remove(key);
            }
        }
        _instancesToClean = Math.Max(16, _instances.Count * 2);
    }

    private FontAxis[] ReadAxes()
    {
        var count = hb_ot_var_get_axis_count(_face);
        if (count == 0)
        {
            return [];
        }

        var infos = new hb_ot_var_axis_info_t[count];
        hb_ot_var_get_axis_infos(_face, 0, out count, infos);
        var axes = new FontAxis[count];
        for (var i = 0; i < axes.Length; i++)
        {
            ref readonly var info = ref infos[i];
            var isHidden = (info.flags & hb_ot_var_axis_flags_t.HB_OT_VAR_AXIS_FLAG_HIDDEN) != 0;
            axes[i] = new FontAxis(new OpenTypeTag(info.tag), GetName(info.name_id, info.name_id), info.min_value, info.default_value, info.max_value, isHidden);
        }
        return axes;
    }

    private FontPalette[] ReadPalettes()
    {
        var palettes = new FontPalette[hb_ot_color_palette_get_count(_face)];
        for (var i = 0; i < palettes.Length; i++)
        {
            var name = hb_ot_color_palette_get_name_id(_face, (uint)i);
            var flags = hb_ot_color_palette_get_flags(_face, (uint)i);
            palettes[i] = new FontPalette(
                this, i,
                name == hb_ot_name_id_t.HB_OT_NAME_ID_INVALID ? "" : GetName(name, name),
                (flags & hb_ot_color_palette_flags_t.HB_OT_COLOR_PALETTE_FLAG_USABLE_WITH_LIGHT_BACKGROUND) != 0,
                (flags & hb_ot_color_palette_flags_t.HB_OT_COLOR_PALETTE_FLAG_USABLE_WITH_DARK_BACKGROUND) != 0);
        }
        GC.KeepAlive(this);
        return palettes;
    }

    /// <summary>Reads the colors of a palette. A small damaged font can have millions of them, so this is not done for all palettes at once.</summary>
    internal Color[] ReadPaletteColors(int palette)
    {
        var count = hb_ot_color_palette_get_colors(_face, (uint)palette, 0, null, null);
        var values = new hb_color_t[count];
        fixed (hb_color_t* pointer = values)
        {
            hb_ot_color_palette_get_colors(_face, (uint)palette, 0, &count, pointer);
        }
        GC.KeepAlive(this);
        return Array.ConvertAll(values, static color => Color.FromSrgb(hb_color_get_red(color), hb_color_get_green(color), hb_color_get_blue(color), hb_color_get_alpha(color)));
    }

    private bool HasTable(OpenTypeTag tag)
    {
        var table = hb_face_reference_table(_face, tag.Value);
        var hasTable = hb_blob_get_length(table) > 0;
        hb_blob_destroy(table);
        GC.KeepAlive(this);
        return hasTable;
    }

    /// <summary>Reads the names of the family in all languages, also those that only old applications use.</summary>
    internal string[] ReadFamilyNames()
    {
        var names = new UnsafeList<string>();
        foreach (var entry in hb_ot_name_list_names(_face))
        {
            if (entry.name_id is hb_ot_name_id_t.HB_OT_NAME_ID_TYPOGRAPHIC_FAMILY or hb_ot_name_id_t.HB_OT_NAME_ID_FONT_FAMILY or hb_ot_name_id_t.HB_OT_NAME_ID_WWS_FAMILY)
            {
                var name = GetName(entry.name_id, entry.language);
                if (name.Length > 0 && !names.Contains(name))
                {
                    names.Add(name);
                }
            }
        }
        GC.KeepAlive(this);
        return names.ToArray();
    }

    /// <summary>Reads which characters the font has.</summary>
    internal FontCoverage ReadCoverage() => FontCoverage.Create(this, static (face, characters) =>
    {
        var set = hb_set_create();
        hb_face_collect_unicodes(face._face, set);
        var last = HB_SET_VALUE_INVALID;
        while (hb_set_next_range(set, out var first, ref last) != 0)
        {
            FontCoverage.AddRange(characters, first, last);
        }
        hb_set_destroy(set);
        GC.KeepAlive(face);
    });

    /// <summary>Reads a name in English, or in the first language that the font has.</summary>
    private string GetName(hb_ot_name_id_t id, hb_ot_name_id_t otherId)
    {
        var name = GetName(id, default(hb_language_t));
        if (name.Length == 0 && otherId != id)
        {
            name = GetName(otherId, default(hb_language_t));
        }
        if (name.Length == 0)
        {
            foreach (var entry in hb_ot_name_list_names(_face))
            {
                if (entry.name_id == id || entry.name_id == otherId)
                {
                    name = GetName(entry.name_id, entry.language);
                    if (name.Length > 0)
                    {
                        break;
                    }
                }
            }
        }
        GC.KeepAlive(this);
        return name;
    }

    private string GetName(hb_ot_name_id_t id, hb_language_t language)
    {
        var length = (int)hb_ot_name_get_utf16(_face, id, language, null, null);
        if (length == 0)
        {
            return "";
        }

        var text = new char[length + 1]; // HarfBuzz adds a zero.
        hb_ot_name_get_utf16(_face, id, language, out var written, text);
        return new string(text, 0, (int)written);
    }
}
