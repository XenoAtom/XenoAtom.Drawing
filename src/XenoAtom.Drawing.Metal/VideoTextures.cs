// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Metal.Graphics;

namespace XenoAtom.Drawing.Metal;

/// <summary>The planes of a video frame in textures, such as those of a decoder on the GPU. They belong to the application.</summary>
/// <remarks>
/// <para>
/// A view shows one layer of a texture with <see cref="TextureUsage.Sampled"/>, and its first level has at least the size of the plane. Only this level is read.
/// A plane with 8 bits has the format <see cref="PixelFormat.R8_UNorm"/>, and pairs have <see cref="PixelFormat.R8_G8_UNorm"/>. With more bits, these are
/// <see cref="PixelFormat.R16_UNorm"/> and <see cref="PixelFormat.R16_G16_UNorm"/>.
/// </para>
/// </remarks>
internal readonly record struct VideoTextures
{
    /// <summary>Creates a frame with a plane for the brightness, and one with pairs of color differences, such as NV12 and P010.</summary>
    /// <param name="y">The brightness.</param>
    /// <param name="uv">The two color differences, Cb in red and Cr in green.</param>
    /// <exception cref="ArgumentNullException"><paramref name="y"/> or <paramref name="uv"/> is null.</exception>
    public VideoTextures(TextureView y, TextureView uv)
    {
        ArgumentNullException.ThrowIfNull(y);
        ArgumentNullException.ThrowIfNull(uv);
        Y = y;
        U = uv;
    }

    /// <summary>Creates a frame with three planes, such as I420 and I010.</summary>
    /// <param name="y">The brightness.</param>
    /// <param name="u">The first color difference, Cb.</param>
    /// <param name="v">The second color difference, Cr.</param>
    /// <exception cref="ArgumentNullException"><paramref name="y"/>, <paramref name="u"/> or <paramref name="v"/> is null.</exception>
    public VideoTextures(TextureView y, TextureView u, TextureView v)
    {
        ArgumentNullException.ThrowIfNull(y);
        ArgumentNullException.ThrowIfNull(u);
        ArgumentNullException.ThrowIfNull(v);
        Y = y;
        U = u;
        V = v;
    }

    /// <summary>Gets the brightness.</summary>
    public TextureView? Y { get; }

    /// <summary>Gets the first color difference, or the pairs of both.</summary>
    public TextureView? U { get; }

    /// <summary>Gets the second color difference, or null if <see cref="U"/> has the pairs of both.</summary>
    public TextureView? V { get; }

    /// <summary>Gets whether <see cref="U"/> has the pairs of both color differences.</summary>
    public bool HasPairs => U is not null && V is null;

    /// <summary>Gets the alpha, or null if all pixels are opaque. It is like <see cref="VideoPlanes.Alpha"/>.</summary>
    public TextureView? Alpha { get; init; }

    /// <summary>Gets what keeps the textures and their pixel buffer, or null for views of a test.</summary>
    internal VideoPlaneHolder? Holder { get; init; }

    /// <summary>Gets whether one of the views or its texture is disposed.</summary>
    internal bool IsDisposed => IsGone(Y) || IsGone(U) || IsGone(V) || IsGone(Alpha);

    private static bool IsGone(TextureView? view) => view is { IsDisposed: true } or { Target.IsDisposed: true };
}
