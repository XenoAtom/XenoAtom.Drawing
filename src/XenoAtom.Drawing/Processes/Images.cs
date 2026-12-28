// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using static XenoAtom.Drawing.MessageResources;

namespace XenoAtom.Drawing;

public sealed partial class PictureWriter
{
    private void WritePattern(ImagePattern pattern)
    {
        Ref(pattern.Image);
        _out.Optional(pattern.Source);
        _out.Transform(pattern.Transform);
        _out.Byte((byte)pattern.TileX);
        _out.Byte((byte)pattern.TileY);
        _out.Byte((byte)pattern.Filter);
        _out.Optional(pattern.MaxHeadroom);
    }

    private void WriteImage(ImageSource image)
    {
        _out.Size(image.Size);
        switch (image)
        {
            case Bitmap bitmap:
                _out.Byte((byte)bitmap.Format);
                _out.Byte((byte)bitmap.Alpha);
                _out.Optional(bitmap.PeakLuminance);
                Charge(bitmap.Pixels.Length);
                _out.Bytes(bitmap.Pixels);
                break;
            case WritableBitmap writable:
                _out.Byte((byte)writable.Format);
                _out.Byte((byte)writable.Alpha);
                _out.Optional(writable.PeakLuminance);
                using (var read = writable.LockRead())
                {
                    Charge(read.Pixels.Length);
                    _out.Bytes(read.Pixels);
                    Current.Revision = read.Revision;
                    Current.Updated = _resources.Sequence;
                }
                break;
            case ImageSlot:
                break;
            case PictureImage picture:
                Ref(picture.Picture);
                _out.Rect(picture.Area);
                _out.Flag(picture.BlendSpace.HasValue);
                if (picture.BlendSpace is { } space)
                {
                    _out.Byte((byte)space);
                }
                break;
            case GainMapImage gain:
                Ref(gain.Base);
                Ref(gain.GainMap);
                var metadata = gain.Metadata;
                WriteChannel(metadata.Red);
                WriteChannel(metadata.Green);
                WriteChannel(metadata.Blue);
                _out.Number(metadata.BaseHeadroom);
                _out.Number(metadata.AlternateHeadroom);
                _out.Byte((byte)metadata.Primaries);
                break;
            default:
                if (GetImageId is null)
                {
                    throw new NotSupportedException($"Writing a {image.GetType().Name} needs PictureWriter.GetImageId.");
                }
                _out.Long(unchecked((long)GetImageId(image)));
                break;
        }
    }

    private void WriteChannel(GainMapChannel channel)
    {
        _out.Number(channel.MinStops);
        _out.Number(channel.MaxStops);
        _out.Number(channel.Gamma);
        _out.Number(channel.BaseOffset);
        _out.Number(channel.AlternateOffset);
    }

    internal void Update(MessageResource item)
    {
        if (item.Updated == _resources.Sequence || item.Kind == MessageRecord.External)
        {
            return;
        }
        item.Updated = _resources.Sequence;
        if (item.Source is null || !item.Source.TryGetTarget(out var source))
        {
            throw new InvalidOperationException("The live input is no longer available.");
        }
        if (source is ImageSlot slot)
        {
            var image = slot.GetContent(out var area);
            // Hold the sampled image until every input below it has been visited, even if another thread replaces it.
            if (image is not null)
            {
                _samples.Add(image);
            }
            var content = image is null ? null : Define(image);
            if (item.Content == content && area == item.Area)
            {
                return;
            }
            item.Content = content;
            item.Area = area;
            _resources.Changed = true;
            _out.Byte((byte)MessageRecord.SetSlot);
            _out.UInt(item.Id);
            _out.UInt(content?.Id ?? 0);
            _out.Rect(area);
        }
        else if (source is WritableBitmap bitmap && bitmap.Revision != item.Revision)
        {
            using var read = bitmap.LockRead();
            var area = read.GetChangesSince(item.Revision);
            item.Revision = read.Revision;
            if (area.IsEmpty)
            {
                return;
            }
            _out.Byte((byte)MessageRecord.Pixels);
            _out.UInt(item.Id);
            _out.Rect(area);
            var pixel = bitmap.Format.BytesPerPixel;
            for (var y = area.Top; y < area.Bottom; y++)
            {
                _out.Bytes(read.GetRow(y).Slice(area.Left * pixel, area.Width * pixel));
            }
        }
        GC.KeepAlive(source);
    }
}

public sealed partial class PictureLoader
{
    private UnsafeList<(MessageResource Item, Rect32 Area, int Remaining)> _changes = new();

    private UnsafeList<(ImageSlot Slot, ImageSource Image)> _external = new();

    private ImagePattern ReadPattern(ref MessageReader input) => new(Read<ImageSource>(ref input))
    {
        Source = input.OptionalRect(),
        Transform = input.Transform(),
        TileX = (ImageTile)input.Tag((int)ImageTile.None),
        TileY = (ImageTile)input.Tag((int)ImageTile.None),
        Filter = (ImageFilter)input.Tag((int)ImageFilter.Pixelated),
        MaxHeadroom = input.OptionalNumber(),
    };

    private ImageSource ReadImage(ref MessageReader input, MessageRecord kind)
    {
        var size = input.Dimensions();
        switch (kind)
        {
            case MessageRecord.Bitmap:
            case MessageRecord.Writable:
                var format = (BitmapFormat)input.Tag((int)BitmapFormat.Rgba8DisplayP3);
                var alpha = (BitmapAlpha)input.Tag((int)BitmapAlpha.PremultipliedEncoded);
                var peak = input.OptionalNumber();
                var count = (long)size.Width * size.Height;
                Require((format.HasAlpha || alpha == BitmapAlpha.Opaque) && count <= input.Left.Length / format.BytesPerPixel);
                var pixels = input.Take((int)count * format.BytesPerPixel);
                Charge(pixels.Length);
                if (kind == MessageRecord.Bitmap)
                {
                    return new Bitmap(size, format, alpha, pixels) { PeakLuminance = peak };
                }
                var bitmap = new WritableBitmap(size, format, alpha) { PeakLuminance = peak };
                bitmap.Write(new Rect32(Point32.Zero, size), pixels, bitmap.Stride);
                return bitmap;
            case MessageRecord.Slot:
                return new ImageSlot(size);
            case MessageRecord.PictureImage:
                return new PictureImage(Read<Picture>(ref input), input.Rect(), size)
                {
                    BlendSpace = input.Flag() ? (BlendSpace)input.Tag((int)BlendSpace.EncodedDisplayP3) : null,
                };
            case MessageRecord.GainMap:
                var original = Read<Bitmap>(ref input);
                Require(original.Size == size);
                return new GainMapImage(original, Read<Bitmap>(ref input), new GainMapMetadata
                {
                    Red = ReadChannel(ref input),
                    Green = ReadChannel(ref input),
                    Blue = ReadChannel(ref input),
                    BaseHeadroom = input.Number(),
                    AlternateHeadroom = input.Number(),
                    Primaries = (ColorPrimaries)input.Tag((int)ColorPrimaries.Rec2020),
                });
            case MessageRecord.External:
                Current.Handle = unchecked((ulong)input.Long());
                return new ImageSlot(size);
            default:
                throw new InvalidDataException("Unknown image.");
        }
    }

    private static GainMapChannel ReadChannel(ref MessageReader input) => new()
    {
        MinStops = input.Number(),
        MaxStops = input.Number(),
        Gamma = input.Number(),
        BaseOffset = input.Number(),
        AlternateOffset = input.Number(),
    };

    private void ReadChange(ref MessageReader input, MessageRecord kind)
    {
        var item = _resources.Find(input.UInt());
        Require(item.Updated != _resources.Sequence);
        item.Updated = _resources.Sequence;
        if (kind == MessageRecord.SetSlot)
        {
            Require(item.Kind == MessageRecord.Slot);
            var id = input.UInt();
            var content = id == 0 ? null : _resources.Find(id);
            Require(content is null || content.Value is ImageSource);
            var area = input.Area();
            Require(area == default || (!area.IsEmpty && content?.Value is ImageSource image && new Rect32(Point32.Zero, image.Size).Contains(area)));
            item.Content = content;
            _resources.Changed = true;
            _changes.Add((item, area, 0));
        }
        else
        {
            Require(item.Kind == MessageRecord.Writable && item.Value is WritableBitmap);
            var bitmap = (WritableBitmap)item.Value;
            var area = input.Area();
            Require(!area.IsEmpty && new Rect32(Point32.Zero, bitmap.Size).Contains(area));
            _changes.Add((item, area, input.Left.Length));
            input.Take(checked(area.Width * area.Height * bitmap.Format.BytesPerPixel));
        }
    }

    private void ApplyChanges(ReadOnlySpan<byte> message)
    {
        foreach (var (item, _, _) in _changes.AsSpan())
        {
            Require(item.LastUse == 0);
        }
        foreach (var item in _resources.Live)
        {
            if (item.Kind != MessageRecord.External || item.Value is not ImageSlot slot || slot.GetContent(out _) is not null || GetImage is null)
            {
                continue;
            }
            _callback = true;
            var image = GetImage(item.Handle);
            _callback = false;
            if (image is null)
            {
                continue;
            }
            if (image.Size != slot.Size)
            {
                throw new InvalidDataException("The application image has a different size.");
            }
            _external.Add((slot, image));
        }

        // All ids, areas and callbacks have passed. Only now change objects in earlier pictures.
        _resources.DetachSlots();
        foreach (var (slot, image) in _external.AsSpan())
        {
            slot.SetContent(image);
        }
        _external.Clear();
        foreach (var (item, area, remaining) in _changes.AsSpan())
        {
            if (item.Value is ImageSlot slot)
            {
                slot.SetContent((ImageSource?)item.Content?.Value, area);
            }
            else if (item.Value is WritableBitmap bitmap)
            {
                bitmap.Write(area, message[^remaining..], area.Width * bitmap.Format.BytesPerPixel);
            }
        }
        _changes.Clear();
    }
}
