#!/bin/bash
# COACH SHED, everything a player sees of it: the two pictures, all models, their places, and the checks.
#
#   bash LoneWolfArena/tools/map/coach_shed/build_all.sh          into Unity/Assets/WolfArena/Resources/Art/map/coach_shed
#   SHED_OUT=/some/folder bash .../build_all.sh                   somewhere else, for a look
#
# Needs python3 with numpy and Pillow, and Blender 5 (BLENDER=..., or `blender` on the PATH) for the soft shade and the
# look-around; at most two threads. The same scripts give the same files again.
#   shedlib.py          the geometry kit, the atlas' bands, the palette, the GLB writer
#   boxes.json          the hall's 78 solid boxes, as the server counts with them
#   make_textures.py    shed_atlas.png (paint, plaster, wood, steel ...) and shed_marks.png (numbers, water, rust, puddles)
#   pieces_*.py         the models: the coaches, the things that give cover, the hall, the paint on all of it
#   build.py            builds them, bakes the soft shade into their corner colours, writes the GLBs and shed_layout.json
#   check_pieces.py     lays them over the boxes: 5 cm at most, no hole, no flicker, no stretched picture, the budgets
#   check_eyes.py       looks around from every place a player can stand: no face from behind, no gap
#   render_views.py     pictures with the game's light sum, without Unity; pictures.py makes two sheets with it: the hall from
#                       six places and every model alone (python3 pictures.py out_dir [--dir models])
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
export BLENDER="${BLENDER:-blender}" PYTHONDONTWRITEBYTECODE=1
OUT="${SHED_OUT:-$HERE/../../../Unity/Assets/WolfArena/Resources/Art/map/coach_shed}"
export SHED_OUT="$OUT"
mkdir -p "$OUT"
cd "$HERE"
python3 make_textures.py "$OUT"
python3 build.py
python3 check_pieces.py
python3 check_pieces.py --low
for low in "" --low; do
    "$BLENDER" -b -t 1 --python check_eyes.py -- $low | grep -v "^Blender" | tee /dev/stderr | grep -q "^ALL GOOD"
done
echo "COACH SHED: all built and checked"
