#version 460
#extension GL_EXT_samplerless_texture_functions : require

// Adds the part that some samples of each pixel have in its color.

layout(set = 0, binding = 0) uniform texture2DMS Source;

layout(location = 0) out vec4 OutColor;

const int SamplesPerDraw = 4;
const int SamplesPerPixel = 16;

void main()
{
    vec4 sum = vec4(0);
    for (int i = 0; i < SamplesPerDraw; i++)
    {
        sum += texelFetch(Source, ivec2(gl_FragCoord.xy), i);
    }
    OutColor = sum / SamplesPerPixel;
}
