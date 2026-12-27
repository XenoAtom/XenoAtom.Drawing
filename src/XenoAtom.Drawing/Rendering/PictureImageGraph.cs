// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>What a frame knows of a <see cref="PictureImage"/> without drawing it.</summary>
/// <param name="IsCyclic">Whether it contains itself, also through others. It draws nothing then.</param>
/// <param name="HasTexture">Whether it shows an image whose pixels nobody may keep, however deep: see <see cref="ImageSource.CanBeKept"/>.</param>
/// <param name="FollowsFrame">Whether it is mixed in the <see cref="BlendSpace"/> of the frame, or shows a picture image that is, however deep.</param>
/// <param name="DependsOnHeadroom">Whether its pixels depend on the display headroom of the frame, however deep.</param>
internal readonly record struct PictureImageInfo(bool IsCyclic, bool HasTexture, bool FollowsFrame, bool DependsOnHeadroom);

/// <summary>Finds out which picture images contain themselves in a frame.</summary>
/// <remarks>
/// These are the strongly connected components of a graph, which do not depend on where the search begins. So one that only leads to a cycle is not in it, and
/// the picture is the same whichever image a frame meets first. The search does not use the stack: a program can have any number of images in each other.
/// </remarks>
/// <param name="slots">The table of the frame, for the slots between two images.</param>
internal sealed class PictureImageGraph(FrameSlots slots) : ILiveImageVisitor
{
    private readonly LiveImageFinder _finder = new();
    private UnsafeDictionary<long, int> _indices = new();
    private UnsafeList<Node> _nodes = new();
    private UnsafeList<int> _children = new();

    // From the first image to the current one, and all whose component is not complete yet.
    private UnsafeList<int> _path = new();
    private UnsafeList<int> _waiting = new();
    private int _order;
    private int _current;

    /// <summary>Forgets all images. The memory stays for the next frame.</summary>
    public void Clear()
    {
        _indices.Clear();
        _nodes.Clear();
        _children.Clear();
        _path.Clear();
        _waiting.Clear();
        _order = 0;
    }

    /// <summary>Gets what is known of an image. The first call also looks at all images in it.</summary>
    public PictureImageInfo Get(PictureImage image)
    {
        var index = GetIndex(image);
        if (_nodes[index].Order == 0)
        {
            try
            {
                _finder.Cancellation = slots.Cancellation;
                Search(index);
            }
            catch
            {
                Clear(); // Half of a search would give wrong answers later.
                throw;
            }
            finally
            {
                _finder.Cancellation = null;
            }
        }
        ref readonly var node = ref _nodes.UnsafeGetRefAt(index);
        return new(node.IsCyclic, node.HasTexture, node.FollowsFrame, node.DependsOnHeadroom);
    }

    // The algorithm of Tarjan. A component is complete when no image in it leads to an earlier one.
    private void Search(int first)
    {
        Begin(first);
        while (_path.Count > 0)
        {
            var index = _path[_path.Count - 1];
            ref var node = ref _nodes.UnsafeGetRefAt(index);
            if (node.NextChild < node.EndOfChildren)
            {
                var child = _children[node.NextChild++];
                ref readonly var inner = ref _nodes.UnsafeGetRefAt(child);
                if (inner.Order == 0)
                {
                    Begin(child); // The parent looks at it when it is done
                }
                else if (inner.IsWaiting)
                {
                    node.Lowest = Math.Min(node.Lowest, inner.Order);
                }
                else
                {
                    node.HasTexture |= inner.HasTexture;
                    node.FollowsFrame |= inner.FollowsFrame;
                    node.DependsOnHeadroom |= inner.DependsOnHeadroom;
                }
                continue;
            }

            _path.RemoveLast();
            if (node.Lowest == node.Order)
            {
                CompleteComponent(index);
            }
            if (_path.Count > 0)
            {
                ref var parent = ref _nodes.UnsafeGetRefAt(_path[_path.Count - 1]);
                parent.Lowest = Math.Min(parent.Lowest, node.Lowest);
                parent.HasTexture |= node.HasTexture;
                parent.FollowsFrame |= node.FollowsFrame;
                parent.DependsOnHeadroom |= node.DependsOnHeadroom;
            }
        }
    }

    private void Begin(int index)
    {
        _current = index;
        var first = _children.Count;
        _finder.Find(_nodes[index].Image.Picture.Content, this); // This adds nodes
        ref var node = ref _nodes.UnsafeGetRefAt(index);
        (node.NextChild, node.EndOfChildren) = (first, _children.Count);
        node.Order = node.Lowest = ++_order;
        node.IsWaiting = true;
        node.FollowsFrame = node.Image.BlendSpace is null;
        _waiting.Add(index);
        _path.Add(index);
    }

    private void CompleteComponent(int first)
    {
        var isCyclic = _nodes[first].IsCyclic || _waiting[_waiting.Count - 1] != first;
        int index;
        do
        {
            index = _waiting.RemoveLast();
            ref var node = ref _nodes.UnsafeGetRefAt(index);
            (node.IsWaiting, node.IsCyclic) = (false, isCyclic);
            node.HasTexture &= !isCyclic; // It draws nothing
            node.FollowsFrame &= !isCyclic;
            node.DependsOnHeadroom &= !isCyclic;
        } while (index != first);
    }

    private int GetIndex(PictureImage image)
    {
        ref var index = ref _indices.GetValueRefOrAddDefault(image.Id, out var exists);
        if (!exists)
        {
            index = _nodes.Count;
            _nodes.Add(new() { Image = image });
        }
        return index;
    }

    void ILiveImageVisitor.Visit(ImageSource image, bool needsAllPixels)
    {
        var shown = slots.GetDrawn(image, needsAllPixels);
        if (shown is PictureImage inner)
        {
            var child = GetIndex(inner);
            _nodes.UnsafeGetRefAt(_current).IsCyclic |= child == _current;
            _children.Add(child);
        }
        else if (shown is not null)
        {
            if (!shown.CanBeKept)
            {
                _nodes.UnsafeGetRefAt(_current).HasTexture = true;
            }
            if (shown.DependsOnHeadroom || shown.FallbackBitmap is { DependsOnHeadroom: true })
            {
                _nodes.UnsafeGetRefAt(_current).DependsOnHeadroom = true;
            }
        }
    }

    private struct Node
    {
        public PictureImage Image;

        /// <summary>The images in it, in the list of all children. The search moves the first number.</summary>
        public int NextChild;
        public int EndOfChildren;

        /// <summary>When the search came to it, from 1 on, and the first image that it leads to and whose component is not complete.</summary>
        public int Order;
        public int Lowest;

        public bool IsWaiting;
        public bool IsCyclic;
        public bool HasTexture;
        public bool FollowsFrame;
        public bool DependsOnHeadroom;
    }
}
