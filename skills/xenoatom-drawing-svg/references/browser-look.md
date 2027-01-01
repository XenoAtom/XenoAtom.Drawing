# The look of a browser

Browsers mix transparent colors as the numbers of sRGB. A frame of this library mixes linear light by default. Opaque shapes and gradients look the same, but soft edges, glows and transparent parts are lighter.

**The whole frame as in a browser:**

```csharp
Bitmap likeABrowser = recorder.ToBitmap(new Size32(640, 360), new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb });
```

**Only the file:**

```csharp
SvgPicture file = SvgPicture.Load("card.svg");
using (recorder.Layer(new LayerOptions { BlendSpace = BlendSpace.EncodedSrgb }))
{
    recorder.Draw(file.Picture);
}
```

The edge of the layer still mixes with the page as the frame does. So a soft shadow at the border of a transparent file differs a little. A `PictureImage` has a `BlendSpace` too, and keeps the pixels:

```csharp
SvgPicture file = SvgPicture.Load("card.svg");
var kept = new PictureImage(file.Picture, new RectF64(PointF64.Zero, file.Size), new Size32(800, 600))
{
    BlendSpace = BlendSpace.EncodedSrgb,
};
recorder.DrawImage(kept, card);
```

## Other differences

| You see | Cause |
| :--- | :--- |
| Another font, wider text | The font is missing. See [fonts-and-images.md](fonts-and-images.md) |
| A part is missing | `Omissions` names it. See [supported.md](supported.md) |
| The wrong size | The file has `width="100%"` or no size. Use `Size`, and give your own rectangle |
| Empty space or a cut edge | The `viewBox` of the file. A browser shows the same |
| Soft patterns when it is enlarged | `SvgOptions.PatternScale` |
| Everything is black | The colors come from CSS of the page around it. Put them into the file, or set `CurrentColor` |
| Colors of a Display P3 file are paler | The target is sRGB. See the output colors in the skill `xenoatom-drawing` |

To compare, take a screenshot of the file in a browser at the same size, and draw with a white `Background` in both.
