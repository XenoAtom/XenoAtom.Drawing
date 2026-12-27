namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Backdrops in a picture.</summary>
[TestClass]
public sealed class BackdropRecordingTests
{
    private static readonly RoundedRectF64 s_area = new(new(10, 20, 110, 70), 8);

    [TestMethod]
    public void ABackdrop_IsRecordedInItsClip()
    {
        var recorder = new PictureRecorder();
        recorder.DrawBackdrop(s_area, new Backdrop { Blur = 8, ColorMatrix = ColorMatrix.LuminanceToAlpha });
        var picture = recorder.Finish();
        var content = picture.Content;
        Assert.AreEqual(1, content.Commands.Length);
        ref readonly var command = ref content.Commands[0];
        Assert.AreEqual((PictureCommandKind.Backdrop, s_area.Rect, s_area.Rect), (command.Kind, content.GetRect(command.Shape), picture.Bounds));
        var filter = content.GetBackdrop(command.Shape);
        Assert.AreEqual((4.0, ColorMatrix.LuminanceToAlpha), (filter.Deviation, content.GetColorMatrix(filter)));

        // It needs what is below it, so the frame needs a target that it can read, and a layer around it stays a layer.
        Assert.AreEqual(PictureEffects.Blends | PictureEffects.HasModes | PictureEffects.HasBackdrop | PictureEffects.HasSlowChanges | PictureEffects.HasBlurredBackdrop, picture.Effects);
        using (recorder.Layer(1))
        {
            recorder.Draw(picture);
        }
        Assert.AreEqual(PictureCommandKind.Layer, recorder.Content.Commands[0].Kind);
    }

    [TestMethod]
    public void WithoutAnEffect_NothingIsRecorded()
    {
        var recorder = new PictureRecorder();
        foreach (var backdrop in (Backdrop[])[default, new() { Blur = -3 }, new() { ColorMatrix = ColorMatrix.Identity }, new() { Blur = double.NaN }, new() { Blur = double.PositiveInfinity },
            new() { Blur = 5, ColorMatrix = ColorMatrix.CreateBrightness(float.NaN) }])
        {
            recorder.DrawBackdrop(s_area, backdrop);
        }
        var blur = new Backdrop { Blur = 5 };
        recorder.DrawBackdrop(default, blur);
        recorder.DrawBackdrop(new RectF64(double.NaN, 0, 10, 10), blur);
        recorder.DrawBackdrop(s_area, blur, new Matrix3x2F64(double.NaN, 0, 0, 1, 0, 0));
        using (recorder.Clip(new RectF64(200, 0, 300, 100)))
        {
            recorder.DrawBackdrop(s_area, blur);
        }
        Assert.AreEqual((0, true), (recorder.Content.Commands.Length, recorder.Bounds.IsEmpty));
    }

    [TestMethod]
    public void Recording_AllocatesNothing_OnceWarm()
    {
        var recorder = new PictureRecorder();
        Draw(3);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Draw(100);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Draw(int count)
        {
            for (var i = 0; i < count; i++)
            {
                recorder.Clear();
                recorder.FillRect(s_area.Rect, Colors.Red);
                for (var j = 0; j < 20; j++)
                {
                    recorder.DrawBackdrop(s_area, new Backdrop { Blur = 5, ColorMatrix = ColorMatrix.LuminanceToAlpha });
                }
            }
        }
    }
}
