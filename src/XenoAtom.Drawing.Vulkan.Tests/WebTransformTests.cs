// The cases in this file are the ones of files of web-platform-tests, https://github.com/web-platform-tests/wpt, css/css-transforms, at commit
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

/// <summary>3D transforms, perspective, backface visibility and preserve-3d spaces, as the files of web-platform-tests for CSS Transforms Level 2 use them. The page is white, and the pictures are compared with 8 bits.</summary>
[TestClass]
public sealed class WebTransformTests
{
    private const int DefaultPageSize = 400;

    private static readonly RenderOptions s_page = new() { BlendSpace = BlendSpace.EncodedSrgb };

    private static readonly PlaneOptions s_backHidden = new() { IsBackHidden = true };

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void SortingAndIntersection_LookAsInABrowser(PainterKind kind) => Check(kind, CreateSortingCases());

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void Preserve3dAndFlattening_LookAsInABrowser(PainterKind kind) => Check(kind, CreatePreserve3dCases());

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void PerspectiveAndZeroW_LookAsInABrowser(PainterKind kind) => Check(kind, CreatePerspectiveCases());

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void BackfaceVisibility_LookAsInABrowser(PainterKind kind) => Check(kind, CreateBackfaceCases());

    /// <summary>
    /// Documents the intentional divergence on <c>transform3d-backface-visibility-007</c> (<c>scaleZ(-1)</c>).
    /// CSS Transforms Level 2 §10 currently specifies <c>m33 &lt; 0</c> with an inline spec issue
    /// ("Backface-visibility cannot be tested by only looking at m33. See #917", w3c/csswg-drafts#917),
    /// because <c>m33</c> gives wrong answers under perspective. This library, like Chromium, WebKit, Skia
    /// and GPU face culling, tests projected screen-space orientation: <c>scaleZ(-1)</c> leaves a <c>z = 0</c>
    /// plane unchanged on screen, so its front still faces the viewer and <see cref="PlaneOptions.IsBackHidden"/>
    /// keeps it visible.
    /// </summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void BackfaceVisibility_ScaleZNegativeOne_KeepsFrontVisible(PainterKind kind)
    {
        var box = Rect(0, 0, 100, 100);
        Check(kind,
        [
            new("transform3d-backface-visibility-007 (projected orientation: stays visible)",
                recorder =>
                {
                    recorder.FillRect(box, Colors.Lime);
                    using (recorder.Plane(Matrix4x4F64.CreateScale(1, 1, -1), s_backHidden))
                    {
                        recorder.FillRect(box, Colors.Red);
                    }
                },
                recorder => recorder.FillRect(box, Colors.Red)),
        ]);
    }

    private static List<Case> CreateSortingCases()
    {
        var box = Rect(0, 0, 100, 100);
        List<Case> cases =
        [
            new("transform3d-sorting-001",
                recorder =>
                {
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Translate(0, 0, 10), r => r.FillRect(box, Colors.Lime));
                        DrawPlane(recorder, Translate(0, 0, -10), r => r.FillRect(box, Colors.Red));
                    }
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-sorting-002",
                recorder =>
                {
                    // Parent has height 200 (two 100px boxes in flow), rotated 180° around y = 100.
                    var parent = Around(0, 100, RotX(180));
                    using (recorder.Space())
                    {
                        // Both children sit at y = 100..200, z = +10 (coplanar), so recording order keeps lime on top.
                        DrawPlane(recorder, Translate(0, 100, 10) * parent, r => r.FillRect(box, Colors.Red));
                        DrawPlane(recorder, Translate(0, 100, 10) * parent, r => r.FillRect(box, Colors.Lime));
                    }
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-sorting-003",
                recorder =>
                {
                    // No Space (no preserve-3d): recording order wins over translateZ.
                    DrawPlane(recorder, Translate(0, 0, 10), r => r.FillRect(box, Colors.Red));
                    DrawPlane(recorder, Translate(0, 0, -10), r => r.FillRect(box, Colors.Lime));
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-sorting-004",
                recorder =>
                {
                    // Intermediate non-preserve-3d wrapper flattens its children into one flat layer.
                    using (recorder.Space())
                    using (recorder.Layer(default))
                    {
                        DrawPlane(recorder, Translate(0, 0, 10), r => r.FillRect(box, Colors.Red));
                        DrawPlane(recorder, Translate(0, 0, -10), r => r.FillRect(box, Colors.Lime));
                    }
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-sorting-005",
                recorder =>
                {
                    // Parent background and child share the 3D context: rotateX(180°) sends translateZ(10) to -10.
                    var parent = Around(50, 50, RotX(180));
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, parent, r => r.FillRect(box, Colors.Lime));
                        DrawPlane(recorder, Translate(0, 0, 10) * parent, r => r.FillRect(box, Colors.Red));
                    }
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-sorting-006",
                recorder =>
                {
                    // Shifted by (50, 50) so all four tilted tips stay inside the canvas without viewport clipping.
                    var shift = Translate(50, 50, 0);
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Around(50, 50, RotY(-45) * RotX(-45)) * shift, r => r.FillRect(box, Colors.Red));
                        DrawPlane(recorder, Around(50, 50, RotY(45) * RotX(-45)) * shift, r => r.FillRect(box, Colors.Green));
                    }
                },
                recorder =>
                {
                    // Reference from transform3d-sorting-006-ref.html: back halves first (with hidden 30px black bottom), front halves on top.
                    var shift = Translate(50, 50, 0);
                    var half = Rect(0, 0, 50, 100);
                    DrawPlane(recorder, Around(50, 50, RotY(45) * RotX(45)) * shift, static r =>
                    {
                        r.FillRect(Rect(0, 0, 50, 70), Colors.Red);
                        r.FillRect(Rect(0, 70, 50, 30), Colors.Black);
                    });
                    DrawPlane(recorder, Translate(50, 0, 0) * Around(50, 50, RotY(-45) * RotX(45)) * shift, static r =>
                    {
                        r.FillRect(Rect(0, 0, 50, 70), Colors.Green);
                        r.FillRect(Rect(0, 70, 50, 30), Colors.Black);
                    });
                    DrawPlane(recorder, Translate(50, 0, 0) * Around(50, 50, RotY(45) * RotX(45)) * shift, r => r.FillRect(half, Colors.Red));
                    DrawPlane(recorder, Around(50, 50, RotY(-45) * RotX(45)) * shift, r => r.FillRect(half, Colors.Green));
                }, Steps: 179, Count: 920),

            new("ttwf-css-3d-polygon-cycle",
                static recorder =>
                {
                    var container = Translate(100, 100, 0);
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Around(100, 25, RotY(20)) * container, static r => r.FillRect(Rect(0, 0, 200, 50), Colors.Red));
                        DrawPlane(recorder, Around(25, 100, RotX(20)) * container, static r => r.FillRect(Rect(0, 0, 50, 200), Colors.Green));
                        DrawPlane(recorder, Around(25, 100, RotX(-20) * Translate(50, -50, 0) * RotZ(45)) * container, static r => r.FillRect(Rect(0, 0, 50, 200), Colors.Blue));
                    }
                },
                static recorder =>
                {
                    // Exact six-piece stacking order from reference/ttwf-css-3d-polygon-cycle-ref.html.
                    var container = Translate(100, 100, 0);
                    var blueTransform = RotX(-20) * Translate(50, -50, 0) * RotZ(45);
                    DrawPlane(recorder, Around(25, 0, blueTransform) * Translate(0, 100, 0) * container, static r => r.FillRect(Rect(0, 0, 50, 100), Colors.Blue));
                    recorder.FillRect(Rect(100, 106, 50, 100), Colors.Green);
                    recorder.FillRect(Rect(106, 100, 100, 50), Colors.Red);
                    recorder.FillRect(Rect(194, 100, 100, 50), Colors.Red);
                    recorder.FillRect(Rect(100, 194, 50, 100), Colors.Green);
                    DrawPlane(recorder, Around(25, 100, blueTransform) * container, static r => r.FillRect(Rect(0, 0, 50, 100.5), Colors.Blue));
                }, Steps: 113, Count: 674),

            new("3d-rendering-context-and-z-ordering-001",
                recorder =>
                {
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Translate(20, 25, 75), static r => r.FillRect(Rect(0, 0, 15, 15), Colors.Red));
                    }
                    recorder.FillRect(box, Colors.Lime);
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("3d-rendering-context-and-z-ordering-002",
                recorder =>
                {
                    var persp = PerspectiveAt(700, 35, 40);
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Translate(20, 25, 75) * persp, static r => r.FillRect(Rect(0, 0, 15, 15), Colors.Red));
                    }
                    recorder.FillRect(box, Colors.Lime);
                },
                recorder => recorder.FillRect(box, Colors.Lime)),
        ];
        return cases;
    }

    private static List<Case> CreatePreserve3dCases()
    {
        var box = Rect(0, 0, 100, 100);
        List<Case> cases =
        [
            new("transform3d-preserve3d-001",
                static recorder =>
                {
                    // Four 45° X-rotations composed in 3D equal one 180° X-rotation.
                    var step = Around(50, 50, RotX(45));
                    DrawPlane(recorder, step * step * step * step, DrawAsymmetricGlyphs);
                },
                static recorder => DrawPlane(recorder, Around(50, 50, RotX(180)), DrawAsymmetricGlyphs)),

            new("transform3d-preserve3d-002..005",
                recorder =>
                {
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Translate(-200, 0, 0) * Translate(200, 0, 0), r => r.FillRect(box, Colors.Lime));
                    }
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-preserve3d-006",
                static recorder =>
                {
                    // Without preserve-3d, two nested rotateX(±45°) around top do not cancel: each scales Y by 1/sqrt(2).
                    DrawPlane(recorder, RotX(45), static r => DrawPlane(r, RotX(-45), static r2 => r2.FillRect(Rect(0, 0, 100, 200), Colors.Lime)));
                },
                recorder => recorder.FillRect(box, Colors.Lime), Steps: 55, Count: 299),

            new("transform3d-preserve3d-007",
                static recorder =>
                {
                    DrawPlane(recorder, RotY(45), static r => DrawPlane(r, RotY(-45), static r2 => r2.FillRect(Rect(0, 0, 200, 100), Colors.Lime)));
                },
                recorder => recorder.FillRect(box, Colors.Lime), Steps: 55, Count: 200),

            new("transform3d-preserve3d-008",
                static recorder =>
                {
                    // overflow: hidden flattens the parent so nested rotations do not cancel.
                    DrawPlane(recorder, RotX(45), static r =>
                    {
                        using (r.Clip(Rect(0, 0, 400, 400)))
                        {
                            DrawPlane(r, RotX(-45), static r2 => r2.FillRect(Rect(0, 0, 100, 200), Colors.Lime));
                        }
                    });
                },
                recorder => recorder.FillRect(box, Colors.Lime), Steps: 55, Count: 299),

            new("transform3d-preserve3d-010",
                static recorder =>
                {
                    // Two 22.5° rotations composed in 3D equal 45°, shrinking 141.421356px to 100px.
                    DrawPlane(recorder, RotX(22.5) * RotX(22.5), static r => r.FillRect(Rect(0, 0, 100, 141.421356), Colors.Lime));
                },
                recorder => recorder.FillRect(box, Colors.Lime), Steps: 200, Count: 100),

            new("transform3d-preserve3d-011, -014",
                static recorder =>
                {
                    // Two 90° X-rotations composed in 3D equal 180°, plus scale(2) on a 50×50 box centered at (50, 50).
                    var m = Around(25, 25, Matrix4x4F64.CreateScale(2, 2, 1) * RotX(90))
                        * Translate(25, 25, 0)
                        * Around(50, 50, RotX(90));
                    DrawPlane(recorder, m, static r => r.FillRect(Rect(0, 0, 50, 50), Colors.Lime));
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-preserve3d-012",
                static recorder =>
                {
                    // Flattened 90° followed by 90° collapses to zero and stays invisible.
                    DrawPlane(recorder, Around(50, 50, RotX(90)), static r => DrawPlane(r, Around(50, 50, RotX(90)), static r2 => r2.FillRect(Rect(0, 0, 100, 100), Colors.Red)));
                },
                static _ => { }),

            new("preserve3d-and-flattening-001",
                recorder =>
                {
                    var root = RotX(30) * Matrix4x4F64.CreatePerspective(1000) * Translate(50, 100, 0);
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Translate(0, 50, 100) * root, r => r.FillRect(box, Colors.Blue));
                    }
                },
                recorder =>
                {
                    var m = Translate(0, 0, 100) * Translate(0, 50, 0) * RotX(30) * Matrix4x4F64.CreatePerspective(1000) * Translate(50, 100, 0);
                    DrawPlane(recorder, m, r => r.FillRect(box, Colors.Blue));
                }, Steps: 127, Count: 500),

            new("preserve3d-and-flattening-002",
                recorder =>
                {
                    using (recorder.Space())
                    {
                        // Outer background at z = 0.
                        recorder.FillRect(box, Colors.Gray);
                        // Flattener (no preserve-3d): its child's translateZ(+10) flattens inside this layer at z = 0.
                        using (recorder.Layer(default))
                        {
                            recorder.FillRect(box, Colors.Fuchsia);
                            DrawPlane(recorder, Translate(50, 0, 10), r => r.FillRect(box, Colors.Silver));
                        }
                        // Sibling in the 3D space at z = -20 goes behind the z = 0 flattener and its flattened child.
                        DrawPlane(recorder, Translate(25, 50, -20), r => r.FillRect(box, Colors.Blue));
                    }
                },
                recorder =>
                {
                    recorder.FillRect(Rect(25, 50, 100, 100), Colors.Blue);
                    recorder.FillRect(box, Colors.Fuchsia);
                    recorder.FillRect(Rect(50, 0, 100, 100), Colors.Silver);
                }),

            new("preserve3d-and-flattening-z-order-001..004",
                recorder =>
                {
                    // -001/-002: second sibling paints over earlier sibling and flattener at z = 0.
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Matrix4x4F64.Identity, r => r.FillRect(box, Colors.Red));
                        using (recorder.Layer(default))
                        {
                            recorder.FillRect(box, Colors.Red);
                        }
                        DrawPlane(recorder, Matrix4x4F64.Identity, r => r.FillRect(box, Colors.Green));
                    }
                    // -003/-004: flattener with green child after red sibling paints on top at z = 0.
                    var second = Rect(120, 0, 100, 100);
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Matrix4x4F64.Identity, r => r.FillRect(second, Colors.Red));
                        using (recorder.Layer(default))
                        {
                            recorder.FillRect(second, Colors.Red);
                            recorder.FillRect(second, Colors.Green);
                        }
                    }
                },
                recorder =>
                {
                    recorder.FillRect(box, Colors.Green);
                    recorder.FillRect(Rect(120, 0, 100, 100), Colors.Green);
                }),

            new("preserve3d-nested-perspective",
                recorder =>
                {
                    using (recorder.Space())
                    using (recorder.Layer(default))
                    using (recorder.Space())
                    {
                        recorder.FillRect(box, Colors.Green);
                    }
                },
                recorder => recorder.FillRect(box, Colors.Green)),

            new("preserve3d-and-filter-with-perspective",
                static recorder =>
                {
                    var shadow = Around(100, 100, Translate(0, -60, 0) * RotX(90))
                        * Translate(0, 250, 0)
                        * Around(200, 200, RotY(88))
                        * PerspectiveAt(1300, 200, 200)
                        * Translate(100, 100, 0);
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, shadow, static r =>
                        {
                            // CSS blur(1px) has standard deviation 1px, which is BlurFilter(2).
                            using (r.Layer(new() { Filter = new BlurFilter(2) }))
                            {
                                r.FillRect(Rect(0, 0, 200, 200), Colors.Black);
                            }
                        });
                    }
                    recorder.Stroke(CreateFilterCoverPolygon(), new Stroke(11), Colors.Blue);
                },
                static recorder =>
                {
                    var cover = CreateFilterCoverPolygon();
                    recorder.Fill(cover, Colors.Black);
                    recorder.Stroke(cover, new Stroke(11), Colors.Blue);
                }, Steps: 4, Count: 26, Width: 500, Height: 500),
        ];
        return cases;
    }

    private static List<Case> CreatePerspectiveCases()
    {
        var box = Rect(0, 0, 100, 100);
        const double Sqrt2 = 1.41421356;
        List<Case> cases =
        [
            new("transform3d-perspective-001",
                recorder =>
                {
                    // transform-origin: top = (50, 0); translateY(50%) perspective(1000) translateY(-50%) rotateX(45°) scaleY(sqrt(2)).
                    var m = Around(50, 0, Matrix4x4F64.CreateScale(1, Sqrt2, 1) * RotX(45) * Translate(0, -50, 0) * Matrix4x4F64.CreatePerspective(1000) * Translate(0, 50, 0));
                    DrawPlane(recorder, m, r => r.FillRect(box, Colors.Lime));
                },
                recorder =>
                {
                    var m = Around(50, 0, Matrix4x4F64.CreateScale(1, Sqrt2, 1) * RotX(45)) * PerspectiveAt(1000, 50, 50);
                    DrawPlane(recorder, m, r => r.FillRect(box, Colors.Lime));
                }),

            new("transform3d-perspective-009",
                recorder =>
                {
                    var m = Around(50, 0, Matrix4x4F64.CreateScale(1, Sqrt2, 1) * RotX(45) * Translate(-150, -50, 0) * Matrix4x4F64.CreatePerspective(1000) * Translate(150, 50, 0));
                    DrawPlane(recorder, m, r => r.FillRect(box, Colors.Lime));
                },
                recorder =>
                {
                    var m = Around(50, 0, Matrix4x4F64.CreateScale(1, Sqrt2, 1) * RotX(45)) * PerspectiveAt(1000, 200, 50);
                    DrawPlane(recorder, m, r => r.FillRect(box, Colors.Lime));
                }),

            new("perspective-transforms-equivalence",
                static recorder =>
                {
                    var outer = Around(250, 250, RotZ(45) * Translate(0, 0, -250)) * PerspectiveAt(500, 250, 250) * Translate(-200, -200, 0);
                    Matrix4x4F64[] faces =
                    [
                        Around(250, 250, Translate(0, 0, 250) * RotY(90)),
                        Around(250, 250, Translate(0, 0, 250) * RotX(90) * RotZ(90)),
                        Around(250, 250, Translate(0, 0, -250) * RotY(-90)),
                        Around(250, 250, Translate(0, 0, -250) * RotX(90) * RotZ(-90)),
                    ];
                    using (recorder.Space())
                    {
                        foreach (var face in faces)
                        {
                            DrawPlane(recorder, face * outer, DrawTranslucentBlueBorderedSquare);
                        }
                    }
                },
                static recorder =>
                {
                    var outer = Around(250, 250, RotZ(45) * Translate(0, 0, -250)) * PerspectiveAt(500, 250, 250) * Translate(-200, -200, 0);
                    var one = Around(250, 250, Translate(0, 0, 250) * RotY(90)) * outer;
                    using (recorder.Space())
                    {
                        for (var i = 0; i < 4; i++)
                        {
                            DrawPlane(recorder, one, DrawTranslucentBlueBorderedSquare);
                        }
                    }
                }, Steps: 255, Count: 538),

            new("perspective-split-by-zero-w",
                static recorder => DrawZeroWSplitScene(recorder, withRedPatchBehind: false),
                static recorder => DrawZeroWSplitScene(recorder, withRedPatchBehind: true),
                Steps: 1, Count: 0, Width: 800, Height: 600),
        ];
        return cases;
    }

    private static List<Case> CreateBackfaceCases()
    {
        var box = Rect(0, 0, 100, 100);
        List<Case> cases =
        [
            new("transform3d-backface-visibility-001, -003",
                recorder =>
                {
                    recorder.FillRect(box, Colors.Lime);
                    DrawPlane(recorder, Around(50, 50, RotX(180)), s_backHidden, r => r.FillRect(box, Colors.Red));
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-backface-visibility-002",
                recorder =>
                {
                    // Separate rendering contexts: child's own rotateX(180°) hides it despite parent's rotateX(180°).
                    DrawPlane(recorder, Around(50, 50, RotX(180)), r =>
                    {
                        r.FillRect(box, Colors.Lime);
                        DrawPlane(r, Around(50, 50, RotX(180)), s_backHidden, r2 => r2.FillRect(box, Colors.Red));
                    });
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-backface-visibility-004",
                recorder =>
                {
                    // Same 3D rendering context: 60° + 60° = 120° turns the back to the viewer.
                    recorder.FillRect(box, Colors.Lime);
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, Around(50, 50, RotX(60)) * Around(50, 50, RotX(60)), s_backHidden, r => r.FillRect(box, Colors.Red));
                    }
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-backface-visibility-005",
                recorder =>
                {
                    // Separate rendering contexts: child is untransformed so backface-visibility: hidden does not hide it.
                    DrawPlane(recorder, Around(50, 50, RotX(180)), r =>
                    {
                        r.FillRect(box, Colors.Red);
                        DrawPlane(r, Matrix4x4F64.Identity, s_backHidden, r2 => r2.FillRect(box, Colors.Lime));
                    });
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-backface-visibility-006",
                recorder =>
                {
                    // Same 3D rendering context: parent's rotateX(180°) flips child, hiding it.
                    var parent = Around(50, 50, RotX(180));
                    using (recorder.Space())
                    {
                        DrawPlane(recorder, parent, r => r.FillRect(box, Colors.Lime));
                        DrawPlane(recorder, parent, s_backHidden, r => r.FillRect(box, Colors.Red));
                    }
                },
                recorder => recorder.FillRect(box, Colors.Lime)),

            new("transform3d-backface-visibility-008",
                recorder =>
                {
                    recorder.FillRect(box, Colors.Red);
                    DrawPlane(recorder, Around(50, 50, RotY(180)), r => r.FillRect(box, Colors.Green));
                },
                recorder => recorder.FillRect(box, Colors.Green)),
        ];
        return cases;
    }

    private static void Check(PainterKind kind, List<Case> cases)
    {
        var problems = new List<string>();
        TestPainter? painter = null;
        var currentWidth = 0;
        var currentHeight = 0;
        try
        {
            foreach (var item in cases)
            {
                if (painter is null || currentWidth != item.Width || currentHeight != item.Height)
                {
                    painter?.Dispose();
                    painter = new TestPainter(kind, item.Width, item.Height);
                    currentWidth = item.Width;
                    currentHeight = item.Height;
                }
                var actual = painter.Draw(recorder => DrawPage(recorder, item.Width, item.Height, item.Draw), s_page);
                Assert.IsTrue(painter.Result.IsComplete, item.Name);
                var expected = painter.Draw(recorder => DrawPage(recorder, item.Width, item.Height, item.Expect), s_page);
                var (count, worst, place) = (0, 0, 0);
                for (var i = 0; i < actual.Length; i++)
                {
                    var difference = GetDifference(actual[i], expected[i]);
                    count += difference > 1 ? 1 : 0;
                    (worst, place) = difference > worst ? (difference, i) : (worst, place);
                }
                if (count > item.Count || worst > item.Steps)
                {
                    problems.Add($"{item.Name}: {count} pixels differ, by up to {worst} steps: {place % item.Width}, {place / item.Width} is {GetColor(actual[place])} instead of {GetColor(expected[place])}");
                }
            }
        }
        finally
        {
            painter?.Dispose();
        }
        Assert.AreEqual("", string.Join(Environment.NewLine, problems));

        static void DrawPage(PictureRecorder recorder, int width, int height, Action<PictureRecorder> content)
        {
            recorder.FillRect(Rect(0, 0, width, height), Colors.White);
            content(recorder);
        }
    }

    private static int GetDifference(Vector4 actual, Vector4 expected)
    {
        var (first, second) = (GetColor(actual), GetColor(expected));
        return Math.Max(Math.Max(Math.Abs(first.R - second.R), Math.Abs(first.G - second.G)), Math.Max(Math.Abs(first.B - second.B), Math.Abs(first.A - second.A)));
    }

    private static ColorRgba8 GetColor(Vector4 pixel) => (ColorRgba8)Color.FromPremultiplied(pixel);

    private static RectF64 Rect(double left, double top, double width, double height) => new(new PointF64(left, top), new SizeF64(width, height));

    private static Matrix4x4F64 Translate(double x, double y, double z) => Matrix4x4F64.CreateTranslation(x, y, z);

    private static Matrix4x4F64 RotX(double degrees) => Matrix4x4F64.CreateRotationX(double.DegreesToRadians(degrees));

    private static Matrix4x4F64 RotY(double degrees) => Matrix4x4F64.CreateRotationY(double.DegreesToRadians(degrees));

    private static Matrix4x4F64 RotZ(double degrees) => Matrix4x4F64.CreateRotationZ(double.DegreesToRadians(degrees));

    private static Matrix4x4F64 Around(double ox, double oy, in Matrix4x4F64 m)
        => Translate(-ox, -oy, 0) * m * Translate(ox, oy, 0);

    private static Matrix4x4F64 PerspectiveAt(double distance, double ox, double oy)
        => Around(ox, oy, Matrix4x4F64.CreatePerspective(distance));

    private static void DrawPlane(PictureRecorder recorder, in Matrix4x4F64 transform, Action<PictureRecorder> content)
    {
        using (recorder.Plane(transform))
        {
            content(recorder);
        }
    }

    private static void DrawPlane(PictureRecorder recorder, in Matrix4x4F64 transform, in PlaneOptions options, Action<PictureRecorder> content)
    {
        using (recorder.Plane(transform, options))
        {
            content(recorder);
        }
    }

    // Asymmetric pattern mimicking "XXpp" in Ahem so a 180° X-flip is visibly distinct from identity.
    private static void DrawAsymmetricGlyphs(PictureRecorder recorder)
    {
        recorder.FillRect(Rect(0, 0, 25, 25), Colors.Black);
        recorder.FillRect(Rect(25, 0, 25, 25), Colors.Black);
        recorder.FillRect(Rect(50, 5, 25, 25), Colors.Black);
        recorder.FillRect(Rect(75, 5, 25, 25), Colors.Black);
    }

    private static GeometryPath CreateFilterCoverPolygon()
        => new PathBuilder()
            .MoveTo(new(103.793, 476.3579))
            .LineTo(new(140.7813, 449.3585))
            .LineTo(new(340.0185, 450.1613))
            .LineTo(new(339.0401, 477.4783))
            .Close()
            .Build();

    private static void DrawTranslucentBlueBorderedSquare(PictureRecorder recorder)
    {
        recorder.FillRect(Rect(0, 0, 500, 500), Color.FromSrgb(3, 121, 255, (byte)Math.Round(0.3 * 255)));
        recorder.StrokeRect(Rect(1.5, 1.5, 497, 497), new Stroke(3), Colors.Black);
    }

    // perspective-split-by-zero-w: a 1140×990 plane whose corners straddle w = 0 covers the lower 800×200 band.
    // The reference places a red patch behind it; any dropped fragment near w = 0 lets red show through.
    private static void DrawZeroWSplitScene(PictureRecorder recorder, bool withRedPatchBehind)
    {
        recorder.FillRect(Rect(0, 0, 800, 600), Color.FromSrgb(200, 200, 200));
        if (withRedPatchBehind)
        {
            recorder.FillRect(Rect(0, 400, 800, 200), Colors.Red);
        }
        var plane = Around(570, 495, RotX(90) * Translate(0, 23, 0) * RotY(64.24) * Translate(-570, -495, 500))
            * Translate(400, 299.5, 0)
            * PerspectiveAt(500, 400, 299);
        DrawPlane(recorder, plane, static r =>
        {
            r.FillRect(Rect(0, 0, 1140, 990), Color.FromSrgb(90, 140, 185));
            for (var y = 0; y < 990; y += 90)
            {
                for (var x = (y / 90) % 2 == 0 ? 0 : 95; x < 1140; x += 190)
                {
                    r.FillRect(Rect(x, y, 95, 90), Color.FromSrgb(220, 232, 244));
                }
            }
        });
    }

    /// <summary>A file of the suite: what it draws, and what it has to look like. As in the suite, some pixels may differ by a few of the 255 steps.</summary>
    private sealed record Case(string Name, Action<PictureRecorder> Draw, Action<PictureRecorder> Expect, int Steps = 1, int Count = 0, int Width = DefaultPageSize, int Height = DefaultPageSize);
}
