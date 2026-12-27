// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>One version of an image in <see cref="ImageVersions{T}"/>.</summary>
/// <typeparam name="T">What a renderer keeps of it.</typeparam>
internal sealed class ImageVersion<T>
{
    internal ImageVersion(long image, double number, T value)
    {
        (Image, Number, Value) = (image, number, value);
        Node = new(this);
    }

    /// <summary>Gets the <see cref="ImageSource.Id"/> of the image.</summary>
    public long Image { get; }

    /// <summary>Gets the number for which it has the colors.</summary>
    public double Number { get; internal set; }

    /// <summary>Gets what a renderer keeps of it.</summary>
    public T Value { get; }

    // Its place among the versions of the image
    internal LinkedListNode<ImageVersion<T>> Node { get; }
}

/// <summary>
/// The versions of the images whose colors depend on the headroom of the screen, such as a photo with a gain map. There is one for each number with which a frame
/// draws an image.
/// </summary>
/// <remarks>
/// A page can draw one photo with thousands of numbers, so nothing here takes longer for an image with many versions. A version can get another number, so nothing is
/// allocated while the headroom of a screen moves.
/// </remarks>
/// <typeparam name="T">What a renderer keeps of a version.</typeparam>
internal sealed class ImageVersions<T>
{
    private UnsafeDictionary<(long Image, double Number), ImageVersion<T>> _versions = new();
    private UnsafeDictionary<long, LinkedList<ImageVersion<T>>> _images = new(); // The last one of an image is the one that was used last

    /// <summary>Gets the number of all versions.</summary>
    public int Count => _versions.Count;

    /// <summary>Gets the version of an image for a number, or null.</summary>
    /// <param name="image">The <see cref="ImageSource.Id"/> of the image.</param>
    /// <param name="number">The number.</param>
    public ImageVersion<T>? Find(long image, double number) => _versions.TryGetValue((image, number), out var version) ? version : null;

    /// <summary>Gets the version of an image that nobody has used for the longest time, or null.</summary>
    /// <param name="image">The <see cref="ImageSource.Id"/> of the image.</param>
    public ImageVersion<T>? FindOldest(long image) => _images.TryGetValue(image, out var versions) ? versions.First!.Value : null;

    /// <summary>Adds a version, which is used now.</summary>
    /// <param name="image">The <see cref="ImageSource.Id"/> of the image.</param>
    /// <param name="number">A number for which the image has no version.</param>
    /// <param name="value">What to keep.</param>
    public ImageVersion<T> Add(long image, double number, T value)
    {
        var version = new ImageVersion<T>(image, number, value);
        _versions.Add((image, number), version);
        ref var versions = ref _images.GetValueRefOrAddDefault(image, out _);
        (versions ??= new()).AddLast(version.Node);
        return version;
    }

    /// <summary>Says that a version is used now.</summary>
    /// <param name="version">The version.</param>
    /// <param name="number">Its number from now on. If it had another one, the image must have no version for this one.</param>
    public void Use(ImageVersion<T> version, double number)
    {
        var versions = version.Node.List!;
        if (versions.Last != version.Node)
        {
            versions.Remove(version.Node);
            versions.AddLast(version.Node);
        }
        if (!version.Number.Equals(number))
        {
            _versions.Remove((version.Image, version.Number));
            _versions.Add((version.Image, number), version);
            version.Number = number;
        }
    }

    /// <summary>Removes a version.</summary>
    /// <param name="version">The version.</param>
    public void Remove(ImageVersion<T> version)
    {
        _versions.Remove((version.Image, version.Number));
        var versions = version.Node.List!;
        versions.Remove(version.Node);
        if (versions.Count == 0)
        {
            _images.Remove(version.Image);
        }
    }

    /// <summary>Removes all versions.</summary>
    public void Clear()
    {
        _versions.Clear();
        _images.Clear();
    }

    /// <summary>Gets all versions, in any order. Nobody may add or remove one meanwhile.</summary>
    public UnsafeDictionary<(long Image, double Number), ImageVersion<T>>.ValueCollection.Enumerator GetEnumerator() => _versions.Values.GetEnumerator();
}
