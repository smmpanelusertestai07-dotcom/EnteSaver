#!/usr/bin/env bash
# The engine-free tests in seconds, without Unity: Tools/check_project.py and its unit tests
# (Tools/test_check_project.py), the pre-commit hook's tests (Tools/test_githooks.py), then `dotnet test`
# over Dotnet/WolfArena.Engineless.sln (WolfArena.Core, Core.Crypto, Core.Rules, Save, Server and
# Net.Protocol as netstandard2.1 libraries built from the same .cs files as their asmdefs, and their NUnit
# tests from Assets/WolfArena/Tests/<Area>).
#
#   Tools/dotnet_test.sh                        everything
#   Tools/dotnet_test.sh "FullyQualifiedName~Wa1"   only the matching tests (dotnet test --filter)
#
# Exit code: 0 all passed, 1 a check or a test failed (or nothing ran), 3 dotnet missing.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
if [ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ]; then
  # shellcheck disable=SC1090
  . "$UW_ENV"
fi
DOTNET="${DOTNET:-dotnet}"
command -v "$DOTNET" > /dev/null || { echo "dotnet_test: no dotnet (the .NET 8 SDK)"; exit 3; }
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export VSTEST_ARTIFACTS_DIRECTORY="$here/../Dotnet/TestResults"
python3 "$here/check_project.py" || exit 1
# (the unit tests of check_project.py's own rules: bad manifests, lock files and key setters)
if ! py_out="$(python3 "$here/test_check_project.py" 2>&1)"; then
  printf '%s\n' "$py_out"
  echo "dotnet_test: FAILED: Tools/test_check_project.py"
  exit 1
fi
echo "test_check_project: $(grep -E '^Ran ' <<< "$py_out")"
# (the Unity lanes' pre-commit hook: commits only under LoneWolfArena/Unity/)
if ! py_out="$(python3 "$here/test_githooks.py" 2>&1)"; then
  printf '%s\n' "$py_out"
  echo "dotnet_test: FAILED: Tools/test_githooks.py"
  exit 1
fi
echo "test_githooks: $(grep -E '^Ran ' <<< "$py_out")"
# (no build servers: nothing stays running after the tests)
args=(test "$here/../Dotnet/WolfArena.Engineless.sln" --nologo -v q --disable-build-servers)
[ $# -gt 0 ] && args+=(--filter "$1")
out="$("$DOTNET" "${args[@]}" 2>&1)"
rc=$?
grep -vE "VSTEST_ARTIFACTS_DIRECTORY|^Test run for |^Starting test execution|^A total of [0-9]+ test files? matched|^\s*$" <<< "$out"
passed=$(grep -oE "Passed: +[0-9]+" <<< "$out" | awk '{s+=$2} END {print s+0}')
failed=$(grep -oE "Failed: +[0-9]+" <<< "$out" | awk '{s+=$2} END {print s+0}')
if [ "$rc" = 0 ] && [ "$failed" = 0 ] && [ "$passed" -gt 0 ]; then
  echo "dotnet_test: OK: $passed passed, 0 failed"
  exit 0
fi
echo "dotnet_test: FAILED: $passed passed, $failed failed (dotnet exit $rc)"
exit 1
