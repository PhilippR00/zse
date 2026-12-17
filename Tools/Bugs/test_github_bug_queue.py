#!/usr/bin/env python3
"""Unit tests for Tools/Bugs/github_bug_queue.py (offline, mocked HTTP/Git)."""

from __future__ import annotations

import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))
import github_bug_queue as q  # noqa: E402


SAMPLE_BODY = """## Beschreibung

Waffenmods wandern beim Waffenwechsel mit.
Das darf nicht passieren.

| Feld | Wert |
|---|---|
| **Ticket-ID** | `zse-20261217-130526-24b2e3` |
| **Kategorie** | `Gameplay` |
| **Priorität** | `Hoch` |
| **Melder** | `Philipp` |
| **Build / Engine** | `v0.4.0` · Unity `6000.7.0f1` · `WindowsPlayer` |
| **Szene / Phase** | `Map02_Altstadt` · `InRaid` (Raid) |

## Screenshot

![Screenshot](https://github.com/PhilippR00/zse/blob/alpha-bug-reports/tickets/zse-20261217-130526-24b2e3/screenshot.jpg?raw=true)

- **Repo-Pfad (Screenshot):** `tickets/zse-20261217-130526-24b2e3/screenshot.jpg` (Repo: `PhilippR00/zse`, Branch: `alpha-bug-reports`)
- **Repo-Pfad (Full Snapshot JSON):** `tickets/zse-20261217-130526-24b2e3/snapshot.json` ([Raw JSON](https://github.com/PhilippR00/zse/blob/alpha-bug-reports/tickets/zse-20261217-130526-24b2e3/snapshot.json?raw=true))

## Game Snapshot (Zahlen & Fakten)

| Parameter | Wert |
|---|---|
| Spieler-Position & Blick | `(118.74, 9.31, 305.93)` · Yaw `265.2°` |
| Waffe & Lärm | Slot `Firearm` · `9mm MP` (`gun_smg_9mm`) · Mods `Optic` |
| Session / Rolle | Co-op `False` · Host `True` |
| Lobby-Status | `Solo-Modus aktiv.` |

<details>
<summary>Unity-Logs (letzte 25 Einträge · gesamt 37 Logs / 36 Warnings / 1 Errors)</summary>

```text
[12:56:25.647] [Warning] Failed to create agent because there is no valid NavMesh
[12:56:25.648] [Warning] Failed to create agent because there is no valid NavMesh
[12:56:25.649] [Warning] Failed to create agent because there is no valid NavMesh
[12:56:26.000] [Error] NullReferenceException: Object reference not set
    at ZSE.Game.Runtime.PlayerCombatBridge.Equip()
[12:56:26.100] [Log] Minor info message
```

</details>
"""


class GitHubBugQueueTests(unittest.TestCase):
    def test_parse_issue_extracts_metadata_and_deduplicates_logs(self) -> None:
        raw = {
            "number": 18,
            "title": "[Alpha][Gameplay] Waffenmods (Map02_Altstadt)",
            "html_url": "https://github.com/PhilippR00/zse/issues/18",
            "created_at": "2026-12-17T13:05:26Z",
            "labels": [{"name": "bug"}, {"name": "alpha-report"}],
            "body": SAMPLE_BODY,
        }
        parsed = q.parse_issue(raw)
        self.assertEqual(parsed["number"], 18)
        self.assertEqual(parsed["ticket_id"], "zse-20261217-130526-24b2e3")
        self.assertEqual(parsed["area"], "Gameplay")
        self.assertEqual(parsed["severity"], "Hoch")
        self.assertEqual(parsed["scene"], "Map02_Altstadt")
        self.assertIn("Waffenmods wandern", parsed["description"])
        self.assertEqual(
            parsed["screenshot_repo_path"],
            "tickets/zse-20261217-130526-24b2e3/screenshot.jpg",
        )
        # Error must be ranked first, repeated warnings collapsed to (x3)
        self.assertEqual(len(parsed["dedup_logs"]), 3)
        self.assertTrue(parsed["dedup_logs"][0].startswith("[Error] NullReferenceException"))
        self.assertIn("at ZSE.Game.Runtime.PlayerCombatBridge.Equip()", parsed["dedup_logs"][0])
        self.assertIn("[Warning] (x3) Failed to create agent", parsed["dedup_logs"][1])

    def test_triage_summary_keeps_distinct_title_and_handles_empty_description(self) -> None:
        self.assertEqual(
            q.build_triage_summary("[Alpha][Grafik / Map] Schatten der Modelle (Map01)", "Verbessern."),
            "Schatten der Modelle — Verbessern.",
        )
        self.assertEqual(
            q.build_triage_summary("[Alpha][Grafik / Map] Hand li. Position (Map01)", "_(Keine Beschreibung eingegeben)_"),
            "Hand li. Position",
        )
        self.assertEqual(
            q.build_triage_summary("[Alpha][UI] Diese MP9 habe ich aufgehoben... (Map02)", "Diese MP9 habe ich aufgehoben und die Mods wanderten mit."),
            "Diese MP9 habe ich aufgehoben und die Mods wanderten mit.",
        )

    def test_format_issue_digest_omits_solo_coop_noise(self) -> None:
        parsed = q.parse_issue({"number": 18, "title": "Test", "body": SAMPLE_BODY})
        digest = q.format_issue_digest(parsed, None, None)
        self.assertIn("Spieler-Position & Blick", digest)
        self.assertIn("Waffe & Lärm", digest)
        self.assertNotIn("Solo-Modus aktiv", digest)

    def test_compute_artifacts_to_purge_preserves_open_tickets(self) -> None:
        tree_entries = [
            {"path": "zse-open-1", "type": "tree"},
            {"path": "zse-open-1/screenshot.jpg", "type": "blob"},
            {"path": "zse-open-1/snapshot.json", "type": "blob"},
            {"path": "zse-closed-1/screenshot.jpg", "type": "blob"},
            {"path": "zse-closed-1/snapshot.json", "type": "blob"},
            {"path": "zse-orphan-2/screenshot.jpg", "type": "blob"},
        ]
        paths, tids = q.compute_artifacts_to_purge(tree_entries, {"zse-open-1"})
        self.assertEqual(tids, ["zse-closed-1", "zse-orphan-2"])
        self.assertEqual(
            paths,
            [
                "tickets/zse-closed-1/screenshot.jpg",
                "tickets/zse-closed-1/snapshot.json",
                "tickets/zse-orphan-2/screenshot.jpg",
            ],
        )

    def test_batch_close_sends_comment_and_patch(self) -> None:
        calls: list[tuple[str, str, dict | None]] = []

        def fake_request(method: str, url: str, token: str = "", payload=None, timeout: int = 30):
            calls.append((method, url, payload))
            return 200, {}, {}

        with tempfile.TemporaryDirectory() as tmp:
            batch_file = Path(tmp) / "batch.json"
            batch_file.write_text(
                json.dumps([
                    {"issue": 1, "commit": "abc1234", "note": "Verkaufte Waffe entfernt", "tests": "440/440"},
                    {"issue": 2, "reason": "not_planned", "note": "Duplikat von #1"},
                ]),
                encoding="utf-8",
            )
            with mock.patch.object(q, "github_request", side_effect=fake_request):
                rc = q.main(["--token", "dummy-tok", "close", "--batch", str(batch_file)])

        self.assertEqual(rc, 0)
        self.assertEqual(len(calls), 4)
        self.assertEqual(calls[0][0], "POST")
        self.assertTrue(calls[0][1].endswith("/issues/1/comments"))
        self.assertEqual(calls[1][0], "PATCH")
        self.assertEqual(calls[1][2], {"state": "closed", "state_reason": "completed"})
        self.assertEqual(calls[3][2], {"state": "closed", "state_reason": "not_planned"})

    def test_purge_artifacts_uses_single_atomic_tree_commit(self) -> None:
        calls: list[tuple[str, str, dict | None]] = []

        def fake_request(method: str, url: str, token: str = "", payload=None, timeout: int = 30):
            calls.append((method, url, payload))
            if url.endswith("/issues?state=open&per_page=100&page=1&sort=created&direction=asc"):
                return 200, [], {}
            if url.endswith("/git/ref/heads/alpha-bug-reports") and method == "GET":
                return 200, {"object": {"sha": "head111"}}, {}
            if url.endswith("/git/refs/heads/alpha-bug-reports") and method == "PATCH":
                return 200, {"object": {"sha": "commit222"}}, {}
            if url.endswith("/git/commits/head111"):
                return 200, {"tree": {"sha": "roottree111"}}, {}
            if url.endswith("/git/trees/roottree111"):
                return 200, {"tree": [{"path": "Assets", "type": "tree", "sha": "a1"}, {"path": "tickets", "type": "tree", "sha": "ttree111"}]}, {}
            if url.endswith("/git/trees/ttree111?recursive=1"):
                return 200, {"tree": [
                    {"path": "zse-old-1/screenshot.jpg", "type": "blob"},
                    {"path": "zse-old-1/snapshot.json", "type": "blob"},
                ]}, {}
            if url.endswith("/git/trees") and method == "POST":
                return 201, {"sha": "newtree222"}, {}
            if url.endswith("/git/commits") and method == "POST":
                return 201, {"sha": "commit222"}, {}
            raise AssertionError(f"Unexpected call: {method} {url}")

        with mock.patch.object(q, "github_request", side_effect=fake_request), \
             mock.patch.object(q, "fetch_artifacts_branch", return_value=True):
            rc = q.main(["--token", "dummy-tok", "purge-artifacts"])

        self.assertEqual(rc, 0)
        post_tree = [c for c in calls if c[0] == "POST" and c[1].endswith("/git/trees")][0]
        self.assertEqual(post_tree[2]["base_tree"], "roottree111")
        self.assertEqual(
            [e["path"] for e in post_tree[2]["tree"]],
            ["tickets/zse-old-1/screenshot.jpg", "tickets/zse-old-1/snapshot.json"],
        )
        self.assertTrue(all(e["sha"] is None for e in post_tree[2]["tree"]))
        patch_ref = [c for c in calls if c[0] == "PATCH" and c[1].endswith("/git/refs/heads/alpha-bug-reports")][0]
        self.assertEqual(patch_ref[2], {"sha": "commit222", "force": False})


if __name__ == "__main__":
    unittest.main()
