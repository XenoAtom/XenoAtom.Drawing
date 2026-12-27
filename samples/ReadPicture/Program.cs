using ReadPicture;
using XenoAtom.Drawing;

var recorder = new PictureRecorder();
recorder.FillRect(new(0, 0, 320, 160), Colors.White);
using (recorder.Clip(new RoundedRectF64(new RectF64(20, 20, 300, 140), 24)))
using (recorder.Layer(0.8))
{
    recorder.FillEllipse(new(0, 0, 200, 200), Colors.Teal);
    recorder.FillEllipse(new(120, -40, 320, 160), Colors.Gold);
}
var original = recorder.Finish();
var copy = PictureReplay.Copy(original);
copy.ToBitmap(new(320, 160)).Save("copy.png");
