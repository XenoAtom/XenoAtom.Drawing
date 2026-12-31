// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using XenoAtom.Drawing.Codecs.Jpeg;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// An image made of a base rendition and an ISO/IEC 21496-1 gain map that adapts its dynamic range to the headroom of the screen.
/// </summary>
/// <remarks>
/// <para>
/// When <see cref="OutputColor.Headroom"/> is unset, <see cref="Base"/> is shown directly with no extra work unless
/// <see cref="ImageOptions.MaxHeadroom"/> or <see cref="ImagePattern.MaxHeadroom"/> lowers the headroom below <see cref="GainMapMetadata.BaseHeadroom"/>
/// (<c>min(Headroom ?? BaseHeadroom, MaxHeadroom ?? ∞)</c>).
/// </para>
/// <para>
/// <see cref="GainMap"/> stores logarithmic gain values encoded with <see cref="GainMapChannel.Gamma"/>, not colors: its bytes are never decoded
/// with the sRGB curve or a color profile.
/// </para>
/// <para>
/// A smaller copy is made of the base and of the map, each for itself, so a light of one pixel can become darker than the same photo that was made smaller after the gain.
/// </para>
/// </remarks>
[DebuggerDisplay("{Base.Width} × {Base.Height}, GainMap {GainMap.Width} × {GainMap.Height}")]
public sealed class GainMapImage : ImageSource
{
    /// <summary>Creates a gain map image from a base bitmap, a gain map bitmap, and its metadata.</summary>
    /// <param name="baseImage">The base rendition, typically an 8-bit SDR photo.</param>
    /// <param name="gainMap">
    /// The gain map, with format <see cref="BitmapFormat.Gray8Srgb"/> or <see cref="BitmapFormat.Rgba8Srgb"/> and <see cref="BitmapAlpha.Opaque"/>.
    /// Its bytes hold non-color gain values in [0, 255].
    /// </param>
    /// <param name="metadata">How the gain map scales the base pixels.</param>
    /// <exception cref="ArgumentNullException"><paramref name="baseImage"/> or <paramref name="gainMap"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="baseImage"/> or <paramref name="gainMap"/> is empty, <paramref name="gainMap"/> has an unsupported format or alpha, or
    /// <paramref name="metadata"/> contains non-finite numbers, a gamma not greater than 0, <see cref="GainMapChannel.MaxStops"/> less than
    /// <see cref="GainMapChannel.MinStops"/>, a headroom less than 1, or unknown primaries.
    /// </exception>
    public GainMapImage(Bitmap baseImage, Bitmap gainMap, in GainMapMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(baseImage);
        ArgumentNullException.ThrowIfNull(gainMap);
        if (baseImage.Size.IsEmpty)
        {
            throw new ArgumentException("The base image cannot be empty.", nameof(baseImage));
        }
        if (gainMap.Size.IsEmpty)
        {
            throw new ArgumentException("The gain map cannot be empty.", nameof(gainMap));
        }
        if (gainMap.Format is not (BitmapFormat.Gray8Srgb or BitmapFormat.Rgba8Srgb))
        {
            throw new ArgumentException($"The gain map format {gainMap.Format} is not supported. Use {nameof(BitmapFormat.Gray8Srgb)} or {nameof(BitmapFormat.Rgba8Srgb)}.", nameof(gainMap));
        }
        if (gainMap.Alpha != BitmapAlpha.Opaque)
        {
            throw new ArgumentException($"The gain map cannot have alpha ({gainMap.Alpha}). Use {nameof(BitmapAlpha.Opaque)}.", nameof(gainMap));
        }

        ValidateMetadata(metadata, nameof(metadata));
        Base = baseImage;
        GainMap = gainMap;
        Metadata = metadata;
        MapLevelOffset = GainMapMapping.GetLevelOffset(baseImage.Size, gainMap.Size);
    }

    /// <summary>Gets the precomputed integer map level offset <c>k</c> for <see cref="GainMapMapping"/>.</summary>
    internal int MapLevelOffset { get; }

    /// <summary>Gets the base rendition of the image.</summary>
    public Bitmap Base { get; }

    /// <summary>
    /// Gets the gain map bitmap (<see cref="BitmapFormat.Gray8Srgb"/> or <see cref="BitmapFormat.Rgba8Srgb"/>, <see cref="BitmapAlpha.Opaque"/>).
    /// Its bytes are non-color gain samples, never sRGB colors.
    /// </summary>
    public Bitmap GainMap { get; }

    /// <summary>Gets the metadata describing how <see cref="GainMap"/> applies to <see cref="Base"/>.</summary>
    public GainMapMetadata Metadata { get; }

    /// <inheritdoc />
    public override Size32 Size => Base.Size;

    internal override bool IsOpaque => Base.IsOpaque;

    internal override bool IsLive => true;

    internal override bool DependsOnHeadroom => true;

    internal override ImageColors Colors => Base.Colors;

    private GainMapRawPyramid? _rawMapLevels;

    /// <summary>Gets the non-sRGB raw byte pyramid of <see cref="GainMap"/>.</summary>
    internal GainMapRawPyramid RawGainMapLevels => _rawMapLevels ?? Interlocked.CompareExchange(ref _rawMapLevels, new(GainMap), null) ?? _rawMapLevels;

    internal override Rect32 GetChangesSince(ref long revision)
    {
        if (revision == 1)
        {
            return Rect32.Empty;
        }
        revision = 1;
        return new(Point32.Zero, Size);
    }

    /// <summary>Loads an image with a gain map from a file, decoding the base as <see cref="BitmapFormat.Rgba8Srgb"/>.</summary>
    /// <param name="path">The path of the file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not read the file.</exception>
    /// <exception cref="BitmapDecodeException">The file has no gain map, is damaged, is not supported, or is too large.</exception>
    public static GainMapImage Load(string path) => Load(path, BitmapDecodeOptions.Default);

    /// <summary>Loads an image with a gain map from a file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The format of <see cref="Base"/>, orientation handling, and limits shared by both images.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not read the file.</exception>
    /// <exception cref="BitmapDecodeException">The file has no gain map, is damaged, is not supported, or is too large.</exception>
    public static GainMapImage Load(string path, BitmapDecodeOptions options)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.SequentialScan);
        return Load(stream, options);
    }

    /// <summary>Loads an image with a gain map from a stream, decoding the base as <see cref="BitmapFormat.Rgba8Srgb"/>.</summary>
    /// <param name="stream">The stream, from its current position on. It is read to its end, and stays open.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    /// <exception cref="BitmapDecodeException">The stream has no gain map, is damaged, is not supported, or is too large.</exception>
    public static GainMapImage Load(Stream stream) => Load(stream, BitmapDecodeOptions.Default);

    /// <summary>Loads an image with a gain map from a stream.</summary>
    /// <param name="stream">The stream, from its current position on. It is read to its end, and stays open.</param>
    /// <param name="options">The format of <see cref="Base"/>, orientation handling, and limits shared by both images.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    /// <exception cref="BitmapDecodeException">The stream has no gain map, is damaged, is not supported, or is too large.</exception>
    public static GainMapImage Load(Stream stream, BitmapDecodeOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        var file = new FileContent(stream, options);
        while (file.Prepare())
        {
            file.Add(stream.Read(file.Free.Span));
        }
        return Decode(file.Data.Span, options);
    }

    /// <summary>Loads an image with a gain map from a file without holding up the caller.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not read the file.</exception>
    /// <exception cref="BitmapDecodeException">The file has no gain map, is damaged, is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static Task<GainMapImage> LoadAsync(string path, CancellationToken cancellationToken = default)
        => LoadAsync(path, BitmapDecodeOptions.Default, cancellationToken);

    /// <summary>Loads an image with a gain map from a file without holding up the caller: a thread of the pool decodes it.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The format of <see cref="Base"/>, orientation handling, and limits shared by both images.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not read the file.</exception>
    /// <exception cref="BitmapDecodeException">The file has no gain map, is damaged, is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static async Task<GainMapImage> LoadAsync(string path, BitmapDecodeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.SequentialScan | FileOptions.Asynchronous);
        await using (stream.ConfigureAwait(false))
        {
            return await LoadAsync(stream, options, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Loads an image with a gain map from a stream without holding up the caller.</summary>
    /// <param name="stream">The stream, from its current position on. It is read to its end, and stays open.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    /// <exception cref="BitmapDecodeException">The stream has no gain map, is damaged, is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static Task<GainMapImage> LoadAsync(Stream stream, CancellationToken cancellationToken = default)
        => LoadAsync(stream, BitmapDecodeOptions.Default, cancellationToken);

    /// <summary>Loads an image with a gain map from a stream without holding up the caller: a thread of the pool decodes it.</summary>
    /// <param name="stream">The stream, from its current position on. It is read to its end, and stays open.</param>
    /// <param name="options">The format of <see cref="Base"/>, orientation handling, and limits shared by both images.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    /// <exception cref="BitmapDecodeException">The stream has no gain map, is damaged, is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static async Task<GainMapImage> LoadAsync(Stream stream, BitmapDecodeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        var file = new FileContent(stream, options);
        while (file.Prepare())
        {
            file.Add(await stream.ReadAsync(file.Free, cancellationToken).ConfigureAwait(false));
        }
        return await Task.Run(() => Decode(file.Data.Span, options, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Decodes an image with a gain map from memory, decoding the base as <see cref="BitmapFormat.Rgba8Srgb"/>.</summary>
    /// <param name="data">The whole file.</param>
    /// <exception cref="BitmapDecodeException">The data has no gain map, is damaged, is not supported, or is too large.</exception>
    public static GainMapImage Decode(ReadOnlySpan<byte> data) => Decode(data, BitmapDecodeOptions.Default);

    /// <summary>Decodes an image with a gain map from memory.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="options">The format of <see cref="Base"/>, orientation handling, and limits shared by both images.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="BitmapDecodeException">The data has no gain map, is damaged, is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static GainMapImage Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        var codec = BitmapCodecs.FindOrThrow(data);
        if (codec != JpegCodec.Instance)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"Gain maps are not supported for {codec.Name} files.");
        }
        return JpegGainMap.Decode(data, options, cancellationToken);
    }

    /// <summary>Decodes an image with a gain map from memory as <see cref="BitmapFormat.Rgba8Srgb"/> without throwing on bad or oversized files.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="image">The decoded image when the method returns <see langword="true"/>, or <see langword="null"/> on failure.</param>
    /// <param name="error">The reason decoding failed, or <see langword="null"/> when the method returns <see langword="true"/>.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns><see langword="true"/> if the image was decoded; <see langword="false"/> if the file has no gain map, is damaged, is not supported, or exceeds the limits.</returns>
    /// <remarks>A file that cannot be decoded still costs an exception internally. Cancellation still throws.</remarks>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static bool TryDecode(ReadOnlySpan<byte> data, [NotNullWhen(true)] out GainMapImage? image, [NotNullWhen(false)] out BitmapDecodeError? error, CancellationToken cancellationToken = default)
        => TryDecode(data, BitmapDecodeOptions.Default, out image, out error, cancellationToken);

    /// <summary>Decodes an image with a gain map from memory without throwing on bad or oversized files.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="options">The format of <see cref="Base"/>, orientation handling, and limits shared by both images.</param>
    /// <param name="image">The decoded image when the method returns <see langword="true"/>, or <see langword="null"/> on failure.</param>
    /// <param name="error">The reason decoding failed, or <see langword="null"/> when the method returns <see langword="true"/>.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns><see langword="true"/> if the image was decoded; <see langword="false"/> if the file has no gain map, is damaged, is not supported, or exceeds the limits.</returns>
    /// <remarks>A file that cannot be decoded still costs an exception internally. Caller errors and cancellation still throw.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static bool TryDecode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, [NotNullWhen(true)] out GainMapImage? image, [NotNullWhen(false)] out BitmapDecodeError? error, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            image = Decode(data, options, cancellationToken);
            error = null;
            return true;
        }
        catch (BitmapDecodeException e)
        {
            image = null;
            error = e.Error;
            return false;
        }
    }

    internal static void ValidateMetadata(in GainMapMetadata metadata, string paramName)
    {
        if (metadata.Primaries > ColorPrimaries.Rec2020)
        {
            throw new ArgumentException($"The color primaries {metadata.Primaries} do not exist.", paramName);
        }
        if (!(metadata.BaseHeadroom >= 1.0 && double.IsFinite(metadata.BaseHeadroom)))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"BaseHeadroom ({metadata.BaseHeadroom}) must be a finite number of at least 1."), paramName);
        }
        if (!(metadata.AlternateHeadroom >= 1.0 && double.IsFinite(metadata.AlternateHeadroom)))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"AlternateHeadroom ({metadata.AlternateHeadroom}) must be a finite number of at least 1."), paramName);
        }
        ValidateChannel(metadata.Red, nameof(GainMapMetadata.Red), paramName);
        ValidateChannel(metadata.Green, nameof(GainMapMetadata.Green), paramName);
        ValidateChannel(metadata.Blue, nameof(GainMapMetadata.Blue), paramName);
    }

    private static void ValidateChannel(in GainMapChannel channel, string channelName, string paramName)
    {
        if (!double.IsFinite(channel.MinStops))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{channelName}.MinStops ({channel.MinStops}) must be finite."), paramName);
        }
        if (!double.IsFinite(channel.MaxStops))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{channelName}.MaxStops ({channel.MaxStops}) must be finite."), paramName);
        }
        if (channel.MaxStops < channel.MinStops)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{channelName}.MaxStops ({channel.MaxStops}) must be at least {channelName}.MinStops ({channel.MinStops})."), paramName);
        }
        if (!(channel.Gamma > 0.0 && double.IsFinite(channel.Gamma)))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{channelName}.Gamma ({channel.Gamma}) must be a finite number greater than 0."), paramName);
        }
        if (!double.IsFinite(channel.BaseOffset))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{channelName}.BaseOffset ({channel.BaseOffset}) must be finite."), paramName);
        }
        if (!double.IsFinite(channel.AlternateOffset))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{channelName}.AlternateOffset ({channel.AlternateOffset}) must be finite."), paramName);
        }
    }

    /// <inheritdoc />
    public override string ToString() => $"{nameof(GainMapImage)} {Base.Width} × {Base.Height}, GainMap {GainMap.Width} × {GainMap.Height}";
}
