# Chains and graphs of filters

A filter is made of steps. Each reads its `Input`, and without one it reads what the layer has drawn. Give the **last** step to the layer.

```csharp
// grayscale(1) blur(4px) drop-shadow(2px 2px 3px teal)
var gray = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { BlendSpace = BlendSpace.EncodedSrgb };
var blur = new BlurFilter(8) { Input = gray, BlendSpace = BlendSpace.EncodedSrgb };
var filter = new DropShadowFilter(new SizeF64(2, 2), 6, Colors.Teal) { Input = blur, BlendSpace = BlendSpace.EncodedSrgb };

using (recorder.Layer(new LayerOptions { Filter = filter }))
{
    recorder.Draw(picture);
}
```

- **Keep the steps** in `static readonly` fields. They never change, all threads share them, and a new object counts as a change of the picture.
- **`BlendSpace`** of a step: `EncodedSrgb` for functions of CSS, `Linear` for SVG (`color-interpolation-filters` is `linearRGB` by default). Without it, a step mixes as the frame does.
- **`Region`** of a step limits it to a rectangle in units of the layer.
- Steps that fill everything (`FloodFilter`, `NoiseFilter`, lights) need a `Region`, or a `Clip` around the layer.

## More than one input

`LayerFilter.Source` is the content of the layer. A golden glow behind it:

```csharp
var soft = new BlurFilter(6);                                     // reads the source
var gold = new BlendFilter(BlendMode.SourceIn, below: soft)       // the Input is on top of `below`
{
    Input = new FloodFilter(Colors.Gold),
};
var glow = new MergeFilter(gold, LayerFilter.Source);             // the lowest one first
```

| Step | Reads |
| :--- | :--- |
| `BlendFilter(mode, below)` | `Input` on top of `below`. In SVG: `in` and `in2` |
| `ArithmeticFilter(k1, k2, k3, k4, below)` | `k1·a·b + k2·a + k3·b + k4`, a is `Input` |
| `MergeFilter(a, b, …)` | All, from the lowest to the top |
| `DisplacementFilter(map, scale)` | Moves `Input` by the colors of the map |

A step can be the input of several others. It is computed once.

## A shadow with a hole, as `feComposite`

```csharp
// Only the shadow, without the shape: DropShadow, then take the source away
var both = new DropShadowFilter(new SizeF64(0, 4), 10, Colors.Black);
var only = new BlendFilter(BlendMode.SourceOut, below: LayerFilter.Source) { Input = both };
```

## Filter of a picture that is not in the layer

`PictureFilter(picture)` starts a chain with a `Picture`, as `feImage`. Use it for a texture or a displacement map.

## Cost

Color steps are cheap, and neighbors run as one. Each blur, morphology, convolution and noise costs by its area. Keep an expensive result that does not change in a `PictureImage`.
