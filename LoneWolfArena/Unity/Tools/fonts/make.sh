#!/bin/sh
# Makes the game's three letter files again (the same input gives the same bytes): sh LoneWolfArena/Unity/Tools/fonts/make.sh [folder]
cd "$(dirname "$0")" || exit 1
python3 -I cut_letters.py --from letters --rupee rupee --digits 552,562 --out "${1:-../../Assets/WolfArena/Resources/Fonts}"
