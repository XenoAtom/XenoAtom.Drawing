namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>A file has something that the reader does not understand, so its picture would be wrong.</summary>
/// <param name="feature">What it is.</param>
/// <param name="isWaiting">Whether the reader only waits for a part of the library.</param>
internal sealed class SvgNotSupportedException(string feature, bool isWaiting = false) : Exception(feature)
{
    public bool IsWaiting { get; } = isWaiting;
}
