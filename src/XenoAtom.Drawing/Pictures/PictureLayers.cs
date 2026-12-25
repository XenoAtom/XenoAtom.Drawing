// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A part of a picture that is drawn as a whole.</summary>
/// <param name="bounds">
/// What is in it, with room for small text, as <see cref="Picture.OuterBounds"/>. It is in the space of the picture. If nothing can be seen, it is empty.
/// </param>
/// <param name="opacity">What its alpha is multiplied with. If something can be seen, it is at least <see cref="Paint.MinAlpha"/>, and less than 1.</param>
/// <param name="firstCommand">Its first command, in <see cref="PictureLayers.Commands"/>.</param>
/// <param name="commandCount">The number of its commands.</param>
/// <param name="firstClip">Its first clip, in <see cref="PictureLayers.Clips"/>.</param>
/// <param name="clipCount">The number of its clips.</param>
internal readonly struct PictureLayer(RectF64 bounds, float opacity, int firstCommand, int commandCount, int firstClip, int clipCount)
{
    public readonly RectF64 Bounds = bounds;
    public readonly float Opacity = opacity;
    public readonly int FirstCommand = firstCommand;
    public readonly int CommandCount = commandCount;
    public readonly int FirstClip = firstClip;
    public readonly int ClipCount = clipCount;
}

/// <summary>
/// The layers of a picture. The commands and the clips of each one are together, and count from its first clip. So a layer is like a picture of
/// its own, but its shapes, matrices and strokes are the ones of the picture.
/// </summary>
internal sealed class PictureLayers
{
    public UnsafeList<PictureLayer> Layers = new();
    public UnsafeList<PictureCommand> Commands = new();
    public UnsafeList<PictureClip> Clips = new();

    /// <summary>Adds a layer.</summary>
    /// <returns>Its index.</returns>
    public int Add(RectF64 bounds, float opacity, ReadOnlySpan<PictureCommand> commands, ReadOnlySpan<PictureClip> clips)
    {
        Layers.Add(new(bounds, opacity, Commands.Count, commands.Length, Clips.Count, clips.Length));
        Append(ref Commands, commands);
        Append(ref Clips, clips);
        return Layers.Count - 1;
    }

    /// <summary>Removes the last layers.</summary>
    /// <param name="count">How many stay.</param>
    public void RemoveFrom(int count)
    {
        if (count < Layers.Count)
        {
            Commands.UnsafeSetCount(Layers[count].FirstCommand);
            Clips.UnsafeSetCount(Layers[count].FirstClip);
            Layers.UnsafeSetCount(count);
        }
    }

    /// <summary>Creates the ones of a finished picture, which never change.</summary>
    public PictureLayers Copy() => new() { Layers = new(Layers.ToArray()), Commands = new(Commands.ToArray()), Clips = new(Clips.ToArray()) };

    private static void Append<T>(ref UnsafeList<T> list, ReadOnlySpan<T> values)
    {
        var count = list.Count;
        list.UnsafeSetCount(count + values.Length);
        values.CopyTo(list.AsSpan()[count..]);
    }
}
