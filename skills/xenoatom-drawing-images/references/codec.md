# A codec of your own

For AVIF, TIFF, JPEG XL or a format of a camera. Implement `IBitmapCodec` and register it once at the start. All methods of `Bitmap` then know it:

```csharp
BitmapCodecs.Register(new MyTiffCodec());
```

| Member | Job |
| :--- | :--- |
| `Name`, `FileExtensions` | `"TIFF"`, `[".tiff", ".tif"]`, with the dot |
| `CanDecode(header)` | Looks at the first bytes. Must be fast and never throw |
| `TryReadInfo(data, out info)` | Size, orientation, profile, without decoding |
| `Decode(data, options, token)` | The pixels |
| `CreateDecoder(options)` | For parts and animations |
| `CanEncode`, `Encode` | Writing. `CanEncode` is `false` for a reader only |

```csharp
public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
{
    if (!TryReadInfo(data, out var info))
    {
        throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The file ends too early.");
    }
    Size32 stored = info.StoredSize;
    options.ThrowIfTooLarge(stored, 0);                                     // first the sides, so that the product cannot overflow
    options.ThrowIfTooLarge(stored, stored, 4L * stored.Width * stored.Height);

    byte[] pixels = DecodePixels(data, cancellationToken);                   // red, green, blue, alpha, as in the file
    return options.CreateBitmap(info, stored, pixels, stride: stored.Width * 4);
}
```

`CreateBitmap` does the rest: it turns the image upright, converts the profile, the alpha and the format that the caller wants. An overload takes `ushort` for 16 bits. Do none of this yourself.

`BitmapInfo` is made with an initializer. `Codec` and `StoredSize` are required:

```csharp
BitmapInfo CreateInfo(IBitmapCodec codec, int width, int height) => new()
{
    Codec = codec,
    StoredSize = new Size32(width, height),
    HasAlpha = true,
    BitsPerColor = 8,
    Orientation = BitmapOrientation.Normal,
    Profile = ColorProfile.Srgb, // or ColorProfile.FromIcc(bytes), ColorProfile.FromCicp(primaries, transfer)
};
```

- A codec is used from several threads at once. Keep no state in it.
- Throw only `BitmapDecodeException` for a bad file, with the right `BitmapDecodeError`. Then `TryDecode` works.
- Register before the first load. The list is for the whole process.
