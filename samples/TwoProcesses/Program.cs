using System.Buffers;
using System.Diagnostics;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Processes;

try
{
    if (args is ["draw"])
    {
        Draw();
    }
    else
    {
        Send();
    }
}
catch (IOException error)
{
    // The other end can close in the middle of a frame. Discard this connection.
    Console.Error.WriteLine(error.Message);
    Environment.ExitCode = 1;
}

static void Send()
{
    var file = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot find this program.");
    var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true };
    if (Path.GetFileNameWithoutExtension(file).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
    {
        start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
    }
    start.ArgumentList.Add("draw");
    using var child = Process.Start(start) ?? throw new IOException("Cannot start the drawing process.");
    using var pipe = new BinaryWriter(child.StandardInput.BaseStream);
    var writer = new PictureWriter();
    var bytes = new ArrayBufferWriter<byte>();

    // Record the train once. All the windows share one pixel.
    var recorder = new PictureRecorder();
    var window = new WritableBitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
    var navy = Color.Parse("#17324d");
    for (var x = 24; x <= 136; x += 112)
    {
        recorder.FillEllipse(new(x - 10, 48, x + 10, 68), navy);
    }
    recorder.FillRoundedRect(new(new(0, 0, 160, 56), 12), Color.Parse("#087f83"));
    recorder.FillRect(new(0, 40, 160, 45), Colors.White);
    for (var x = 12; x < 150; x += 36)
    {
        recorder.DrawImage(window, new(x, 10, x + 28, 32));
    }
    var train = recorder.Finish();

    Frame(Place(48));
    var moved = Place(80);
    Frame(moved); // Only the parent picture is new.
    window.Write(new(0, 0, 1, 1), [255, 201, 72, 255], 4);
    Frame(moved); // Only the window pixel changed.

    // Repeat the last message on purpose. The reply confirms that the child has reset its loader.
    if (Exchange())
    {
        throw new IOException("The repeated message was accepted.");
    }
    writer = new PictureWriter();
    Frame(moved);
    pipe.Write(0); // End of input
    pipe.Flush();
    child.WaitForExit();
    Environment.ExitCode = child.ExitCode;

    Picture Place(int x)
    {
        recorder.FillRect(new(0, 0, 320, 128), Color.Parse("#e4f4fa"));
        recorder.FillRect(new(0, 96, 320, 100), navy);
        recorder.Draw(train, Matrix3x2F64.CreateTranslation(x, 28));
        return recorder.Finish();
    }

    void Frame(Picture picture)
    {
        bytes.ResetWrittenCount();
        writer.Write(picture, bytes);
        if (!Exchange())
        {
            throw new IOException("The drawing process refused the frame.");
        }
    }

    bool Exchange()
    {
        pipe.Write(bytes.WrittenCount);
        pipe.Write(bytes.WrittenSpan);
        pipe.Flush();
        var reply = child.StandardOutput.ReadLine() ?? throw new EndOfStreamException("The drawing process ended.");
        Console.WriteLine(FormattableString.Invariant($"{bytes.WrittenCount} bytes, {reply}"));
        return reply == "drawn";
    }
}

static void Draw()
{
    using var pipe = new BinaryReader(Console.OpenStandardInput());
    var loader = new PictureLoader();
    var bytes = new byte[1 << 20]; // This program accepts messages up to one MiB.
    Bitmap? last = null;
    while (true)
    {
        var length = pipe.ReadInt32();
        if (length == 0)
        {
            last?.Save("train.png");
            return;
        }
        if (length < 0 || length > bytes.Length)
        {
            throw new IOException("Invalid frame length.");
        }
        var message = bytes.AsSpan(0, length);
        pipe.BaseStream.ReadExactly(message);
        if (!loader.TryLoad(message, out var picture, out var error))
        {
            loader = new PictureLoader();
            Console.WriteLine(error);
            continue;
        }
        last = picture.ToBitmap(new(320, 128));
        Console.WriteLine("drawn");
    }
}
