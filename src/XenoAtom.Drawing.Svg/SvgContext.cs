// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Svg;

/// <summary>What all parts share while a file is read: the options, what is left of the limits, and what was left out.</summary>
internal sealed class SvgContext(SvgOptions options)
{
    /// <summary>What an element costs. A step takes about 10 ns.</summary>
    public const int StepsOfElement = 256;

    /// <summary>How deep elements can be in each other, with those that a <c>use</c>, a mask, a pattern or another link brings.</summary>
    private const int MaxDepth = 512;

    private const int MaxOmissionCount = 100;
    private const int MaxFeatureLength = 100;

    private readonly List<SvgOmission> _omissions = [];
    private readonly Dictionary<string, int> _features = []; // With the index of the omission
    private long _steps = (long)options.MaxElements * StepsOfElement;
    private long _imageBytes = options.MaxImageBytes;
    private int _depth;

    public SvgOptions Options => options;

    /// <summary>Gets or sets what <c>currentColor</c> is at the root of the file that is read now. A file in the other one does not have the color of the options.</summary>
    public Color CurrentColor { get; set; } = options.CurrentColor;

    /// <summary>Gets or sets where the image stands whose file is read now, or <c>null</c> for the file itself. The lines in an image mean nothing to anybody.</summary>
    public int? LineOfImage { get; set; }

    /// <summary>Gets whether the file has done all the work that it may do, and cannot go on.</summary>
    public bool IsExhausted => _steps < 0;

    /// <summary>Gets how many bytes the images that are still to come can have.</summary>
    public long ImageBytes => _imageBytes;

    /// <summary>Gets how much was spent, to find what a part costs.</summary>
    public long SpentSteps => -_steps;

    public SvgOmission[] GetOmissions() => [.. _omissions];

    /// <summary>Says that something of the file is not in the picture.</summary>
    public void Omit(string feature, int line)
    {
        if (feature.Length > MaxFeatureLength)
        {
            feature = feature[..MaxFeatureLength] + "…";
        }
        line = LineOfImage ?? line;
        if (_features.TryGetValue(feature, out var index))
        {
            _omissions[index] = new(feature, Math.Min(line, _omissions[index].Line)); // A `use` can show the end of a file first
        }
        else if (_omissions.Count < MaxOmissionCount)
        {
            _features.Add(feature, _omissions.Count);
            _omissions.Add(new(feature, line));
        }
    }

    /// <summary>Counts work, whose time or memory follows from the file.</summary>
    /// <exception cref="InvalidDataException">It is more than the options allow.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Spend(long steps)
    {
        _steps -= steps;
        if (_steps < 0)
        {
            ThrowTooMuch();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ThrowTooMuch()
        => throw new InvalidDataException($"The SVG file needs more than {nameof(SvgOptions)}.{nameof(SvgOptions.MaxElements)} allows, {options.MaxElements}. Each element counts as often as it is drawn.");

    public void SpendImageBytes(long bytes) => _imageBytes = Math.Max(0, _imageBytes - bytes);

    /// <summary>Starts an element in another one, or something that is as deep on the stack.</summary>
    /// <returns>What ends it.</returns>
    /// <exception cref="InvalidDataException">There are too many in each other.</exception>
    public Level Enter()
    {
        // Also the stack of the thread, which can be small
        if (_depth == MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            throw new InvalidDataException("The SVG file has too many elements in each other.");
        }
        _depth++;
        return new(this);
    }

    public readonly struct Level(SvgContext context) : IDisposable
    {
        public void Dispose() => context._depth--;
    }
}
