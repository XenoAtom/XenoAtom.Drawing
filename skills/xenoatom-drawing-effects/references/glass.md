# Frosted glass

`DrawBackdrop` changes what is already drawn in a rounded rectangle. Then draw the tint over it:

```csharp
var bar = new RoundedRectF64(card, 12);
recorder.Draw(picture);                                            // the content below
recorder.DrawBackdrop(bar, new Backdrop
{
    Blur = 40,                                                     // blur(20px) of CSS
    ColorMatrix = ColorMatrix.CreateSaturation(1.8),
});
recorder.FillRoundedRect(bar, Colors.White.WithAlpha(0.6));
recorder.StrokeRoundedRect(bar.Deflate(0.5), new Stroke(1), Colors.White.WithAlpha(0.4));
```

- It sees what was drawn **before, in the same layer**. It sees nothing of `RenderOptions.Background`: draw the background as a rectangle.
- Inside a `Layer`, it sees only that layer. Set `IsOpenToBackdrops = true` on the layer to let it look through. An opacity below 1, a filter, a blend mode or glass of its own on that layer stops the view again.
- For another shape put a `Clip` with a path around it.
- It can darken or gray too: a `Backdrop` with only a `ColorMatrix`.

## Glass that fades in

With an opacity around `DrawBackdrop`, the glass would not fade. Make the glass a part of the layer:

```csharp
private static readonly LayerFilter s_glass = new ColorMatrixFilter(ColorMatrix.CreateSaturation(1.8))
{
    Input = new BlurFilter(40) { Edges = ImageTile.Mirror }, // strong up to the edge, as in browsers
};

void DrawDialog(double opacity)
{
    using (recorder.Layer(new LayerOptions
        {
            BackdropFilter = s_glass,
            BackdropArea = new RoundedRectF64(card, 12),   // needed
            Opacity = opacity,
        }))
    {
        recorder.FillRoundedRect(new RoundedRectF64(card, 12), Colors.White.WithAlpha(0.6));
        layout.Draw(recorder, card.TopLeft);
    }
}
```

## Cost

Each pane copies and blurs the pixels below it. Panes side by side share the copy, and stacked ones do not. Keep panes small, use `BlurQuality = BlurQuality.Fast` for large ones, and expect that a change below the glass draws the whole pane again.

Glass over a 3D scene: draw the scene as a `TextureImage` in the same picture, then the backdrop over it.
