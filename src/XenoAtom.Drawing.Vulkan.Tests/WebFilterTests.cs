// The cases in this file are the ones of files of web-platform-tests, https://github.com/web-platform-tests/wpt, css/filter-effects, at commit
// 2a34bc4097b344a32dc006ce0cf3932e97ea7712. They are written again as calls of this library, with the shapes, the numbers and the expected pictures of these files,
// which have this license:
//
// The 3-Clause BSD License
//
// Copyright © web-platform-tests contributors
//
// Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:
//
// 1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
// 2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or
//    other materials provided with the distribution.
// 3. Neither the name of the copyright holder nor the names of its contributors may be used to endorse or promote products derived from this software without
//    specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
// WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT,
// INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA,
// OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR
// OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using System.Numerics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Filters and backdrops, as the files of web-platform-tests for CSS and SVG use them. The page is white, and the pictures are compared with 8 bits.</summary>
[TestClass]
[TestCategory("Part1")]
public sealed class WebFilterTests
{
    private const int PageSize = 400;

    private static readonly RenderOptions s_page = new() { BlendSpace = BlendSpace.EncodedSrgb };

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void Filters_LookAsInABrowser(PainterKind kind) => Check(kind, CreateFilterCases());

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void Backdrops_LookAsInABrowser(PainterKind kind) => Check(kind, CreateBackdropCases());

    // A filter of SVG calculates with linear numbers if the file does not say sRGB, which is what the page mixes.
    private static List<Case> CreateFilterCases()
    {
        var box = Rect(0, 0, 100, 100);
        List<Case> cases =
        [
            new("empty-element-with-filter-002, -003, -004",
                recorder => Draw(recorder, new FloodFilter(Colors.Green) { Region = box }, _ => { }),
                recorder => recorder.FillRect(box, Colors.Green)),
            new("svg-feoffset-001",
                recorder =>
                {
                    recorder.FillRect(Rect(1, 1, 298, 298), Colors.Red);
                    Draw(recorder, new OffsetFilter(new(-100, -100)) { Region = Rect(0, 0, 400, 400) }, static recorder => recorder.FillRect(Rect(100, 100, 300, 300), Colors.Black));
                },
                recorder => recorder.FillRect(Rect(0, 0, 300, 300), Colors.Black)),
            new("feTile-01",
                recorder =>
                {
                    recorder.FillRect(box, Colors.Green);
                    recorder.FillRect(Rect(35, 30, 50, 50), Colors.Red);
                    var canvas = Rect(0, 0, 16, 64);
                    var tile = new TileFilter { Input = new FloodFilter(Colors.Black) { Region = Rect(0, 0, 4, 64) } };
                    var green = new ColorMatrixFilter(new([0, 0, 0, 0, 0, 0, 0, 0, 0, 0.5, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0])) { Input = tile, Region = canvas };
                    using (recorder.Layer(new() { Filter = green }, Matrix3x2F64.CreateScale(5, 1) * Matrix3x2F64.CreateTranslation(18, 20)))
                    {
                        recorder.FillRect(canvas, Colors.White);
                    }
                },
                recorder => recorder.FillRect(box, Colors.Green)),
            new("feComposite-intersection-feTile-input",
                static recorder =>
                {
                    var fill = new TileFilter { Input = new CropFilter(Rect(0, 0, 5, 5)) };
                    var greenAsAlpha = new ColorMatrixFilter(new([0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0]));
                    Draw(recorder, new BlendFilter(BlendMode.SourceIn, below: greenAsAlpha) { Input = fill, Region = Rect(0, 0, 200, 200) }, static recorder =>
                    {
                        recorder.StrokeRect(Rect(10, 10, 120, 120), new Stroke(20), Colors.Black);
                        recorder.FillRect(Rect(20, 20, 100, 100), Colors.Lime.WithAlpha(0.5));
                    });
                },
                static recorder => recorder.FillRect(Rect(20, 20, 100, 100), Colors.Black)),
            new("fecomposite-non-zero-inoffset-001",
                static recorder =>
                {
                    var alpha = new MorphologyFilter(new(1, 1)) { IsDilation = true, Input = new ColorMatrixFilter(ColorMatrix.AlphaOnly) };
                    var flood = new FloodFilter(Colors.Green) { Region = Rect(-10.2, -10.2, 122.4, 122.4) };
                    Draw(recorder, new BlendFilter(BlendMode.SourceIn, below: alpha) { Input = flood }, static recorder => recorder.FillRect(Rect(1, 1, 98, 98), Colors.Red));
                },
                recorder => recorder.FillRect(box, Colors.Green)),
            new("filter-subregion-01, feFlood",
                static recorder =>
                {
                    DrawBlueLines(recorder);
                    var flood = new FloodFilter(Colors.Green.WithAlpha(0.75)) { Region = Rect(60, 60, 80, 80) };
                    Draw(recorder, flood, static recorder => recorder.FillEllipse(Rect(20, 20, 160, 160), Colors.Green));
                },
                static recorder =>
                {
                    DrawBlueLines(recorder);
                    recorder.FillRect(Rect(60, 60, 80, 80), Colors.Green.WithAlpha(0.75));
                }),
            new("filter-subregion-01, feBlend",
                static recorder =>
                {
                    DrawBlueLines(recorder);
                    var blend = new BlendFilter(BlendMode.Multiply, below: LayerFilter.Source) { Region = Rect(60, 60, 80, 80), BlendSpace = BlendSpace.Linear };
                    Draw(recorder, blend, static recorder => recorder.FillEllipse(Rect(20, 20, 160, 160), Colors.Green));
                },
                static recorder =>
                {
                    DrawBlueLines(recorder);
                    recorder.FillRect(Rect(60, 60, 80, 80), Color.FromLinear(0, Colors.Green.G * Colors.Green.G, 0));
                }),
            new("filter-subregion-01, feMerge",
                static recorder =>
                {
                    DrawBlueLines(recorder);
                    var merge = new MergeFilter(LayerFilter.Source) { Region = Rect(60, 60, 80, 80), BlendSpace = BlendSpace.Linear };
                    Draw(recorder, merge, static recorder => recorder.FillEllipse(Rect(20, 20, 160, 160), Colors.Green.WithAlpha(0.5)));
                },
                static recorder =>
                {
                    DrawBlueLines(recorder);
                    recorder.FillRect(Rect(60, 60, 80, 80), Colors.Green.WithAlpha(0.5));
                }),
            new("reference-filter-geometry-001, at half of its size",
                static recorder =>
                {
                    var merge = new MergeFilter(LayerFilter.Source, new FloodFilter(Colors.Blue.WithAlpha(0.2)),
                        new FloodFilter(Colors.Orange.WithAlpha(0.5)) { Region = Rect(0, 0, 80, 75) },
                        new FloodFilter(Colors.Orange.WithAlpha(0.5)) { Region = Rect(320, 225, 120, 90) }) { Region = Rect(0, 0, 400, 300) };
                    using (recorder.Layer(new() { Filter = merge }, Matrix3x2F64.CreateTranslation(50, 50) * Matrix3x2F64.CreateScale(0.5, 0.5)))
                    {
                        recorder.FillRect(Rect(0, 0, 400, 300), Colors.Green);
                        recorder.FillRect(Rect(-50, -50, 100, 100), Colors.Green);
                        recorder.FillRect(Rect(350, 250, 100, 100), Colors.Green);
                    }
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(25, 25, 200, 150), Colors.Green);
                    recorder.FillRect(Rect(25, 25, 200, 150), Colors.Blue.WithAlpha(0.2));
                    recorder.FillRect(Rect(25, 25, 40, 37.5), Colors.Orange.WithAlpha(0.5));
                    recorder.FillRect(Rect(185, 137.5, 40, 37.5), Colors.Orange.WithAlpha(0.5));
                }, Steps: 64, Count: 80), // A region has whole pixels, so half a row more of the two small ones
            new("effect-reference-merge-no-inputs",
                recorder =>
                {
                    var lime = new ColorMatrixFilter(new([0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0]));
                    Draw(recorder, new BlendFilter(BlendMode.SourceOver, below: lime) { Input = new MergeFilter() }, recorder => recorder.FillRect(box, Colors.Blue));
                },
                recorder => recorder.FillRect(box, Colors.Lime)),
            new("effect-reference-source-alpha-001",
                recorder =>
                {
                    recorder.FillRect(box, Colors.Green);
                    var nothing = new ColorMatrixFilter(ColorMatrix.CreateOpacity(0));
                    Draw(recorder, new MergeFilter(new ColorMatrixFilter(ColorMatrix.AlphaOnly) { Input = nothing }), recorder => recorder.FillRect(box, Colors.Red));
                },
                recorder => recorder.FillRect(box, Colors.Green)),
            new("effect-reference-source-alpha-002",
                recorder =>
                {
                    var alpha = new ColorMatrixFilter(ColorMatrix.AlphaOnly);
                    Draw(recorder, new ColorMatrixFilter(ColorMatrix.Identity) { Input = alpha }, recorder => recorder.FillRect(box, Colors.Red));
                },
                recorder => recorder.FillRect(box, Colors.Black)),

            // Colors
            new("fecolormatrix-display-p3",
                static recorder =>
                {
                    var matrix = new ColorMatrixFilter(new([-1.0986, -0.2556, 1.5646, 0.0146, 0, -0.3103, -1.8658, 2.6509, 0.0109, 0, -0.3976, 1.8096, -0.734, 0.0035, 0, 0, 0, 0, 1, 0]));
                    Draw(recorder, matrix, static recorder => recorder.FillRect(Rect(0, 0, 80, 80), Color.FromSrgb(0x0c, 0xa7, 0xda)));
                },
                static recorder => recorder.FillRect(Rect(0, 0, 80, 80), Color.FromSrgb(0xff, 0xff, 0x89)), Steps: 2, Count: 80 * 80),
            new("fecolormatrix-negative",
                recorder =>
                {
                    var invert = new ColorMatrixFilter(ColorMatrix.CreateInversion(1));
                    Draw(recorder, new ArithmeticFilter(0, 255, 0, 0, below: invert) { Input = invert }, recorder => recorder.FillRect(box, Color.FromSrgb(0xff, 0xaa, 0)));
                },
                recorder => recorder.FillRect(box, Colors.Cyan)),
            new("fecolormatrix-special-value",
                recorder =>
                {
                    var color = Color.FromSrgb(0x11, 0xa9, 0xda);
                    var matrix = new ColorMatrixFilter(new([8, 0.1486, 0.1928, 0, 0, 1, 0.1353, 0.1756, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0]));
                    Draw(recorder, matrix, recorder => recorder.FillRect(box, new LinearGradient(new(0, 0), new(100, 0), color, color)));
                    Draw(recorder, matrix, recorder => recorder.FillRect(Rect(100, 0, 100, 100), color));
                },
                static recorder => recorder.FillRect(Rect(0, 0, 200, 100), Color.FromSrgb(0xcb, 0x4e, 0)), Steps: 2, Count: 200 * 100),
            new("fecomponenttransfer-display-p3",
                static recorder => Draw(recorder, new ColorCurveFilter { Red = ColorCurve.CreateSteps(0, 1) }, static recorder => recorder.FillRect(Rect(0, 0, 80, 80), Colors.Maroon)),
                static recorder => recorder.FillRect(Rect(0, 0, 80, 80), Colors.Red)),
            new("filter-contrast-001, -002, -003",
                static recorder =>
                {
                    Draw(recorder, new ColorMatrixFilter(ColorMatrix.CreateContrast(1)), static recorder => recorder.FillRect(Rect(0, 0, 100, 200), Colors.Green));
                    Draw(recorder, new ColorMatrixFilter(ColorMatrix.CreateContrast(0)), static recorder => recorder.FillRect(Rect(100, 0, 100, 200), Colors.Red));
                    Draw(recorder, new ColorMatrixFilter(ColorMatrix.CreateContrast(2)), static recorder => recorder.FillRect(Rect(200, 0, 100, 200), Color.FromSrgb(0x3f, 0, 0)));
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(0, 0, 100, 200), Colors.Green);
                    recorder.FillRect(Rect(100, 0, 100, 200), Colors.Gray);
                    recorder.FillRect(Rect(200, 0, 100, 200), Colors.Black);
                }),
            new("svg-shorthand-hue-rotate-001",
                recorder => Draw(recorder, new ColorMatrixFilter(ColorMatrix.CreateHueRotationDegrees(90)), recorder => recorder.FillRect(box, Color.FromEncodedSrgb(0.7179, 0.2882, 0))),
                recorder => recorder.FillRect(box, Colors.Green)),
            new("svg-multiple-filter-functions",
                recorder =>
                {
                    var brown = Color.FromEncodedSrgb(0.7179, 0.2882, 0);
                    var left = new FloodFilter(brown) { Region = Rect(0, 0, 50, 100) };
                    var both = new MergeFilter(left, new FloodFilter(brown) { Region = Rect(50, 0, 50, 100) });
                    Draw(recorder, new ColorMatrixFilter(ColorMatrix.CreateHueRotationDegrees(90)) { Input = both }, recorder => recorder.FillRect(box, Colors.Red));
                },
                recorder => recorder.FillRect(box, Colors.Green)),
            new("filter-with-mix-blend-mode",
                static recorder =>
                {
                    recorder.FillRect(Rect(0, 0, PageSize, PageSize), Colors.Green);
                    using (recorder.Layer(new() { Filter = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)), BlendMode = BlendMode.Screen }))
                    {
                        recorder.FillRect(Rect(0, 0, 200, 200), Colors.Red);
                    }
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(0, 0, PageSize, PageSize), Colors.Green);
                    using (recorder.Layer(new() { BlendMode = BlendMode.Screen }))
                    {
                        Draw(recorder, new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)), static recorder => recorder.FillRect(Rect(0, 0, 200, 200), Colors.Red));
                    }
                }),
            new("filter-region-negative-positioned-child-001",
                recorder => Draw(recorder, new ColorMatrixFilter(ColorMatrix.CreateInversion(1)), recorder =>
                {
                    recorder.FillRect(Rect(0, 100, 100, 100), Colors.Green);
                    recorder.FillRect(box, Colors.Blue);
                }),
                recorder =>
                {
                    recorder.FillRect(Rect(0, 100, 100, 100), Color.FromSrgb(255, 127, 255));
                    recorder.FillRect(box, Colors.Yellow);
                }),
            new("svg-filter-gradient-interpolation",
                static recorder => Draw(recorder, new TileFilter { Input = new CropFilter(Rect(-10, -10, 240, 240)), Region = Rect(-10, -10, 240, 240), BlendSpace = BlendSpace.Linear }, DrawGradient),
                DrawGradient),
            new("invert-scale",
                static recorder =>
                {
                    using (recorder.Layer(new() { Filter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) }, Matrix3x2F64.CreateScale(10, 10)))
                    {
                        DrawStripes(recorder, Color.FromSrgb(255, 77, 77));
                    }
                },
                static recorder =>
                {
                    using (recorder.Layer(default, Matrix3x2F64.CreateScale(10, 10)))
                    {
                        DrawStripes(recorder, Color.FromSrgb(0, 178, 178));
                    }
                }),

            // Blurs and shadows. blur(1px) and a standard deviation of 1 are 2 here.
            new("filter-scale-001, filter-scaling-001",
                static recorder =>
                {
                    using (recorder.Layer(new() { Filter = new BlurFilter(0) { BlendSpace = BlendSpace.Linear } }, Matrix3x2F64.CreateScale(10, 10)))
                    {
                        recorder.FillRect(Rect(0, 0, 15, 15), Colors.Green);
                    }
                },
                static recorder => recorder.FillRect(Rect(0, 0, 150, 150), Colors.Green)),
            new("feGaussianBlur-edgeMode-duplicate",
                static recorder =>
                {
                    var area = Rect(0, 0, 150, 150);
                    Draw(recorder, new BlurFilter(30) { Edges = ImageTile.Clamp, Input = new CropFilter(area), BlendSpace = BlendSpace.Linear }, static recorder =>
                    {
                        recorder.FillRect(Rect(0, 0, 75, 150), Color.FromSrgb(0xff, 0x3b, 0x30));
                        recorder.FillRect(Rect(75, 0, 75, 150), Color.FromSrgb(0, 0x7a, 0xff));
                    });
                },
                static recorder =>
                {
                    using (recorder.Clip(Rect(0, 0, 150, 150)))
                    {
                        Draw(recorder, new BlurFilter(30) { BlendSpace = BlendSpace.Linear }, static recorder =>
                        {
                            recorder.FillRect(Rect(-200, -200, 275, 550), Color.FromSrgb(0xff, 0x3b, 0x30));
                            recorder.FillRect(Rect(75, -200, 275, 550), Color.FromSrgb(0, 0x7a, 0xff));
                        });
                    }
                }),
            new("feGaussianBlur-stdDeviation-axis-zero",
                static recorder =>
                {
                    Draw(recorder, new BlurFilter(new SizeF64(0, 10)) { BlendSpace = BlendSpace.Linear }, static recorder => recorder.FillRect(Rect(20, 25, 50, 50), Colors.Green));
                    Draw(recorder, new BlurFilter(new SizeF64(10, 0)) { BlendSpace = BlendSpace.Linear }, static recorder => recorder.FillRect(Rect(120, 25, 50, 50), Colors.Green));
                },
                static recorder =>
                {
                    // Where it does not blur, the shape has the pixels of one that is long enough.
                    using (recorder.Clip(Rect(20, 0, 50, 100)))
                    {
                        Draw(recorder, new BlurFilter(10) { BlendSpace = BlendSpace.Linear }, static recorder => recorder.FillRect(Rect(-80, 25, 250, 50), Colors.Green));
                    }
                    using (recorder.Clip(Rect(70, 25, 150, 50)))
                    {
                        Draw(recorder, new BlurFilter(10) { BlendSpace = BlendSpace.Linear }, static recorder => recorder.FillRect(Rect(120, -75, 50, 250), Colors.Green));
                    }
                }),
            new("feGaussianBlur-negative-deviation",
                static recorder => DrawFourTimes(recorder, -2, static blur => new BlurFilter(blur) { BlendSpace = BlendSpace.Linear }),
                static recorder => DrawFourTimes(recorder, 0, static blur => new BlurFilter(blur) { BlendSpace = BlendSpace.Linear })),
            new("feDropShadow-negative-deviation",
                static recorder => DrawFourTimes(recorder, -2, static blur => new DropShadowFilter(new(2, 2), blur, Colors.Black) { BlendSpace = BlendSpace.Linear }),
                static recorder => DrawFourTimes(recorder, 0, static blur => new DropShadowFilter(new(2, 2), blur, Colors.Black) { BlendSpace = BlendSpace.Linear })),
            new("filters-drop-shadow-001",
                static recorder =>
                {
                    recorder.FillRect(Rect(20, 110, 200, 200), Colors.Red);
                    Draw(recorder, new DropShadowFilter(new(20, 10), 0, Colors.Lime), static recorder => recorder.FillRect(Rect(0, 100, 200, 200), Colors.Lime));
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(20, 110, 200, 200), Colors.Lime);
                    recorder.FillRect(Rect(0, 100, 200, 200), Colors.Lime);
                }),
            new("filters-drop-shadow-002",
                recorder => Draw(recorder, new DropShadowFilter(new(5, 5), 10, Colors.Black), recorder =>
                {
                    using (recorder.Clip(new RoundedRectF64(box, 50)))
                    {
                        recorder.FillRect(box, Colors.Green);
                    }
                }),
                recorder =>
                {
                    Draw(recorder, new BlurFilter(10), static recorder => recorder.FillRoundedRect(new RoundedRectF64(Rect(5, 5, 100, 100), 50), Colors.Black));
                    recorder.FillRoundedRect(new RoundedRectF64(box, 50), Colors.Green);
                }),
            new("filters-drop-shadow-003",
                static recorder => Draw(recorder, new DropShadowFilter(new(1000, 1000), 0, Colors.Green), static recorder => recorder.FillRect(Rect(-1000, -1000, 300, 300), Colors.Red)),
                static recorder => recorder.FillRect(Rect(0, 0, 300, 300), Colors.Green)),
            new("drop-shadow-clipped-001",
                recorder =>
                {
                    using (recorder.Clip(box))
                    {
                        Draw(recorder, new DropShadowFilter(new(-105, 0), 0, Colors.Green), static recorder => recorder.FillRect(Rect(105, 0, 50, 50), Colors.Red));
                    }
                },
                static recorder => recorder.FillRect(Rect(0, 0, 50, 50), Colors.Green)),
            new("drop-shadow-scale, at half of its size",
                static recorder =>
                {
                    using (recorder.Layer(new() { Filter = new DropShadowFilter(new(30, 10), 8, Colors.Blue) }, Matrix3x2F64.CreateScale(5, 5) * Matrix3x2F64.CreateTranslation(10, 100)))
                    {
                        recorder.FillRect(Rect(0, 0, 20, 20), Colors.Green);
                    }
                },
                static recorder =>
                {
                    Draw(recorder, new BlurFilter(40), static recorder => recorder.FillRect(Rect(160, 150, 100, 100), Colors.Blue));
                    recorder.FillRect(Rect(10, 100, 100, 100), Colors.Green);
                }),
            new("svg-shorthand-drop-shadow-001",
                recorder =>
                {
                    recorder.FillRect(box, Colors.Red);
                    Draw(recorder, new DropShadowFilter(new(50, 0), 0, Colors.Green), static recorder => recorder.FillRect(Rect(0, 0, 50, 100), Colors.Green));
                },
                recorder => recorder.FillRect(box, Colors.Green)),
            new("svg-filter-vs-clip-path",
                recorder =>
                {
                    using (recorder.Clip(box))
                    {
                        Draw(recorder, new BlurFilter(40), recorder => recorder.FillRect(box, Colors.Red));
                    }
                    recorder.FillRect(box, Colors.Green);
                },
                recorder => recorder.FillRect(box, Colors.Green)),
            new("svg-filter-vs-mask",
                recorder =>
                {
                    using (recorder.Layer(1))
                    {
                        Draw(recorder, new BlurFilter(40), recorder => recorder.FillRect(box, Colors.Red));
                        using (recorder.Layer(new() { BlendMode = BlendMode.DestinationIn }))
                        {
                            recorder.FillRect(box, Colors.White);
                        }
                    }
                    recorder.FillRect(box, Colors.Green);
                },
                recorder => recorder.FillRect(box, Colors.Green)),

            // Neighbors
            new("morphology-mirrored",
                recorder =>
                {
                    recorder.FillRect(box, Colors.Red);
                    var dilate = new LayerOptions { Filter = new MorphologyFilter(new(10, 10)) { IsDilation = true } };
                    using (recorder.Layer(dilate, Matrix3x2F64.CreateScale(1, -1) * Matrix3x2F64.CreateTranslation(0, 50)))
                    {
                        recorder.FillRect(Rect(10, 10, 80, 30), Colors.Green);
                    }
                    using (recorder.Layer(dilate, Matrix3x2F64.CreateScale(-1, 1) * Matrix3x2F64.CreateTranslation(100, 0)))
                    {
                        recorder.FillRect(Rect(10, 60, 80, 30), Colors.Green);
                    }
                },
                recorder => recorder.FillRect(box, Colors.Green)),
            new("feconvolve-divisor",
                recorder => DrawWithDivisor(recorder, 0),
                recorder => DrawWithDivisor(recorder, 9)),
            new("feconvolve-region-001",
                static recorder =>
                {
                    recorder.FillRect(Rect(0, 0, PageSize, PageSize), Colors.LightGreen);
                    var region = Rect(50, 50, 200, 200);
                    Draw(recorder, CreateMean(0.5, region, LayerFilter.Source), static recorder => recorder.FillRect(Rect(100, 100, 100, 100), Colors.Blue));
                },
                DrawConvolvedSquare, Steps: 90, Count: 800), // The pixels on both sides of the edges of the square are between its color and the other one
            new("feconvolve-region-002",
                static recorder =>
                {
                    recorder.FillRect(Rect(0, 0, PageSize, PageSize), Colors.LightGreen);
                    var region = Rect(50, 50, 200, 200);
                    var flood = new FloodFilter(Colors.Blue) { Region = Rect(100, 100, 100, 100) };
                    Draw(recorder, CreateMean(0.5, region, flood), static recorder => recorder.FillRect(Rect(1, 1, 1, 1), Colors.Black));
                },
                DrawConvolvedSquare, Steps: 90, Count: 800),
            new("fedisplacementmap-non-uniform-transform-001",
                recorder =>
                {
                    recorder.FillRect(Rect(100, 100, 100, 100), Colors.Red);
                    var move = new DisplacementFilter(new FloodFilter(Colors.Yellow), 100) { ChannelX = ColorChannel.Red, ChannelY = ColorChannel.Green, Region = Rect(0, 0, 200, 200) };
                    using (recorder.Layer(new() { Filter = move }, Matrix3x2F64.CreateScale(4, 2)))
                    {
                        recorder.FillRect(Rect(75, 100, 25, 50), Colors.Green);
                    }
                },
                static recorder => recorder.FillRect(Rect(100, 100, 100, 100), Colors.Green)),
            new("effect-reference-displacement-negative-scale-001",
                static recorder =>
                {
                    var move = new DisplacementFilter(new FloodFilter(Colors.Black), -40) { ChannelX = ColorChannel.Red, ChannelY = ColorChannel.Red, Region = Rect(0, 0, 120, 120) };
                    Draw(recorder, move, static recorder => recorder.FillRect(Rect(20, 20, 100, 100), Colors.Green));
                },
                recorder => recorder.FillRect(box, Colors.Green)),

            // Light
            new("fespecularlighting-alpha-max-component",
                recorder => DrawShine(recorder, box, Colors.Red, Colors.Lime, 1),
                recorder => recorder.FillRect(box, Colors.Lime)),
            new("fespecularlighting-lighting-color-black",
                recorder => DrawShine(recorder, box, Colors.Green, Colors.Black, 1),
                recorder => recorder.FillRect(box, Colors.Green)),
            new("fespecularlighting-specularconstant-zero",
                recorder => DrawShine(recorder, box, Colors.Green, Colors.White, 0),
                recorder => recorder.FillRect(box, Colors.Green)),
            new("fespecularlighting-specularconstant-clamped, fespecularlighting-white-highlight-opaque",
                static recorder =>
                {
                    recorder.FillRect(Rect(0, 0, 240, 120), Colors.Gray);
                    DrawShine(recorder, Rect(10, 10, 100, 100), Colors.Red, Colors.White, 2);
                    DrawShine(recorder, Rect(130, 10, 100, 100), Colors.Red, Colors.White, 1);
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(0, 0, 240, 120), Colors.Gray);
                    recorder.FillRect(Rect(10, 10, 100, 100), Colors.White);
                    recorder.FillRect(Rect(130, 10, 100, 100), Colors.White);
                }),
            new("lighting-region",
                static recorder =>
                {
                    recorder.FillRect(Rect(100, 100, 100, 100), Colors.LightGreen);
                    var light = new DiffuseLightFilter(LightSource.CreateDistant(0, 30)) { Region = Rect(125, 125, 50, 50), BlendSpace = BlendSpace.Linear };
                    Draw(recorder, light, static recorder => recorder.FillRect(Rect(100, 100, 100, 100), Colors.Black));
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(100, 100, 100, 100), Colors.LightGreen);
                    recorder.FillRect(Rect(125, 125, 50, 50), Color.FromSrgb(188, 188, 188));
                }),
            new("azimuth-and-elevation",
                static recorder => DrawLight(recorder, LightSource.CreateDistant(-45, 390)),
                static recorder => DrawLight(recorder, LightSource.CreateDistant(315, 30))),
            new("limiting-cone-angle",
                static recorder => DrawLight(recorder, LightSource.CreateSpot(new(150, 100), 30, new(150, 150), 0, 1, -45)),
                static recorder => DrawLight(recorder, LightSource.CreateSpot(new(150, 100), 30, new(150, 150), 0, 1, 45))),

            // Noise
            new("empty-element-with-filter",
                static recorder => Draw(recorder, new NoiseFilter(new(0.05, 0.05)) { OctaveCount = 2, Region = Rect(-6, 1, 192, 108) }, static recorder => recorder.FillRect(Rect(10, 10, 160, 90), Colors.Red)),
                static recorder => Draw(recorder, new NoiseFilter(new(0.05, 0.05)) { OctaveCount = 2, Region = Rect(-6, 1, 192, 108) }, static _ => { })),
            new("feturbulence-seed-negative, feturbulence-seed-zero",
                static recorder => DrawNoise(recorder, -1, -2, 0),
                static recorder => DrawNoise(recorder, 2, 3, 1)),
            new("feturbulence-seed-clamped, with the largest number of this library",
                static recorder => DrawNoise(recorder, int.MaxValue),
                static recorder => DrawNoise(recorder, int.MaxValue - 1)),

            // Images, which are pictures here
            new("feimage-subregion-beyond-filter-region",
                recorder =>
                {
                    recorder.FillRect(box, Colors.Red);
                    var image = CreatePicture(static recorder =>
                    {
                        recorder.FillRect(Rect(-100, -100, 300, 300), Colors.Red);
                        recorder.FillRect(Rect(0, 0, 100, 100), Colors.Green);
                    });
                    Draw(recorder, new PictureFilter(image) { Region = box }, recorder => recorder.FillRect(box, Colors.Black));
                },
                recorder => recorder.FillRect(box, Colors.Green)),
            new("feimage-huge-subregion",
                recorder =>
                {
                    recorder.FillRect(box, Colors.Red);
                    var image = CreatePicture(static recorder => recorder.FillRect(Rect(-200_000, -200_000, 400_000, 400_000), Colors.Green));
                    Draw(recorder, new PictureFilter(image) { Region = box }, recorder => recorder.FillRect(box, Colors.Black));
                },
                recorder => recorder.FillRect(box, Colors.Green)),
            new("feimage-svg-resolution",
                recorder =>
                {
                    recorder.FillRect(Rect(0, 0, 50, 100), Colors.Green);
                    recorder.FillRect(Rect(50, 0, 50, 100), Colors.Red);
                    var small = CreatePicture(static recorder => recorder.FillRect(Rect(1, 0, 1, 2), Colors.Green));
                    var image = CreatePicture(recorder => recorder.Draw(small, Matrix3x2F64.CreateScale(50, 50)));
                    Draw(recorder, new PictureFilter(image) { Region = box }, recorder => recorder.FillRect(box, Colors.Black));
                },
                recorder => recorder.FillRect(box, Colors.Green)),
        ];
        return cases;

        static void DrawShine(PictureRecorder recorder, RectF64 rect, Color below, Color color, double strength)
        {
            recorder.FillRect(rect, below);
            var light = new SpecularLightFilter(LightSource.CreateDistant(0, 90)) { Color = color, Strength = strength, Input = new CropFilter(rect), Region = rect, BlendSpace = BlendSpace.Linear };
            Draw(recorder, light, recorder => recorder.FillRect(rect, Colors.Black));
        }

        void DrawWithDivisor(PictureRecorder recorder, double divisor)
        {
            recorder.FillRect(box, Colors.Red);
            var mean = new ConvolutionFilter(3, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1) { Divisor = divisor, Bias = 0.5, Input = new CropFilter(box), Region = box, BlendSpace = BlendSpace.Linear };
            Draw(recorder, mean, recorder => recorder.FillRect(box, Colors.Lime));
        }
    }

    private static List<Case> CreateBackdropCases()
    {
        var invert = new ColorMatrixFilter(ColorMatrix.CreateInversion(1));
        var whole = Rect(0, 0, PageSize, PageSize);
        return
        [
            new("backdrop-filter-basic",
                recorder =>
                {
                    recorder.FillRect(Rect(10, 100, 100, 100), Colors.Green);
                    DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(60, 150, 100, 100) });
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(10, 100, 100, 100), Colors.Green);
                    recorder.FillRect(Rect(60, 150, 100, 100), Colors.Black);
                    recorder.FillRect(Rect(60, 150, 50, 50), Color.FromSrgb(0xff, 0x7f, 0xff));
                }),
            new("backdrop-filter-basic-opacity, backdrop-filter-plus-opacity",
                recorder =>
                {
                    recorder.FillRect(Rect(60, 100, 100, 100), Colors.Green);
                    DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(10, 50, 200, 200), Opacity = 0 });
                },
                static recorder => recorder.FillRect(Rect(60, 100, 100, 100), Colors.Green)),
            new("backdrop-filter-basic-opacity-2",
                recorder =>
                {
                    recorder.FillRect(Rect(10, 100, 100, 100), Colors.Green);
                    DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(10, 100, 100, 100), Opacity = 0.5 });
                },
                static recorder => recorder.FillRect(Rect(10, 100, 100, 100), Colors.Gray)),
            new("backdrop-filter-svg",
                static recorder =>
                {
                    recorder.FillRect(Rect(60, 100, 100, 100), Colors.Fuchsia);
                    var line = ColorCurve.CreateTable(1, 0);
                    DrawLayer(recorder, new() { BackdropFilter = new ColorCurveFilter { Red = line, Green = line, Blue = line }, BackdropArea = Rect(60, 100, 100, 100) });
                },
                static recorder => recorder.FillRect(Rect(60, 100, 100, 100), Colors.Lime)),
            new("backdrop-filters-brightness",
                static recorder => DrawWithSquares(recorder, new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)), Colors.Blue),
                static recorder => DrawSquares(recorder, 0.5f, new(0, 0, 0.5f))),
            new("backdrop-filters-contrast",
                static recorder => DrawWithSquares(recorder, new ColorMatrixFilter(ColorMatrix.CreateContrast(0.5)), Colors.Black),
                static recorder => DrawSquares(recorder, 0.75f, new(0.25f))),
            new("backdrop-filters-invert",
                static recorder => DrawWithSquares(recorder, new ColorMatrixFilter(ColorMatrix.CreateInversion(0.5)), Colors.Black),
                static recorder => DrawSquares(recorder, 0.5f, new(0.5f))),
            new("backdrop-filter-with-mix-blend-mode-same-element",
                recorder => DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(0, 0, 100, 100), BlendMode = BlendMode.Darken }),
                static recorder => recorder.FillRect(Rect(0, 0, 100, 100), Colors.Black)),

            // Blurs. The function `simulateBackdropBlur` of the suite repeats what is below the area, mirrored, and blurs all of it.
            new("backdrop-filter-basic-blur",
                static recorder =>
                {
                    recorder.FillRect(Rect(100, 100, 200, 200), Colors.Red);
                    DrawGlass(recorder, Rect(200, 50, 152, 102), 1, Colors.Blue.WithAlpha(127 / 255.0));
                    DrawGlass(recorder, Rect(200, 250, 152, 102), 1, null);
                    DrawGlass(recorder, Rect(0, 150, 152, 102), 0.6, null);
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(100, 100, 200, 200), Colors.Red);
                    Simulate(recorder, Rect(200, 50, 152, 102), 1, Colors.Blue.WithAlpha(127 / 255.0));
                    Simulate(recorder, Rect(200, 250, 152, 102), 1, null);
                    Simulate(recorder, Rect(0, 150, 152, 102), 0.6, null);

                    static void Simulate(PictureRecorder recorder, RectF64 area, double opacity, Color? fill)
                    {
                        using (recorder.Layer(opacity))
                        {
                            DrawMirrored(recorder, area, 10, static recorder => recorder.FillRect(Rect(100, 100, 200, 200), Colors.Red));
                            DrawBox(recorder, area, fill);
                        }
                    }
                }),
            new("backdrop-filter-edge-clipping-2",
                static recorder =>
                {
                    DrawAroundEdges(recorder);
                    recorder.FillRect(Rect(5, 245, 90, 5), Colors.Red);
                    DrawLayer(recorder, new() { BackdropFilter = CreateBlur(10), BackdropArea = Rect(0, 150, 100, 100) });
                },
                static recorder =>
                {
                    DrawAroundEdges(recorder);
                    DrawMirrored(recorder, Rect(0, 150, 100, 100), 10, static recorder => recorder.FillRect(Rect(5, 245, 90, 5), Colors.Red));
                }),
            new("backdrop-filter-edge-mirror",
                static recorder =>
                {
                    recorder.StrokeRect(Rect(8.5, 8.5, 99, 99), new Stroke(1), Colors.Blue);
                    DrawLayer(recorder, new() { BackdropFilter = CreateBlur(10), BackdropArea = Rect(8, 8, 100, 100) });
                },
                static recorder => DrawMirrored(recorder, Rect(8, 8, 100, 100), 10, static recorder => recorder.StrokeRect(Rect(8.5, 8.5, 99, 99), new Stroke(1), Colors.Blue))),
            new("backdrop-filter-edge-pixels-2",
                static recorder =>
                {
                    DrawTurnedSquare(recorder);
                    DrawLayer(recorder, new() { BackdropFilter = CreateBlur(20), BackdropArea = Rect(0, 0, 100, 200) });
                },
                static recorder =>
                {
                    DrawTurnedSquare(recorder);
                    DrawMirrored(recorder, Rect(0, 0, 100, 200), 20, DrawTurnedSquare);
                }),
            new("backdrop-filter-edge-pixels",
                static recorder => DrawLayer(recorder, new() { BackdropFilter = CreateBlur(30), BackdropArea = Rect(0, 0, 102, 102) }, static recorder => DrawBox(recorder, Rect(0, 0, 102, 102), null)),
                static recorder => DrawBox(recorder, Rect(0, 0, 102, 102), null)),
            new("backdrop-filter-edge-clipping",
                static recorder =>
                {
                    DrawAroundEdges(recorder);
                    DrawLayer(recorder, new() { BackdropFilter = CreateBlur(20), BackdropArea = Rect(0, 150, 100, 100) }, DrawChildren);
                },
                static recorder =>
                {
                    DrawAroundEdges(recorder);
                    DrawChildren(recorder);
                }),
            new("backdrop-filter-paint-order",
                static recorder =>
                {
                    DrawLayer(recorder, new() { BackdropFilter = CreateBlur(20), BackdropArea = Rect(0, 150, 100, 100) }, static recorder => DrawBox(recorder, Rect(0, 150, 100, 100), null));
                    DrawAroundEdges(recorder);
                },
                static recorder =>
                {
                    DrawBox(recorder, Rect(0, 150, 100, 100), null);
                    DrawAroundEdges(recorder);
                }),

            // Shapes
            new("backdrop-filter-clip-rect-2",
                recorder => DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = new RoundedRectF64(Rect(0, 0, 100, 100), 10, 20, 30, 40) }),
                static recorder => recorder.FillRoundedRect(new RoundedRectF64(Rect(0, 0, 100, 100), 10, 20, 30, 40), Colors.Black)),
            new("backdrop-filter-clip-rounded-clip",
                recorder =>
                {
                    using (recorder.Clip(new RoundedRectF64(Rect(0, 0, 300, 200), 80)))
                    {
                        using (recorder.Clip(Rect(0, 0, 300, 100)))
                        {
                            recorder.FillRect(Rect(0, 0, 10, 10), Colors.Cyan);
                            recorder.FillRect(Rect(100, 0, 100, 100), Colors.Magenta);
                            DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(100, 0, 100, 1000) });
                        }
                        recorder.FillRect(Rect(100, 100, 100, 100), Colors.Lime);
                    }
                    recorder.FillRect(Rect(100, 200, 100, 100), Colors.Lime);
                },
                static recorder => recorder.FillRect(Rect(100, 0, 100, 300), Colors.Lime)),
            new("backdrop-filter-opacity-rounded-clip",
                static recorder =>
                {
                    using (recorder.Clip(new RoundedRectF64(Rect(0, 0, 300, 200), 80)))
                    {
                        recorder.FillRect(Rect(0, 0, 10, 10), Colors.Cyan);
                        recorder.FillRect(Rect(100, 0, 100, 100), Colors.Green);
                        DrawLayer(recorder, new() { BackdropFilter = CreateBlur(3), BackdropArea = Rect(100, 0, 100, 1000), Opacity = 0 });
                    }
                },
                static recorder => recorder.FillRect(Rect(100, 0, 100, 100), Colors.Green)),
            new("backdrop-filter-nested-border-radius-clip",
                recorder =>
                {
                    using (recorder.Clip(new RoundedRectF64(Rect(0, 0, 220, 120), 10)))
                    {
                        recorder.FillRect(Rect(0, 0, 220, 120), Color.FromSrgb(0x66, 0xcc, 0xff));
                        using (recorder.Clip(new RoundedRectF64(Rect(10, 10, 200, 100), 25)))
                        {
                            recorder.FillRect(Rect(10, 10, 200, 100), Color.FromSrgb(255, 127, 255));
                            DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(10, 10, 200, 100) });
                        }
                    }
                },
                static recorder =>
                {
                    recorder.FillRoundedRect(new RoundedRectF64(Rect(0, 0, 220, 120), 10), Color.FromSrgb(0x66, 0xcc, 0xff));
                    recorder.FillRoundedRect(new RoundedRectF64(Rect(10, 10, 200, 100), 25), Colors.Green);
                }, Steps: 100, Count: 200), // At the round edge, the box and what changes it are each cut for themselves
            new("backdrop-filter-plus-mask",
                recorder =>
                {
                    using (recorder.Clip(CreateHeart(), CreateSquareMatrix()))
                    {
                        DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(50, 100, 200, 200) });
                    }
                },
                static recorder => recorder.Fill(CreateHeart(), Colors.Black, CreateSquareMatrix())),

            // Groups
            new("backdrop-filter-isolation-isolate",
                recorder =>
                {
                    recorder.FillRect(Rect(10, 110, 100, 100), Colors.Green);
                    using (recorder.Layer(new() { IsOpenToBackdrops = true }))
                    {
                        recorder.FillRect(Rect(130, 110, 100, 100), Colors.Green);
                        var area = Rect(40, 140, 160, 160);
                        DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = area }, recorder => recorder.FillRect(area, Color.FromSrgb(0xff, 0xff, 0, 0x88)));
                    }
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(10, 110, 100, 100), Colors.Green);
                    recorder.FillRect(Rect(130, 110, 100, 100), Colors.Green);
                    recorder.FillRect(Rect(40, 140, 160, 160), Color.FromSrgb(0x88, 0x88, 0));
                    recorder.FillRect(Rect(40, 140, 70, 70), Color.FromSrgb(0xff, 0xc3, 0x77));
                    recorder.FillRect(Rect(130, 140, 70, 70), Color.FromSrgb(0xff, 0xc3, 0x77));
                }),
            new("backdrop-filter-over-earlier-backdrop-filter",
                recorder =>
                {
                    recorder.FillRect(Rect(0, 0, 200, 400), Colors.Red);
                    recorder.FillRect(Rect(200, 0, 200, 400), Colors.Blue);
                    DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = whole });
                    DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(100, 50, 200, 200) });
                    DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(200, 150, 150, 200) });
                },
                static recorder =>
                {
                    recorder.FillRect(Rect(0, 0, 200, 400), Colors.Cyan);
                    recorder.FillRect(Rect(200, 0, 200, 400), Colors.Yellow);
                    recorder.FillRect(Rect(100, 50, 100, 200), Colors.Red);
                    recorder.FillRect(Rect(200, 50, 100, 200), Colors.Blue);
                    recorder.FillRect(Rect(200, 150, 150, 200), Colors.Blue);
                    recorder.FillRect(Rect(200, 150, 100, 100), Colors.Yellow);
                }),
            new("backdrop-filter-plus-filter",
                recorder =>
                {
                    recorder.FillRect(Rect(10, 50, 100, 100), Colors.Green);
                    DrawLayer(recorder, new() { BackdropFilter = CreateBlur(10), BackdropArea = Rect(60, 110, 100, 100), Filter = invert }, DrawPaleSquare);
                },
                recorder =>
                {
                    recorder.FillRect(Rect(10, 50, 100, 100), Colors.Green);
                    DrawLayer(recorder, new() { BackdropFilter = CreateBlur(10), BackdropArea = Rect(60, 110, 100, 100) }, DrawPaleSquare);
                    DrawLayer(recorder, new() { BackdropFilter = invert, BackdropArea = Rect(60, 110, 100, 100) });
                }),
            new("backdrop-filter-plus-filter-2",
                static recorder =>
                {
                    using (recorder.Layer(new() { Filter = new BlurFilter(10) }))
                    {
                        DrawLayer(recorder, new() { BackdropFilter = CreateBlur(5), BackdropArea = Rect(0, 0, 160, 160) }, static recorder => recorder.FillRect(Rect(0, 0, 160, 160), Colors.Lime.WithAlpha(0.3)));
                    }
                },
                static recorder => Draw(recorder, new BlurFilter(10), static recorder => recorder.FillRect(Rect(0, 0, 160, 160), Colors.Lime.WithAlpha(0.3)))),
        ];
    }

    private static void Check(PainterKind kind, List<Case> cases)
    {
        using var painter = new TestPainter(kind, PageSize, PageSize);
        var problems = new List<string>();
        foreach (var item in cases)
        {
            var actual = painter.Draw(recorder => DrawPage(recorder, item.Draw), s_page);
            Assert.IsTrue(painter.Result.IsComplete, item.Name);
            var expected = painter.Draw(recorder => DrawPage(recorder, item.Expect), s_page);
            var (count, worst, place) = (0, 0, 0);
            for (var i = 0; i < actual.Length; i++)
            {
                var difference = GetDifference(actual[i], expected[i]);
                count += difference > 1 ? 1 : 0;
                (worst, place) = difference > worst ? (difference, i) : (worst, place);
            }
            if (count > item.Count || worst > item.Steps)
            {
                problems.Add($"{item.Name}: {count} pixels differ, by up to {worst} steps: {place % PageSize}, {place / PageSize} is {GetColor(actual[place])} instead of {GetColor(expected[place])}");
            }
        }
        Assert.AreEqual("", string.Join(Environment.NewLine, problems));

        // A backdrop shows the white of the page. It does not see RenderOptions.Background.
        static void DrawPage(PictureRecorder recorder, Action<PictureRecorder> content)
        {
            recorder.FillRect(Rect(0, 0, PageSize, PageSize), Colors.White);
            content(recorder);
        }
    }

    // The largest difference of a channel, as in the notes of the suite about pictures that are not exact.
    private static int GetDifference(Vector4 actual, Vector4 expected)
    {
        var (first, second) = (GetColor(actual), GetColor(expected));
        return Math.Max(Math.Max(Math.Abs(first.R - second.R), Math.Abs(first.G - second.G)), Math.Max(Math.Abs(first.B - second.B), Math.Abs(first.A - second.A)));
    }

    private static ColorRgba8 GetColor(Vector4 pixel) => (ColorRgba8)Color.FromPremultiplied(pixel);

    private static RectF64 Rect(double left, double top, double width, double height) => new(new PointF64(left, top), new SizeF64(width, height));

    private static void Draw(PictureRecorder recorder, LayerFilter filter, Action<PictureRecorder> content)
    {
        using (recorder.Layer(new() { Filter = filter }))
        {
            content(recorder);
        }
    }

    private static void DrawLayer(PictureRecorder recorder, LayerOptions options, Action<PictureRecorder>? content = null)
    {
        using (recorder.Layer(options))
        {
            content?.Invoke(recorder);
        }
    }

    private static Picture CreatePicture(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    // The blur() of a backdrop-filter.
    private static BlurFilter CreateBlur(double deviation) => new(2 * deviation) { Edges = ImageTile.Mirror };

    // What the page shows in an area, blurred without anything of what is beside it: the page is there again and again, mirrored.
    private static void DrawMirrored(PictureRecorder recorder, RectF64 area, double deviation, Action<PictureRecorder> page)
    {
        var below = CreatePicture(recorder =>
        {
            using (recorder.Clip(area))
            {
                recorder.FillRect(area, Colors.White);
                page(recorder);
            }
        });
        using (recorder.Clip(area))
        {
            Draw(recorder, new BlurFilter(2 * deviation), recorder =>
            {
                for (var i = -1; i <= 1; i++)
                {
                    for (var j = -1; j <= 1; j++)
                    {
                        // The picture beside an edge is the one that this edge mirrors.
                        var x = i == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateScale(-1, 1) * Matrix3x2F64.CreateTranslation(2 * (i < 0 ? area.Left : area.Right), 0);
                        var y = j == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateScale(1, -1) * Matrix3x2F64.CreateTranslation(0, 2 * (j < 0 ? area.Top : area.Bottom));
                        recorder.Draw(below, x * y);
                    }
                }
            });
        }
    }

    private static void DrawBlueLines(PictureRecorder recorder)
    {
        var stroke = new Stroke(4);
        recorder.StrokeRect(Rect(0, 0, 200, 200), stroke, Colors.Blue);
        recorder.StrokeLine(new(0, 0), new(200, 200), stroke, Colors.Blue);
        recorder.StrokeLine(new(200, 0), new(0, 200), stroke, Colors.Blue);
    }

    private static void DrawGradient(PictureRecorder recorder)
        => recorder.FillRect(Rect(10, 10, 200, 200), new LinearGradient(new(10, 0), new(210, 0), Colors.White, Colors.Blue) { Interpolation = ColorSpace.EncodedSrgb });

    // repeating-linear-gradient() with 45deg and 315deg in a square of 20 units.
    private static void DrawStripes(PictureRecorder recorder, Color color)
    {
        color = color.WithAlpha(0.5);
        var length = 10 / Math.Sqrt(2);
        GradientStop[] stops = [new(0, color), new(0.5, color), new(0.5, color.WithAlpha(0)), new(1, color.WithAlpha(0))];
        recorder.FillRect(Rect(0, 0, 20, 20), new LinearGradient(new(20, 20), new(20 - length, 20 - length), stops) { Interpolation = ColorSpace.EncodedSrgb, Spread = GradientSpread.Repeat });
        recorder.FillRect(Rect(0, 0, 20, 20), new LinearGradient(new(0, 20), new(length, 20 - length), stops) { Interpolation = ColorSpace.EncodedSrgb, Spread = GradientSpread.Repeat });
    }

    // Both numbers of a blur, only the ones that are the same, or one of them.
    private static void DrawFourTimes(PictureRecorder recorder, double none, Func<SizeF64, LayerFilter> createFilter)
    {
        SizeF64[] blurs = [new(none, none), new(none, none), new(2, none), new(none, 2)];
        for (var i = 0; i < blurs.Length; i++)
        {
            Draw(recorder, createFilter(blurs[i]), recorder => recorder.FillRect(Rect(50, 20 + 20 * i, 10, 10), Colors.Green));
        }
    }

    private static ConvolutionFilter CreateMean(double bias, RectF64 region, LayerFilter input)
        => new(3, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1) { Bias = bias, Input = new CropFilter(region) { Input = input }, Region = region, BlendSpace = BlendSpace.Linear };

    private static void DrawConvolvedSquare(PictureRecorder recorder)
    {
        // The bias alone is half of white. In the square, it is added to the red and the green.
        recorder.FillRect(Rect(0, 0, PageSize, PageSize), Colors.LightGreen);
        recorder.FillRect(Rect(50, 50, 200, 200), Colors.White.WithAlpha(0.5));
        recorder.FillRect(Rect(100, 100, 100, 100), Color.FromSrgb(188, 188, 255));
    }

    private static void DrawLight(PictureRecorder recorder, LightSource light)
    {
        var region = Rect(90, 90, 120, 120);
        Draw(recorder, new DiffuseLightFilter(light) { Input = new CropFilter(region), Region = region, BlendSpace = BlendSpace.Linear }, static recorder => recorder.FillRect(Rect(100, 100, 100, 100), Colors.Black));
    }

    private static void DrawNoise(PictureRecorder recorder, params ReadOnlySpan<int> seeds)
    {
        for (var i = 0; i < seeds.Length; i++)
        {
            var region = Rect(110 * i, 0, 100, 100);
            Draw(recorder, new NoiseFilter(new(0.05, 0.05)) { OctaveCount = 2, Seed = seeds[i], Region = region, BlendSpace = BlendSpace.Linear }, static _ => { });
        }
    }

    // An element with a border of one pixel, without or with a background.
    private static void DrawBox(PictureRecorder recorder, RectF64 rect, Color? fill)
    {
        if (fill is { } color)
        {
            recorder.FillRect(rect, color);
        }
        recorder.StrokeRect(new(rect.Left + 0.5, rect.Top + 0.5, rect.Right - 0.5, rect.Bottom - 0.5), new Stroke(1), Colors.Blue);
    }

    private static void DrawGlass(PictureRecorder recorder, RectF64 rect, double opacity, Color? fill)
        => DrawLayer(recorder, new() { BackdropFilter = CreateBlur(10), BackdropArea = rect, Opacity = opacity }, recorder => DrawBox(recorder, rect, fill));

    // Green boxes that touch the area of a backdrop, whose square is 0, 150, 100, 100.
    private static void DrawAroundEdges(PictureRecorder recorder)
    {
        recorder.FillRect(Rect(0, 100, 160, 50), Colors.Green);
        recorder.FillRect(Rect(102, 130, 58, 150), Colors.Green);
        recorder.FillRect(Rect(0, 250, 160, 60), Colors.Green);
    }

    // The children of the element with the backdrop, beside all of its edges.
    private static void DrawChildren(PictureRecorder recorder)
    {
        DrawBox(recorder, Rect(0, 150, 100, 100), null);
        recorder.FillRect(Rect(35, 119, 30, 30), Colors.Green);
        recorder.FillRect(Rect(35, 251, 30, 30), Colors.Green);
        recorder.FillRect(Rect(101, 185, 30, 30), Colors.Green);
        recorder.FillRect(Rect(-31, 185, 30, 30), Colors.Green);
    }

    private static void DrawTurnedSquare(PictureRecorder recorder)
        => recorder.FillRect(Rect(-50, -50, 100, 100), Colors.Red, Matrix3x2F64.CreateRotation(double.DegreesToRadians(30)) * Matrix3x2F64.CreateTranslation(80, 70));

    private static void DrawPaleSquare(PictureRecorder recorder) => recorder.FillRect(Rect(60, 110, 100, 100), Color.FromSrgb(0, 0xff, 0, 0x55));

    private static void DrawWithSquares(PictureRecorder recorder, LayerFilter filter, Color color)
    {
        recorder.FillRect(Rect(100, 100, 100, 100), color);
        DrawLayer(recorder, new() { BackdropFilter = filter, BackdropArea = Rect(50, 50, 200, 200) }, static recorder => recorder.FillRect(Rect(125, 125, 50, 50), Colors.Green));
    }

    private static void DrawSquares(PictureRecorder recorder, float page, Vector3 square)
    {
        recorder.FillRect(Rect(50, 50, 200, 200), Color.FromEncodedSrgb(page, page, page));
        recorder.FillRect(Rect(100, 100, 100, 100), Color.FromEncodedSrgb(square.X, square.Y, square.Z));
        recorder.FillRect(Rect(125, 125, 50, 50), Colors.Green);
    }

    private static GeometryPath CreateHeart()
        => new PathBuilder().MoveTo(new(0.5, 1)).CubicTo(new(0.5, 1), new(0, 0.7), new(0, 0.3))
            .ArcTo(new(0.25, 0.25), 1, ArcSize.Large, SweepDirection.Clockwise, new(0.5, 0.3)).ArcTo(new(0.25, 0.25), 1, ArcSize.Large, SweepDirection.Clockwise, new(1, 0.3))
            .CubicTo(new(1, 0.7), new(0.5, 1), new(0.5, 1)).Close().Build();

    private static Matrix3x2F64 CreateSquareMatrix() => Matrix3x2F64.CreateScale(200, 200) * Matrix3x2F64.CreateTranslation(50, 100);

    /// <summary>A file of the suite: what it draws, and what it has to look like. As in the suite, some pixels may differ by a few of the 255 steps.</summary>
    private sealed record Case(string Name, Action<PictureRecorder> Draw, Action<PictureRecorder> Expect, int Steps = 1, int Count = 0);
}
