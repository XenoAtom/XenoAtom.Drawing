#!/bin/bash
# Draws the pictures of the front page and of the gallery of the website: parts of pages of samples/Gallery, and whole ones, as WebP.
# Needs cwebp (brew install webp, apt install webp). Give names to draw only these pictures.
#
#   eng/images/web.sh
#   eng/images/web.sh fox penguin

set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
output=$root/site/img/web
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$output"
dotnet build "$root/samples/Gallery" -c Release --nologo -v quiet
gallery=$root/samples/Gallery/bin/Release/net11.0/Gallery.dll

# name, page, left,top,width,height in units of the page, width in pixels, quality
draw() {
    local scale
    scale=$(LC_ALL=C awk -v area="$3" -v width="$4" 'BEGIN { split(area, a, ","); printf "%.6f", width / a[3] }')
    dotnet "$gallery" png "$2" --cpu --scale "$scale" --area "$3" --output "$work/$1" > /dev/null
    cwebp -quiet -q "$5" -m 6 -sharp_yuv "$work/$1/$2.png" -o "$output/$1.webp"
    echo "$1"
}

{
    # Whole pages, for the film strip and the gallery
    for page in $(dotnet "$gallery" list); do
        echo "page-$page $page 0,0,800,500 1600 80"
    done

    # The zoom into a banknote: each step shows half of the width of the one before, around the same point
    for step in 1 2 4 8 16 32 64; do
        LC_ALL=C awk -v z=$step 'BEGIN { printf "zoom-%d fine-lines %.6f,%.6f,%.6f,%.6f 1600 78\n", z, 497.52 * (1 - 1 / z), 424.73 * (1 - 1 / z), 800 / z, 500 / z }'
    done

    # The wall of the front page
    cat <<'TILES'
fox color-fonts 43,84,214,214 440 84
penguin shapes 332,100,136,136 440 84
planets shapes 482,100,136,136 440 84
lotus shapes 632,100,136,136 440 84
atom shapes 482,300,136,136 440 84
hearts shapes 632,300,136,136 440 84
squares shapes 32,300,136,136 440 84
donut paths 42,292,152,152 440 84
icons paths 614,300,136,136 440 84
crown paths 42,94,152,148 440 84
gift patterns 50,300,136,136 440 84
candy patterns 238,300,136,136 440 84
yum patterns 418,292,152,146 440 84
fish pictures 43,95,212,318 440 80
tree pictures 294,95,212,318 440 82
kaleidoscope pictures 545,95,212,318 440 80
koi surfaces 547,95,212,318 440 80
wheel transforms 36,147,232,232 440 84
van transforms 460,94,136,136 440 84
butterfly layers 301,92,198,132 440 84
paw web-shapes 50,300,136,136 440 84
sea clips 402,280,184,138 440 84
dunes masks 289,290,222,150 440 84
brush masks 548,292,206,144 440 82
waves web-shapes 617,296.5,137,137 440 84
paper filters 224,288,164,142 440 82
beach filters 600,288,164,142 440 82
neon effects 36,348,228,90 440 84
pop glyphs 301,92,198,132 440 84
sunset glyphs 301,292,198,132 440 84
ring gradients 482,102,136,136 440 84
sphere gradients 334,104,132,132 440 84
galaxy gradients 482,302,136,136 440 84
sunrise gradients 34,104,132,132 440 84
spiral strokes 614,300,136,136 440 84
stitches strokes 234,296,144,144 440 84
cabin live-images 372,100,372,210 640 82
rosette fine-lines 48,92,314,314 560 70
ampersand typography 30,28,342,342 640 82
lanterns music-player 54,50,258,258 640 82
solar animation 250,130,300,240 640 82
greetings typography 374,16,424,376 900 82
glass backdrops 40,92,720,372 1200 80
cards planes 54,102,396,322 900 84
moving live-images 0,71,800,411 1200 82
lake poster 0,204,800,296 1600 82
scene masks 542.5,92.5,217,144 640 82
TILES
} > "$work/list"

if [ $# -gt 0 ]; then
    printf '%s\n' "$@" > "$work/names"
    awk 'NR == FNR { names[$1]; next } $1 in names' "$work/names" "$work/list" > "$work/chosen"
    mv "$work/chosen" "$work/list"
fi

if [ $# -eq 0 ]; then
    cwebp -quiet -q 84 -m 6 -sharp_yuv -crop 100 80 1080 600 "$root/img/hello-drawing.png" -o "$output/hello.webp"
fi

export -f draw
export gallery output work
xargs -P 4 -L 1 bash -c 'draw "$@"' _ < "$work/list"
