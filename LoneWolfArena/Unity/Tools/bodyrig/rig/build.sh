#!/bin/bash
# build.sh before|after: the pictures' program, on the tree as it is (after) or as it was at the commit BEFORE (before)
set -e
cd "$(dirname "$0")"
tag=$1
if [ $tag = before ]; then
  src=$PWD/before_src
  if [ ! -d $src ]; then mkdir -p $src; (cd "$(git rev-parse --show-toplevel)" && git archive "${BEFORE:-HEAD}" LoneWolfArena/Unity/Assets/WolfArena/Scripts/Core LoneWolfArena/Unity/Assets/WolfArena/Scripts/Core.Rules LoneWolfArena/Unity/Assets/WolfArena/Scripts/Game/Fighters | tar x -C $src --strip-components=5); fi
  def=AFTER
else src=$(cd ../../../Assets/WolfArena/Scripts && pwd); def=AFTER; fi
mkdir -p gen$tag
python3 - "$src" gen$tag/gen.cs <<'PY'
import sys,re
s=open(sys.argv[1]+'/Game/Fighters/CharacterModel.cs').read()
def body(sig):
    i=s.index(sig); j=s.index('\n        }\n',i); return s[i:j]+'\n        }\n'
out='using System; using System.Collections.Generic; using UnityEngine; using WolfArena.Core; using WolfArena.Core.Rules.Character; using MotionStance = WolfArena.Core.Rules.Motion.Stance;\nnamespace WolfArena.Game { public sealed partial class CharacterModel {\n'+body('        public void UpdateSkeleton()')+body('        public void Tick(GVec2 v, MotionStance stance')+body('        double StridePhase()')+'}}\n'
open(sys.argv[2],'w').write(out)
PY
# mutable copies of the places (for the search)
for f in GunHold CarriedGun GunWork; do [ -f $src/Core.Rules/Character/$f.cs ] && sed -E 's/static readonly (GunPlace|CarryPlace) /public static \1 /; s/public public/public/; s/(public|internal|private) public static/public static/' $src/Core.Rules/Character/$f.cs > gen$tag/$f.cs; done
export PATH=/opt/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet build rig.csproj -c Release -v q --nologo -p:Tag=$tag -p:Src=$src -p:Def=$def -maxcpucount:1 -nodeReuse:false 2>&1 | grep -E "error|Warn|Elapsed" | sort -u | head -${2:-30}
