#!/usr/bin/env bash
# uwrun - the Wolf Arena Unity slot tool. Every lane runs the Unity Editor through it, never directly.
#
#   uwrun compile <worktree>                          compile check: every assembly in the Editor, then the
#                                                     Android player scripts; errors and warnings as file:line
#   uwrun test <worktree> [editmode|playmode] [filter]  Unity Test Framework run: the counts and every failure
#   uwrun apk <worktree> <out.apk> [goldens|fast|nopacing]
#                                                     Android APK (debug key) through the Unity CLI's build command;
#                                                     goldens: the golden runner's test app instead (PLAN 3.6);
#                                                     fast: a fast test APK (ARM64 only, IL2CPP C++ Debug);
#                                                     nopacing: a test APK without Android's frame pacing
#   uwrun shot <worktree> <scene> <out.png> [w h]     one scene as the player sees it, in a PNG (default 1280 720,
#                                                     the Godot game's viewport); out.png outside the repository
#   uwrun status                                      the slots and who holds them, the Unity Editors running, the
#                                                     APK builds, the free memory and disk, the runs waiting in turn
#   uwrun setup <worktree>                            core lane / integrator only: apply the project settings
#                                                     (WolfArena.EditorTools.ProjectSetup) and copy them back
#
# <worktree> is a git worktree of the repository (uwrun finds LoneWolfArena/Unity in it) or the Unity
# project folder itself. Relative paths are fine.
#
# HOW IT WORKS. A slot is a persistent Unity project folder ($UW_SLOT_DIR/<n>) with a warm Library. A run
# takes a free slot (flock; at most $UW_SLOTS at once) and waits while $UW_EDITORS_MAX Unity Editors
# already run on this machine (Unity Personal's licence limit; asset import workers do not count). It
# mirrors the worktree's Assets, Packages, ProjectSettings and Goldens (the golden files tests read; not
# imported, never shipped) into the slot (rsync --delete), runs the Editor in batch mode (no graphics,
# Android as the build target) under a time limit, and prints the result.
# Unity writes a .meta for every new file: uwrun copies new .meta files back into the worktree (it never
# overwrites one) - commit them with the file. Packages/packages-lock.json too, when Unity changed it.
# Each run's Editor log (and the test results) is copied into the worktree's Logs/ folder (git-ignored),
# with the slot's paths turned into the worktree's, and uwrun prints that path: read and edit your own
# files, never the slot's (the next run there overwrites them).
# Whatever happens (an error, a timeout, Ctrl-C, uwrun itself killed, even with SIGKILL), no Editor of the
# run is left running: the run's command has its own time limit (timeout, which holds when uwrun is gone)
# and gets SIGTERM as soon as uwrun dies, and a run that finds a slot still held by what a dead uwrun left
# running stops it. uwrun stops only what it started (each run's command, and all that it starts, carry
# UW_RUN_TOKEN and UW_RUN_SLOT_DIR in their environment): never a program that merely names the slot (a
# tail of its log), never its callers, and never the services Unity shares between Editors: its licensing
# client, and a C# compiler server that a compile can still reach (THE MACHINE'S MEMORY: those of ended runs
# that nobody can reach any more are stopped).
# The Android build's Gradle runs with its own home (UW_GRADLE_HOME, default $UW_SLOT_DIR/gradle; its
# download cache is shared by the slots); the first build downloads Unity's Gradle dependencies (the
# Android Gradle plugin and AndroidX) from Google's Maven, the Gradle plugin portal and Maven Central.
# The APK is signed with Unity's debug key; no signing key or password ever reaches Unity or Gradle (they
# write them into the slot in plain text): Tools/build_apk.sh signs a release build with apksigner.
# THE GOLDENS APK (uwrun apk <worktree> <out.apk> goldens; PLAN 3.6) is the golden runner's test app,
# com.lonewolf.arena.unity.goldens (ARM64 only; a development build, as every test player of Unity's Test
# Framework is: the packages' test code needs DEBUG): on a phone it runs the golden suites
# ([Category("Golden")]) of the engine-free test assemblies under IL2CPP, in German, one logcat line per
# suite. In the slot only (the worktree never changes; the next run's mirror puts the slot back), uwrun
# makes those test assemblies and the runner's (Tests/GoldenRunner) build for the player too and keeps every
# other test assembly in the Editor; WolfArena.EditorTools.BuildTools.BuildGoldensApk packs Goldens/ into
# the APK and builds the runner's scene alone. The APK is delivered only when it holds the runner, every
# test assembly and every golden file it names.
# A FAST TEST APK (uwrun apk <worktree> <out.apk> fast, or WA_FAST=1) is the game's debug-key APK for the cloud
# phones (ARM64 Pixels), built faster: for that build only, in the slot (after ProjectSetup.Check; put back
# after the build), WolfArena.EditorTools.BuildTools makes it ARM64 alone and sets IL2CPP's C++ compiler
# configuration to Debug (quicker to build, slower to run) and its code generation to faster (smaller) builds.
# Never a release build: refused with UW_RELEASE_KEYS_FD and for a project that builds com.lonewolf.arena (and
# Tools/build_apk.sh refuses WA_FAST); never the goldens APK. An APK with more than ARM64 code (a worktree whose
# BuildTools makes no fast build yet) is delivered with a note that it is no fast test APK.
# A TEST APK WITHOUT FRAME PACING (uwrun apk <worktree> <out.apk> nopacing, or WA_NO_PACING=1) is the game's debug-key
# APK in all but one setting, to run beside the usual one on a phone that shows fewer frames than the game asks for: for
# that build only, in the slot (after ProjectSetup.Check; put back after the build), WolfArena.EditorTools.FramePacingOff
# turns Unity's Optimized Frame Pacing (Swappy) off. Never a release build: refused as a fast test APK is (and
# Tools/build_apk.sh refuses WA_NO_PACING); never the goldens APK, the live-test build or a fast test APK (slower code,
# and this one is for comparing frame rates). It is delivered only when it holds no frame pacing library (PACING_LIB).
# A SHOT (uwrun shot) is the one run with graphics: the Editor in batch mode with OpenGL core (-force-glcore)
# on Mesa's llvmpipe, under xvfb-run (a private X display without TCP; its auth file in the slot; Mesa's
# shader cache off). WolfArena.EditorTools.Shot plays the app's start (Bootstrap) and then the scene, waits
# UW_SHOT_WAIT_S seconds (default 2) and captures the play mode screen. The game's own files (its
# persistentDataPath with the PlayerPrefs, its temporaryCachePath) go to folders of the shot's own (the
# product name "Wolf Arena shot <slot>", set only in the slot), which uwrun deletes after the run, however
# it ends (and before the next shot of the slot); the PNG leaves the slot. The Editor writes the play mode
# screen's size into Unity's per-user file of the game view's sizes (SHOT_SIZES, which every Editor of the
# user reads): uwrun keeps that file before the run and puts it back after it (deletes it when there was
# none), and the next shot puts it back when a killed one could not; so one shot runs at a time on the
# machine (the shot lock, taken before the slot). Xvfb removes its own lock and socket when it ends. A PNG
# never goes into a git work tree (unless git ignores the path) or a slot. Now and then Unity hangs at its own exit: an
# Editor that still runs UW_SHOT_END_S seconds (default 30) after the log says that the PNG is written ("WOLFARENA shot
# ok") is ended by uwrun, and the shot is as good as any other.
# THE RELEASE FENCE (PLAN 2.11; Tools/AGENTS.txt: RELEASE BUILD). A release build's keys (the save secret and the
# signers: BuildKeys.Release.cs, the release half of WolfArena.App.BuildKeys) exist as a file only inside a build
# slot, for one build: Tools/build_apk.sh --release gives their text on a pipe, file descriptor UW_RELEASE_KEYS_FD,
# to `uwrun apk <worktree> <out.apk>` (that command only: every other one refuses it; a file is never taken).
# uwrun reads the pipe at once, before it waits for a slot (the text then waits in its memory only), takes text of
# exactly that form only, and writes the file into the slot after the mirror, and only when the slot's project is
# the test app's (com.lonewolf.arena.unity, as every project: ProjectSetup.Check) and the slot is in no git work
# tree. With the keys come the release's Android versionCode and version name (WA_RELEASE_VERSION_CODE and
# WA_RELEASE_VERSION_NAME, from build_apk.sh's --version-code and --version-name; refused without the keys, by
# every command): uwrun gives them to that build's Editor alone, and BuildTools' release mode (ReleaseMode: THE
# ONE RELEASE SWITCH) makes that one build the real game, com.lonewolf.arena, with that version and live writes on;
# keys without a version build nothing (never a test app with the keys: a debug-key app with the real secret could
# sign profiles). The build is never a development build; its log stays in the slot (the lines
# uwrun prints have the keys' values blanked out) and nothing is copied back into the worktree. After the build,
# however it ends,
# uwrun wipes the file, its .meta and the build files made from it (Library/ScriptAssemblies, Library/Bee, Temp,
# Builds, the run's logs, and the workspaces in the shared Gradle home that hold a value of the keys: Gradle's
# unpacked copy of the Unity library; Gradle's build cache stays off) before the slot is free again; a run
# killed with SIGKILL leaves the slot marked (uwrun-release.wipe) and the next run of that slot wipes it first.
# The next build there starts cold (IL2CPP again: about 8 minutes). No run starts while the worktree's Unity
# project holds a file of that name (or its .meta), in any folder.
# THE DEAD SERVERS (the owner's rule: local runs never touch the live servers). Every run that starts an Editor
# (compile, test, apk, shot, setup) gives it LW_SERVER_URL=http://127.0.0.1:9 and LW_MQTT_URL=ws://127.0.0.1:9,
# this machine's discard port, where nothing listens, when the caller has none (or an empty one): the game's
# server and relay in the Editor (ServerApi and Cloud read the two in the Editor and under dotnet only, and
# without them talk to those same dead addresses). A caller's own is passed on only when it is on this machine:
# http(s):// (the server) or ws(s):// (the relay), then 127.0.0.1, localhost or [::1], a port or none, a path or
# none (a lane's mock, a local wrangler dev). Any other address (the live servers' above all) stops the run (exit
# 2) before it waits for a slot: no Editor starts. An APK never holds them: a player build compiles their read
# out (the #if of ServerConfig.EnvUrl and Cloud.RelayUrl) and talks to the live servers as the released game
# does (ServerConfig.PlayerBuild, RelayConfig.PlayerBuild), and the build reads no LW_ variable; the Editor that
# builds it has the dead ones too. (The goldens APK alone, the tests on a phone, keeps the server's read, as the
# Editor does: WA_GOLDENS. A phone gives an app no such variable; its tests set their own.)
# The one exception is a person's, for one run: `uwrun test` with LW_LIVE_STATUS=1 lets
# Tests/Net/Http/LiveStatusTests name the live server in-process, past this check, and ask it for GET /v1/status
# (read only); uwrun says so when it is set. No gate, script or agent sets it.
# THE SERVER'S CODE (sp-release). A slot holds only the project, so the suites that run the server's code with node
# (the local match stack, the WA1 check: Tests/Server/ServerCode.cs) would find none there: `uwrun test` gives its
# Editor LW_SERVER_CODE, the worktree's LoneWolfArena/server (read only; the node scripts run from the worktree's
# Goldens beside it, on 127.0.0.1 alone), unless the caller names one; the other commands never pass it on.
# THE LIVE-TEST BUILD (sp-release; plan S28). The one marked test APK that may talk to the live server within
# WolfArena.Server.LiveTestBuild's rules: Tools/build_apk.sh --live-test --accounts <ids> gives `uwrun apk <worktree>
# <out.apk>` (that command only, for the game: never the goldens APK, a fast test APK or a release; every other
# command refuses it) the build's test accounts as UW_LIVE_TEST_ACCOUNTS (1 to 4 account ids of 32 lower-case hex
# digits, joined by commas). uwrun gives them to that build's Editor alone, as WA_LIVE_TEST_ACCOUNTS (a caller's
# WA_LIVE_TEST_ACCOUNTS never reaches an Editor), and BuildTools' release mode (ReleaseMode) makes that one build the
# live-test build: the test app's package and Unity's debug key, the version name BuildInfo.UnityVersionName with
# "-LIVETEST", the live-test define, and the accounts as a text asset written into the slot for that build only.
# THE TEST-WORLD BUILD. The one marked test APK whose servers are a private test world of ours and nothing else, within
# WolfArena.Server.TestWorldBuild's rules: Tools/build_apk.sh --test-world <file> gives `uwrun apk <worktree> <out.apk>`
# (that command only, for the game: never the goldens APK, a fast test APK, one without frame pacing, a release or the
# live-test build; every other command refuses it) the path of a file with the world's address as UW_TEST_WORLD_FILE (one
# line, https://<host>/<gate>). The address is a secret: uwrun prints no part of it, puts the path alone into that build's
# Editor's environment, as WA_TEST_WORLD_FILE (a caller's WA_TEST_WORLD_FILE never reaches an Editor), and blanks it out
# of the build's lines and of the log it keeps in the worktree, should Unity ever write it there. BuildTools' release mode
# (ReleaseMode) makes that one build the test-world build: an app of its own (com.lonewolf.arena.world, WOLF WORLD TEST),
# the version name BuildInfo.UnityVersionName with "-TESTWORLD", the test-world define, and the address as a text asset
# written into the slot for that build only. The slot's build files (Library) hold it until the next build there: they
# never leave the machine, and Tools/build_apk.sh delivers no APK of another kind that holds such a text.
# Its second kind, with money (build_apk.sh's --test-money): WA_TEST_WORLD_WITH_MONEY=1 beside that path, passed on to that
# build's Editor alone; without a test world it reaches no Editor.
# THE COMMIT. `uwrun apk` gives the build's Editor the commit the APK is built from as WA_COMMIT (never a caller's): the
# short sha of the worktree's HEAD, with "+changes" when the project's folder holds a file that is not as in that commit (a
# new one too; not one git ignores), nothing for a project in no git work tree. BuildTools' BuildStampSetup writes it, with
# the build number, into the app's first line in the phone's log, in every kind of build: a phone's log says which code it ran.
# A run needs room: a slot's Library, an IL2CPP build and Gradle's caches take gigabytes, and a full disk
# breaks the work of every lane on the machine (the Godot lanes' too). A run does not start (exit 3) while
# a disk it writes to (the slots, the Gradle home, the worktree, an APK's folder) has less than
# UW_MIN_FREE_GB GB free (default 5; 0 turns the check off): checked before the wait for a slot, and again
# once the run has one (the disk may have filled meanwhile), before anything is copied into it.
# THE MACHINE'S MEMORY (15 GB, no swap; an Editor with its compilers takes 2 to 4 GB, an APK build more). A run
# starts its Editor only while the machine has UW_MIN_FREE_MB MB available (MemAvailable, or what is left of the
# memory group uwrun runs in when that is less: a container gives its commands less than the machine has, and over it
# the kernel kills the biggest of them, an Editor; default 5000; 0 turns
# the check off), and UW_EDITOR_MB MB more (default 3000; 0: none) for each run of the other slots that took its
# slot less than UW_EDITOR_START_S seconds ago (default 120): an Editor takes its memory in its first minutes, long
# after the start lock is gone, so two runs never both count the same free memory. Else it waits as for a slot
# (licence place and memory are checked under the same start lock). The first Editor (no other run holds a slot, and
# uwarm has none open) starts with what memory there is: the check guards a second and a third Editor, and other work
# alone never stalls every Unity run. At most UW_APK_MAX APK builds (IL2CPP and Gradle: the heaviest runs; default 1) run at
# once: an APK build takes its turn (apk.<n>.lock, fd 6) before its slot, so one that waits holds no slot, and its
# command keeps the turn as it keeps the slot's lock. Every Editor runs with UW_JOB_WORKERS job worker threads
# (-job-worker-count; default 2; 0: Unity's own count), and an APK build's Gradle with a heap of
# UW_GRADLE_HEAP_MB MB (default 2048; 0: Unity's default, 4096): BuildTools sets Unity's Android external tools
# setting (maxJvmHeapSize, which every Editor of the user shares) for every build, so none depends on what an
# earlier (or killed) build left there. Each Editor starts a C# compiler server (Roslyn's VBCSCompiler), which
# outlives it for about 10 minutes with hundreds of MB: a run stops those nobody can reach any more
# (reap_compilers) when it ends and while the memory is short; then it also ends uwarm's open Editor
# (Tools/uwarm.py: 2 to 3 GB) once that has had no run for 5 minutes. uwrun prints the memory available when the run
# starts and ends and the least seen while it ran (every 2 s), and writes them to the machine's run log
# (UW_RUN_LOG, default $UW_SLOT_DIR/uwrun-runs.log: a line as each run starts and ends).
# THE PROCESSOR. The kernel shares it by session, not by process (autogroups), and an Editor makes a session of its own:
# with twenty agents on the machine an Editor and all its compilers get as much of it as one script of theirs, whatever
# `nice` says (that counts only inside a session). So a run sets its Editor's session to UW_CPU_NICE (default -5: about
# three times a plain session's share; 0 leaves it) once it runs. That needs root; without it nothing changes.
# An APK build is hours of C++ in one session, it is the only one on the machine (THE APK TURN) and other work waits for
# it: every session of its run (the Editor's with its compilers, Gradle's) gets UW_APK_CPU_NICE (default -16: 35 times a
# plain session's share, so it comes before the tests while it runs; 0 leaves them). And its time limit is not the clock's:
# only the time in which the build had a processor, or asked for none, counts. What its threads stood in the queue for a
# processor that others had does not (the kernel counts it for each thread: /proc/<pid>/task/<tid>/schedstat); without that,
# a build that does its work well is stopped for the others' (399 of 878 C++ files in 45 minutes, once). A build that hangs
# asks for no processor: it is stopped at its limit. By the clock a build ends at four times its limit, whatever it had.
# A stopped build loses nothing: what it has made stays in the slot (Library/Bee), and the next APK build goes there.
# THE COPY into a slot is by content: a file that says the same keeps its date there. Unity's build tool compiles by
# date, and every worktree has its own dates for the same 3,000 files: with them each run compiled every assembly again.
# A run also tries the free slot first that had its worktree last, an APK build the one that built the last APK; but one
# that still holds a killed release build's keys goes before all (its run wipes them: THE RELEASE FENCE).
# THE QUEUE. The runs that wait for a slot take it in turn: the runs of the lanes in UW_PRIORITY_LANES (lane
# names, as "combat chars online", or their branches, ulane/combat; a run's lane is its worktree's branch,
# ulane/<lane>) before the others, and a run that has waited UW_PRIORITY_AGE_S seconds (default 600) before
# both, the longest waiting first, so no run waits for ever; within each, first come first served. A waiting
# run has its place in $UW_SLOT_DIR/queue (a file named by its run token, renewed while it waits; gone when it
# takes a slot or ends; a dead uwrun's, or one not renewed for a minute, does not count), and only the run first
# in line takes a free slot. The APK builds that wait for their turn, and the shots, take it by the same rules
# (their places in queue.apk, queue.shot), and a run that holds such a turn goes first in the slots' line: no
# other APK build (or shot) can start while it waits. Its wait for the turn counts as waiting. uwrun status
# shows the lines. (An older uwrun takes no place: it takes a free slot.)
# THE MACHINE'S SETTINGS (UW_SLOTS, UW_EDITORS_MAX, the memory's and the queue's) are env.sh's alone: a caller's
# are dropped before env.sh is read, so no run skips a check or jumps the line.
#
# EXIT CODES (a script can trust them): 0 ok | 1 failed (compile errors, failing tests, the build failed)
#   2 usage (and a server or relay not on this machine: THE DEAD SERVERS) | 3 setup problem (env.sh, the
#   project or a tool missing; too little free disk) | 4 timed out
#   5 no slot in time (or too little memory all that time; for a shot, an APK build: no turn in time)
# Times: UW_TIMEOUT (seconds; default compile 1200, test 2400, apk 3600 (of the processor: THE PROCESSOR), shot 1200,
# setup 1800), UW_WAIT_S
# (the wait for a slot, a shot's for its turn, an APK build's for its turn; default 5400).
# Machine paths live only in env.sh (UW_ENV, which the launcher sets), never in this file.
set -uo pipefail

say() { printf 'uwrun: %s\n' "$*"; }
fail_setup() { say "$*" >&2; exit 3; }
usage() { sed -n '2,15p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }

[ -n "${UW_ENV:-}" ] && [ -f "${UW_ENV}" ] || fail_setup "UW_ENV is not set to this machine's env.sh: run uwrun through its launcher (Tools/AGENTS.txt)"
# THE MACHINE'S SETTINGS: env.sh's alone (a caller's would skip the memory check or the APK turn, or jump the line);
# the defaults below hold where env.sh has none. (UW_MEMINFO, UW_MEMGROUP and UW_RUN_LOG: the self-test's env.sh sets them.)
unset UW_SLOTS UW_EDITORS_MAX UW_MIN_FREE_MB UW_EDITOR_MB UW_EDITOR_START_S UW_APK_MAX UW_JOB_WORKERS UW_GRADLE_HEAP_MB UW_CPU_NICE \
  UW_APK_CPU_NICE UW_SHOT_END_S UW_PRIORITY_LANES UW_PRIORITY_AGE_S UW_MEMINFO UW_MEMGROUP UW_RUN_LOG UW_WARM_DIR
# shellcheck disable=SC1090
. "$UW_ENV"
for v in UNITY_EDITOR UNITY_CLI UW_SLOT_DIR; do
  [ -n "${!v:-}" ] || fail_setup "$v is not set in $UW_ENV"
done
[ -x "$UNITY_EDITOR" ] || fail_setup "no Unity Editor at $UNITY_EDITOR"
for tool in rsync flock setsid timeout python3; do
  command -v "$tool" > /dev/null || fail_setup "$tool is missing (rsync: apt-get install -y rsync; flock, setsid: util-linux; timeout: coreutils)"
done
SLOTS="${UW_SLOTS:-2}"
EDITORS_MAX="${UW_EDITORS_MAX:-3}"
WAIT_S="${UW_WAIT_S:-5400}"
# THE MACHINE'S MEMORY (above); check_limits checks them before a run waits for anything.
MIN_FREE_MB="${UW_MIN_FREE_MB:-5000}"
EDITOR_MB="${UW_EDITOR_MB:-3000}"
EDITOR_START_S="${UW_EDITOR_START_S:-120}"
APK_MAX="${UW_APK_MAX:-1}"
JOB_WORKERS="${UW_JOB_WORKERS:-2}"
GRADLE_HEAP_MB="${UW_GRADLE_HEAP_MB:-2048}"
CPU_NICE="${UW_CPU_NICE:--5}"            # (THE PROCESSOR, above)
APK_CPU_NICE="${UW_APK_CPU_NICE:--16}"
SHOT_END_S="${UW_SHOT_END_S:-30}"        # (A SHOT, above)
MEMINFO="${UW_MEMINFO:-/proc/meminfo}"   # (the kernel's; the self-test's stand-in in the self-test)
MEMGROUP="${UW_MEMGROUP:-}"              # (the folder of uwrun's memory group in the kernel's file system: memory_group)
WARM_INFO="${UW_WARM_DIR:-${UW_HOME:-}/warm}/1.json"   # (uwarm's open Editor: which process, since when)
RUN_LOG="${UW_RUN_LOG:-$UW_SLOT_DIR/uwrun-runs.log}"
# THE QUEUE (above); check_limits checks them too.
PRIORITY_LANES="${UW_PRIORITY_LANES:-}"
PRIORITY_AGE_S="${UW_PRIORITY_AGE_S:-600}"
QUEUE_DIR="$UW_SLOT_DIR/queue"            # (the runs that wait for a slot)
QUEUE_APK_DIR="$UW_SLOT_DIR/queue.apk"    # (the APK builds that wait for their turn)
QUEUE_SHOT_DIR="$UW_SLOT_DIR/queue.shot"  # (the shots that wait for their turn)
export DO_NOT_TRACK=1 UNITY_NO_BANNER=1 UNITY_NON_INTERACTIVE=1
# No signing key, password or key path of a caller reaches Unity or Gradle; UW_RUN_* belong to one run. A
# release build's keys come on a pipe (THE RELEASE FENCE): its file descriptor is taken here and never passed
# on (read_release_keys reads and closes it); a keys FILE (UW_RELEASE_KEYS, an older build_apk.sh's) is refused.
RELEASE_FD="${UW_RELEASE_KEYS_FD:-}"
OLD_RELEASE_KEYS="${UW_RELEASE_KEYS:-}"
# (the release's version comes with its keys alone, and reaches that build's Editor alone: BuildTools' ReleaseMode)
RELEASE_CODE="${WA_RELEASE_VERSION_CODE-}"
RELEASE_NAME="${WA_RELEASE_VERSION_NAME-}"
RELEASE_VERSION_GIVEN="${WA_RELEASE_VERSION_CODE+x}${WA_RELEASE_VERSION_NAME+x}"
unset WA_KEYSTORE WA_KEY_ALIAS WA_KEY_PASS_FILE LW_KEYSTORE LW_KEY_PASS LW_KEY_DIR LW_KEY_ALIAS LW_EXTRA_SIGNERS \
  LW_SAVE_SECRET UW_RELEASE_KEYS UW_RELEASE_KEYS_FD UW_RUN_SLOT_DIR UW_RUN_TOKEN WA_RELEASE_VERSION_CODE \
  WA_RELEASE_VERSION_NAME
# [sp-release] (THE LIVE-TEST BUILD's accounts: build_apk.sh --live-test's, for `uwrun apk` alone; its Editor gets them as
# WA_LIVE_TEST_ACCOUNTS from uwrun, never from a caller)
LIVE_TEST_ACCOUNTS="${UW_LIVE_TEST_ACCOUNTS-}"
LIVE_TEST_GIVEN="${UW_LIVE_TEST_ACCOUNTS+x}"
unset UW_LIVE_TEST_ACCOUNTS WA_LIVE_TEST_ACCOUNTS
# (THE TEST-WORLD BUILD's file with its address: build_apk.sh --test-world's, for `uwrun apk` alone; its Editor gets the path
# as WA_TEST_WORLD_FILE from uwrun, never from a caller)
TEST_WORLD_FILE="${UW_TEST_WORLD_FILE-}"
TEST_WORLD_GIVEN="${UW_TEST_WORLD_FILE+x}"
TEST_WORLD_MONEY="${WA_TEST_WORLD_WITH_MONEY-}"
unset UW_TEST_WORLD_FILE WA_TEST_WORLD_FILE WA_TEST_WORLD_WITH_MONEY
RELEASE_PACKAGE="com.lonewolf.arena"
TEST_PACKAGE="com.lonewolf.arena.unity"   # (the package of every project, the release's too: ProjectSetup.AndroidId)
KEYS_FILE="Assets/WolfArena/Scripts/App/BuildKeys.Release.cs"   # (in a slot only, for a release build)
KEYS_NAME="${KEYS_FILE##*/}"   # (no file of this name, nor its .meta, in a worktree's project: in any folder)
RELEASE_TEXT=""   # (a release build's keys, read from build_apk.sh's pipe; written only into the slot)
RELEASE_VALUES=""   # (their values, one per line, for REDACT)
RELEASE_MARK="uwrun-release.wipe"   # (in a slot: a release build's files are there until it is gone)
PACING_LIB="libswappywrapper.so"    # (Unity's frame pacing library: in every APK whose frames are paced)
PACING_NOT_FAST="a test APK without frame pacing is never a fast one (IL2CPP C++ Debug is slower code, and it is for comparing frame rates)"

CMD="${1:-}"
[ $# -gt 0 ] && shift
# (what uwrun gives an APK build's Editor itself: never a caller's; WA_FAST=1 asks for a fast test APK and
# WA_NO_PACING=1 for one without frame pacing, which BuildTools makes when uwrun passes it on: for that build only)
unset WA_GRADLE_HEAP_MB WA_COMMIT
FAST="${WA_FAST:-}"
NO_PACING="${WA_NO_PACING:-}"
unset WA_FAST WA_NO_PACING

# A process's start time (clock ticks after boot): with its PID it names the process, even after the PID
# is reused.
start_time() {
  local s
  s="$(cat "/proc/$1/stat" 2> /dev/null)" || return 1
  s="${s##*) }"
  # shellcheck disable=SC2086
  set -- $s
  [ $# -ge 20 ] || return 1
  printf '%s\n' "${20}"
}

# This run's token (in the environment of everything the run starts) and the processes a sweep spares:
# uwrun itself and every process above it (the caller's shell, its tool).
TOKEN="$$.$(start_time $$)"
SPARE=" $$ "
p=$$
while p="$(awk '/^PPid:/ {print $2}' "/proc/$p/status" 2> /dev/null)" && [ -n "$p" ] && [ "$p" -gt 1 ]; do
  SPARE+="$p "
done

# "pid:start" of every process whose environment holds the entry (NAME=VALUE), except uwrun, its callers
# and the services Unity shares between Editors (its licensing client serves every Editor of the machine; a
# C# compiler server, every Editor's compiles: reap_compilers stops those nobody can reach any more).
env_pids() {
  local f pid args start
  for f in $(grep -lzxF -- "$1" /proc/[0-9]*/environ 2> /dev/null); do
    pid="${f#/proc/}"
    pid="${pid%/environ}"
    case "$SPARE" in *" $pid "*) continue ;; esac
    args="$(tr '\0' ' ' < "/proc/$pid/cmdline" 2> /dev/null)" || continue
    case "$args" in *Unity.Licensing.Client* | *VBCSCompiler*) continue ;; esac
    start="$(start_time "$pid")" || continue
    printf '%s:%s\n' "$pid" "$start"
  done
  return 0
}

# Those of the given "pid:start" still running (the same process, not a new one with its PID).
alive_of() {
  local e
  for e in "$@"; do
    [ "$(start_time "${e%%:*}" 2> /dev/null)" = "${e#*:}" ] && printf '%s\n' "$e"
  done
  return 0
}

# Stops every process whose environment holds the entry: SIGTERM (again each second for the processes a
# dying run still starts), SIGKILL for those left after 8 s. With "once": only the processes there at the
# start (when another run may take the slot meanwhile).
sweep() {
  local entry="$1" once="${2:-}" i
  local -a procs=() left=()
  mapfile -t procs < <(env_pids "$entry")
  [ "${#procs[@]}" -gt 0 ] || return 0
  kill -TERM "${procs[@]%%:*}" 2> /dev/null
  for i in 1 2 3 4 5 6 7 8; do
    sleep 1 6>&- 7>&- 8>&- 9>&-   # (uwrun's own helpers never hold a lock after uwrun is gone)
    if [ -n "$once" ]; then
      mapfile -t left < <(alive_of "${procs[@]}")
    else
      mapfile -t left < <(env_pids "$entry")
      [ "${#left[@]}" -gt 0 ] && kill -TERM "${left[@]%%:*}" 2> /dev/null
    fi
    [ "${#left[@]}" -gt 0 ] || return 0
    procs=("${left[@]}")
  done
  mapfile -t left < <(alive_of "${procs[@]}")
  [ "${#left[@]}" -gt 0 ] && kill -KILL "${left[@]%%:*}" 2> /dev/null
  sleep 1 6>&- 7>&- 8>&- 9>&-
  return 0
}

# The Unity project in a worktree (or the project itself), as an absolute path.
find_project() {
  local p
  p="$(cd "${1:-}" 2> /dev/null && pwd -P)" || return 1
  if [ -f "$p/ProjectSettings/ProjectVersion.txt" ] && [ -d "$p/Assets" ]; then
    printf '%s\n' "$p"
  elif [ -f "$p/LoneWolfArena/Unity/ProjectSettings/ProjectVersion.txt" ]; then
    printf '%s\n' "$p/LoneWolfArena/Unity"
  else
    return 1
  fi
}

# The free space (KiB) on the disk of a folder (one not made yet: of the folder it will be made in);
# nothing when df cannot tell.
free_kb() {
  local d="$1" kb
  until [ -e "$d" ]; do d="$(dirname "$d")"; done
  kb="$(LC_ALL=C df -Pk -- "$d" 2> /dev/null | awk 'NR == 2 { print $4 }')"
  [[ "$kb" =~ ^[0-9]+$ ]] && printf '%s\n' "$kb"
  return 0
}
gb_of_kb() { LC_ALL=C awk -v k="$1" 'BEGIN { printf "%.1f", k / 1048576 }'; }

# Refuses the run (exit 3) while a disk it writes to has less than UW_MIN_FREE_GB GB free (default 5; 0:
# no check). The arguments are the folders the run writes to.
need_disk() {
  local min="${UW_MIN_FREE_GB:-5}" need_kb dir avail
  [[ "$min" =~ ^[0-9]{1,6}(\.[0-9]{1,3})?$ ]] \
    || fail_setup "UW_MIN_FREE_GB must be a number of GB (default 5; 0 turns the check off), not '$min'"
  need_kb="$(LC_ALL=C awk -v g="$min" 'BEGIN { printf "%.0f\n", g * 1048576 }')"
  [ "$need_kb" -gt 0 ] || return 0
  for dir in "$@"; do
    [ -n "$dir" ] || continue
    avail="$(free_kb "$dir")"
    [ -n "$avail" ] || fail_setup "cannot tell how much disk is free at $dir (df -Pk failed)"
    if [ "$avail" -lt "$need_kb" ]; then
      fail_setup "only $(gb_of_kb "$avail") GB free on the disk of $dir; a run needs $min GB free (UW_MIN_FREE_GB), so it does not start: a full disk breaks every lane's work. Free some space (old APKs, Logs/, scratch files), then run again"
    fi
  done
}

# The machine's limits (THE MACHINE'S MEMORY), whole numbers without a leading zero: a setup problem (exit 3)
# otherwise. Checked before a run waits for anything.
check_limits() {
  [[ "$MIN_FREE_MB" =~ ^(0|[1-9][0-9]{0,6})$ ]] \
    || fail_setup "UW_MIN_FREE_MB must be the MB of memory the machine needs available for a run to start its Editor (default 5000; 0 turns the check off), not '$MIN_FREE_MB'"
  [[ "$EDITOR_MB" =~ ^(0|[1-9][0-9]{0,4})$ ]] \
    || fail_setup "UW_EDITOR_MB must be the MB of memory a run needs on top of UW_MIN_FREE_MB for each other run whose Editor is still starting, 0 to 99999 (default 3000; 0: none), not '$EDITOR_MB'"
  [[ "$EDITOR_START_S" =~ ^(0|[1-9][0-9]{0,3})$ ]] \
    || fail_setup "UW_EDITOR_START_S must be the seconds after taking its slot during which a run's Editor counts as starting, 0 to 9999 (default 120), not '$EDITOR_START_S'"
  [[ "$APK_MAX" =~ ^[1-9]$ ]] \
    || fail_setup "UW_APK_MAX must be how many APK builds may run at once on the machine, 1 to 9 (default 1), not '$APK_MAX'"
  [[ "$JOB_WORKERS" =~ ^(0|[1-9][0-9]?)$ ]] && [ "$JOB_WORKERS" -le 64 ] \
    || fail_setup "UW_JOB_WORKERS must be the job worker threads of each Editor, 0 to 64 (-job-worker-count; default 2; 0: Unity's own count), not '$JOB_WORKERS'"
  [[ "$GRADLE_HEAP_MB" =~ ^(0|[1-9][0-9]{2,4})$ ]] && { [ "$GRADLE_HEAP_MB" = 0 ] || { [ "$GRADLE_HEAP_MB" -ge 512 ] && [ "$GRADLE_HEAP_MB" -le 16384 ]; }; } \
    || fail_setup "UW_GRADLE_HEAP_MB must be the MB of heap an APK build's Gradle gets, 512 to 16384 (default 2048; 0: Unity's default, 4096), not '$GRADLE_HEAP_MB'"
  [[ "$CPU_NICE" =~ ^(0|-?[1-9]|-?1[0-9]|-20)$ ]] \
    || fail_setup "UW_CPU_NICE must be the nice value of an Editor's session, -20 to 19 (default -5; 0: none), not '$CPU_NICE'"
  [[ "$APK_CPU_NICE" =~ ^(0|-?[1-9]|-?1[0-9]|-20)$ ]] \
    || fail_setup "UW_APK_CPU_NICE must be the nice value of an APK build's sessions, -20 to 19 (default -16; 0: none), not '$APK_CPU_NICE'"
  [[ "$SHOT_END_S" =~ ^(0|[1-9][0-9]{0,2})$ ]] && [ "$SHOT_END_S" -le 600 ] \
    || fail_setup "UW_SHOT_END_S must be the seconds a shot's Editor has to end once its picture is taken, 0 to 600 (default 30), not '$SHOT_END_S'"
  JOB_ARGS=()
  [ "$JOB_WORKERS" = 0 ] || JOB_ARGS=(-job-worker-count "$JOB_WORKERS")
  [[ "$PRIORITY_AGE_S" =~ ^(0|[1-9][0-9]{0,5})$ ]] \
    || fail_setup "UW_PRIORITY_AGE_S must be the seconds after which a waiting run goes first, whatever its lane (default 600; 0: first come, first served), not '$PRIORITY_AGE_S'"
  local lane
  local -a lanes=()
  IFS=$' \t\n,' read -r -a lanes <<< "$PRIORITY_LANES"
  PRIORITY=()
  for lane in ${lanes[@]+"${lanes[@]}"}; do
    lane="${lane#ulane/}"
    [[ "$lane" =~ ^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$ ]] \
      || fail_setup "UW_PRIORITY_LANES must be lane names (combat, or its branch ulane/combat) separated by spaces, not '$PRIORITY_LANES'"
    PRIORITY+=("$lane")
  done
}
JOB_ARGS=()   # (the Editor's job worker threads: -job-worker-count UW_JOB_WORKERS, none for 0)
PRIORITY=()   # (UW_PRIORITY_LANES' lanes: THE QUEUE)

# The folder of the memory group uwrun (and its Editor) runs in: version 1's tree, or version 2's.
memory_group() {
  local tree kinds path
  while IFS=: read -r tree kinds path; do
    case ",$kinds," in
      *,memory,*) MEMGROUP="/sys/fs/cgroup/memory$path"; return ;;
      ,,) MEMGROUP="/sys/fs/cgroup$path" ;;
    esac
  done 2> /dev/null < /proc/self/cgroup
}
[ -n "$MEMGROUP" ] || memory_group

# The memory available on the machine (the kernel's MemAvailable: what can be used without swapping, caches
# included), or what is left of the memory group when that is less, in MB, into MEM_MB; empty when the kernel does
# not say.
read_mem() {
  local key value rest limit="" used="" all=0 own=0 left
  MEM_MB=""
  while read -r key value rest; do
    if [ "$key" = "MemAvailable:" ]; then
      [[ "$value" =~ ^(0|[1-9][0-9]{0,11})$ ]] && MEM_MB=$((value / 1024))
      break
    fi
  done 2> /dev/null < "$MEMINFO"
  [ -n "$MEM_MB" ] || return 0
  { read -r limit < "$MEMGROUP/memory.limit_in_bytes" && read -r used < "$MEMGROUP/memory.usage_in_bytes"; } 2> /dev/null \
    || { read -r limit < "$MEMGROUP/memory.max" && read -r used < "$MEMGROUP/memory.current"; } 2> /dev/null
  # (no limit: "max", or a number of 19 digits)
  [[ "$limit" =~ ^[1-9][0-9]{0,14}$ && "$used" =~ ^[0-9]{1,15}$ ]] || return 0
  while read -r key value rest; do     # (its file caches go when the memory is needed, as in MemAvailable)
    case "$key" in
      total_inactive_file | total_active_file) all=$((all + value)) ;;   # (version 1: with the groups inside it)
      inactive_file | active_file) own=$((own + value)) ;;
    esac
  done 2> /dev/null < "$MEMGROUP/memory.stat"
  [ "$all" -gt 0 ] || all="$own"
  left=$(((limit - used + all) / 1048576))
  [ "$left" -gt 0 ] || left=0
  [ "$left" -ge "$MEM_MB" ] || MEM_MB="$left"
  return 0
}
MEM_MB=""

# The runs of the other slots (OTHERS: a slot of $UW_SLOT_DIR besides slot $1 whose lock is held and whose owner file
# names its run), and how many of them took their slot less than UW_EDITOR_START_S seconds ago (YOUNG): their Editors
# are still taking their memory (2 to 4 GB in the first minutes, long after the start lock is gone), so MemAvailable
# does not show it yet. (A slot whose lock is held but has no owner file yet: a run that waits for the start lock,
# which this run holds; it starts nothing before it has checked the memory itself.) uwarm's open Editor counts as one.
OTHERS=0
YOUNG=0
others_running() {
  local f n pid="" tok="" at="" rest now t
  OTHERS=0
  YOUNG=0
  now=$(date +%s)
  for f in "$UW_SLOT_DIR"/[0-9]*.owner; do
    n="${f##*/}"
    n="${n%.owner}"
    [[ "$n" =~ ^[0-9]+$ ]] && [ "$n" != "$1" ] && [ -e "$UW_SLOT_DIR/$n.lock" ] || continue
    # (a free slot's owner file is a killed run's)
    flock -n "$UW_SLOT_DIR/$n.lock" true 6>&- 7>&- 8>&- 9>&- 2> /dev/null && continue
    read -r pid tok at rest 2> /dev/null < "$f" || continue
    OTHERS=$((OTHERS + 1))
    t="$(date -u -d "$at" +%s 2> /dev/null)" || t="$now"   # (a time that cannot be read: as if just now)
    [ $((now - t)) -lt "$EDITOR_START_S" ] && YOUNG=$((YOUNG + 1))
  done
  pid=""
  read -r pid tok at < <(sed -nE 's/^\{"pid": ([0-9]+), "start": "([0-9]+)",.*"since": "([^"]+)".*/\1 \2 \3/p' "$WARM_INFO" 2> /dev/null)
  if [ -n "$pid" ] && [ "$(start_time "$pid")" = "$tok" ]; then
    OTHERS=$((OTHERS + 1))
    t="$(date -u -d "$at" +%s 2> /dev/null)" || t="$now"
    [ $((now - t)) -lt "$EDITOR_START_S" ] && YOUNG=$((YOUNG + 1))
  fi
  return 0
}

# Enough memory for another Editor: UW_MIN_FREE_MB available, and UW_EDITOR_MB more for each run of the other slots
# whose Editor is still starting (NEED_MB in all). The first Editor (no other run holds a slot) starts with what
# memory there is, and when the kernel does not say, no run is held back.
NEED_MB=""
mem_short() {
  NEED_MB=$((MIN_FREE_MB + YOUNG * EDITOR_MB))
  [ "$MIN_FREE_MB" != 0 ] && [ -n "$MEM_MB" ] && [ "$MEM_MB" -lt "$NEED_MB" ]
}
mem_enough() { ! mem_short || [ "$OTHERS" = 0 ]; }

# THE C# COMPILER SERVERS. Each Editor starts a Roslyn compiler server (VBCSCompiler), and they all listen on one pipe
# (a Unix socket in the temporary folder, named after the user and Roslyn's folder: every Editor's compiles go there,
# through `csc /shared`). The newest server takes the pipe over; an older one is reached by nobody from then on: it
# ends the compiles it has begun and idles for about 10 minutes, with hundreds of MB, long after its Editor is gone
# (the shutdown an Editor asks for as it quits goes down the pipe too, to the newest server). This stops (SIGTERM) the
# servers of the runs of this machine's slots that have ended (and this run's own with "mine", once its Editor is
# gone) that no compile can reach any more: not the newest on their pipe, and no compile on them. Never a server of a
# run that still runs, nor of another slot folder. Sets REAPED (how many) and REAPED_MB.
REAPED=0
REAPED_MB=0
reap_compilers() {
  local program out
  REAPED=0
  REAPED_MB=0
  IFS= read -r -d '' program << 'PY'
import os
import signal
import sys

slots, mine = sys.argv[1].rstrip("/") + "/", sys.argv[2]


def read(path):
    try:
        with open(path, "rb") as f:
            return f.read()
    except OSError:
        return None


def start_of(pid):  # the process's start time (clock ticks after boot): with its pid it names the process
    stat = read("/proc/%s/stat" % pid)
    if not stat:
        return None
    fields = stat[stat.rfind(b")") + 2:].split()
    return fields[19].decode() if len(fields) > 19 else None


sockets = {}  # inode: (state, flags, path) of every Unix socket
for line in (read("/proc/net/unix") or b"").decode("utf-8", "replace").splitlines()[1:]:
    parts = line.split()
    if len(parts) >= 7:
        sockets[parts[6]] = (parts[5], parts[3], parts[7] if len(parts) > 7 else "")
servers = []
for pid in os.listdir("/proc"):
    if not pid.isdigit() or b"VBCSCompiler" not in (read("/proc/%s/cmdline" % pid) or b""):
        continue
    start = start_of(pid)
    env = {}
    for item in (read("/proc/%s/environ" % pid) or b"").split(b"\0"):
        key, _, value = item.partition(b"=")
        env[key] = value.decode("utf-8", "replace")
    pipes, busy = set(), False
    try:
        fds = os.listdir("/proc/%s/fd" % pid)
    except OSError:
        continue
    for fd in fds:
        try:
            target = os.readlink("/proc/%s/fd/%s" % (pid, fd))
        except OSError:
            continue
        state, flags, path = sockets.get(target[8:-1], ("", "0", "")) if target.startswith("socket:[") else ("", "0", "")
        if not path or os.path.basename(path).startswith("dotnet-diagnostic-"):
            continue
        if state == "01" and int(flags, 16) & 0x10000:
            pipes.add(path)  # (it listens there)
        elif state == "03":
            busy = True  # (a compile's connection)
    if start is not None:
        servers.append((pid, int(start), env.get(b"UW_RUN_SLOT_DIR", ""), env.get(b"UW_RUN_TOKEN", ""), pipes, busy))
newest = {}
for pid, start, slot, token, pipes, busy in servers:
    for path in pipes:
        if path not in newest or start > newest[path][0]:
            newest[path] = (start, pid)
stopped = kb = 0
for pid, start, slot, token, pipes, busy in servers:
    if not slot.startswith(slots) or not token or busy or any(newest[p][1] == pid for p in pipes):
        continue
    if token != mine:
        run, _, run_start = token.partition(".")
        if not run.isdigit() or start_of(run) == run_start:
            continue  # (its run still runs)
    rss = 0
    for line in (read("/proc/%s/status" % pid) or b"").decode("ascii", "replace").splitlines():
        if line.startswith("VmRSS:"):
            rss = int(line.split()[1])
    if start_of(pid) != str(start):
        continue
    try:
        os.kill(int(pid), signal.SIGTERM)
    except OSError:
        continue
    stopped += 1
    kb += rss
print(stopped, kb // 1024)
PY
  out="$(python3 -I -c "$program" "$UW_SLOT_DIR" "${1:+$TOKEN}" 2> /dev/null 6>&- 7>&- 8>&- 9>&-)" || return 1
  [[ "$out" =~ ^([0-9]+)\ ([0-9]+)$ ]] || return 1
  REAPED="${BASH_REMATCH[1]}"
  REAPED_MB="${BASH_REMATCH[2]}"
  [ "$REAPED" -gt 0 ]
}
# The least memory available seen while the run runs (MEM_LOW), sampled every 2 s by run_timed.
MEM_LOW=""
note_mem() {
  read_mem
  if [ -n "$MEM_MB" ] && { [ -z "$MEM_LOW" ] || [ "$MEM_MB" -lt "$MEM_LOW" ]; }; then
    MEM_LOW="$MEM_MB"
  fi
  return 0
}

# A line in the machine's run log (UW_RUN_LOG): "<UTC time> <start|end> key=value ...", one as a run starts (it has
# its slot) and one as it ends, with the memory available (MB) then and, at the end, the least seen while it ran:
# the machine's peaks, measured run by run. A log over 1 MB is kept as <log>.1 and a new one begun (under a lock on
# the log, looked at again once held: two runs never both rotate it). Never fails.
run_log() {
  local size
  {
    flock -w 2 5 6>&- 7>&- 8>&- 9>&-
    size="$(stat -c %s -- "$RUN_LOG" 2> /dev/null)" || size=0
    [ "$size" -le 1048576 ] || mv -f -- "$RUN_LOG" "$RUN_LOG.1"
    printf '%s %s pid=%s cmd=%s%s slot=%s %s\n' "$(date -u +%FT%TZ)" "$1" "$$" "$CMD" "${KIND:+ kind=$KIND}" \
      "${SLOT:--}" "${*:2}" >> "$RUN_LOG"
  } 5>> "$RUN_LOG" 2> /dev/null
  return 0
}

# At most UW_APK_MAX APK builds at once on the machine (IL2CPP and Gradle: the heaviest runs, in memory and CPU): an
# APK build takes its turn, one of the locks apk.<n>.lock (fd 6), before its slot (so one that waits holds no slot),
# in the queue's order (THE QUEUE: its place in queue.apk; only the build first in line takes a free turn). The run's
# command keeps it, as the slot's lock: the next APK build starts only once nothing of this one runs.
APK_TURN=0   # (1 while this run holds an APK build's turn)
apk_turn() {
  local started said="" why i
  started=$(date +%s)
  mkdir -p "$UW_SLOT_DIR" || fail_setup "cannot make $UW_SLOT_DIR"
  queue_join "$QUEUE_APK_DIR"
  while :; do
    queue_renew
    queue_ahead
    why="queue $AHEAD"
    if [ "$AHEAD" = 0 ]; then
      for i in $(seq 1 "$APK_MAX"); do
        exec 6> "$UW_SLOT_DIR/apk.$i.lock" || fail_setup "cannot write $UW_SLOT_DIR/apk.$i.lock"
        if flock -n 6; then
          queue_leave
          APK_TURN=1
          return 0
        fi
        exec 6>&-
      done
      # (a build that a dead uwrun left running holds its turn as it holds its slot: stopped as acquire_slot does)
      for i in $(seq 1 "$SLOTS"); do
        if ! flock -n "$UW_SLOT_DIR/$i.lock" true 6>&- 7>&- 2> /dev/null && clear_orphan "$i"; then
          continue 2
        fi
      done
      why=turn
    fi
    if [ "$why" != "$said" ]; then
      case "$why" in
        turn) say "waiting for an APK build to end (at most $APK_MAX at once on the machine: UW_APK_MAX) ..." ;;
        *) say "waiting for an APK build's turn: $AHEAD waiting APK build(s) go first ($(queue_rules)) ..." ;;
      esac
      said="$why"
    fi
    [ $(($(date +%s) - started)) -lt "$WAIT_S" ] || { say "no turn for the APK build within ${WAIT_S}s"; exit 5; }
    sleep 2 6>&- 7>&- 8>&- 9>&-
  done
}

# Unity Editor processes on this machine (any project, any user); asset import workers are not Editors.
count_editors() {
  local n=0 pid args
  for pid in $(pgrep -x Unity 2> /dev/null); do
    args="$(tr '\0' ' ' < "/proc/$pid/cmdline" 2> /dev/null)" || continue
    case "$args" in *AssetImportWorker*) continue ;; esac
    n=$((n + 1))
  done
  printf '%s\n' "$n"
}

# Does this run's Unity Editor run yet (it counts for the licence from then on)?
run_editor_running() {
  local e
  for e in $(env_pids "UW_RUN_TOKEN=$TOKEN"); do
    [ "$(cat "/proc/${e%%:*}/comm" 2> /dev/null)" = Unity ] && return 0
  done
  return 1
}

SLOT=""
SLOT_DIR=""
PROJECT=""
RUN_DISKS=()   # (the folders a run writes to besides the slots and the worktree: need_disk)
RUN_PID=""
START_HELD=0
SHOT_PRODUCT=""  # (a shot's product name: its game files' folders end in it; clean_shot)
SHOT_CONFIG=""   # (Unity's per-user config folder: the game's files of a shot and SHOT_SIZES are in it)
SHOT_SIZES=""    # (Unity's per-user file of the game view's sizes, which a shot's Editor writes)
SHOT_TURN=0      # (1 while this run holds the shot lock: shot_turn)
RELEASE_RUN=0    # (1 once a release build's keys may be in the slot: THE RELEASE FENCE)
COMMIT=""        # (the commit an APK is built from: THE COMMIT)
KIND=""          # (an APK build's kind: game, goldens, fast, nopacing, release, livetest or testworld; in the run log)
START_EDITORS="" # (the Unity Editors running, the other slots' runs (those still starting), the memory available
START_OTHERS=""  # and the seconds waited (for its turn too) as the run took its slot; the memory available as its
START_YOUNG=""   # command ended: the run log)
START_MEM=""
WAITED=""
END_MEM=""
RUN_STARTED=""
RUN_WHAT=""      # (a test run's platform and filter, one word: the run log)
cleanup() {
  local rc=$?
  queue_leave
  watch_end
  if [ -n "$RUN_PID" ] && kill -0 "$RUN_PID" 2> /dev/null; then
    kill -TERM -- "-$RUN_PID" 2> /dev/null || kill -TERM "$RUN_PID" 2> /dev/null || true
    sleep 3 6>&- 7>&- 8>&- 9>&-
    kill -KILL -- "-$RUN_PID" 2> /dev/null || true
  fi
  # (before the slot's lock goes: no other run starts here while something of this one still runs)
  if [ -n "$SLOT" ]; then
    sweep "UW_RUN_TOKEN=$TOKEN"
    # (its Editor is gone: the compiler servers nobody can reach any more, this run's among them)
    reap_compilers mine
    [ -n "$SHOT_PRODUCT" ] && clean_shot
    # (a release build's keys and what was made from them, before the slot is free again)
    [ "$RELEASE_RUN" = 1 ] && [ -e "$SLOT_DIR/$RELEASE_MARK" ] && release_wipe
    grep -qsF " $TOKEN " "$UW_SLOT_DIR/$SLOT.owner" && rm -f "$UW_SLOT_DIR/$SLOT.owner"
    if [ -n "$RUN_STARTED" ]; then
      [ -n "$END_MEM" ] || { note_mem; END_MEM="$MEM_MB"; }
      run_log end "exit=$rc run_s=$(($(date +%s) - RUN_STARTED)) mem_mb=${END_MEM:-?} mem_least_mb=${MEM_LOW:-?} compilers_stopped=$REAPED compilers_mb=$REAPED_MB files=$SYNCED${RUN_WHAT:+ what=$RUN_WHAT}"
    fi
  fi
  # (once nothing of the run is left: the Editor wrote it)
  [ "$SHOT_TURN" = 1 ] && put_back_sizes
  return $rc
}
trap cleanup EXIT
trap 'say "interrupted"; exit 130' INT TERM HUP

# The owner file of a slot: "<uwrun pid> <run token> <UTC time> <command> <project>" (an older uwrun
# wrote no token).
write_owner() {
  printf '%s %s %s %s %s\n' "$$" "$TOKEN" "$(date -u +%FT%TZ)" "$CMD" "$PROJECT" > "$UW_SLOT_DIR/$1.owner.$$" \
    && mv -f "$UW_SLOT_DIR/$1.owner.$$" "$UW_SLOT_DIR/$1.owner"
}

# Prints why slot $1's owner is gone ("" while it lives): a busy slot whose uwrun is gone was killed with
# SIGKILL (its trap never ran) and is held by what it left running.
dead_owner() {
  local pid tok rest
  read -r pid tok rest 2> /dev/null < "$UW_SLOT_DIR/$1.owner" || return 0
  [[ "$pid" =~ ^[0-9]+$ ]] || return 0
  if [[ "$tok" =~ ^[0-9]+\.[0-9]+$ ]]; then
    [ "$(start_time "$pid" 2> /dev/null)" = "${tok#*.}" ] || printf 'uwrun %s is gone\n' "$pid"
  else
    kill -0 "$pid" 2> /dev/null || printf 'uwrun %s is gone\n' "$pid"
  fi
}

# Stops what a dead uwrun left running in slot $1 (that frees its lock). True when its owner was dead
# (once per dead owner: after that the slot is simply busy).
CLEARED=" "
clear_orphan() {
  local i="$1" why pid tok rest
  why="$(dead_owner "$i")"
  [ -n "$why" ] || return 1
  read -r pid tok rest 2> /dev/null < "$UW_SLOT_DIR/$i.owner" || return 1
  case "$CLEARED" in *" $i:$pid:$tok "*) return 1 ;; esac
  CLEARED+="$i:$pid:$tok "
  say "slot $i: $why; stopping what its run left running"
  if [[ "$tok" =~ ^[0-9]+\.[0-9]+$ ]]; then
    sweep "UW_RUN_TOKEN=$tok"
  else
    # (an older uwrun's run: its processes carry only the slot; the slot is still held, so all are its)
    sweep "UW_RUN_SLOT_DIR=$UW_SLOT_DIR/$i" once
  fi
  return 0
}

# THE QUEUE. This run's place (QUEUED=1 while it has one) is <queue>/<run token> (QDIR: QUEUE_DIR for a slot,
# QUEUE_APK_DIR for an APK build's turn, QUEUE_SHOT_DIR for a shot's): "<since> <priority 0|1> <first-at> <lane or ->
# <command> <project>", since and first-at in seconds (date +%s): from first-at on (since + UW_PRIORITY_AGE_S, fixed
# as the run joins; since itself for a run that holds a turn) it goes before every run that has waited less. Since is
# when the run began to wait (for its turn, then its slot). Written whole (a new file, then mv).
QUEUED=0
QDIR="$QUEUE_DIR"
QUEUE_SINCE=""
QUEUE_PRIO=0
QUEUE_FIRST_AT=""
QUEUE_LANE=""
QUEUE_LANE_READ=0
queue_write() {
  mkdir -p "$QDIR" 2> /dev/null
  printf '%s %s %s %s %s %s\n' "$QUEUE_SINCE" "$QUEUE_PRIO" "$QUEUE_FIRST_AT" "${QUEUE_LANE:--}" "$CMD" "$PROJECT" \
    > "$QDIR/$TOKEN.new" 2> /dev/null && mv -f "$QDIR/$TOKEN.new" "$QDIR/$TOKEN" 2> /dev/null
  return 0
}
queue_join() {  # <queue folder> [first: this run holds a turn]
  local branch lane
  if [ "$QUEUE_LANE_READ" = 0 ]; then
    branch="$(git -C "$PROJECT" symbolic-ref --short -q HEAD 2> /dev/null)" || branch=""
    QUEUE_LANE=""
    case "$branch" in ulane/?*) QUEUE_LANE="${branch#ulane/}" ;; esac
    QUEUE_PRIO=0
    for lane in ${PRIORITY[@]+"${PRIORITY[@]}"}; do
      [ "$lane" = "$QUEUE_LANE" ] && QUEUE_PRIO=1
    done
    QUEUE_LANE_READ=1
  fi
  queue_leave
  QDIR="$1"
  [ -n "$QUEUE_SINCE" ] || QUEUE_SINCE=$(date +%s)
  QUEUE_FIRST_AT=$((QUEUE_SINCE + PRIORITY_AGE_S))
  [ "${2:-}" = first ] && QUEUE_FIRST_AT="$QUEUE_SINCE"
  QUEUED=1
  queue_write
}
# (while it waits: a place not renewed for a minute does not count)
queue_renew() {
  [ "$QUEUED" = 1 ] || return 0
  touch -c -- "$QDIR/$TOKEN" 2> /dev/null
  [ -f "$QDIR/$TOKEN" ] || queue_write
  return 0
}
queue_leave() {
  [ "${QUEUED:-0}" = 1 ] || return 0   # (the exit trap may come before QUEUED is set)
  rm -f -- "${QDIR:?}/${TOKEN:?}" "${QDIR:?}/${TOKEN:?}.new"
  QUEUED=0
}
# The queue's rules and this run's lane, for what uwrun says while it waits.
queue_rules() {
  printf 'the queue: first the lanes %s, UW_PRIORITY_LANES; before them a run that has waited %ss; this run'"'"'s lane: %s%s' \
    "${PRIORITY[*]:-(none)}" "$PRIORITY_AGE_S" "${QUEUE_LANE:-none}" "$([ "$QUEUE_PRIO" = 1 ] && echo ', a priority lane')"
}
# The places in the line of the queue QDIR, first first, every one that counts but this run's: "<class> <since> <pid>
# <priority> <first-at> <lane> <command> <project>" (class 0: has waited UW_PRIORITY_AGE_S or holds a turn, 1: a
# priority lane's, 2: any other). A dead uwrun's place (its token names no living process) is deleted, and a half
# written one (<token>.new) of a uwrun killed as it wrote it.
queue_line() {
  local now f name pid since prio first lane cmd project class mtime
  now=$(date +%s)
  for f in "$QDIR"/*; do
    name="${f##*/}"
    if [[ "$name" =~ ^([0-9]+)\.([0-9]+)\.new$ ]]; then
      [ "$(start_time "${BASH_REMATCH[1]}" 2> /dev/null)" = "${BASH_REMATCH[2]}" ] || rm -f -- "${QDIR:?}/$name"
      continue
    fi
    [[ "$name" =~ ^([0-9]+)\.([0-9]+)$ ]] || continue
    [ "$name" != "$TOKEN" ] || continue
    pid="${BASH_REMATCH[1]}"
    if [ "$(start_time "$pid" 2> /dev/null)" != "${BASH_REMATCH[2]}" ]; then
      rm -f -- "${QDIR:?}/$name"
      continue
    fi
    mtime="$(stat -c %Y -- "$f" 2> /dev/null)" || continue
    [ $((now - mtime)) -le 60 ] || continue
    read -r since prio first lane cmd project 2> /dev/null < "$f" || continue
    [[ "$since" =~ ^[0-9]+$ && "$prio" =~ ^[01]$ && "$first" =~ ^[0-9]+$ ]] || continue
    if [ "$now" -ge "$first" ]; then class=0; elif [ "$prio" = 1 ]; then class=1; else class=2; fi
    printf '%s %s %s %s %s %s %s %s\n' "$class" "$since" "$pid" "$prio" "$first" "$lane" "$cmd" "$project"
  done | sort -n -k1,1 -k2,2 -k3,3
}
# AHEAD: how many waiting runs go before this one: a lower class, or the same class and an earlier place
# (since, then the smaller pid).
AHEAD=0
queue_ahead() {
  local now mine class since pid rest
  now=$(date +%s)
  if [ "$now" -ge "$QUEUE_FIRST_AT" ]; then mine=0; elif [ "$QUEUE_PRIO" = 1 ]; then mine=1; else mine=2; fi
  AHEAD=0
  while read -r class since pid rest; do
    if [ "$class" -lt "$mine" ] || { [ "$class" = "$mine" ] && { [ "$since" -lt "$QUEUE_SINCE" ] \
      || { [ "$since" = "$QUEUE_SINCE" ] && [ "$pid" -lt "$$" ]; }; }; }; then
      AHEAD=$((AHEAD + 1))
    fi
  done < <(queue_line)
}

# The slots in the order this run tries them: the one that holds most of its work already goes first (an APK build: the
# slot of the last APK build, whose C++ is compiled; any other run: the slot its worktree had last), and other runs leave
# the last APK build's slot for last. Before all a slot that still holds a killed release build's keys: the next run wipes
# them (THE RELEASE FENCE), so they never lie there for as long as another slot is free.
slot_order() {
  local i apk last keys="" first="" rest="" end=""
  apk="$(cat "$UW_SLOT_DIR/apk.last" 2> /dev/null)"
  for i in $(seq 1 "$SLOTS"); do
    last="$(cat "$UW_SLOT_DIR/$i.last" 2> /dev/null)"
    if [ -e "$UW_SLOT_DIR/$i/$RELEASE_MARK" ]; then
      keys+=" $i"
    elif { [ "$CMD" = apk ] && [ "$i" = "$apk" ]; } || { [ "$CMD" != apk ] && [ "$last" = "$PROJECT" ]; }; then
      first+=" $i"
    elif [ "$CMD" != apk ] && [ "$i" = "$apk" ]; then
      end+=" $i"
    else
      rest+=" $i"
    fi
  done
  printf '%s\n' "$keys$first$rest$end"
}

# uwarm's open Editor ends when nobody used it for 5 minutes (THE MACHINE'S MEMORY). True when it did.
rest_warm() {
  [ -x "${UW_BIN:-}/uwarm" ] || return 1
  "$UW_BIN/uwarm" stop idle 300 6>&- 7>&- 8>&- 9>&- 2> /dev/null | grep -q "stopping the Editor" || return 1
  say "stopped uwarm's open Editor, which nobody used for 5 minutes: this run needs its memory"
}

# Takes a free slot (SLOT, SLOT_DIR; its lock on fd 8) once the licence allows another Editor and the machine
# has the memory for it (THE MACHINE'S MEMORY: mem_enough), in its turn (THE QUEUE: only the run first in line takes
# one; a run that holds an APK build's or a shot's turn goes first); holds the start lock (fd 9) until the Editor
# runs, so two runs never both take the last licence place; a run whose slot was taken less than
# UW_EDITOR_START_S ago has memory set aside for its Editor (UW_EDITOR_MB), so they never count the same free
# memory either. While the memory is short it stops the compiler servers nobody can reach (reap_compilers).
acquire_slot() {
  mkdir -p "$UW_SLOT_DIR"
  local started said="" why i editors first=""
  started=$(date +%s)
  { [ "$APK_TURN" = 1 ] || [ "$SHOT_TURN" = 1 ]; } && first=first
  queue_join "$QUEUE_DIR" $first
  while :; do
    why=slot
    queue_renew
    queue_ahead
    [ "$AHEAD" = 0 ] || why="queue $AHEAD"
    for i in $(slot_order); do
      [ "$AHEAD" = 0 ] || break   # (another run's turn first)
      exec 8> "$UW_SLOT_DIR/$i.lock"
      if ! flock -n 8 && ! { clear_orphan "$i" && flock -w 15 8 6>&- 7>&-; }; then
        exec 8>&-
        continue
      fi
      exec 9> "$UW_SLOT_DIR/start.lock"
      until flock -w 5 9 6>&- 7>&- 8>&-; do   # (in steps, so a signal to uwrun is handled while it waits)
        [ $(($(date +%s) - started)) -lt "$WAIT_S" ] || { say "no free slot within ${WAIT_S}s"; exit 5; }
        queue_renew
      done
      editors="$(count_editors)"
      others_running "$i"
      read_mem
      if [ "$editors" -lt "$EDITORS_MAX" ] && mem_short && reap_compilers; then
        say "stopped $REAPED C# compiler server(s) that ended runs left and nobody could reach any more: about $REAPED_MB MB back"
        sleep 1 6>&- 7>&- 8>&- 9>&-   # (their memory goes back to the kernel)
        read_mem
      fi
      if [ "$editors" -lt "$EDITORS_MAX" ] && mem_short && rest_warm; then
        others_running "$i"   # (its Editor is gone)
        read_mem
      fi
      if [ "$editors" -lt "$EDITORS_MAX" ] && mem_enough; then
        SLOT="$i"
        SLOT_DIR="$UW_SLOT_DIR/$i"
        START_HELD=1
        write_owner "$i"
        queue_leave
        START_EDITORS="$editors"
        START_OTHERS="$OTHERS"
        START_YOUNG="$YOUNG"
        START_MEM="$MEM_MB"
        WAITED=$(($(date +%s) - QUEUE_SINCE))   # (its turn's wait too)
        return 0
      fi
      [ "$editors" -lt "$EDITORS_MAX" ] && why=memory
      exec 9>&-
      exec 8>&-
      break
    done
    if [ "$why" != "$said" ]; then
      case "$why" in
        memory)
          say "waiting for memory: ${MEM_MB:-?} MB available on the machine; a run starts its Editor with ${MIN_FREE_MB} MB available (UW_MIN_FREE_MB)$([ "$YOUNG" -gt 0 ] && echo ", and $EDITOR_MB MB more for each other run whose Editor is still starting (UW_EDITOR_MB; it took its slot less than ${EDITOR_START_S}s ago): $YOUNG, so $NEED_MB MB") ..." ;;
        queue*)
          say "waiting for a Unity slot: $AHEAD waiting run(s) go first ($(queue_rules)) ..." ;;
        *)
          say "waiting for a Unity slot (all $SLOTS busy, or $EDITORS_MAX Editors running: Unity Personal's limit) ..." ;;
      esac
      said="$why"
    fi
    if [ $(($(date +%s) - started)) -ge "$WAIT_S" ]; then
      case "$why" in
        memory) say "no free slot within ${WAIT_S}s (too little memory: ${MEM_MB:-?} MB available, UW_MIN_FREE_MB $MIN_FREE_MB$([ "$YOUNG" -gt 0 ] && echo ", $NEED_MB MB with UW_EDITOR_MB"))" ;;
        queue*) say "no free slot within ${WAIT_S}s ($AHEAD waiting run(s) still go first)" ;;
        *) say "no free slot within ${WAIT_S}s" ;;
      esac
      exit 5
    fi
    sleep 5 6>&- 7>&- 8>&- 9>&-   # (uwrun's own helpers never hold a lock after uwrun is gone)
  done
}

release_start_lock() {
  if [ "$START_HELD" = 1 ]; then
    exec 9>&-
    START_HELD=0
  fi
}

# The worktree's files into the slot, by content (rsync -a without the dates): THE COPY, above. SYNCED counts them.
SYNCED=0
mirror() {  # <part of the project>
  local sent
  sent="$(rsync -rlpgoD --checksum --itemize-changes --delete --exclude=/PackageManager.policy "$PROJECT/$1/" "$SLOT_DIR/$1/")" \
    || fail_setup "could not copy $1 into slot $SLOT"
  SYNCED=$((SYNCED + $(grep -c '^[<>c]f' <<< "$sent")))
}

sync_in() {
  mkdir -p "$SLOT_DIR/Assets" "$SLOT_DIR/Packages" "$SLOT_DIR/ProjectSettings" "$SLOT_DIR/Logs"
  local part
  # (before the copy: a run stopped in it leaves a mix of two worktrees, and this one is most of it)
  printf '%s\n' "$PROJECT" > "$UW_SLOT_DIR/$SLOT.last" 2> /dev/null
  [ "$CMD" != apk ] || printf '%s\n' "$SLOT" > "$UW_SLOT_DIR/apk.last" 2> /dev/null
  for part in Assets Packages ProjectSettings; do
    mirror "$part"
  done
  # The golden files (LoneWolfArena/Unity/Goldens, outside Assets): tests find them from the project folder.
  if [ -d "$PROJECT/Goldens" ]; then
    mkdir -p "$SLOT_DIR/Goldens"
    mirror Goldens
  else
    rm -rf "$SLOT_DIR/Goldens"
  fi
  rm -f "$SLOT_DIR/Temp/UnityLockfile"
}

# New .meta files (Unity made one for a new file of the worktree) and a changed packages-lock.json go back.
copy_back() {
  local meta rel asset n=0
  while IFS= read -r -d '' meta; do
    rel="${meta#"$SLOT_DIR"/}"
    [ -e "$PROJECT/$rel" ] && continue
    asset="${rel%.meta}"
    [ -e "$PROJECT/$asset" ] || continue
    cp -p "$meta" "$PROJECT/$rel" && n=$((n + 1)) && say "new $rel (commit it with its file)"
  done < <(find "$SLOT_DIR/Assets" -name '*.meta' -print0 2> /dev/null)
  local lock="Packages/packages-lock.json"
  if [ -f "$SLOT_DIR/$lock" ] && ! cmp -s "$SLOT_DIR/$lock" "$PROJECT/$lock"; then
    cp -p "$SLOT_DIR/$lock" "$PROJECT/$lock" && say "updated $lock (commit it)"
  fi
  return 0
}

# A file of the run (log, results) into the worktree's Logs/ (git-ignored), with the slot's paths turned
# into the worktree's and without the Unity CLI's access token (the Editor logs its command line, and the CLI
# gives it -accessToken <token>: that stays in the slot); a test-world build's without its world's address, should
# Unity ever write it (THE TEST-WORLD BUILD: the values come on a pipe). Prints the copy's path (the slot's when the
# worktree cannot take it).
keep() {
  local from="$1" to="$PROJECT/Logs/${1##*/}"
  rm -f "$to"   # (never the last run's copy)
  if [ -f "$from" ] && mkdir -p "$PROJECT/Logs" 2> /dev/null \
    && { [ "$KIND" != testworld ] || printf '%s\n' "${REDACT[@]}"; } | python3 -I -c 'import re
import sys
data = open(sys.argv[1], "rb").read().replace(sys.argv[3].encode() + b"/", sys.argv[4].encode() + b"/")
for value in sys.stdin.buffer.read().split():
    data = data.replace(value, b"<test world>")
lines = data.split(b"\n")
for i in range(len(lines) - 1):
    if lines[i].strip() == b"-accessToken":
        lines[i + 1] = b"<access token: not kept>"
data = re.sub(rb"(-accessToken[ =]+)[^\s\"]+", rb"\1<access token: not kept>", b"\n".join(lines))
open(sys.argv[2], "wb").write(data)' "$from" "$to" "$SLOT_DIR" "$PROJECT" 2> /dev/null; then
    printf '%s\n' "$to"
  else
    printf '%s\n' "$from"
  fi
}

# Watches an APK build's processes from its start to its end, every 2 s (THE PROCESSOR, above): gives each session of the
# run UW_APK_CPU_NICE, once, and writes the seconds of its time limit that are used up to $WATCHED. Of the time between two
# looks its threads ran for so long and stood in the queue for so long; together, but at most all the processors for all
# that time, is what they could have run; the part of it that they did not run does not count. It ends when uwrun does,
# whatever ends that, and holds no lock. (It is told who uwrun is: one that asked for its parent when it was up, and uwrun
# was gone by then, took the next one for it, never ended, and its time stopped every later APK build in that slot.)
WATCH_PID=""
watch_build() {
  local self=$BASHPID
  WATCHED="$SLOT_DIR/Logs/uwrun-apk.used"
  rm -f "$WATCHED"
  python3 -I -c 'import os
import sys
import time

token, nice, out = b"\0UW_RUN_TOKEN=" + sys.argv[1].encode() + b"\0", int(sys.argv[2]), sys.argv[3]
uwrun, own, processors = int(sys.argv[4]), os.getsid(0), len(os.sched_getaffinity(0))


def read(path):
    try:
        with open(path, "rb") as f:
            return f.read()
    except OSError:
        return b""


ours, shared, times, used, last = {}, set(), {}, 0.0, time.monotonic()
while os.getppid() == uwrun:
    # the sessions with a process that carries the token (never uwrun itself: the run starts in its session)
    procs, sessions = {}, {}
    for pid in filter(str.isdigit, os.listdir("/proc")):
        stat = read("/proc/" + pid + "/stat").rpartition(b")")[2].split()
        if len(stat) < 20:
            continue
        procs[pid], start = int(stat[3]), stat[19]
        if ours.get(pid, (None,))[0] != start:
            environ = read("/proc/" + pid + "/environ")
            if environ:
                ours[pid] = (start, token in b"\0" + environ)
        if pid in ours and ours[pid] == (start, True) and procs[pid] != own:
            sessions[procs[pid]] = pid
    for session in set(sessions) - shared:
        shared.add(session)
        if nice:
            try:
                with open("/proc/" + sessions[session] + "/autogroup", "w") as f:
                    f.write(str(nice))
            except OSError:
                pass
    # nanoseconds run and nanoseconds in the queue, of every thread since the last look
    ran, stood, seen = 0, 0, {}
    for pid, session in procs.items():
        if session not in sessions:
            continue
        try:
            threads = os.listdir("/proc/" + pid + "/task")
        except OSError:
            continue
        for thread in threads:
            now = [int(n) for n in read("/proc/" + pid + "/task/" + thread + "/schedstat").split()[:2]]
            if len(now) < 2:
                continue
            was = times.get(thread, (0, 0))
            if now[0] < was[0] or now[1] < was[1]:
                was = (0, 0)   # (a new thread under an old number)
            ran, stood, seen[thread] = ran + now[0] - was[0], stood + now[1] - was[1], now
    times = seen
    passed, last = time.monotonic() - last, time.monotonic()
    could = min((ran + stood) / 1e9, processors * passed)
    lost = min(passed, could) * max(0.0, 1.0 - ran / 1e9 / could) if could > 0 else 0.0
    used += passed - lost
    with open(out + ".new", "w") as f:
        f.write("%d\n" % used)
    os.replace(out + ".new", out)
    time.sleep(2)
' "$TOKEN" "$APK_CPU_NICE" "$WATCHED" "$self" < /dev/null > /dev/null 2>&1 6>&- 7>&- 8>&- 9>&- &
  WATCH_PID=$!
}

watch_end() {
  [ -n "$WATCH_PID" ] || return 0
  kill -KILL "$WATCH_PID" 2> /dev/null   # (a build that ends at once: a SIGTERM is lost while the helper is still a copy of this shell)
  wait "$WATCH_PID" 2> /dev/null
  WATCH_PID=""
}

# This run's Editor gets its share of the processor (THE PROCESSOR, above). True once it is set.
share_cpu() {
  local e pid
  [ "$CPU_NICE" != 0 ] || return 0
  for e in $(env_pids "UW_RUN_TOKEN=$TOKEN"); do
    pid="${e%%:*}"
    # (its own session's head: before that it is still in the session of the wrapper that started it)
    if [ "$(cat "/proc/$pid/comm" 2> /dev/null)" = Unity ] && [ "$(ps -o sid= -p "$pid" 2> /dev/null | tr -d ' ')" = "$pid" ]; then
      { echo "$CPU_NICE" > "/proc/$pid/autogroup"; } 2> /dev/null
      return 0
    fi
  done
  return 1
}

# Runs a command in its own session under a time limit (an APK build's is not the clock's: THE PROCESSOR). Sets RC
# (124 = timed out). The command keeps the slot's lock (fd 8: no second Editor on this slot while it lives; an APK
# build's turn, fd 6, and a shot's, fd 7, alike) but not the start lock (fd 9), which goes as soon as its Editor runs.
# Its own limit (timeout, 60 s more by the clock) holds even when uwrun is gone, and setpriv's parent-death signal stops
# it as soon as uwrun dies, even by SIGKILL. The memory available is sampled every 2 s (MEM_LOW) and printed as the
# command ends.
# With SHOT_DONE set, a line of the Editor's log ($LOG) that says that all of its work is done, an Editor that does not
# end within UW_SHOT_END_S seconds after it is ended here, and the run is as good as one that ended by itself (RC=0).
SHOT_DONE=""
run_timed() {
  local limit="$1" out="$2" most="$1"
  shift 2
  [ "$CMD" != apk ] || most=$((limit * 4))   # (seconds by the clock)
  local -a guard=(timeout -k 30 "$((most + 60))")
  if command -v setpriv > /dev/null; then
    guard=(setpriv --pdeathsig TERM "${guard[@]}")
  fi
  UW_RUN_SLOT_DIR="$SLOT_DIR" UW_RUN_TOKEN="$TOKEN" setsid "${guard[@]}" "$@" > "$out" 2>&1 < /dev/null 9>&- &
  RUN_PID=$!
  local from=$SECONDS t used times shown=0 shared=0 done_at=""   # (t, used, times: run_time)
  if [ "$CMD" = apk ]; then
    watch_build
    shared=1
  fi
  while kill -0 "$RUN_PID" 2> /dev/null; do
    run_time
    [ "$shared" = 1 ] || ! share_cpu || shared=1
    if [ "$START_HELD" = 1 ] && { [ "$t" -ge 30 ] || run_editor_running; }; then
      release_start_lock   # (the Editor counts now: the next run sees it)
    fi
    note_mem
    if [ -n "$SHOT_DONE" ] && [ -z "$done_at" ] && grep -qasF -- "$SHOT_DONE" "$LOG"; then
      done_at=$t
    fi
    if [ -n "$done_at" ] && { [ $((t - done_at)) -ge "$SHOT_END_S" ] || [ "$t" -ge "$limit" ]; }; then
      say "the picture is taken, and Unity has not ended $((t - done_at))s later: ending it"
      sweep "UW_RUN_TOKEN=$TOKEN"   # (the Editor first, which is in a session of its own)
      stop_run
      RC=0
      mem_at_end
      return
    fi
    if [ "$used" -ge "$limit" ] || [ "$t" -ge "$most" ]; then
      say "timed out after $times: stopping the Editor"
      stop_run
      RC=124
      mem_at_end
      return
    fi
    if [ $((t - shown)) -ge 120 ]; then
      say "... $times"
      shown=$t
    fi
    sleep 2 6>&- 7>&- 8>&- 9>&-   # (uwrun's own helpers never hold a lock after uwrun is gone)
  done
  wait "$RUN_PID"
  RC=$?
  RUN_PID=""
  if [ "$CMD" = apk ]; then
    run_time
    watch_end
    say "time: $times"
  fi
  release_start_lock
  mem_at_end
}

# How long run_timed's command has run: t by the clock, used as its limit counts it, times in words (an APK build's: both).
run_time() {
  t=$((SECONDS - from))
  used=$t
  times="${t}s"
  if [ -n "$WATCH_PID" ] && kill -0 "$WATCH_PID" 2> /dev/null; then
    read -r used 2> /dev/null < "$WATCHED" || used=0
    times="${used}s with the processor (${t}s by the clock)"
  fi
}

# Ends the command that run_timed started: SIGTERM, and SIGKILL for what is left 10 s later (an Editor in a session of its
# own: the sweep as uwrun ends).
stop_run() {
  local w
  kill -TERM -- "-$RUN_PID" 2> /dev/null || true
  for w in 1 2 3 4 5 6 7 8 9 10; do
    kill -0 "$RUN_PID" 2> /dev/null || break
    sleep 1 6>&- 7>&- 8>&- 9>&-
  done
  kill -KILL -- "-$RUN_PID" 2> /dev/null || true
  wait "$RUN_PID" 2> /dev/null
  RUN_PID=""
  watch_end
  release_start_lock
}

# The memory as the run's command ended (END_MEM) and the least while it ran, printed (and in the run log at the end).
mem_at_end() {
  note_mem
  END_MEM="$MEM_MB"
  say "memory: ${END_MEM:-?} MB available on the machine as the run ends, ${MEM_LOW:-?} MB the least while it ran"
}

# The compiler's messages in a log, once each: errors from anywhere, warnings from our Assets only.
compiler_messages() {
  local log="$1"
  grep -aE '^[^ ].*\.cs\([0-9]+,[0-9]+\): (error|warning) [A-Z]+[0-9]+: ' "$log" 2> /dev/null \
    | grep -avE '^(Library|Packages)/.*: warning ' | awk '!seen[$0]++'
  grep -aE "(error|Error).*\.asmdef|Assembly has reference to non-existent assembly|\.asmdef.*(error|Error)|executeMethod (class|method) .* could not be found|Scripts have compiler errors|Aborting batchmode due to|No valid Unity Editor license|License is not active|licen[cs]e.*(error|fail)" "$log" 2> /dev/null \
    | grep -avE "^\s*$" | awk '!seen[$0]++' | head -40
}

editor() {
  # -buildTarget Android everywhere: one target per slot, so the Library never re-imports for another.
  run_timed "$1" "$2" "$UNITY_EDITOR" -batchmode -nographics -silent-crashes ${JOB_ARGS[@]+"${JOB_ARGS[@]}"} \
    -projectPath "$SLOT_DIR" -buildTarget Android -logFile "${@:3}"
}

# The run's project (PROJECT) and the disks it writes to, before it waits for anything.
locate() {
  local found
  check_limits
  PROJECT="$(find_project "${1:-}")" || fail_setup "no Unity project in '${1:-}' (want a worktree with LoneWolfArena/Unity, or the project)"
  # (a release build's keys file, or its .meta, in any folder of the project: under the name uwrun gives it, or
  # a copy such as BuildKeys.Release.cs.old)
  found="$(find "$PROJECT" -name "$KEYS_NAME*" -print -quit 2> /dev/null)"
  if [ -n "$found" ]; then
    fail_setup "$found is a release build's keys file: it never belongs in a worktree (PLAN 2.11). Delete it (and its .meta; never commit them): only uwrun writes one, into its build slot"
  fi
  need_disk "$UW_SLOT_DIR" "$PROJECT" ${RUN_DISKS[@]+"${RUN_DISKS[@]}"}
}

# THE COMMIT a project's files are at (above): on stdout, nothing when git cannot say. (no lock and no new index in the
# worktree, which others work in)
commit_of() {
  local -a git=(env -u GIT_DIR -u GIT_WORK_TREE -u GIT_INDEX_FILE git --no-optional-locks -C "$1")
  local sha changed
  sha="$("${git[@]}" rev-parse --short=8 --verify -q 'HEAD^{commit}' 2> /dev/null)" || return 0
  changed="$("${git[@]}" status --porcelain -- . 2> /dev/null)" || changed="?"
  printf '%s%s\n' "$sha" "${changed:++changes}"
}

prepare() {
  # (the disks the run writes to: before the wait for a slot, and again once it has one)
  [ -n "$PROJECT" ] || locate "${1:-}"
  acquire_slot
  need_disk "$UW_SLOT_DIR" "$PROJECT" ${RUN_DISKS[@]+"${RUN_DISKS[@]}"}
  cd / || exit 3   # (every path is absolute from here; uwrun never works inside a slot)
  # (whatever an earlier run of this slot left running: nothing else starts here while we hold the slot)
  sweep "UW_RUN_SLOT_DIR=$SLOT_DIR"
  say "slot $SLOT: $PROJECT"
  say "memory: ${START_MEM:-?} MB available on the machine as the run starts, $START_EDITORS Unity Editors running (a run starts with $MIN_FREE_MB MB: UW_MIN_FREE_MB$([ "$START_OTHERS" = 0 ] && echo '; no other run holds a slot: the first Editor starts with what there is')$([ "${START_YOUNG:-0}" -gt 0 ] && echo "; and $EDITOR_MB MB more for each of the $START_YOUNG other run(s) still starting: UW_EDITOR_MB"))"
  MEM_LOW="$START_MEM"
  RUN_STARTED=$(date +%s)
  run_log start "editors=$START_EDITORS others=$START_OTHERS starting=$START_YOUNG mem_mb=${START_MEM:-?} waited_s=$WAITED project=$PROJECT"
  if [ -e "$SLOT_DIR/$RELEASE_MARK" ]; then
    say "slot $SLOT: a release build that was killed left its keys and build files here: wiping them first"
    release_wipe || exit 3
  fi
  [ "$CMD" != apk ] || COMMIT="$(commit_of "$PROJECT")"
  sync_in
  # (a commit, or a change, while the copy was made: it may be as in neither)
  if [ -n "$COMMIT" ] && [ "$(commit_of "$PROJECT")" != "$COMMIT" ]; then COMMIT="${COMMIT%+changes}+changes"; fi
}

# Gradle (Unity's Android build) does not get JAVA_TOOL_OPTIONS from the Editor, so before each build the
# machine's proxy and trust store settings go from the environment into the Gradle home's gradle.properties
# (with no daemon: nothing stays behind). The Gradle home and its download cache are shared by the slots.
# Gradle's build cache stays off (these settings outrank a project's): its entries, gzipped tar files of a
# build's outputs, would keep a release build's keys where its wipe does not look (THE RELEASE FENCE).
gradle_setup() {
  local home="${UW_GRADLE_HOME:-$UW_SLOT_DIR/gradle}" props o proxy
  local -a opts=()
  mkdir -p "$home" || fail_setup "cannot make $home"
  props="org.gradle.daemon=false"$'\n'"org.gradle.caching=false"$'\n'
  read -r -a opts <<< "${JAVA_TOOL_OPTIONS:-}"
  for o in "${opts[@]}"; do
    case "$o" in
      -Dhttps.proxyHost=* | -Dhttps.proxyPort=* | -Dhttp.proxyHost=* | -Dhttp.proxyPort=* | -Dhttp.nonProxyHosts=* | \
        -Djavax.net.ssl.trustStore=* | -Djavax.net.ssl.trustStoreType=*)
        props+="systemProp.${o#-D}"$'\n' ;;
    esac
  done
  proxy="${HTTPS_PROXY:-${https_proxy:-}}"
  if [[ "$props" != *"systemProp.https.proxyHost="* ]] && [ -n "$proxy" ]; then
    proxy="${proxy#*://}"
    proxy="${proxy##*@}"
    proxy="${proxy%%/*}"
    props+="systemProp.https.proxyHost=${proxy%:*}"$'\n'"systemProp.https.proxyPort=${proxy##*:}"$'\n'
  fi
  printf '# Written by uwrun before each Android build, from the environment.\n%s' "$props" > "$home/gradle.properties.$$" \
    && mv -f "$home/gradle.properties.$$" "$home/gradle.properties" || fail_setup "cannot write $home/gradle.properties"
  export GRADLE_USER_HOME="$home"
}

# The release key never goes to Unity: Unity writes the signing settings of a build in plain text into
# the slot (Bee's input data, the Gradle project) and Gradle compiles them into the shared Gradle home.
# After every build: if a keystore, alias or password reached those files, they are deleted (Gradle's
# compiled build scripts too) and the build fails.
signing_leak_check() {
  local home="${UW_GRADLE_HOME:-$UW_SLOT_DIR/gradle}" f found=""
  for f in "$SLOT_DIR"/Library/Bee/Player*-inputdata.json; do
    [ -f "$f" ] || continue
    if grep -qaE '"UseCustomKeystore":[[:space:]]*true|"(KeystorePath|KeystoreName|KeystorePassword|KeystoreAliasName|KeystoreAliasPassword)":[[:space:]]*"[^"]' "$f"; then
      found+=" ${f#"$SLOT_DIR"/}"
    fi
  done
  if [ -d "$SLOT_DIR/Library/Bee/Android" ] \
    && grep -rlqaE --include='*.gradle' --include='*.kts' --include='*.properties' 'storeFile|storePassword|keyPassword|keyAlias' "$SLOT_DIR/Library/Bee/Android"; then
    found+=" Library/Bee/Android (the Gradle project)"
  fi
  [ -n "$found" ] || return 0
  say "ERROR: signing settings reached Unity's build files:$found"
  rm -rf "$SLOT_DIR"/Library/Bee/Player*-inputdata.json "$SLOT_DIR/Library/Bee/Android"
  rm -rf "$home"/caches/*/groovy-dsl "$home"/caches/*/kotlin-dsl "$home"/caches/jars-9 "$home"/caches/*/scripts "$home"/caches/*/scripts-remapped
  say "deleted them and Gradle's compiled build scripts. The release key never goes to Unity: build with the debug key (no custom keystore in PlayerSettings); Tools/build_apk.sh --release signs the APK with apksigner"
  return 1
}

# The goldens APK, in the slot only (the next run's mirror puts the slot's files back): the test assemblies of the
# engine-free areas (Tests/<Area> whose Scripts/<Area>/WolfArena.<Area>.asmdef has noEngineReferences) and the
# runner's (Tests/GoldenRunner) are built for the player too (includePlatforms []), every other test assembly stays
# in the Editor (["Editor"]): the APK holds the golden suites and nothing else of the tests. Prints what it did;
# false (saying why) when the worktree has no runner.
goldens_slot() {
  python3 - "$SLOT_DIR/Assets/WolfArena" << 'PY'
import json
import os
import sys

base = sys.argv[1]
tests = os.path.join(base, "Tests")
if not os.path.isfile(os.path.join(tests, "GoldenRunner", "WolfArena.GoldenRunner.Tests.asmdef")):
    print("uwrun: this worktree has no golden runner (Assets/WolfArena/Tests/GoldenRunner): merge ulane/core first")
    sys.exit(1)
player, editor = [], []
for area in sorted(os.listdir(tests)):
    path = os.path.join(tests, area, "WolfArena.%s.Tests.asmdef" % area)
    if not os.path.isfile(path):
        continue
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    runtime = os.path.join(base, "Scripts", area, "WolfArena.%s.asmdef" % area)
    engine_free = False
    if os.path.isfile(runtime):
        with open(runtime, encoding="utf-8") as f:
            engine_free = json.load(f).get("noEngineReferences") is True
    if area == "GoldenRunner" or engine_free:
        data["includePlatforms"], data["excludePlatforms"] = [], []
        player.append(data.get("name", area))
    else:
        data["includePlatforms"], data["excludePlatforms"] = ["Editor"], []
        editor.append(data.get("name", area))
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=4)
        f.write("\n")
print("uwrun: goldens: test assemblies built for the phone: " + " ".join(player))
print("uwrun: goldens: test assemblies kept in the Editor: " + (" ".join(editor) or "none"))
PY
}

# A goldens APK holds the runner (its packed run.txt, its test assembly in IL2CPP's metadata), every test assembly
# and golden file run.txt names (each file at its size), ARM64 libraries and no others. Prints what it holds, or
# each thing missing (then false).
goldens_apk_check() {
  python3 - "$1" << 'PY'
import sys
import zipfile

try:
    apk = zipfile.ZipFile(sys.argv[1])
except (OSError, zipfile.BadZipFile) as error:
    print("uwrun: the goldens APK is not an APK: %s" % error)
    sys.exit(1)
names = set(apk.namelist())
problems, assemblies, files = [], [], 0
RUN = "assets/GoldenRunner/run.txt"
if RUN not in names:
    problems.append("no " + RUN + " (the runner's packed run file)")
else:
    lines = apk.read(RUN).decode("utf-8").split("\n")
    if lines[0] != "wolfarena goldens 1":
        problems.append(RUN + " is not a goldens run file")
    for line in lines[1:]:
        if line.startswith("assembly "):
            assemblies.append(line[len("assembly "):])
        elif line.startswith("file "):
            size, path = line[len("file "):].split(" ", 1)
            entry = "assets/GoldenRunner/Goldens/" + path
            files += 1
            if entry not in names:
                problems.append("no " + entry)
            elif apk.getinfo(entry).file_size != int(size):
                problems.append("%s is %d bytes, run.txt says %s" % (entry, apk.getinfo(entry).file_size, size))
META = "assets/bin/Data/Managed/Metadata/global-metadata.dat"
if META not in names:
    problems.append("no " + META + " (not an IL2CPP build)")
else:
    metadata = apk.read(META)
    for name in ["WolfArena.GoldenRunner.Tests", "nunit.framework"] + assemblies:
        if name.encode() not in metadata:
            problems.append(name + " is not in the app (IL2CPP's metadata)")
if not assemblies:
    problems.append("run.txt names no test assembly")
abis = sorted({n.split("/")[1] for n in names if n.startswith("lib/") and n.count("/") >= 2})
if abis != ["arm64-v8a"]:
    problems.append("native libraries for %s (want arm64-v8a only)" % (", ".join(abis) or "no ABI"))
for p in problems:
    print("uwrun: goldens APK: " + p)
if problems:
    sys.exit(1)
print("uwrun: goldens APK: the runner, %d test assemblies (%s), %d golden files, arm64-v8a" % (len(assemblies), " ".join(assemblies), files))
PY
}

# The ABIs an APK holds native code for (its lib/<abi>/ folders), sorted, separated by ", "; nothing for none.
apk_abis() {
  python3 -c '
import sys
import zipfile
try:
    names = zipfile.ZipFile(sys.argv[1]).namelist()
except (OSError, zipfile.BadZipFile):
    sys.exit(0)
print(", ".join(sorted({n.split("/")[1] for n in names if n.startswith("lib/") and n.count("/") >= 2})))
' "$1" 2> /dev/null
}

# Whether an APK holds native code, but no library of this name for any ABI (no: it does, or it cannot be read).
apk_is_without() {
  python3 -c '
import sys
import zipfile
try:
    names = zipfile.ZipFile(sys.argv[1]).namelist()
except (OSError, zipfile.BadZipFile):
    sys.exit(1)
libs = {n.rsplit("/", 1)[1] for n in names if n.startswith("lib/")}
sys.exit(0 if libs and sys.argv[2] not in libs else 1)
' "$1" "$2" 2> /dev/null
}

# What a shot leaves outside the slot, and its X auth file: the game's own folders, named in the list the
# Editor writes before the game starts. Only <base>/<company>/<this slot's shot product name> is deleted, the
# base being Unity's config folder (persistentDataPath) or a temporary folder ($TMPDIR or /tmp: Unity's
# temporaryCachePath), and the company folder too when that leaves it empty. Runs after the run's processes
# are stopped, and before a shot (what a killed one left). (Unity's game view sizes: put_back_sizes.)
clean_shot() {
  local list="$SLOT_DIR/uwrun-shot.data" d parent company tmp="/tmp"
  local config="$SHOT_CONFIG/" temp="${TMPDIR:-$tmp}"
  temp="${temp%/}/"
  [ -n "$SHOT_CONFIG" ] && [ -n "$SHOT_PRODUCT" ] || return 0
  if [ -f "$list" ]; then
    while IFS= read -r d; do
      [ "${d##*/}" = "$SHOT_PRODUCT" ] || continue
      parent="${d%/*}"
      company="${parent##*/}"
      case "$company" in "" | . | ..) continue ;; esac
      case "${parent%/*}/" in "$config" | "$temp" | "$tmp/") ;; *) continue ;; esac
      rm -rf -- "$d"
      rmdir -- "$parent" 2> /dev/null || true
    done < "$list"
    rm -f "$list"
  fi
  rm -f "$SLOT_DIR/uwrun-shot.xauth" "$SLOT_DIR/uwrun-shot.xauth-c" "$SLOT_DIR/uwrun-shot.xauth-l" "$SLOT_DIR/uwrun-shot.xauth-n"
  return 0
}

# One shot at a time on the machine (every shot's Editor writes SHOT_SIZES): takes the shot lock (fd 7),
# before the slot (so a shot that waits for its turn holds no slot), in the queue's order (THE QUEUE: its place in
# queue.shot; only the shot first in line takes the turn). The run's command keeps it, as the slot's lock: the
# next shot starts only once nothing of this one runs.
shot_turn() {
  local started said="" why
  started=$(date +%s)
  mkdir -p "$UW_SLOT_DIR" && exec 7> "$UW_SLOT_DIR/shot.lock" || fail_setup "cannot write $UW_SLOT_DIR/shot.lock"
  queue_join "$QUEUE_SHOT_DIR"
  while :; do
    queue_renew
    queue_ahead
    why="queue $AHEAD"
    if [ "$AHEAD" = 0 ]; then
      if flock -n 7; then
        queue_leave
        SHOT_TURN=1
        return 0
      fi
      why=turn
    fi
    if [ "$why" != "$said" ]; then
      case "$why" in
        turn) say "waiting for the shot that runs to end (one shot at a time: each writes Unity's file of the game view's sizes) ..." ;;
        *) say "waiting for a shot's turn: $AHEAD waiting shot(s) go first ($(queue_rules)) ..." ;;
      esac
      said="$why"
    fi
    [ $(($(date +%s) - started)) -lt "$WAIT_S" ] || { say "no turn for the shot within ${WAIT_S}s"; exit 5; }
    sleep 2 6>&- 7>&- 8>&- 9>&-
  done
}

# Unity's game view sizes as they were before the shot, kept in $UW_SLOT_DIR/shot-sizes (beside the slots,
# so any slot's next shot finds them): the file's path, and a copy of it (none when there was no file).
# Only with the shot lock.
keep_sizes() {
  local kept="$UW_SLOT_DIR/shot-sizes"
  put_back_sizes || fail_setup "cannot put back Unity's game view sizes as a killed shot left them ($kept)"
  mkdir -p "$kept" || fail_setup "cannot make $kept"
  if [ -e "$SHOT_SIZES" ]; then
    cp -p -- "$SHOT_SIZES" "$kept/copy" || fail_setup "cannot keep a copy of $SHOT_SIZES"
  fi
  { printf '%s\n' "$SHOT_SIZES" > "$kept/path.new" && mv -f "$kept/path.new" "$kept/path"; } \
    || fail_setup "cannot write $kept/path"
}

# Puts back what keep_sizes kept (deletes the file when there was none). False, keeping it all for the next
# shot, when that fails.
put_back_sizes() {
  local kept="$UW_SLOT_DIR/shot-sizes" file=""
  [ -e "$kept" ] || return 0
  if [ -f "$kept/path" ]; then
    IFS= read -r file < "$kept/path"
    case "$file" in
      /*/GameViewSizes.asset) ;;
      *) say "$kept/path does not name Unity's game view sizes ('$file'): left as it is" >&2; return 1 ;;
    esac
    if [ -f "$kept/copy" ]; then
      { mkdir -p -- "${file%/*}" && cp -p -- "$kept/copy" "$file"; } \
        || { say "could not put back $file (Unity's game view sizes) from $kept: the next shot tries again" >&2; return 1; }
    else
      rm -f -- "$file" || { say "could not delete $file (a shot made it): the next shot tries again" >&2; return 1; }
    fi
  fi
  rm -rf -- "$kept"
}

# THE RELEASE FENCE. A release build's keys (the text of Tools/build_apk.sh's release_keys_text) are taken in that
# form only: ASCII, comment lines and then the release half of WolfArena.App.BuildKeys with the save secret (32 to
# 1024 hex digits) and 1 to 16 signers (SHA-256s in hex). From "-": the text on stdin (build_apk.sh's pipe, read by
# read_release_keys); from a file (the slot's, for its wipe): this user's plain file, mode 600 (nothing for group
# or others). Prints the values, one per line (REDACT: they are never printed); false, saying why, for anything
# else. (The program goes to python3 as an argument, not on stdin: stdin is the keys' text for "-".)
release_keys_values() {  # <file, or - for stdin>
  local program
  IFS= read -r -d '' program << 'PY'
import os
import re
import stat
import sys

path = sys.argv[1]


def refuse(why):
    where = "the keys on UW_RELEASE_KEYS_FD" if path == "-" else path
    print("uwrun: %s: %s" % (where, why), file=sys.stderr)
    sys.exit(1)


if path == "-":
    data = sys.stdin.buffer.read(16385)
else:
    try:
        st = os.lstat(path)
    except OSError:
        refuse("no such file")
    if not stat.S_ISREG(st.st_mode):
        refuse("not a plain file")
    if st.st_uid != os.getuid():
        refuse("not this user's file")
    if st.st_mode & 0o077:
        refuse("group or others may read it (a keys file is mode 600)")
    with open(path, "rb") as f:
        data = f.read(16385)
if len(data) > 16384:
    refuse("too big for the release keys")
try:
    text = data.decode("ascii")
except UnicodeDecodeError:
    refuse("not ASCII")
HEX64 = '"[0-9a-f]{64}"'
form = (r"(?:// [ -~]*\n)*"
        r"namespace WolfArena\.App\n\{\n    partial class BuildKeys\n    \{\n"
        r"        static partial void Release\(ref string saveSecret, ref string\[\] signers\)\n        \{\n"
        r'            saveSecret = "([0-9a-f]{32,1024})";\n'
        r"            signers = new string\[\] \{ (" + HEX64 + r"(?:, " + HEX64 + r"){0,15}) \};\n"
        r"        \}\n    \}\n\}\n")
m = re.fullmatch(form, text)
if not m:
    refuse("not the release keys that Tools/build_apk.sh --release gives")
print(m.group(1))
for signer in re.findall(r"[0-9a-f]{64}", m.group(2)):
    print(signer)
PY
  python3 -I -c "$program" "$1"
}

# The Android package a project's settings build (PlayerSettings applicationIdentifier).
project_package() {  # <project folder>
  awk '/^  applicationIdentifier:/ {f = 1; next} f && /^    Android:/ {print $2; exit} f && !/^    / {exit}' \
    "$1/ProjectSettings/ProjectSettings.asset" 2> /dev/null
}

# A release build's Gradle run leaves the game's files in the Gradle home the slots share too: Gradle unpacks the
# Unity library it builds (IL2CPP's metadata, which holds the keys, among them) into a workspace of its own,
# caches/<version>/transforms/<hash>, and keeps it for its next builds. Of the files written there since the
# release build began (<since>, seconds), this removes every one that holds a value of the keys (as text, as
# UTF-16, or inside a zip file such as a jar), with the whole workspace it is in. The values come on stdin, one
# per line; only a count is printed. False when something could not be removed.
release_gradle_wipe() {  # <since> <Gradle home>
  local script
  # (the script from a here-document of its own: stdin is the values)
  script="$(cat << 'PY'
import io
import os
import shutil
import stat
import sys
import zipfile
import zlib

since, home = float(sys.argv[1]) - 2, os.path.realpath(sys.argv[2])
values = [v.encode("ascii") for v in sys.stdin.read().split("\n") if v]
if not values:
    sys.exit("uwrun: ERROR: no values of the release keys to look for in the Gradle home")
needles = values + [v.decode("ascii").encode("utf-16-le") for v in values]
longest = max(len(n) for n in needles)


def stream_holds(f):
    tail = b""
    while True:
        chunk = f.read(1 << 22)
        if not chunk:
            return False
        block = tail + chunk
        if any(n in block for n in needles):
            return True
        tail = block[-longest:]


def zip_holds(z, depth):
    for info in z.infolist():
        if info.is_dir():
            continue
        with z.open(info) as m:
            if stream_holds(m):
                return True
        if depth < 2 and info.file_size <= (256 << 20):
            with z.open(info) as m:
                inner = m.read(4) == b"PK\x03\x04"
            if inner:
                with zipfile.ZipFile(io.BytesIO(z.read(info))) as nested:
                    if zip_holds(nested, depth + 1):
                        return True
    return False


def holds(path):
    with open(path, "rb") as f:
        if stream_holds(f):
            return True
        f.seek(0)
        if f.read(4) != b"PK\x03\x04":
            return False
    try:
        with zipfile.ZipFile(path) as z:
            return zip_holds(z, 1)
    except (zipfile.BadZipFile, RuntimeError, NotImplementedError, EOFError, zlib.error, ValueError):
        return False


def unit(path):  # the workspace a file is in (caches/<version>/transforms/<hash>), else the file itself
    parts = os.path.relpath(path, home).split(os.sep)
    for i, part in enumerate(parts[:-2]):
        if part == "transforms" or part.startswith("transforms-"):
            return os.path.join(home, *parts[:i + 2])
    return path


units = set()
for d, subdirs, names in os.walk(home):
    for n in names:
        p = os.path.join(d, n)
        try:
            st = os.lstat(p)
            if stat.S_ISREG(st.st_mode) and max(st.st_ctime, st.st_mtime) >= since and holds(p):
                units.add(unit(p))
        except OSError:
            pass
failed = []
for u in sorted(units):
    try:
        if os.path.isdir(u) and not os.path.islink(u):
            shutil.rmtree(u)
        else:
            os.remove(u)
    except OSError:
        failed.append(os.path.relpath(u, home))
if failed:
    sys.exit("uwrun: ERROR: could not remove what holds the release keys in the Gradle home: " + " ".join(failed))
if units:
    print("uwrun: release build: removed %d workspace(s) or file(s) holding its keys from the Gradle home" % len(units))
PY
)"
  python3 -c "$script" "$1" "$2"
}

# Wipes what a release build put into its slot or made from the keys there: first its copies in the Gradle home
# (release_gradle_wipe, with the values from the slot's keys file, which goes only after that: a run killed in
# between does it again), then the keys file and its .meta, the compiled scripts (Library/ScriptAssemblies), the
# build system's files (Library/Bee: the player's assemblies, IL2CPP's output and metadata, the Gradle project),
# Temp, the slot's APK folder and the run's logs; the slot's mark goes last. Only once nothing of the run runs
# (a killed run's files: the next run of the slot, first). False, keeping the mark for the next run, when
# something could not be deleted.
release_wipe() {
  local d="$SLOT_DIR" f failed="" values="" since
  if [ -f "$d/$KEYS_FILE" ]; then
    values="$(release_keys_values "$d/$KEYS_FILE" 2> /dev/null)" || values=""
  fi
  if [ -z "$values" ] && [ -n "${REDACT[*]:-}" ]; then
    values="$(printf '%s\n' "${REDACT[@]}")"
  fi
  if [ -n "$values" ]; then
    # (since the slot's mark, written as the release build began)
    since="$(stat -c %Y "$d/$RELEASE_MARK" 2> /dev/null)" || since=0
    if ! printf '%s\n' "$values" | release_gradle_wipe "$since" "${UW_GRADLE_HOME:-$UW_SLOT_DIR/gradle}"; then
      say "ERROR: the release build's copies in the Gradle home could not all be removed (the next run of slot $SLOT tries again)" >&2
      return 1
    fi
  fi
  values=""
  for f in "$KEYS_FILE" "$KEYS_FILE.meta" Library/ScriptAssemblies Library/Bee Temp Builds Logs/uwrun-apk.log \
    Logs/uwrun-apk.out; do
    rm -rf -- "${d:?}/${f:?}" 2> /dev/null
    [ ! -e "$d/$f" ] || failed+=" $f"
  done
  if [ -n "$failed" ]; then
    say "ERROR: could not wipe the release build's files in slot $SLOT:$failed (the next run of the slot tries again)" >&2
    return 1
  fi
  rm -f -- "${d:?}/${RELEASE_MARK:?}"
}

# What a release build prints, the keys' values blanked out (bash's own: no value on a command line), and what a
# test-world build prints, its world's address blanked out; any other run's lines as they are.
REDACT=()
shown() {
  local line v as="<release key>"
  if [ "$RELEASE_RUN" != 1 ] && [ "$KIND" != testworld ]; then
    cat
    return 0
  fi
  [ "$KIND" != testworld ] || as="<test world>"
  while IFS= read -r line || [ -n "$line" ]; do
    for v in ${REDACT[@]+"${REDACT[@]}"}; do
      line="${line//"$v"/$as}"
    done
    printf '%s\n' "$line"
  done
}

# The test world's address from the file build_apk.sh --test-world names (THE TEST-WORLD BUILD), read once, before the wait
# for a slot, for REDACT alone: the whole, its gate and its host. False, saying why without a part of it, for anything but
# one line of the address' form (build_apk.sh asked the whole rule, and the build's release mode asks it again).
read_test_world() {
  local text=""
  if [ ! -f "$TEST_WORLD_FILE" ]; then
    say "UW_TEST_WORLD_FILE names no file: a test world's address comes in a file alone (Tools/build_apk.sh --test-world <file>)"
    return 1
  fi
  text="$(head -c 4097 -- "$TEST_WORLD_FILE" 2> /dev/null && echo x)" || text=""
  text="${text%x}"
  text="${text%$'\n'}"
  if ! [[ "$text" =~ ^https://([a-z0-9.-]{3,253})/([a-z0-9]{24,40})$ ]]; then
    say "UW_TEST_WORLD_FILE must name a file with a test world's address, one line https://<host>/<gate> (24 to 40 characters"
    say "  a-z and 0-9), and nothing else"
    return 1
  fi
  REDACT=("$text" "${BASH_REMATCH[2]}" "${BASH_REMATCH[1]}")
  # (the Editor runs in a folder of its own)
  TEST_WORLD_FILE="$(cd "$(dirname "$TEST_WORLD_FILE")" && pwd -P)/$(basename "$TEST_WORLD_FILE")"
}

# A release build's keys come to `uwrun apk` alone, and on build_apk.sh's pipe alone: read at once, before the
# wait for a slot, into RELEASE_TEXT (memory: no file holds them until the slot's); the pipe is closed, so nothing
# the run starts inherits it. False, saying why, for anything but a pipe that brings the keys' form.
read_release_keys() {
  local rc
  if ! [[ "$RELEASE_FD" =~ ^[3-9]$ ]]; then
    say "UW_RELEASE_KEYS_FD is the file descriptor (3 to 9) of Tools/build_apk.sh's pipe, not '$RELEASE_FD'"
    return 1
  fi
  if [ ! -p "/dev/fd/$RELEASE_FD" ]; then
    say "UW_RELEASE_KEYS_FD: file descriptor $RELEASE_FD is no pipe: the release keys come only on Tools/build_apk.sh's pipe, never from a file"
    return 1
  fi
  # (at most one byte past the largest keys text; the writer has closed its end within seconds)
  IFS= read -r -N 16385 -t 30 -u "$RELEASE_FD" RELEASE_TEXT
  rc=$?
  eval "exec $RELEASE_FD<&-"
  if [ "$rc" -gt 128 ]; then
    RELEASE_TEXT=""
    say "UW_RELEASE_KEYS_FD: the keys did not come within 30 seconds"
    return 1
  fi
  # (refused when too long or not the form; printf is bash's own: the text goes to python3 on a pipe)
  RELEASE_VALUES="$(printf '%s' "$RELEASE_TEXT" | release_keys_values -)" || { RELEASE_TEXT=""; return 1; }
}
if [ -n "$OLD_RELEASE_KEYS" ]; then
  say "UW_RELEASE_KEYS (a keys file) is not taken: the release keys come only on Tools/build_apk.sh's pipe (UW_RELEASE_KEYS_FD); delete that file"
  exit 2
fi
if [ -n "$RELEASE_FD" ] && [ "$CMD" != apk ]; then
  say "UW_RELEASE_KEYS_FD is only for the release APK build (Tools/build_apk.sh --release runs uwrun apk), not uwrun ${CMD:-}"
  exit 2
fi
if [ -n "$RELEASE_VERSION_GIVEN" ] && [ -z "$RELEASE_FD" ]; then
  say "WA_RELEASE_VERSION_CODE / WA_RELEASE_VERSION_NAME come only with the release keys (Tools/build_apk.sh --release"
  say "  --version-code <n> --version-name <x.y.z>): unset them for uwrun ${CMD:-}"
  exit 2
fi
if [ -n "$LIVE_TEST_GIVEN" ] && [ "$CMD" != apk ]; then   # [sp-release]
  say "UW_LIVE_TEST_ACCOUNTS is only for the live-test APK build (Tools/build_apk.sh --live-test runs uwrun apk), not uwrun ${CMD:-}"
  exit 2
fi
if [ -n "$TEST_WORLD_GIVEN" ] && [ "$CMD" != apk ]; then
  say "UW_TEST_WORLD_FILE is only for the test-world APK build (Tools/build_apk.sh --test-world runs uwrun apk), not uwrun ${CMD:-}"
  exit 2
fi

# THE DEAD SERVERS: the game's server and relay of a run that starts an Editor, on this machine only.
DEAD_SERVER_URL="http://127.0.0.1:9"
DEAD_RELAY_URL="ws://127.0.0.1:9"
# Whether <url> is on this machine: <scheme>://, then 127.0.0.1, localhost or [::1], then a port or none, then a
# path or none (no blank, no control character). Nothing after the host but its port and a path: a user@ part, a
# name that merely starts so (127.0.0.1.example.com) or a query or fragment right after the host is not taken.
this_machine() {  # <scheme: a regular expression> <url>
  local re="^($1)://(127\.0\.0\.1|localhost|\[::1\])(:[0-9]{1,5})?(/[[:graph:]]*)?$"
  [[ "$2" =~ $re ]]
}
case "$CMD" in
  compile | test | apk | shot | setup)
    [ -n "${LW_SERVER_URL:-}" ] || LW_SERVER_URL="$DEAD_SERVER_URL"
    [ -n "${LW_MQTT_URL:-}" ] || LW_MQTT_URL="$DEAD_RELAY_URL"
    export LW_SERVER_URL LW_MQTT_URL
    # (the value is not printed: a URL can hold a password or a token)
    if ! this_machine 'https?' "$LW_SERVER_URL"; then
      say "LW_SERVER_URL is not a server on this machine: an Editor run talks only to http(s)://127.0.0.1, localhost or [::1] (a port and a path or none), never to a live server (the owner's rule: local runs never touch the live servers). Unset it (uwrun then gives the Editor $DEAD_SERVER_URL, where nothing listens) or name your local server; nothing started"
      exit 2
    fi
    if ! this_machine 'wss?' "$LW_MQTT_URL"; then
      say "LW_MQTT_URL is not a relay on this machine: an Editor run talks only to ws(s)://127.0.0.1, localhost or [::1] (a port and a path or none), never to a live relay (the owner's rule: local runs never touch the live servers). Unset it (uwrun then gives the Editor $DEAD_RELAY_URL, where nothing listens) or name your local relay; nothing started"
      exit 2
    fi
    # (the server's code for the node suites: a test run's alone, set once the run has its worktree) [sp-release]
    [ "$CMD" = test ] || unset LW_SERVER_CODE
    # (a person's opt-in for one run: LiveStatusTests name the live server in-process, past the check above)
    if [ "$CMD" = test ] && [ "${LW_LIVE_STATUS:-}" = 1 ]; then
      say "LW_LIVE_STATUS=1: LiveStatusTests ask the live server for GET /v1/status (read only), on purpose: the one call of this run that leaves the machine; unset it unless you mean that"
    fi
    ;;
esac

case "$CMD" in
  compile)
    [ $# -eq 1 ] || usage
    prepare "$1"
    # Every script of ours counts as changed, so Unity recompiles all our assemblies and repeats their
    # warnings (an unchanged assembly is not recompiled: its warnings would not show).
    find "$SLOT_DIR/Assets/WolfArena" -name '*.cs' -exec touch {} + 2> /dev/null
    LOG="$SLOT_DIR/Logs/uwrun-compile.log"
    rm -f "$LOG"   # (a run that dies early never shows the last run's messages)
    started=$(date +%s)
    editor "${UW_TIMEOUT:-1200}" "$SLOT_DIR/Logs/uwrun-compile.out" "$LOG" -executeMethod WolfArena.EditorTools.BuildTools.CompileCheck
    copy_back
    KEPT="$(keep "$LOG")"
    msgs="$(compiler_messages "$LOG")"
    errors=$(grep -c ': error ' <<< "$msgs" || true)
    warnings=$(grep -c ': warning ' <<< "$msgs" || true)
    [ -n "$msgs" ] && printf '%s\n' "$msgs"
    grep -a "WOLFARENA player scripts" "$LOG" | tail -1
    secs=$(($(date +%s) - started))
    if [ "$RC" = 124 ]; then say "compile TIMED OUT (${secs}s); log: $KEPT"; exit 4; fi
    if [ "$RC" = 0 ] && [ "$errors" = 0 ]; then
      say "compile OK: 0 errors, $warnings warnings in Assets (${secs}s); log: $KEPT"
      exit 0
    fi
    say "compile FAILED: $errors errors, $warnings warnings, Editor exit $RC (${secs}s); log: $KEPT"
    exit 1
    ;;
  test)
    [ $# -ge 1 ] && [ $# -le 3 ] || usage
    mode="$(tr 'A-Z' 'a-z' <<< "${2:-editmode}")"
    case "$mode" in editmode) platform=EditMode ;; playmode) platform=PlayMode ;; *) usage ;; esac
    RUN_WHAT="$platform:$(printf '%s' "${3:-all}" | tr -c 'A-Za-z0-9._;!|()*^$\\-' '_' | head -c 200)"
    prepare "$1"
    # (THE SERVER'S CODE: the worktree's, for the node suites, unless the caller named one) [sp-release]
    if [ -z "${LW_SERVER_CODE:-}" ] && [ -f "$PROJECT/../server/src/index.js" ]; then
      LW_SERVER_CODE="$(cd "$PROJECT/../server" && pwd -P)" && export LW_SERVER_CODE
    fi
    LOG="$SLOT_DIR/Logs/uwrun-test.log"
    rm -f "$LOG"
    XML="$SLOT_DIR/Logs/uwrun-test-results.xml"
    rm -f "$XML" "$PROJECT/Logs/uwrun-test-results.xml"
    extra=()
    [ -n "${3:-}" ] && extra=(-testFilter "$3")
    started=$(date +%s)
    editor "${UW_TIMEOUT:-2400}" "$SLOT_DIR/Logs/uwrun-test.out" "$LOG" -runTests -testPlatform "$platform" -testResults "$XML" "${extra[@]}"
    copy_back
    KEPT="$(keep "$LOG")"
    secs=$(($(date +%s) - started))
    if [ "$RC" = 124 ]; then say "test TIMED OUT (${secs}s); log: $KEPT"; exit 4; fi
    if [ ! -s "$XML" ]; then
      compiler_messages "$LOG"
      say "test FAILED: no results (compile errors, or the run broke), Editor exit $RC (${secs}s); log: $KEPT"
      exit 1
    fi
    RESULTS="$(keep "$XML")"
    python3 - "$RESULTS" "$platform" "$secs" << 'PY'
import sys
import xml.etree.ElementTree as ET
path, platform, secs = sys.argv[1], sys.argv[2], sys.argv[3]
root = ET.parse(path).getroot()
a = root.attrib
total, passed, failed = a.get("total", "0"), a.get("passed", "0"), a.get("failed", "0")
skipped, inconclusive = a.get("skipped", "0"), a.get("inconclusive", "0")
for case in root.iter("test-case"):
    if case.get("result") == "Failed":
        print("FAILED " + case.get("fullname", "?"))
        msg = case.find("failure/message")
        if msg is not None and (msg.text or "").strip():
            print("  " + msg.text.strip().replace("\n", "\n  "))
        trace = case.find("failure/stack-trace")
        if trace is not None and (trace.text or "").strip():
            lines = [l for l in trace.text.strip().splitlines() if "/WolfArena/" in l or "Assets/" in l][:4]
            for l in lines:
                print("  " + l.strip())
print("uwrun: test %s %s: %s tests, %s passed, %s failed, %s skipped, %s inconclusive (%ss)"
      % (platform, "OK" if failed == "0" and int(total) > 0 else "FAILED", total, passed, failed, skipped, inconclusive, secs))
sys.exit(0 if failed == "0" and int(total) > 0 else 1)
PY
    rc=$?
    say "results: $RESULTS; log: $KEPT"
    exit $rc
    ;;
  apk)
    { [ $# -eq 2 ] || { [ $# -eq 3 ] && { [ "$3" = goldens ] || [ "$3" = fast ] || [ "$3" = nopacing ]; }; }; } || usage
    out="$2"
    kind="${3:-game}"
    case "$FAST" in
      "" | 0) ;;
      1)
        [ "$kind" != goldens ] || { say "WA_FAST=1 asks for a fast test APK of the game, never the goldens APK"; exit 2; }
        [ "$kind" != nopacing ] || { say "$PACING_NOT_FAST: leave WA_FAST out"; exit 2; }
        kind=fast
        ;;
      *) say "WA_FAST must be 1 (a fast test APK: ARM64 only, IL2CPP C++ Debug) or 0, not '$FAST'"; exit 2 ;;
    esac
    case "$NO_PACING" in
      "" | 0) ;;
      1)
        case "$kind" in
          goldens) say "WA_NO_PACING=1 asks for a test APK of the game without frame pacing, never the goldens APK"; exit 2 ;;
          fast) say "$PACING_NOT_FAST: WA_NO_PACING=1 or a fast one, not both"; exit 2 ;;
        esac
        kind=nopacing
        ;;
      *) say "WA_NO_PACING must be 1 (a test APK without Android's frame pacing) or 0, not '$NO_PACING'"; exit 2 ;;
    esac
    KIND="$kind"
    case "$out" in *.apk) ;; *) say "the output must end in .apk"; exit 2 ;; esac
    mkdir -p "$(dirname "$out")" || fail_setup "cannot make $(dirname "$out")"
    out="$(cd "$(dirname "$out")" && pwd -P)/$(basename "$out")"
    [ -x "$UNITY_CLI" ] || fail_setup "no Unity CLI at $UNITY_CLI"
    RUN_DISKS=("${UW_GRADLE_HOME:-$UW_SLOT_DIR/gradle}" "$(dirname "$out")")
    locate "$1"
    if [ -n "$LIVE_TEST_GIVEN" ]; then
      # [sp-release] THE LIVE-TEST BUILD: the game's full build alone, never a release (before the keys' pipe is read)
      case "$kind" in
        goldens) say "UW_LIVE_TEST_ACCOUNTS is for the game's live-test build only, never the goldens APK"; exit 2 ;;
        fast) say "UW_LIVE_TEST_ACCOUNTS is for the game's full live-test build only, never a fast test APK"; exit 2 ;;
        nopacing) say "UW_LIVE_TEST_ACCOUNTS is for the game's live-test build only, never a test APK without frame pacing"; exit 2 ;;
      esac
      if [ -n "$RELEASE_FD" ]; then
        say "UW_LIVE_TEST_ACCOUNTS: a live-test build is never a release (UW_RELEASE_KEYS_FD): nothing built"
        exit 2
      fi
      if ! [[ "$LIVE_TEST_ACCOUNTS" =~ ^[0-9a-f]{32}(,[0-9a-f]{32}){0,3}$ ]]; then
        say "UW_LIVE_TEST_ACCOUNTS must be 1 to 4 account ids (32 lower-case hex digits each) joined by commas: nothing built"
        exit 2
      fi
      KIND=livetest
    fi
    if [ -n "$TEST_WORLD_GIVEN" ]; then
      # THE TEST-WORLD BUILD: the game's full build alone, never a release (before the keys' pipe is read) or the live-test one
      case "$kind" in
        goldens) say "UW_TEST_WORLD_FILE is for the game's test-world build only, never the goldens APK"; exit 2 ;;
        fast) say "UW_TEST_WORLD_FILE is for the game's full test-world build only, never a fast test APK"; exit 2 ;;
        nopacing) say "UW_TEST_WORLD_FILE is for the game's test-world build only, never a test APK without frame pacing"; exit 2 ;;
      esac
      if [ -n "$RELEASE_FD" ]; then
        say "UW_TEST_WORLD_FILE: a test-world build is never a release (UW_RELEASE_KEYS_FD): nothing built"
        exit 2
      fi
      if [ -n "$LIVE_TEST_GIVEN" ]; then
        say "UW_TEST_WORLD_FILE: a test-world build is never the live-test build (UW_LIVE_TEST_ACCOUNTS): nothing built"
        exit 2
      fi
      case "$TEST_WORLD_MONEY" in
        "" | 1) ;;
        *) say "WA_TEST_WORLD_WITH_MONEY is 1 or not set (Tools/build_apk.sh --test-world <file> --test-money)"; exit 2 ;;
      esac
      read_test_world || exit 2
      KIND=testworld
    fi
    if [ -n "$RELEASE_FD" ]; then
      # THE RELEASE FENCE: the keys as build_apk.sh gives them, for the real game's build only (checked here
      # before the wait for a slot, and again in the slot once the mirror is there).
      case "$kind" in
        goldens) say "UW_RELEASE_KEYS_FD is for the game's release build only, never the goldens APK"; exit 2 ;;
        fast) say "UW_RELEASE_KEYS_FD is for the game's release build only, never a fast test APK (a release build is never a fast build)"; exit 2 ;;
        nopacing) say "UW_RELEASE_KEYS_FD is for the game's release build only, never a test APK without frame pacing"; exit 2 ;;
      esac
      read_release_keys || exit 2
      mapfile -t REDACT < <(printf '%s\n' "$RELEASE_VALUES")
      RELEASE_VALUES=""
      # (the release's version with the keys, as build_apk.sh checked it against BuildInfo.cs; ReleaseMode checks
      # it once more: without it the keys would build nothing)
      if ! [[ "$RELEASE_CODE" =~ ^[1-9][0-9]{0,6}$ ]] \
        || ! [[ "$RELEASE_NAME" =~ ^(0|[1-9][0-9]{0,3})(\.(0|[1-9][0-9]{0,3})){1,3}$ ]]; then
        say "UW_RELEASE_KEYS_FD: the release's version comes with the keys (WA_RELEASE_VERSION_CODE: its Android"
        say "  versionCode; WA_RELEASE_VERSION_NAME: 2 to 4 numbers; Tools/build_apk.sh --release --version-code <n>"
        say "  --version-name <x.y.z>): nothing built"
        exit 2
      fi
      package="$(project_package "$PROJECT")"
      if [ "$package" != "$TEST_PACKAGE" ]; then
        say "UW_RELEASE_KEYS_FD: the release is built from the test app's project ($TEST_PACKAGE; BuildTools makes that"
        say "  one build $RELEASE_PACKAGE); $PROJECT builds '${package:-?}': nothing built"
        exit 2
      fi
      KIND=release
    fi
    if [ "$kind" = fast ] && [ "$(project_package "$PROJECT")" = "$RELEASE_PACKAGE" ]; then
      say "a fast test APK is never a release build, and $PROJECT builds $RELEASE_PACKAGE (the real game's package): nothing built"
      exit 2
    fi
    if [ "$kind" = nopacing ] && [ "$(project_package "$PROJECT")" = "$RELEASE_PACKAGE" ]; then
      say "a test APK without frame pacing is never a release build, and $PROJECT builds $RELEASE_PACKAGE (the real game's package): nothing built"
      exit 2
    fi
    apk_turn   # (THE MACHINE'S MEMORY: UW_APK_MAX builds at once; before the slot)
    prepare "$1"
    method=BuildApk
    if [ "$kind" = goldens ]; then
      method=BuildGoldensApk
      goldens_slot || { say "apk FAILED: the slot could not be prepared for the goldens APK"; exit 1; }
    fi
    KEPT=""
    if [ -n "$RELEASE_FD" ]; then
      package="$(project_package "$SLOT_DIR")"
      if [ "$package" != "$TEST_PACKAGE" ]; then
        say "UW_RELEASE_KEYS_FD: the release is built from the test app's project ($TEST_PACKAGE); slot $SLOT's project"
        say "  builds '${package:-?}': nothing built"
        exit 2
      fi
      # (a slot is no git work tree: the keys file there must be out of every repository's reach)
      if git -C "$SLOT_DIR" rev-parse --is-inside-work-tree > /dev/null 2>&1; then
        fail_setup "slot $SLOT ($SLOT_DIR) is inside a git work tree: the release keys never go there (UW_SLOT_DIR in env.sh)"
      fi
      # (the mark first: from here on, however the run ends, the slot's release files are wiped; by the next run
      # of the slot when this one is killed)
      : > "$SLOT_DIR/$RELEASE_MARK" || fail_setup "cannot mark slot $SLOT for the release build's wipe"
      RELEASE_RUN=1
      # (the keys' only copy outside the key folder: the slot's; printf is bash's own, no value on a command line)
      (umask 077 && printf '%s' "$RELEASE_TEXT" > "$SLOT_DIR/$KEYS_FILE") || fail_setup "could not put the release keys into slot $SLOT"
      RELEASE_TEXT=""
      unset WA_DEVELOPMENT           # (a release is never a development build)
      # (with the keys in the slot's project, the version makes this build the release: BuildTools' ReleaseMode)
      export WA_RELEASE_VERSION_CODE="$RELEASE_CODE" WA_RELEASE_VERSION_NAME="$RELEASE_NAME"
      rm -f -- "${PROJECT:?}/Logs/uwrun-apk.log"   # (an earlier build's log copy is not this build's)
      KEPT="none (a release build's log stays in its slot and is wiped with its build files)"
      say "release build of $RELEASE_PACKAGE $RELEASE_NAME (versionCode $RELEASE_CODE): the keys are in slot $SLOT for this build only (wiped after it); no development build"
    fi
    gradle_setup
    # (Gradle's heap: BuildTools sets Unity's setting, which every Editor of the user shares, for every build: never
    # what an earlier or a killed build left there; 0: Unity's default, 4096)
    export WA_GRADLE_HEAP_MB="$GRADLE_HEAP_MB"
    [ "$GRADLE_HEAP_MB" != 0 ] || WA_GRADLE_HEAP_MB=4096
    # (a fast test APK: BuildTools sets its settings in the slot for this build only)
    [ "$kind" != fast ] || export WA_FAST=1
    # (a test APK without frame pacing: FramePacingOff turns the one setting off, alike)
    [ "$kind" != nopacing ] || export WA_NO_PACING=1
    # (the live-test build's accounts, to this build's Editor alone: BuildTools' ReleaseMode makes it the live-test
    # build and writes them into the slot for this build only) [sp-release]
    [ -z "$LIVE_TEST_GIVEN" ] || export WA_LIVE_TEST_ACCOUNTS="$LIVE_TEST_ACCOUNTS"
    # (the test-world build's file with its address, to this build's Editor alone, as a path: Unity and Gradle print
    # environment values when a build fails)
    [ -z "$TEST_WORLD_GIVEN" ] || export WA_TEST_WORLD_FILE="$TEST_WORLD_FILE"
    if [ -n "$TEST_WORLD_GIVEN" ] && [ "$TEST_WORLD_MONEY" = 1 ]; then export WA_TEST_WORLD_WITH_MONEY=1; fi
    # (THE COMMIT, for the app's first line in the phone's log: BuildTools' BuildStampSetup)
    export WA_COMMIT="$COMMIT"
    say "commit: ${COMMIT:-none (the project is in no git work tree)}"
    LOG="$SLOT_DIR/Logs/uwrun-apk.log"
    rm -f "$LOG"
    built="$SLOT_DIR/Builds/WolfArena.apk"
    rm -f "$built"
    mkdir -p "$SLOT_DIR/Builds"
    started=$(date +%s)
    run_timed "${UW_TIMEOUT:-3600}" "$SLOT_DIR/Logs/uwrun-apk.out" "$UNITY_CLI" build "$SLOT_DIR" --target Android \
      --execute-method "WolfArena.EditorTools.BuildTools.$method" --output "$built" --editor-path "$UNITY_EDITOR" \
      --log-file "$LOG" --no-tail --android-export-type apk --no-accelerator --args "-silent-crashes${JOB_ARGS[*]:+ ${JOB_ARGS[*]}}"
    if [ "$RELEASE_RUN" = 1 ]; then
      sweep "UW_RUN_TOKEN=$TOKEN"   # (nothing of the build writes into the slot any more)
    else
      copy_back
      KEPT="$(keep "$LOG")"
    fi
    secs=$(($(date +%s) - started))
    if ! signing_leak_check; then
      rm -f "$built"
      say "apk FAILED: signing settings reached Unity (${secs}s); log: $KEPT"
      exit 1
    fi
    { compiler_messages "$LOG" | grep -a ': error ' || true; } | shown
    grep -aE "WOLFARENA (settings|apk)" "$LOG" | tail -5 | shown
    if [ "$RC" = 124 ]; then say "apk TIMED OUT (${secs}s); log: $KEPT"; exit 4; fi
    if [ "$RC" != 0 ] || [ ! -s "$built" ]; then
      grep -aE "^(Error|BuildFailedException|.*Exception:|FAILURE:|> |\* What went wrong)" "$LOG" | awk '!seen[$0]++' | head -20 | shown
      say "apk FAILED: exit $RC (${secs}s); log: $KEPT"
      exit 1
    fi
    if [ "$kind" = goldens ] && ! goldens_apk_check "$built"; then
      rm -f "$built"
      say "apk FAILED: the goldens APK is not complete (above) (${secs}s); log: $KEPT"
      exit 1
    fi
    fastnote=""
    if [ "$kind" = fast ]; then
      abis="$(apk_abis "$built")"
      if [ "$abis" = arm64-v8a ]; then
        fastnote=", fast test APK: ARM64 only, IL2CPP C++ Debug"
      else
        say "note: no fast test APK: it holds native code for ${abis:-no ABI}, not ARM64 alone (this worktree's BuildTools.cs makes no fast build yet: merge main)"
      fi
    fi
    if [ "$kind" = nopacing ]; then
      # (an APK that still paces its frames, delivered as one that does not, would answer the phone's question wrong)
      if ! apk_is_without "$built" "$PACING_LIB"; then
        rm -f "$built"
        say "apk FAILED: this APK is not one without frame pacing: it holds $PACING_LIB, or cannot be read (a worktree whose BuildTools.cs makes no such build yet: merge main) (${secs}s); log: $KEPT"
        exit 1
      fi
      fastnote=", test APK without frame pacing (no $PACING_LIB in it)"
    fi
    cp -p "$built" "$out" || fail_setup "could not write $out"
    rm -f "$built"   # (the APK is <out.apk>'s now: no copy stays in the slot, on a disk every lane shares)
    if [ "$RELEASE_RUN" = 1 ] && ! release_wipe; then
      rm -f -- "${out:?}"
      say "apk FAILED: the release build's files in slot $SLOT could not all be wiped (above): no APK delivered"
      exit 1
    fi
    say "apk OK: $out ($(stat -c %s "$out") bytes, ${secs}s$([ "$kind" = goldens ] && echo ', goldens: com.lonewolf.arena.unity.goldens')$fastnote$([ "$RELEASE_RUN" = 1 ] && echo ", release build: its keys and build files wiped in slot $SLOT")$([ -n "$LIVE_TEST_GIVEN" ] && echo ", live-test build: TEST BUILD - NOT FOR PLAYERS")$([ -n "$TEST_WORLD_GIVEN" ] && echo ", test-world build$([ "$TEST_WORLD_MONEY" != 1 ] || echo " WITH MONEY"): TEST WORLD - NOT FOR PLAYERS")); log: $KEPT"
    exit 0
    ;;
  shot)
    [ $# -eq 3 ] || [ $# -eq 5 ] || usage
    scene="$2"
    out="$3"
    w="${4:-1280}"
    h="${5:-720}"
    wait_s="${UW_SHOT_WAIT_S:-2}"
    [[ "$scene" =~ ^[A-Za-z][A-Za-z0-9]{0,63}$ ]] || { say "the scene is a name of SceneNames.All (Bootstrap, Lobby, Arena, ...), not '$scene'"; exit 2; }
    case "$out" in *.png) ;; *) say "the output must end in .png"; exit 2 ;; esac
    # (PNGs stay small: each side 64 to 1920 pixels, 1920 x 1080 in all at most)
    if ! [[ "$w" =~ ^[1-9][0-9]{1,3}$ && "$h" =~ ^[1-9][0-9]{1,3}$ ]] || [ "$w" -lt 64 ] || [ "$w" -gt 1920 ] \
      || [ "$h" -lt 64 ] || [ "$h" -gt 1920 ] || [ $((w * h)) -gt $((1920 * 1080)) ]; then
      say "the size is <w> <h> in pixels, each from 64 to 1920 and 1920 x 1080 in all at most (default 1280 720), not '$w $h'"
      exit 2
    fi
    [[ "$wait_s" =~ ^[0-9]{1,3}(\.[0-9]{1,3})?$ ]] && LC_ALL=C awk -v s="$wait_s" 'BEGIN { exit !(s <= 120) }' \
      || { say "UW_SHOT_WAIT_S is the seconds the scene runs before the shot, 0 to 120 (default 2), not '$wait_s'"; exit 2; }
    mkdir -p "$(dirname "$out")" || fail_setup "cannot make $(dirname "$out")"
    out="$(cd "$(dirname "$out")" && pwd -P)/$(basename "$out")"
    slots="$(mkdir -p "$UW_SLOT_DIR" && cd "$UW_SLOT_DIR" && pwd -P)" || fail_setup "cannot make $UW_SLOT_DIR"
    case "$out" in "$slots"/*) say "the PNG cannot go into a slot (the next run there overwrites it): write it to your scratch folder"; exit 2 ;; esac
    # (a screenshot is never committed: not in a git work tree, unless git ignores that path)
    if git -C "$(dirname "$out")" rev-parse --is-inside-work-tree > /dev/null 2>&1 \
      && ! git -C "$(dirname "$out")" check-ignore -q -- "$out" 2> /dev/null; then
      say "the PNG cannot go into the repository ($out is in a git work tree and not git-ignored): write it to your scratch folder, or to the Unity project's Logs/ (git-ignored)"
      exit 2
    fi
    command -v xvfb-run > /dev/null || fail_setup "xvfb-run is missing (apt-get install -y xvfb; Mesa's llvmpipe comes with libgl1-mesa-dri)"
    [ -n "${HOME:-}" ] || fail_setup "HOME is not set (Unity keeps its per-user files under it)"
    SHOT_CONFIG="${XDG_CONFIG_HOME:-$HOME/.config}/unity3d"
    SHOT_SIZES="$SHOT_CONFIG/Preferences/Editor-5.x/GameViewSizes.asset"
    RUN_DISKS=("$(dirname "$out")")
    locate "$1"
    shot_turn
    prepare "$1"
    SHOT_PRODUCT="Wolf Arena shot $SLOT"
    clean_shot   # (what a killed shot of this slot left)
    keep_sizes   # (and puts back what a killed shot of any slot could not)
    LOG="$SLOT_DIR/Logs/uwrun-shot.log"
    png="$SLOT_DIR/Logs/uwrun-shot.png"
    auth="$SLOT_DIR/uwrun-shot.xauth"   # (not in Temp/: the Editor empties that when it quits, under Xvfb's feet)
    rm -f "$LOG" "$png"
    : > "$auth" || fail_setup "cannot write $auth"
    SHOT_DONE="WOLFARENA shot ok: "   # (Scripts/Editor/Shot.cs, once its PNG is written)
    started=$(date +%s)
    run_timed "${UW_TIMEOUT:-1200}" "$SLOT_DIR/Logs/uwrun-shot.out" env WA_SHOT_SCENE="$scene" WA_SHOT_OUT="$png" \
      WA_SHOT_W="$w" WA_SHOT_H="$h" WA_SHOT_WAIT_S="$wait_s" WA_SHOT_PRODUCT="$SHOT_PRODUCT" \
      WA_SHOT_DATA_LIST="$SLOT_DIR/uwrun-shot.data" WA_SHOT_VIEW_SIZES="$SHOT_SIZES" \
      MESA_SHADER_CACHE_DISABLE=true MESA_GLSL_CACHE_DISABLE=true LIBGL_ALWAYS_SOFTWARE=1 LP_NUM_THREADS=2 \
      xvfb-run -a -f "$auth" -e "$SLOT_DIR/Logs/uwrun-shot-xvfb.log" -s "-screen 0 ${w}x${h}x24" \
      "$UNITY_EDITOR" -batchmode -force-glcore -silent-crashes ${JOB_ARGS[@]+"${JOB_ARGS[@]}"} -projectPath "$SLOT_DIR" \
      -buildTarget Android -logFile "$LOG" -executeMethod WolfArena.EditorTools.Shot.Take
    copy_back
    KEPT="$(keep "$LOG")"
    secs=$(($(date +%s) - started))
    grep -a "WOLFARENA shot" "$LOG" | tail -5
    if [ "$RC" = 124 ]; then rm -f "$png"; say "shot TIMED OUT (${secs}s); log: $KEPT"; exit 4; fi
    if [ "$RC" != 0 ] || [ ! -s "$png" ]; then
      compiler_messages "$LOG" | grep -a ': error \|executeMethod\|compiler errors\|licen' || true
      rm -f "$png"
      say "shot FAILED: exit $RC (${secs}s); log: $KEPT"
      exit 1
    fi
    cp "$png" "$out" || fail_setup "could not write $out"
    rm -f "$png"
    say "shot OK: $out ($(stat -c %s "$out") bytes, ${secs}s); log: $KEPT"
    exit 0
    ;;
  setup)
    [ $# -eq 1 ] || usage
    prepare "$1"
    LOG="$SLOT_DIR/Logs/uwrun-setup.log"
    rm -f "$LOG"
    started=$(date +%s)
    editor "${UW_TIMEOUT:-1800}" "$SLOT_DIR/Logs/uwrun-setup.out" "$LOG" -executeMethod WolfArena.EditorTools.BuildTools.Setup
    KEPT="$(keep "$LOG")"
    msgs="$(compiler_messages "$LOG")"
    [ -n "$msgs" ] && printf '%s\n' "$msgs"
    grep -aE "WOLFARENA setup" "$LOG" | tail -20
    if [ "$RC" != 0 ]; then say "setup FAILED: exit $RC; log: $KEPT"; exit 1; fi
    # The settings Unity wrote, and every asset it made, go back into the worktree.
    rsync -a "$SLOT_DIR/ProjectSettings/" "$PROJECT/ProjectSettings/"
    rsync -a --exclude="/${KEYS_FILE#Assets/}" --exclude="/${KEYS_FILE#Assets/}.meta" "$SLOT_DIR/Assets/" "$PROJECT/Assets/"
    cp -p "$SLOT_DIR/Packages/packages-lock.json" "$PROJECT/Packages/" 2> /dev/null || true
    say "setup OK ($(($(date +%s) - started))s): ProjectSettings, new assets and packages-lock.json copied back; review git status; log: $KEPT"
    exit 0
    ;;
  status)
    mkdir -p "$UW_SLOT_DIR"
    say "Unity Editors running: $(count_editors) (licence limit $EDITORS_MAX); slots: $SLOTS"
    kb="$(free_kb "$UW_SLOT_DIR")"
    free="?"
    [ -n "$kb" ] && free="$(gb_of_kb "$kb")"
    say "free disk: $free GB on the slots' disk (a run needs ${UW_MIN_FREE_GB:-5} GB free: UW_MIN_FREE_GB)"
    read_mem
    say "memory: ${MEM_MB:-?} MB available on the machine (a run starts its Editor with $MIN_FREE_MB MB: UW_MIN_FREE_MB, and $EDITOR_MB MB more for each other run that took its slot less than ${EDITOR_START_S}s ago: UW_EDITOR_MB; the first Editor with what there is); the runs' memory: $RUN_LOG"
    if [[ "$APK_MAX" =~ ^[1-9]$ ]]; then
      n=0
      for i in $(seq 1 "$APK_MAX"); do
        if [ -f "$UW_SLOT_DIR/apk.$i.lock" ] && ! flock -n "$UW_SLOT_DIR/apk.$i.lock" true 2> /dev/null; then
          n=$((n + 1))
        fi
      done
      say "APK builds: $n running or waiting for a slot (at most $APK_MAX at once: UW_APK_MAX)"
    fi
    for i in $(seq 1 "$SLOTS"); do
      if [ -f "$UW_SLOT_DIR/$i.lock" ] && ! flock -n "$UW_SLOT_DIR/$i.lock" true 2> /dev/null; then
        why="$(dead_owner "$i")"
        say "slot $i: busy - $(cat "$UW_SLOT_DIR/$i.owner" 2> /dev/null || echo '?')${why:+ ($why: the next run stops what it left running)}"
        if [ -e "$UW_SLOT_DIR/$i/$RELEASE_MARK" ]; then
          say "slot $i: a release build: its keys and build files are in the slot until it ends, then wiped (a killed one's: by the slot's next run, first)"
        fi
      else
        say "slot $i: free$([ -d "$UW_SLOT_DIR/$i/Library" ] && echo ' (warm Library)')"
        if [ -e "$UW_SLOT_DIR/$i/$RELEASE_MARK" ]; then
          say "slot $i: a release build's keys and build files are still there (a killed run's): the next run of the slot wipes them first"
        fi
      fi
    done
    if [ -f "$UW_SLOT_DIR/shot.lock" ] && ! flock -n "$UW_SLOT_DIR/shot.lock" true 2> /dev/null; then
      say "shot: one has its turn (it runs, or waits for a slot); another shot waits until it ends"
    fi
    if [[ "$PRIORITY_AGE_S" =~ ^(0|[1-9][0-9]{0,5})$ ]]; then
      for q in "$QUEUE_DIR:run(s) waiting for a slot" "$QUEUE_APK_DIR:APK build(s) waiting for their turn" \
        "$QUEUE_SHOT_DIR:shot(s) waiting for their turn"; do
        QDIR="${q%%:*}"
        mapfile -t line < <(queue_line)
        if [ "$QDIR" = "$QUEUE_DIR" ]; then
          say "queue: ${#line[@]} ${q#*:} (first the lanes ${PRIORITY_LANES:-(none)}: UW_PRIORITY_LANES; before them a run that has waited ${PRIORITY_AGE_S}s: UW_PRIORITY_AGE_S, or holds an APK build's or a shot's turn)"
        elif [ "${#line[@]}" -gt 0 ]; then
          say "queue: ${#line[@]} ${q#*:} (the same order)"
        fi
        now=$(date +%s)
        n=0
        for entry in ${line[@]+"${line[@]}"}; do
          read -r class since pid prio first lane rest <<< "$entry"
          n=$((n + 1))
          case "$class" in
            0)
              why=", has waited ${PRIORITY_AGE_S}s"
              [ "$first" = "$since" ] && [ "$PRIORITY_AGE_S" != 0 ] && why=", holds its APK build's or shot's turn"
              ;;
            1) why=", a priority lane" ;;
            *) why="" ;;
          esac
          say "  $n. uwrun $pid: $rest, lane $lane, waiting $((now - since))s$why"
        done
      done
    fi
    exit 0
    ;;
  -h | --help | help | "") usage ;;
  *) say "unknown command: $CMD"; usage ;;
esac
