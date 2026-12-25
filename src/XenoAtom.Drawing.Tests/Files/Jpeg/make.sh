#!/bin/sh
# Makes the files of this folder with the tools of libjpeg-turbo, and samples.txt with the hashes of what its decoder gives for them.
# Crops start at multiples of 16, because djpeg moves other ones.
# The photo was The Blue Marble of NASA, which is in the public domain, with 3000 x 3000 pixels:
# https://commons.wikimedia.org/wiki/File:The_Blue_Marble_(remastered).jpg
# usage: make.sh <a large photo as JPEG> <an empty folder for temporary files>
set -e
photo=$1
temp=$2
cd "$(dirname "$0")"
cc -O2 -Wall jpeg-cmyk.c -I"${JPEG_ROOT:-/usr}/include" -L"${JPEG_ROOT:-/usr}/lib" -ljpeg -o "$temp/jpeg-cmyk"

djpeg -pnm -crop 123x85+1216+1136 "$photo" >"$temp/photo.ppm"

# The same pixels for the tests of the encoder.
djpeg -png -crop 123x85+1216+1136 -outfile photo.png "$photo"

make() {
    name=$1
    shift
    cjpeg -quality 85 "$@" -outfile "$name.jpg" "$temp/photo.ppm"
}
make 444 -sample 1x1
make 422 -sample 2x1
make 440 -sample 1x2
make 420 -sample 2x2
make 411 -sample 4x1
make 410 -sample 4x2
make 441 -sample 1x4
make 421-chroma -sample 2x2,2x1,1x2
make 420-q100 -sample 2x2 -quality 100 -optimize
make 420-q5 -sample 2x2 -quality 5
make 420-restart-units -sample 2x2 -restart 3B
make 422-restart-rows -sample 2x1 -restart 1
make gray -grayscale
make gray-restart -grayscale -restart 5B
make rgb -rgb
make progressive-420 -sample 2x2 -progressive
make progressive-444-restart -sample 1x1 -progressive -restart 7B
make progressive-gray -grayscale -progressive
make progressive-440-q98 -sample 1x2 -progressive -quality 98

# A scan for each component, and one with single coefficients and many steps for their bits.
printf '0;\n1;\n2;\n' >"$temp/planar.txt"
jpegtran -scans "$temp/planar.txt" -outfile planar-420.jpg 420.jpg
printf '0 1 2: 0-0, 0, 3;\n0: 1-1, 0, 2;\n0: 2-63, 0, 4;\n1: 1-63, 0, 3;\n2: 1-63, 0, 1;\n0 1 2: 0-0, 3, 2;\n0: 2-63, 4, 3;\n0: 2-63, 3, 2;\n0: 1-63, 2, 1;\n1: 1-63, 3, 2;\n1: 1-63, 2, 1;\n0 1 2: 0-0, 2, 1;\n0 1 2: 0-0, 1, 0;\n0: 1-63, 1, 0;\n1: 1-63, 1, 0;\n2: 1-63, 1, 0;\n' >"$temp/steps.txt"
jpegtran -progressive -scans "$temp/steps.txt" -outfile progressive-steps.jpg 420.jpg

"$temp/jpeg-cmyk" cmyk <"$temp/photo.ppm" >cmyk.jpg
"$temp/jpeg-cmyk" ycck <"$temp/photo.ppm" >ycck.jpg

# The borders are where upsampling differs. These are the first pixels of the photo.
for size in 1x1 2x2 3x3 4x1 1x9 5x17 16x16 17x16 33x31; do
    djpeg -pnm -crop "$size+1216+1136" "$photo" >"$temp/$size.ppm" 2>/dev/null
    for sample in 2x2 2x1 1x2; do
        cjpeg -quality 90 -sample $sample -outfile "size-$size-$sample.jpg" "$temp/$size.ppm"
    done
done

for file in *.jpg; do
    # Pixels with inks become red, green and blue without asking for it.
    case $file in cmyk*|ycck*) colors= ;; *) colors=-rgb ;; esac
    for scale in 8 4 2 1; do
        djpeg -dct int -pnm $colors -scale $scale/8 -outfile "$temp/pixels.ppm" "$file"
        size=$(sed -n 2p "$temp/pixels.ppm" | tr ' ' x)
        hash=$(tail -c $(($(echo "$size" | tr x '*') * 3)) "$temp/pixels.ppm" | shasum -a 256 | cut -c 1-64)
        echo "$file $scale $size $hash"
    done
done >samples.txt
