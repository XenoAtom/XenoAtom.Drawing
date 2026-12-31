// The shapes of a seamless layer in a pixel, from the front to the back. Of its 16 samples, only the light that each still lets through is kept. So
// where two shapes share an edge, nothing of what is below them is left, and no target has the samples.
#include "ShapeSamples.glsl"

layout(set = 0, binding = 0, std430) readonly buffer InstanceBuffer { Instance Instances[]; };
layout(set = 0, binding = 1, std430) readonly buffer DrawBuffer { Draw Draws[]; };
layout(set = 0, binding = 2, std430) readonly buffer ClipBuffer { Clip Clips[]; };
layout(set = 0, binding = 8, std430) readonly buffer EntryBuffer { CellEntry Entries[]; };

// What no target can show any more.
const float MinShare = 1.0 / 16777216;

// The next entry of a list. After the last one, there is no instance.
CellEntry GetEntry(uint index, uint end)
{
    return index < end ? Entries[index] : CellEntry(0, 0);
}

bool IsInBox(uint box, uvec2 pixel)
{
    return pixel.x >= (box & 0xFFu) && pixel.y >= ((box >> 8) & 0xFFu) && pixel.x <= ((box >> 16) & 0xFFu) && pixel.y <= box >> 24;
}

void SetInstance(uint index)
{
    Instance instance = Instances[index];
    Draw draw = Draws[instance.Draw & 0xFFFFFFu];
    Clip clip = Clips[draw.Clip];
    InColor = draw.Color;
    InTile = GetTile(instance, draw, clip);
    InCorner = GetCorner(instance, draw);
    InClip = clip.Rect;
    InClipShape = clip.Shape;
}

void main()
{
    // Both lists have the last instance first, so the next one is the later of their two next ones.
    uvec2 pixel = uvec2(gl_FragCoord.xy), pixelInCell = pixel % CellSize, pixelInBlock = pixel % BlockSize;
    uint next = InLists.x, end = InLists.x + InLists.y, nextOfBlock = InLists.z, endOfBlock = InLists.z + InLists.w;
    CellEntry entry = GetEntry(next, end), entryOfBlock = GetEntry(nextOfBlock, endOfBlock);
    vec4 shares[4] = vec4[](vec4(1), vec4(1), vec4(1), vec4(1)), result = vec4(0);
    float sum = 16;
    while (sum > MinShare && (entry.Instance | entryOfBlock.Instance) != 0)
    {
        uint index = max(entry.Instance, entryOfBlock.Instance);
        bool isInBox;
        if (index == entry.Instance)
        {
            isInBox = IsInBox(entry.Box, pixelInCell);
            entry = GetEntry(++next, end);
        }
        else
        {
            isInBox = IsInBox(entryOfBlock.Box, pixelInBlock);
            entryOfBlock = GetEntry(++nextOfBlock, endOfBlock);
        }
        if (!isInBox)
        {
            continue;
        }

        SetInstance(index - 1);
        vec4 color = GetColor(InColor);
        float share = 1;
        uint mask = InTile.x == KindWhole ? 0xFFFFu : GetSamples(color, share);
        if (mask == 0 || share <= 0)
        {
            continue;
        }
        color *= share;
        if (mask == 0xFFFFu)
        {
            result += color * (sum / 16);
            float rest = 1 - color.a;
            for (int i = 0; i < 4; i++)
            {
                shares[i] *= rest;
            }
            sum *= rest;
            continue;
        }
        float covered = 0, left = 0;
        for (int i = 0; i < 4; i++)
        {
            vec4 inside = mix(vec4(0), shares[i], notEqual(uvec4(mask >> (4 * i)) & uvec4(1, 2, 4, 8), uvec4(0)));
            covered += dot(inside, vec4(1));
            shares[i] -= inside * color.a;
            left += dot(shares[i], vec4(1));
        }
        result += color * (covered / 16);
        sum = left;
    }
    OutColor = result;
}
