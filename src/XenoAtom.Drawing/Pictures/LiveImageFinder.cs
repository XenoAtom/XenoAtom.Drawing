// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Finds the images of a picture whose pixels can change, also those in its layers and in the pictures that it draws.</summary>
/// <remarks>One thread at a time can use it. It keeps its lists for the next time.</remarks>
internal sealed class LiveImageFinder
{
    public FrameCancellation? Cancellation { get; set; }

    private UnsafeHashSet<PictureKey> _pictures = new();
    private UnsafeList<Picture> _nextPictures = new();
    private UnsafeList<int> _nextLayers = new();

    /// <summary>Gets the image that a command draws, also in a pattern, or null if it draws none whose pixels can change.</summary>
    public static ImageSource? GetImage(in PictureContent content, in PictureCommand command)
        => command.HasSource && FrameSlots.GetImage(content, command) is { IsLive: true } image ? image : null;

    /// <summary>Gives all images to a visitor. The same one can come several times.</summary>
    public void Find(in PictureContent content, ILiveImageVisitor visitor)
    {
        var visitsLeft = int.MaxValue; // Each picture is visited once, and all of them have fewer commands
        TryFind(content, visitor, ref visitsLeft);
    }

    /// <summary>Does the same, unless this takes too long.</summary>
    /// <param name="content">What to search.</param>
    /// <param name="visitor">What gets the images.</param>
    /// <param name="visitsLeft">How many commands it can still look at.</param>
    /// <returns><c>false</c> if the visitor did not get all of them.</returns>
    public bool TryFind(in PictureContent content, ILiveImageVisitor visitor, ref int visitsLeft)
    {
        if (!content.HasLiveImages)
        {
            return true;
        }
        Cancellation?.Check();
        try
        {
            var isComplete = TryVisit(content, visitor, ref visitsLeft);
            while (isComplete && _nextPictures.Count > 0)
            {
                isComplete = TryVisit(_nextPictures.RemoveLast().Content, visitor, ref visitsLeft);
            }
            return isComplete;
        }
        finally
        {
            _pictures.Clear();
            _nextPictures.Clear();
            _nextLayers.Clear();
        }
    }

    // A recorder can have any number of layers in each other, so the layers and the pictures wait in lists, and not on the stack.
    private bool TryVisit(in PictureContent content, ILiveImageVisitor visitor, ref int visitsLeft)
    {
        var isComplete = TryVisit(content, content.Commands, visitor, ref visitsLeft);
        while (isComplete && _nextLayers.Count > 0)
        {
            isComplete = TryVisit(content, content.GetContent(content.GetLayer(_nextLayers.RemoveLast())).Commands, visitor, ref visitsLeft);
        }
        return isComplete;
    }

    private bool TryVisit(in PictureContent content, ReadOnlySpan<PictureCommand> commands, ILiveImageVisitor visitor, ref int visitsLeft)
    {
        if (commands.Length > visitsLeft)
        {
            return false;
        }
        var first = visitsLeft;
        visitsLeft -= commands.Length;
        for (var i = 0; i < commands.Length; i++)
        {
            if (((first - i) & (FrameCancellation.Interval - 1)) == 0)
            {
                Cancellation?.Check();
            }
            ref readonly var command = ref commands[i];
            if (content.GetGraphWithPictures(command) is { } graph)
            {
                foreach (var picture in graph.Pictures)
                {
                    Add(picture);
                }
            }
            if (command.Kind == PictureCommandKind.Picture)
            {
                Add(content.GetPicture(command));
            }
            else if (command.Kind == PictureCommandKind.Layer)
            {
                _nextLayers.Add(command.Shape);
            }
            else if (command.Kind == PictureCommandKind.Plane)
            {
                _nextLayers.Add(content.GetPlane(command).LayerIndex);
            }
            else if (command.Kind == PictureCommandKind.Space)
            {
                _nextLayers.Add(content.GetSpace(command).LayerIndex);
            }
            else if (GetImage(content, command) is { } image)
            {
                visitor.Visit(image, needsAllPixels: command.Kind != PictureCommandKind.Image);
            }
        }
        return true;
    }

    // A picture can draw another one very often, so each is visited once.
    private void Add(Picture picture)
    {
        if (picture.HasLiveImages && _pictures.Add(new(picture)))
        {
            _nextPictures.Add(picture);
        }
    }

    private readonly struct PictureKey(Picture picture) : IEquatable<PictureKey>
    {
        private readonly Picture _picture = picture;

        public bool Equals(PictureKey other) => ReferenceEquals(_picture, other._picture);

        public override bool Equals(object? obj) => obj is PictureKey other && Equals(other);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(_picture);
    }
}

/// <summary>Gets the images that a <see cref="LiveImageFinder"/> finds.</summary>
internal interface ILiveImageVisitor
{
    /// <summary>Does something with an image whose pixels can change.</summary>
    /// <param name="image">The image.</param>
    /// <param name="needsAllPixels">Whether a slot draws nothing here as long as it only shows a part of its content, as in a pattern.</param>
    void Visit(ImageSource image, bool needsAllPixels);
}
