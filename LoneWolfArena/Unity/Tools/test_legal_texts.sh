#!/usr/bin/env bash
# The PRIVACY POLICY and TERMS OF USE have one source, LoneWolfArena/legal/. This looks whether the game's LegalTexts.cs, the
# website's files and the old link's are what server/tools/legal.mjs makes of it (legal/README.txt). Writes nothing; needs
# node. Exit code: 0 they are, 1 one is not (it says which, and the command that makes it).
set -uo pipefail
exec node "$(cd "$(dirname "$0")" && pwd -P)/../../server/tools/legal.mjs" --check
