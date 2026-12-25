// Writes the samples of a PNG file as libpng decodes them, without any conversion of colors: at least 8 bits, palettes and transparent
// colors expanded, 16 bits with the low byte first. The first line of stderr has the size and the number of channels and bits.
//
//   cc png-samples.c $(pkg-config --cflags --libs libpng) -o png-samples && ./png-samples file.png | shasum -a 256
#include <png.h>
#include <stdio.h>
#include <stdlib.h>

int main(int argc, char** argv)
{
    FILE* file = argc > 1 ? fopen(argv[1], "rb") : NULL;
    if (!file) return 2;
    png_structp png = png_create_read_struct(PNG_LIBPNG_VER_STRING, NULL, NULL, NULL);
    png_infop info = png_create_info_struct(png);
    if (setjmp(png_jmpbuf(png))) return 1;
    png_init_io(png, file);
    png_read_info(png, info);
    int isPalette = png_get_color_type(png, info) == PNG_COLOR_TYPE_PALETTE;
    int hasKey = png_get_valid(png, info, PNG_INFO_tRNS) != 0;
    png_set_expand(png);
    if (isPalette && !hasKey) png_set_add_alpha(png, 255, PNG_FILLER_AFTER);
    png_set_swap(png);
    png_set_interlace_handling(png);
    png_read_update_info(png, info);
    png_uint_32 width = png_get_image_width(png, info), height = png_get_image_height(png, info);
    size_t length = png_get_rowbytes(png, info);
    png_bytep* rows = malloc(height * sizeof(png_bytep));
    for (png_uint_32 y = 0; y < height; y++) rows[y] = malloc(length);
    png_read_image(png, rows);
    png_read_end(png, NULL);
    fprintf(stderr, "%u %u %d %d\n", width, height, png_get_channels(png, info), png_get_bit_depth(png, info));
    for (png_uint_32 y = 0; y < height; y++) fwrite(rows[y], 1, length, stdout);
    return 0;
}
