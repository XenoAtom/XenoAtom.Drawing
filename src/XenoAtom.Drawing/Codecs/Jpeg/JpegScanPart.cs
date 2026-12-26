// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>One component of a scan.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly struct JpegScanPart
{
    public required int ComponentIndex { get; init; }

    public required int Horizontal { get; init; }

    public required int Vertical { get; init; }

    public required short[] Factors { get; init; }

    // The scan was checked: it has the tables that it needs.
    public required JpegHuffmanTable? DcTable { get; init; }

    public required JpegHuffmanTable? AcTable { get; init; }

    /// <summary>Gets the components of the scan that starts now.</summary>
    public static JpegScanPart[] Create(JpegReader reader) => Array.ConvertAll(reader.Scan, scan => new JpegScanPart
    {
        ComponentIndex = Array.IndexOf(reader.Components, scan.Component),
        Horizontal = scan.Component.Horizontal,
        Vertical = scan.Component.Vertical,
        Factors = scan.Component.Quantization!,
        DcTable = reader.DcTables[scan.DcTable],
        AcTable = reader.AcTables[scan.AcTable],
    });
}
