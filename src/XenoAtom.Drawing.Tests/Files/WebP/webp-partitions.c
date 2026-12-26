// Encodes a photo with 8 partitions, which cwebp has no option for.
// usage: webp-partitions <PPM file >WebP file
#include <stdio.h>
#include <stdlib.h>
#include <webp/encode.h>

int main(void)
{
    int width, height;
    if (scanf("P6 %d %d 255%*1[\n]", &width, &height) != 2) return 1;
    uint8_t *pixels = malloc(width * height * 3);
    if (fread(pixels, 3, width * height, stdin) != (size_t)(width * height)) return 1;

    WebPConfig config;
    WebPPicture picture;
    WebPMemoryWriter writer;
    if (!WebPConfigPreset(&config, WEBP_PRESET_DEFAULT, 60) || !WebPPictureInit(&picture)) return 1;
    config.partitions = 3;
    config.method = 2; // Slower methods have a single partition.
    picture.width = width;
    picture.height = height;
    WebPMemoryWriterInit(&writer);
    picture.writer = WebPMemoryWrite;
    picture.custom_ptr = &writer;
    if (!WebPPictureImportRGB(&picture, pixels, width * 3) || !WebPEncode(&config, &picture)) return 1;
    fwrite(writer.mem, 1, writer.size, stdout);
    return 0;
}
