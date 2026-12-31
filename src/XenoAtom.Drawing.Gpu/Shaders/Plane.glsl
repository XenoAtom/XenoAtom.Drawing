// Perspective-projected plane color sampling, included by ShapeColor.glsl when IS_PLANE is defined.
// Structure matches GpuPlanePaint in GpuPaint.cs (64 bytes, Flags at offset 24, Texture at offset 28).
#include "Srgb.glsl"

const uint TargetEncoded = 1;
const uint TargetClipped = 2;
const float MinAlpha = 1.17549435e-38;
const float LevelBias = 0.5; // Matches ImageLevels.Bias

layout(constant_id = 0) const bool IsDisplayP3 = false;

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

layout(set = 0, binding = 6, std430) readonly buffer PlaneBuffer { PlanePaint Planes[]; };

layout(set = 1, binding = 0) uniform sampler ImageSampler;
#ifdef HAS_TEXTURE_ARRAY
layout(set = 1, binding = 1) uniform texture2D Textures[TEXTURE_COUNT];
#define TEXTURE(index) Textures[nonuniformEXT(index)]
#else
layout(set = 1, binding = 1) uniform texture2D Textures;
#define TEXTURE(index) Textures
#endif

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
    return MixColors(MixColors(t00, t10, f.x), MixColors(t01, t11, f.x), f.y);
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
    if (IsDisplayP3)
    {
        light = SrgbToDisplayP3 * light;
    }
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
        // Covered edge pixel whose center crossed the inverse horizon: step toward the qw > 0 corner inside the pixel.
        d += vec2(plane.Col0And1Lo.z >= 0.0 ? 0.499 : -0.499, plane.Col1Hi.y >= 0.0 ? 0.499 : -0.499);
        qw = plane.Col0And1Lo.z * d.x + plane.Col1Hi.y * d.y + plane.Col2AndLod.z;
        if (!(qw > 0.0))
        {
            return vec4(0);
        }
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
        lod = rho > 1.0 ? clamp(log2(rho) - LevelBias, 0.0, maxLevel) : 0.0;
    }

    int level0 = int(lod);
    float share = lod - float(level0);
    vec2 place = vec2(pu, pv);
    vec4 color = SamplePlaneLevel(plane, level0, place);
    if (share > 0.0 && level0 < int(maxLevel))
    {
        vec4 nextColor = SamplePlaneLevel(plane, level0 + 1, place);
        color = MixColors(color, nextColor, share);
    }
    return ToTarget(color, plane.Flags) * opacity;
}

vec4 GetColor(vec4 raw)
{
    uint index = uint(raw.x);
    vec2 pixel = gl_FragCoord.xy - raw.yz;
    return SamplePlane(Planes[index], pixel, -raw.a);
}
