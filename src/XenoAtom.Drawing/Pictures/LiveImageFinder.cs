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
    private UnsafeHashSet<PictureKey> _pictures = new();
    private UnsafeList<Picture> _nextPictures = new();
    private UnsafeList<int> _nextLayers = new();

    /// <summary>Gets the image that a command draws, also in a pattern, or null if it draws none whose pixels can change.</summary>
    public static ImageSource? GetImage(in PictureContent content, in PictureCommand command)
        => command.HasSource && FrameSlots.GetImage(content, command) is { IsLive: true } image ? image : null;

    /// <summary>Gives all images to a visitor. The same one can come several times.</summary>
    public void Find(in PictureContent content, ILiveImageVisitor visitor)
    {
        if (!content.HasLiveImages)
        {
            return;
        }
        try
        {
            Visit(content, visitor);
            while (_nextPictures.Count > 0)
            {
                Visit(_nextPictures.RemoveLast().Content, visitor);
            }
        }
        finally
        {
            _pictures.Clear();
            _nextPictures.Clear();
            _nextLayers.Clear();
        }
    }

    // A recorder can have any number of layers in each other, so the layers and the pictures wait in lists, and not on the stack.
    private void Visit(in PictureContent content, ILiveImageVisitor visitor)
    {
        Visit(content, content.Commands, visitor);
        while (_nextLayers.Count > 0)
        {
            Visit(content, content.GetContent(content.Layers!.Layers[_nextLayers.RemoveLast()]).Commands, visitor);
        }
    }

    private void Visit(in PictureContent content, ReadOnlySpan<PictureCommand> commands, ILiveImageVisitor visitor)
    {
        foreach (ref readonly var command in commands)
        {
            if (command.Kind == PictureCommandKind.Picture)
            {
                // A picture can draw another one very often, so each is visited once.
                var picture = (Picture)content.Objects[command.Shape];
                if (picture.HasLiveImages && _pictures.Add(new(picture)))
                {
                    _nextPictures.Add(picture);
                }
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
