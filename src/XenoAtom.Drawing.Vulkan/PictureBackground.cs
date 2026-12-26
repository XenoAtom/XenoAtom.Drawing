// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>
/// Finds the background that a picture draws itself. The clear of a render pass gives all pixels a color without a shader, which takes a tenth of the
/// time of a rectangle or less.
/// </summary>
internal static class PictureBackground
{
    /// <summary>
    /// Gets the color of the first shape, if this is an opaque rectangle over the whole target that no clip cuts. It can be in a picture in the picture.
    /// Whatever is less certain is no background. The answer does not depend on the area that is drawn, so a part has the pixels of the whole frame.
    /// </summary>
    /// <param name="content">What to draw.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    /// <param name="view">The pixels of the target.</param>
    /// <returns>The color, or null if there is none. With it, <see cref="FrameBuilder.Build"/> has to leave out the first shape.</returns>
    public static Color? Find(PictureContent content, Matrix3x2F64 matrix, Rect32 view)
    {
        while (matrix.IsFinite && !content.Commands.IsEmpty)
        {
            ref readonly var command = ref content.Commands[0];
            if (command.Kind is not (PictureCommandKind.Rect or PictureCommandKind.Picture) || !IsVisible(content, command.Clip, matrix, view))
            {
                return null;
            }
            matrix = content.GetTransform(command.Transform) * matrix;
            if (command.Kind == PictureCommandKind.Rect)
            {
                return command is { Stroke: 0, HasSource: false, Opacity: >= 1 } && matrix.IsAxisAligned && matrix.TransformBounds(content.GetRect(command.Shape)).Contains(view)
                    ? command.Color
                    : null;
            }
            content = ((Picture)content.Objects[command.Shape]).Content;
        }
        return null;
    }

    // Whether a clip and all around it show the whole target.
    private static bool IsVisible(in PictureContent content, int index, in Matrix3x2F64 matrix, Rect32 view)
    {
        while (index != 0)
        {
            ref readonly var clip = ref content.GetClip(index);
            if (clip.Bounds.IsEmpty)
            {
                return false;
            }
            if (clip.Kind != PictureClipKind.None)
            {
                var transform = content.GetTransform(clip.Transform) * matrix;
                if (clip is not { Kind: PictureClipKind.Inside, ShapeKind: PictureCommandKind.Rect } || !transform.IsAxisAligned || !transform.TryInvert(out _)
                    || !transform.TransformBounds(content.GetRect(clip.Shape)).Contains(view))
                {
                    return false;
                }
            }
            index = clip.Parent;
        }
        return true;
    }
}
