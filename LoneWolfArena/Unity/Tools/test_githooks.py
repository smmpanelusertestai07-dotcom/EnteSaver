#!/usr/bin/env python3
"""Tests of Tools/githooks/pre-commit (the Unity lanes' hook: commits only under LoneWolfArena/Unity/), in
throwaway git repositories. Tools/dotnet_test.sh runs them (a second or two, no Unity).

    python3 Tools/test_githooks.py
"""
import os
import shutil
import subprocess
import tempfile
import unittest

HOOKS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "githooks")
HOOK = os.path.join(HOOKS, "pre-commit")
# (no user or system git config: the tests see git's defaults only)
ENV = dict(os.environ, GIT_CONFIG_NOSYSTEM="1", GIT_CONFIG_GLOBAL=os.devnull, GIT_AUTHOR_NAME="test",
           GIT_AUTHOR_EMAIL="test@example.invalid", GIT_COMMITTER_NAME="test", GIT_COMMITTER_EMAIL="test@example.invalid")
UNITY = "LoneWolfArena/Unity/a.txt"
GODOT = "LoneWolfArena/scripts/game.gd"


class PreCommit(unittest.TestCase):
    def setUp(self):
        self.repo = tempfile.mkdtemp(prefix="wa-hook-test-")
        self.git("init", "-q", "-b", "main")
        self.write(UNITY, "unity\n")
        self.write(GODOT, "godot\n")
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "start")

    def tearDown(self):
        shutil.rmtree(self.repo, ignore_errors=True)

    def git(self, *args, check=True):
        return subprocess.run(["git", *args], cwd=self.repo, env=ENV, check=check, capture_output=True, text=True)

    def write(self, path, text):
        full = os.path.join(self.repo, path)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, "w") as f:
            f.write(text)

    def hook(self):
        return subprocess.run([HOOK], cwd=self.repo, env=ENV, capture_output=True, text=True)

    def test_the_hook_is_executable(self):
        self.assertTrue(os.access(HOOK, os.X_OK), "git runs only an executable hook")

    def test_unity_changes_pass(self):
        self.write(UNITY, "changed\n")
        self.write("LoneWolfArena/Unity/Assets/new.cs", "class A {}\n")
        self.git("add", "-A")
        result = self.hook()
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_a_change_outside_is_refused_and_named(self):
        self.write(UNITY, "changed\n")
        self.write(GODOT, "changed\n")
        self.write("app/x.txt", "new\n")
        self.git("add", "-A")
        result = self.hook()
        self.assertEqual(result.returncode, 1)
        self.assertIn(GODOT, result.stderr)
        self.assertIn("app/x.txt", result.stderr)
        self.assertNotIn(UNITY, result.stderr)

    def test_a_deletion_or_move_out_of_place_is_refused(self):
        self.git("mv", GODOT, "LoneWolfArena/Unity/game.gd")
        result = self.hook()
        self.assertEqual(result.returncode, 1)
        self.assertIn(GODOT, result.stderr)

    def test_a_merge_may_bring_the_other_sides_files_but_no_hand_edit(self):
        # The Godot pin moves on another branch; a Unity lane merges it while it has its own change.
        self.git("checkout", "-q", "-b", "pin")
        self.write(GODOT, "godot 2\n")
        self.git("commit", "-q", "-am", "pin moves")
        self.git("checkout", "-q", "main")
        self.write(UNITY, "lane\n")
        self.git("commit", "-q", "-am", "lane work")
        self.git("merge", "-q", "--no-commit", "--no-ff", "pin")
        result = self.hook()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.write(GODOT, "edited by hand during the merge\n")
        self.git("add", GODOT)
        result = self.hook()
        self.assertEqual(result.returncode, 1)
        self.assertIn(GODOT, result.stderr)

    def test_git_runs_it_on_commit(self):
        self.git("config", "core.hooksPath", HOOKS)
        self.write(GODOT, "changed\n")
        self.git("add", "-A")
        result = self.git("commit", "-q", "-m", "outside", check=False)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("refused", result.stderr)
        self.git("reset", "-q", "--hard")
        self.write(UNITY, "changed\n")
        self.git("add", "-A")
        result = self.git("commit", "-q", "-m", "inside", check=False)
        self.assertEqual(result.returncode, 0, result.stderr)


if __name__ == "__main__":
    unittest.main(verbosity=1)
