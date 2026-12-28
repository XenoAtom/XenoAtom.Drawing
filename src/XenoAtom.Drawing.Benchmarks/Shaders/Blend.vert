#version 460

// One triangle over the whole target, one that ends between columns 4 and 5,
// or two whose common edge crosses the 2 by 2 group at (4, 4) on an 8 by 8 target.
const vec2 vertices[12] = vec2[](
    vec2(-1, -1), vec2(3, -1), vec2(-1, 3),
    vec2(0.25, -1), vec2(0.25, 3), vec2(-4, -1),
    vec2(-0.25, -2), vec2(0.75, 2), vec2(-8, 2),
    vec2(0.75, 2), vec2(-0.25, -2), vec2(8, -2));

void main()
{
    gl_Position = vec4(vertices[gl_VertexIndex], 0, 1);
}
