---
name: xenoatom-drawing-text
description: Draws and measures text in .NET with XenoAtom.Drawing.Text (TextLayout, FontCollection, Font, TextShaper). Use for labels, paragraphs, wrapping, ellipsis, mixed styles, loading TTF, OTF or WOFF fonts, fallback and emoji, gradient or outlined text, text boxes with caret and selection, text on a path, icon fonts, right-to-left or vertical text, and an own line-breaking engine.
---
# Text with XenoAtom.Drawing.Text

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

var font = FontCollection.System.GetFont("sans-serif", 24);
var hello = TextLayout.Create("Hello, text!", new TextStyle(font, Colors.White));

// The layout knows its size before it is drawn
var box = RectF64.FromSize(20, 20, hello.Width + 32, hello.Height + 20);
var recorder = new PictureRecorder();
recorder.FillRoundedRect(new RoundedRectF64(box, 8), Colors.Teal);
hello.Draw(recorder, new PointF64(box.Left + 16, box.Top + 10)); // the top left corner of the text

recorder.ToBitmap(new((int)box.Right + 20, (int)box.Bottom + 20)).Save("hello.png");
```

Measuring needs only `XenoAtom.Drawing.Text`. The recorder is in `XenoAtom.Drawing`.

## The model

| Type | Role | Threads |
| :--- | :--- | :--- |
| `FontCollection` | Finds fonts by name: `System`, a folder, or faces of your own | any |
| `FontFace` | One loaded face | any |
| `Font` | A face with a size and options. Cheap. `WithSize` | any |
| `TextStyle` | A font with a color, decorations, spacing | any |
| `TextLayout` | Finished lines. Never changes. Draw, measure, hit-test | any |
| `TextLayoutBuilder` | Several styles, inline boxes. **Dispose** | one |
| `ReusableTextLayout` | A layout for text that changes all the time | one |
| `TextShaper` | Glyphs without lines, for an engine of your own. **Dispose** | one |

## What goes wrong most often

- The point of `Draw` is the **top left** of the layout, not the baseline. For a baseline at y use `y - layout.Lines[0].Baseline`.
- The default color is black. Give a `TextStyle` a color.
- **A layout is the expensive part, drawing it is cheap.** Keep the `TextLayout` while text, style and width stay the same.
- `Alignment` needs `MaxWidth`. Without it, lines align only to the widest one. To center one line, use `layout.Width`.
- Sizes are units of the picture, which are pixels at a scale of 1. 12 pt is 16. For a sharp picture at a scale of 2, keep the sizes, double the ones of `ToBitmap`, and pass `new RenderOptions { Transform = Matrix3x2F64.CreateScale(2) }`.
- `GetFont("Some Name", …)` throws `KeyNotFoundException` if the family is missing. End a list with a generic name: `GetFont(["Inter", "sans-serif"], 16)`.
- Generic names are `system-ui`, `sans-serif`, `serif`, `monospace` and `emoji`.
- A Linux container can have **no fonts at all**. Ship your own and use `FontCollection.FromFolder`.
- Missing characters come from the system by themselves, also emoji. Do not split the text by script.
- Do not measure characters one by one, and do not place letters yourself: ligatures, kerning and Arabic break.
- Indices are `char` indices of the string. Move by `GetCharacter`, never by 1.

## You want to

| To | Read |
| :--- | :--- |
| Wrap, align, limit lines, show an ellipsis | [references/paragraphs.md](references/paragraphs.md) |
| Center, place on a baseline, fit into a box | [references/measure.md](references/measure.md) |
| Mix fonts and colors, underline, icons between words | [references/rich-text.md](references/rich-text.md) |
| Fill with a gradient, outline, clip, shadow | [references/paint.md](references/paint.md) |
| Find a font, list families, ship fonts | [references/fonts.md](references/fonts.md) |
| Load TTF, OTF, TTC, WOFF; fonts from strangers | [references/font-files.md](references/font-files.md) |
| Choose weight, variable axes, OpenType features | [references/font-options.md](references/font-options.md) |
| Control fallback, emoji, languages, Thai words | [references/scripts.md](references/scripts.md) |
| Update a counter in each frame, without allocations | [references/changing-text.md](references/changing-text.md) |
| Build a text box: caret, selection, hit tests | [references/editing.md](references/editing.md) |
| See a complete text box model | [references/example-text-box.md](references/example-text-box.md) |
| Get crisp small text, scroll smoothly | [references/rendering.md](references/rendering.md) |
| Put text on a path | [references/text-on-path.md](references/text-on-path.md) |
| Draw glyphs, an icon font, a custom glyph source | [references/glyphs.md](references/glyphs.md) |
| Shape text without a layout | [references/shaping.md](references/shaping.md) |
| Break lines yourself (floats, columns, code editors) | [references/own-lines.md](references/own-lines.md) |
| Write vertical Japanese or Chinese | [references/vertical.md](references/vertical.md) |
| Translate CSS text properties | [references/from-css.md](references/from-css.md) |

More depth, as Markdown: `https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/docs/text.md`, `fonts.md` and `text-lines.md` beside it.
