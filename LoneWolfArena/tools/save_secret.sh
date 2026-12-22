#!/usr/bin/env bash
# Is the save secret the real one?
#
# The save secret (save_secret, beside the release key) signs each player's profile on his phone. A
# release built with another one (a wrong or a cut copy out of a backup) would take every player's
# level, friends and history away at its first start, and no later release could bring them back. So
# the SHA-256 of the real secret stands in the repository, in tools/save_secret.sha256 (the secret is
# 24 random bytes: its hash tells nobody anything about it), and both release builds
# (tools/build_apk.sh, Unity/Tools/build_apk.sh) stop before they build anything when the secret they
# were given is another one, and as long as that file is missing.
#
#   tools/save_secret.sh record [--apk <released.apk>] [save_secret]
#       ONCE, by the owner, with the key folder the last release was built from: writes
#       tools/save_secret.sha256, which then goes into the repository. With --apk it first makes sure
#       that this APK, the release the players have, was built with that secret (the way to know that
#       the key folder holds the right one). A second, other secret is refused.
#   tools/save_secret.sh check [save_secret [save_secret.sha256]]
#       exit 0: it is the real one; 1: it is not, or nothing says which one is. (The builds ask this.)
#
# When none is named, save_secret is the one tools/build_apk.sh takes (LW_SAVE_SECRET, or the one in
# the key folder of the home folder). The secret is never shown, and never on a command line. Tests:
# tools/qa/test_release_tools.py.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd -P)"
RECORDED="$HERE/save_secret.sha256"

fail() { echo "save_secret: ERROR: $*" >&2; exit 1; }

# The secret as both release builds read it: its spaces and newlines removed, 32 to 1024 hex digits.
read_secret() {  # <file>
  local s
  [ -f "$1" ] || fail "no save secret at $1: restore the owner's backup there (never make a new one)"
  s="$(tr -d ' \n' < "$1")"
  [[ "$s" =~ ^[0-9a-f]{32,1024}$ ]] || fail "$1 is no save secret (32 or more hex digits): a wrong or a cut copy?"
  printf '%s' "$s"
}

sha() { sha256sum | cut -c1-64; }

# Whether an APK was built with the secret (on stdin): Godot's compiled key file, which its export
# packs with zstd, or the text of Unity's build (IL2CPP's metadata).
built_with() {  # <apk>
  python3 -I -c '
import subprocess, sys, zipfile

GODOT, UNITY = "assets/build_keys.gdc", "assets/bin/Data/Managed/Metadata/global-metadata.dat"
UNPACK = "process.stdout.write(require(\"zlib\").zstdDecompressSync(require(\"fs\").readFileSync(0)))"

def unzstd(data):
    try:
        from compression import zstd
        return zstd.decompress(data)
    except ImportError:
        pass
    for tool in (["zstd", "-dqc"], ["node", "-e", UNPACK]):
        try:
            run = subprocess.run(tool, input=data, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
        except OSError:
            continue
        if run.returncode == 0:
            return run.stdout
    sys.exit("save_secret: ERROR: cannot unpack the key file of the APK: this needs zstd, or node 22.15 or newer")

secret = sys.stdin.buffer.read()
try:
    with zipfile.ZipFile(sys.argv[1]) as apk:
        names = apk.namelist()
        if GODOT in names:
            text = apk.read(GODOT)
            if text[:4] != b"GDSC":
                sys.exit("save_secret: ERROR: the key file of the APK is of an unknown kind")
            text = unzstd(text[12:]) if int.from_bytes(text[8:12], "little") else text[12:]
        elif UNITY in names:
            text = apk.read(UNITY)
        else:
            sys.exit("save_secret: ERROR: no key file in the APK: not a release of the game")
except (OSError, zipfile.BadZipFile) as error:
    sys.exit("save_secret: ERROR: the APK cannot be read (%s)" % type(error).__name__)
if len(secret) < 32 or secret not in text:
    sys.exit("save_secret: ERROR: that release was not built with this save secret: it is not the real one")
print("save_secret: that release was built with this secret")
' "$1"
}

check() {  # <save_secret> <save_secret.sha256>
  local want secret
  [ -f "$2" ] || fail "nothing says which save secret is the real one (no $2): the owner runs \`tools/save_secret.sh record\` once, and the file it writes goes into the repository"
  want="$(tr -d ' \n' < "$2")"
  [[ "$want" =~ ^[0-9a-f]{64}$ ]] || fail "$2 holds no SHA-256"
  secret="$(read_secret "$1")"
  [ "$(printf '%s' "$secret" | sha)" = "$want" ] \
    || fail "the save secret at $1 is NOT the one the game's releases were built with ($2): with it every player's level, friends and history would be gone at the first start. Restore the right one from the owner's backup"
}

record() {  # <save_secret> <released.apk, or "">
  local secret got
  secret="$(read_secret "$1")"
  got="$(printf '%s' "$secret" | sha)"
  if [ -f "$RECORDED" ]; then
    [ "$(tr -d ' \n' < "$RECORDED")" = "$got" ] \
      || fail "$RECORDED names another secret than the one at $1: a game with players keeps its secret for good. (Only for a brand-new game, or one that starts again as a new app: delete that file first.)"
    echo "save_secret: recorded already: $RECORDED"
    return 0
  fi
  if [ -n "$2" ]; then
    printf '%s' "$secret" | built_with "$2"
  else
    echo "save_secret: NOTE: not compared with a release (--apk <the APK the players have>)"
  fi
  printf '%s\n' "$got" > "$RECORDED"
  echo "save_secret: wrote $RECORDED (the secret's SHA-256): it goes into the repository, the secret never does"
}

cmd="${1:-}"
[ $# = 0 ] || shift
apk=""
if [ "$cmd" = record ] && [ "${1:-}" = --apk ]; then
  [ -f "${2:-}" ] || fail "--apk: no such APK"
  apk="$2"
  shift 2
fi
secret_file="${1:-${LW_SAVE_SECRET:-$HOME/.lonewolf/save_secret}}"
case "$cmd:$#" in
  check:[0-2]) check "$secret_file" "${2:-$RECORDED}" ;;
  record:[0-1]) record "$secret_file" "$apk" ;;
  *) sed -n '2,/^set -euo pipefail$/p' "$0" | sed '$d' | sed 's/^# \{0,1\}//'; exit 2 ;;
esac
