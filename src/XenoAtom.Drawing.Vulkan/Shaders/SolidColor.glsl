// The color of a pixel that is completely inside. Solid.frag, Area.frag and the ones with images include it.
#include "Shared.glsl"

#ifdef IS_AREA
// The draw call has only this area. If the GPU knows that all pixels have the same paint, it reads it once: a gradient takes 13 to 26 % less time, and an
// image less than half.
layout(push_constant) uniform Constants
{
    layout(offset = 16) vec4 InColor; // GpuAreaConstants: after the constants of the vertex shader
};
#else
layout(location = 0) flat in vec4 InColor;
#endif

layout(location = 0) out vec4 OutColor;

#include "Paint.glsl"

void main()
{
    OutColor = GetColor(InColor);
}
