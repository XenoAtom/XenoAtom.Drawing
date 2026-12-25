// The shapes of a layer with joined edges. A pixel has the 16 samples of TileCoverage.glsl, and a shape writes the ones that it covers, with its
// whole color. So where two shapes share an edge, nothing of what is below them is left. The target only has 4 samples for a pixel, because not
// every device has more. So the layer is drawn 4 times, with other samples each time.

layout(push_constant) uniform Constants
{
    layout(offset = 16) uint FirstSample; // Of the 4 that are drawn
};

// The edges of two shapes can be rounded differently, by one step of their tiles. So what is visible of each is larger by this part of a pixel,
// which is two steps, and no sample is lost between them. What a clip hides is smaller.
const float Margin = 1.0 / 1024;

uint GetMaskOfMovedEdges(uint data, uint first, vec2 pixel, bool isSmaller)
{
    // The winding numbers if all edges are moved to the left, and to the right. What is inside of one of the two is inside of the larger shape, and
    // what is inside of both is inside of the smaller one.
    ivec4 left[4], right[4];
    int winding = GetWinding(data);
    for (int i = 0; i < 4; i++)
    {
        left[i] = right[i] = ivec4(winding);
    }
    uint count = (data >> 16) & 0xFFu;
    Box box = Box(pixel, vec2(1), vec2(1));
    for (uint i = 0; i < count; i++)
    {
        vec4 edge = ToBox(Edges[first + i], box);
        if (max(edge.y, edge.w) <= 0 || min(edge.y, edge.w) >= 1 || edge.y == edge.w)
        {
            continue;
        }
        float slope = (edge.z - edge.x) / (edge.w - edge.y), margin = Margin * (1 + abs(slope));
        for (int j = 0; j < 4; j++)
        {
            vec4 rows = SampleRows[j], distances = edge.x + (rows - edge.y) * slope - SampleColumns[j];
            ivec4 change = ivec4(notEqual(lessThanEqual(vec4(edge.y), rows), lessThanEqual(vec4(edge.w), rows))) * (edge.y < edge.w ? 1 : -1);
            left[j] += change * ivec4(lessThanEqual(distances, vec4(margin)));
            right[j] += change * ivec4(lessThanEqual(distances, vec4(-margin)));
        }
    }
    bool isEvenOdd = ((data >> 24) & FlagEvenOdd) != 0;
    uint maskOfLeft = GetMask(left, isEvenOdd), maskOfRight = GetMask(right, isEvenOdd);
    return isSmaller ? maskOfLeft & maskOfRight : maskOfLeft | maskOfRight;
}

uint GetMaskOfLargerShape(Shape shape, Box box)
{
    vec2 margin = Margin * (abs(shape.Matrix.xy) + abs(shape.Matrix.zw));
    shape.HalfSize += margin;
    shape.Inset += 2 * margin; // The inner one gets smaller
    shape.RadiusX += mix(vec4(0), vec4(margin.x), greaterThan(shape.RadiusX, vec4(0)));
    shape.RadiusY += mix(vec4(0), vec4(margin.y), greaterThan(shape.RadiusY, vec4(0)));
    return GetMaskOfShape(shape, box);
}

uint GetMaskOfRect(vec4 rect, vec2 pixel)
{
    bvec4 isInside[4];
    rect += vec4(-Margin, -Margin, Margin, Margin) - pixel.xyxy;
    for (int i = 0; i < 4; i++)
    {
        isInside[i] = bvec4(uvec4(greaterThanEqual(SampleColumns[i], rect.xxxx)) & uvec4(lessThanEqual(SampleColumns[i], rect.zzzz))
            & uvec4(greaterThanEqual(SampleRows[i], rect.yyyy)) & uvec4(lessThanEqual(SampleRows[i], rect.wwww)));
    }
    return ToMask(isInside[0], isInside[1], isInside[2], isInside[3]);
}

// The samples of the pixel that the shape and its clips leave. What only has a coverage, such as small text, multiplies the share.
uint GetSamples(vec4 color, out float share)
{
    vec2 pixel = floor(gl_FragCoord.xy);
    Box box = Box(pixel, vec2(1), vec2(1));
    uint mask = (InTile.w & 1u) != 0 ? GetMaskOfRect(InClip, pixel) : 0xFFFFu, kind = InTile.x;
    share = 1;
    if (kind == KindEdges)
    {
        mask &= GetMaskOfMovedEdges(InTile.y, InTile.z, pixel - vec2(InCorner), false);
    }
    else if (kind >= KindShape)
    {
        mask &= GetMaskOfLargerShape(Shapes[InTile.z], box);
    }
    else if (kind == KindAtlas)
    {
        share = texelFetch(Atlas, ivec2(InTile.z & 0xFFFFu, InTile.z >> 16) + ivec2(pixel) - InCorner, 0).r;
    }
    else if (kind == KindCoverage)
    {
        share = GetCoverageOfBytes(InTile.z, uvec2(pixel) - InCorner);
    }
    float weight = ((InTile.w >> 1) & 0xFFu) / 255.0;
    if (weight > 0)
    {
        share = GetWeightedCoverage(share, clamp(dot(color.rgb, vec3(0.2126, 0.7152, 0.0722)) / max(color.a, MinAlpha), 0, 1), weight);
    }

    for (uint i = InClipShape; i != None; i = Shapes[i].Next)
    {
        Shape clip = Shapes[i];
        if (!HasTiles(clip))
        {
            mask &= GetMaskOfLargerShape(clip, box);
            continue;
        }
        ClipTile tile = GetClipTile(clip, ivec2(pixel));
        bool isOut = (clip.Tiles & 1u) != 0;
        if (tile.Kind == CellCoverage)
        {
            float inside = GetCoverageOfBytes(tile.First, uvec2(ivec2(pixel) - tile.Corner));
            share *= isOut ? 1 - inside : inside;
            continue;
        }
        uint inside = tile.Kind == CellEdges ? GetMaskOfMovedEdges(tile.Data, tile.First, pixel - vec2(tile.Corner), isOut) : tile.Kind == CellInside ? 0xFFFFu : 0;
        mask &= isOut ? ~inside & 0xFFFFu : inside;
    }
    return mask;
}

void main()
{
    vec4 color = GetColor(InColor);
    float share = 1;
    uint mask = InTile.x == KindWhole ? 0xFu : (GetSamples(color, share) >> FirstSample) & 0xFu;
    if (mask == 0 || share <= 0)
    {
        discard;
    }
    gl_SampleMask[0] = int(mask);
    OutColor = color * share;
}
