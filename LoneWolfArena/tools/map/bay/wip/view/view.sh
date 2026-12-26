# view.sh <data root> <plan> <out folder>: pictures of the big map in seconds, without the Editor (a drawing program of its own; about the
# app's light, not its picture to the pixel; it counts draws and triangles as the app does).
# <data root> = a folder laid out as Unity/Assets/WolfArena/Resources (that one itself, or links to it with another Art/map/bay)
# <plan>: size W H 1 | level 0..3 | cam x y z yaw pitch fov (degrees) | place x y z yaw(radians) pitch | snap <name>; ../lviews.py prints one
# It needs Unity/Dotnet/WolfArena.Core(.Rules) built once (Unity/Tools/dotnet_test.sh does it), dotnet 8 and Python with Pillow
V=$(cd "$(dirname "$0")" && pwd); R=$(cd "$V/../../../../../Unity/Assets/WolfArena" && pwd); Q=$(cd "$1" && pwd); P=$(realpath "$2"); mkdir -p "$3"; O=$(cd "$3" && pwd); T=$(mktemp -d); cp "$V"/* "$T"/; cd "$T"
sed -i "s#\$(MSBuildThisFileDirectory)../../../../../Unity#$R/../..#" view.csproj; dotnet build view.csproj -c Release -v q -nologo | grep error | sort -u | head -9
python3 - "$Q" "$R" <<'PY'
import sys
from PIL import Image
Q, R = sys.argv[1:]; P = R + '/Resources/Art/map/bay/props/'
for o, f, m, z in (('ground', Q + '/Art/map/bay/bay_ground.png', 'RGBA', None), ('props', P + 'props.jpg', 'RGB', (2048, 2048)), ('plants', P + 'plants.png', 'RGBA', (2048, 1024)), ('ripple', R + '/Shaders/Resources/WaterRipple.png', 'RGBA', None)):
    i = Image.open(f).convert(m); open(o + '.raw', 'wb').write((i.resize(z, Image.BOX) if z else i).tobytes())
PY
dotnet bin/Release/net8.0/view.dll "$Q" "$P" "$O"
python3 - "$P" "$O" <<'PY'
import os, sys
from PIL import Image
W, H = 1280, 576
for l in open(sys.argv[1]):
    a = l.split()
    if a and a[0] == 'size': W, H = int(a[1]), int(a[2])
    if a and a[0] == 'snap': f = sys.argv[2] + '/' + a[1]; Image.frombytes('RGB', (W, H), open(f + '.raw', 'rb').read()).save(f + '.jpg', quality=88); os.remove(f + '.raw')
PY
rm -r "$T"
