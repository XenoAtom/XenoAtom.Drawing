#version 460
#extension GL_GOOGLE_include_directive : require
#extension GL_EXT_samplerless_texture_functions : require

// Converts a finished picture from the working target into the output primaries, curve, white level and headroom.

layout(set = 0, binding = 0) uniform texture2D Source;

layout(constant_id = 0) const uint Curve = 0; // 0: Linear/ScRgb/hw-sRGB, 1: Srgb, 2: Pq, 3: Hlg
layout(constant_id = 1) const uint Flags = 0;

const uint CurveLinear = 0u;
const uint CurveSrgb = 1u;
const uint CurvePq = 2u;
const uint CurveHlg = 3u;

const uint FlagHasMatrix = 1u;
const uint FlagDecodeSrgb = 2u;
const uint FlagClampNonNegative = 4u;
const uint FlagClampHeadroom = 8u;
const uint FlagHasBackground = 16u;
const uint FlagClampOne = 32u;
const uint FlagHalfFloat = 64u;

layout(push_constant) uniform Constants
{
    vec4 Background; // Premultiplied in working space
    vec4 Matrix0;    // Column 0 of sRGB -> output primaries, .w = Scale
    vec4 Matrix1;    // Column 1 of sRGB -> output primaries, .w = Headroom
    vec4 Matrix2;    // Column 2 of sRGB -> output primaries
};

layout(location = 0) out vec4 OutColor;

#include "Srgb.glsl"
#include "SourceOver.glsl"

// Exact Rec. 2020 <-> sRGB matrices (D65), matching ColorSpaceMatrix.
const mat3 SrgbToRec2020 = mat3(
    0.62740390, 0.06909729, 0.01639144,
    0.32928304, 0.91954040, 0.08801331,
    0.04331307, 0.01136232, 0.89559525);

const mat3 Rec2020ToSrgb = mat3(
    1.66049100, -0.12455047, -0.01815076,
    -0.58764114, 1.13289990, -0.10057890,
    -0.07284986, -0.00834942, 1.11872966);

vec3 EncodePq(vec3 y)
{
    const float m1 = 2610.0 / 16384.0;
    const float m2 = 2523.0 / 4096.0 * 128.0;
    const float c1 = 3424.0 / 4096.0;
    const float c2 = 2413.0 / 4096.0 * 32.0;
    const float c3 = 2392.0 / 4096.0 * 32.0;
    y = clamp(y, 0.0, 1.0);
    vec3 ym1 = pow(max(y, vec3(1e-38)), vec3(m1));
    ym1 = mix(ym1, vec3(0.0), lessThanEqual(y, vec3(0.0)));
    return pow(max((c1 + c2 * ym1) / (1.0 + c3 * ym1), vec3(0.0)), vec3(m2));
}

vec3 EncodeHlg(vec3 e)
{
    const float a = 0.17883277;
    const float b = 0.28466892;
    const float c = 0.55991073;
    e = clamp(e, 0.0, 1.0);
    vec3 low = sqrt(3.0 * e);
    vec3 high = a * log(max(12.0 * e - b, vec3(1e-30))) + c;
    return mix(high, low, lessThanEqual(e, vec3(1.0 / 12.0)));
}

void main()
{
    vec4 color = texelFetch(Source, ivec2(gl_FragCoord.xy), 0);
    if ((Flags & FlagHasBackground) != 0u)
    {
        color += Background * (1.0 - color.a);
    }
    else if (color.a <= 0.0)
    {
        discard;
    }

    float alpha = isnan(color.a) ? 0.0 : clamp(color.a, 0.0, 1.0);
    vec3 rgb = alpha > 0.0 ? color.rgb / alpha : vec3(0.0);
    rgb = mix(rgb, vec3(0.0), isnan(rgb));

    if ((Flags & FlagDecodeSrgb) != 0u)
    {
        rgb = Decode(rgb);
    }
    if ((Flags & FlagHasMatrix) != 0u)
    {
        rgb = mat3(Matrix0.xyz, Matrix1.xyz, Matrix2.xyz) * rgb;
        rgb = mix(rgb, vec3(0.0), isnan(rgb));
    }
    if ((Flags & FlagClampNonNegative) != 0u)
    {
        rgb = max(rgb, vec3(0.0));
    }
    if ((Flags & FlagClampHeadroom) != 0u)
    {
        if ((Flags & FlagClampNonNegative) != 0u)
        {
            rgb = min(rgb, vec3(Matrix1.w));
        }
        else
        {
            vec3 rec = SrgbToRec2020 * rgb;
            rec = mix(rec, vec3(0.0), isnan(rec));
            rgb = Rec2020ToSrgb * clamp(rec, vec3(0.0), vec3(Matrix1.w));
            rgb = mix(rgb, vec3(0.0), isnan(rgb));
        }
    }

    if (Curve == CurveLinear)
    {
        if ((Flags & FlagClampOne) != 0u)
        {
            // Hardware _SRgb target: clamp after linear premultiplication to match CPU and direct sRGB targets.
            rgb = clamp(rgb * alpha, 0.0, 1.0);
        }
        else
        {
            rgb = rgb * Matrix0.w * alpha;
            rgb = mix(rgb, vec3(0.0), isnan(rgb));
        }
    }
    else if (Curve == CurveSrgb)
    {
        rgb = Encode(clamp(rgb, 0.0, 1.0)) * alpha;
    }
    else if (Curve == CurvePq)
    {
        rgb = EncodePq(rgb * Matrix0.w) * alpha;
    }
    else
    {
        rgb = EncodeHlg(rgb * Matrix0.w) * alpha;
    }

    if ((Flags & FlagHalfFloat) != 0u)
    {
        rgb = clamp(rgb, vec3(-65504.0), vec3(65504.0));
    }
    OutColor = ForSourceOver(vec4(rgb, alpha));
}
