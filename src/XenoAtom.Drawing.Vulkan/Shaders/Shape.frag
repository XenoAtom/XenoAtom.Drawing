#version 460
#extension GL_GOOGLE_include_directive : require
#include "Shared.glsl"

layout(set = 0, binding = 3, std430) readonly buffer EdgeBuffer { uvec2 Edges[]; };

layout(location = 0) flat in vec4 InColor;
layout(location = 1) flat in uvec4 InTile;
layout(location = 2) flat in ivec2 InCorner;
layout(location = 3) flat in vec4 InClip;

layout(location = 0) out vec4 OutColor;

// The part of the pixel that is inside of the clip: all positions are from its corner, and its size is 1.
struct Box
{
    vec2 Corner;
    vec2 Scale;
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

// The winding numbers at the samples tell whether contours overlap in the pixel. Then the share of the samples that are inside is the result.
float GetInsideOfSamples(float area, int winding, uint first, uint count, bool isEvenOdd, Box box)
{
    ivec4 windings[4] = ivec4[](ivec4(winding), ivec4(winding), ivec4(winding), ivec4(winding));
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

    ivec4 low = min(min(windings[0], windings[1]), min(windings[2], windings[3]));
    ivec4 high = max(max(windings[0], windings[1]), max(windings[2], windings[3]));
    if (max(max(high.x, high.y), max(high.z, high.w)) - min(min(low.x, low.y), min(low.z, low.w)) <= 1)
    {
        return GetInside(area, isEvenOdd);
    }

    int mask = isEvenOdd ? 1 : -1;
    ivec4 inside = ivec4(notEqual(windings[0] & mask, ivec4(0))) + ivec4(notEqual(windings[1] & mask, ivec4(0)))
        + ivec4(notEqual(windings[2] & mask, ivec4(0))) + ivec4(notEqual(windings[3] & mask, ivec4(0)));
    return float(inside.x + inside.y + inside.z + inside.w) / 16;
}

float GetCoverageOfEdges(Box box)
{
    int winding = int(InTile.y << 16) >> 16;
    uint count = (InTile.y >> 16) & 0xFFu, flags = InTile.y >> 24, first = InTile.z;
    bool isEvenOdd = (flags & FlagEvenOdd) != 0;

    // One edge divides the pixel into two parts, and so do two that meet, here or elsewhere. Only others can overlap.
    float area = winding;
    int inside = 0;
    uint last = 0;
    bool mayOverlap = false;
    for (uint i = 0; i < count; i++)
    {
        uvec2 edge = Edges[first + i];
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

void main()
{
    ivec2 pixel = ivec2(gl_FragCoord.xy);
    vec2 local = vec2(pixel - InCorner);
    Box box = Box(local, vec2(1));
    float coverage = 1;
    if (InTile.w != 0)
    {
        vec2 start = clamp(InClip.xy - vec2(pixel), 0, 1), size = clamp(InClip.zw - vec2(pixel), 0, 1) - start;
        coverage = size.x * size.y;
        if (coverage <= 0)
        {
            discard;
        }
        box = Box(local + start, 1 / size);
    }

    if (InTile.x == KindEdges)
    {
        coverage *= GetCoverageOfEdges(box);
    }
    else if (InTile.x == KindCoverage)
    {
        uvec2 bytes = Edges[InTile.z + uint(local.y) * 2 + (uint(local.x) >> 3)];
        uint x = uint(local.x) & 7u;
        coverage *= float(((x < 4 ? bytes.x : bytes.y) >> ((x & 3u) * 8)) & 0xFFu) / 255;
    }
    OutColor = InColor * coverage;
}
