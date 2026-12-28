#version 460

layout(push_constant) uniform Constants { vec4 Source; };
layout(location = 0) out vec4 OutColor;

void main()
{
    OutColor = Source;
}
