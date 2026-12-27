// Perspective-projected plane fragment shader. PlaneWithImage.frag and PlaneWithImages.frag include this file.
// Structure matches GpuPlanePaint in GpuPaint.cs (64 bytes, Flags at offset 24, Texture at offset 28).
#include "Rounding.glsl"
#include "Shared.glsl"
#include "Srgb.glsl"

const uint TargetEncoded = 1;
const uint TargetClipped = 2;
const float MinAlpha = 1.17549435e-38;

struct PlanePaint
{
    vec4 Col0And1Lo; // H00, H01, H02, H10
    vec2 Col1Hi;     // H11, H12
    uint Flags;
    uint Texture;
    vec4 Col2AndLod; // H20, H21, H22, MaxLevel
    vec2 Origin;
    uint PageWidth;
    uint PageHeight;
};

layout(set = 0, binding = 3, std430) readonly buffer ShapeBuffer { Shape Shapes[]; };
layout(set = 0, binding = 4, std430) readonly buffer EdgeBuffer { uvec2 Edges[]; };
layout(set = 0, binding = 5) uniform texture2D Atlas;
layout(set = 0, binding = 6, std430) readonly buffer PlaneBuffer { PlanePaint Planes[]; };

layout(set = 1, binding = 0) uniform sampler ImageSampler;
#ifdef HAS_TEXTURE_ARRAY
layout(set = 1, binding = 1) uniform texture2D Textures[];
#define TEXTURE(index) Textures[nonuniformEXT(index)]
#else
layout(set = 1, binding = 1) uniform texture2D Textures;
#define TEXTURE(index) Textures
#endif

layout(location = 0) flat in vec4 InColor;
layout(location = 1) flat in uvec4 InTile;
layout(location = 2) flat in ivec2 InCorner;
layout(location = 3) flat in vec4 InClip;
layout(location = 4) flat in uint InClipShape;

layout(location = 0) out vec4 OutColor;

#include "TileCoverage.glsl"

float ReadAtlas(ivec2 place)
{
    return RoundCoverage(texelFetch(Atlas, place, 0).r);
}

float GetHalfPlane(float value, vec2 gradient)
{
    gradient = abs(gradient);
    float large = max(gradient.x, gradient.y), small = min(gradient.x, gradient.y), distance = abs(value);
    if (distance <= (large - small) * 0.5)
    {
        return 0.5 - value / large;
    }
    float rest = max((large + small) * 0.5 - distance, 0);
    float share = rest * rest / max(2 * large * small, 1e-30);
    return value > 0 ? share : 1 - share;
}

float GetHalfPlane(float value, float gradient)
{
    return clamp(0.5 - value / abs(gradient), 0, 1);
}

bool IsPart(float coverage)
{
    return abs(coverage - 0.5) < 0.499;
}

vec2 GetSide(Shape shape, vec2 position)
{
    return mix(vec2(-1), vec2(1), greaterThanEqual(position, shape.Split));
}

vec2 GetRadius(Shape shape, vec2 side)
{
    vec2 x = side.y < 0 ? shape.RadiusX.xy : shape.RadiusX.wz, y = side.y < 0 ? shape.RadiusY.xy : shape.RadiusY.wz;
    return side.x < 0 ? vec2(x.x, y.x) : vec2(x.y, y.y);
}

float GetRoundedRect(vec2 position, mat2 matrix, bool isTurned, vec2 halfSize, vec2 radius, vec2 side)
{
    vec2 gradientX = vec2(matrix[0].x, matrix[1].x), gradientY = vec2(matrix[0].y, matrix[1].y);
    float width, height;
    if (isTurned)
    {
        width = GetHalfPlane(position.x - halfSize.x, gradientX) - GetHalfPlane(position.x + halfSize.x, gradientX);
        height = GetHalfPlane(position.y - halfSize.y, gradientY) - GetHalfPlane(position.y + halfSize.y, gradientY);
    }
    else
    {
        width = GetHalfPlane(position.x - halfSize.x, gradientX.x) - GetHalfPlane(position.x + halfSize.x, gradientX.x);
        height = GetHalfPlane(position.y - halfSize.y, gradientY.y) - GetHalfPlane(position.y + halfSize.y, gradientY.y);
    }
    float coverage = max(width, 0) * max(height, 0);

    vec2 fromCenter = position * side - (halfSize - radius);
    if (min(radius.x, radius.y) > 0 && min(fromCenter.x, fromCenter.y) > 0)
    {
        vec2 unit = fromCenter / radius;
        float distance = length(unit);
        vec2 normal = unit / (radius * distance) * side;
        vec2 gradient = normal.x * gradientX + normal.y * gradientY;
        float scale = determinant(matrix) / (radius.x * radius.y);
        coverage = min(coverage, GetHalfPlane(distance - 1 + scale * scale / (24 * dot(gradient, gradient)), gradient));
    }
    return coverage;
}

float GetCoverageOfShape(Shape shape, Box box)
{
    mat2 matrix = mat2(shape.Matrix.xy, shape.Matrix.zw);
    vec2 position = matrix * (box.Corner - vec2(shape.Origin) + box.Size * 0.5) + shape.Offset;
    matrix = mat2(matrix[0] * box.Size.x, matrix[1] * box.Size.y);
    vec2 side = GetSide(shape, position), radius = GetRadius(shape, side), inner = shape.HalfSize - shape.Inset;
    bool isTurned = shape.Matrix.y != 0 || shape.Matrix.z != 0;
    float coverage = GetRoundedRect(position, matrix, isTurned, shape.HalfSize, radius, side);
    if (min(inner.x, inner.y) > 0)
    {
        coverage -= GetRoundedRect(position, matrix, isTurned, inner, max(radius - shape.Inset, 0), side);
    }
    return clamp(coverage, 0, 1);
}

bvec4 IsInRoundedRect(vec4 x, vec4 y, vec2 halfSize, vec2 radius)
{
    vec4 cornerX = max(x - (halfSize.x - radius.x), 0) / max(radius.x, 1e-30), cornerY = max(y - (halfSize.y - radius.y), 0) / max(radius.y, 1e-30);
    bvec4 isInCorner = lessThanEqual(cornerX * cornerX + cornerY * cornerY, vec4(1));
    bvec4 isInRect = lessThanEqual(max(x - halfSize.x, y - halfSize.y), vec4(0));
    bvec4 isNoCorner = lessThanEqual(min(cornerX, cornerY), vec4(0));
    return bvec4(uvec4(isInRect) & (uvec4(isInCorner) | uvec4(isNoCorner)));
}

uint GetMaskOfShape(Shape shape, Box box)
{
    mat2 matrix = mat2(shape.Matrix.xy, shape.Matrix.zw);
    vec2 center = matrix * (box.Corner - vec2(shape.Origin) + box.Size * 0.5) + shape.Offset;
    vec2 radius = GetRadius(shape, GetSide(shape, center)), inner = shape.HalfSize - shape.Inset;
    bool hasInner = min(inner.x, inner.y) > 0;
    bvec4 isInside[4];
    for (int i = 0; i < 4; i++)
    {
        vec4 columns = (SampleColumns[i] - 0.5) * box.Size.x, rows = (SampleRows[i] - 0.5) * box.Size.y;
        vec4 x = center.x + matrix[0].x * columns + matrix[1].x * rows, y = center.y + matrix[0].y * columns + matrix[1].y * rows;
        x = mix(-x, x, greaterThanEqual(x, vec4(shape.Split.x)));
        y = mix(-y, y, greaterThanEqual(y, vec4(shape.Split.y)));
        isInside[i] = IsInRoundedRect(x, y, shape.HalfSize, radius);
        if (hasInner)
        {
            isInside[i] = bvec4(uvec4(isInside[i]) & (1u - uvec4(IsInRoundedRect(x, y, inner, max(radius - shape.Inset, 0)))));
        }
    }
    return ToMask(isInside[0], isInside[1], isInside[2], isInside[3]);
}

#include "ClipCoverage.glsl"

vec4 SamplePlaneLevel(PlanePaint plane, int level, vec2 place)
{
    ivec2 pageSize = ivec2(plane.PageWidth, plane.PageHeight);
    ivec2 levelSize = max(pageSize >> level, ivec2(1));
    vec2 p = place * (vec2(levelSize) / vec2(pageSize));
    p = floor(clamp(p, -1e9, 1e9) * 256.0 + 0.5) * (1.0 / 256.0) - 0.5;
    ivec2 base = ivec2(floor(p));
    vec2 f = p - vec2(base);
    ivec2 maxCoord = levelSize - 1;
    ivec2 c0 = clamp(base, ivec2(0), maxCoord);
    ivec2 c1 = clamp(base + 1, ivec2(0), maxCoord);
    vec4 t00 = texelFetch(TEXTURE(plane.Texture), ivec2(c0.x, c0.y), level);
    vec4 t10 = texelFetch(TEXTURE(plane.Texture), ivec2(c1.x, c0.y), level);
    vec4 t01 = texelFetch(TEXTURE(plane.Texture), ivec2(c0.x, c1.y), level);
    vec4 t11 = texelFetch(TEXTURE(plane.Texture), ivec2(c1.x, c1.y), level);
    return mix(mix(t00, t10, f.x), mix(t01, t11, f.x), f.y);
}

vec4 ToTarget(vec4 color, uint flags)
{
    uint target = flags >> 16;
    bool isEncoded = (target & TargetEncoded) != 0;
    bool isClipped = (target & TargetClipped) != 0;
    if (!isEncoded && !isClipped)
    {
        return color;
    }
    if (color.a < MinAlpha)
    {
        return vec4(0);
    }
    vec3 light = color.rgb / color.a;
    if (isEncoded)
    {
        light = Encode(light);
    }
    if (isClipped)
    {
        light = clamp(light, 0.0, 1.0);
    }
    return vec4(light * color.a, color.a);
}

vec4 SamplePlane(PlanePaint plane, vec2 pixel, float opacity)
{
    vec2 d = pixel - plane.Origin;
    float qw = plane.Col0And1Lo.z * d.x + plane.Col1Hi.y * d.y + plane.Col2AndLod.z;
    if (!(qw > 0.0))
    {
        return vec4(0);
    }
    float invQw = 1.0 / qw;
    float pu = (plane.Col0And1Lo.x * d.x + plane.Col0And1Lo.w * d.y + plane.Col2AndLod.x) * invQw;
    float pv = (plane.Col0And1Lo.y * d.x + plane.Col1Hi.x * d.y + plane.Col2AndLod.y) * invQw;

    float maxLevel = plane.Col2AndLod.w;
    float lod = 0.0;
    if (maxLevel > 0.0)
    {
        // Exact quotient-rule derivatives (no dFdx/dFdy so partial frames match full frames).
        float dpuDx = (plane.Col0And1Lo.x - pu * plane.Col0And1Lo.z) * invQw;
        float dpvDx = (plane.Col0And1Lo.y - pv * plane.Col0And1Lo.z) * invQw;
        float dpuDy = (plane.Col0And1Lo.w - pu * plane.Col1Hi.y) * invQw;
        float dpvDy = (plane.Col1Hi.x - pv * plane.Col1Hi.y) * invQw;
        float rho = max(length(vec2(dpuDx, dpvDx)), length(vec2(dpuDy, dpvDy)));
        lod = rho > 1.0 ? clamp(log2(rho) - 0.5, 0.0, maxLevel) : 0.0;
    }

    int level0 = int(lod);
    float share = lod - float(level0);
    vec2 place = vec2(pu, pv);
    vec4 color = SamplePlaneLevel(plane, level0, place);
    if (share > 0.0 && level0 < int(maxLevel))
    {
        vec4 nextColor = SamplePlaneLevel(plane, level0 + 1, place);
        color = mix(color, nextColor, share);
    }
    return ToTarget(color, plane.Flags) * opacity;
}

float GetCoverage()
{
    vec2 pixel = floor(gl_FragCoord.xy);
    Box box = Box(pixel, vec2(1), vec2(1));
    float share = 1;
    if ((InTile.w & 1u) != 0)
    {
        vec2 end = clamp(InClip.zw, pixel, pixel + 1);
        box.Corner = clamp(InClip.xy, pixel, pixel + 1);
        box.Size = end - box.Corner;
        share = box.Size.x * box.Size.y;
        if (share <= 0 || min(box.Size.x, box.Size.y) <= 0)
        {
            discard;
        }
        box.Scale = 1 / box.Size;
    }

    uint kind = InTile.x;
    Box tileBox = Box(box.Corner - vec2(InCorner), box.Size, box.Scale);
    float coverage = 1, coverageOfByte = 1;
    if (kind == KindEdges)
    {
        coverage = RoundCoverage(GetCoverageOfEdges(InTile.y, InTile.z, tileBox));
    }
    else if (kind == KindAtlas)
    {
        coverageOfByte = ReadAtlas(ivec2(InTile.z & 0xFFFFu, InTile.z >> 16) + ivec2(pixel) - InCorner);
    }
    else if (kind == KindCoverage)
    {
        coverageOfByte = GetCoverageOfBytes(InTile.z, uvec2(pixel) - InCorner);
    }

    share *= coverageOfByte;

    uint mask = 0xFFFFu;
    bool hasMask = false;
    uint firstClip = None;
    for (uint i = InClipShape; i != None; i = Shapes[i].Next)
    {
        float visible = GetCoverageOfClip(i, ivec2(pixel), box, share);
        if (IsPart(visible) && IsPart(coverage))
        {
            if (!hasMask)
            {
                hasMask = true;
                if (firstClip != None)
                {
                    mask = GetMaskOfClip(firstClip, ivec2(pixel), box);
                }
                else if (kind == KindEdges)
                {
                    mask = GetMaskOfEdges(InTile.y, InTile.z, tileBox);
                }
            }
            uint clipMask = GetMaskOfClip(i, ivec2(pixel), box);
            coverage = HasTiles(Shapes[i]) && (Shapes[i].Tiles & 1u) != 0
                ? coverage - GetIntersection(coverage, 1 - visible, mask, ~clipMask & 0xFFFFu)
                : GetIntersection(coverage, visible, mask, clipMask);
            mask &= clipMask;
        }
        else
        {
            if (IsPart(visible) && coverage >= 0.999)
            {
                firstClip = i;
            }
            coverage *= visible;
        }
    }
    return coverage * share;
}

void main()
{
    uint index = uint(InColor.x);
    vec2 pixel = gl_FragCoord.xy - InColor.yz;
    vec4 color = SamplePlane(Planes[index], pixel, -InColor.a);
    float coverage = InTile.x != KindWhole ? GetCoverage() : 1.0;
    OutColor = color * coverage;
}
