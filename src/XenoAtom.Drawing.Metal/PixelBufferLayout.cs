// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using static Pomme.CoreFoundation;
using static Pomme.CoreVideo;

namespace XenoAtom.Drawing.Metal;

/// <summary>What the planes of a pixel buffer of Core Video are.</summary>
/// <param name="Subsampling">How many samples the color differences have.</param>
/// <param name="BitDepth">How many bits a sample has. More than 8 are in the upper bits of two bytes.</param>
/// <param name="IsFullRange">Whether the samples use all numbers.</param>
/// <param name="HasAlpha">Whether the third plane is an alpha.</param>
/// <param name="HasThreeColorPlanes">Whether each color difference has its own plane.</param>
internal readonly record struct PixelBufferLayout(ChromaSubsampling Subsampling, int BitDepth, bool IsFullRange, bool HasAlpha = false, bool HasThreeColorPlanes = false)
{
    private static ProfileOfCodes? s_lastProfile;

    /// <summary>Gets how many planes there are.</summary>
    public int PlaneCount => HasAlpha || HasThreeColorPlanes ? 3 : 2;

    /// <summary>Gets the layout of a pixel buffer.</summary>
    /// <exception cref="ArgumentNullException">The pixel buffer is null.</exception>
    /// <exception cref="ArgumentException">Its format is not one for video in planes.</exception>
    public static PixelBufferLayout Get(CVBufferRef pixelBuffer, string name)
    {
        if (pixelBuffer.Handle == 0)
        {
            throw new ArgumentNullException(name);
        }
        var type = CVPixelBufferGetPixelFormatType(pixelBuffer);
        return Find(type) ?? throw new ArgumentException($"A pixel buffer with the format {GetName(type)} is not video in planes that a renderer can read. Ask the decoder for another one with {nameof(kCVPixelBufferPixelFormatTypeKey)}, such as '420v', or 'x420' for 10 bits. {nameof(SurfaceTexture)} shows those with red, green and blue.", name);
    }

    /// <summary>Gets the four letters of a format.</summary>
    public static string GetName(uint type)
    {
        Span<char> letters = [(char)(type >> 24), (char)(type >> 16 & 0xFF), (char)(type >> 8 & 0xFF), (char)(type & 0xFF)];
        foreach (var letter in letters)
        {
            if (letter is < ' ' or > '~')
            {
                return string.Create(CultureInfo.InvariantCulture, $"0x{type:X8}");
            }
        }
        return $"'{letters}'";
    }

    /// <summary>Gets what the numbers of a pixel buffer mean, from its format and its attachments.</summary>
    /// <exception cref="ArgumentException">The attachments have a matrix or colors that cannot be converted.</exception>
    public unsafe VideoFormat GetFormat(CVBufferRef pixelBuffer, string name)
    {
        // Without an attachment, or with "unspecified", which is 2, the numbers are those of usual video.
        var matrix = GetCode(kCVImageBufferYCbCrMatrixKey) switch
        {
            1 or 2 => VideoMatrix.Bt709,
            5 or 6 => VideoMatrix.Bt601,
            9 => VideoMatrix.Bt2020,
            var other => throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"A renderer cannot convert the matrix {other} of H.273."), name),
        };
        var primaries = GetCode(kCVImageBufferColorPrimariesKey) is not 2 and var code ? code : 1;

        // The curve of the camera is not the one of a display. Players show such video like sRGB, as the default of VideoFormat does.
        var transfer = GetCode(kCVImageBufferTransferFunctionKey) is not (1 or 2 or 6 or 14 or 15) and var curve ? curve : 13;
        var profile = GetProfile(primaries, transfer);
        if (!profile.IsSupported)
        {
            throw new ArgumentException($"A renderer cannot convert the colors of the pixel buffer: {profile.Name}.", name);
        }
        return new()
        {
            Matrix = matrix,
            Subsampling = Subsampling,
            ChromaPosition = GetChromaPosition(pixelBuffer),
            IsFullRange = IsFullRange,
            BitDepth = BitDepth,
            UsesUpperBits = BitDepth > 8,
            IsAlphaPremultiplied = HasAlpha && !IsAlphaStraight(pixelBuffer),
            Profile = profile,
            PeakLuminance = transfer is 16 or 18 ? GetPeakLuminance(pixelBuffer) : null,
        };

        int GetCode(void* key)
        {
            var value = CVBufferCopyAttachment(pixelBuffer, new((nint)key), null);
            if (value is null)
            {
                return 2;
            }
            var text = new CFStringRef((nint)value);
            var number = CFGetTypeID(value) != CFStringGetTypeID() ? 2
                : key == kCVImageBufferYCbCrMatrixKey ? CVYCbCrMatrixGetIntegerCodePointForString(text)
                : key == kCVImageBufferColorPrimariesKey ? CVColorPrimariesGetIntegerCodePointForString(text)
                : CVTransferFunctionGetIntegerCodePointForString(text);
            CFRelease(value);
            return number;
        }
    }

    // Without the attachment, the colors are multiplied, as for the encoder of VideoToolbox.
    private static unsafe bool IsAlphaStraight(CVBufferRef pixelBuffer)
    {
        var value = CVBufferCopyAttachment(pixelBuffer, new((nint)kCVImageBufferAlphaChannelModeKey), null);
        if (value is null)
        {
            return false;
        }
        var isStraight = CFEqual(value, kCVImageBufferAlphaChannelMode_StraightAlpha) != 0;
        CFRelease(value);
        return isStraight;
    }

    /// <summary>Gets the part of the planes that is the picture.</summary>
    public static Rect32 GetVisibleArea(CVBufferRef pixelBuffer, Size32 size)
    {
        // Its origin is the lower left corner.
        var clean = CVImageBufferGetCleanRect(pixelBuffer);
        var (left, right) = (Round(clean.origin.x, size.Width), Round(clean.origin.x + clean.size.width, size.Width));
        var (top, bottom) = (Round(size.Height - clean.origin.y - clean.size.height, size.Height), Round(size.Height - clean.origin.y, size.Height));
        return right > left && bottom > top ? new(left, top, right, bottom) : new(Point32.Zero, size);

        static int Round(double value, int limit) => double.IsFinite(value) ? (int)Math.Clamp(Math.Round(value), 0, limit) : 0;
    }

    // The compressed formats with 10 bits are missing: their samples have no padding, and Metal has no public pixel format for them.
    private static PixelBufferLayout? Find(uint type) => type switch
    {
        kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange or kCVPixelFormatType_Lossless_420YpCbCr8BiPlanarVideoRange
            or kCVPixelFormatType_Lossy_420YpCbCr8BiPlanarVideoRange => new(ChromaSubsampling.Chroma420, 8, false),
        kCVPixelFormatType_420YpCbCr8BiPlanarFullRange or kCVPixelFormatType_Lossless_420YpCbCr8BiPlanarFullRange
            or kCVPixelFormatType_Lossy_420YpCbCr8BiPlanarFullRange => new(ChromaSubsampling.Chroma420, 8, true),
        kCVPixelFormatType_422YpCbCr8BiPlanarVideoRange => new(ChromaSubsampling.Chroma422, 8, false),
        kCVPixelFormatType_422YpCbCr8BiPlanarFullRange => new(ChromaSubsampling.Chroma422, 8, true),
        kCVPixelFormatType_444YpCbCr8BiPlanarVideoRange => new(ChromaSubsampling.Chroma444, 8, false),
        kCVPixelFormatType_444YpCbCr8BiPlanarFullRange => new(ChromaSubsampling.Chroma444, 8, true),
        kCVPixelFormatType_420YpCbCr10BiPlanarVideoRange => new(ChromaSubsampling.Chroma420, 10, false),
        kCVPixelFormatType_420YpCbCr10BiPlanarFullRange => new(ChromaSubsampling.Chroma420, 10, true),
        kCVPixelFormatType_422YpCbCr10BiPlanarVideoRange => new(ChromaSubsampling.Chroma422, 10, false),
        kCVPixelFormatType_422YpCbCr10BiPlanarFullRange => new(ChromaSubsampling.Chroma422, 10, true),
        kCVPixelFormatType_444YpCbCr10BiPlanarVideoRange => new(ChromaSubsampling.Chroma444, 10, false),
        kCVPixelFormatType_444YpCbCr10BiPlanarFullRange => new(ChromaSubsampling.Chroma444, 10, true),

        // The lowest 4 of 16 bits have no effect
        kCVPixelFormatType_422YpCbCr16BiPlanarVideoRange => new(ChromaSubsampling.Chroma422, 12, false),
        kCVPixelFormatType_444YpCbCr16BiPlanarVideoRange => new(ChromaSubsampling.Chroma444, 12, false),
        kCVPixelFormatType_420YpCbCr8Planar => new(ChromaSubsampling.Chroma420, 8, false, HasThreeColorPlanes: true),
        kCVPixelFormatType_420YpCbCr8PlanarFullRange => new(ChromaSubsampling.Chroma420, 8, true, HasThreeColorPlanes: true),
        kCVPixelFormatType_420YpCbCr8VideoRange_8A_TriPlanar => new(ChromaSubsampling.Chroma420, 8, false, HasAlpha: true),
        _ => null,
    };

    // A stream asks for the same profile at each frame.
    private static ColorProfile GetProfile(int primaries, int transfer)
    {
        if (s_lastProfile is { } last && last.Primaries == primaries && last.Transfer == transfer)
        {
            return last.Profile;
        }
        var profile = ColorProfile.FromCicp(primaries, transfer);
        s_lastProfile = new(primaries, transfer, profile);
        return profile;
    }

    private static unsafe ChromaPosition GetChromaPosition(CVBufferRef pixelBuffer)
    {
        var value = CVBufferCopyAttachment(pixelBuffer, new((nint)kCVImageBufferChromaLocationTopFieldKey), null);
        if (value is null)
        {
            return ChromaPosition.Left;
        }

        // Those of the lower row are rare, and count as the nearest one.
        var position = Is(kCVImageBufferChromaLocation_TopLeft) ? ChromaPosition.TopLeft
            : Is(kCVImageBufferChromaLocation_Center) || Is(kCVImageBufferChromaLocation_Top) || Is(kCVImageBufferChromaLocation_Bottom) ? ChromaPosition.Center
            : ChromaPosition.Left;
        CFRelease(value);
        return position;

        bool Is(void* text) => CFEqual(value, text) != 0;
    }

    // The brightest pixel of the content, or else the brightest one of the display on which it was made. Both have the bytes of H.265, with the highest first.
    private static unsafe double? GetPeakLuminance(CVBufferRef pixelBuffer)
    {
        if (Read(kCVImageBufferContentLightLevelInfoKey, 0, 2) is > 0 and var content)
        {
            return content;
        }
        return Read(kCVImageBufferMasteringDisplayColorVolumeKey, 16, 4) is > 0 and var display ? display / 10000.0 : null;

        uint Read(void* key, int offset, int size)
        {
            var value = CVBufferCopyAttachment(pixelBuffer, new((nint)key), null);
            if (value is null)
            {
                return 0;
            }
            var data = new CFDataRef((nint)value);
            var number = 0u;
            if (CFGetTypeID(value) == CFDataGetTypeID() && CFDataGetLength(data) >= offset + size)
            {
                var bytes = new ReadOnlySpan<byte>(CFDataGetBytePtr(data) + offset, size);
                number = size == 2 ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);
            }
            CFRelease(value);
            return number;
        }
    }

    private sealed record ProfileOfCodes(int Primaries, int Transfer, ColorProfile Profile);
}
