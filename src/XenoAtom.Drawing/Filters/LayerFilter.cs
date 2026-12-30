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
/// var blur = new BlurFilter(8) { BlendSpace = BlendSpace.EncodedSrgb };
/// var contrast = new ColorMatrixFilter(ColorMatrix.CreateContrast(1.5)) { Input = blur, BlendSpace = BlendSpace.EncodedSrgb };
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

    /// <summary>The most inputs of all steps of a graph.</summary>
    internal const int MaxInputs = 1024;

    private readonly LayerFilter? _input;
    private FilterGraph? _graph;

    // How many steps the graph has that ends here, and how many inputs all of them.
    private int _stepCount = 1;
    private int _inputCount = 1;

    private protected LayerFilter()
    {
    }

    /// <summary>Gets what the layer has drawn. As the <see cref="LayerOptions.Filter"/> of a layer, it changes nothing.</summary>
    public static LayerFilter Source { get; } = new SourceFilter();

    /// <summary>
    /// Gets where the step has a result, in the space of the layer: beside this rectangle, nothing is left. The default is <see langword="null"/>: everywhere.
    /// </summary>
    /// <remarks>
    /// <para>
    /// These are whole pixels: all that the rectangle touches. An empty one leaves nothing. A step whose neighbors matter also sees this edge of its input, as
    /// <see cref="BlurFilter.Edges"/>. A <see cref="FilterChange"/> can move a region, but not add one.
    /// </para>
    /// <para>
    /// If the layer is turned, all steps are drawn straight, and turned at the end. What lies below a layer is not straight in it. So in a
    /// <see cref="LayerOptions.BackdropFilter"/>, and in the filter of a layer that also has one, a turned region is the smallest straight rectangle around it.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/> on a <see cref="CropFilter"/>.</exception>
    public RectF64? Region
    {
        get;
        init
        {
            if (value is null && this is CropFilter)
            {
                throw new ArgumentNullException(nameof(Region), "A CropFilter requires a region.");
            }
            field = value;
        }
    }

    /// <summary>
    /// Gets the numbers that the step mixes and calculates with. The default is <see langword="null"/>: the ones that the frame mixes. A value that does not
    /// exist counts as <see cref="BlendSpace.Linear"/>.
    /// </summary>
    /// <remarks>
    /// The functions of CSS need <see cref="BlendSpace.EncodedSrgb"/>, and the filters of SVG <see cref="BlendSpace.Linear"/>, if
    /// <c>color-interpolation-filters</c> says nothing else. A graph can have both. The colors are only converted between two steps with different numbers.
    /// Colors outside of sRGB keep their numbers below 0 and above 1 then. A <see cref="CropFilter"/>, an <see cref="OffsetFilter"/>, a <see cref="TileFilter"/>
    /// and a <see cref="FloodFilter"/> give the same colors with both. For a <see cref="DisplacementFilter"/>, it is the space of the map only.
    /// </remarks>
    public BlendSpace? BlendSpace { get; init; }

    /// <summary>What it does.</summary>
    internal abstract FilterNodeKind Kind { get; }

    /// <summary>What it reads beside the area of its input.</summary>
    internal virtual ImageTile EdgesOfInput => ImageTile.None;

    /// <summary>How a blur step balances speed against exactness, or null to inherit from <see cref="RenderOptions.BlurQuality"/>.</summary>
    internal virtual BlurQuality? BlurQuality => null;

    /// <summary>How many pictures it reads.</summary>
    internal virtual int InputCount => 1;

    /// <summary>How many numbers it has that can change, without the ones of its <see cref="Region"/>.</summary>
    internal abstract int NumberCount { get; }

    /// <summary>Whether all numbers that cannot change are finite.</summary>
    internal virtual bool IsFinite => true;

    /// <summary>What it reads, or the upper one of two pictures.</summary>
    internal LayerFilter InputOrSource
    {
        get => _input ?? Source;
        init
        {
            ArgumentNullException.ThrowIfNull(value, "Input");
            _input = value;
            CountSteps("Input");
        }
    }

    /// <summary>What the renderers need of the graph that ends here. It is made once.</summary>
    internal FilterGraph Graph => _graph ?? CreateGraph();

    /// <summary>Gets a picture that it reads: the lowest one first.</summary>
    /// <param name="index">The index, below <see cref="InputCount"/>.</param>
    internal virtual LayerFilter GetInput(int index) => InputOrSource;

    /// <summary>Gives the numbers that can change, for a layer without a <see cref="FilterChange"/>.</summary>
    /// <param name="numbers">Gets them. It has <see cref="NumberCount"/> items.</param>
    internal abstract void CopyNumbers(Span<double> numbers);

    /// <summary>Finds the steps of the graph that ends here, each one after what it reads.</summary>
    /// <param name="steps">Gets them. The first one is always <see cref="Source"/>.</param>
    /// <param name="inputCount">Gets how many inputs all of them have.</param>
    /// <returns>Whether the graph is inside of the limits. If not, some are missing.</returns>
    internal bool TryGetSteps(List<LayerFilter> steps, out int inputCount)
    {
        steps.Add(Source);
        var count = 0;
        var isInLimits = TryAdd(this, new(ReferenceEqualityComparer.Instance) { Source });
        inputCount = count;
        return isInLimits;

        // Each input is inside of the limits already, so this is never deeper than they are
        bool TryAdd(LayerFilter step, HashSet<LayerFilter> known)
        {
            if (!known.Add(step))
            {
                return true;
            }
            count += step.InputCount;
            if (known.Count - 1 > MaxSteps || count > MaxInputs)
            {
                return false;
            }
            for (var i = 0; i < step.InputCount; i++)
            {
                if (!TryAdd(step.GetInput(i), known))
                {
                    return false;
                }
            }
            steps.Add(step);
            return true;
        }
    }

    /// <summary>Counts the steps up to this one, once all of its inputs are known.</summary>
    /// <param name="parameter">The name of the input that is new, for an exception.</param>
    private protected void CountSteps(string parameter)
    {
        if (InputCount == 1)
        {
            var input = GetInput(0);
            (_stepCount, _inputCount) = input.Kind == FilterNodeKind.Source ? (1, 1) : (input._stepCount + 1, input._inputCount + 1);
        }
        else
        {
            // Two inputs can have the same steps before them
            var steps = new List<LayerFilter>();
            _stepCount = TryGetSteps(steps, out _inputCount) ? steps.Count - 1 : int.MaxValue;
        }
        if (_stepCount > MaxSteps || _inputCount > MaxInputs)
        {
            throw new ArgumentException($"A graph can have at most {MaxSteps} steps, and these at most {MaxInputs} inputs.", parameter);
        }
    }

    /// <summary>Checks a number of inputs, before they are copied.</summary>
    private protected static void CheckInputCount(int count, string parameter)
    {
        if (count > MaxInputs)
        {
            throw new ArgumentException($"The steps of a graph can have at most {MaxInputs} inputs.", parameter);
        }
    }

    // Two threads can do so at once. Then all layers get the same one.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private FilterGraph CreateGraph() => Interlocked.CompareExchange(ref _graph, new FilterGraph(this), null) ?? _graph;

    private sealed class SourceFilter : LayerFilter
    {
        internal override FilterNodeKind Kind => FilterNodeKind.Source;

        internal override int InputCount => 0;

        internal override int NumberCount => 0;

        internal override void CopyNumbers(Span<double> numbers)
        {
        }
    }
}
