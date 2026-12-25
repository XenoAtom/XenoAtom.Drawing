#!/usr/bin/env bash
# Writes the fonts of the tests: small parts of free fonts. See readme.md.
# Needs curl, shasum and hb-subset of HarfBuzz.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
output="$here/../../src/XenoAtom.Drawing.Testing/Fonts"
downloads="$(mktemp -d)"
trap 'rm -rf "$downloads"' EXIT

google='https://raw.githubusercontent.com/google/fonts/ba5b6e57f9ba58c967fbe54dafb5eaa12fcc77c9/ofl'
emoji='https://raw.githubusercontent.com/googlefonts/noto-emoji/3f09871afd5de7289104b2feb6192f5c196af32a/2D/fonts'

# subset <name> <url> <SHA-256 of the source> <characters> [options of hb-subset]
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
  "$common,28,29,2C-2E,30-39,5B-5D,5B0-5BC,5BE,5C1,5C2,5D0-5EA"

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
