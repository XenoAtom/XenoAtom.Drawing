// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace XenoAtom.Drawing;

/// <summary>What the numbers of an image mean as colors. A file has a name for it or describes it. Without either, it is sRGB.</summary>
/// <remarks>
/// Decoding converts the colors to those of a <see cref="BitmapFormat"/>, so a <see cref="Bitmap"/> has no profile. This is possible for gray with a curve, for
/// red, green and blue with a curve each and a matrix, such as Display P3 and Adobe RGB, and for red, green and blue or four inks with tables, as
/// profiles of printers and scanners have them. Others, such as those for more than four inks, are recognized but not converted:
/// <see cref="IsSupported"/> is <c>false</c>.
/// </remarks>
[DebuggerDisplay("{Name}")]
public sealed class ColorProfile : IEquatable<ColorProfile>
{
    private enum ProfileKind : byte { Cicp, Icc, Other }

    internal readonly record struct IccHash(ulong A, ulong B, ulong C, ulong D)
    {
        public static IccHash Compute(ReadOnlySpan<byte> data)
        {
            IccHash hash = default;
            SHA256.HashData(data, MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref hash, 1)));
            return hash;
        }

        public int FirstInt32 => unchecked((int)A);
    }

    // Three curves for colors, one for gray, none if the profile has tables or is not supported.
    private readonly ToneCurve[] _curves;
    private readonly ProfileKind _kind;
    private readonly int _cicpPrimaries;
    private readonly int _cicpTransfer;
    private readonly IccHash _iccHash;
    private readonly int _hashCode;

    private ColorProfile(string name, ToneCurve[] curves, ColorSpaceMatrix? toSrgb, IccTables? tables = null, (int Primaries, int Transfer)? cicp = null, IccHash? iccHash = null)
    {
        Name = name;
        Tables = tables;
        ToSrgb = toSrgb is { IsCloseToIdentity: false } ? toSrgb : null;

        // With the exact numbers, the rounding of the file does not get into the pixels.
        var hasCurveOfSrgb = curves.Length > 0 && Array.TrueForAll(curves, static curve => curve == ToneCurve.Srgb || curve.IsCloseToSrgb());
        IsSrgb = hasCurveOfSrgb && ToSrgb is null;
        IsDisplayP3 = hasCurveOfSrgb && ToSrgb is { } matrix && matrix.IsCloseTo(ColorSpaceMatrix.DisplayP3ToSrgb);
        ToSrgb = IsDisplayP3 ? ColorSpaceMatrix.DisplayP3ToSrgb : ToSrgb;
        _curves = IsSrgb || IsDisplayP3 ? Array.ConvertAll(curves, static _ => ToneCurve.Srgb) : curves;

        if (cicp is var (primaries, transfer))
        {
            _kind = ProfileKind.Cicp;
            _cicpPrimaries = primaries;
            _cicpTransfer = transfer;
            _hashCode = HashCode.Combine(ProfileKind.Cicp, primaries, transfer);
        }
        else if (iccHash is { } icc)
        {
            _kind = ProfileKind.Icc;
            _iccHash = icc;
            _hashCode = icc.FirstInt32;
        }
        else
        {
            _kind = ProfileKind.Other;
            var hash = new HashCode();
            hash.Add(ProfileKind.Other);
            hash.Add(Name);
            hash.Add(IsSupported);
            hash.Add(ToSrgb);
            hash.Add(_curves.Length);
            foreach (var curve in _curves)
            {
                hash.Add(curve);
            }
            hash.Add(Tables);
            _hashCode = hash.ToHashCode();
        }
    }

    /// <summary>Gets the profile of images that have none.</summary>
    public static ColorProfile Srgb { get; } = new("sRGB", [ToneCurve.Srgb, ToneCurve.Srgb, ToneCurve.Srgb], null, cicp: (1, 13));

    /// <summary>Gets the profile of Display P3: the curve of sRGB, but stronger red and green. Many phones store their photos in it.</summary>
    public static ColorProfile DisplayP3 { get; } = CreateCicp(12, 13);

    /// <summary>Gets a name for a person: the one that the file has, or one made of its numbers.</summary>
    public string Name { get; }

    /// <summary>Gets whether the colors can be converted.</summary>
    public bool IsSupported => _curves.Length > 0 || Tables is not null;

    /// <summary>
    /// Gets whether the profile is sRGB. A file rounds the numbers that describe it, which does not count, so the pixels of such an image stay
    /// exactly as they are.
    /// </summary>
    public bool IsSrgb { get; }

    /// <summary>
    /// Gets the format that keeps the colors of an image with 8 bits. <see cref="BitmapFormat.Rgba8Srgb"/> also counts if it lacks a small part of the
    /// primaries, as for BT.601.
    /// </summary>
    /// <param name="isGray">Whether the image is gray, so that the primaries do not matter.</param>
    internal BitmapFormat GetFormatFor8Bits(bool isGray)
    {
        // Tables can give any color, and curves such as PQ give more than white.
        if (_curves.Length == 0 || Array.Exists(_curves, static curve => curve.Evaluate(1) >= 1.001))
        {
            return BitmapFormat.RgbaF16Linear;
        }
        return isGray || ToSrgb is not { } matrix || Fits(matrix, 0.07) ? BitmapFormat.Rgba8Srgb
            : Fits(ColorSpaceMatrix.DisplayP3ToSrgb.Invert() * matrix, 0.01) ? BitmapFormat.Rgba8DisplayP3
            : BitmapFormat.RgbaF16Linear;

        // All colors are between the primaries, so these are enough.
        static bool Fits(ColorSpaceMatrix matrix, double tolerance) => IsInside(matrix.Column0, tolerance) && IsInside(matrix.Column1, tolerance) && IsInside(matrix.Column2, tolerance);

        static bool IsInside(ColorVector color, double tolerance)
            => Math.Min(Math.Min(color.X, color.Y), color.Z) > -tolerance && Math.Max(Math.Max(color.X, color.Y), color.Z) < 1 + tolerance;
    }

    /// <summary>Gets whether the profile is <see cref="DisplayP3"/>, except for how a file rounds it.</summary>
    internal bool IsDisplayP3 { get; }

    /// <summary>Gets the tables that describe the colors, or <c>null</c> if curves and a matrix do.</summary>
    internal IccTables? Tables { get; }

    /// <summary>Gets for which images the profile is.</summary>
    internal ColorModel Model => Tables?.Model ?? (_curves.Length == 1 ? ColorModel.Gray : ColorModel.Rgb);

    /// <summary>Gets the matrix from the linear light of the profile to the one of sRGB, or <c>null</c> if it changes nothing.</summary>
    internal ColorSpaceMatrix? ToSrgb { get; }

    /// <summary>Reads an ICC profile, such as the one inside of an image.</summary>
    /// <param name="data">The profile.</param>
    /// <returns>The profile. If it is damaged, cannot be converted or has more than 8 MiB, <see cref="IsSupported"/> is <c>false</c>.</returns>
    public static ColorProfile FromIcc(ReadOnlySpan<byte> data) => IccReader.Read(data);

    /// <summary>Creates a profile from the numbers of ITU-T H.273, which video, PNG, AVIF and HEIF use.</summary>
    /// <param name="primaries">The number of the primaries, such as 1 for sRGB, 9 for Rec. 2020 or 12 for Display P3.</param>
    /// <param name="transfer">The number of the curve, such as 13 for sRGB, 8 for linear light, or 16 for PQ.</param>
    /// <returns>The profile. If it has another number, <see cref="IsSupported"/> is <c>false</c>.</returns>
    /// <remarks>
    /// Supported are the primaries 1, 5, 6, 7, 9, 11 and 12, and the curves 1, 4, 5, 6, 8, 13, 14, 15, 16 and 18. The curves of video (1, 6, 14
    /// and 15) are those of the reference display, a power of 2.4. White in PQ (16) has 203 candelas per square meter, and white in HLG (18) is at
    /// 75 % of the signal, as in CSS. Brighter colors have numbers above 1.
    /// </remarks>
    public static ColorProfile FromCicp(int primaries, int transfer) => (primaries, transfer) switch
    {
        (1, 13) => Srgb,
        (12, 13) => DisplayP3,
        _ => CreateCicp(primaries, transfer),
    };

    private static ColorProfile CreateCicp(int primaries, int transfer)
    {
        (string?, ColorSpaceMatrix) space = primaries switch
        {
            1 => ("sRGB", ColorSpaceMatrix.ToSrgb((0.3127, 0.3290), (0.64, 0.33), (0.30, 0.60), (0.15, 0.06))),
            5 => ("BT.470 BG", ColorSpaceMatrix.ToSrgb((0.3127, 0.3290), (0.64, 0.33), (0.29, 0.60), (0.15, 0.06))),
            6 or 7 => ("SMPTE 170M", ColorSpaceMatrix.ToSrgb((0.3127, 0.3290), (0.630, 0.340), (0.310, 0.595), (0.155, 0.070))),
            9 => ("Rec. 2020", ColorSpaceMatrix.Rec2020ToSrgb),
            11 => ("DCI-P3", ColorSpaceMatrix.ToSrgb((0.314, 0.351), (0.680, 0.320), (0.265, 0.690), (0.150, 0.060))),
            12 => ("Display P3", ColorSpaceMatrix.DisplayP3ToSrgb),
            _ => (null, default),
        };
        (string?, ToneCurve?) response = transfer switch
        {
            1 or 6 or 14 or 15 => (", BT.1886", ToneCurve.Bt1886),
            4 => (", gamma 2.2", ToneCurve.Gamma22),
            5 => (", gamma 2.8", ToneCurve.Gamma28),
            8 => (", linear", ToneCurve.Linear),
            13 => ("", ToneCurve.Srgb),
            16 => (", PQ", ToneCurve.PerceptualQuantizer),
            18 => (", HLG", ToneCurve.HybridLogGamma),
            _ => (null, null),
        };
        var (primariesName, matrix) = space;
        var (transferName, curve) = response;
        return primariesName is null || curve is null
            ? new(string.Create(CultureInfo.InvariantCulture, $"H.273 primaries {primaries}, transfer {transfer}"), [], null, cicp: (primaries, transfer))
            : new(primariesName + transferName, [curve, curve, curve], matrix, cicp: (primaries, transfer));
    }

    /// <summary>Returns whether another profile describes the same colors.</summary>
    /// <remarks>Two profiles from <see cref="FromCicp"/> are equal when they have the same codes. Two profiles from <see cref="FromIcc"/> up to 8 MiB are equal when they come from the same bytes; profiles longer than 8 MiB are all treated as the same unsupported profile.</remarks>
    public bool Equals(ColorProfile? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }
        if (other is null || _kind != other._kind || _hashCode != other._hashCode)
        {
            return false;
        }
        return _kind switch
        {
            ProfileKind.Cicp => _cicpPrimaries == other._cicpPrimaries && _cicpTransfer == other._cicpTransfer,
            ProfileKind.Icc => _iccHash == other._iccHash,
            _ => Name == other.Name && IsSupported == other.IsSupported && Nullable.Equals(ToSrgb, other.ToSrgb)
                 && _curves.AsSpan().SequenceEqual(other._curves) && ReferenceEquals(Tables, other.Tables),
        };
    }

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is ColorProfile other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _hashCode;

    /// <summary>Compares two color profiles for value equality.</summary>
    public static bool operator ==(ColorProfile? left, ColorProfile? right) => Equals(left, right);

    /// <summary>Compares two color profiles for inequality.</summary>
    public static bool operator !=(ColorProfile? left, ColorProfile? right) => !Equals(left, right);

    /// <inheritdoc cref="Name"/>
    public override string ToString() => Name;

    internal static ColorProfile CreateUnsupported(string name, IccHash? iccHash = null) => new(name, [], null, iccHash: iccHash);

    /// <summary>Creates a profile for red, green and blue.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="curves">Three curves for colors, or one for gray.</param>
    /// <param name="toSrgb">The matrix to linear sRGB. It is <c>null</c> for gray.</param>
    /// <param name="iccHash">The hash of the ICC profile bytes, when read from an ICC profile.</param>
    internal static ColorProfile Create(string name, ToneCurve[] curves, ColorSpaceMatrix? toSrgb, IccHash? iccHash = null)
        => toSrgb is { IsUsable: false } ? CreateUnsupported(name, iccHash) : new(name, curves, toSrgb, iccHash: iccHash);

    /// <summary>Creates a profile that has tables.</summary>
    internal static ColorProfile Create(string name, IccTables tables, IccHash? iccHash = null) => new(name, [], null, tables, iccHash: iccHash);

    /// <summary>Gets whether it only differs from sRGB by a curve, which is the same for red, green and blue.</summary>
    internal bool HasOnlyOneCurve => Tables is null && ToSrgb is null && _curves.Length == 3 && _curves[0] == _curves[1] && _curves[0] == _curves[2];

    /// <summary>Gets the curve of a channel, if the profile has no tables. All channels of a profile for gray have the same.</summary>
    internal ToneCurve GetCurve(int channel) => _curves[_curves.Length == 1 ? 0 : channel];

    /// <summary>Gets whether any channel uses the SMPTE ST 2084 (PQ) transfer curve.</summary>
    internal bool IsPq => Array.Exists(_curves, static c => c == ToneCurve.PerceptualQuantizer);

    /// <summary>Gets whether any channel uses the ITU-R BT.2100 HLG transfer curve.</summary>
    internal bool IsHlg => Array.Exists(_curves, static c => c == ToneCurve.HybridLogGamma);

    /// <summary>
    /// Gets the profile for an image. One for gray says nothing about colors, and one for inks nothing about other images, so they are not
    /// supported for them.
    /// </summary>
    internal ColorProfile ForImage(ColorModel image) => Model switch
    {
        ColorModel.Gray when image != ColorModel.Gray => CreateUnsupported($"{Name}, only for gray"),
        ColorModel.Cmyk when image != ColorModel.Cmyk => CreateUnsupported($"{Name}, only for four inks"),
        _ => this,
    };
}
