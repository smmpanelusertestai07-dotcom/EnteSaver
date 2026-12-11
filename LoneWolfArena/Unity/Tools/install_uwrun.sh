#!/usr/bin/env bash
# Installs this worktree's Tools/uwrun.sh as the machine's shared `uwrun` (core lane / integrator only;
# run it again after a change to uwrun.sh is merged; it runs Tools/test_uwrun.sh first and installs nothing
# when that fails). Every lane then calls the same copy:
#   UW_ENV=<this machine's env.sh> Tools/install_uwrun.sh
# It writes $UW_BIN/uwrun.sh (the tool) and $UW_LAUNCHER (a two-line launcher that sets UW_ENV), and
# links /usr/local/bin/uwrun to the launcher when it can, so `uwrun` works in any shell.
set -euo pipefail
[ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ] || { echo "set UW_ENV to this machine's env.sh"; exit 3; }
# shellcheck disable=SC1090
. "$UW_ENV"
: "${UW_BIN:?set UW_BIN in env.sh}" "${UW_LAUNCHER:?set UW_LAUNCHER in env.sh}"
here="$(cd "$(dirname "$0")" && pwd -P)"
bash -n "$here/uwrun.sh"
# The self-test first (stand-ins for Unity, a temporary slot folder; a minute or two): a broken uwrun
# never reaches the lanes.
bash "$here/test_uwrun.sh" || { echo "install_uwrun: the self-test failed: nothing installed"; exit 1; }
mkdir -p "$UW_BIN" "$(dirname "$UW_LAUNCHER")"
install -m 755 "$here/uwrun.sh" "$UW_BIN/uwrun.sh.new"
mv -f "$UW_BIN/uwrun.sh.new" "$UW_BIN/uwrun.sh"
printf '#!/usr/bin/env bash\n# Wolf Arena Unity slot tool launcher (this machine only, made by Tools/install_uwrun.sh).\nexport UW_ENV=%q\nexec bash %q "$@"\n' \
  "$UW_ENV" "$UW_BIN/uwrun.sh" > "$UW_LAUNCHER.new"
chmod 755 "$UW_LAUNCHER.new"
mv -f "$UW_LAUNCHER.new" "$UW_LAUNCHER"
# (every file replaced whole, by a rename: a lane that starts uwrun meanwhile gets the old one or the new one, never
# none; a running uwrun keeps the file it was started from)
if [ -w /usr/local/bin ] && { [ ! -e /usr/local/bin/uwrun ] || [ -L /usr/local/bin/uwrun ]; } \
  && [ "$(readlink /usr/local/bin/uwrun 2> /dev/null)" != "$UW_LAUNCHER" ]; then
  ln -sfn "$UW_LAUNCHER" /usr/local/bin/uwrun.new
  mv -fT /usr/local/bin/uwrun.new /usr/local/bin/uwrun
fi
echo "installed: $UW_BIN/uwrun.sh ($(sha256sum "$UW_BIN/uwrun.sh" | cut -c1-12)), launcher $UW_LAUNCHER"
