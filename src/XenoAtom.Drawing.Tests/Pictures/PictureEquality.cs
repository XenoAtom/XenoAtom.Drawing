// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Tests;

/// <summary>Compares all that two pictures hold. Copies of the same points or glyphs are equal, but every other object must be the same one.</summary>
internal static class PictureEquality
{
    /// <summary>Checks that nothing can tell two pictures from each other: no reader, no renderer and no comparison.</summary>
    public static void AssertSame(Picture expected, Picture actual, string name)
    {
        AssertSameItems(expected, actual, name);
        Assert.AreEqual(expected.Bounds, actual.Bounds, name);
        Assert.AreEqual(expected.OuterBounds, actual.OuterBounds, name);
        Assert.AreEqual(expected.ClipReach, actual.ClipReach, name);
        Assert.AreEqual(expected.Effects, actual.Effects, name);
        Assert.AreEqual(expected.Depth, actual.Depth, name);
        Assert.IsTrue(expected.Marks.SequenceEqual(actual.Marks), $"{name}, marks: {string.Join(' ', expected.Marks.ToArray())} and {string.Join(' ', actual.Marks.ToArray())}");
        PictureContent first = expected.Content, second = actual.Content;
        AssertSameIndices(first.Commands, first.Clips, second.Commands, second.Clips, name);
        Assert.AreEqual((first.HasImages, first.HasLiveImages), (second.HasImages, second.HasLiveImages), name);

        // Layers are in the order in which they end, so their indices are the same too.
        PictureLayers? layers = first.Layers, others = second.Layers;
        Assert.AreEqual(layers?.Layers.Count ?? 0, others?.Layers.Count ?? 0, name);
        if (layers is null || others is null)
        {
            return;
        }
        AssertSameIndices(layers.Commands.AsSpan(), layers.Clips.AsSpan(), others.Commands.AsSpan(), others.Clips.AsSpan(), name);
        for (var i = 0; i < layers.Layers.Count; i++)
        {
            PictureLayer layer = layers.Layers[i], other = others.Layers[i];
            Assert.AreEqual((layer.Bounds, layer.ClipReach), (other.Bounds, other.ClipReach), $"{name}, layer {i}");
            Assert.AreEqual((layer.FirstCommand, layer.CommandCount, layer.FirstClip, layer.ClipCount), (other.FirstCommand, other.CommandCount, other.FirstClip, other.ClipCount), $"{name}, layer {i}");
            Assert.AreEqual(WithoutIndex(layer.Style), WithoutIndex(other.Style), $"{name}, layer {i}");
        }
        PicturePlanes planes = layers.Planes ?? new(), otherPlanes = others.Planes ?? new();
        Assert.IsTrue(planes.Planes.AsSpan().SequenceEqual(otherPlanes.Planes.AsSpan()), $"{name}, planes");
        Assert.IsTrue(planes.Spaces.AsSpan().SequenceEqual(otherPlanes.Spaces.AsSpan()), $"{name}, spaces");
        Assert.IsTrue(planes.SpaceChildren.AsSpan().SequenceEqual(otherPlanes.SpaceChildren.AsSpan()), $"{name}, children of spaces");

        static PictureLayerStyle WithoutIndex(PictureLayerStyle style) => style with { Filter = style.Filter with { Matrix = Math.Sign(style.Filter.Matrix) } };
    }

    /// <summary>Checks that readers of two pictures get the same items with the same values.</summary>
    public static void AssertSameItems(Picture expected, Picture actual, string name)
    {
        PictureReader a = expected.Read(), b = actual.Read();
        for (var i = 0; a.MoveNext(); i++)
        {
            var item = $"{name}, item {i}, {a.Kind}";
            Assert.IsTrue(b.MoveNext(), item);
            Assert.AreEqual(a.Kind, b.Kind, item);
            switch (a.Kind)
            {
                case PictureItemKind.Mark or PictureItemKind.EndMark:
                    Assert.AreEqual(a.MarkId, b.MarkId, item);
                    continue;
                case PictureItemKind.EndClip or PictureItemKind.EndLayer or PictureItemKind.EndPlane or PictureItemKind.EndSharpEdges or PictureItemKind.EndSpace:
                    continue;
                case PictureItemKind.FillRect or PictureItemKind.FillEllipse:
                    Assert.AreEqual((a.Rect, a.Paint), (b.Rect, b.Paint), item);
                    break;
                case PictureItemKind.StrokeRect or PictureItemKind.StrokeEllipse:
                    Assert.AreEqual((a.Rect, a.Stroke, a.Paint), (b.Rect, b.Stroke, b.Paint), item);
                    break;
                case PictureItemKind.FillRoundedRect:
                    Assert.AreEqual((a.RoundedRect, a.Paint), (b.RoundedRect, b.Paint), item);
                    break;
                case PictureItemKind.StrokeRoundedRect:
                    Assert.AreEqual((a.RoundedRect, a.Stroke, a.Paint), (b.RoundedRect, b.Stroke, b.Paint), item);
                    break;
                case PictureItemKind.StrokeLine:
                    Assert.AreEqual((a.From, a.To, a.Stroke, a.Paint), (b.From, b.To, b.Stroke, b.Paint), item);
                    break;
                case PictureItemKind.Fill:
                    AssertSamePath(a.Path, b.Path, item);
                    Assert.AreEqual((a.FillRule, a.Paint), (b.FillRule, b.Paint), item);
                    break;
                case PictureItemKind.Stroke:
                    AssertSamePath(a.Path, b.Path, item);
                    Assert.AreEqual((a.Stroke, a.Paint), (b.Stroke, b.Paint), item);
                    break;
                case PictureItemKind.Picture:
                    Assert.AreSame(a.Picture, b.Picture, item);
                    Assert.AreEqual(a.MaxWork, b.MaxWork, item);
                    break;
                case PictureItemKind.Glyphs:
                    GlyphRun glyphs = a.Glyphs, others = b.Glyphs;
                    Assert.AreSame(glyphs.Source, others.Source, item);
                    Assert.AreEqual((glyphs.Size, glyphs.IsVertical), (others.Size, others.IsVertical), item);
                    Assert.IsTrue(glyphs.Glyphs.SequenceEqual(others.Glyphs) && glyphs.Positions.SequenceEqual(others.Positions) && glyphs.Rotations.SequenceEqual(others.Rotations), item);
                    Assert.AreEqual((a.Paint, a.GlyphOptions), (b.Paint, b.GlyphOptions), item);
                    break;
                case PictureItemKind.Image:
                    Assert.AreSame(a.Image, b.Image, item);
                    Assert.AreEqual((a.Destination, a.ImageOptions), (b.Destination, b.ImageOptions), item);
                    break;
                case PictureItemKind.Shadow:
                    Assert.AreEqual((a.RoundedRect, a.Shadow), (b.RoundedRect, b.Shadow), item);
                    break;
                case PictureItemKind.Backdrop:
                    Assert.AreEqual((a.RoundedRect, a.Backdrop), (b.RoundedRect, b.Backdrop), item);
                    break;
                case PictureItemKind.ClipRect:
                    Assert.AreEqual((a.IsClipOut, a.Rect), (b.IsClipOut, b.Rect), item);
                    break;
                case PictureItemKind.ClipRoundedRect:
                    Assert.AreEqual((a.IsClipOut, a.RoundedRect), (b.IsClipOut, b.RoundedRect), item);
                    break;
                case PictureItemKind.ClipPath:
                    AssertSamePath(a.Path, b.Path, item);
                    Assert.AreEqual((a.IsClipOut, a.FillRule), (b.IsClipOut, b.FillRule), item);
                    break;
                case PictureItemKind.ClipUnion:
                    Assert.AreEqual(a.ClipShapeCount, b.ClipShapeCount, item);
                    for (var j = 0; j < a.ClipShapeCount; j++)
                    {
                        ClipShape shape = a.GetClipShape(j), other = b.GetClipShape(j);
                        AssertSamePath(shape.Path!, other.Path!, item);
                        Assert.AreEqual((shape.FillRule, shape.Transform), (other.FillRule, other.Transform), item);
                    }
                    break;
                case PictureItemKind.Layer:
                    Assert.AreEqual(a.LayerOptions, b.LayerOptions, item);
                    FilterChangeReader changes = a.ReadFilterChanges(), otherChanges = b.ReadFilterChanges();
                    while (changes.MoveNext())
                    {
                        Assert.IsTrue(otherChanges.MoveNext(), item);
                        Assert.AreEqual(changes.Current, otherChanges.Current, item);
                    }
                    Assert.IsFalse(otherChanges.MoveNext(), item);
                    break;
                case PictureItemKind.SharpEdges or PictureItemKind.Space:
                    break;
                case PictureItemKind.Plane:
                    Assert.AreEqual((a.PlaneTransform, a.PlaneOptions), (b.PlaneTransform, b.PlaneOptions), item);
                    break;
                default:
                    Assert.Fail($"{item} is not compared here.");
                    break;
            }
            Assert.AreEqual(a.Transform, b.Transform, item);
        }
        Assert.IsFalse(b.MoveNext(), name);
    }

    private static void AssertSamePath(GeometryPath expected, GeometryPath actual, string item)
        => Assert.IsTrue(GeometryPath.ContentComparer.Equals(expected, actual), item);

    // The numbers, the matrices and the objects can be elsewhere, because a recorder only finds the last ones again.
    private static void AssertSameIndices(
        ReadOnlySpan<PictureCommand> commands, ReadOnlySpan<PictureClip> clips, ReadOnlySpan<PictureCommand> otherCommands, ReadOnlySpan<PictureClip> otherClips, string name)
    {
        Assert.AreEqual((commands.Length, clips.Length), (otherCommands.Length, otherClips.Length), name);
        for (var i = 0; i < commands.Length; i++)
        {
            Assert.AreEqual((commands[i].Kind, commands[i].Clip), (otherCommands[i].Kind, otherCommands[i].Clip), $"{name}, command {i}");
        }
        for (var i = 0; i < clips.Length; i++)
        {
            Assert.AreEqual((clips[i].Kind, clips[i].Parent, clips[i].Bounds), (otherClips[i].Kind, otherClips[i].Parent, otherClips[i].Bounds), $"{name}, clip {i}");
        }
    }
}
