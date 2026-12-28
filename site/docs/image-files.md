---
title: Image files
---
# Image files

Load PNG, JPEG, WebP, GIF, BMP and ICO files, and save PNG and JPEG. The codecs are written in C#, so there is no native library to ship.

```csharp
Bitmap photo = Bitmap.Load("photo.jpg");
photo.Save("photo.png"); // the extension chooses the format
photo.Save("small.jpg", new JpegEncodeOptions { Quality = 80 });
```

`LoadAsync` reads a file or a stream without blocking a thread. `Decode` takes bytes in memory, and `Encode` returns them.

- **Photos are rotated upright** using the camera's orientation metadata.
- **A JPEG has no alpha.** To save a transparent picture as JPEG, draw it over a color first.
- **Colors become sRGB**, unless you [ask for more](#colors).

## Look before you load

`BitmapInfo` reads only the start of a file:

```csharp
BitmapInfo info = BitmapInfo.Read("photo.jpg");
Console.WriteLine($"{info.Codec.Name}, {info.Size}, {info.Profile}");
```

It also tells the density, and whether the file has a [gain map](images.md#hdr-photos). Only a [decoder](#animations) knows the number of frames.

## Thumbnails

With a `MinSize`, a JPEG is decoded at 1/2, 1/4 or 1/8 of its size. This needs much less time and memory:

```csharp
Bitmap thumbnail = Bitmap.Load(
    "photo.jpg",
    new BitmapDecodeOptions { MinSize = new Size32(320, 0) });
```

The result is at least as large as you ask for, unless the file is smaller. A 0 leaves this side open.

An icon file has several sizes. `MinSize` chooses the smallest one that is enough:

```csharp
Bitmap icon = Bitmap.Load("app.ico", new BitmapDecodeOptions { MinSize = new Size32(32, 32) });
Point32? hotSpot = BitmapInfo.Read("hand.cur").HotSpot; // the pixel of a cursor that points
```

## Animations

`Load` gives the first frame of an animated GIF or WebP. An animated PNG has a still image for this, which can be another picture. A `BitmapDecoder` gives all frames. This saves each one as a file:

```csharp
using BitmapDecoder decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
decoder.Update(File.ReadAllBytes("wave.gif"), isFinalBlock: true);
WritableBitmap image = decoder.CreateTarget();
for (var i = 0; i < decoder.FrameCount; i++)
{
    decoder.Decode(i, image);
    image.ToBitmap().Save($"wave-{i}.png");
    Console.WriteLine($"Frame {i} stays for {decoder.GetFrame(i).Duration}");
}
```

- **Each frame is a whole image.** The decoder draws the changes of the file for you.
- **Use one target for all frames.** Then decoding a frame allocates nothing. `ToBitmap` makes a copy that stays.
- **You control the timing.** Browsers clamp delays of 10 ms or less to 100 ms. A `LoopCount` of 0 repeats forever.

[Images that change](live-images.md#play-an-animation) shows how to play one in a window.

## Files that arrive in parts

A decoder can show a file while it still loads. Give it each part, and decode again:

```csharp
using BitmapDecoder decoder = BitmapCodecs.Jpeg.CreateDecoder(
    new BitmapDecodeOptions { AllowIncomplete = true });
WritableBitmap? target = null;
var buffer = new byte[64 * 1024];
int count;
do
{
    count = await upload.ReadAsync(buffer, cancellationToken);
    if (decoder.Update(buffer.AsSpan(0, count), isFinalBlock: count == 0)
            != BitmapDecodeStatus.NeedsHeader
        && decoder.FrameCount > 0)
    {
        target ??= decoder.CreateTarget();
        BitmapDecodeResult result = decoder.Decode(0, target, cancellationToken);
        Console.WriteLine($"New pixels in {result.Changed}. The last ones: {result.IsFinal}");
    }
}
while (count > 0);
```

- **`Update` is cheap.** It keeps the bytes and reads the header. Call `Decode` only when you draw.
- **`Available` is the area that has pixels.** An [`ImageSlot`](live-images.md#show-an-image-while-it-loads) can show only this part.
- **The first pixels can be a preview.** A progressive JPEG and an interlaced PNG get sharper until `IsFinal`.

`BitmapCodecs.Find` finds the codec for the first bytes of a file.

## Files you do not trust

A small file can ask for a huge image. The default limits are 32,768 × 32,768 pixels and 512 MiB, and they are checked before memory is allocated. For files from strangers, set smaller ones:

```csharp
var limits = new BitmapDecodeOptions
{
    MaxWidth = 8192,
    MaxHeight = 8192,
    MaxBytes = 128L << 20,
};
Bitmap avatar = await Bitmap.LoadAsync(upload, limits, cancellationToken);
```

A file that is damaged or too large throws a `BitmapDecodeException`. Its `Error` says why:

| `BitmapDecodeError` | Meaning |
| :--- | :--- |
| `UnknownFormat` | No codec knows this kind of file |
| `Damaged` | The file is broken, or its end is missing |
| `Unsupported` | The file is valid, but uses something that the codec cannot read |
| `LimitExceeded` | The image needs more than your limits allow |

- **`TryDecode`** returns `false` with this error instead of an exception.
- **`AllowIncomplete`** gives you the pixels before the damage. The rest is transparent, or black without an alpha. The header and one row must be there.
- **Cancel** with the `CancellationToken` if a file takes too long.

## Colors

Two formats keep colors that sRGB does not have: `Rgba8DisplayP3` for photos of phones, and `RgbaF16Linear` for everything else, with HDR. `BitmapInfo` names the smallest one that keeps the colors of a file:

```csharp
var options = new BitmapDecodeOptions { Format = BitmapInfo.Read("photo-p3.jpg").BitmapFormat };
Bitmap wide = Bitmap.Load("photo-p3.jpg", options);
```

ICC profiles, PNG color chunks and CMYK JPEGs are converted automatically. Files with unsupported profiles are rejected rather than shown with wrong colors. Set `IgnoreUnsupportedProfile` to load them anyway.

## What the codecs read

| Format | Read | Write |
| :--- | :--- | :--- |
| PNG | All files, with 16 bits and animations | One image, without loss. Only `RgbaF16Linear` becomes sRGB with 16 bits |
| JPEG | Baseline and progressive, 8 bits, gray, color or four inks | Baseline |
| WebP | With and without loss, alpha, animations | No |
| GIF | All files, with animations | No |
| BMP | 1, 2, 4, 8, 16, 24 and 32 bits | No |
| ICO, CUR | All sizes in the file | No |

12-bit, arithmetic-coded and lossless JPEGs are not supported.

## Your own codec

For AVIF, TIFF or another format, implement `IBitmapCodec` and register it once:

```csharp
BitmapCodecs.Register(new MyTiffCodec());
```

All methods of `Bitmap` then know it. Reading chooses the codec by the first bytes of a file, and saving by the extension. The main work is `Decode`:

```csharp
public Bitmap Decode(
    ReadOnlySpan<byte> data,
    BitmapDecodeOptions options,
    CancellationToken cancellationToken)
{
    if (!TryReadInfo(data, out var info)) // size, orientation, profile
    {
        throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The file ends too early.");
    }
    // Check dimensions first so the byte-count product cannot overflow
    options.ThrowIfTooLarge(info.StoredSize, 0);
    options.ThrowIfTooLarge(
        info.StoredSize,
        info.StoredSize,
        4L * info.StoredSize.Width * info.StoredSize.Height);
    byte[] pixels = DecodePixels(data, cancellationToken); // red, green, blue, alpha
    return options.CreateBitmap(
        info,
        info.StoredSize,
        pixels,
        stride: info.StoredSize.Width * 4);
}
```

`CreateBitmap` turns the image upright, and converts its colors and its format.
