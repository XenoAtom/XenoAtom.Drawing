// The color of a pixel that is completely inside. Solid.frag, Area.frag and the ones with images include it.
#include "Shared.glsl"
#include "SourceOver.glsl"

#ifdef IS_AREA
// The draw call has only this area. If the GPU knows that all pixels have the same paint, it reads it once. On an Apple M4 Pro, a transparent layer with a
// gradient takes 17 to 35 % less time than with the shader for all shapes, and one with an image 50 to 68 % less.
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
    OutColor = ForSourceOver(GetColor(InColor));
}
