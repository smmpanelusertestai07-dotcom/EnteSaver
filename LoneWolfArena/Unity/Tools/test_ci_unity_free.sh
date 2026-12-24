#!/usr/bin/env bash
# The self-test of Tools/ci_unity_free.sh, with stand-ins for its steps and a copy of the script in a temporary
# folder: no .NET, no Unity, a few seconds. Run it after any change to ci_unity_free.sh.
#
#   bash Tools/test_ci_unity_free.sh
#
# It checks that every step runs once, in order, with its command (dotnet_test.sh as itself, the tool tests with
# bash or python3); that a step that fails fails the run (exit 1) while the steps after it still run, and the end names
# every failed step with its exit code; that steps named on the command line run alone and in that order, and an
# unknown name runs nothing (exit 2); and that a step that hangs is stopped after CI_STEP_TIMEOUT_S and named.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
T="$(mktemp -d)" || { echo "test_ci_unity_free: no temporary folder (mktemp failed)"; exit 3; }
[ -n "$T" ] && [ -d "$T" ] || { echo "test_ci_unity_free: no temporary folder (mktemp failed)"; exit 3; }
trap 'rm -rf -- "${T:?}"' EXIT
TOOLS="${T:?}/Unity/Tools"     # (as in the repository: one step's test stands beside Unity/, in tools/rename/)
mkdir -p "$TOOLS" "${T:?}/tools/rename"
cp "$here/ci_unity_free.sh" "$TOOLS/"
# Each stand-in writes "<its name> <its arguments>" to $T/ran.txt, then fails with FAIL_<name> when that is set,
# or sleeps when HANG_<name> is.
for name in dotnet_test test_dotnet_test test_fastcheck test_uwrun test_build_apk_args test_legal_texts test_ci_unity_free; do
  cat > "$TOOLS/$name.sh" <<EOF
#!/usr/bin/env bash
echo "$name \$*" >> "$T/ran.txt"
hang="\${HANG_$name:-}"
[ -z "\$hang" ] || sleep "\$hang"
exit "\${FAIL_$name:-0}"
EOF
done
chmod +x "$TOOLS/dotnet_test.sh"     # (the others are run with bash, as ci_unity_free.sh runs them)
echo "open('$T/ran.txt', 'a').write('test_uwarm \\n')" > "$TOOLS/test_uwarm.py"                  # (the two in Python)
echo "open('$T/ran.txt', 'a').write('test_rename \\n')" > "${T:?}/tools/rename/test_rename.py"
FAILS=0
ok() { echo "ok: $1"; }
bad() { echo "FAILED: $1"; FAILS=$((FAILS + 1)); }
run() {  # <expected exit> <name> [env assignments...] -- [arguments...]: runs the copy, keeps its output
  local want="$1" name="$2" rc
  shift 2
  local envs=()
  while [ "$#" -gt 0 ] && [ "$1" != "--" ]; do envs+=("$1"); shift; done
  shift
  rm -f "${T:?}/ran.txt"
  touch "${T:?}/ran.txt"
  env "${envs[@]}" bash "$TOOLS/ci_unity_free.sh" "$@" > "${T:?}/out.txt" 2>&1
  rc=$?
  if [ "$rc" = "$want" ]; then ok "$name (exit $rc)"; else bad "$name (exit $rc, wanted $want)"; sed 's/^/    /' "${T:?}/out.txt"; fi
}
ran_is() {  # <name> <expected ran.txt>
  if [ "$(cat "${T:?}/ran.txt")" = "$2" ]; then ok "$1"; else bad "$1: ran $(tr '\n' '|' < "${T:?}/ran.txt")"; fi
}
said() {  # <name> <text>
  if grep -qF -- "$2" "${T:?}/out.txt"; then ok "$1"; else bad "$1 (no '$2')"; sed 's/^/    /' "${T:?}/out.txt"; fi
}
said_not() {  # <name> <text>
  if grep -qF -- "$2" "${T:?}/out.txt"; then bad "$1 ('$2' said)"; else ok "$1"; fi
}
ALL="$(printf '%s\n' "dotnet_test " "test_dotnet_test " "test_fastcheck " "test_uwrun " "test_uwarm " "test_build_apk_args " "test_legal_texts " "test_rename " "test_ci_unity_free ")"

run 0 "every step passes: the run passes" --
ran_is "  ... each step ran once, in order" "$ALL"
said "  ... and says so" "ci_unity_free: OK: 9 step(s) passed: dotnet_test test_dotnet_test test_fastcheck test_uwrun test_uwarm test_build_apk_args test_legal_texts test_rename test_ci_unity_free"
said "  ... naming each step's command" "ci_unity_free: test_uwrun: bash test_uwrun.sh"

run 1 "a failed step fails the run" FAIL_test_dotnet_test=1 --
ran_is "  ... and the steps after it still run" "$ALL"
said "  ... naming it with its exit code" "ci_unity_free: FAILED: test_dotnet_test (exit 1)"
said_not "  ... and no OK line" "ci_unity_free: OK"

run 1 "two failed steps are both named" FAIL_dotnet_test=3 FAIL_test_uwrun=1 --
said "  ... at the end" "ci_unity_free: FAILED: dotnet_test (exit 3) test_uwrun (exit 1)"

run 0 "named steps run alone" -- test_uwrun dotnet_test
ran_is "  ... in the order given" "$(printf '%s\n' "test_uwrun " "dotnet_test ")"

run 0 "--but runs every other step" -- --but dotnet_test test_fastcheck
ran_is "  ... in their order" "$(printf '%s\n' "$ALL" | grep -v -e '^dotnet_test ' -e '^test_fastcheck ')"
run 2 "--but an unknown step runs nothing" -- --but no_such_step
ran_is "  ... not even the known ones" ""
run 2 "--but alone runs nothing" -- --but
ran_is "  ... (nothing ran)" ""

run 2 "an unknown step name runs nothing" -- dotnet_test no_such_step
ran_is "  ... not even the known ones" ""
said "  ... and lists the steps" "no step 'no_such_step' (the steps: dotnet_test test_dotnet_test test_fastcheck test_uwrun test_uwarm test_build_apk_args test_legal_texts test_rename test_ci_unity_free)"

run 2 "a CI_STEP_TIMEOUT_S that is not a number of seconds runs nothing" CI_STEP_TIMEOUT_S=soon --
ran_is "  ... (nothing ran)" ""

run 1 "a step that hangs is stopped" CI_STEP_TIMEOUT_S=1 HANG_test_fastcheck=30 -- test_fastcheck test_uwrun
said "  ... after CI_STEP_TIMEOUT_S, and named" "ci_unity_free: FAILED: test_fastcheck (timed out)"
ran_is "  ... and the next step still runs" "$(printf '%s\n' "test_fastcheck " "test_uwrun ")"

if [ "$FAILS" -gt 0 ]; then
  echo "test_ci_unity_free: $FAILS FAILED"
  exit 1
fi
echo "test_ci_unity_free: OK"
