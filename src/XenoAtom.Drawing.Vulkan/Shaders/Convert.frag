#version 460
#extension GL_EXT_samplerless_texture_functions : require

// Brings a finished picture into its target, over what is there.

layout(set = 0, binding = 0) uniform texture2D Source;

layout(push_constant) uniform Constants
{
    int Conversion;
};

const int ToSrgb = 1;
const int ToLinear = 2;

layout(location = 0) out vec4 OutColor;

// Numbers below 0 belong to colors outside of sRGB, and both functions are symmetric there.
vec3 Encode(vec3 color)
{
    vec3 value = abs(color);
    return sign(color) * mix(1.055 * pow(value, vec3(1 / 2.4)) - 0.055, value * 12.92, lessThanEqual(value, vec3(0.0031308)));
}

vec3 Decode(vec3 color)
{
    vec3 value = abs(color);
    return sign(color) * mix(pow((value + 0.055) / 1.055, vec3(2.4)), value / 12.92, lessThanEqual(value, vec3(0.04045)));
}

void main()
{
    vec4 color = texelFetch(Source, ivec2(gl_FragCoord.xy), 0);
    if (color.a <= 0)
    {
        discard;
    }
    if (Conversion != 0)
    {
        vec3 light = color.rgb / color.a;
        color.rgb = (Conversion == ToSrgb ? Encode(light) : Decode(light)) * color.a;
    }
    OutColor = color;
}
