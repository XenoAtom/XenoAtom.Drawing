#version 460
#extension GL_GOOGLE_include_directive : require
#extension GL_EXT_samplerless_texture_functions : require

// Brings a finished picture into its target, over what is there or over a background that replaces it.

layout(set = 0, binding = 0) uniform texture2D Source;

layout(push_constant) uniform Constants
{
    vec4 Background;
    int Conversion;
    int HasBackground;
};

const int ToSrgb = 1;
const int ToLinear = 2;

layout(location = 0) out vec4 OutColor;

#include "Srgb.glsl"

void main()
{
    vec4 color = texelFetch(Source, ivec2(gl_FragCoord.xy), 0);
    if (HasBackground != 0)
    {
        color += Background * (1 - color.a);
    }
    else if (color.a <= 0)
    {
        discard;
    }
    if (Conversion != 0 && color.a > 0)
    {
        vec3 light = color.rgb / color.a;
        color.rgb = (Conversion == ToSrgb ? Encode(light) : Decode(light)) * color.a;
    }
    OutColor = color;
}
