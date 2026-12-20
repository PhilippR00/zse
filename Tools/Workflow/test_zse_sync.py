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

    def test_start_rejects_existing_remote_branch_and_prints_owner_and_obj_hint(self) -> None:
        # Create origin/fix/already-remote from a separate clone so main_repo has no local ref yet.
        other = self.root / "other_remote"
        git(self.root, "clone", str(self.bare), str(other))
        git(other, "config", "user.email", "other@zse.local")
        git(other, "config", "user.name", "Other")
        git(other, "checkout", "-b", "fix/already-remote")
        (other / "Assets" / "_Project" / "UI" / "Hud.uxml").write_text("<ui:UXML name=\"remote\" />\n", encoding="utf-8")
        git(other, "add", ".")
        git(other, "commit", "-m", "fix: remote exists")
        git(other, "push", "-u", "origin", "fix/already-remote")

        rc, out, err = run_cli(
            self.main_repo,
            "start", "--type", "bugs", "--name", "already-remote",
            "--scope", "core", "--worktree-root", str(self.wt_root),
        )
        self.assertEqual(rc, zse_sync.EXIT_ERROR, msg=out + err)
        self.assertIn("origin/fix/already-remote", err)
        self.assertFalse((self.wt_root / "bugs-already-remote").exists())

        # Normal text start must emit OWNER= and BaseIntermediateOutputPath.
        rc, out, err = run_cli(
            self.main_repo,
            "start", "--type", "bugs", "--name", "fresh-one",
            "--scope", "core", "--worktree-root", str(self.wt_root),
        )
        self.assertEqual(rc, 0, msg=out + err)
        self.assertIn("OWNER=bugs-fresh-one", out)
        self.assertIn("BaseOutputPath=", out)
        self.assertIn("BaseIntermediateOutputPath=", out)

    def test_gate_abort_normal_unlock_and_mid_merge_conflict(self) -> None:
        run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "abort-flow",
            "--scope", "ui", "--worktree-root", str(self.wt_root),
        )
        wt = self.wt_root / "feat-abort-flow"
        (wt / "Assets" / "_Project" / "UI" / "Hud.uxml").write_text("<ui:UXML name=\"abort\" />\n", encoding="utf-8")
        git(wt, "add", ".")
        git(wt, "commit", "-m", "feat: abort test")
        git(wt, "push", "origin", "feat/abort-flow")

        run_cli(self.main_repo, "lock", "--owner", "chat-ab", "--branch", "feat/abort-flow")
        rc, out, err = run_cli(self.main_repo, "gate", "--branch", "feat/abort-flow", "--owner", "chat-ab")
        self.assertEqual(rc, 0, msg=out + err)

        # 1) Normal gate-abort keeps lock and returns cleanly to main.
        rc, out, err = run_cli(self.main_repo, "gate-abort", "--branch", "feat/abort-flow", "--owner", "chat-ab")
        self.assertEqual(rc, 0, msg=out + err)
        self.assertEqual(git(self.main_repo, "rev-parse", "--abbrev-ref", "HEAD"), "main")
        ctx = zse_sync.RepoContext(self.main_repo)
        self.assertTrue(ctx.lock_file.exists())
        self.assertFalse(ctx.gate_path("feat/abort-flow").exists())

        # 2) Re-gate and create an active mid-merge conflict (MERGE_HEAD present) on integrate/<slug>.
        rc, out, err = run_cli(self.main_repo, "gate", "--branch", "feat/abort-flow", "--owner", "chat-ab")
        self.assertEqual(rc, 0, msg=out + err)

        # Create a conflicting branch and start a failed merge in main_root to leave MERGE_HEAD active.
        git(self.main_repo, "branch", "temp-conflict", "main")
        other = self.root / "other_merge"
        git(self.root, "clone", str(self.bare), str(other))
        git(other, "config", "user.email", "other@zse.local")
        git(other, "config", "user.name", "Other")
        (other / "Assets" / "_Project" / "UI" / "Hud.uxml").write_text("<ui:UXML name=\"conflict\" />\n", encoding="utf-8")
        git(other, "add", ".")
        git(other, "commit", "-m", "fix: conflicting main")
        git(other, "push", "origin", "main")
        git(self.main_repo, "fetch", "origin")
        merge_res = subprocess.run(
            ["git", "-C", str(self.main_repo), "merge", "origin/main"],
            text=True,
            capture_output=True,
        )
        self.assertNotEqual(merge_res.returncode, 0)
        self.assertTrue(zse_sync.git_has_ref(self.main_repo, "MERGE_HEAD"))

        # gate-abort --unlock must abort MERGE_HEAD, switch back to main, delete gate JSON, and unlock.
        rc, out, err = run_cli(
            self.main_repo,
            "gate-abort", "--branch", "feat/abort-flow", "--owner", "chat-ab", "--unlock",
        )
        self.assertEqual(rc, 0, msg=out + err)
        self.assertFalse(zse_sync.git_has_ref(self.main_repo, "MERGE_HEAD"))
        self.assertEqual(git(self.main_repo, "rev-parse", "--abbrev-ref", "HEAD"), "main")
        self.assertEqual(git(self.main_repo, "status", "--porcelain"), "")
        self.assertFalse(ctx.lock_file.exists())
        self.assertFalse(ctx.gate_path("feat/abort-flow").exists())

    def test_gate_capture_and_land_drift_on_extra_integrate_commit(self) -> None:
        run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "scene-build",
            "--scope", "scenes", "--worktree-root", str(self.wt_root),
        )
        wt = self.wt_root / "feat-scene-build"
        (wt / "Assets" / "_Project" / "Scripts" / "Core.Simulation" / "Rules.cs").write_text("// prep\n", encoding="utf-8")
        git(wt, "add", ".")
        git(wt, "commit", "-m", "feat: prep worldgen")
        git(wt, "push", "origin", "feat/scene-build")

        run_cli(self.main_repo, "lock", "--owner", "chat-sc", "--branch", "feat/scene-build")
        rc, out, err = run_cli(self.main_repo, "gate", "--branch", "feat/scene-build", "--owner", "chat-sc")
        self.assertEqual(rc, 0, msg=out + err)

        # Simulate an uncaptured extra commit made directly on integrate/feat-scene-build -> land MUST fail with EXIT_DRIFT.
        (self.main_repo / "Assets" / "_Project" / "Scenes" / "Hub_Bunker.unity").write_text("%YAML 1.1\n# compiled v1\n", encoding="utf-8")
        git(self.main_repo, "add", ".")
        git(self.main_repo, "commit", "-m", "temp: direct commit on integrate")
        rc, out, err = run_cli(
            self.main_repo,
            "land", "--branch", "feat/scene-build", "--owner", "chat-sc", "--mode", "ff",
        )
        self.assertEqual(rc, zse_sync.EXIT_DRIFT, msg=out + err)

        # Also add an untracked Unity-compiled NavMesh asset + .meta in main_root, then run gate-capture.
        (self.main_repo / "Assets" / "_Project" / "Scenes" / "NavMesh_Hub.asset").write_bytes(b"\x00\x01NAVMESH\xff")
        (self.main_repo / "Assets" / "_Project" / "Scenes" / "NavMesh_Hub.asset.meta").write_text("fileFormatVersion: 2\n", encoding="utf-8")

        rc, out, err = run_cli(
            self.main_repo,
            "gate-capture",
            "--branch", "feat/scene-build",
            "--owner", "chat-sc",
            "--message", "build(scenes): capture compiled Hub scene & navmesh",
            "--json",
        )
        self.assertEqual(rc, 0, msg=out + err)
        cap = json.loads(out)
        self.assertTrue(cap["ok"])
        self.assertTrue(cap["pushed"])
        self.assertEqual(git(wt, "rev-parse", "HEAD"), cap["captured_sha"])
        self.assertEqual(git(self.main_repo, "rev-parse", "origin/feat/scene-build"), cap["captured_sha"])
        self.assertEqual(git(self.main_repo, "status", "--porcelain"), "")
        self.assertEqual(git(self.main_repo, "rev-parse", "--abbrev-ref", "HEAD"), "integrate/feat-scene-build")
        self.assertEqual(git(self.main_repo, "rev-parse", "HEAD"), cap["gate"]["integrate_sha"])
        self.assertTrue((wt / "Assets" / "_Project" / "Scenes" / "NavMesh_Hub.asset").exists())
        self.assertIn("compiled v1", (wt / "Assets" / "_Project" / "Scenes" / "Hub_Bunker.unity").read_text(encoding="utf-8"))

        # Now land succeeds cleanly and preserves the captured scene + binary NavMesh on main!
        rc, out, err = run_cli(
            self.main_repo,
            "land", "--branch", "feat/scene-build", "--owner", "chat-sc", "--mode", "ff", "--json",
        )
        self.assertEqual(rc, 0, msg=out + err)
        self.assertTrue(json.loads(out)["landed_on_origin_main"])
        self.assertEqual((self.main_repo / "Assets" / "_Project" / "Scenes" / "NavMesh_Hub.asset").read_bytes(), b"\x00\x01NAVMESH\xff")

    def test_overlap_hard_paths_segment_boundaries_case_and_preserved_hard_claims(self) -> None:
        # Folder without trailing slash matches folder with slash and files inside.
        self.assertTrue(zse_sync.paths_overlap("Assets/_Project/Scenes", "Assets/_Project/Scenes/"))
        self.assertTrue(zse_sync.paths_overlap("Assets/_Project/Scenes", "Assets/_Project/Scenes/Hub_Bunker.unity"))
        self.assertTrue(zse_sync.paths_overlap("Assets/_Project/Scenes/Hub_Bunker.unity", "Assets/_Project/Scenes"))

        # Segment boundary: UI / UI/ must NOT match UI_Extra/Foo.cs.
        self.assertFalse(zse_sync.paths_overlap("Assets/_Project/UI", "Assets/_Project/UI_Extra/Foo.cs"))
        self.assertFalse(zse_sync.paths_overlap("Assets/_Project/UI/", "Assets/_Project/UI_Extra/Foo.cs"))
        self.assertFalse(zse_sync.paths_overlap("UI", "UI_Extra/Foo.cs"))
        self.assertFalse(zse_sync.paths_overlap("UI/", "UI_Extra/Foo.cs"))

        # Folder .meta matches folder/.
        self.assertTrue(zse_sync.paths_overlap("Assets/_Project/Scenes.meta", "Assets/_Project/Scenes/"))
        self.assertTrue(zse_sync.paths_overlap("Assets/_Project/Scenes/", "Assets/_Project/Scenes.meta"))

        # Hard paths: Packages/, folder without slash, folder .meta, BUGLOG.
        self.assertTrue(zse_sync.is_hard_path("Packages/manifest.json"))
        self.assertTrue(zse_sync.is_hard_path("Packages/com.zse.custom/package.json"))
        self.assertTrue(zse_sync.is_hard_path("Assets/_Project/Scenes"))
        self.assertTrue(zse_sync.is_hard_path("Assets/_Project/Scenes.meta"))
        self.assertTrue(zse_sync.is_hard_path("Docs/Bugs/BUGLOG.md"))
        self.assertFalse(zse_sync.is_hard_path("Assets/_Project/Scenes_Extra/Notes.cs"))

        # Windows case-insensitivity check.
        with mock.patch.object(zse_sync.sys, "platform", "win32"):
            self.assertTrue(zse_sync.paths_overlap("assets/_project/ui/hud.uxml", "Assets/_Project/UI/Hud.uxml"))
            self.assertTrue(zse_sync.paths_overlap("assets/_project/scenes", "Assets/_Project/Scenes/Hub_Bunker.unity"))
            self.assertTrue(zse_sync.is_hard_path("packages/manifest.json"))
            self.assertTrue(zse_sync.is_hard_path("docs/bugs/buglog.md"))

        # Preserved hard claim scopes after editing an unrelated soft file + untracked subdir detection (-uall).
        run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "hard-claim",
            "--scope", "core,scenes", "--worktree-root", str(self.wt_root),
        )
        wt = self.wt_root / "feat-hard-claim"
        (wt / "Assets" / "_Project" / "Scripts" / "Core.Simulation" / "Rules.cs").write_text("// edit\n", encoding="utf-8")
        # Also create an untracked file inside a brand-new subdir to verify -uall expands it.
        (wt / "Assets" / "_Project" / "UI" / "NewSub").mkdir(parents=True)
        (wt / "Assets" / "_Project" / "UI" / "NewSub" / "Panel.uxml").write_text("<ui:UXML />\n", encoding="utf-8")

        ctx = zse_sync.RepoContext(self.main_repo)
        footprint, is_real = zse_sync.collect_branch_footprint(ctx, "feat/hard-claim", "origin/main")
        self.assertTrue(is_real)
        self.assertIn("Assets/_Project/Scenes/", footprint)
        self.assertIn("Assets/_Project/UI/NewSub/Panel.uxml", footprint)

        # Second branch trying to start on scenes must still be HARD-blocked!
        rc, out, err = run_cli(
            self.main_repo,
            "start", "--type", "bugs", "--name", "scene-clash",
            "--scope", "Assets/_Project/Scenes/Hub_Bunker.unity",
            "--worktree-root", str(self.wt_root), "--json",
        )
        self.assertEqual(rc, zse_sync.EXIT_CONFLICT, msg=out + err)
        self.assertTrue(json.loads(out)["overlap"]["has_hard_conflict"])

    def test_land_dirty_guards_http_errors_lossless_and_github_autodelete(self) -> None:
        run_cli(
            self.main_repo,
            "start", "--type", "feat", "--name", "pr-guards",
            "--scope", "ui", "--worktree-root", str(self.wt_root),
        )
        wt = self.wt_root / "feat-pr-guards"
        (wt / "Assets" / "_Project" / "UI" / "Hud.uxml").write_text("<ui:UXML name=\"g\" />\n", encoding="utf-8")
        git(wt, "add", ".")
        git(wt, "commit", "-m", "feat(ui): guards")
        git(wt, "push", "origin", "feat/pr-guards")
        branch_sha = git(wt, "rev-parse", "HEAD")

        run_cli(self.main_repo, "lock", "--owner", "chat-g", "--branch", "feat/pr-guards")
        rc, out, err = run_cli(self.main_repo, "gate", "--branch", "feat/pr-guards", "--owner", "chat-g")
        self.assertEqual(rc, 0, msg=out + err)

        # 1) Dirty worktree blocks land.
        dirty_wt_file = wt / "Assets" / "_Project" / "UI" / "TmpDirty.uxml"
        dirty_wt_file.write_text("dirty\n", encoding="utf-8")
        rc, _, err = run_cli(self.main_repo, "land", "--branch", "feat/pr-guards", "--owner", "chat-g", "--mode", "pr")
        self.assertEqual(rc, zse_sync.EXIT_ERROR)
        self.assertIn("Worktree", err)
        dirty_wt_file.unlink()

        # 2) Dirty main checkout blocks land.
        dirty_main_file = self.main_repo / "Assets" / "_Project" / "UI" / "MainDirty.uxml"
        dirty_main_file.write_text("dirty\n", encoding="utf-8")
        rc, _, err = run_cli(self.main_repo, "land", "--branch", "feat/pr-guards", "--owner", "chat-g", "--mode", "pr")
        self.assertEqual(rc, zse_sync.EXIT_ERROR)
        self.assertIn("Main-Checkout", err)
        dirty_main_file.unlink()

        ctx = zse_sync.RepoContext(self.main_repo)

        # 3) HTTP 403 on GET /pulls -> clean SyncError, lock/gate/worktree/branch intact!
        def fail_get_403(method: str, url: str, token: str = "", payload=None, timeout: int = 30):
            raise RuntimeError("GitHub API GET ... -> HTTP 403: Resource not accessible by personal access token")

        with (
            mock.patch.object(zse_sync.ghq, "resolve_github_token", return_value="dummy-token"),
            mock.patch.object(zse_sync.ghq, "github_request", side_effect=fail_get_403),
        ):
            rc, out, err = run_cli(
                self.main_repo,
                "land", "--branch", "feat/pr-guards", "--owner", "chat-g",
                "--mode", "pr", "--github-owner", "PhilippR00", "--github-repo", "zse",
            )
        self.assertEqual(rc, zse_sync.EXIT_ERROR)
        self.assertIn("403", err)
        self.assertTrue(ctx.lock_file.exists())
        self.assertTrue(ctx.gate_path("feat/pr-guards").exists())
        self.assertTrue(wt.exists())
        self.assertTrue(zse_sync.git_has_ref(self.main_repo, "refs/heads/feat/pr-guards"))

        # 4) HTTP 422 on PUT /merge -> clean SyncError, lock/gate/worktree/branch still intact!
        def fail_merge_422(method: str, url: str, token: str = "", payload=None, timeout: int = 30):
            if method == "GET" and "/pulls?" in url:
                return 200, [{"number": 77, "html_url": "https://github.com/PhilippR00/zse/pull/77"}], {}
            if method == "PUT" and url.endswith("/pulls/77/merge"):
                raise RuntimeError("GitHub API PUT ... -> HTTP 422: Head branch was modified")
            raise AssertionError(f"Unexpected call: {method} {url}")

        with (
            mock.patch.object(zse_sync.ghq, "resolve_github_token", return_value="dummy-token"),
            mock.patch.object(zse_sync.ghq, "github_request", side_effect=fail_merge_422),
        ):
            rc, out, err = run_cli(
                self.main_repo,
                "land", "--branch", "feat/pr-guards", "--owner", "chat-g",
                "--mode", "pr", "--github-owner", "PhilippR00", "--github-repo", "zse",
            )
        self.assertEqual(rc, zse_sync.EXIT_ERROR)
        self.assertIn("422", err)
        self.assertTrue(ctx.lock_file.exists())
        self.assertTrue(ctx.gate_path("feat/pr-guards").exists())
        self.assertTrue(wt.exists())

        # 5) Successful PR merge where GitHub Auto-Delete already deleted origin/feat/pr-guards.
        api_calls: list[tuple[str, str]] = []

        def fake_gh_autodelete(method: str, url: str, token: str = "", payload=None, timeout: int = 30):
            api_calls.append((method, url))
            if method == "GET" and "/pulls?" in url:
                return 200, [{"number": 77, "html_url": "https://github.com/PhilippR00/zse/pull/77"}], {}
            if method == "PUT" and url.endswith("/pulls/77/merge"):
                self.assertEqual(payload["sha"], branch_sha)
                merger = self.root / "gh_merger_auto"
                git(self.root, "clone", str(self.bare), str(merger))
                git(merger, "config", "user.email", "gh@zse.local")
                git(merger, "config", "user.name", "GitHub")
                git(merger, "merge", "--no-ff", "--no-edit", "origin/feat/pr-guards")
                git(merger, "push", "origin", "main")
                # Simulate GitHub Auto-Delete removing remote branch during merge.
                git(merger, "push", "origin", "--delete", "feat/pr-guards")
                return 200, {"merged": True}, {}
            raise AssertionError(f"Unexpected call: {method} {url}")

        with (
            mock.patch.object(zse_sync.ghq, "resolve_github_token", return_value="dummy-token"),
            mock.patch.object(zse_sync.ghq, "github_request", side_effect=fake_gh_autodelete),
        ):
            rc, out, err = run_cli(
                self.main_repo,
                "land", "--branch", "feat/pr-guards", "--owner", "chat-g",
                "--mode", "pr", "--github-owner", "PhilippR00", "--github-repo", "zse", "--json",
            )
        self.assertEqual(rc, 0, msg=out + err)
        res = json.loads(out)
        self.assertTrue(res["landed_on_origin_main"])
        self.assertTrue(res["deleted_remote_branch"])
        # No redundant DELETE API call was needed because fetch --prune already pruned origin/feat/pr-guards.
        self.assertFalse(any(m == "DELETE" for m, _ in api_calls))

    def test_status_corrupt_lock_pid_alive_and_linked_worktree_invocation(self) -> None:
        ctx = zse_sync.RepoContext(self.main_repo)

        # Fresh 0-byte lock file (<= 5s) must NOT be treated as corrupt/stale.
        ctx.lock_file.write_bytes(b"")
        st_fresh = zse_sync.read_lock_status(ctx)
        self.assertTrue(st_fresh["locked"])
        self.assertFalse(st_fresh["corrupt"])
        self.assertFalse(st_fresh["stale"])

        # Corrupt JSON lock file must be reported cleanly in `status` without 'None' / None min.
        ctx.lock_file.write_text("{corrupt", encoding="utf-8")
        rc, out, err = run_cli(self.main_repo, "status", "--no-fetch")
        self.assertEqual(rc, 0, msg=out + err)
        self.assertIn("Unity-Lock: KORRUPT", out)
        self.assertIn("[CORRUPT/STALE]", out)
        self.assertNotIn("None min", out)
        ctx.lock_file.unlink()

        # is_pid_alive: current PID is alive; dead PID is False; Windows ERROR_ACCESS_DENIED (5) is True.
        self.assertTrue(zse_sync.is_pid_alive(os.getpid()))
        self.assertIsNone(zse_sync.is_pid_alive(0))
        if sys.platform == "win32":
            fake_k32 = mock.MagicMock()
            fake_k32.OpenProcess.return_value = 0
            with (
                mock.patch.object(zse_sync.ctypes, "WinDLL", return_value=fake_k32),
                mock.patch.object(zse_sync.ctypes, "get_last_error", return_value=5),
            ):
                self.assertTrue(zse_sync.is_pid_alive(4))

        # Running zse_sync from inside a linked worktree resolves main_root & branch cleanly.
        rc, out, err = run_cli(
            self.main_repo,
            "start", "--type", "bugs", "--name", "from-wt",
            "--scope", "core", "--worktree-root", str(self.wt_root),
        )
        self.assertEqual(rc, 0, msg=out + err)
        wt = self.wt_root / "bugs-from-wt"

        rc, out, err = run_cli(wt, "status", "--no-fetch", "--json")
        self.assertEqual(rc, 0, msg=out + err)
        st = json.loads(out)
        self.assertEqual(Path(st["main_root"]).resolve(), self.main_repo.resolve())

        # overlap without --branch inside linked worktree auto-detects fix/from-wt.
        rc, out, err = run_cli(wt, "overlap", "--no-fetch", "--json")
        self.assertEqual(rc, 0, msg=out + err)
        self.assertEqual(json.loads(out)["branch"], "fix/from-wt")

        # overlap without --branch outside any git repo fails cleanly with SyncError.
        non_git = self.root / "not_a_repo"
        non_git.mkdir()
        rc, out, err = run_cli(non_git, "overlap", "--no-fetch")
        self.assertEqual(rc, zse_sync.EXIT_ERROR)
        self.assertIn("--branch", err)


if __name__ == "__main__":
    unittest.main()
