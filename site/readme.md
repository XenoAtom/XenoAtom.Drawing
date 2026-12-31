---
title: Home
layout: home
og_type: website
---
{{~
  # The wall at the top. Its pictures are parts of the Gallery, made by eng/images/web.sh
  columns = [
    ["fox", "koi", "atom", "neon", "donut", "beach", "planets"],
    ["lanterns", "penguin", "tree", "gift", "sea", "sphere", "squares"],
    ["ampersand", "van", "kaleidoscope", "lotus", "paper", "hearts", "scene"],
    ["galaxy", "yum", "cabin", "fish", "wheel", "crown", "sunset"],
    ["sunrise", "paw", "rosette", "pop", "waves", "stitches", "solar", "candy"]
  ]
  designs = [
    { name: "poster", source: "PosterPage", title: "A poster", text: "Blurred layers of light make the sky. The lake is the landscape again, upside down." },
    { name: "city-map", source: "CityMapPage", title: "A city map", text: "Names follow their streets, letter by letter." },
    { name: "dashboard", source: "DashboardPage", title: "A dashboard", text: "Areas, gauges and bars are paths and strokes. The box over the curve is frosted glass." },
    { name: "typography", source: "TypographyPage", title: "A poster of letters", text: "Fifteen scripts, and one line that goes from thin to black in a single font file." },
    { name: "web-page", source: "WebsitePage", title: "A web page", text: "Photos with round corners, soft shadows and a bar of glass, as a browser needs them." },
    { name: "music-player", source: "MusicPlayerPage", title: "A music player", text: "The ground is the cover again, enlarged and blurred." },
    { name: "code-editor", source: "CodeEditorPage", title: "A code editor", text: "The whole code is one text layout. It knows the place of the caret, the selection and the error." },
    { name: "interface", source: "InterfacePage", title: "An app", text: "Three phones, with rings, switches and a calendar." },
    { name: "animation", source: "AnimationPage", title: "An animation", text: "Planets around a sun. A frame allocates no memory." }
  ]
  source = site.github_repo_url + "/blob/main/samples/Gallery/Pages/"
  docs = site.basepath + "/docs/"
  web = site.basepath + "/img/web/"
~}}
<section class="hero">
  <div class="hero-text">
    <img class="hero-logo" src="{{ site.basepath }}{{ site.project_logo_path }}" alt="" width="112" height="112">
    <h1>XenoAtom<b>.Drawing</b></h1>
    <p class="hero-line">2D vector drawing for .NET</p>
    <p>Draw shapes, text, images and effects, on the GPU with Vulkan or Metal, or without one. Every picture on this page is made with it.</p>
    <p class="actions"><a class="button button-main" href="{{ docs }}getting-started/">Get started</a> <a class="button" href="{{ site.basepath }}/gallery/">Open the gallery</a></p>
  </div>
  <div class="wall" aria-hidden="true">
    {{~ for column in columns ~}}
    <div class="wall-column">
      {{~ for name in column ~}}
      <img src="{{ web }}{{ name }}.webp" alt="" decoding="async">
      {{~ end ~}}
    </div>
    {{~ end ~}}
  </div>
</section>
<section class="designs" aria-labelledby="designs-title">
  <div class="section-head">
    <h2 id="designs-title">Whole designs, not only shapes</h2>
    <p>Each one is a page of the sample <a href="{{ site.github_repo_url }}/tree/main/samples/Gallery">Gallery</a>, with 100 to 370 lines of code.</p>
    <div class="strip-buttons" hidden>
      <button type="button" class="round-button" data-strip="-1" aria-label="Previous design"><i class="bi bi-arrow-left" aria-hidden="true"></i></button>
      <button type="button" class="round-button" data-strip="1" aria-label="Next design"><i class="bi bi-arrow-right" aria-hidden="true"></i></button>
    </div>
  </div>
  <div class="strip" tabindex="0" role="region" aria-label="Designs, scroll sideways">
    {{~ for design in designs ~}}
    <figure>
      <img src="{{ web }}page-{{ design.name }}.webp" alt="{{ design.title }}, drawn with XenoAtom.Drawing" width="1600" height="1000" loading="lazy" decoding="async">
      <figcaption><b>{{ design.title }}</b> {{ design.text }} <a href="{{ source }}{{ design.source }}.cs">See the code</a></figcaption>
    </figure>
    {{~ end ~}}
  </div>
</section>
<section class="zoom" aria-labelledby="zoom-title">
  <div class="zoom-stage">
    <div class="section-head">
      <h2 id="zoom-title">Read the small print</h2>
      <p>A picture has no pixels until you draw it. Lines and letters stay exact at any size.</p>
    </div>
    <div class="zoom-frame" role="img" aria-label="A banknote made of fine lines. The view goes closer, until its tiny letters fill the screen.">
      {{~ for step in [1, 2, 4, 8, 16, 32, 64] ~}}
      <img src="{{ web }}zoom-{{ step }}.webp" alt="" width="1600" height="1000" data-zoom="{{ step }}" loading="lazy" decoding="async">
      {{~ end ~}}
      <output class="zoom-value" aria-hidden="true">1×</output>
    </div>
  </div>
</section>
<section class="features" aria-labelledby="features-title">
  <div class="section-head">
    <h2 id="features-title">What you can draw</h2>
  </div>
  <div class="feature-grid">
    <a class="feature feature-wide" href="{{ docs }}effects/">
      <span class="feature-picture"><img src="{{ web }}glass.webp" alt="Panes of frosted glass over balloons" loading="lazy" decoding="async"></span>
      <span class="feature-text"><b>Glass, shadows and light</b> The effects of CSS and the filters of SVG, in any order.</span>
    </a>
    <a class="feature" href="{{ docs }}text/">
      <span class="feature-picture feature-greetings"><img src="{{ web }}greetings.webp" alt="Greetings in fifteen scripts" loading="lazy" decoding="async"></span>
      <span class="feature-text"><b>Text in any script</b> Paragraphs, emoji, variable fonts, carets and selections.</span>
    </a>
    <a class="feature" href="{{ docs }}paints/">
      <span class="feature-picture feature-tiles"><img src="{{ web }}ring.webp" alt="" loading="lazy"><img src="{{ web }}sphere.webp" alt="" loading="lazy"><img src="{{ web }}galaxy.webp" alt="" loading="lazy"><img src="{{ web }}spiral.webp" alt="" loading="lazy"></span>
      <span class="feature-text"><b>Smooth gradients</b> Along a line, from a center or around a point, without bands.</span>
    </a>
    <a class="feature" href="{{ docs }}planes/">
      <span class="feature-picture"><img src="{{ web }}cards.webp" alt="Two cards and a ribbon of glass that cross in space" loading="lazy" decoding="async"></span>
      <span class="feature-text"><b>Planes in 3D</b> Cards that turn, and cut each other where they cross.</span>
    </a>
    <a class="feature" href="{{ docs }}layers/">
      <span class="feature-picture feature-tiles"><img src="{{ web }}paw.webp" alt="" loading="lazy"><img src="{{ web }}butterfly.webp" alt="" loading="lazy"><img src="{{ web }}dunes.webp" alt="" loading="lazy"><img src="{{ web }}brush.webp" alt="" loading="lazy"></span>
      <span class="feature-text"><b>Clips, masks and layers</b> With all blend modes of CSS and more.</span>
    </a>
    <a class="feature" href="{{ docs }}paths/">
      <span class="feature-picture feature-tiles"><img src="{{ web }}crown.webp" alt="" loading="lazy"><img src="{{ web }}donut.webp" alt="" loading="lazy"><img src="{{ web }}icons.webp" alt="" loading="lazy"><img src="{{ web }}stitches.webp" alt="" loading="lazy"></span>
      <span class="feature-text"><b>Shapes, paths and strokes</b> Join them, cut them, dash them, or paste the path of an SVG file.</span>
    </a>
    <a class="feature feature-wide" href="{{ docs }}live-images/">
      <span class="feature-picture"><img src="{{ web }}moving.webp" alt="Photos that are still loading, a video of a van, and an animated GIF" loading="lazy" decoding="async"></span>
      <span class="feature-text"><b>Images that move</b> Photos while they load, videos, animated GIFs, and your own 3D scene.</span>
    </a>
  </div>
</section>
<section class="code" aria-labelledby="code-title">
  <div class="section-head">
    <h2 id="code-title">Say what you want to see</h2>
    <p>Each call has its own shape, paint and place. There is no state to save and restore.</p>
  </div>
  <div class="code-columns">
<div class="code-block">

```csharp
var bounds = new RectF64(80, 70, 560, 290);
var card = new RoundedRectF64(bounds, radius: 24);

recorder.DrawShadow(card, new Shadow
{
    Color = Colors.MidnightBlue.WithAlpha(0.35),
    Offset = new SizeF64(0, 12),
    Blur = 40,
});
recorder.FillRoundedRect(card, new LinearGradient(
    bounds.TopLeft, bounds.BottomRight,
    Color.Parse("#5b5fef"), Color.Parse("#12b5b0")));

var wave = GeometryPath.Parse(
    "M112 238C200 158 280 318 368 238C410 200 450 200 528 238");
recorder.Stroke(wave, new Stroke(6) { Cap = LineCap.Round },
    Colors.White.WithAlpha(0.5));
recorder.FillEllipse(new RectF64(356, 226, 380, 250), Colors.White);

layout.Draw(recorder, new PointF64(112, 92)); // the text
```

</div>
<div class="code-result"><img src="{{ web }}hello.webp" alt="A card with a gradient, a shadow, a wave and the text Hello, Drawing!" width="1080" height="600" loading="lazy" decoding="async"></div>
  </div>
</section>
<section class="facts" aria-label="Facts">
  <dl>
    <div><dt>2 renderers</dt><dd>One uses the GPU, the other only the processor. Both draw the same picture.</dd></div>
    <div><dt>0 bytes</dt><dd>That is what recording and rendering can allocate once the caches are warm.</dd></div>
    <div><dt>28 blend modes</dt><dd>Mixed as light, or exactly as a browser does it.</dd></div>
    <div><dt>NativeAOT</dt><dd>Ready for it, and for trimming, without a warning.</dd></div>
  </dl>
  <p><a href="{{ docs }}benchmarks/">Faster than Skia in most scenes, with more exact edges</a></p>
</section>
<section class="closing">
  <img src="{{ web }}lake.webp" alt="" loading="lazy" decoding="async">
  <div>
    <h2>Draw your first picture</h2>
    <p>It takes one package and five lines.</p>
    <p class="actions"><a class="button button-light" href="{{ docs }}getting-started/">Get started</a></p>
  </div>
</section>
