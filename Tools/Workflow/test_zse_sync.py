#!/usr/bin/env python3
"""Unit tests for Tools/Workflow/zse_sync.py using isolated temp git repos."""

from __future__ import annotations

import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

WORKFLOW_DIR = Path(__file__).resolve().parent
if str(WORKFLOW_DIR) not in sys.path:
    sys.path.insert(0, str(WORKFLOW_DIR))

import zse_sync  # noqa: E402


def git(cwd: Path, *args: str) -> str:
    proc = subprocess.run(
        ["git", "-C", str(cwd), *args],
        text=True,
        capture_output=True,
        check=True,
        encoding="utf-8",
        errors="replace",
    )
    return proc.stdout.strip()


def run_cli(cwd: Path, *args: str) -> tuple[int, str, str]:
    old_cwd = Path.cwd()
    os.chdir(cwd)
    try:
        from io import StringIO
        import contextlib

        out_buf = StringIO()
        err_buf = StringIO()
        with contextlib.redirect_stdout(out_buf), contextlib.redirect_stderr(err_buf):
            rc = zse_sync.main(list(args))
        return rc, out_buf.getvalue(), err_buf.getvalue()
    finally:
        os.chdir(old_cwd)


class ZseSyncTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory(prefix="zse_sync_test_")
        self.root = Path(self._tmp.name)
        self.bare = self.root / "origin.git"
        self.main_repo = self.root / "zse"
        self.wt_root = self.root / "zse-wt"

        git(self.root, "init", "--bare", "-b", "main", str(self.bare))
        git(self.root, "clone", str(self.bare), str(self.main_repo))
        git(self.main_repo, "config", "user.email", "test@zse.local")
        git(self.main_repo, "config", "user.name", "ZSE Tester")
        git(self.main_repo, "checkout", "-B", "main")

        # Seed realistic repo layout.
        (self.main_repo / "Assets" / "_Project" / "Scripts" / "Core.Simulation").mkdir(parents=True)
        (self.main_repo / "Assets" / "_Project" / "Scripts" / "Core.Simulation" / "Rules.cs").write_text("// core\n", encoding="utf-8")
        (self.main_repo / "Assets" / "_Project" / "UI").mkdir(parents=True)
        (self.main_repo / "Assets" / "_Project" / "UI" / "Hud.uxml").write_text("<ui:UXML />\n", encoding="utf-8")
        (self.main_repo / "Assets" / "_Project" / "Scenes").mkdir(parents=True)
        (self.main_repo / "Assets" / "_Project" / "Scenes" / "Hub_Bunker.unity").write_text("%YAML 1.1\n", encoding="utf-8")
        (self.main_repo / "Docs" / "Bugs").mkdir(parents=True)
        (self.main_repo / "Docs" / "Bugs" / "BUGLOG.md").write_text("# Buglog\n", encoding="utf-8")
        (self.main_repo / "Tools" / "Blender").mkdir(parents=True)
        (self.main_repo / "Tools" / "Blender" / "build_weapons_v2.py").write_text("# builder\n", encoding="utf-8")
        git(self.main_repo, "add", ".")
        git(self.main_repo, "commit", "-m", "chore: seed repo")
        git(self.main_repo, "push", "-u", "origin", "main")

    def tearDown(self) -> None:
        self._tmp.cleanup()

    def test_parallel_start_soft_overlap_and_hard_scene_block(self) -> None:
        rc, out, err = run_cli(
            self.main_repo,
            "start", "--type", "bugs", "--name", "pass-11",
            "--scope", "core", "--worktree-root", str(self.wt_root), "--json",
        )
        self.assertEqual(rc, 0, msg=out + err)
        data1 = json.loads(out)
        self.assertTrue(data1["ok"])
        self.assertEqual(data1["claim"]["branch"], "fix/pass-11")
        self.assertTrue(Path(data1["claim"]["worktree"]).exists())

        # Parallel feature on UI -> allowed cleanly.
        rc, out, err = run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "loot-hud",
            "--scope", "ui", "--worktree-root", str(self.wt_root), "--json",
        )
        self.assertEqual(rc, 0, msg=out + err)

        # Second claim on same soft domain (core) -> allowed with SOFT-WARN.
        rc, out, err = run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "balance-tweak",
            "--scope", "core", "--worktree-root", str(self.wt_root), "--json",
        )
        self.assertEqual(rc, 0, msg=out + err)
        d3 = json.loads(out)
        self.assertFalse(d3["overlap"]["has_hard_conflict"])
        self.assertTrue(any(f["soft"] for f in d3["overlap"]["findings"]))

        # Scene claim -> allowed first time, blocked second time!
        rc, out, err = run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "hub-lights",
            "--scope", "scenes", "--worktree-root", str(self.wt_root), "--json",
        )
        self.assertEqual(rc, 0, msg=out + err)

        rc, out, err = run_cli(
            self.main_repo,
            "start", "--type", "bugs", "--name", "hub-collider",
            "--scope", "Assets/_Project/Scenes/Hub_Bunker.unity",
            "--worktree-root", str(self.wt_root), "--json",
        )
        self.assertEqual(rc, zse_sync.EXIT_CONFLICT, msg=out + err)
        self.assertTrue(json.loads(out)["overlap"]["has_hard_conflict"])

    def test_overlap_detects_exact_file_and_meta_pair(self) -> None:
        run_cli(
            self.main_repo,
            "start", "--type", "bugs", "--name", "b1",
            "--scope", "core", "--worktree-root", str(self.wt_root),
        )
        run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "f1",
            "--scope", "core", "--worktree-root", str(self.wt_root),
        )
        wt_b = self.wt_root / "bugs-b1"
        wt_f = self.wt_root / "feat-f1"

        (wt_b / "Assets" / "_Project" / "Scripts" / "Core.Simulation" / "Rules.cs").write_text("// fix\n", encoding="utf-8")
        git(wt_b, "add", ".")
        git(wt_b, "commit", "-m", "fix: rules")
        git(wt_b, "push", "origin", "fix/b1")

        # Touch Rules.cs.meta on the other branch -> must be flagged HARD.
        (wt_f / "Assets" / "_Project" / "Scripts" / "Core.Simulation" / "Rules.cs.meta").write_text("fileFormatVersion: 2\n", encoding="utf-8")
        git(wt_f, "add", ".")
        git(wt_f, "commit", "-m", "feat: meta")
        git(wt_f, "push", "origin", "feat/f1")

        rc, out, err = run_cli(self.main_repo, "overlap", "--branch", "feat/f1", "--json")
        self.assertEqual(rc, zse_sync.EXIT_CONFLICT, msg=out + err)
        ov = json.loads(out)
        self.assertTrue(ov["has_hard_conflict"])
        self.assertEqual(ov["findings"][0]["other_branch"], "fix/b1")

    def test_lock_exclusivity_and_stale_recovery(self) -> None:
        rc, _, _ = run_cli(self.main_repo, "lock", "--owner", "chat-a", "--branch", "fix/a")
        self.assertEqual(rc, 0)

        # Second owner must be blocked.
        rc, _, _ = run_cli(self.main_repo, "lock", "--owner", "chat-b", "--branch", "feat/b")
        self.assertEqual(rc, zse_sync.EXIT_CONFLICT)

        # Wrong owner cannot unlock.
        rc, _, _ = run_cli(self.main_repo, "unlock", "--owner", "chat-b")
        self.assertEqual(rc, zse_sync.EXIT_CONFLICT)

        # Right owner unlocks cleanly.
        rc, _, _ = run_cli(self.main_repo, "unlock", "--owner", "chat-a")
        self.assertEqual(rc, 0)

        # Dead PID lock can be reclaimed with --force-stale.
        ctx = zse_sync.RepoContext(self.main_repo)
        zse_sync.write_json_atomic(
            ctx.lock_file,
            {
                "owner": "crashed",
                "branch": "fix/old",
                "pid": 999999,
                "acquired_at": "2020-01-01T00:00:00+00:00",
            },
        )
        rc, _, _ = run_cli(self.main_repo, "lock", "--owner", "chat-b", "--branch", "feat/b", "--force-stale")
        self.assertEqual(rc, 0)

    def test_gate_land_ff_drift_protection_and_cleanup(self) -> None:
        run_cli(
            self.main_repo,
            "start", "--type", "bugs", "--name", "pass-a",
            "--scope", "core", "--worktree-root", str(self.wt_root),
        )
        run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "hud-b",
            "--scope", "ui", "--worktree-root", str(self.wt_root),
        )
        wt_a = self.wt_root / "bugs-pass-a"
        wt_b = self.wt_root / "feat-hud-b"

        (wt_a / "Assets" / "_Project" / "Scripts" / "Core.Simulation" / "Rules.cs").write_text("// fixed\n", encoding="utf-8")
        git(wt_a, "add", ".")
        git(wt_a, "commit", "-m", "fix(core): rule fix")
        git(wt_a, "push", "origin", "fix/pass-a")

        (wt_b / "Assets" / "_Project" / "UI" / "Hud.uxml").write_text("<ui:UXML name=\"v2\" />\n", encoding="utf-8")
        git(wt_b, "add", ".")
        git(wt_b, "commit", "-m", "feat(ui): hud v2")
        git(wt_b, "push", "origin", "feat/hud-b")

        # Cleanup refuses unmerged branch without --force.
        rc, _, _ = run_cli(self.main_repo, "cleanup", "--branch", "fix/pass-a")
        self.assertNotEqual(rc, 0)

        # Gate + land branch A.
        rc, _, err = run_cli(self.main_repo, "lock", "--owner", "chat-a", "--branch", "fix/pass-a")
        self.assertEqual(rc, 0, msg=err)
        rc, out, err = run_cli(self.main_repo, "gate", "--branch", "fix/pass-a", "--owner", "chat-a")
        self.assertEqual(rc, 0, msg=out + err)
        self.assertEqual(git(self.main_repo, "rev-parse", "--abbrev-ref", "HEAD"), "integrate/bugs-pass-a")

        # Simulate origin/main advancing before land -> must refuse with EXIT_DRIFT!
        other = self.root / "other_clone"
        git(self.root, "clone", str(self.bare), str(other))
        git(other, "config", "user.email", "other@zse.local")
        git(other, "config", "user.name", "Other")
        (other / "README_EXTRA.md").write_text("concurrent update\n", encoding="utf-8")
        git(other, "add", ".")
        git(other, "commit", "-m", "chore: concurrent main")
        git(other, "push", "origin", "main")

        rc, out, err = run_cli(self.main_repo, "land", "--branch", "fix/pass-a", "--owner", "chat-a", "--mode", "ff")
        self.assertEqual(rc, zse_sync.EXIT_DRIFT, msg=out + err)

        # Re-gate against new origin/main and land cleanly.
        rc, out, err = run_cli(self.main_repo, "gate", "--branch", "fix/pass-a", "--owner", "chat-a")
        self.assertEqual(rc, 0, msg=out + err)
        rc, out, err = run_cli(self.main_repo, "land", "--branch", "fix/pass-a", "--owner", "chat-a", "--mode", "ff", "--json")
        self.assertEqual(rc, 0, msg=out + err)
        land_info = json.loads(out)
        self.assertTrue(land_info["landed_on_origin_main"])
        self.assertTrue(land_info["unlocked"])
        self.assertFalse(wt_a.exists())
        self.assertEqual(git(self.main_repo, "rev-parse", "--abbrev-ref", "HEAD"), "main")

        # Gate + land branch B cleanly on top of A.
        rc, _, _ = run_cli(self.main_repo, "lock", "--owner", "chat-b", "--branch", "feat/hud-b")
        self.assertEqual(rc, 0)
        rc, out, err = run_cli(self.main_repo, "gate", "--branch", "feat/hud-b", "--owner", "chat-b")
        self.assertEqual(rc, 0, msg=out + err)
        rc, out, err = run_cli(self.main_repo, "land", "--branch", "feat/hud-b", "--owner", "chat-b", "--mode", "ff", "--json")
        self.assertEqual(rc, 0, msg=out + err)
        self.assertFalse(wt_b.exists())
        self.assertIn("fixed", (self.main_repo / "Assets" / "_Project" / "Scripts" / "Core.Simulation" / "Rules.cs").read_text(encoding="utf-8"))
        self.assertIn("v2", (self.main_repo / "Assets" / "_Project" / "UI" / "Hud.uxml").read_text(encoding="utf-8"))

    def test_gate_conflict_aborts_cleanly_to_main(self) -> None:
        run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "conflict-ui",
            "--scope", "ui", "--worktree-root", str(self.wt_root),
        )
        wt = self.wt_root / "feat-conflict-ui"
        (wt / "Assets" / "_Project" / "UI" / "Hud.uxml").write_text("<ui:UXML name=\"branch\" />\n", encoding="utf-8")
        git(wt, "add", ".")
        git(wt, "commit", "-m", "feat: branch ui")
        git(wt, "push", "origin", "feat/conflict-ui")

        # Advance main with conflicting edit on the same line.
        other = self.root / "other_clone2"
        git(self.root, "clone", str(self.bare), str(other))
        git(other, "config", "user.email", "other@zse.local")
        git(other, "config", "user.name", "Other")
        (other / "Assets" / "_Project" / "UI" / "Hud.uxml").write_text("<ui:UXML name=\"main\" />\n", encoding="utf-8")
        git(other, "add", ".")
        git(other, "commit", "-m", "fix: main ui")
        git(other, "push", "origin", "main")

        run_cli(self.main_repo, "lock", "--owner", "chat-c", "--branch", "feat/conflict-ui")
        rc, out, err = run_cli(self.main_repo, "gate", "--branch", "feat/conflict-ui", "--owner", "chat-c", "--json")
        self.assertEqual(rc, zse_sync.EXIT_CONFLICT, msg=out + err)
        res = json.loads(out)
        self.assertIn("Assets/_Project/UI/Hud.uxml", res["conflicts"])
        self.assertEqual(git(self.main_repo, "rev-parse", "--abbrev-ref", "HEAD"), "main")
        self.assertEqual(git(self.main_repo, "status", "--porcelain"), "")

    def test_land_pr_mode_uses_api_and_verifies_origin_main(self) -> None:
        run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "pr-flow",
            "--scope", "ui", "--worktree-root", str(self.wt_root),
        )
        wt = self.wt_root / "feat-pr-flow"
        (wt / "Assets" / "_Project" / "UI" / "Hud.uxml").write_text("<ui:UXML name=\"pr\" />\n", encoding="utf-8")
        git(wt, "add", ".")
        git(wt, "commit", "-m", "feat(ui): via pr")
        git(wt, "push", "origin", "feat/pr-flow")
        branch_sha = git(wt, "rev-parse", "HEAD")

        run_cli(self.main_repo, "lock", "--owner", "chat-pr", "--branch", "feat/pr-flow")
        rc, out, err = run_cli(self.main_repo, "gate", "--branch", "feat/pr-flow", "--owner", "chat-pr")
        self.assertEqual(rc, 0, msg=out + err)

        def fake_gh(method: str, url: str, token: str = "", payload=None, timeout: int = 30):
            if method == "GET" and "/pulls?" in url:
                return 200, [], {}
            if method == "POST" and url.endswith("/pulls"):
                self.assertEqual(payload["head"], "feat/pr-flow")
                self.assertEqual(payload["base"], "main")
                return 201, {"number": 42, "html_url": "https://github.com/PhilippR00/zse/pull/42"}, {}
            if method == "PUT" and url.endswith("/pulls/42/merge"):
                self.assertEqual(payload["sha"], branch_sha)
                # Simulate GitHub merging feat/pr-flow into origin/main.
                merger = self.root / "gh_merger"
                git(self.root, "clone", str(self.bare), str(merger))
                git(merger, "config", "user.email", "gh@zse.local")
                git(merger, "config", "user.name", "GitHub")
                git(merger, "merge", "--no-ff", "--no-edit", "origin/feat/pr-flow")
                git(merger, "push", "origin", "main")
                return 200, {"merged": True}, {}
            raise AssertionError(f"Unexpected call: {method} {url}")

        with (
            mock.patch.object(zse_sync.ghq, "resolve_github_token", return_value="dummy-test-token"),
            mock.patch.object(zse_sync.ghq, "github_request", side_effect=fake_gh),
        ):
            rc, out, err = run_cli(
                self.main_repo,
                "land", "--branch", "feat/pr-flow", "--owner", "chat-pr",
                "--mode", "pr", "--github-owner", "PhilippR00", "--github-repo", "zse", "--json",
            )
        self.assertEqual(rc, 0, msg=out + err)
        res = json.loads(out)
        self.assertTrue(res["landed_on_origin_main"])
        self.assertEqual(res["pr_number"], 42)
        self.assertFalse(wt.exists())
        self.assertEqual(git(self.main_repo, "rev-parse", "--abbrev-ref", "HEAD"), "main")
        self.assertIn("pr", (self.main_repo / "Assets" / "_Project" / "UI" / "Hud.uxml").read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
