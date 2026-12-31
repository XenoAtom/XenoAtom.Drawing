// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text;

namespace XenoAtom.Drawing.Svg;

/// <summary>The picture of an SVG file. Its shapes stay sharp at any scale. It never changes, and all threads can use it.</summary>
/// <remarks>
/// <para>
/// What the reader does not know is left out, as in a browser: a file with one unknown thing still shows the rest, and <see cref="Omissions"/> says what is missing.
/// Animations and scripts never run.
/// </para>
/// <para>
/// A file can come from a stranger. The reader opens no other file and no address, and the <see cref="SvgOptions"/> have limits for time and memory. A small file
/// can still make a picture that takes long to draw. So draw it with <see cref="PictureRecorder.Draw(Picture, long, in Matrix3x2F64)"/>, which has a limit for this.
/// </para>
/// <para>
/// Files can be read on any thread, several at once, and several threads can draw the same picture at the same time. There is nothing to dispose: the garbage
/// collector frees the picture, and a renderer frees what it keeps for it. Read a file once and keep the picture. To draw it again then allocates nothing.
/// </para>
/// <para>
/// A browser mixes transparent colors as <see cref="BlendSpace.EncodedSrgb"/>, and a frame mixes linear light by default, so transparent parts look different there. For the
/// look of a browser, set <see cref="RenderOptions.BlendSpace"/>, or draw the picture as a <see cref="PictureImage"/> with a <see cref="PictureImage.BlendSpace"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var logo = SvgPicture.Load("logo.svg");
/// recorder.Draw(logo.Picture, Matrix3x2F64.CreateFromRects(new RectF64(PointF64.Zero, logo.Size), new RectF64(20, 20, 120, 120)));
/// </code>
/// </example>
[DebuggerDisplay("{Size.Width} × {Size.Height}, {_omissions.Length} omissions")]
public sealed class SvgPicture
{
    private readonly SvgOmission[] _omissions;

    private SvgPicture(Picture picture, SizeF64 size, RectF64? viewBox, SvgOmission[] omissions)
        => (Picture, Size, ViewBox, _omissions) = (picture, size, viewBox, omissions);

    /// <summary>Gets what to draw. It covers the rectangle from 0, 0 to <see cref="Size"/>, and nothing of it is outside.</summary>
    public Picture Picture { get; }

    /// <summary>Gets the size that the file wants, in pixels of CSS.</summary>
    /// <remarks>
    /// These are the attributes <c>width</c> and <c>height</c> of the root. If one is missing, it follows from the other and the proportions of the
    /// <see cref="ViewBox"/>. If both are, they are those of the <see cref="ViewBox"/>. Without one, the width is 300 and the height is 150, as in a browser.
    /// </remarks>
    public SizeF64 Size { get; }

    /// <summary>
    /// Gets the attribute <c>viewBox</c> of the root, or <see langword="null"/> if there is none: the part of its coordinates that the file shows. The
    /// <see cref="Picture"/> is already moved and scaled from it to the <see cref="Size"/>.
    /// </summary>
    public RectF64? ViewBox { get; }

    /// <summary>Gets what is in the file and not in the picture, or looks different there. It names each thing once, and at most 100.</summary>
    public ReadOnlySpan<SvgOmission> Omissions => _omissions;

    /// <summary>Loads an SVG file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or not a path.</exception>
    /// <exception cref="IOException">The file does not exist or cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file must not be read, or is a folder.</exception>
    /// <exception cref="InvalidDataException">The file is damaged or no SVG, or needs more than <see cref="SvgOptions.Default"/> allows.</exception>
    public static SvgPicture Load(string path) => Load(path, SvgOptions.Default);

    /// <summary>Loads an SVG file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The fonts, the color, the images of other files, and the limits.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or not a path.</exception>
    /// <exception cref="IOException">The file does not exist or cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file must not be read, or is a folder.</exception>
    /// <exception cref="InvalidDataException">The file is damaged or no SVG, or needs more than the options allow.</exception>
    public static SvgPicture Load(string path, SvgOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(options);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.SequentialScan);
        return Load(stream, options);
    }

    /// <summary>Loads an SVG file from a stream, which is read from its position to its end and stays open.</summary>
    /// <param name="stream">The stream.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The stream does not support reading.</exception>
    /// <exception cref="IOException">An error occurred while reading the stream.</exception>
    /// <exception cref="InvalidDataException">The file is damaged or no SVG, or needs more than <see cref="SvgOptions.Default"/> allows.</exception>
    public static SvgPicture Load(Stream stream) => Load(stream, SvgOptions.Default);

    /// <summary>Loads an SVG file from a stream, which is read from its position to its end and stays open.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="options">The fonts, the color, the images of other files, and the limits.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The stream does not support reading.</exception>
    /// <exception cref="IOException">An error occurred while reading the stream.</exception>
    /// <exception cref="InvalidDataException">The file is damaged or no SVG, or needs more than the options allow.</exception>
    public static SvgPicture Load(Stream stream, SvgOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        var data = new MemoryStream();
        var buffer = new byte[81920];
        for (int count; (count = stream.Read(buffer)) > 0;)
        {
            if (data.Length + count > options.MaxLength)
            {
                throw CreateTooLong(options);
            }
            data.Write(buffer, 0, count);
        }
        return Parse(data.GetBuffer().AsSpan(0, (int)data.Length), options);
    }

    /// <summary>Reads the text of an SVG file.</summary>
    /// <param name="text">The text.</param>
    /// <exception cref="InvalidDataException">The text is damaged or no SVG, or needs more than <see cref="SvgOptions.Default"/> allows.</exception>
    [OverloadResolutionPriority(1)]
    public static SvgPicture Parse(ReadOnlySpan<char> text) => Parse(text, SvgOptions.Default);

    /// <summary>Reads the text of an SVG file.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">The fonts, the color, the images of other files, and the limits.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The text is damaged or no SVG, or needs more than the options allow.</exception>
    [OverloadResolutionPriority(1)]
    public static SvgPicture Parse(ReadOnlySpan<char> text, SvgOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return text.Length > options.MaxLength ? throw CreateTooLong(options) : Read(text.ToString(), options);
    }

    /// <summary>Reads the bytes of an SVG file.</summary>
    /// <param name="data">The bytes, in UTF-8, UTF-16 or Latin 1. Bytes that are no character become <c>U+FFFD</c>.</param>
    /// <exception cref="InvalidDataException">The file is damaged or no SVG, or needs more than <see cref="SvgOptions.Default"/> allows.</exception>
    public static SvgPicture Parse(ReadOnlySpan<byte> data) => Parse(data, SvgOptions.Default);

    /// <summary>Reads the bytes of an SVG file.</summary>
    /// <param name="data">The bytes, in UTF-8, UTF-16 or Latin 1. Bytes that are no character become <c>U+FFFD</c>.</param>
    /// <param name="options">The fonts, the color, the images of other files, and the limits.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The file is damaged or no SVG, or needs more than the options allow.</exception>
    public static SvgPicture Parse(ReadOnlySpan<byte> data, SvgOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return data.Length > options.MaxLength ? throw CreateTooLong(options) : Read(Decode(data), options);
    }

    /// <summary>Reads the text of an SVG file with <see cref="SvgOptions.Default"/>, if it is one.</summary>
    /// <param name="text">The text.</param>
    /// <param name="picture">The picture, or <see langword="null"/>.</param>
    /// <param name="error">What is wrong, for a person, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if there is a picture.</returns>
    [OverloadResolutionPriority(1)]
    public static bool TryParse(ReadOnlySpan<char> text, [NotNullWhen(true)] out SvgPicture? picture, [NotNullWhen(false)] out string? error)
        => TryParse(text, SvgOptions.Default, out picture, out error);

    /// <summary>Reads the text of an SVG file, if it is one.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">The fonts, the color, the images of other files, and the limits.</param>
    /// <param name="picture">The picture, or <see langword="null"/>.</param>
    /// <param name="error">What is wrong, for a person, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if there is a picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    [OverloadResolutionPriority(1)]
    public static bool TryParse(ReadOnlySpan<char> text, SvgOptions options, [NotNullWhen(true)] out SvgPicture? picture, [NotNullWhen(false)] out string? error)
    {
        try
        {
            (picture, error) = (Parse(text, options), null);
        }
        catch (InvalidDataException e)
        {
            (picture, error) = (null, e.Message);
        }
        return picture is not null;
    }

    /// <summary>Reads the bytes of an SVG file with <see cref="SvgOptions.Default"/>, if it is one.</summary>
    /// <param name="data">The bytes, in UTF-8, UTF-16 or Latin 1. Bytes that are no character become <c>U+FFFD</c>.</param>
    /// <param name="picture">The picture, or <see langword="null"/>.</param>
    /// <param name="error">What is wrong, for a person, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if there is a picture.</returns>
    public static bool TryParse(ReadOnlySpan<byte> data, [NotNullWhen(true)] out SvgPicture? picture, [NotNullWhen(false)] out string? error)
        => TryParse(data, SvgOptions.Default, out picture, out error);

    /// <summary>Reads the bytes of an SVG file, if it is one.</summary>
    /// <param name="data">The bytes, in UTF-8, UTF-16 or Latin 1. Bytes that are no character become <c>U+FFFD</c>.</param>
    /// <param name="options">The fonts, the color, the images of other files, and the limits.</param>
    /// <param name="picture">The picture, or <see langword="null"/>.</param>
    /// <param name="error">What is wrong, for a person, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if there is a picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static bool TryParse(ReadOnlySpan<byte> data, SvgOptions options, [NotNullWhen(true)] out SvgPicture? picture, [NotNullWhen(false)] out string? error)
    {
        try
        {
            (picture, error) = (Parse(data, options), null);
        }
        catch (InvalidDataException e)
        {
            (picture, error) = (null, e.Message);
        }
        return picture is not null;
    }

    private static SvgPicture Read(string text, SvgOptions options)
    {
        var context = new SvgContext(options);
        using var reader = new SvgReader(text, context);
        var picture = reader.Draw();
        return new(picture, reader.Size, reader.ViewBox, context.GetOmissions());
    }

    private static InvalidDataException CreateTooLong(SvgOptions options) => new($"The SVG file is longer than {nameof(SvgOptions)}.{nameof(SvgOptions.MaxLength)} allows, {options.MaxLength}.");

    /// <summary>Gets the text of a file, whose encoding stands at its start.</summary>
    internal static string Decode(ReadOnlySpan<byte> data)
    {
        switch (data)
        {
            case [0xFF, 0xFE, 0, 0, ..] or [0, 0, 0xFE, 0xFF, ..]:
                throw CreateUnknownEncoding("utf-32");
            case [0xEF, 0xBB, 0xBF, ..]:
                return Encoding.UTF8.GetString(data[3..]);
            case [0xFF, 0xFE, ..]:
                return Encoding.Unicode.GetString(data[2..]);
            case [0xFE, 0xFF, ..]:
                return Encoding.BigEndianUnicode.GetString(data[2..]);
            case [(byte)'<', 0, ..]:
                return Encoding.Unicode.GetString(data);
            case [0, (byte)'<', ..]:
                return Encoding.BigEndianUnicode.GetString(data);
            case [0x1F, 0x8B, ..]:
                throw new InvalidDataException("The SVG file is compressed. Read it through a GZipStream.");
        }

        var name = "utf-8";
        if (data.StartsWith("<?xml"u8))
        {
            var declaration = Encoding.Latin1.GetString(data[..Math.Min(data.Length, 256)]);
            var end = declaration.IndexOf("?>", StringComparison.Ordinal);
            var start = declaration.IndexOf("encoding", StringComparison.Ordinal);
            if (start >= 0 && start < end && declaration.AsSpan(start, end - start).IndexOfAny('"', '\'') is > 0 and var quote)
            {
                var value = declaration.AsSpan(start + quote + 1, end - start - quote - 1);
                name = value[..Math.Max(0, value.IndexOf(declaration[start + quote]))].ToString().ToLowerInvariant();
            }
        }
        return name switch
        {
            "utf-8" or "utf8" or "us-ascii" or "ascii" => Encoding.UTF8.GetString(data),
            "iso-8859-1" or "latin1" => Encoding.Latin1.GetString(data),
            _ => throw CreateUnknownEncoding(name),
        };
    }

    private static InvalidDataException CreateUnknownEncoding(string name) => new($"The SVG file has the encoding '{name}'. Decode it, and give the text to {nameof(Parse)}.");
}
