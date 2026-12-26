// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>The last step of a graph that changes the pixels of a finished layer, as <c>filter</c> of CSS and the filters of SVG do.</summary>
/// <remarks>
/// <para>
/// Each step reads the result of others: its inputs. A chain begins at <see cref="Source"/>, which is what the layer has drawn. A step never changes, all
/// threads can use it, and many graphs can have it. Two steps are only equal if they are the same object. Only this library has classes for steps, because
/// each renderer has to know them.
/// </para>
/// <para>
/// Numbers that move, such as the blur of an animation, need no new graph: <see cref="FilterChange"/> gives a layer other ones.
/// </para>
/// <para>
/// A step cuts the colors that it calculates to the range from 0 to 1, as CSS and SVG ask for it. The colors that it only moves or mixes, such as the ones of
/// a photo in Display P3 below a <see cref="DropShadowFilter"/>, stay as they are. If a number of a step is infinite or <c>NaN</c>, nothing of the layer is
/// drawn.
/// </para>
/// </remarks>
/// <example>
/// <c>filter: blur(4px) contrast(1.5)</c> of CSS:
/// <code>
/// var blur = new BlurFilter(8) { Space = BlendSpace.EncodedSrgb };
/// var contrast = new ColorMatrixFilter(ColorMatrix.CreateContrast(1.5)) { Input = blur, Space = BlendSpace.EncodedSrgb };
/// using (recorder.Layer(new LayerOptions { Filter = contrast }))
/// {
///     recorder.FillRect(new RectF64(10, 10, 90, 50), Colors.Orange);
/// }
/// </code>
/// </example>
public abstract class LayerFilter
{
    /// <summary>The most steps of a graph, without <see cref="Source"/>.</summary>
    internal const int MaxSteps = 256;

    private readonly LayerFilter? _input;
    private FilterGraph? _graph;

    // How many steps the graph has that ends here.
    private readonly int _stepCount = 1;

    private protected LayerFilter()
    {
    }

    /// <summary>Gets what the layer has drawn. As the <see cref="LayerOptions.Filter"/> of a layer, it changes nothing.</summary>
    public static LayerFilter Source { get; } = new SourceFilter();

    /// <summary>
    /// Gets the numbers that the step mixes and calculates with. The default is <see langword="null"/>: the ones that the frame mixes. A value that does not
    /// exist counts as <see cref="BlendSpace.Linear"/>.
    /// </summary>
    /// <remarks>
    /// The functions of CSS need <see cref="BlendSpace.EncodedSrgb"/>, and the filters of SVG <see cref="BlendSpace.Linear"/>, if
    /// <c>color-interpolation-filters</c> says nothing else. A graph can have both. The colors are only converted between two steps with different numbers.
    /// Colors outside of sRGB keep their numbers below 0 and above 1 then.
    /// </remarks>
    public BlendSpace? Space { get; init; }

    /// <summary>What it does.</summary>
    internal abstract FilterNodeKind Kind { get; }

    /// <summary>What it reads beside the area of its input.</summary>
    internal virtual ImageTile EdgesOfInput => ImageTile.None;

    /// <summary>How many numbers it has that can change.</summary>
    internal abstract int NumberCount { get; }

    /// <summary>What it reads.</summary>
    internal LayerFilter InputOrSource
    {
        get => _input ?? Source;
        init
        {
            ArgumentNullException.ThrowIfNull(value, "Input");
            _stepCount = value.StepCount + 1;
            if (_stepCount > MaxSteps)
            {
                throw new ArgumentException($"A graph can have at most {MaxSteps} steps.", "Input");
            }
            _input = value;
        }
    }

    /// <summary>What the renderers need of the graph that ends here. It is made once.</summary>
    internal FilterGraph Graph => _graph ?? CreateGraph();

    private int StepCount => Kind == FilterNodeKind.Source ? 0 : _stepCount;

    /// <summary>Gives the numbers that can change, for a layer without a <see cref="FilterChange"/>.</summary>
    /// <param name="numbers">Gets them. It has <see cref="NumberCount"/> items.</param>
    internal abstract void CopyNumbers(Span<double> numbers);

    // Two threads can do so at once. Then all layers get the same one.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private FilterGraph CreateGraph() => Interlocked.CompareExchange(ref _graph, new FilterGraph(this), null) ?? _graph;

    private sealed class SourceFilter : LayerFilter
    {
        internal override FilterNodeKind Kind => FilterNodeKind.Source;

        internal override int NumberCount => 0;

        internal override void CopyNumbers(Span<double> numbers)
        {
        }
    }
}
