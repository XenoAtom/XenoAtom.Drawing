// The clips of a pixel. A clip is a formula, or it has a grid with its tiles. Who includes this file has them in a buffer with the name Shapes.

// Whether a shape of the draw call can have a clip with a grid. The other shapes have a pipeline without this code, so they do not get slower.
layout(constant_id = 1) const bool HasTileClips = true;

bool HasTiles(Shape clip)
{
    return HasTileClips && clip.Tiles != None;
}

uint GetMaskOfEdges(uint data, uint first, Box box)
{
    ivec4 windings[4];
    GetWindings(GetWinding(data), first, (data >> 16) & 0xFFu, box, windings);
    return GetMask(windings, ((data >> 24) & FlagEvenOdd) != 0);
}

// The tile of a clip at a pixel.
struct ClipTile
{
    uint Kind;
    uint Data;
    uint First;   // Its first edge
    ivec2 Corner; // Its first pixel
};

ClipTile GetClipTile(Shape clip, ivec2 pixel)
{
    // At the left of the grid and above it, the numbers are too large as well.
    uint grid = clip.Tiles >> 1;
    uvec2 size = Edges[grid], place = uvec2((pixel - clip.Origin) >> 4);
    if (place.x >= size.x || place.y >= size.y)
    {
        return ClipTile(CellHidden, 0, 0, ivec2(0));
    }
    uvec2 cell = Edges[grid + 1 + place.y * size.x + place.x];
    return ClipTile(cell.y & 3u, cell.x, grid - (cell.y >> 2), clip.Origin + ivec2(place) * int(TileSize));
}

// How much of a pixel is visible through a clip. Where the tile has only bytes, there is no mask, and the share of the pixel gets it.
float GetCoverageOfClip(uint index, ivec2 pixel, Box box, inout float share)
{
    Shape clip = Shapes[index];
    if (!HasTiles(clip))
    {
        return GetCoverageOfShape(clip, box);
    }

    ClipTile tile = GetClipTile(clip, pixel);
    bool isOut = (clip.Tiles & 1u) != 0;
    float inside = tile.Kind == CellInside ? 1 : 0;
    if (tile.Kind == CellEdges)
    {
        inside = GetCoverageOfEdges(tile.Data, tile.First, Box(box.Corner - vec2(tile.Corner), box.Size, box.Scale));
    }
    else if (tile.Kind == CellCoverage)
    {
        inside = GetCoverageOfBytes(tile.First, uvec2(pixel - tile.Corner));
        share *= isOut ? 1 - inside : inside;
        return 1;
    }
    return isOut ? 1 - inside : inside;
}

// The samples of a pixel that are visible through a clip whose edge cuts it.
uint GetMaskOfClip(uint index, ivec2 pixel, Box box)
{
    Shape clip = Shapes[index];
    if (!HasTiles(clip))
    {
        return GetMaskOfShape(clip, box);
    }
    ClipTile tile = GetClipTile(clip, pixel);
    uint mask = GetMaskOfEdges(tile.Data, tile.First, Box(box.Corner - vec2(tile.Corner), box.Size, box.Scale));
    return (clip.Tiles & 1u) != 0 ? ~mask & 0xFFFFu : mask;
}

// How much of a pixel is in two shapes that both cover a part of it. Their areas are exact, and of the samples only the shares count: which
// part of the one shape is in the other too. So the result is exact for the same edge, and does not jump when the second shape gets to 0 or 1.
float GetIntersection(float first, float second, uint firstMask, uint secondMask)
{
    float firstCount = float(bitCount(firstMask)), secondCount = float(bitCount(secondMask)), count = float(bitCount(firstMask & secondMask));
    if (min(firstCount, secondCount) == 0)
    {
        // Thinner than the distance of the samples. If that is so for both, it is mostly the same corner or line.
        return firstCount == secondCount ? min(first, second) : first * second;
    }

    // Each of the two says what the area is. When one of them covers the whole pixel, only the other one counts, and its area is the result.
    float area = ((1 - first) * first * count / firstCount + (1 - second) * second * count / secondCount) / (2 - first - second);
    return clamp(area, max(first + second - 1, 0), min(first, second));
}
