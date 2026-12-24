#!/usr/bin/env bash
# Everything of the Unity project that runs without a Unity Editor or a Unity licence, in one command: for the CI
# (the unity_free job of .github/workflows/lonewolf-arena.yml: an Ubuntu runner with the .NET 8 SDK, python3, rsync
# for test_uwrun and Node 22 for the tests that run the server's code, which are ignored without node; no secret,
# no key, no network beyond the NuGet packages) and for any machine. The steps, in order, each one run even when an
# earlier one failed, so one run names every failure:
#   dotnet_test       Tools/dotnet_test.sh: check_project.py, test_check_project.py, test_githooks.py, then every
#                     engine-free NUnit test twice (the machine's culture, then de-DE)
#   test_dotnet_test  Tools/test_dotnet_test.sh: that runner's own test (stand-ins for dotnet and python3)
#   test_fastcheck    Tools/test_fastcheck.sh: fastcheck.py's test (stand-ins for Unity's compiler and slots)
#   test_uwrun        Tools/test_uwrun.sh: uwrun.sh's test (stand-ins for the Unity Editor and its CLI)
#   test_uwarm        Tools/test_uwarm.py: uwarm.py's test (a stand-in for the Unity Editor)
#   test_build_apk_args  Tools/test_build_apk_args.sh: the command lines build_apk.sh takes and refuses (its release
#                     live-test and test-world options; a stand-in env.sh, nothing built)
#   test_legal_texts  Tools/test_legal_texts.sh: the PRIVACY POLICY and TERMS OF USE of the game, the website and the
#                     old link are what their one source (LoneWolfArena/legal/) says
#   test_rename       tools/rename/test_rename.py: the program for the game's new name, and that its table knows every
#                     place of this repository that holds an old word: a new text that it does not know is red here
#   test_ci_unity_free  Tools/test_ci_unity_free.sh: this script's own test (stand-ins for the steps)
# Not here, as each needs a Unity build: Tools/test_build_apk.sh (a debug APK, and it makes a throwaway key) and
# Tools/test_release_fence.sh (a real release build with stand-in keys).
#
#   Tools/ci_unity_free.sh                 every step
#   Tools/ci_unity_free.sh <step>...       only those, in the order given (names as above)
#   Tools/ci_unity_free.sh --but <step>... every step but those (the CI's second job: a new step is in it by itself)
#
# Each step may run CI_STEP_TIMEOUT_S seconds (default 1800) before it is stopped and counts as failed.
# Exit code: 0 every step passed, 1 a step failed (each one named at the end), 2 an unknown step name (nothing ran).
# Its own test: bash Tools/test_ci_unity_free.sh (stand-ins for the steps), after any change here.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
STEPS=(dotnet_test test_dotnet_test test_fastcheck test_uwrun test_uwarm test_build_apk_args test_legal_texts test_rename test_ci_unity_free)
TIMEOUT_S="${CI_STEP_TIMEOUT_S:-1800}"
say() { echo "ci_unity_free: $*"; }

step_command() {  # <step>: the step's command line, one word per line
  case "$1" in
    dotnet_test) printf '%s\n' "$here/dotnet_test.sh" ;;
    test_dotnet_test) printf '%s\n' bash "$here/test_dotnet_test.sh" ;;
    test_fastcheck) printf '%s\n' bash "$here/test_fastcheck.sh" ;;
    test_uwrun) printf '%s\n' bash "$here/test_uwrun.sh" ;;
    test_uwarm) printf '%s\n' python3 -I "$here/test_uwarm.py" ;;
    test_build_apk_args) printf '%s\n' bash "$here/test_build_apk_args.sh" ;;
    test_legal_texts) printf '%s\n' bash "$here/test_legal_texts.sh" ;;
    test_rename) printf '%s\n' python3 -I "$here/../../tools/rename/test_rename.py" ;;
    test_ci_unity_free) printf '%s\n' bash "$here/test_ci_unity_free.sh" ;;
    *) return 1 ;;
  esac
}

[[ "$TIMEOUT_S" =~ ^[1-9][0-9]*$ ]] || { say "CI_STEP_TIMEOUT_S must be a whole number of seconds (not '$TIMEOUT_S')"; exit 2; }
but=()
[ "${1:-}" != --but ] || { shift; but=("$@"); [ "$#" -gt 0 ] || { say "--but which steps? (${STEPS[*]})"; exit 2; }; set --; }
wanted=("$@")
for s in ${wanted[@]+"${wanted[@]}"} ${but[@]+"${but[@]}"}; do
  step_command "$s" > /dev/null || { say "no step '$s' (the steps: ${STEPS[*]})"; exit 2; }
done
if [ "${#wanted[@]}" = 0 ]; then
  for s in "${STEPS[@]}"; do
    [[ " ${but[*]-} " == *" $s "* ]] || wanted+=("$s")
  done
fi

failed=()
for s in "${wanted[@]}"; do
  mapfile -t cmd < <(step_command "$s")
  say "$s: ${cmd[*]#"$here/"}"
  start=$SECONDS
  timeout --kill-after=30 "$TIMEOUT_S" "${cmd[@]}"
  rc=$?
  took=$((SECONDS - start))
  if [ "$rc" = 0 ]; then
    say "$s: passed (${took}s)"
  elif [ "$rc" = 124 ] || [ "$rc" = 137 ]; then
    say "$s: FAILED: stopped after ${TIMEOUT_S}s (CI_STEP_TIMEOUT_S)"
    failed+=("$s (timed out)")
  else
    say "$s: FAILED (exit $rc, ${took}s)"
    failed+=("$s (exit $rc)")
  fi
done
if [ "${#failed[@]}" -gt 0 ]; then
  say "FAILED: ${failed[*]}"
  exit 1
fi
say "OK: ${#wanted[@]} step(s) passed: ${wanted[*]}"
