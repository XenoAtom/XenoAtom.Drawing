using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Tiles;

/// <summary>What the shader of the GPU does with a tile, one pixel after the other. Slow, but easy to compare with the code of the shader.</summary>
internal static class TileShader
{
    /// <summary>Draws tiles.</summary>
    /// <param name="tiles">The tiles.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="origin">The pixel in the corner of the first tile.</param>
    /// <param name="pixels">The pixels to draw.</param>
    public static CoverageMap Draw(TileList tiles, FillRule fillRule, Point32 origin, Rect32 pixels)
    {
        var map = new CoverageMap(pixels);
        foreach (var span in tiles.Spans.AsSpan())
        {
            DrawPixels(span.Column, span.Row, span.Width, (_, _) => 1);
        }
        foreach (var tile in tiles.Tiles.AsSpan())
        {
            DrawPixels(tile.Column, tile.Row, 1, (x, y) =>
            {
                var coverage = GetCoverage(tiles, tile, fillRule, x, y);
                if (x < tile.Box.Left || x > tile.Box.LastColumn || y < tile.Box.Top || y > tile.Box.LastRow)
                {
                    // The GPU does not draw it. What is left are the rounding errors of a sum that is 0.
                    Assert.AreEqual(0, coverage, 1e-5f, "A pixel is outside of the box of its tile.");
                    return 0;
                }
                return coverage;
            });
        }
        return map;

        void DrawPixels(int column, int row, int width, Func<int, int, double> getCoverage)
        {
            int left = origin.X + column * TileBuilder.TileSize, top = origin.Y + row * TileBuilder.TileSize;
            for (var y = Math.Max(0, pixels.Top - top); y < TileBuilder.TileSize && top + y < pixels.Bottom; y++)
            {
                for (var x = Math.Max(0, pixels.Left - left); x < width * TileBuilder.TileSize && left + x < pixels.Right; x++)
                {
                    ref var pixel = ref map.GetRow(top + y)[left + x - pixels.Left];
                    Assert.AreEqual(0, pixel, "A pixel is in two tiles.");
                    pixel = getCoverage(x, y);
                }
            }
        }
    }

    /// <summary>Gets the coverage of a pixel.</summary>
    public static float GetCoverage(TileList tiles, PathTile tile, FillRule fillRule, int x, int y)
    {
        if ((tile.Flags & TileFlags.HasCoverage) != 0)
        {
            return MemoryMarshal.AsBytes(tiles.Edges.AsSpan()[tile.FirstEdge..])[y * TileBuilder.TileSize + x] / 255f;
        }

        var edges = tiles.Edges.AsSpan().Slice(tile.FirstEdge, tile.EdgeCount);
        var area = (float)tile.Winding;
        var (count, mayOverlap, last) = (0, false, default(TileEdge));
        foreach (var edge in edges)
        {
            area += GetArea(edge, x, y, out var isInside);
            if (isInside)
            {
                mayOverlap = count > 1 || (count == 1 && (edge.X0 != last.X1 || edge.Y0 != last.Y1));
                last = edge;
                count++;
            }
        }
        if ((tile.Flags & TileFlags.MayOverlap) != 0 && mayOverlap)
        {
            var (min, max, inside) = (int.MaxValue, int.MinValue, 0);
            for (var i = 0; i < TileCoverage.SampleCount; i++)
            {
                float sampleX = x + (TileCoverage.SampleColumns[i] + 0.5f) / TileCoverage.SampleCount, sampleY = y + (i + 0.5f) / TileCoverage.SampleCount;
                int winding = tile.Winding;
                foreach (var edge in edges)
                {
                    winding += GetWinding(edge, sampleX, sampleY);
                }
                (min, max) = (Math.Min(min, winding), Math.Max(max, winding));
                inside += (fillRule == FillRule.EvenOdd ? winding & 1 : winding) != 0 ? 1 : 0;
            }
            if (TileCoverage.NeedsSamples(area, min, max))
            {
                return inside / (float)TileCoverage.SampleCount;
            }
        }
        return TileCoverage.GetInside(area, fillRule);
    }

    // The area at the right of an edge, with the sign of its direction.
    private static float GetArea(TileEdge edge, int x, int y, out bool isInside)
    {
        var (x0, y0, x1, y1) = ToPixels(edge);
        x0 -= x;
        x1 -= x;
        y0 -= y;
        y1 -= y;
        float start = Math.Clamp(y0, 0, 1), end = Math.Clamp(y1, 0, 1);
        if (start == end)
        {
            isInside = start is > 0 and < 1 && Math.Min(x0, x1) < 1 && Math.Max(x0, x1) > 0;
            return 0;
        }
        float slope = (x1 - x0) / (y1 - y0), startX = start == y0 ? x0 : x0 + (start - y0) * slope, endX = end == y1 ? x1 : x0 + (end - y0) * slope;
        float left = Math.Min(startX, endX), right = Math.Max(startX, endX), width = right - left;
        isInside = left < 1 && right > 0;
        float first = Math.Clamp(left, 0, 1), last = Math.Clamp(right, 0, 1);
        var share = width < 1e-4f
            ? Math.Clamp(1 - 0.5f * (left + right), 0, 1)
            : (Math.Min(right, 0) - Math.Min(left, 0) + (last - first) * (1 - 0.5f * (first + last))) / width;
        return (end - start) * share;
    }

    private static int GetWinding(TileEdge edge, float x, float y)
    {
        var (x0, y0, x1, y1) = ToPixels(edge);
        if (y0 <= y == y1 <= y || x0 + (y - y0) * ((x1 - x0) / (y1 - y0)) > x)
        {
            return 0;
        }
        return y0 < y1 ? 1 : -1;
    }

    private static (float X0, float Y0, float X1, float Y1) ToPixels(TileEdge edge)
    {
        const float scale = 1f / TileBuilder.UnitsPerPixel;
        return (edge.X0 * scale, edge.Y0 * scale, edge.X1 * scale, edge.Y1 * scale);
    }
}
