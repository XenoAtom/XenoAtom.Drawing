/* Writes a PPM file as a JPEG file with four components, which cjpeg cannot do. The inks are stored as Adobe does: 255 is no ink.
   cc jpeg-cmyk.c -ljpeg -o jpeg-cmyk && ./jpeg-cmyk cmyk|ycck <input.ppm >output.jpg */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <jpeglib.h>

int main(int argc, char **argv)
{
    int width, height, max;
    if (argc != 2 || scanf("P6 %d %d %d", &width, &height, &max) != 3 || max != 255 || getchar() == EOF)
        return 1;

    struct jpeg_compress_struct file;
    struct jpeg_error_mgr errors;
    file.err = jpeg_std_error(&errors);
    jpeg_create_compress(&file);
    jpeg_stdio_dest(&file, stdout);
    file.image_width = width;
    file.image_height = height;
    file.input_components = 4;
    file.in_color_space = JCS_CMYK;
    jpeg_set_defaults(&file);
    jpeg_set_colorspace(&file, strcmp(argv[1], "ycck") == 0 ? JCS_YCCK : JCS_CMYK);
    jpeg_set_quality(&file, 85, TRUE);
    jpeg_start_compress(&file, TRUE);

    unsigned char *row = malloc((size_t)width * 4);
    for (int y = 0; y < height; y++) {
        for (int x = 0; x < width; x++) {
            /* Some black everywhere, so that all four components have a meaning. */
            int black = 128 + (x * 5 + y * 3) % 128;
            for (int i = 0; i < 3; i++) {
                int value = getchar();
                row[x * 4 + i] = value * 255 / black > 255 ? 255 : value * 255 / black;
            }
            row[x * 4 + 3] = black;
        }
        JSAMPROW rows[1] = { row };
        jpeg_write_scanlines(&file, rows, 1);
    }
    jpeg_finish_compress(&file);
    return 0;
}
