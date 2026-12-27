// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>
/// Mixes two pictures with a <see cref="BlendMode"/>, as <c>feBlend</c> of SVG, and as <c>feComposite</c> with all its operators but <c>arithmetic</c>.
/// </summary>
/// <remarks>
/// The first modes say which parts of both pictures remain, and only these keep colors outside of the range from 0 to 1. The others, from
/// <see cref="BlendMode.Plus"/> on, calculate new colors, which are cut to it. <c>in</c>, <c>in2</c> and <c>operator="in"</c> of SVG are
/// <see cref="Input"/>, <see cref="Below"/> and <see cref="BlendMode.SourceIn"/>.
/// </remarks>
/// <example>
/// A color where something was drawn:
/// <code>
/// var gold = new BlendFilter(BlendMode.SourceIn, below: LayerFilter.Source) { Input = new FloodFilter(Colors.Gold) };
/// </code>
/// </example>
[DebuggerDisplay("Blend {Mode}")]
public sealed class BlendFilter : LayerFilter
{
    /// <summary>Creates a step that mixes two pictures.</summary>
    /// <param name="mode">How they are mixed. A value that does not exist counts as <see cref="BlendMode.SourceOver"/>.</param>
    /// <param name="below">The lower picture, which is the destination of the mode: <c>in2</c> of SVG.</param>
    /// <exception cref="ArgumentNullException"><paramref name="below"/> is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public BlendFilter(BlendMode mode, LayerFilter below)
    {
        ArgumentNullException.ThrowIfNull(below);
        (Mode, Below) = (mode, below);
        CountSteps(nameof(below));
    }

    /// <summary>Gets how the pictures are mixed.</summary>
    public BlendMode Mode { get; }

    /// <summary>Gets the lower picture, which is the destination of the mode: <c>in2</c> of SVG.</summary>
    public LayerFilter Below { get; }

    /// <summary>Gets the upper picture, which is the source of the mode: <c>in</c> of SVG. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.Blend;

    internal override int InputCount => 2;

    internal override int NumberCount => 0;

    internal override LayerFilter GetInput(int index) => index == 0 ? Below : InputOrSource;

    internal override void CopyNumbers(Span<double> numbers)
    {
    }
}
