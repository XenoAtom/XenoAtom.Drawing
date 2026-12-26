namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>A file has something that the reader does not understand, so its picture would be wrong.</summary>
/// <param name="feature">What it is.</param>
internal sealed class SvgNotSupportedException(string feature) : Exception(feature);
