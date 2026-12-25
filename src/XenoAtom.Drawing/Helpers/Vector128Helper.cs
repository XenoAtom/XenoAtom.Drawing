// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Operations that <see cref="Vector128"/> does not have, as one instruction each on ARM64 and x64.</summary>
internal static class Vector128Helper
{
    /// <summary>Takes elements from the lower halves in turn: a0, b0, a1, b1...</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<uint> ZipLower(Vector128<uint> a, Vector128<uint> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipLow(a, b)
            : Sse2.IsSupported ? Sse2.UnpackLow(a, b)
            : Vector128.Create(a[0], b[0], a[1], b[1]);

    /// <summary>Takes elements from the upper halves in turn.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<uint> ZipUpper(Vector128<uint> a, Vector128<uint> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipHigh(a, b)
            : Sse2.IsSupported ? Sse2.UnpackHigh(a, b)
            : Vector128.Create(a[2], b[2], a[3], b[3]);
}
