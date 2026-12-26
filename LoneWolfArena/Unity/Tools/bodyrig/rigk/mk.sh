#!/bin/bash
# rigk/mk.sh: a copy of the tree whose numbers can be changed without a compile, and the sweep on it
cd "$(dirname "$0")"; K=$PWD; T=$(cd ../../../Assets/WolfArena && pwd)
rm -rf src && mkdir -p src/Scripts/Game/Fighters src/Tests/Core.Rules/Character src/Tests/Game/Fighters gen
cp -r $T/Scripts/Core $T/Scripts/Core.Rules src/Scripts/ && cp $T/Scripts/Game/Fighters/CharacterModel*.cs $T/Scripts/Game/Fighters/GunParts.cs src/Scripts/Game/Fighters/
cp $T/Tests/Core.Rules/Allocations.cs src/Tests/Core.Rules/
python3 -I - <<'PY'
import re
b='src/Scripts/Core.Rules/Character/'
p=b+'CharacterWeight.cs'; t=open(p,encoding='utf-8').read()
t=t.replace('        const double Lean = 16.0','        public static double Lean = 16.0').replace('        const double NEVER','        public static double NEVER').replace('public const double','public static double')
open(p,'w',encoding='utf-8').write(t)
p=b+'CharacterGait.cs'; t=open(p,encoding='utf-8').read()
for n in ('SPRINT_IN','SPRINT_OUT','STEP_OFF'): t=t.replace('public const double '+n,'public static double '+n)
open(p,'w',encoding='utf-8').write(t)
PY
python3 -I - $K/src/Scripts gen/gen.cs <<'PY'
import sys
s=open(sys.argv[1]+'/Game/Fighters/CharacterModel.cs').read()
def body(sig):
    i=s.index(sig); j=s.index('\n        }\n',i); return s[i:j]+'\n        }\n'
out='using System; using System.Collections.Generic; using UnityEngine; using WolfArena.Core; using WolfArena.Core.Rules.Character; using MotionStance = WolfArena.Core.Rules.Motion.Stance;\nnamespace WolfArena.Game { public sealed partial class CharacterModel {\n'+body('        public void UpdateSkeleton()')+body('        public void Tick(GVec2 v, MotionStance stance')+body('        double StridePhase()')+'}}\n'
open(sys.argv[2],'w').write(out)
PY
export PATH=/opt/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 Src=$K/src
dotnet build rigk.csproj --nologo -v q --disable-build-servers -maxcpucount:1 2>&1 | grep -E "error|Warn|Elapsed" | sort -u | head -20
echo built
