#!/usr/bin/env bash
# Installs this worktree's Tools/uwarm.py and Tools/warm/ as the machine's shared `uwarm` (the integrator; again after a change
# to them is merged). It runs Tools/test_uwarm.py first and installs nothing when that fails:
#   UW_ENV=<this machine's env.sh> Tools/install_uwarm.sh
# It writes $UW_BIN/uwarm.py and $UW_BIN/warm/ (copies: the lanes never run a worktree's file) and $UW_BIN/uwarm (a launcher
# that reads env.sh at every run; the machine's settings are env.sh's alone, as with uwrun), each made current with one rename,
# and links /usr/local/bin/uwarm to the launcher when it can. An open Editor with an older runner starts again at its next run
# by itself.
set -euo pipefail
[ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ] || { echo "set UW_ENV to this machine's env.sh"; exit 3; }
# shellcheck disable=SC1090
. "$UW_ENV"
: "${UW_BIN:?set UW_BIN in env.sh}" "${UW_HOME:?set UW_HOME in env.sh}" "${UW_SLOT_DIR:?set UW_SLOT_DIR in env.sh}"
here="$(cd "$(dirname "$0")" && pwd -P)"
python3 -I "$here/test_uwarm.py" || { echo "install_uwarm: the self-test failed: nothing installed"; exit 1; }
mkdir -p "$UW_BIN/warm"
put() {  # <mode> <target> (the text comes on stdin)
  local new
  new="$(mktemp "$(dirname "$2")/.uwarm.XXXXXX")" || { echo "install_uwarm: cannot make a temp file beside $2"; exit 3; }
  cat > "$new"
  chmod "$1" "$new"
  mv -f "$new" "$2"
}
put 644 "$UW_BIN/warm/WarmRunner.cs" < "$here/warm/WarmRunner.cs"
put 644 "$UW_BIN/warm/WolfArena.Warm.asmdef" < "$here/warm/WolfArena.Warm.asmdef"
put 644 "$UW_BIN/uwarm.py" < "$here/uwarm.py"
printf '#!/usr/bin/env bash\n# Wolf Arena uwarm launcher (this machine only, made by Tools/install_uwarm.sh).\nunset %s\n. %q\nexec python3 -I %q "$@"\n' \
  "UW_EDITORS_MAX UW_MIN_FREE_MB UW_MIN_FREE_GB UW_EDITOR_MB UW_EDITOR_START_S UW_JOB_WORKERS UW_CPU_NICE UW_MEMGROUP UW_WARM_DIR \
UW_WARM_MAX_MB UW_WARM_RUN_MB UW_WARM_ROOM_S UW_WARM_LOST_S UW_WARM_IDLE_S UW_WARM_START_S" \
  "$UW_ENV" "$UW_BIN/uwarm.py" | put 755 "$UW_BIN/uwarm"
if [ -w /usr/local/bin ] && { [ ! -e /usr/local/bin/uwarm ] || [ -L /usr/local/bin/uwarm ]; }; then
  ln -sfn "$UW_BIN/uwarm" /usr/local/bin/.uwarm.new
  mv -fT /usr/local/bin/.uwarm.new /usr/local/bin/uwarm
fi
echo "installed: $UW_BIN/uwarm.py ($(sha256sum "$UW_BIN/uwarm.py" | cut -c1-12)), launcher $UW_BIN/uwarm"
