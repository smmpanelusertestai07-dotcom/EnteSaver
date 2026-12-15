#!/usr/bin/env bash
# Installs this worktree's Tools/fastcheck.py as the machine's shared `fastcheck` (the integrator; again after a
# change to fastcheck.py is merged). It runs Tools/test_fastcheck.sh first and installs nothing when that fails:
#   UW_ENV=<this machine's env.sh> Tools/install_fastcheck.sh [<a worktree at main, to fill the cache>]
# It writes $UW_BIN/fastcheck.py (a copy: the lanes never run a worktree's file) and $UW_BIN/fastcheck (a
# launcher that points fastcheck at env.sh, which fastcheck reads at every run), each as a temporary file in
# $UW_BIN made current with one rename, and links /usr/local/bin/fastcheck to the launcher when it can. env.sh
# gets one new line at its end, FASTCHECK_CACHE ($UW_HOME/fastcheck), when it has none: no other line of it
# changes. With a worktree, fastcheck then reads the slots into its cache (fastcheck <worktree> --refresh).
set -euo pipefail
[ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ] || { echo "set UW_ENV to this machine's env.sh"; exit 3; }
# shellcheck disable=SC1090
. "$UW_ENV"
: "${UW_BIN:?set UW_BIN in env.sh}" "${UW_HOME:?set UW_HOME in env.sh}"
here="$(cd "$(dirname "$0")" && pwd -P)"
# The self-test first (stand-ins for Unity's compiler and the slots; under a minute): a broken fastcheck never
# reaches the lanes.
passed=1
out="$(bash "$here/test_fastcheck.sh" 2>&1)" || passed=0
grep -v '^test_fastcheck: ok ' <<< "$out" || true
[ "$passed" = 1 ] || { echo "install_fastcheck: the self-test failed: nothing installed"; exit 1; }
mkdir -p "$UW_BIN"
new="$(mktemp "$UW_BIN/.fastcheck.py.XXXXXX")" || { echo "install_fastcheck: cannot make a temp file in $UW_BIN: nothing installed"; exit 3; }
cp "$here/fastcheck.py" "$new"
chmod 644 "$new"
mv -f "$new" "$UW_BIN/fastcheck.py"
new="$(mktemp "$UW_BIN/.fastcheck.XXXXXX")" || { echo "install_fastcheck: cannot make a temp file in $UW_BIN: launcher not installed"; exit 3; }
printf '#!/usr/bin/env bash\n# Wolf Arena fastcheck launcher (this machine only, made by Tools/install_fastcheck.sh).\nexport UW_ENV=%q\nexec python3 %q "$@"\n' \
  "$UW_ENV" "$UW_BIN/fastcheck.py" > "$new"
chmod 755 "$new"
mv -f "$new" "$UW_BIN/fastcheck"
if [ -w /usr/local/bin ] && { [ ! -e /usr/local/bin/fastcheck ] || [ -L /usr/local/bin/fastcheck ]; }; then
  ln -sfn "$UW_BIN/fastcheck" /usr/local/bin/.fastcheck.new
  mv -fT /usr/local/bin/.fastcheck.new /usr/local/bin/fastcheck
fi
if ! grep -q '^export FASTCHECK_CACHE=' "$UW_ENV"; then
  [ -z "$(tail -c 1 "$UW_ENV")" ] || echo >> "$UW_ENV"   # (env.sh's last line stays as it is)
  printf "# (fastcheck's cache: what it copies from the slots, its compiler worker, its runs; Tools/install_fastcheck.sh)\nexport FASTCHECK_CACHE=%q\n" \
    "$UW_HOME/fastcheck" >> "$UW_ENV"
fi
echo "installed: $UW_BIN/fastcheck.py ($(sha256sum "$UW_BIN/fastcheck.py" | cut -c1-12)), launcher $UW_BIN/fastcheck"
if [ $# -ge 1 ]; then
  rc=0
  "$UW_BIN/fastcheck" "$1" --refresh || rc=$?
  # (1: the worktree has errors or warnings; the cache is filled all the same)
  [ "$rc" -le 1 ] || { echo "install_fastcheck: the cache is not filled yet (fastcheck exit $rc, above)"; exit "$rc"; }
fi
