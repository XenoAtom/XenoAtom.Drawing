// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

public sealed partial class Bitmap
{
    /// <summary>Loads an image from a file, as <see cref="BitmapFormat.Rgba8Srgb"/>.</summary>
    /// <param name="path">The path of the file. Its first bytes say which format it has, not its extension.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not read the file.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, has something that is not supported, or is too large.</exception>
    public static Bitmap Load(string path) => Load(path, BitmapDecodeOptions.Default);

    /// <summary>Loads an image from a file.</summary>
    /// <param name="path">The path of the file. Its first bytes say which format it has, not its extension.</param>
    /// <param name="options">The format of the bitmap, and the limits.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not read the file.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, has something that is not supported, or is too large.</exception>
    public static Bitmap Load(string path, BitmapDecodeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        using var stream = OpenRead(path, FileOptions.SequentialScan);
        return Load(stream, options);
    }

    /// <summary>Loads an image from a stream, as <see cref="BitmapFormat.Rgba8Srgb"/>.</summary>
    /// <param name="stream">The stream, from its current position on. It is read to its end, and stays open.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, has something that is not supported, or is too large.</exception>
    public static Bitmap Load(Stream stream) => Load(stream, BitmapDecodeOptions.Default);

    /// <summary>Loads an image from a stream.</summary>
    /// <param name="stream">The stream, from its current position on. It is read to its end, and stays open.</param>
    /// <param name="options">The format of the bitmap, and the limits.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, has something that is not supported, or is too large.</exception>
    public static Bitmap Load(Stream stream, BitmapDecodeOptions options)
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

    /// <summary>Loads an image from a file, as <see cref="BitmapFormat.Rgba8Srgb"/>, without holding up the caller.</summary>
    /// <param name="path">The path of the file. Its first bytes say which format it has, not its extension.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not read the file.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, has something that is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static Task<Bitmap> LoadAsync(string path, CancellationToken cancellationToken = default) => LoadAsync(path, BitmapDecodeOptions.Default, cancellationToken);

    /// <summary>Loads an image from a file without holding up the caller: a thread of the pool decodes it.</summary>
    /// <param name="path">The path of the file. Its first bytes say which format it has, not its extension.</param>
    /// <param name="options">The format of the bitmap, and the limits.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not read the file.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, has something that is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static async Task<Bitmap> LoadAsync(string path, BitmapDecodeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var stream = OpenRead(path, FileOptions.SequentialScan | FileOptions.Asynchronous);
        await using (stream.ConfigureAwait(false))
        {
            return await LoadAsync(stream, options, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Loads an image from a stream, as <see cref="BitmapFormat.Rgba8Srgb"/>, without holding up the caller.</summary>
    /// <param name="stream">The stream, from its current position on. It is read to its end, and stays open.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, has something that is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static Task<Bitmap> LoadAsync(Stream stream, CancellationToken cancellationToken = default) => LoadAsync(stream, BitmapDecodeOptions.Default, cancellationToken);

    /// <summary>Loads an image from a stream without holding up the caller: a thread of the pool decodes it.</summary>
    /// <param name="stream">The stream, from its current position on. It is read to its end, and stays open.</param>
    /// <param name="options">The format of the bitmap, and the limits.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, has something that is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static async Task<Bitmap> LoadAsync(Stream stream, BitmapDecodeOptions options, CancellationToken cancellationToken = default)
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

    /// <summary>Decodes an image from memory, as <see cref="BitmapFormat.Rgba8Srgb"/>.</summary>
    /// <param name="data">The whole file. Its first bytes say which format it has.</param>
    /// <exception cref="BitmapDecodeException">The data is no image, is damaged, has something that is not supported, or is too large.</exception>
    public static Bitmap Decode(ReadOnlySpan<byte> data) => Decode(data, BitmapDecodeOptions.Default);

    /// <summary>Decodes an image from memory.</summary>
    /// <param name="data">The whole file. Its first bytes say which format it has.</param>
    /// <param name="options">The format of the bitmap, and the limits.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="BitmapDecodeException">The data is no image, is damaged, has something that is not supported, or is too large.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        return BitmapCodecs.FindOrThrow(data).Decode(data, options, cancellationToken);
    }

    /// <summary>Decodes an image from memory as <see cref="BitmapFormat.Rgba8Srgb"/> without throwing on bad or oversized files.</summary>
    /// <param name="data">The whole file. Its first bytes say which format it has.</param>
    /// <param name="bitmap">The decoded bitmap when the method returns <see langword="true"/>, or <see langword="null"/> on failure.</param>
    /// <param name="error">The reason decoding failed, or <see langword="null"/> when the method returns <see langword="true"/>.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns><see langword="true"/> if the image was decoded; <see langword="false"/> if the data is not a supported image, is damaged, or exceeds the limits.</returns>
    /// <remarks>A file that cannot be decoded still costs an exception internally. Cancellation still throws.</remarks>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static bool TryDecode(ReadOnlySpan<byte> data, [NotNullWhen(true)] out Bitmap? bitmap, [NotNullWhen(false)] out BitmapDecodeError? error, CancellationToken cancellationToken = default)
        => TryDecode(data, BitmapDecodeOptions.Default, out bitmap, out error, cancellationToken);

    /// <summary>Decodes an image from memory without throwing on bad or oversized files.</summary>
    /// <param name="data">The whole file. Its first bytes say which format it has.</param>
    /// <param name="options">The format of the bitmap, and the limits.</param>
    /// <param name="bitmap">The decoded bitmap when the method returns <see langword="true"/>, or <see langword="null"/> on failure.</param>
    /// <param name="error">The reason decoding failed, or <see langword="null"/> when the method returns <see langword="true"/>.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns><see langword="true"/> if the image was decoded; <see langword="false"/> if the data is not a supported image, is damaged, or exceeds the limits.</returns>
    /// <remarks>A file that cannot be decoded still costs an exception internally. Caller errors and cancellation still throw.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public static bool TryDecode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, [NotNullWhen(true)] out Bitmap? bitmap, [NotNullWhen(false)] out BitmapDecodeError? error, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            bitmap = Decode(data, options, cancellationToken);
            error = null;
            return true;
        }
        catch (BitmapDecodeException e)
        {
            bitmap = null;
            error = e.Error;
            return false;
        }
    }

    /// <summary>Encodes the bitmap as a file in memory.</summary>
    /// <param name="options">The options of a format, such as <see cref="PngEncodeOptions"/>. Their type chooses it.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are not valid for their codec.</exception>
    /// <exception cref="NotSupportedException">The format cannot store such a bitmap.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public byte[] Encode(BitmapEncodeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Encode(options.Codec, options, cancellationToken).WrittenSpan.ToArray();
    }

    /// <summary>Saves the bitmap as a file, with the default options of its format.</summary>
    /// <param name="path">The path of the file. An existing one is replaced. The extension says which format it gets, such as <c>.png</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="NotSupportedException">No codec writes files with this extension, or the format cannot store such a bitmap.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not write the file.</exception>
    public void Save(string path)
    {
        // The file is written at the end, so an existing one stays as it is when something fails before.
        var file = Encode(FindEncoder(path), null, default);
        File.WriteAllBytes(path, file.WrittenSpan);
    }

    /// <summary>Saves the bitmap as a file.</summary>
    /// <param name="path">The path of the file. An existing one is replaced. Its extension does not matter.</param>
    /// <param name="options">The options of a format, such as <see cref="PngEncodeOptions"/>. Their type chooses it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are not valid for their codec.</exception>
    /// <exception cref="NotSupportedException">The format cannot store such a bitmap.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not write the file.</exception>
    public void Save(string path, BitmapEncodeOptions options)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        var file = Encode(options.Codec, options, default);
        File.WriteAllBytes(path, file.WrittenSpan);
    }

    /// <summary>Writes the bitmap into a stream, as a file.</summary>
    /// <param name="stream">The stream. It stays open.</param>
    /// <param name="options">The options of a format, such as <see cref="PngEncodeOptions"/>. Their type chooses it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are not valid for their codec.</exception>
    /// <exception cref="NotSupportedException">The format cannot store such a bitmap.</exception>
    /// <exception cref="IOException">The stream cannot be written.</exception>
    public void Save(Stream stream, BitmapEncodeOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        stream.Write(Encode(options.Codec, options, default).WrittenSpan);
    }

    /// <summary>Saves the bitmap as a file with the default options of its format, without holding up the caller.</summary>
    /// <param name="path">The path of the file. An existing one is replaced. The extension says which format it gets, such as <c>.png</c>.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="NotSupportedException">No codec writes files with this extension, or the format cannot store such a bitmap.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not write the file.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public async Task SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        var codec = FindEncoder(path);
        var file = await Task.Run(() => Encode(codec, null, cancellationToken), cancellationToken).ConfigureAwait(false);
        await File.WriteAllBytesAsync(path, file.WrittenMemory, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Saves the bitmap as a file without holding up the caller: a thread of the pool encodes it.</summary>
    /// <param name="path">The path of the file. An existing one is replaced. Its extension does not matter.</param>
    /// <param name="options">The options of a format, such as <see cref="PngEncodeOptions"/>. Their type chooses it.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are not valid for their codec.</exception>
    /// <exception cref="NotSupportedException">The format cannot store such a bitmap.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not write the file.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public async Task SaveAsync(string path, BitmapEncodeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        var file = await Task.Run(() => Encode(options.Codec, options, cancellationToken), cancellationToken).ConfigureAwait(false);
        await File.WriteAllBytesAsync(path, file.WrittenMemory, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes the bitmap into a stream as a file, without holding up the caller: a thread of the pool encodes it.</summary>
    /// <param name="stream">The stream. It stays open.</param>
    /// <param name="options">The options of a format, such as <see cref="PngEncodeOptions"/>. Their type chooses it.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are not valid for their codec.</exception>
    /// <exception cref="NotSupportedException">The format cannot store such a bitmap.</exception>
    /// <exception cref="IOException">The stream cannot be written.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    public async Task SaveAsync(Stream stream, BitmapEncodeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        var file = await Task.Run(() => Encode(options.Codec, options, cancellationToken), cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(file.WrittenMemory, cancellationToken).ConfigureAwait(false);
    }

    private static FileStream OpenRead(string path, FileOptions options) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, options);

    private static IBitmapCodec FindEncoder(string path)
        => BitmapCodecs.FindEncoder(path) ?? throw new NotSupportedException($"No codec writes files with the extension \"{Path.GetExtension(path)}\".");

    private ArrayBufferWriter<byte> Encode(IBitmapCodec codec, BitmapEncodeOptions? options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var writer = new ArrayBufferWriter<byte>();
        codec.Encode(this, options, writer, cancellationToken);
        return writer;
    }
}
