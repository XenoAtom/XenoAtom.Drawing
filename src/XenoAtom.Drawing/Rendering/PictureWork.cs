// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// What a finished picture costs at most, in its own space and with everything in it visible. The picture keeps it, so a page that scrolls pays once for it. If this
/// fits, nobody has to look at the commands.
/// </summary>
internal sealed class PictureWork
{
    // A power of two
    private const int RecentImages = 64;

    private readonly Work[] _layers;
    private readonly (WorkBlocks? Blocks, bool IsWalked)[] _blocks;
    private double _look = -1;

    private PictureWork(Work total, Work[] layers)
    {
        (Total, _layers) = (total, layers);
        _blocks = new (WorkBlocks?, bool)[layers.Length + 1];
    }

    /// <summary>Gets what all of it costs, without the command that draws the picture.</summary>
    public Work Total { get; }

    /// <summary>Gets what is in a layer costs, without the layer itself.</summary>
    /// <param name="index">The index of the layer in <see cref="PictureLayers.Layers"/>.</param>
    public ref readonly Work GetLayer(int index) => ref _layers[index];

    /// <summary>Gets what a command costs at most, without the pixels of an image that it reads.</summary>
    /// <param name="content">The picture, or a layer of it.</param>
    /// <param name="command">The command.</param>
    /// <param name="clipShapes">How many shapes its clip has.</param>
    /// <param name="cancellation">What can stop the frame that asks.</param>
    /// <returns>The price in the space of the content.</returns>
    public Work GetWork(in PictureContent content, in PictureCommand command, int clipShapes, FrameCancellation? cancellation) => Find(content, command, clipShapes, _layers, cancellation);

    /// <summary>Gets the blocks of the picture or of a layer, or null if there are too few commands.</summary>
    /// <param name="content">The picture or the layer.</param>
    /// <param name="layer">The index of the layer, or -1 for the picture.</param>
    /// <param name="isOnlyForNextFrames">
    /// Whether a frame looks at the commands anyway. Then the first one gets no blocks: to find them takes as long, and a picture that is recorded in each frame never
    /// uses them again.
    /// </param>
    /// <param name="cancellation">What can stop the frame that asks.</param>
    public WorkBlocks? GetBlocks(in PictureContent content, int layer, bool isOnlyForNextFrames, FrameCancellation? cancellation)
    {
        if (content.Commands.Length <= WorkBlocks.Length)
        {
            return null;
        }
        ref var entry = ref _blocks[layer + 1];
        if (entry.Blocks is null && isOnlyForNextFrames && !entry.IsWalked)
        {
            entry.IsWalked = true;
            return null;
        }
        return entry.Blocks ??= new(content, this, cancellation);
    }

    /// <summary>Gets what a picture costs.</summary>
    /// <param name="picture">A picture that is not cut.</param>
    /// <param name="cancellation">What can stop the frame that asks. Then the picture keeps nothing.</param>
    public static PictureWork Get(Picture picture, FrameCancellation? cancellation = null)
    {
        if (picture.Work is { } known)
        {
            return known;
        }

        // Two threads may both do this, but they find the same.
        var content = picture.Content;
        var layers = new Work[content.Layers?.Layers.Count ?? 0];
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            // Pictures that are images of each other can be very deep. The picture keeps this too, because otherwise each one around it would try again. Then a
            // frame looks at its commands, which has the same result.
            Array.Fill(layers, Work.Endless);
            return picture.Work = new(Work.Endless, layers);
        }
        var images = new UnsafeHashSet<(long Image, double Headroom)>();
        var spaces = content.Layers?.Planes is { } planes ? planes.Spaces.AsSpan() : default;
        for (var i = 0; i < layers.Length; i++)
        {
            if (!spaces.IsEmpty && spaces[0].LayerIndex == i)
            {
                // It has the commands of all planes of a space. They are never drawn together, and only a frame knows what they cost.
                layers[i] = Work.Endless;
                spaces = spaces[1..];
                continue;
            }
            layers[i] = GetWork(content.GetContent(content.GetLayer(i)), layers, ref images, cancellation); // The ones in it come before it
        }
        return picture.Work = new(GetWork(content, layers, ref images, cancellation), layers);
    }

    /// <summary>Gets what it costs to look for all images in a picture that is drawn as an image, and in the pictures of these images: see <see cref="WorkPrices.LiveCommand"/>.</summary>
    /// <param name="picture">A picture that is not cut.</param>
    /// <param name="cancellation">What can stop the frame that asks. Then the picture keeps nothing.</param>
    /// <returns>The price, or <see cref="double.NaN"/> if the pictures are too deep for the stack of this thread. The next one can have more of it.</returns>
    public static double GetLook(Picture picture, FrameCancellation? cancellation)
    {
        if (!picture.HasLiveImages)
        {
            return 0;
        }
        var work = Get(picture, cancellation);
        if (work._look >= 0)
        {
            return work._look;
        }
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return double.NaN;
        }

        // The same picture or image can be there several times. Then it counts each time, although a renderer looks at it once.
        var content = picture.Content;
        var sum = GetSum(content, cancellation);
        for (var i = 0; i < content.Layers?.Layers.Count && !double.IsNaN(sum); i++)
        {
            sum += GetSum(content.GetContent(content.GetLayer(i)), cancellation);
        }
        work._look = double.IsNaN(sum) ? work._look : sum;
        return sum;

        static double GetSum(in PictureContent content, FrameCancellation? cancellation)
        {
            var sum = content.Commands.Length * WorkPrices.LiveCommand;
            for (var i = 0; i < content.Commands.Length; i++)
            {
                if (i % FrameCancellation.Interval == 0)
                {
                    cancellation?.Check();
                }
                ref readonly var command = ref content.Commands[i];
                foreach (var inner in content.GetGraphWithPictures(command) is { } graph ? graph.Pictures : [])
                {
                    sum += GetLook(inner, cancellation);
                }
                if (command.Kind == PictureCommandKind.Picture)
                {
                    sum += GetLook(content.GetPicture(command), cancellation);
                }
                else if (LiveImageFinder.GetImage(content, command) is PictureImage image)
                {
                    sum += GetLook(image.Picture, cancellation);
                }
                if (double.IsNaN(sum))
                {
                    break; // Each picture around this one would try the next one too
                }
            }
            return sum;
        }
    }

    private static Work GetWork(in PictureContent content, Work[] layers, ref UnsafeHashSet<(long Image, double Headroom)> images, FrameCancellation? cancellation)
    {
        using var buffer = new PooledBuffer<byte>(content.Clips.Length);
        var shapes = buffer.Span;
        var sum = default(Work);
        for (var i = 0; i < content.Clips.Length; i++)
        {
            if (i % FrameCancellation.Interval == 0)
            {
                cancellation?.Check();
            }
            shapes[i] = CommandWork.GetClipShapes(content, i, shapes);
            sum += CommandWork.GetClip(content, content.Clips[i]);
        }
        var last = -1; // Many commands that follow each other often have the same source, and most pages draw a few images again and again
        Span<long> recent = stackalloc long[RecentImages];
        var sumOfImages = 0.0;
        for (var rest = content.Commands; !rest.IsEmpty; rest = rest[Math.Min(FrameCancellation.Interval, rest.Length)..])
        {
            cancellation?.Check();
            foreach (ref readonly var command in rest[..Math.Min(FrameCancellation.Interval, rest.Length)])
            {
                sum += Find(content, command, command.Clip == 0 ? 0 : shapes[command.Clip - 1], layers, cancellation);
                if (command.HasSource && (command.Source != last || command.HasMaxHeadroom))
                {
                    last = command.HasMaxHeadroom ? -1 : command.Source;
                    sumOfImages += GetImage(content, command, recent, ref images, cancellation);
                }
            }
        }
        return sum + new Work(sumOfImages, 0, 0);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double GetImage(
        in PictureContent content, in PictureCommand command, Span<long> recent, ref UnsafeHashSet<(long Image, double Headroom)> images, FrameCancellation? cancellation)
    {
        if (FrameSlots.GetImage(content, command) is not { } image)
        {
            return 0;
        }
        if (command.IsImage && !command.HasMaxHeadroom)
        {
            ref var paid = ref recent[(int)image.Id & (RecentImages - 1)];
            if (paid == image.Id)
            {
                return 0;
            }
            paid = image.Id;
        }
        var price = images.Add((image.Id, WorkPrices.GetHeadroom(content, command, image))) ? GetImage(image, cancellation) : 0;
        return command.IsImage ? price : price + WorkPrices.GetPart((ImagePattern)content.GetSource(command));
    }

    // The loops above are only as fast as this one: a picture that is recorded in each frame goes through it each time.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Work Find(in PictureContent content, in PictureCommand command, int clipShapes, Work[] layers, FrameCancellation? cancellation)
    {
        Work work;
        var pixel = 0.0;
        if (CommandWork.IsShape(command))
        {
            work = CommandWork.GetShape(content, command, clipShapes, out pixel);
        }
        else if (command.Kind == PictureCommandKind.Picture && command.MaxWork == 0 && content.GetPicture(command).Work is { } known)
        {
            work = new(WorkPrices.Command + known.Total.Things, known.Total.Lengths, known.Total.Areas);
        }
        else
        {
            work = FindOther(content, command, clipShapes, layers, cancellation, out pixel);
        }
        return CommandWork.MoveToContent(content, command, work, pixel);
    }

    // What has others in it has no price for a pixel: a clip hides pixels of the command, but not of the pictures that its filter draws.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Work FindOther(in PictureContent content, in PictureCommand command, int clipShapes, Work[] layers, FrameCancellation? cancellation, out double pixel)
    {
        pixel = 0;
        switch (command.Kind)
        {
            case PictureCommandKind.Picture:
                var work = Get(content.GetPicture(command), cancellation).Total;
                if (command.MaxWork == 0)
                {
                    return new Work(WorkPrices.Command, 0, 0) + work;
                }
                // It never costs more than its limit. Whether it costs less depends on the size on the screen.
                return new Work(WorkPrices.LimitedPicture, 0, 0) + (work.Things < command.MaxWork && double.IsFinite(work.Total) ? work : new(command.MaxWork, 0, 0));
            case PictureCommandKind.Layer:
                var sum = layers[command.Shape] + CommandWork.GetLayer(content, command);
                return content.GetGraphWithPictures(command) is { } graph ? sum + graph.WorkOfPictures : sum;
            case PictureCommandKind.Plane or PictureCommandKind.Space:
                return Work.Endless; // Only a renderer knows how large a plane is
            case PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer:
                return Work.Endless; // It depends on what is below it
            default:
                return CommandWork.Get(content, command, clipShapes, out pixel);
        }
    }

    /// <summary>Gets what all pictures cost that the steps of a filter draw.</summary>
    /// <param name="graph">The filter.</param>
    public static Work GetPictures(FilterGraph graph)
    {
        var sum = default(Work);
        foreach (var picture in graph.Pictures)
        {
            sum += Get(picture).Total;
        }
        return sum;
    }

    private static double GetImage(ImageSource image, FrameCancellation? cancellation) => image switch
    {
        { IsSlot: true } => double.PositiveInfinity, // Only a frame knows what it shows
        PictureImage picture => WorkPrices.GetImage(picture) + GetLook(picture.Picture, cancellation) + Get(picture.Picture, cancellation).Total.Transform(picture.GetMatrix(picture.PixelSize)).Total,
        _ => (long)image.Size.Width * image.Size.Height > WorkPrices.MaxPixelsOfWholeImage ? double.PositiveInfinity : WorkPrices.GetImage(image), // Each draw pays for its part
    };
}

/// <summary>
/// The commands of a long content in groups, with what each group costs and where it is. So a frame that shows a part of a long page only looks at the commands of
/// the groups at its edges.
/// </summary>
internal sealed class WorkBlocks
{
    /// <summary>How many commands a block has. Only the last one can have fewer.</summary>
    public const int Length = 64;

    private readonly WorkBlock[] _blocks;

    /// <summary>Finds the blocks of a content.</summary>
    /// <param name="content">A picture or a layer.</param>
    /// <param name="work">What the picture costs.</param>
    /// <param name="cancellation">What can stop the frame that asks.</param>
    public WorkBlocks(in PictureContent content, PictureWork work, FrameCancellation? cancellation)
    {
        using var shapes = new PooledBuffer<byte>(content.Clips.Length);
        for (var i = 0; i < content.Clips.Length; i++)
        {
            shapes.Span[i] = CommandWork.GetClipShapes(content, i, shapes.Span);
        }
        _blocks = new WorkBlock[(content.Commands.Length + Length - 1) / Length];
        var clip = 0;
        for (var i = 0; i < _blocks.Length; i++)
        {
            if (i % Length == 0)
            {
                cancellation?.Check();
            }
            var (sum, bounds, isWalked, hasPlace) = (default(Work), default(RectF64), false, true);
            foreach (ref readonly var command in content.Commands.Slice(i * Length, Math.Min(Length, content.Commands.Length - i * Length)))
            {
                for (; clip < command.Clip; clip++)
                {
                    sum += CommandWork.GetClip(content, content.Clips[clip]);
                }
                var place = content.GetBoundsInPixels(command, Matrix3x2F64.Identity); // Without its clip: turned, their bounds can meet where neither of them is
                bounds = RectF64.Union(bounds, place);
                isWalked |= IsWalked(content, command);
                hasPlace &= place.IsFinite && HasPlace(content, command);
                sum += work.GetWork(content, command, command.Clip == 0 ? 0 : shapes.Span[command.Clip - 1], cancellation);
            }
            _blocks[i] = new(bounds, sum, clip, isWalked || !hasPlace || !double.IsFinite(sum.Total), hasPlace);
        }
    }

    /// <summary>Gets the block that starts with a command.</summary>
    public ref readonly WorkBlock this[int command] => ref _blocks[command / Length];

    // An image costs something only once, and a picture with a limit can have to be cut.
    private static bool IsWalked(in PictureContent content, in PictureCommand command) => command.Kind switch
    {
        PictureCommandKind.Picture => command.MaxWork > 0 || content.GetPicture(command) is var picture && (picture.HasImages || (picture.Effects & PictureEffects.HasLimits) != 0),
        PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer => content.HasImages || (content.Effects & PictureEffects.HasLimits) != 0,
        _ => command.HasSource && FrameSlots.GetImage(content, command) is not null,
    };

    // A filter and a clip that is turned change some pixels beside the bounds, however small the picture is drawn. For a space, a frame pays for each of its planes,
    // also if nobody sees them.
    private static bool HasPlace(in PictureContent content, in PictureCommand command)
    {
        switch (command.Kind)
        {
            case PictureCommandKind.Picture:
                var picture = content.GetPicture(command);
                return (picture.Effects & PictureEffects.LeavesBounds) == 0 && picture.ClipReach == default;
            case PictureCommandKind.Layer:
                ref readonly var layer = ref content.GetLayer(command);
                return (content.GetOuterEffects(layer) & PictureEffects.LeavesBounds) == 0 && layer.ClipReach == default;
            default:
                return command.Kind is not (PictureCommandKind.Plane or PictureCommandKind.Space);
        }
    }
}

/// <summary>Some commands that follow each other.</summary>
/// <param name="Bounds">Where they are, in the space of the content.</param>
/// <param name="Work">What they cost together, with the clips that they are the first to use.</param>
/// <param name="ClipCount">How many clips are used with these commands.</param>
/// <param name="IsWalked">Whether their price is not the sum, so that a frame that shows them has to look at each of them.</param>
/// <param name="HasPlace">Whether nobody can see any of them if the bounds are outside.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct WorkBlock(RectF64 Bounds, Work Work, int ClipCount, bool IsWalked, bool HasPlace);
