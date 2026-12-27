# Gallery

Only the fonts and one tiny animation come from files: the photos are drawn or computed too. Each picture is a page of the sample [`Gallery`](../samples/Gallery/), and looks the same with the GPU and without one.

## Whole designs

### A poster

![A lake in the mountains at night, with the moon, northern lights, a tent, and the words XenoAtom.Drawing](img/gallery/poster.png)

The lake is the landscape again, upside down in strips that waves move, and the lights are blurred layers that add their light to the sky. [Source](../samples/Gallery/Pages/PosterPage.cs) · [Layers](layers.md), [Effects](effects.md)

### A map

![The map of an invented city with a river, parks, roads in three colors, names along the streets, and a route to a red pin](img/gallery/city-map.png)

Roads have a border because each one is drawn twice, and the names follow the streets glyph by glyph. [Source](../samples/Gallery/Pages/CityMapPage.cs) · [Paths and strokes](paths.md)

### A dashboard

![A dark dashboard of a power grid with stacked areas, a glowing gauge, a heat map, bars and a wind rose](img/gallery/dashboard.png)

Charts are paths, strokes and rounded rectangles. The box over the curve is frosted glass. [Source](../samples/Gallery/Pages/DashboardPage.cs) · [Paths and strokes](paths.md), [Frosted glass](effects.md#frosted-glass)

### A poster of letters

![A large ampersand with rings that follow its shape, a text around a circle, greetings in fifteen scripts, and a line that goes from thin to black](img/gallery/typography.png)

Each greeting takes the font of its script from a collection, and each letter of the line below has a weight of its own. [Source](../samples/Gallery/Pages/TypographyPage.cs) · [Text](text.md), [Fonts](fonts.md)

### A website

![The website of cabins to rent in the window of a browser, with a forest in the mist, a field to search, and four cards with photos](img/gallery/web-page.png)

Photos with round corners, texts over them, cards with soft shadows, and a bar of glass, as a browser needs them. [Source](../samples/Gallery/Pages/WebsitePage.cs) · [Images](images.md), [Shadows](effects.md#shadows-of-rectangles)

### A music player

![A music player with a cover of paper lanterns over a lake, a list of songs on glass, and the wave of the song](img/gallery/music-player.png)

The ground is the cover again, enlarged and blurred. [Source](../samples/Gallery/Pages/MusicPlayerPage.cs) · [Blur](effects.md#blur), [Pictures](drawing.md#pictures)

### A code editor

![A dark code editor with a tree of files, colored C# code, a selection, a wavy line, a list of methods, and a preview of a sunrise](img/gallery/code-editor.png)

The whole code is one text layout, which knows the place of the selection, the caret and the error. [Source](../samples/Gallery/Pages/CodeEditorPage.cs) · [An editor](text.md#an-editor)

### Fine lines

![A banknote of an invented city made of fine lines, and a lens that enlarges its tiny letters](img/gallery/fine-lines.png)

Thousands of lines with a third of a unit, and letters that only the lens makes readable. The lens draws the same picture seven times as large. [Source](../samples/Gallery/Pages/FineLinesPage.cs) · [How exact it is](rendering.md#how-exact-it-is)

### An interface

![Three phones with a thermostat and switches, three rings of a training, and a calendar with events](img/gallery/interface.png)

Buttons, switches, rings, a calendar and lists. [Source](../samples/Gallery/Pages/InterfacePage.cs) · [Drawing](drawing.md), [Effects](effects.md)

### An animation

![Six planets with bright tails on their orbits around a sun, with rocks, stars and a comet](img/gallery/animation.png)

One moment of a page that moves. Only numbers change from frame to frame, so a frame allocates nothing. [Source](../samples/Gallery/Pages/AnimationPage.cs) · [Drawing only what has changed](redraw.md)

## Features

### Shapes

![Ten small pictures, each made with one method: houses, a calculator, a penguin, a planet, a plant, and outlines below](img/gallery/shapes.png)

What a recorder has a method for, filled and as an outline. [Source](../samples/Gallery/Pages/ShapesPage.cs) · [Shapes](drawing.md#shapes)

### Clips

![Photos in a rounded rectangle, a flower, a turned card, a lens, a star, a stamp and the word SEA, and a pane of glass](img/gallery/clips.png)

What is drawn in a clip can only be seen inside of its shape, or outside of it. [Source](../samples/Gallery/Pages/ClipsPage.cs) · [Clips](drawing.md#clips)

### Pictures

![A shoal of fish, a tree with pink leaves, and a colorful star of twelve equal pieces](img/gallery/pictures.png)

A picture is recorded once and drawn many times, also in other pictures. [Source](../samples/Gallery/Pages/PicturesPage.cs) · [Pictures](drawing.md#pictures)

### Transforms

![A flower of 24 equal petals, and a van that is moved, enlarged, mirrored, turned, skewed and fitted into a frame](img/gallery/transforms.png)

A matrix changes a shape together with its outline and its paint. [Source](../samples/Gallery/Pages/TransformsPage.cs) · [Matrices](primitives.md#matrices)

### Paths

![A crown, curves with their control points, four arcs, a ring in five parts, two stars, and nine icons](img/gallery/paths.png)

Lines, curves, arcs and the syntax of SVG. [Source](../samples/Gallery/Pages/PathsPage.cs) · [Building a path](paths.md#building-a-path)

### Tools for paths

![A roller coaster whose cars follow the track, a part of a heart, points that are inside of a cloud and a line, and outlines](img/gallery/path-tools.png)

Places along a path, a part of it, hit tests, and its outline as another path. [Source](../samples/Gallery/Pages/PathToolsPage.cs) · [Points and lengths](paths.md#points-and-lengths)

### Strokes and dashes

![Three kinds of ends and corners, two stars, lines of many widths, dashes, a heart with a seam, a gauge and a colorful spiral](img/gallery/strokes.png)

The ends, the corners, the widths and the dashes of lines. [Source](../samples/Gallery/Pages/StrokesPage.cs) · [Strokes](paths.md#strokes)

### Gradients

![A sunset, a star, a ball, a wheel of colors, an umbrella, three ways to go on after the end, a galaxy, and a color that disappears](img/gallery/gradients.png)

Colors along a line, from a center and around a point. [Source](../samples/Gallery/Pages/GradientsPage.cs) · [Gradients](paints.md#gradients)

### Mixing colors

![The colors between blue and yellow, red and green, pink and white in three ways, two wheels of hues, and soft lights mixed in two ways](img/gallery/color-mixing.png)

What is between two colors depends on how they are mixed. [Source](../samples/Gallery/Pages/ColorMixingPage.cs) · [How colors are mixed](paints.md#how-colors-are-mixed), [Colors](rendering.md#colors)

### Color spaces

![Twelve ways from the same red to the same blue, four rings that take different ways around the hues, a color that disappears in two ways, a radar, and strong colors that are cut and fitted](img/gallery/color-spaces.png)

All color spaces and options that a gradient has in CSS and SVG. At the lower right are colors that sRGB does not have: the upper strip of each pair cuts off their channels, and the lower one fits them with `FitTo` or `Gamut`. [Source](../samples/Gallery/Pages/ColorSpacesPage.cs) · [How colors are mixed](paints.md#how-colors-are-mixed), [Sweeps](paints.md#sweeps)

### Wide gamut and HDR

![Display P3 swatches beside sRGB, wide-gamut gradients, HDR light above normal white with a GainMapImage and its map, and the sRGB, Display P3 and Rec. 2020 gamut triangles](img/gallery/wide-gamut.png)

On a screen with Display P3 the upper halves are stronger. A window on HDR hardware also shows the light above 1 and the HDR highlights of the `GainMapImage` (capped on the left with `MaxHeadroom = 1`). Try `Gallery window --p3`, `--hdr` or `--pq`. The title shows the format the driver gave it. [Source](../samples/Gallery/Pages/WideGamutPage.cs) · [Wide gamut and HDR](rendering.md#wide-gamut-and-hdr), [Gain maps](images.md#gain-maps-and-hdr-roll-off), [Vulkan](vulkan.md#wide-gamut-and-hdr)

### Images

![A house in the six frames of an animation, photos that are transparent, turned and enlarged, a small cat with three filters, bubbles in four sizes, and a fractal](img/gallery/images.png)

Bitmaps in any size, whole or in parts, from a file or with pixels that a program writes. [Source](../samples/Gallery/Pages/ImagesPage.cs) · [Images](images.md), [Animations](image-files.md#animations)

### Images that arrive and change

![Three photos at different stages of loading, a van on a mountain road at sunset and the same little house in three shapes](img/gallery/live-images.png)

The page reserves a place for each image with an [`ImageSlot`](images.md#images-that-are-replaced). On the left, [rows of a JPEG](image-files.md#files-that-arrive-in-parts) cover a blurry preview as they arrive. On the right, a [video](images.md#video) plays in one slot and three views of an [animated GIF](image-files.md#animations) share another. The picture that draws them is recorded just once. [Source](../samples/Gallery/Pages/LiveImagesPage.cs)

### Surfaces

![One koi in a pond, then two more fish, and finally water lilies and ripples](img/gallery/surfaces.png)

The water goes behind the first fish. Its snapshot still has a transparent background, so the two copies show only the fish. [Source](../samples/Gallery/Pages/SurfacesPage.cs) · [Surfaces](surfaces.md)

### Patterns

![A picture of a bird with four ways to go on around it, a present, a candy cane, the word YUM filled with fruits, and waves](img/gallery/patterns.png)

An image can paint a shape, a line or a text. The fruits are a [picture that is drawn once as an image](images.md#a-picture-as-an-image). [Source](../samples/Gallery/Pages/PatternsPage.cs) · [Patterns](images.md#patterns-and-images-in-other-shapes)

### Borders, icons and edges

![A border with a wide left side, a border made of an image, nine bells in nine colors, two small towers, sand dunes in the shape of a paw, lines with smooth and with sharp edges, three vans with equal lines, and waves](img/gallery/web-shapes.png)

What browsers draw besides plain boxes, in CSS, SVG and a canvas. [Source](../samples/Gallery/Pages/WebShapesPage.cs) · [Clips](drawing.md#clips), [Sharp edges](drawing.md#sharp-edges), [Patterns](images.md#patterns-and-images-in-other-shapes)

### Layers

![Butterflies with an opacity for each shape and for all of them, a van that appears, gems with and without seams, which a lens enlarges, and a dialog over a pale window](img/gallery/layers.png)

Several shapes that are drawn as one. [Source](../samples/Gallery/Pages/LayersPage.cs) · [Layers](layers.md)

### Blend modes

![28 small pictures with the name of a mode below each one: a heart and a circle, or a photo and a wheel of colors](img/gallery/blend-modes.png)

All modes, first the ones that choose what stays, and then the ones that mix colors. [Source](../samples/Gallery/Pages/BlendModesPage.cs) · [Blend modes](layers.md#blend-modes)

### Masks

![A list that fades at both ends, a beach in a soft oval, a forest that becomes a sunset, the word DUNES, and balloons in strokes of a brush](img/gallery/masks.png)

A mask keeps what is below it where the mask is. [Source](../samples/Gallery/Pages/MasksPage.cs) · [Masks](layers.md#masks)

### Shadows

![Cards, a menu, a price tag, a text field, a button, sliders, a dial and a photo, each with the shadow it needs](img/gallery/shadows.png)

The shadows of rectangles, on the things of an interface that need one. [Source](../samples/Gallery/Pages/ShadowsPage.cs) · [Shadows](effects.md#shadows-of-rectangles)

### Blur and colors

![A city with more and more blur, balloons in gray, strong, bright and warm colors, a neon sign, drops that flow together, the shadow of a text, and pale icons](img/gallery/effects.png)

Layers whose finished picture is blurred, or gets other colors. [Source](../samples/Gallery/Pages/EffectsPage.cs) · [Blur](effects.md#blur), [Other colors](effects.md#other-colors)

### Filters

![A city in purple and pink, a shore in moving water, balloons as a drawing, a fox with a white outline, golden letters, a stamp on rough paper, a word that is a meadow of flowers, and a beach that is blurred at its lower end](img/gallery/filters.png)

Each step reads the picture of another one, as in the filters of CSS and SVG. [Source](../samples/Gallery/Pages/FiltersPage.cs) · [Several steps](effects.md#several-steps)

### Frosted glass

![Six panes of glass over balloons: a clock, the weather, a player, a camera, a message, and two panes that overlap](img/gallery/backdrops.png)

Panes that change what is behind them. [Source](../samples/Gallery/Pages/BackdropsPage.cs) · [Frosted glass](effects.md#frosted-glass)

### Planes in space

![Two UI cards and a translucent glass ribbon crossing in perspective, a five-card cover carousel sorted by depth, and a double-sided card showing its front and back](img/gallery/planes.png)

Flat pictures turned in perspective, sorted by depth and cut where they cross. [Source](../samples/Gallery/Pages/PlanesPage.cs) · [Planes in space](planes.md)

### Text

![An article with many styles in one paragraph, lines and spaces of texts, and greetings in six scripts](img/gallery/text.png)

Styles in a paragraph, and a font for each script. [Source](../samples/Gallery/Pages/TextPage.cs) · [Several styles](text.md#several-styles)

### Lines and paragraphs

![Ten small texts: aligned in four ways, with more space, with a long word, cut after four lines, with keys and stars in them, and a table](img/gallery/text-layout.png)

Where lines begin and end, how many there are, and what stands in them. [Source](../samples/Gallery/Pages/TextLayoutPage.cs) · [A layout](text.md#a-layout)

### Carets and selections

![A letter with a selection over several lines, a word below a mouse pointer, a caret, Hebrew and Latin in one selection, and all carets of the word office](img/gallery/text-editing.png)

What an editor asks a layout. [Source](../samples/Gallery/Pages/TextEditingPage.cs) · [An editor](text.md#an-editor)

### Lines of text

![An underline with gaps for the letters g, y and p, Japanese in three columns from right to left, a text that breaks inside of its words, Thai words in three colors, bold and slanted letters made from a plain font, and one gradient over two lines](img/gallery/text-lines.png)

What a web engine takes from the library, because it makes its lines itself. [Source](../samples/Gallery/Pages/TextLinesPage.cs) · [Lines of text](text-lines.md)

### Fonts

![The heights of a font, one letter in nine weights, words that get wider, softer or lean more, and four features that are off and on](img/gallery/fonts.png)

One file has many weights and widths, and other glyphs for special uses. [Source](../samples/Gallery/Pages/FontsPage.cs) · [Variable fonts and features](fonts.md#variable-fonts-and-features)

### Color fonts

![A large fox, two rows of emoji from different fonts, an octopus in five sizes, a rocket that fades, and a text with emoji in it](img/gallery/color-fonts.png)

Emoji from a font with gradients and from one with bitmaps. [Source](../samples/Gallery/Pages/ColorFontsPage.cs) · [Color fonts](fonts.md#color-fonts)

### Glyphs

![A text on the line of a hill, the word POP with a thick side, letters that bounce, a letter with stitches, a word with a sunset, and eight icons](img/gallery/glyphs.png)

The glyphs of a text, on a curve, at other places and as outlines, and glyphs of your own. [Source](../samples/Gallery/Pages/GlyphsPage.cs) · [Glyphs](glyphs.md)

### Small text

![The word Sharp with large pixels, drawn with six options, and small paragraphs beside it](img/gallery/small-text.png)

Text of 12 pixels, and the options of a renderer that change it. [Source](../samples/Gallery/Pages/SmallTextPage.cs) · [Small text](rendering.md#small-text)

## The fonts

The pages show small parts of free fonts, all under the SIL Open Font License 1.1: [Outfit](https://github.com/Outfitio/Outfit-Fonts), [Fraunces](https://github.com/undercasetype/Fraunces), [Inter](https://github.com/rsms/inter), [Recursive](https://github.com/arrowtype/recursive), and [Noto](https://fonts.google.com/noto) for the texts, the scripts of the world, and the emoji. The license and the copyrights are beside them, for the [fonts of the Gallery](../samples/Gallery/Fonts/license.txt) and for [the ones that the tests use too](../src/XenoAtom.Drawing.Testing/Fonts/OFL.txt).
