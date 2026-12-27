# Image files

`Bitmap` reads PNG, JPEG, WebP, GIF, BMP and ICO, and writes PNG and JPEG. The codecs are managed code, so there is no native library, and a damaged or hostile file cannot do more than throw a `BitmapDecodeException`.

```csharp
Bitmap photo = Bitmap.Load("photo.jpg");        // or LoadAsync, or Decode for bytes in memory
photo.Save("photo.png");                        // the extension chooses the format
photo.Save("small.jpg", new JpegEncodeOptions { Quality = 80 });

// Without decoding the pixels
BitmapInfo info = BitmapInfo.Read("photo.jpg");
Console.WriteLine($"{info.Codec.Name}, {info.Size}, {info.Profile}");

// A thumbnail: JPEG decodes 1/2, 1/4 or 1/8 of the size in much less memory
Bitmap thumbnail = Bitmap.Load("photo.jpg", new BitmapDecodeOptions { MinSize = new Size32(320, 0) });
```

`Load` and `Decode` work on the thread that calls them. On an Apple M4 Pro, a photo with 2048 × 1365 pixels takes about 5 ms as JPEG, and 16 ms as PNG. `LoadAsync` reads the file without blocking a thread, and decodes on the thread pool. `BitmapInfo.TryRead` and `Bitmap.TryDecode` return `false` for what the file does wrong, with the reason in `error` for `TryDecode`, and still throw for caller errors.

- **Orientation.** A photo that was taken with a turned camera is turned upright. `BitmapInfo.StoredSize` is the size before that, and `IgnoreOrientation` leaves the pixels as they are stored.
- **Alpha.** A decoded bitmap is `Opaque` if every pixel has the full alpha, and otherwise `Straight`.
- **Streams.** `Bitmap.Load(stream)` reads to the end of the stream. `BitmapInfo.Read(stream)` reads ahead: to decode from the same stream afterwards, return to the start of the image. Both leave it open.
- **PNG.** All kinds of files can be read. 16 bits are kept in `RgbaF16Linear`, and rounded in the other formats. Writing keeps every pixel. Only linear light becomes sRGB with 16 bits, and premultiplied colors are divided by their alpha.
- **JPEG.** Baseline and progressive files with 8 bits can be read, in gray, YCbCr, RGB, or with the four inks that Adobe writes. Not supported are 12 bits, arithmetic coding, and files without a loss. Writing gives baseline files, and refuses a bitmap with an alpha. So draw a picture for it with a `Background`, and a bitmap that has an alpha over a color first.
- **WebP.** Files with loss and without, with alpha, and animations. The pixels are those of libwebp. An orientation in the EXIF data is ignored, because it comes after the pixels. Chrome does the same.
- **GIF.** What a file does not cover is transparent, as in browsers, and not in the background color that it names.
- **BMP.** Files of Windows and OS/2 with 1 to 32 bits, masks, and runs of the same color. An alpha counts only if the header names one. Not supported are 64 bits, Huffman codes, and a PNG or JPEG inside.
- **Density.** `BitmapInfo.Density` has the pixels per inch, if the file says them. `NaturalSize` is the size in which a web page shows the image.

## Animations

`Load` and `Decode` give the first frame of an animated GIF or WebP. Of an animated PNG, they give the image that programs without animations show, and this need not be a frame. A `BitmapDecoder` has all frames, and writes them into a [`WritableBitmap`](images.md#pixels-that-change) of yours:

```csharp
using BitmapDecoder decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
decoder.Update(File.ReadAllBytes("wave.gif"), isFinalBlock: true);
WritableBitmap image = decoder.CreateTarget();
for (var i = 0; i < decoder.FrameCount; i++)
{
    decoder.Decode(i, image);
    recorder.DrawImage(image, new RectF64(0, 0, 320, 240));
    TimeSpan duration = decoder.GetFrame(i).Duration; // then comes the next one
}
```

- **Each frame is a whole image.** A file often has only what changes. The decoder draws it over the frames before it, and clears what the file asks for.
- **Take one target or a few, and use them again.** From frame to frame, nothing is allocated, and only pixels that change are copied.
- **The clock is yours.** A duration can be 0, and browsers show each frame that has 10 ms or less for 100 ms. `LoopCount` says how often to play all frames, where 0 means for ever.
- **Forward is fast.** To show an earlier frame, the decoder begins at the last one before it that needs no other. `BitmapFrameInfo.NeedsEarlierFrames` tells which frames depend on others.

## Icons and cursors

An ICO or CUR file has the same image in several sizes. `MinSize` chooses the smallest one that is enough, and without it you get the largest. A cursor also has the pixel that points:

```csharp
Bitmap icon = Bitmap.Load("app.ico", new BitmapDecodeOptions { MinSize = new Size32(32, 32) });
Point32? hotSpot = BitmapInfo.Read("hand.cur").HotSpot;
```

`BitmapInfo.Read` describes the largest image, and the `Info` of a decoder the one that its options choose.

## Files that arrive in parts

A `BitmapDecoder` also shows a file while it arrives. Give it each part with `Update`, and decode again:

```csharp
using BitmapDecoder decoder = BitmapCodecs.Jpeg.CreateDecoder(new BitmapDecodeOptions { AllowIncomplete = true });
WritableBitmap? target = null;
var buffer = new byte[64 * 1024];
int count;
do
{
    count = await upload.ReadAsync(buffer, cancellationToken);
    if (decoder.Update(buffer.AsSpan(0, count), isFinalBlock: count == 0) != BitmapDecodeStatus.NeedsHeader && decoder.FrameCount > 0)
    {
        target ??= decoder.CreateTarget();
        BitmapDecodeResult result = decoder.Decode(0, target, cancellationToken);
        Console.WriteLine($"New pixels in {result.Changed}. The last ones: {result.IsFinal}");
    }
}
while (count > 0);
```

- **`Update` copies the bytes** and reads the header, but decodes no pixels. So an application can take all parts, and call `Decode` only when it draws.
- **Use the same target again**, and do not write into it yourself. Then `Decode` continues where it was, allocates nothing, and a renderer copies only the new pixels to the GPU. Another target gets all pixels from the start.
- **`Available` is the area with pixels.** The others are transparent, or black if the target has no alpha. In a photo that is turned upright, the rows of the file can become columns.
- **Until `IsFinal`, pixels can be a preview.** An interlaced PNG begins with large pixels. A progressive JPEG shows all of them after its first scan, and gets sharper with each other one.
- **`FrameCount` grows with the file.** The first frame of an animation is shown while it arrives, and each other one when all of it is there. Before that, `Decode` changes nothing, and `Available` is empty.
- **The target chooses the format.** `CreateTarget` takes the one of the options, and an alpha if the file can have one.

`BitmapCodecs.Find` finds the codec for the first bytes of a file.

## Files that you do not trust

A file that is damaged or ends too early gives a `BitmapDecodeException`, and never half of an image. With `AllowIncomplete`, you get the pixels before the damage, and the rest is transparent. `Error` says what kind of failure it is:

| `BitmapDecodeError` | Meaning |
| :--- | :--- |
| `UnknownFormat` | No codec knows the first bytes |
| `Damaged` | The file breaks the rules of its format, or its end is missing |
| `Unsupported` | The file is valid, but needs something that the codec does not have |
| `LimitExceeded` | The image needs more than the options allow |

A small file can ask for a huge image. By default, an image has at most 32,768 × 32,768 pixels and needs at most 512 MiB, for its pixels and for the work of the codec together. Both are checked before memory is allocated. For files from strangers, choose what your program needs:

```csharp
var limits = new BitmapDecodeOptions { MaxWidth = 8192, MaxHeight = 8192, MaxBytes = 128L << 20 };
Bitmap avatar = await Bitmap.LoadAsync(upload, limits, cancellationToken);
```

The limits also bound the time. A JPEG can go over all its pixels up to 256 times: a file of 400 KB that is made for this takes about 5 seconds with the default limits, on an Apple M4 Pro. A smaller `MaxBytes` makes this shorter, and the `CancellationToken` stops it at any time.

An animation has one more limit, `MaxAnimationPixels`, for the pixels of all its frames together. A frame can need all frames before it, so a small file with very many of them could keep `Decode` busy for minutes. The default is enough for more than 8,000 whole frames in full HD.

## Colors

**A bitmap is sRGB, unless you ask for more.** The decoder converts the numbers of a file, so there is no profile to carry around. Two formats keep colors that sRGB does not have, and all others clip them:

- `Rgba8DisplayP3` for photos in Display P3, as phones take them. It needs no more memory than sRGB, and the numbers of such a file stay as they are.
- `RgbaF16Linear` for all other colors, such as those of Rec. 2020 and HDR. It needs twice the memory.

`BitmapInfo.BitmapFormat` names the smallest format that keeps the colors of a file:

```csharp
var options = new BitmapDecodeOptions { Format = BitmapInfo.Read("photo-p3.jpg").BitmapFormat };
Bitmap wide = Bitmap.Load("photo-p3.jpg", options);
```

Writing a `Rgba8DisplayP3` bitmap as PNG keeps its numbers and names its primaries in a `cICP` chunk. A JPEG is always written in sRGB.

What counts in a PNG is the first of these that can be converted: `cICP`, `iCCP`, `sRGB`, `gAMA` with `cHRM`. In a JPEG, it is the ICC profile. A file without any of them is sRGB.

| Description | Supported |
| :--- | :--- |
| ICC profile, curves | Red, green and blue with a matrix, such as Display P3, Adobe RGB and ProPhoto RGB. Gray |
| ICC profile, tables | Red, green and blue, or the four inks of a JPEG. They win over a matrix in the same profile |
| `cICP`, primaries | sRGB (1), BT.470 BG (5), SMPTE 170M (6, 7), Rec. 2020 (9), DCI-P3 (11), Display P3 (12) |
| `cICP`, curves | BT.1886 (1, 6, 14, 15), gamma 2.2 (4), gamma 2.8 (5), linear (8), sRGB (13), PQ (16), HLG (18) |

In PQ, white has 203 candelas per square meter. In HLG, it is at 75 % of the signal, as in CSS. Brighter colors have numbers above 1. For PNG files with `cLLI` or `mDCV` chunks, `BitmapInfo.PeakLuminance` and `Bitmap.PeakLuminance` record the content peak in cd/m² (`cLLI` wins when positive) for [HDR roll-off](images.md#gain-maps-and-hdr-roll-off).

**Gain-map JPEGs (ISO/IEC 21496-1 and Ultra HDR XMP).** `BitmapInfo.HasGainMap` detects a gain map from the primary JPEG headers without decoding pixels. `Bitmap.Load` still returns the base image alone; use `GainMapImage.Load`, `LoadAsync`, or `Decode` to load the base, the raw gain map, and `GainMapMetadata` together, or `GainMapImage.TryDecode` to get `false` with the reason in `error` when the file is wrong. Both share `IgnoreOrientation`, `MinSize`, `MaxWidth`, `MaxHeight` and the combined `MaxBytes` limit.

**Inks without a profile** are only estimated: each ink takes its part of the light away, and black takes it from all colors. With a profile, the image has the colors of the print. Paper without ink is white. A profile can have several tables: the one for photos is used (`A2B0`), or else the one that keeps the measured colors (`A2B1`).

**Other profiles are refused**, such as one for gray in an image with colors, or one with more than 8 MiB. The numbers would give wrong colors, and nobody would know. Set `IgnoreUnsupportedProfile` to take the numbers as if there were no profile. `BitmapInfo.Profile` tells before decoding whether this is necessary. A later version can convert more profiles, so a file that is refused today can load then.

## Other formats

A codec for AVIF, TIFF or anything else implements `IBitmapCodec`. If it does not implement `CreateDecoder`, its decoder shows the image when the whole file is there. After `Register`, all methods of `Bitmap` know it, and the one that was registered last is asked first. Reading chooses the codec by the first bytes of a file, not by its name. Saving chooses it by the extension, or by the type of the options if there are any.

```csharp
BitmapCodecs.Register(new MyTiffCodec());
```

`Decode` of a codec has little to do for the options. `CreateBitmap` turns plain pixels upright, converts their profile and their format, and checks the limits:

```csharp
public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
{
    if (!TryReadInfo(data, out var info))                       // size, orientation, profile
    {
        throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The file ends too early.");
    }
    options.ThrowIfTooLarge(info.StoredSize, 0);                // first: the product below can be too large for a long
    options.ThrowIfTooLarge(info.StoredSize, info.StoredSize, 4L * info.StoredSize.Width * info.StoredSize.Height);
    byte[] pixels = DecodePixels(data, cancellationToken);      // red, green, blue, alpha
    return options.CreateBitmap(info, info.StoredSize, pixels, stride: info.StoredSize.Width * 4);
}
```
