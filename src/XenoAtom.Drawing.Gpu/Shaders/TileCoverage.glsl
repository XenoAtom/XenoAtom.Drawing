// The coverage of a pixel from the edges of its tile. Who includes this file has the edges in a buffer with the name Edges, and Rounding.glsl.

// The part of a pixel that is inside of the rectangle of the clip. Everything below takes it for a whole pixel: it moves and scales the
// positions, and that changes no share of an area.
struct Box
{
    vec2 Corner; // In pixels of the target
    vec2 Size;
    vec2 Scale;  // 1 divided by the size
};

// Of 16 samples, each has a row and a column of its own.
const vec4 SampleRows[4] = vec4[](vec4(0.5, 1.5, 2.5, 3.5) / 16, vec4(4.5, 5.5, 6.5, 7.5) / 16, vec4(8.5, 9.5, 10.5, 11.5) / 16, vec4(12.5, 13.5, 14.5, 15.5) / 16);
const vec4 SampleColumns[4] = vec4[](vec4(13.5, 4.5, 9.5, 0.5) / 16, vec4(5.5, 14.5, 10.5, 3.5) / 16, vec4(7.5, 12.5, 1.5, 6.5) / 16, vec4(15.5, 11.5, 2.5, 8.5) / 16);

vec4 ToBox(uvec2 edge, Box box)
{
    vec4 points = vec4(edge.x & 0xFFFFu, edge.x >> 16, edge.y & 0xFFFFu, edge.y >> 16) * (1.0 / 2048);
    return (points - box.Corner.xyxy) * box.Scale.xyxy;
}

// The area at the right of an edge, with the sign of its direction, and whether the edge goes through the inside of the pixel.
float GetArea(vec4 edge, out bool isInside)
{
    float start = clamp(edge.y, 0, 1), end = clamp(edge.w, 0, 1);
    if (start == end)
    {
        isInside = start > 0 && start < 1 && min(edge.x, edge.z) < 1 && max(edge.x, edge.z) > 0; // Horizontal
        return 0;
    }

    // How much is at the right of the line, between the heights where it enters and leaves the pixel.
    float slope = (edge.z - edge.x) / (edge.w - edge.y);
    float startX = start == edge.y ? edge.x : edge.x + (start - edge.y) * slope;
    float endX = end == edge.w ? edge.z : edge.x + (end - edge.y) * slope;
    float left = min(startX, endX), right = max(startX, endX), width = right - left;
    isInside = left < 1 && right > 0;
    float first = clamp(left, 0, 1), last = clamp(right, 0, 1);
    float share = width < 1e-4
        ? clamp(1 - 0.5 * (left + right), 0, 1)
        : (min(right, 0) - min(left, 0) + (last - first) * (1 - 0.5 * (first + last))) / width;
    return (end - start) * share;
}

float GetInside(float winding, bool isEvenOdd)
{
    winding = abs(winding);
    return isEvenOdd ? abs(winding - 2 * round(winding * 0.5)) : min(winding, 1);
}

// The winding numbers at the 16 samples.
void GetWindings(int winding, uint first, uint count, Box box, out ivec4 windings[4])
{
    windings = ivec4[](ivec4(winding), ivec4(winding), ivec4(winding), ivec4(winding));
    for (uint i = 0; i < count; i++)
    {
        vec4 edge = ToBox(Edges[first + i], box);
        if (max(edge.y, edge.w) <= 0 || min(edge.y, edge.w) >= 1 || edge.y == edge.w)
        {
            continue;
        }
        float slope = (edge.z - edge.x) / (edge.w - edge.y);
        for (int j = 0; j < 4; j++)
        {
            vec4 rows = SampleRows[j];
            bvec4 isAcross = notEqual(lessThanEqual(vec4(edge.y), rows), lessThanEqual(vec4(edge.w), rows));
            bvec4 isRight = lessThanEqual(edge.x + (rows - edge.y) * slope, SampleColumns[j]);
            windings[j] += ivec4(isAcross) * ivec4(isRight) * (edge.y < edge.w ? 1 : -1);
        }
    }
}

// A bit for each sample.
uint ToMask(bvec4 a, bvec4 b, bvec4 c, bvec4 d)
{
    const uvec4 bits = uvec4(1, 2, 4, 8);
    return uint(dot(vec4(a), vec4(bits))) | (uint(dot(vec4(b), vec4(bits))) << 4) | (uint(dot(vec4(c), vec4(bits))) << 8) | (uint(dot(vec4(d), vec4(bits))) << 12);
}

uint GetMask(ivec4 windings[4], bool isEvenOdd)
{
    ivec4 mask = ivec4(isEvenOdd ? 1 : -1), zero = ivec4(0);
    return ToMask(notEqual(windings[0] & mask, zero), notEqual(windings[1] & mask, zero), notEqual(windings[2] & mask, zero), notEqual(windings[3] & mask, zero));
}

// Where the winding numbers differ by more than one, the share of the samples that are inside is the result.
float GetInsideOfSamples(float area, int winding, uint first, uint count, bool isEvenOdd, Box box)
{
    ivec4 windings[4];
    GetWindings(winding, first, count, box, windings);
    ivec4 low = min(min(windings[0], windings[1]), min(windings[2], windings[3]));
    ivec4 high = max(max(windings[0], windings[1]), max(windings[2], windings[3]));
    // A thin part repeated many times can miss every sample.
    int firstWinding = min(min(low.x, low.y), min(low.z, low.w)), lastWinding = max(max(high.x, high.y), max(high.z, high.w));
    return lastWinding - firstWinding <= 1 && area >= firstWinding - 0.5 && area <= lastWinding + 0.5
        ? GetInside(area, isEvenOdd)
        : float(bitCount(GetMask(windings, isEvenOdd))) / 16;
}

// The winding number of a tile, from the data of its instance.
int GetWinding(uint data)
{
    return ((data >> 24) & FlagBox) != 0 ? 0 : int(data << 16) >> 16;
}

// How much of a pixel of a tile is inside, if the tile has 256 bytes in place of its edges.
float GetCoverageOfBytes(uint first, uvec2 pixel)
{
    uvec2 bytes = Edges[first + pixel.y * 2 + (pixel.x >> 3)];
    uint x = pixel.x & 7u;
    return GetCoverageOfByte(((x < 4 ? bytes.x : bytes.y) >> ((x & 3u) * 8)) & 0xFFu);
}

// How much of a pixel of a tile is inside, from the data of its instance and its first edge.
float GetCoverageOfEdges(uint data, uint first, Box box)
{
    int winding = GetWinding(data);
    uint count = (data >> 16) & 0xFFu, flags = data >> 24;
    bool isEvenOdd = (flags & FlagEvenOdd) != 0;

    // One edge divides the pixel into two parts, and so do two that meet, here or elsewhere. Only others can overlap.
    float area = winding;
    int inside = 0;
    uint last = 0;
    bool mayOverlap = false;
    for (uint i = 0; i < count; i++)
    {
        uvec2 edge = Edges[first + i];
        vec2 heights = vec2(edge >> 16) * (1.0 / 2048);
        if (min(heights.x, heights.y) >= box.Corner.y + box.Size.y || max(heights.x, heights.y) <= box.Corner.y)
        {
            continue; // Most edges: this saves up to a tenth of the time
        }
        bool isInside;
        area += GetArea(ToBox(edge, box), isInside);
        if (isInside)
        {
            mayOverlap = inside > 1 || (inside == 1 && edge.x != last);
            last = edge.y;
            inside++;
        }
    }
    return mayOverlap && (flags & FlagMayOverlap) != 0 ? GetInsideOfSamples(area, winding, first, count, isEvenOdd, box) : GetInside(area, isEvenOdd);
}
