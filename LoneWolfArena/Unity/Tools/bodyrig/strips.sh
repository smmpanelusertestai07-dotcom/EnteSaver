#!/bin/bash
# strips.sh [scenes]: strips of pictures of the model at work, before (the commit BEFORE) and after (the tree), then sheet.py puts them side by side
cd "$(dirname "$0")/rig"; export PATH=/opt/dotnet:$PATH PYTHONDONTWRITEBYTECODE=1 BODYRIG_GAME=$(cd ../../../.. && pwd)
[ -f binbefore/rigbefore.dll ] || ./build.sh before 2>&1 | tail -3
./build.sh after 2>&1 | tail -3
mkdir -p ../out; rm -f ../out/mv*.ppm
S="${1:-mvdive:ar mvdash:ar mvdive:smg mvdive:pistol mvpace:ar mvrace:ar mvpace:smg mvpace:pistol mvracef:ar}"
V=before dotnet binbefore/rigbefore.dll ../out $S > ../out/before.txt 2>&1
V=after dotnet binafter/rigafter.dll ../out $S > ../out/after.txt 2>&1
ls ../out | sed 's/~[^~]*$//' | sort | uniq -c
