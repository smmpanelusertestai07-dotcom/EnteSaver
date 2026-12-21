#!/usr/bin/env bash
# The engine-free tests in seconds, without Unity: Tools/check_project.py and its unit tests
# (Tools/test_check_project.py), the pre-commit hook's tests (Tools/test_githooks.py), then `dotnet test` over
# Dotnet/WolfArena.Engineless.sln (WolfArena.Core, Core.Crypto, Core.Rules, Save, Server and Net.Protocol as
# netstandard2.1 libraries built from the same .cs files as their asmdefs, and their NUnit tests from
# Assets/WolfArena/Tests/<Area>; and WolfArena.PlayerBuild.Tests, which builds Server and Net.Protocol again
# with a player's defines: an APK's live server and relay), TWICE: as the machine is, then under de-DE, a
# culture that writes 1,5 for 1.5 (a phone's language may: PLAN 2.9). The second run tests the binaries the
# first run built, in the locale de_DE.UTF-8 (LC_ALL and LANG: .NET takes the tests' culture from them, so the
# run is de-DE whatever the tests do) and with WA_TEST_CULTURE=de-DE, which the test projects' CultureFixture
# (Tests/Core, the foundation lane's) reads to set both cultures. dotnet's own messages stay English in both
# runs (DOTNET_CLI_UI_LANGUAGE=en): the counts below read its "Passed:" lines, which de_DE would turn into
# "erfolgreich:". One MSBuild node (-maxcpucount:1): the machine's CPUs are shared with every lane.
#
#   Tools/dotnet_test.sh                        everything
#   Tools/dotnet_test.sh "FullyQualifiedName~Wa1"   only the matching tests (dotnet test --filter), both runs
#
# Exit code: 0 all passed, 1 a check or a test failed (or nothing ran), 3 dotnet missing.
# Its own test: bash Tools/test_dotnet_test.sh (stand-ins for dotnet and python3), after any change here.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
if [ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ]; then
  # shellcheck disable=SC1090
  . "$UW_ENV"
fi
DOTNET="${DOTNET:-dotnet}"
command -v "$DOTNET" > /dev/null || { echo "dotnet_test: no dotnet (the .NET 8 SDK)"; exit 3; }
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_CLI_UI_LANGUAGE=en   # (dotnet's messages, whatever the locale: the counts read them)
export VSTEST_ARTIFACTS_DIRECTORY="$here/../Dotnet/TestResults"
python3 "$here/check_project.py" || exit 1
# (the unit tests of check_project.py's own rules: bad manifests, lock files, key setters, the Godot version,
# the culture rule)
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

# One `dotnet test` over the solution: $1 the culture ("": none, the caller's locale and no WA_TEST_CULTURE;
# "de-DE": the locale de_DE.UTF-8 and WA_TEST_CULTURE=de-DE), then more arguments for dotnet test. Prints
# the run's lines; sets RC, PASSED, FAILED and TOTAL. (no build servers: nothing stays running after the tests)
# The console logger at minimal: each assembly's summary, and a failing test's name, message and stack (MSBuild's
# own -v q alone keeps only the summaries, so a CI log could not say which test failed).
run_tests() {
  local culture="$1" out
  shift
  local -a env_cmd=(env -u WA_TEST_CULTURE)
  [ -n "$culture" ] && env_cmd=(env "WA_TEST_CULTURE=$culture" "LC_ALL=${culture/-/_}.UTF-8" "LANG=${culture/-/_}.UTF-8")
  out="$("${env_cmd[@]}" "$DOTNET" test "$here/../Dotnet/WolfArena.Engineless.sln" --nologo -v q \
    --logger "console;verbosity=minimal" --disable-build-servers -maxcpucount:1 "$@" 2>&1)"
  RC=$?
  grep -vE "VSTEST_ARTIFACTS_DIRECTORY|^Test run for |^Starting test execution|^A total of [0-9]+ test files? matched|^\s*$" <<< "$out"
  PASSED=$(grep -oE "Passed: +[0-9]+" <<< "$out" | awk '{s+=$2} END {print s+0}')
  FAILED=$(grep -oE "Failed: +[0-9]+" <<< "$out" | awk '{s+=$2} END {print s+0}')
  TOTAL=$(grep -oE "Total: +[0-9]+" <<< "$out" | awk '{s+=$2} END {print s+0}')
  return 0
}

filter=()
[ $# -gt 0 ] && filter=(--filter "$1")
run_tests "" ${filter[@]+"${filter[@]}"}
rc1=$RC passed1=$PASSED failed1=$FAILED total1=$TOTAL
if [ $((passed1 + failed1)) = 0 ]; then
  echo "dotnet_test: FAILED: no test ran (dotnet exit $rc1: a build error above, or a filter that matches nothing)"
  exit 1
fi
echo "dotnet_test: the same tests under de-DE (LC_ALL=de_DE.UTF-8, WA_TEST_CULTURE=de-DE):"
run_tests de-DE --no-build ${filter[@]+"${filter[@]}"}
rc2=$RC passed2=$PASSED failed2=$FAILED total2=$TOTAL
counts="$passed1 passed, $failed1 failed; under de-DE: $passed2 passed, $failed2 failed"
if [ "$rc1" = 0 ] && [ "$failed1" = 0 ] && [ "$passed1" -gt 0 ] \
  && [ "$rc2" = 0 ] && [ "$failed2" = 0 ] && [ "$total2" = "$total1" ]; then
  echo "dotnet_test: OK: $counts"
  exit 0
fi
why=""
[ "$rc1" = 0 ] || why+=" (dotnet exit $rc1)"
[ "$rc2" = 0 ] || why+=" (de-DE run: dotnet exit $rc2)"
[ "$total2" = "$total1" ] || why+="; under de-DE $total2 tests ran, not $total1"
echo "dotnet_test: FAILED: $counts$why"
exit 1
