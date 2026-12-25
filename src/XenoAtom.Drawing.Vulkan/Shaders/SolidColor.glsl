// The color of a pixel that is completely inside. Solid.frag and the ones with images include it.
#include "Shared.glsl"

layout(location = 0) flat in vec4 InColor;

layout(location = 0) out vec4 OutColor;

#include "Paint.glsl"

void main()
{
    OutColor = GetColor(InColor);
}
