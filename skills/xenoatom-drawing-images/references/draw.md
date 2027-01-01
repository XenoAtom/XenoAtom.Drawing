# DrawImage and its options

`DrawImage(image, destination)`, then optionally `ImageOptions`, then optionally a matrix.

```csharp
// One picture of a sprite sheet
recorder.DrawImage(sheet, new RectF64(10, 10, 42, 42), new ImageOptions { Source = new RectF64(64, 0, 96, 32) });

// Half transparent and turned
recorder.DrawImage(photo, new RectF64(0, 0, 320, 240), new ImageOptions { Opacity = 0.5 }, Matrix3x2F64.CreateRotation(0.1));

// A monochrome icon in the color of the theme
recorder.DrawImage(icon, new RectF64(50, 10, 82, 42), new ImageOptions { TintColor = Colors.Teal });
```

| `ImageOptions` | Meaning |
| :--- | :--- |
| `Source` | Only this part, in pixels of the image |
| `Opacity` | 0 to 1 |
| `TintColor` | All pixels get this color and keep their alpha |
| `Filter` | See below |
| `NineSliceCenter`, `NineSlicePixelsPerUnit` | The stretching part of a frame |
| `ReadsBesideSource` | For tiles of one large image side by side, so that no line shows between them |
| `MaxHeadroom` | Limits the brightness of HDR |

| `ImageFilter` | For |
| :--- | :--- |
| `LinearMipmap` | The default, for any size |
| `Cubic` | Enlarged photos |
| `Pixelated` | Pixel art, at any size and angle |
| `Nearest` | Single pixels |
| `Linear` | A little smaller and sharp. Below half of the size, details get lost |

At its own size on whole pixels, an image is copied without filtering. That is the sharpest and fastest way.

## Nine-slice

One small image becomes a button or a bubble of any size. The corners keep their size:

```csharp
// An image of 64 x 64 pixels made for a 2x screen: corners of 16 pixels are 8 units
recorder.DrawImage(button, new RectF64(20, 60, 180, 100), new ImageOptions
{
    NineSliceCenter = new RectF64(16, 16, 48, 48),
    NineSlicePixelsPerUnit = 2,
});
```

## Other changes

- **Round corners or a shape:** a `Clip` around the call, or an `ImagePattern` that fills the shape.
- **Gray, brighter, sepia:** a layer with a `ColorMatrix`, in the skill `xenoatom-drawing-effects`.
- **A shadow of an icon:** a layer with a `DropShadowFilter`, in the same skill.

## Very large images

An image larger than a texture of the GPU works. Only the visible part is uploaded. The first frame that shows all of it reads every pixel: make a small copy on another thread and show that until somebody zooms in.

An image also draws in the size of the picture, not of the screen. With a screen scale of 2, a destination of 100 units shows 200 pixels.
