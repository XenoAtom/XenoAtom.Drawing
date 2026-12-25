#version 460
#extension GL_GOOGLE_include_directive : require
#include "Shared.glsl"

layout(location = 0) flat in vec4 InColor;

layout(location = 0) out vec4 OutColor;

#include "Paint.glsl"

void main()
{
    OutColor = GetColor(InColor);
}
