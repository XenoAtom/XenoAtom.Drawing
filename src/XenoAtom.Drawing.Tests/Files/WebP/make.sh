#!/bin/sh
# Makes the files of this folder with the encoder of libwebp, and samples.txt with the hashes of what its decoder gives for them as RGBA.
# The photo is the one of the folder Jpeg, whose note says where it comes from. Its alpha is made here.
# usage: make.sh <an empty folder for temporary files>
set -e
temp=$1
cd "$(dirname "$0")"
cwebp -quiet -lossless ../Jpeg/photo.png -o "$temp/photo.webp"
dwebp -quiet "$temp/photo.webp" -ppm -o "$temp/photo.ppm"

# Rings of transparent, half transparent and opaque pixels, and the same photo with few colors
python3 -I - "$temp" <<'PYTHON'
import math, sys
folder = sys.argv[1]
data = open(folder + '/photo.ppm', 'rb').read()
_, size, _, pixels = data.split(b'\n', 3)
width, height = map(int, size.split())
def write(name, pixel):
    with open(f'{folder}/{name}.pam', 'wb') as f:
        f.write(b'P7\nWIDTH %d\nHEIGHT %d\nDEPTH 4\nMAXVAL 255\nTUPLTYPE RGB_ALPHA\nENDHDR\n' % (width, height))
        f.write(b''.join(bytes(pixel(i % width, i // width, *pixels[i * 3:i * 3 + 3])) for i in range(width * height)))
def alpha(x, y):
    distance = math.hypot(x - 60, y - 40)
    return 255 if distance < 25 else 0 if distance > 60 else int(255 * (60 - distance) / 35)
write('alpha', lambda x, y, r, g, b: (r, g, b, alpha(x, y)))
for count, step in (2, 255), (4, 85), (16, 17), (200, 1):
    write(f'colors-{count}', lambda x, y, r, g, b: (min(g * count // 256, count - 1) * step,) * 2 + (255 - min(g * count // 256, count - 1) * step, 255))
PYTHON

make() {
    name=$1
    shift
    cwebp -quiet "$@" -o "$name.webp"
}

# With loss. The options of the filter are its strength, its sharpness and its kind.
make lossy "$temp/photo.ppm" -q 75
make lossy-q0 "$temp/photo.ppm" -q 0
make lossy-q100 "$temp/photo.ppm" -q 100
make lossy-m0 "$temp/photo.ppm" -m 0 -q 50
make lossy-m6 "$temp/photo.ppm" -m 6 -q 50
make lossy-simple-filter "$temp/photo.ppm" -q 20 -f 100 -nostrong
make lossy-simple-filter-sharp "$temp/photo.ppm" -q 20 -f 60 -sharpness 5 -nostrong
make lossy-filter "$temp/photo.ppm" -q 20 -f 100 -strong
make lossy-filter-sharp "$temp/photo.ppm" -q 20 -f 60 -sharpness 7 -strong
make lossy-no-filter "$temp/photo.ppm" -q 40 -f 0
make lossy-segments "$temp/photo.ppm" -q 40 -segments 4 -sns 100 -f 50
make lossy-one-segment "$temp/photo.ppm" -q 40 -segments 1
cc -O2 -Wall webp-partitions.c -I"${WEBP_ROOT:-/usr}/include" -L"${WEBP_ROOT:-/usr}/lib" -lwebp -o "$temp/webp-partitions"
"$temp/webp-partitions" <"$temp/photo.ppm" >lossy-partitions.webp
make lossy-gray "$temp/colors-200.pam" -q 60

# The alpha: without a compression, and with each way to predict it
make alpha-raw "$temp/alpha.pam" -q 50 -alpha_method 0
make alpha-filter-none "$temp/alpha.pam" -q 50 -alpha_filter none
make alpha-filter-fast "$temp/alpha.pam" -q 50 -alpha_filter fast
make alpha-filter-best "$temp/alpha.pam" -q 50 -alpha_filter best
make alpha-q20 "$temp/alpha.pam" -q 50 -alpha_q 20
make alpha-exact "$temp/alpha.pam" -q 50 -exact

# Without loss
make lossless "$temp/photo.ppm" -lossless
make lossless-z0 "$temp/photo.ppm" -lossless -z 0
make lossless-z9 "$temp/photo.ppm" -lossless -z 9
make lossless-near "$temp/photo.ppm" -near_lossless 40
make lossless-alpha "$temp/alpha.pam" -lossless
make lossless-alpha-exact "$temp/alpha.pam" -lossless -exact
for count in 2 4 16 200; do
    make lossless-colors-$count "$temp/colors-$count.pam" -lossless
done

# The borders are where upsampling differs.
for size in 1x1 2x2 3x3 1x17 17x1 15x16 16x16 17x16 33x31 47x5; do
    width=${size%x*}
    height=${size#*x}
    make size-$size "$temp/photo.ppm" -crop 20 10 "$width" "$height" -q 80
    make size-$size-alpha "$temp/alpha.pam" -crop 20 10 "$width" "$height" -q 30 -f 60
    make size-$size-lossless "$temp/photo.ppm" -crop 20 10 "$width" "$height" -lossless
done

for file in *.webp; do
    # Without this option, the tool adds noise to smooth areas.
    dwebp -quiet -nodither -pam "$file" -o "$temp/pixels.pam"
    size=$(sed -n '2p;3p' "$temp/pixels.pam" | cut -d ' ' -f 2 | paste -s -d x -)
    hash=$(tail -c $(($(echo "$size" | tr x '*') * 4)) "$temp/pixels.pam" | shasum -a 256 | cut -c 1-64)
    echo "$file $size $hash"
done >samples.txt
