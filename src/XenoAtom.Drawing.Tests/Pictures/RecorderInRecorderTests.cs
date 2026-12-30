// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests <see cref="PictureRecorder.Draw(PictureRecorder)"/>: nothing can tell its content from what was recorded in its place.</summary>
/// <remarks><c>RecorderInRecorderRenderingTests</c> compares the pixels.</remarks>
[TestClass]
public sealed class RecorderInRecorderTests
{
    private static readonly RectF64 s_rect = new(10, 20, 110, 70);
    private static readonly RoundedRectF64 s_card = new(s_rect, 8);
    private static readonly Matrix3x2F64 s_move = Matrix3x2F64.CreateTranslation(3, 5);
    private static readonly Matrix3x2F64 s_turn = Matrix3x2F64.CreateRotation(0.3) * Matrix3x2F64.CreateTranslation(20, -4);
    private static readonly GeometryPath s_triangle = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(60, 0)).LineTo(new(0, 60)).Close().Build();
    private static readonly GeometryPath s_star = new PathBuilder().AddPolygon([new(0, 0), new(100, 40), new(0, 80), new(60, 0), new(60, 80)]).Build();
    private static readonly GlyphRun s_glyphs = new(new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 500, 1000)).Build()), 10, [1, 0, 1], [new(0, 20), new(5, 20), new(20, 20)]);
    private static readonly Bitmap s_image = TestImages.CreateRandom(new(1), new(9, 9), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
    private static readonly WritableBitmap s_live = new(s_image);
    private static readonly ImagePattern s_pattern = new(s_image);
    private static readonly LinearGradient s_gradient = new(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
    private static readonly BlurFilter s_blur = new(3);
    private static readonly OffsetFilter s_offset = new(new(4, 2)) { Input = s_blur };
    private static readonly Picture s_picture = Record(r => r.FillRect(s_rect, Colors.Teal));
    private static readonly Matrix4x4F64 s_tilt = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(400);

    // Each kind of data is in two parts with other values: with a wrong index, one gets what the other one has. All that is not in a layer gets the matrix.
    internal static readonly (string Name, Action<PictureRecorder, Matrix3x2F64> Record)[] s_parts =
    [
        ("nothing", (_, _) => { }),
        ("shapes", (r, m) =>
        {
            r.FillRect(s_rect, Colors.Red, m);
            r.FillRoundedRect(s_card, s_gradient, s_move * m);
            r.FillEllipse(s_rect, Colors.Gold, s_turn * m);
        }),
        ("strokes", (r, m) =>
        {
            r.StrokeRect(s_rect, new Stroke(2), Colors.Red, m);
            r.StrokeRoundedRect(s_card, new Stroke(3) { Dashes = [5, 3] }, s_gradient, s_turn * m);
            r.StrokeLine(new(1, 2), new(90, 40), new Stroke(1), Colors.Black, s_move * m);
            r.StrokeEllipse(s_rect, new Stroke(2) { Join = LineJoin.Round }, Colors.Red, m);
        }),
        ("paths", (r, m) =>
        {
            r.Fill(s_triangle, Colors.Red, m);
            r.Stroke(s_star, new Stroke(2), Colors.Blue, s_turn * m);
            r.Fill(s_star, FillRule.EvenOdd, s_gradient, s_move * m);
        }),
        ("copied paths", (r, m) =>
        {
            r.Fill(CreatePath(1), Colors.Red, m);
            r.Fill(CreatePath(1), Colors.Green, s_move * m);
            r.Stroke(CreatePath(2), new Stroke(2), Colors.Blue, s_turn * m);
        }),
        ("glyphs", (r, m) =>
        {
            r.DrawGlyphs(s_glyphs, Colors.Black, m);
            r.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 20, [1, 1], [new(0, 30), new(12, 30)]), Colors.Red, new GlyphOptions { IsGray = true }, s_move * m);
            r.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 30, [1, 1], [new(0, 30), new(12, 30)], [new(0.2), new(0.4)]), s_gradient, s_turn * m);
        }),
        ("turned glyphs", (r, m) =>
        {
            r.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 30, [0, 1, 1], [new(0, 30), new(12, 30), new(24, 30)], [new(0.3), new(0.1), new(0.5)]), Colors.Red, m);
            r.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 25, [1], [new(5, 30)], [new(0.6)]), Colors.Blue, s_move * m);
        }),
        ("images", (r, m) =>
        {
            r.DrawImage(s_image, s_rect, m);
            r.DrawImage(s_live, s_rect, new ImageOptions { Source = new(1, 1, 5, 6), Opacity = 0.5, TintColor = Colors.Teal }, s_turn * m);
            r.DrawImage(s_image, s_rect, new ImageOptions { NineSliceCenter = new(3, 3, 6, 6) }, m);
            r.FillRect(s_rect, s_pattern, s_move * m);
        }),
        ("shadows", (r, m) =>
        {
            r.DrawShadow(s_card, new Shadow { Color = Colors.Black, Blur = 6, Offset = new(2, 3) }, m);
            r.DrawShadow(s_card, new Shadow { Color = Colors.Red, IsInner = true, Spread = 2 }, s_turn * m);
        }),
        ("backdrops", (r, m) =>
        {
            r.FillRect(s_rect, Colors.Red, m);
            r.DrawBackdrop(s_card, new Backdrop { Blur = 4 }, m);
            r.DrawBackdrop(s_card, new Backdrop { Blur = 2, ColorMatrix = ColorMatrix.CreateGrayscale(1) }, s_move * m);
        }),
        ("pictures", (r, m) =>
        {
            r.Draw(s_picture, m);
            r.Draw(s_picture, 5000, s_turn * m);
            r.Draw(s_picture, s_move * m);
        }),
        ("clips", (r, m) =>
        {
            using (r.Clip(s_rect, m))
            {
                r.FillRect(s_rect, Colors.Red, m);
                using (r.ClipOut(s_card, s_turn * m))
                using (r.Clip(s_star, FillRule.EvenOdd, s_move * m))
                {
                    r.FillEllipse(s_rect, Colors.Blue, m);
                }
            }
            using (r.Clip(CreatePath(3), s_move * m))
            using (r.Clip([new(s_triangle), new(CreatePath(2)) { Transform = s_move }, new(s_star) { Transform = s_turn, FillRule = FillRule.EvenOdd }], m))
            {
                r.FillRect(new(0, 0, 200, 200), Colors.Green, m);
            }
        }),
        ("layers", (r, m) =>
        {
            using (r.Layer(new LayerOptions { Opacity = 0.5 }, m))
            {
                r.FillRect(s_rect, Colors.Red);
                using (r.Layer(new LayerOptions { BlendMode = BlendMode.Multiply, Blur = 2, ColorMatrix = ColorMatrix.CreateGrayscale(0.5) }, s_move))
                using (r.Clip([new(s_triangle), new(CreatePath(4)) { Transform = s_turn }]))
                {
                    r.Fill(CreatePath(5), s_gradient, s_turn);
                    r.Stroke(s_star, new Stroke(4), Colors.Gold);
                }
                r.Draw(s_picture, s_turn);
                r.ClearRect(new(20, 30, 30, 40), s_move);
            }
            using (r.Layer(new LayerOptions { Opacity = 0.25 }, s_turn * m))
            {
                r.FillEllipse(s_rect, Colors.Green);
                r.FillEllipse(s_rect, Colors.Red, s_move);
            }
        }),
        ("filters", (r, m) =>
        {
            using (r.Layer(new LayerOptions { Filter = s_offset }, [new FilterChange(s_blur, 5)], s_move * m))
            {
                r.FillRect(s_rect, Colors.Red);
            }
            using (r.Layer(new LayerOptions { BackdropFilter = s_offset, BackdropArea = s_card, Opacity = 0.5 }, [new FilterChange(s_offset, new SizeF64(1, 1))], m))
            {
                r.FillEllipse(s_rect, Colors.Red);
                r.FillEllipse(s_rect, Colors.Gold, s_move);
            }
            using (r.Layer(new LayerOptions { Filter = s_blur }, m))
            {
                r.DrawImage(s_image, s_rect);
            }
        }),
        ("folded layers", (r, m) =>
        {
            using (r.Clip(s_card, m))
            using (r.Layer(1))
            using (r.Clip(s_star, s_turn * m))
            using (r.Layer(1))
            using (r.Clip([new(s_triangle), new(s_star)], m))
            {
                r.FillRect(s_rect, Colors.Red, m);
                r.FillEllipse(s_rect, Colors.Red, m);
            }
            using (r.Layer(0))
            {
                r.Fill(CreatePath(6), s_gradient);
                r.Draw(s_picture);
            }
            using (r.Layer(0.5))
            {
                r.Fill(CreatePath(7), s_gradient, s_turn * m);
            }
        }),
        ("sharp edges", (r, m) =>
        {
            using (r.SharpEdges(m))
            {
                r.FillRect(s_rect, Colors.Red, s_turn);
                r.Fill(CreatePath(1), Colors.Gold);
            }
        }),
        ("planes", (r, m) =>
        {
            using (r.Plane(s_tilt, new PlaneOptions { Scale = 2 }, s_move * m))
            using (r.Clip(s_card))
            {
                r.FillRect(s_rect, Colors.Red);
                using (r.Plane(s_tilt))
                {
                    r.FillEllipse(s_rect, s_gradient);
                }
            }
            using (r.Plane(s_tilt, new PlaneOptions { IsBackHidden = true }, m))
            {
                r.Fill(CreatePath(2), Colors.Red);
            }
        }),
        ("spaces", (r, m) =>
        {
            for (var i = 0; i < 2; i++)
            {
                using (r.Space(s_move * m))
                {
                    r.FillRect(s_rect, Colors.Teal);
                    using (r.Clip([new(s_star), new(CreatePath(3)) { Transform = s_turn }]))
                    {
                        r.FillRect(s_rect, Colors.Gold);
                        using (r.Plane(s_tilt, default, s_move))
                        {
                            r.FillRect(s_rect, Colors.Red);
                        }
                        r.FillEllipse(s_rect, Colors.Blue); // The clip is in two flat runs, with the same numbers
                    }
                }
            }
        }),
        ("another space", (r, m) =>
        {
            using (r.Space(m))
            {
                using (r.Plane(s_tilt))
                {
                    r.FillEllipse(s_rect, Colors.Gold);
                }
                using (r.Plane(s_tilt, default, s_turn))
                {
                    r.Fill(s_star, Colors.Red);
                }
            }
        }),
        ("marks", (r, m) =>
        {
            using (r.Mark(1))
            using (r.Clip(s_card, m))
            using (r.Mark(2))
            {
                r.FillRect(s_rect, Colors.Red, m);
                using (r.Layer(new LayerOptions { Opacity = 0.5 }, m))
                using (r.Mark(3))
                {
                    r.FillRect(s_rect, Colors.Red);
                    using (r.Layer(1))
                    using (r.Clip(s_star))
                    using (r.Mark(4))
                    {
                        r.FillEllipse(s_rect, Colors.Blue);
                    }
                    using (r.Plane(s_tilt))
                    using (r.Mark(5))
                    {
                        r.FillEllipse(s_rect, Colors.Blue);
                    }
                }
                using (r.Layer(1))
                using (r.Mark(6))
                {
                    r.FillEllipse(s_rect, Colors.Gold, m);
                    using (r.Layer(1))
                    using (r.Clip(s_star, m))
                    using (r.Mark(7))
                    {
                        r.FillEllipse(s_rect, Colors.Blue, m);
                    }
                }
                r.Mark(8).Dispose();
            }
        }),
    ];

    internal static readonly (string Name, Func<PictureRecorder, RecordingScope> Begin)[] s_scopes =
    [
        ("the picture", _ => default),
        ("a wide clip", r => r.Clip(new RectF64(-1000, -1000, 1000, 1000))),
        ("a layer", r => r.Layer(0.5)),
        ("a turned layer", r => r.Layer(new LayerOptions { Blur = 1 }, s_turn)),
        ("a folded layer", r => r.Layer(1)),
        ("a layer that is not drawn", r => r.Layer(0)),
        ("sharp edges", r => r.SharpEdges()),
        ("a plane", r => r.Plane(s_tilt)),
        ("a space", r => r.Space(s_move)),
        ("a mark", r => r.Mark(100)),
    ];

    [TestMethod]
    public void EachPart_IsAsIfItWasRecordedHere()
    {
        PictureRecorder expected = new(), actual = new(), other = new();
        foreach (var (scopeName, begin) in s_scopes)
        {
            foreach (var (firstName, first) in s_parts)
            {
                foreach (var (name, part) in s_parts)
                {
                    part(other, Matrix3x2F64.Identity);
                    foreach (var (recorder, isExpected) in ((PictureRecorder, bool)[])[(expected, true), (actual, false)])
                    {
                        first(recorder, Matrix3x2F64.Identity);
                        using (begin(recorder))
                        {
                            first(recorder, Matrix3x2F64.Identity);
                            if (!isExpected)
                            {
                                recorder.Draw(other);
                            }
                            else
                            {
                                // Only the planes of the space itself are sorted, not the ones of a recorder or of a layer that is folded.
                                using (scopeName == "a space" && name == "planes" ? recorder.Layer(1) : default)
                                {
                                    part(recorder, Matrix3x2F64.Identity);
                                }
                            }
                            first(recorder, Matrix3x2F64.Identity);
                        }
                    }
                    other.Clear();
                    PictureEquality.AssertSame(expected.Finish(), actual.Finish(), $"{name} after {firstName} in {scopeName}");
                }
            }
        }
    }

    [TestMethod]
    public void AMatrix_IsAsIfEachCallHadIt()
    {
        PictureRecorder expected = new(), actual = new(), other = new();
        foreach (var transform in (Matrix3x2F64[])[Matrix3x2F64.Identity, s_move, s_turn, Matrix3x2F64.CreateScale(-2, 0.5)])
        {
            foreach (var (name, part) in s_parts)
            {
                RecordAll(expected);
                part(expected, transform);
                RecordAll(actual);
                part(other, Matrix3x2F64.Identity);
                actual.Draw(other, transform);
                other.Clear();
                Picture first = expected.Finish(), second = actual.Finish();
                PictureEquality.AssertSameItems(first, second, $"{name} with {transform}");
                Assert.IsTrue(first.Marks.SequenceEqual(second.Marks), name);
            }
        }
    }

    [TestMethod]
    public void RecordersInEachOther_AreAsIfAllWasRecordedHere()
    {
        PictureRecorder expected = new(), first = new(), second = new(), third = new();
        RecordAll(third);
        second.Draw(third);
        RecordAll(second);
        first.Draw(second);
        first.Draw(third);
        for (var i = 0; i < 3; i++)
        {
            RecordAll(expected);
        }
        PictureEquality.AssertSame(expected.Finish(), first.Finish(), "Three recorders");
    }

    [TestMethod]
    public void RepeatedMoves_KeepOnlyTheMatricesOfTheDrawing()
    {
        PictureRecorder other = new(), recorder = new();
        using (other.Layer(new LayerOptions { Blur = 2 }))
        {
            other.FillRect(s_rect, Colors.Red, s_turn);
        }
        for (var i = 0; i < 10; i++)
        {
            recorder.Draw(other, s_move);
            other.Clear();
            (recorder, other) = (other, recorder);
        }

        var expected = Record(r =>
        {
            using (r.Layer(new LayerOptions { Blur = 2 }, Matrix3x2F64.CreateTranslation(30, 50)))
            {
                r.FillRect(s_rect, Colors.Red, s_turn);
            }
        });
        var actual = other.Finish();
        PictureEquality.AssertSameItems(expected, actual, "Repeated moves");
        Assert.AreEqual(expected.Content.Transforms.Length, actual.Content.Transforms.Length);
    }

    [TestMethod]
    public void FlatRuns_ShareTheMatricesOfTheirClip()
    {
        PictureRecorder other = new(), recorder = new();
        using (other.Space())
        using (other.Clip([new(s_triangle) { Transform = s_move }, new(s_star) { Transform = s_turn }]))
        {
            for (var i = 0; i < 10; i++)
            {
                other.FillRect(s_rect, Colors.Blue);
                using (other.Plane(Matrix4x4F64.Identity))
                {
                    other.FillEllipse(s_rect, Colors.Red);
                }
            }
        }
        recorder.Draw(other, s_move);
        Assert.IsLessThanOrEqualTo(other.Content.Transforms.Length + 1, recorder.Content.Transforms.Length);
    }

    [TestMethod]
    public void OppositeMoves_LeaveTheSameFrame()
    {
        PictureRecorder other = new(), recorder = new();
        var history = new RedrawHistory();
        var size = new Size32(200, 200);
        recorder.FillRect(s_rect, Colors.Red);
        history.Update(recorder, default);
        Assert.IsTrue(history.HasChanges(size));
        history.EndFrame(default);
        recorder.Clear();
        other.FillRect(s_rect, Colors.Red, s_move);
        recorder.Draw(other, Matrix3x2F64.CreateTranslation(-3, -5));
        history.Update(recorder, default);
        Assert.IsFalse(history.HasChanges(size));
    }

    [TestMethod]
    public void Marks_StayInPlaceWhenRecordingResumesAfterEachCopy()
    {
        PictureRecorder other = new(), recorder = new(), expected = new();
        for (var i = 1; i <= 6; i++)
        {
            AddPart(other, i);
            AddPart(expected, i);
            recorder.Draw(other);
            recorder.Draw(other);
            var copies = Record(r =>
            {
                for (var copy = 0; copy < 2; copy++)
                {
                    for (var part = 1; part <= i; part++)
                    {
                        AddPart(r, part);
                    }
                }
            });
            PictureEquality.AssertSame(copies, recorder.Finish(), $"Copies after part {i}");
        }
        PictureEquality.AssertSame(expected.Finish(), other.Finish(), "Marks after several copies");

        static void AddPart(PictureRecorder r, int id)
        {
            using (r.Clip(s_card))
            using (r.Layer(id % 3 * 0.5))
            using (r.Mark(id))
            using (r.Layer(1))
            using (r.Clip(s_star))
            using (r.Layer(1))
            using (r.Mark(-id))
            {
                r.FillRect(s_rect, Colors.Gold);
                r.FillEllipse(s_rect, Colors.Blue);
            }
        }
    }

    [TestMethod]
    public void TheOtherRecorder_StaysAsItWas()
    {
        PictureRecorder other = new(), recorder = new();
        RecordAll(other);
        var expected = Record(RecordAll);
        recorder.Draw(other, s_turn);
        recorder.Draw(other);
        var bytes = other.RecordedBytes;
        recorder.Draw(other, s_move);
        Assert.AreEqual(bytes, other.RecordedBytes);
        PictureEquality.AssertSame(expected, other.Finish(), "Finish after three draws");

        // What was drawn is a copy.
        other.FillRect(s_rect, Colors.Red);
        recorder.Clear();
        recorder.Draw(other);
        other.Clear();
        other.FillEllipse(s_rect, Colors.Blue);
        PictureEquality.AssertSame(Record(r => r.FillRect(s_rect, Colors.Red)), recorder.Finish(), "Changed after the draw");
    }

    [TestMethod]
    public void OpenScopes_AreDrawnAsIfTheyEndedNow()
    {
        PictureRecorder expected = new(), other = new(), recorder = new();
        foreach (var (name, begin) in s_scopes)
        {
            foreach (var (hasLayer, hasMark) in ((bool, bool)[])[(false, false), (false, true), (true, false), (true, true)])
            {
                var message = $"{name}, layer {hasLayer}, mark {hasMark}";
                var scopes = AddTo(other);
                recorder.FillEllipse(s_rect, Colors.Black);
                recorder.Draw(other);
                expected.FillEllipse(s_rect, Colors.Black);
                End(AddTo(expected));
                PictureEquality.AssertSame(expected.Finish(), recorder.Finish(), message);

                // All scopes of the other recorder are still open.
                other.FillRect(s_rect, Colors.Gold);
                End(scopes);
                var ended = AddTo(expected);
                expected.FillRect(s_rect, Colors.Gold);
                End(ended);
                PictureEquality.AssertSame(expected.Finish(), other.Finish(), message + ", ended");

                List<RecordingScope> AddTo(PictureRecorder target)
                {
                    var open = new List<RecordingScope>();
                    target.FillRect(s_rect, Colors.Teal);
                    open.Add(begin(target));
                    open.Add(hasLayer ? target.Layer(new LayerOptions { BlendMode = BlendMode.Screen }, s_move) : default);
                    open.Add(hasMark ? target.Mark(5) : default);
                    open.Add(target.Clip(s_card));
                    target.FillRect(s_rect, Colors.Red);
                    target.FillEllipse(s_rect, Colors.Blue);
                    return open;
                }
            }
        }

        static void End(List<RecordingScope> scopes)
        {
            for (var i = scopes.Count - 1; i >= 0; i--)
            {
                scopes[i].Dispose();
            }
        }
    }

    [TestMethod]
    public void WhatIsOutside_IsNotDrawn()
    {
        PictureRecorder other = new(), recorder = new();
        recorder.Draw(other);
        Assert.AreSame(Picture.Empty, recorder.Finish());

        // With each part, it is empty exactly when a picture is.
        RectF64 far = new(1000, 1000, 1010, 1010), near = new(100, 60, 105, 65);
        Matrix3x2F64[] transforms = [Matrix3x2F64.Identity, s_turn, default, new(double.NaN, 0, 0, 1, 0, 0), new(1, 0, 0, 1, double.PositiveInfinity, 0), new(1e300, 0, 0, 1e300, 0, 0)];
        var emptyCount = 0;
        foreach (var (name, part) in s_parts)
        {
            part(other, Matrix3x2F64.Identity);
            var picture = Record(r => part(r, Matrix3x2F64.Identity));
            foreach (var clip in (RectF64[])[far, near, default])
            {
                foreach (var transform in transforms)
                {
                    using (recorder.Clip(clip))
                    {
                        recorder.Draw(other, transform);
                    }
                    var actual = recorder.Finish();
                    using (recorder.Clip(clip))
                    {
                        recorder.Draw(picture, transform);
                    }
                    var expected = recorder.Finish();
                    var message = $"{name} in {clip} with {transform}";
                    Assert.AreEqual(expected.IsEmpty, actual.IsEmpty, message);
                    Assert.AreEqual((expected.Bounds, expected.OuterBounds, expected.Effects), (actual.Bounds, actual.OuterBounds, actual.Effects), message);
                    emptyCount += actual.IsEmpty ? 1 : 0;
                }
            }
            other.Clear();
        }
        Assert.IsGreaterThan(s_parts.Length * 12, emptyCount);
    }

    [TestMethod]
    public void WrongArguments_Throw()
    {
        PictureRecorder recorder = new(), other = new();
        recorder.FillRect(s_rect, Colors.Red);
        Assert.AreEqual("picture", Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Draw(null!)).ParamName);
        Assert.AreEqual("picture", Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Draw(null!, s_move)).ParamName);
        Assert.AreEqual("recorder", Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Draw((PictureRecorder)null!)).ParamName);
        Assert.AreEqual("recorder", Assert.ThrowsExactly<ArgumentNullException>(() => recorder.Draw((PictureRecorder)null!, s_move)).ParamName);
        Assert.AreEqual("recorder", Assert.ThrowsExactly<ArgumentException>(() => recorder.Draw(recorder)).ParamName);
        Assert.AreEqual("recorder", Assert.ThrowsExactly<ArgumentException>(() => recorder.Draw(recorder, s_move)).ParamName);
        recorder.Draw(other);
        PictureEquality.AssertSame(Record(r => r.FillRect(s_rect, Colors.Red)), recorder.Finish(), "After the exceptions");
    }

    [TestMethod]
    public void AMissingPicture_IsStillKnown()
    {
        var deep = s_picture;
        while (deep.Depth < Picture.MaxDepth)
        {
            deep = Record(r => r.Draw(deep));
        }
        PictureRecorder other = new(), recorder = new();
        other.Draw(deep);
        recorder.Draw(other);
        Assert.IsFalse(recorder.Finish().IsComplete);

        // The other recorder adds no level.
        while (deep.Depth >= Picture.MaxDepth)
        {
            var reader = deep.Read();
            Assert.IsTrue(reader.MoveNext());
            deep = reader.Picture;
        }
        other.Clear();
        other.Draw(deep);
        recorder.Draw(other);
        var picture = recorder.Finish();
        Assert.IsTrue(picture.IsComplete);
        Assert.AreEqual(Picture.MaxDepth, picture.Depth);
        recorder.Draw(other.Finish());
        var nested = recorder.Finish();
        Assert.IsFalse(nested.IsComplete);
        Assert.IsTrue(nested.IsEmpty);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DrawingARecorderThatChanges_AllocatesNothing(bool hasOpenScopes)
    {
        PictureRecorder window = new(), group = new();
        var copy = CreatePath(9);
        for (var i = 0; i < 4; i++)
        {
            Draw(i);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            Draw(i);
        }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);

        void Draw(int frame)
        {
            group.Clear();
            using (group.Mark(frame))
            using (group.Clip(s_card))
            {
                group.FillRoundedRect(s_card, frame % 2 == 0 ? Colors.Red : Colors.Blue);
                group.Fill(copy, s_gradient);
                group.DrawGlyphs(new GlyphSpan(s_glyphs.Source, 10, s_glyphs.Glyphs, s_glyphs.Positions), Colors.Black);
                using (group.Layer(new LayerOptions { Filter = s_blur }))
                using (group.Plane(s_tilt))
                {
                    group.DrawImage(s_image, s_rect);
                }
            }
            var scope = hasOpenScopes ? group.Layer(0.5) : default;
            group.FillRect(s_rect, Colors.Gold);
            group.FillEllipse(s_rect, Colors.Gold);
            window.Clear();
            window.FillRect(s_rect, Colors.White);
            window.Draw(group, Matrix3x2F64.CreateTranslation(frame, 0));
            using (window.Layer(0.5))
            {
                window.Draw(group);
            }
            scope.Dispose();
        }
    }

    [TestMethod]
    public void AChange_IsRedrawnAlone()
    {
        PictureRecorder window = new(), group = new();
        var history = new RedrawHistory();
        var size = new Size32(400, 300);
        for (var frame = 0; frame < 4; frame++)
        {
            group.Clear();
            group.FillRect(new(0, 0, 80, 24), Colors.SteelBlue);
            group.FillRect(new(8, 8, 16, 16), frame < 2 ? Colors.White : Colors.Gold);
            window.Clear();
            window.FillRect(new(0, 0, 400, 300), Colors.White);
            window.Draw(group, Matrix3x2F64.CreateTranslation(100, 50));
            window.StrokeRect(new(200, 200, 300, 280), new Stroke(1), Colors.Black);
            history.Update(window, default);
            Assert.AreEqual(frame is 0 or 2, history.HasChanges(size), $"Frame {frame}");
            if (frame == 2)
            {
                var area = history.GetArea(size, 1);
                Assert.IsFalse(area.IsEverything);
                Assert.AreEqual(1, area.Count, area.ToString());
                Assert.IsTrue(area[0].Contains(new Rect32(108, 58, 116, 66)), area.ToString());
                Assert.IsTrue(new Rect32(96, 48, 128, 80).Contains(area[0]), area.ToString());
            }
            history.EndFrame(default);
        }
    }

    private static void RecordAll(PictureRecorder recorder) => Array.ForEach(s_parts, part => part.Record(recorder, Matrix3x2F64.Identity));

    private static Picture Record(Action<PictureRecorder> record)
    {
        var recorder = new PictureRecorder();
        record(recorder);
        return recorder.Finish();
    }

    private static PathBuilder CreatePath(int seed) => new PathBuilder().MoveTo(new(seed, 2)).LineTo(new(40 + seed, 5)).QuadraticTo(new(50, 50 + seed), new(5, 40)).Close();
}
