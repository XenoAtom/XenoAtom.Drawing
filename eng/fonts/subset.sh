#!/usr/bin/env bash
# Writes the fonts of the tests and of the Gallery: small parts of free fonts. See readme.md.
# Needs curl, shasum and hb-subset of HarfBuzz.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
tests="$here/../../src/XenoAtom.Drawing.Testing/Fonts"
gallery="$here/../../samples/Gallery/Fonts"
downloads="$(mktemp -d)"
trap 'rm -rf "$downloads"' EXIT

google='https://raw.githubusercontent.com/google/fonts/ba5b6e57f9ba58c967fbe54dafb5eaa12fcc77c9/ofl'
emoji='https://raw.githubusercontent.com/googlefonts/noto-emoji/3f09871afd5de7289104b2feb6192f5c196af32a/2D/fonts'

# subset <name> <url> <SHA-256 of the source> <characters> [options of hb-subset]: writes a font into the folder $output
output="$tests"
subset() {
  local name="$1" url="$2" hash="$3" characters="$4"
  shift 4
  curl -sS --fail -L -o "$downloads/$name.ttf" "$url"
  echo "$hash  $downloads/$name.ttf" | shasum -a 256 -c - > /dev/null
  hb-subset "$downloads/$name.ttf" -o "$output/$name.ttf" --unicodes="$characters" \
    --name-IDs='*' --layout-features='*' --notdef-outline --optimize "$@"
  echo "$name.ttf $(wc -c < "$output/$name.ttf")"
}

# Spaces, marks of direction, joiners and the dotted circle, which text of all scripts uses
common='20,A0,200B-200F,25CC'

# Latin with accents, some Greek and Cyrillic, marks to combine, quotes and dashes. Two axes.
subset NotoSans "$google/notosans/NotoSans%5Bwdth%2Cwght%5D.ttf" \
  bfb7bb691513f12e734dc346c03a03f784912432d7e3fa8e56efcf906fe86b3d \
  "$common,20-7E,A1-FF,131,15E,15F,162,163,218-21B,300-304,306-308,30A,30C,323,327,391-393,3B1-3B3,410-413,430-433,2010-2014,2018-201E,2026,20AC,2212,FB00-FB04,FFFD"

# All letters have the same width. Without its axes, for the text of an editor
subset NotoSansMono "$google/notosansmono/NotoSansMono%5Bwdth%2Cwght%5D.ttf" \
  2cb2adb378a8f574213e23df697050b83c54c27df465a2015552740b2769a081 \
  '20-7E,2026,2192' --variations=wdth=100,wght=400

# An axis for the optical size, and features that depend on the letters around
subset Inter "$google/inter/Inter%5Bopsz%2Cwght%5D.ttf" \
  29160a80ff49ddcab2c97711247e08b1fab27a484a329ce8b813d820dc559031 \
  '20,28-3E,41,48,56,61-7A,D7,2192' --layout-features=calt,ccmp,kern,tnum,case

subset NotoNaskhArabic "$google/notonaskharabic/NotoNaskhArabic%5Bwght%5D.ttf" \
  67b5a525a661b607971fbd3f96a81b89d3a768e74534fca84f18ac97e6fab72f \
  "$common,28,29,2E,30-39,60C,61B,61F,621-63A,640-652,660-669,670,67E,686,698,6A9,6AF,6CC"

subset NotoSansHebrew "$google/notosanshebrew/NotoSansHebrew%5Bwdth%2Cwght%5D.ttf" \
  7ef36a2c3593758cdb622e1bdef4f84523e92fbc3ccc667438dd80ff54c2de88 \
  "$common,28,29,2C-2E,30-39,5B-5D,5B0-5BC,5BE,5C1,5C2,5D0-5EA,5F3,5F4"

subset NotoSansDevanagari "$google/notosansdevanagari/NotoSansDevanagari%5Bwdth%2Cwght%5D.ttf" \
  14ec4af41f27482216d1c2229f417ff9b1425e1babb014e57d1d40d03229853e \
  "$common,901-903,905-908,90F,915-917,91A,91C,91E,924,926,928,92A,92E-930,932,935-939,93C,93E-942,947,948,94B-94D,964-96F" --variations=wdth=100

subset NotoSansThai "$google/notosansthai/NotoSansThai%5Bwdth%2Cwght%5D.ttf" \
  5a1c559bb539583c8a1fd99d1c5b9491e5e14478c9cd2bd0970d5c3096cc9ef8 \
  "$common,E01-E3A,E3F-E5B" --variations=wdth=100

# Without its axis: one font of the tests has none
subset NotoSansJP "$google/notosansjp/NotoSansJP%5Bwght%5D.ttf" \
  c2f3b4d463500a2ddcd3849cded1fceeb9fd6d1c32e6cbecd568453ba50fc68f \
  '20-7E,3001,3002,300C,300D,3042,3044,3046,304B-3050,3053,3057,3059,305F,3066-3068,306A,306B,306E-3070,307E,3082,3089-308B,3092,3093,3099,30A2,30AB,30B9,30C6,30C8,30D5,30EA,30F3,30FC,4E2D,4EBA,56FD,5927,5B57,6587,65E5,672C,6771,6F22,7D44,8A9E,FF01,FF08,FF09' \
  --variations=wght=400

# Faces, a heart with and without its color, a hand with skin tones, a family with ZWJ, flags and keycaps
sequences='20,23,2A,30-39,A9,200D,20E3,2764,FE0E,FE0F,1F1EB,1F1F7,1F3FB,1F3FF,1F44D,1F467,1F468,1F469,1F600'
subset NotoColorEmoji-COLRv1 "$emoji/Noto-COLRv1.ttf" \
  b8e25ea68db82f9e4d0aee921f4420be2be39887bd5c893a2ad98710531f9d0c "$sequences"
subset NotoColorEmoji-CBDT "$emoji/NotoColorEmoji.ttf" \
  15671215ab769fdc7162a045d56fd7d7e477c51b04e6b3c761d914d8fdd6cc44 "$sequences"

# The fonts that only the Gallery shows, beside the ones of the tests
output="$gallery"
latin='20-7E,A0-FF,131,152,153,2010-2014,2018-201E,2022,2026,20AC,2212'

# The titles of the pages, and a serif with axes for the optical size, the weight and the softness
subset Outfit "$google/outfit/Outfit%5Bwght%5D.ttf" \
  fc7287273e66929776e2ba54f144fe699080bec29f61bf649d70d871468aeade "$latin"
subset Fraunces "$google/fraunces/Fraunces%5BSOFT%2CWONK%2Copsz%2Cwght%5D.ttf" \
  177ff6c0f14e5550a3c624247cd1189611d4eb65d000b14944c63d967958abbb "$latin" --variations=WONK=0
subset Fraunces-Italic "$google/fraunces/Fraunces-Italic%5BSOFT%2CWONK%2Copsz%2Cwght%5D.ttf" \
  b24448c43702fac4ee856781d461a0dfba8d8e594b6e8e190234b75fed2c0e01 "$latin" --variations=WONK=0,SOFT=0,opsz=144

# An axis for the slant. The others stay at one place, with casual letters
subset Recursive "$google/recursive/Recursive%5BCASL%2CCRSV%2CMONO%2Cslnt%2Cwght%5D.ttf" \
  653221ca467f4732fe6856ac493f6c409e9f56a7674abe36b2364acc89796f7c \
  '20,41-5A,61-7A' --layout-features=ccmp,kern --variations=MONO=0,CASL=1,CRSV=0

subset NotoSansGreekCyrillic "$google/notosans/NotoSans%5Bwdth%2Cwght%5D.ttf" \
  bfb7bb691513f12e734dc346c03a03f784912432d7e3fa8e56efcf906fe86b3d \
  '20,384,386,388-38A,38C,38E-3A1,3A3-3CE,401,410-44F,451' --variations=wdth=100

# One word each: a greeting in its language. All have an axis for the weight
greeting() { # <script> <url> <SHA-256 of the source> <characters>
  subset "Greeting-$1" "$google/$2" "$3" "$4"
}
greeting Armenian 'notosansarmenian/NotoSansArmenian%5Bwdth%2Cwght%5D.ttf' \
  0870908d8318435a5daf1cd280ae15063f990cd9ad60f3e94c734ce9e1ffef71 '532,561,580,587'
greeting Bengali 'notosansbengali/NotoSansBengali%5Bwdth%2Cwght%5D.ttf' \
  dcd42978094e584a849c84a51450eeac40c8826057d566ea6d4b9627a403a05a "$common,995,9A8,9AE,9B0,9B8,9BE,9CD"
greeting Chinese 'notosanssc/NotoSansSC%5Bwght%5D.ttf' \
  a3041811a78c361b1de50f953c805e0244951c21c5bd412f7232ef0d899af0da '4F60,597D'
greeting Ethiopic 'notosansethiopic/NotoSansEthiopic%5Bwdth%2Cwght%5D.ttf' \
  0dbccc00b22d180ebd6a4bd8a733918a29e709fa6798023adc3e6cd40da65077 '1208,120B,121D,1230'
greeting Georgian 'notosansgeorgian/NotoSansGeorgian%5Bwdth%2Cwght%5D.ttf' \
  dc591156f36842d38996c4a7a17fee9bb58e45da3e2cac7a31b7d33de700adb9 '10D0,10D1,10D2,10DB,10DD,10E0,10EF'
greeting Japanese 'notosansjp/NotoSansJP%5Bwght%5D.ttf' \
  c2f3b4d463500a2ddcd3849cded1fceeb9fd6d1c32e6cbecd568453ba50fc68f '3053,3061,306B,306F,3093'
greeting Korean 'notosanskr/NotoSansKR%5Bwght%5D.ttf' \
  194018e6b2b293a7964f037b25c0249ce1418bc9ab3c971060a03aa57861e252 'B155,C138,C548,C694,D558'
greeting Tamil 'notosanstamil/NotoSansTamil%5Bwdth%2Cwght%5D.ttf' \
  aa3a9b321f4b0bb2c40203ffbde9af89713227866e0e13f76e5b9eeea727cf88 "$common,B95,BA3,BAE,BB5,BCD"

# A few things and animals: coffee, a star, a rainbow, the earth, the moon, flowers, food, a balloon, music, art, a rocket
subset Emoji "$emoji/Noto-COLRv1.ttf" \
  b8e25ea68db82f9e4d0aee921f4420be2be39887bd5c893a2ad98710531f9d0c \
  '2615,2B50,1F308,1F30D,1F319,1F33B,1F344,1F349,1F388,1F389,1F3A8,1F3B8,1F419,1F433,1F44B,1F525,1F680,1F98A,1F98B,1F99C'
