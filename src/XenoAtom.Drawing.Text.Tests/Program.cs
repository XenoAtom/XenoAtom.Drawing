using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests;

/// <summary>What a test does in a process of its own, because it may never end.</summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        if (args is not [ShapingLoopTests.Argument])
        {
            Console.Error.WriteLine("This is started by a test. Run the tests with dotnet test.");
            return 1;
        }
        ShapingLoopTests.ShapeMarksInACircle();
        return 0;
    }
}
