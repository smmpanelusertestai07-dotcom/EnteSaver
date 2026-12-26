#!/bin/bash
# rigt/run.sh '<filter>' [project folder]: the model's own editor tests, on the rig's stand-in for the engine (no Editor)
cd "$(dirname "$0")"
game=${2:-$(cd ../../../.. && pwd)}                 # (the folder LoneWolfArena)
src=$game/Unity/Assets/WolfArena
export BODYRIG_GAME=$game
mkdir -p gen
python3 - "$src/Scripts" gen/gen.cs <<'PY'
import sys
s=open(sys.argv[1]+'/Game/Fighters/CharacterModel.cs').read()
def body(sig):
    i=s.index(sig); j=s.index('\n        }\n',i); return s[i:j]+'\n        }\n'
out='using System; using System.Collections.Generic; using UnityEngine; using WolfArena.Core; using WolfArena.Core.Rules.Character; using MotionStance = WolfArena.Core.Rules.Motion.Stance;\nnamespace WolfArena.Game { public sealed partial class CharacterModel {\n'+body('        public void UpdateSkeleton()')+body('        public void Tick(GVec2 v, MotionStance stance')+body('        double StridePhase()')+'}}\n'
open(sys.argv[2],'w').write(out)
PY
export PATH=/opt/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 Src=$src
dotnet test rigt.csproj --nologo -v q --logger "console;verbosity=${VERB:-minimal}" --disable-build-servers -maxcpucount:1 --filter "$1" 2>&1 | grep -vE "VSTEST_ART|^Test run for|^Starting test|^A total|^\s*$|warning"
echo "end"
