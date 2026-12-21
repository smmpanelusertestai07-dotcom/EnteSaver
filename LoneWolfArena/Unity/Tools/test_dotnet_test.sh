#!/usr/bin/env bash
# The self-test of Tools/dotnet_test.sh, with stand-ins for dotnet and python3 and a copy of the script in
# a temporary project: no .NET, a second or two. Run it after any change to dotnet_test.sh.
#
#   bash Tools/test_dotnet_test.sh
#
# It checks that the engine-free tests run twice: as the machine is (whatever locale the caller has, and no
# WA_TEST_CULTURE), then under de-DE (the locale de_DE.UTF-8, from which .NET takes the tests' culture, and
# WA_TEST_CULTURE=de-DE, which the test projects' CultureFixture reads) without building again; that dotnet's
# own messages stay English in both (DOTNET_CLI_UI_LANGUAGE=en: the stand-in, like the real dotnet, writes
# German summary lines in a German locale without it, and those count nothing); that every dotnet call uses
# one MSBuild node (-maxcpucount:1) and the filter reaches both runs; and that a failure, a missing test or a
# build error in either run fails the whole, and a failed Python check stops before dotnet.
# Exit code 0: all passed; 1: a check failed (each printed); 3: no temporary folder.
set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd -P)"
# (the stand-ins go into a fresh temporary folder, never anywhere else: with no folder (a full disk, a TMPDIR
# that is not there) "$T/bin/python3" would be the machine's /bin/python3, and the lanes run as root)
T="$(mktemp -d)" || { echo "test_dotnet_test: no temporary folder (mktemp failed)"; exit 3; }
[ -n "$T" ] && [ -d "$T" ] || { echo "test_dotnet_test: no temporary folder (mktemp failed)"; exit 3; }
trap 'rm -rf -- "${T:?}"' EXIT
FAILS=0
ok() { printf 'test_dotnet_test: ok   %s\n' "$*"; }
bad() { printf 'test_dotnet_test: FAIL %s\n' "$*"; FAILS=$((FAILS + 1)); }
check() { local what="$1"; shift; if "$@"; then ok "$what"; else bad "$what"; fi; }

# The project as dotnet_test.sh sees it from its own folder: Tools/, Dotnet/, Assets/WolfArena/Tests/.
P="$T/Unity"
# (the stand-ins' folder is made new, without -p: the script stops rather than write into a folder that was there)
mkdir "${T:?}/bin" || exit 3
mkdir -p "$P/Tools" "$P/Dotnet" "$P/Assets/WolfArena/Tests/Core" || exit 3
cp "$HERE/dotnet_test.sh" "$P/Tools/" || exit 3
touch "$P/Dotnet/WolfArena.Engineless.sln"
# python3 stand-in (check_project.py and the Python tests): passes, or fails with FAKE_PY=fail.
cat > "${T:?}/bin/python3" << 'EOF'
#!/bin/bash
[ "${FAKE_PY:-}" = fail ] && { echo "check_project: a problem"; exit 1; }
echo "Ran 1 test in 0.001s"
echo "OK"
EOF
# dotnet stand-in: one line per call in $CALLS ("<WA_TEST_CULTURE or -> <arguments>") and in $ENVS
# ("LC_ALL=<or -> LANG=<or -> UI=<DOTNET_CLI_UI_LANGUAGE or ->"), then VSTest's summary lines for two test
# assemblies: in German when the locale is German and DOTNET_CLI_UI_LANGUAGE is not en, as the real dotnet
# writes them ("Bestanden!   : Fehler: 0, erfolgreich: 3, ..."). FAKE_BUILD=fail: a compile error, no test
# runs. Under de-DE, FAKE_DE=fail: a test fails; FAKE_DE=fewer: one assembly's tests are missing.
cat > "${T:?}/bin/dotnet" << 'EOF'
#!/bin/bash
printf '%s %s\n' "${WA_TEST_CULTURE:--}" "$*" >> "$CALLS"
printf 'LC_ALL=%s LANG=%s UI=%s\n' "${LC_ALL:--}" "${LANG:--}" "${DOTNET_CLI_UI_LANGUAGE:--}" >> "$ENVS"
if [ "${FAKE_BUILD:-}" = fail ]; then
  echo "Assets/WolfArena/Scripts/Core/X.cs(1,1): error CS1002: ; expected"
  exit 1
fi
german=0
case "${LC_ALL:-${LANG:-}}" in de_*) [ "${DOTNET_CLI_UI_LANGUAGE:-}" = en ] || german=1 ;; esac
summary() {   # passed failed assembly
  local total=$(($1 + $2)) word=Passed! ; [ "$2" = 0 ] || word=Failed!
  if [ "$german" = 1 ]; then
    [ "$2" = 0 ] && word="Bestanden!  " || word="Fehler!     "
    echo "$word : Fehler:     $2, erfolgreich:     $1, übersprungen:     0, gesamt:     $total, Dauer: 5 ms - $3 (net8.0)"
  else
    echo "$word  - Failed:     $2, Passed:     $1, Skipped:     0, Total:     $total, Duration: 5 ms - $3 (net8.0)"
  fi
}
core="3 0"
save="2 0"
rc=0
if [ "${WA_TEST_CULTURE:-}" = de-DE ]; then
  case "${FAKE_DE:-}" in
    fail)
      echo "  Failed WolfArena.Core.Tests.Probe [2 ms]"
      echo "  Error Message:"
      echo "   Expected: \"1.5\"  But was: \"1,5\""
      core="2 1"
      rc=1 ;;
    fewer) save="" ;;
  esac
fi
summary $core WolfArena.Core.Tests.dll
[ -n "$save" ] && summary $save WolfArena.Save.Tests.dll
exit $rc
EOF
chmod 755 "${T:?}/bin/python3" "${T:?}/bin/dotnet"
DT="$P/Tools/dotnet_test.sh"
unset UW_ENV WA_TEST_CULTURE FAKE_PY FAKE_BUILD FAKE_DE DOTNET_CLI_UI_LANGUAGE   # (the caller's env.sh would set the real dotnet)
unset LC_ALL LANG

# dotnet_test.sh with the stand-ins: its exit code in RC, its output in $T/out, the dotnet calls in $T/calls,
# their locales in $T/envs.
run() {
  rm -f "$T/calls" "$T/envs"
  touch "$T/calls" "$T/envs"
  PATH="$T/bin:$PATH" DOTNET="$T/bin/dotnet" CALLS="$T/calls" ENVS="$T/envs" bash "$DT" "$@" > "$T/out" 2>&1
  RC=$?
}
said() { grep -qF -- "$1" "$T/out"; }
call() { sed -n "${1}p" "$T/calls"; }
env_of() { sed -n "${1}p" "$T/envs"; }
calls() { [ "$(grep -c . "$T/calls")" = "$1" ]; }

# 1. Both runs pass.
run
check "all passing: exit 0" test "$RC" = 0
check "two dotnet runs" calls 2
check "the first as the machine is (no WA_TEST_CULTURE)" grep -q '^- test ' <<< "$(call 1)"
check "the first in the caller's locale (none here)" test "$(env_of 1)" = "LC_ALL=- LANG=- UI=en"
check "the second under de-DE (WA_TEST_CULTURE=de-DE)" grep -q '^de-DE test ' <<< "$(call 2)"
check "the second in the locale de_DE.UTF-8, dotnet's messages in English" \
  test "$(env_of 2)" = "LC_ALL=de_DE.UTF-8 LANG=de_DE.UTF-8 UI=en"
check "every run with one MSBuild node (-maxcpucount:1)" test "$(grep -c -- ' -maxcpucount:1' "$T/calls")" = 2
check "every run names its failing tests (console logger at minimal)" \
  test "$(grep -c -- ' --logger console;verbosity=minimal' "$T/calls")" = 2
check "the first run builds" bash -c '! grep -q -- "--no-build" <<< "$0"' "$(call 1)"
check "the second does not build again (--no-build)" grep -q -- ' --no-build' <<< "$(call 2)"
check "both runs test the solution" test "$(grep -c -- '/Dotnet/WolfArena.Engineless.sln' "$T/calls")" = 2
check "the summary gives both runs' counts" said "dotnet_test: OK: 5 passed, 0 failed; under de-DE: 5 passed, 0 failed"

# 2. A filter reaches both runs; a caller's own WA_TEST_CULTURE does not reach the first.
WA_TEST_CULTURE=fr-FR run "FullyQualifiedName~Wa1"
check "with a filter: exit 0" test "$RC" = 0
check "the filter reaches both runs" test "$(grep -c -- ' --filter FullyQualifiedName~Wa1' "$T/calls")" = 2
check "a caller's WA_TEST_CULTURE does not reach the first run" grep -q '^- test ' <<< "$(call 1)"
check "the second run is still de-DE" grep -q '^de-DE test ' <<< "$(call 2)"

# 3. A caller in a German locale (or with dotnet set to German): dotnet's summaries stay English, so both
#    runs are counted.
{ LC_ALL=de_DE.UTF-8 DOTNET_CLI_UI_LANGUAGE=de run; } 2> /dev/null   # (bash warns: no de_DE locale installed)
check "a German caller: exit 0" test "$RC" = 0
check "a German caller: the first run keeps the caller's locale, dotnet's messages in English" \
  test "$(env_of 1)" = "LC_ALL=de_DE.UTF-8 LANG=- UI=en"
check "a German caller: both runs counted" said "dotnet_test: OK: 5 passed, 0 failed; under de-DE: 5 passed, 0 failed"

# 4. A test that fails only under de-DE fails the whole, and its message shows.
FAKE_DE=fail run
check "a failure under de-DE only: exit 1" test "$RC" = 1
check "the failing test is shown" said "Failed WolfArena.Core.Tests.Probe"
check "the summary names the de-DE failure" said "dotnet_test: FAILED: 5 passed, 0 failed; under de-DE: 4 passed, 1 failed"

# 5. A de-DE run that ran fewer tests fails.
FAKE_DE=fewer run
check "fewer tests under de-DE: exit 1" test "$RC" = 1
check "the summary says how many ran" said "under de-DE 3 tests ran, not 5"

# 6. A build error: exit 1, the error shows, no second run.
FAKE_BUILD=fail run
check "a build error: exit 1" test "$RC" = 1
check "the compiler error is shown" said "error CS1002"
check "no de-DE run after a build error" calls 1
check "the summary says no test ran" said "dotnet_test: FAILED: no test ran"

# 7. A failed Python check stops before dotnet.
FAKE_PY=fail run
check "a failed check_project.py: exit 1" test "$RC" = 1
check "no dotnet run after a failed check" calls 0

# 8. The stand-in itself: without DOTNET_CLI_UI_LANGUAGE=en a German locale gives German summaries, which a
#    script that dropped that line would count as nothing (so cases 1 and 3 would fail).
out="$(LC_ALL=de_DE.UTF-8 WA_TEST_CULTURE=de-DE CALLS=/dev/null ENVS=/dev/null "$T/bin/dotnet" test x.sln 2> /dev/null)"
check "the stand-in writes German summaries in a German locale" grep -q "^Bestanden!.*erfolgreich:     3" <<< "$out"

if [ "$FAILS" = 0 ]; then
  echo "test_dotnet_test: OK"
  exit 0
fi
echo "test_dotnet_test: $FAILS check(s) FAILED"
exit 1
