#!/usr/bin/env python3
"""
ZSE Alpha GitHub Bug Queue CLI (Token-Minimal Agent Helper).

Zero external dependencies (Python 3 stdlib only). Designed so AI agents can:
  1. triage          Fetch open GitHub issues + local screenshots (from origin/alpha-bug-reports)
                     into Temp/BugTriage/ and print a compact triage table (~1 line/issue).
  2. show <nums...>  Print a deduplicated, token-lean digest for only the selected issues
                     plus local screenshot/snapshot paths.
  3. close           Comment on and close fixed (or duplicate) GitHub issues individually
                     or via a single --batch JSON file.
  4. purge-artifacts Remove tickets/<ticketId>/ folders belonging to CLOSED (or orphaned)
                     issues from the alpha-bug-reports branch in ONE atomic commit via the
                     GitHub Git Data API (0 MB disk checkout, never touches main).
  5. status          Verify open issue count, remaining tickets/ on alpha-bug-reports,
                     and optionally wipe Temp/BugTriage/ (--clean-temp).

Token resolution order (never prints tokens):
  1. Process env: ZSE_GITHUB_TOKEN, ZSE_BUG_REPORT_TOKEN, GITHUB_TOKEN
  2. Windows User env (HKCU\\Environment): ZSE_GITHUB_TOKEN, ZSE_BUG_REPORT_TOKEN
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path
from typing import Any

DEFAULT_OWNER = "PhilippR00"
DEFAULT_REPO = "zse"
DEFAULT_BRANCH = "alpha-bug-reports"
API_BASE = "https://api.github.com"
API_VERSION = "2022-11-28"
USER_AGENT = "ZSE-BugQueueCLI/1.0"

REPO_ROOT = Path(__file__).resolve().parents[2]
TRIAGE_DIR = REPO_ROOT / "Temp" / "BugTriage"
ISSUES_DIR = TRIAGE_DIR / "issues"
SHOTS_DIR = TRIAGE_DIR / "screenshots"
SNAPS_DIR = TRIAGE_DIR / "snapshots"
INDEX_PATH = TRIAGE_DIR / "index.json"


# ---------------------------------------------------------------------------
# Token & HTTP Helpers (never log or print tokens)
# ---------------------------------------------------------------------------

def resolve_github_token(explicit_token: str = "") -> str:
    if explicit_token and explicit_token.strip():
        return explicit_token.strip()

    for env_name in ("ZSE_GITHUB_TOKEN", "ZSE_BUG_REPORT_TOKEN", "GITHUB_TOKEN"):
        val = os.environ.get(env_name, "").strip()
        if val:
            return val

    if sys.platform == "win32":
        try:
            import winreg  # type: ignore[import-not-found]
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as key:
                for env_name in ("ZSE_GITHUB_TOKEN", "ZSE_BUG_REPORT_TOKEN", "GITHUB_TOKEN"):
                    try:
                        val, _ = winreg.QueryValueEx(key, env_name)
                        if isinstance(val, str) and val.strip():
                            return val.strip()
                    except FileNotFoundError:
                        continue
        except OSError:
            pass

    return ""


def github_request(
    method: str,
    url: str,
    token: str = "",
    payload: dict[str, Any] | None = None,
    timeout: int = 30,
) -> tuple[int, Any, dict[str, str]]:
    headers = {
        "Accept": "application/vnd.github+json",
        "X-GitHub-Api-Version": API_VERSION,
        "User-Agent": USER_AGENT,
    }
    if token:
        headers["Authorization"] = f"Bearer {token}"

    data: bytes | None = None
    if payload is not None:
        data = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        headers["Content-Type"] = "application/json; charset=utf-8"

    req = urllib.request.Request(url, data=data, headers=headers, method=method.upper())
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            raw = resp.read()
            resp_headers = {k.lower(): v for k, v in resp.headers.items()}
            if not raw:
                return resp.status, None, resp_headers
            return resp.status, json.loads(raw.decode("utf-8")), resp_headers
    except urllib.error.HTTPError as exc:
        body_text = ""
        try:
            body_text = exc.read().decode("utf-8", errors="replace")
        except Exception:
            pass
        detail = body_text[:400].strip()
        raise RuntimeError(f"GitHub API {method} {url} -> HTTP {exc.code}: {detail}") from exc


def fetch_open_issues(owner: str, repo: str, token: str = "") -> list[dict[str, Any]]:
    """Fetch all open non-PR issues via paginated GitHub REST API."""
    results: list[dict[str, Any]] = []
    page = 1
    while True:
        url = (
            f"{API_BASE}/repos/{urllib.parse.quote(owner)}/{urllib.parse.quote(repo)}"
            f"/issues?state=open&per_page=100&page={page}&sort=created&direction=asc"
        )
        _, data, _ = github_request("GET", url, token=token)
        if not isinstance(data, list) or not data:
            break
        for item in data:
            if isinstance(item, dict) and "pull_request" not in item:
                results.append(item)
        if len(data) < 100:
            break
        page += 1
    return results


# ---------------------------------------------------------------------------
# Issue Body Parsing & Log Deduplication
# ---------------------------------------------------------------------------

_RE_TABLE_FIELD = re.compile(r"^\|\s*\*\*([^*]+)\*\*\s*\|\s*(.*?)\s*\|$", re.MULTILINE)
_RE_PLAIN_ROW = re.compile(r"^\|\s*([^|]+?)\s*\|\s*(.*?)\s*\|$", re.MULTILINE)
_RE_SHOT_PATH = re.compile(r"\*\*Repo-Pfad \(Screenshot\):\*\*\s*`([^`]+)`")
_RE_SNAP_PATH = re.compile(r"\*\*Repo-Pfad \(Full Snapshot JSON\):\*\*\s*`([^`]+)`")
_RE_SHOT_URL = re.compile(r"!\[Screenshot\]\((https?://[^)\s]+)\)")
_RE_LOG_BLOCK = re.compile(r"<details>\s*<summary>([^<]*)</summary>\s*```text\s*(.*?)\s*```\s*</details>", re.DOTALL)
_RE_LOG_LINE = re.compile(r"^\[([^\]]+)\]\s+\[([^\]]+)\]\s+(.*)$")


def _strip_ticks(val: str) -> str:
    return val.replace("`", "").strip()


def _clean_short_title(title: str) -> str:
    t = re.sub(r"^\[Alpha\]\[[^\]]+\]\s*", "", title.strip())
    t = re.sub(r"\s*\([^()]*\)\s*$", "", t)
    return t.strip()


def build_triage_summary(title: str, description: str, max_len: int = 95) -> str:
    clean_title = _clean_short_title(title)
    desc = " ".join((description or "").split())
    if desc == "_(Keine Beschreibung eingegeben)_":
        desc = ""

    if not desc:
        summary = clean_title or "(ohne Text)"
    elif not clean_title:
        summary = desc
    else:
        # Auto-generated titles are prefixes of description (possibly ending with "...")
        prefix_check = clean_title.rstrip(".").strip().lower()
        if prefix_check and desc.lower().startswith(prefix_check[:30]):
            summary = desc
        else:
            summary = f"{clean_title} — {desc}"

    if len(summary) > max_len:
        summary = summary[: max_len - 3].rstrip() + "..."
    return summary


def extract_description(body: str) -> str:
    """Extract the user-written Beschreibung section cleanly."""
    if not body:
        return ""
    m = re.search(r"##\s*Beschreibung\s*\n+(.*?)(?:\n\|\s*Feld\s*\||\n##\s|\Z)", body, re.DOTALL)
    if m:
        return m.group(1).strip()
    return body.strip()[:600]


def deduplicate_logs(log_text: str, max_unique: int = 12) -> list[str]:
    """Collapse repeated identical log lines (e.g. x20 NavMesh warnings) to save tokens."""
    if not log_text or "(Keine gepufferten Logs vorhanden)" in log_text:
        return []

    counts: dict[tuple[str, str], int] = {}
    order: list[tuple[str, str]] = []
    stacks: dict[tuple[str, str], str] = {}

    last_key: tuple[str, str] | None = None
    for raw_line in log_text.splitlines():
        line = raw_line.rstrip()
        if not line:
            continue
        if line.startswith("    at ") and last_key is not None:
            if last_key not in stacks:
                stacks[last_key] = line.strip()
            continue
        m = _RE_LOG_LINE.match(line)
        if m:
            level = m.group(2).strip()
            msg = m.group(3).strip()
        else:
            level = "Log"
            msg = line.strip()
        key = (level, msg)
        if key not in counts:
            counts[key] = 0
            order.append(key)
        counts[key] += 1
        last_key = key

    # Prioritize Error/Exception/Assert before Warning before Log
    def _rank(item: tuple[str, str]) -> int:
        lvl = item[0].lower()
        if "error" in lvl or "exception" in lvl or "assert" in lvl:
            return 0
        if "warn" in lvl:
            return 1
        return 2

    ranked = sorted(order, key=_rank)
    out: list[str] = []
    for key in ranked[:max_unique]:
        lvl, msg = key
        cnt = counts[key]
        prefix = f"[{lvl}]" + (f" (x{cnt})" if cnt > 1 else "")
        line = f"{prefix} {msg}"
        if key in stacks:
            line += f" | {stacks[key]}"
        out.append(line)
    return out


def parse_issue(issue: dict[str, Any]) -> dict[str, Any]:
    num = int(issue.get("number", 0))
    title = str(issue.get("title", "")).strip()
    body = str(issue.get("body") or "")
    labels = [str(l.get("name", "")) for l in (issue.get("labels") or []) if isinstance(l, dict)]

    meta: dict[str, str] = {}
    for m in _RE_TABLE_FIELD.finditer(body):
        meta[m.group(1).strip()] = _strip_ticks(m.group(2))

    # Extract key snapshot parameters without dumping noise
    interesting_keys = {
        "Auflösung / Modus",
        "FPS / TimeScale / Uptime",
        "Aktive Modals / Cursor",
        "Profil / Ökonomie",
        "Sektor / Tageszeit",
        "Bunker-Ausbau",
        "Spieler-Position & Blick",
        "Vitals",
        "Survival & Infektion",
        "Waffe & Lärm",
        "Licht & Inventar",
        "Welt-Entitäten",
        "Aktiver Toast",
        "Session / Rolle",
        "Lobby-Status",
    }
    telemetry: dict[str, str] = {}
    for m in _RE_PLAIN_ROW.finditer(body):
        k = m.group(1).strip()
        if k in interesting_keys:
            telemetry[k] = m.group(2).strip()

    shot_match = _RE_SHOT_PATH.search(body)
    snap_match = _RE_SNAP_PATH.search(body)
    shot_url_match = _RE_SHOT_URL.search(body)

    ticket_id = meta.get("Ticket-ID", "")
    if not ticket_id and shot_match:
        parts = shot_match.group(1).split("/")
        if len(parts) >= 2 and parts[0] == "tickets":
            ticket_id = parts[1]

    # Severity & Area from labels or table
    severity = meta.get("Priorität", "")
    area = meta.get("Kategorie", "")
    for lab in labels:
        if lab.startswith("severity:") and not severity:
            severity = lab.split(":", 1)[1]
        elif lab.startswith("area:") and not area:
            area = lab.split(":", 1)[1]

    scene_phase = meta.get("Szene / Phase", "")
    scene = scene_phase.split("·")[0].strip().strip("`") if scene_phase else ""
    if not scene:
        m_sc = re.search(r"\(([^()]+)\)\s*$", title)
        if m_sc:
            scene = m_sc.group(1).strip()

    log_summary = ""
    dedup_logs: list[str] = []
    m_log = _RE_LOG_BLOCK.search(body)
    if m_log:
        log_summary = m_log.group(1).strip()
        dedup_logs = deduplicate_logs(m_log.group(2))

    return {
        "number": num,
        "title": title,
        "html_url": str(issue.get("html_url", "")),
        "created_at": str(issue.get("created_at", "")),
        "labels": labels,
        "ticket_id": ticket_id,
        "area": area or "Sonstiges",
        "severity": severity or "Mittel",
        "reporter": meta.get("Melder", ""),
        "build": meta.get("Build / Engine", ""),
        "scene_phase": scene_phase,
        "scene": scene or "?",
        "description": extract_description(body),
        "screenshot_repo_path": shot_match.group(1) if shot_match else "",
        "screenshot_url": shot_url_match.group(1) if shot_url_match else "",
        "snapshot_repo_path": snap_match.group(1) if snap_match else "",
        "telemetry": telemetry,
        "log_summary": log_summary,
        "dedup_logs": dedup_logs,
    }


# ---------------------------------------------------------------------------
# Git / Artifact Helpers
# ---------------------------------------------------------------------------

def run_git(args: list[str], check: bool = False) -> subprocess.CompletedProcess[bytes]:
    return subprocess.run(
        ["git", "-C", str(REPO_ROOT), *args],
        capture_output=True,
        check=check,
    )


def fetch_artifacts_branch(branch: str) -> bool:
    res = run_git(["fetch", "origin", branch])
    return res.returncode == 0


def list_local_remote_tickets(branch: str) -> dict[str, list[str]]:
    """Return {ticket_id: [repo_paths...]} from local origin/<branch> ref."""
    res = run_git(["ls-tree", "-r", "--name-only", f"origin/{branch}", "tickets/"])
    tickets: dict[str, list[str]] = {}
    if res.returncode != 0:
        return tickets
    for raw in res.stdout.decode("utf-8", errors="replace").splitlines():
        path = raw.strip()
        parts = path.split("/")
        if len(parts) >= 3 and parts[0] == "tickets":
            tid = parts[1]
            tickets.setdefault(tid, []).append(path)
    return tickets


def extract_artifact_from_git(branch: str, repo_path: str, dest: Path) -> bool:
    if not repo_path:
        return False
    res = run_git(["show", f"origin/{branch}:{repo_path}"])
    if res.returncode != 0 or not res.stdout:
        return False
    dest.parent.mkdir(parents=True, exist_ok=True)
    dest.write_bytes(res.stdout)
    return True


def download_binary_fallback(url: str, dest: Path, token: str = "") -> bool:
    if not url:
        return False
    headers = {"User-Agent": USER_AGENT}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    req = urllib.request.Request(url, headers=headers, method="GET")
    try:
        with urllib.request.urlopen(req, timeout=30) as resp:
            data = resp.read()
            if data:
                dest.parent.mkdir(parents=True, exist_ok=True)
                dest.write_bytes(data)
                return True
    except Exception:
        return False
    return False


def format_issue_digest(parsed: dict[str, Any], shot_local: Path | None, snap_local: Path | None) -> str:
    lines: list[str] = [
        f"=== Issue #{parsed['number']} [{parsed['severity']} | {parsed['area']} | {parsed['scene']}] ===",
        f"Titel: {parsed['title']}",
        f"Ticket-ID: {parsed['ticket_id'] or '—'} | Szene/Phase: {parsed['scene_phase'] or parsed['scene']} | Build: {parsed['build'] or '—'}",
        f"URL: {parsed['html_url']}",
        "",
        "Beschreibung:",
        parsed["description"] or "(leer)",
    ]

    if parsed["telemetry"]:
        lines.append("")
        lines.append("Snapshot-Kernwerte:")
        for k, v in parsed["telemetry"].items():
            # Skip Solo Co-op noise when Co-op is False
            if k in ("Session / Rolle", "Lobby-Status") and "Co-op `False`" in parsed["telemetry"].get("Session / Rolle", ""):
                continue
            lines.append(f"  - {k}: {v}")

    if parsed["dedup_logs"]:
        lines.append("")
        lines.append(f"Logs ({parsed['log_summary']} — dedupliziert):")
        for entry in parsed["dedup_logs"]:
            lines.append(f"  - {entry}")

    lines.append("")
    lines.append(f"Screenshot (lokal): {shot_local if (shot_local and shot_local.exists()) else 'nicht vorhanden'}")
    if snap_local and snap_local.exists():
        lines.append(f"Full-Snapshot JSON (nur bei Bedarf lesen): {snap_local}")
    return "\n".join(lines) + "\n"


# ---------------------------------------------------------------------------
# Subcommands
# ---------------------------------------------------------------------------

def cmd_triage(args: argparse.Namespace) -> int:
    token = resolve_github_token(args.token)
    fetched = fetch_artifacts_branch(args.branch)
    issues_raw = fetch_open_issues(args.owner, args.repo, token=token)

    ISSUES_DIR.mkdir(parents=True, exist_ok=True)
    SHOTS_DIR.mkdir(parents=True, exist_ok=True)
    SNAPS_DIR.mkdir(parents=True, exist_ok=True)

    parsed_list = [parse_issue(i) for i in issues_raw]
    open_ticket_ids: set[str] = set()

    for p in parsed_list:
        num = p["number"]
        if p["ticket_id"]:
            open_ticket_ids.add(p["ticket_id"])

        shot_dest = SHOTS_DIR / f"{num}.jpg"
        snap_dest = SNAPS_DIR / f"{num}.json"

        has_shot = False
        if p["screenshot_repo_path"]:
            has_shot = extract_artifact_from_git(args.branch, p["screenshot_repo_path"], shot_dest)
            if not has_shot and p["screenshot_url"]:
                has_shot = download_binary_fallback(p["screenshot_url"], shot_dest, token=token)

        has_snap = False
        if p["snapshot_repo_path"]:
            has_snap = extract_artifact_from_git(args.branch, p["snapshot_repo_path"], snap_dest)

        p["local_screenshot"] = str(shot_dest) if has_shot else ""
        p["local_snapshot"] = str(snap_dest) if has_snap else ""

        digest = format_issue_digest(p, shot_dest if has_shot else None, snap_dest if has_snap else None)
        (ISSUES_DIR / f"{num}.md").write_text(digest, encoding="utf-8")

    INDEX_PATH.write_text(json.dumps(parsed_list, ensure_ascii=False, indent=2), encoding="utf-8")

    remote_tickets = list_local_remote_tickets(args.branch) if fetched else {}
    orphaned = sorted(tid for tid in remote_tickets if tid not in open_ticket_ids)

    print(f"ZSE GitHub Bug-Queue ({args.owner}/{args.repo}) | Offen: {len(parsed_list)} | Branch '{args.branch}' Tickets: {len(remote_tickets)} (davon verwaist/geschlossen: {len(orphaned)})")
    if not parsed_list:
        print("Keine offenen GitHub-Issues vorhanden.")
        if orphaned:
            print(f"Hinweis: {len(orphaned)} alte Ticket-Ordner auf '{args.branch}' koennen mit 'purge-artifacts' bereinigt werden.")
        return 0

    print("")
    print("| # | Prio | Bereich | Szene | Shot | Kurzfassung |")
    print("|---|---|---|---|---|---|")
    for p in parsed_list:
        first_line = build_triage_summary(p["title"], p["description"])
        shot_mark = "ja" if p["local_screenshot"] else "nein"
        print(f"| #{p['number']} | {p['severity']} | {p['area']} | {p['scene']} | {shot_mark} | {first_line} |")

    print("")
    print(f"Details & Screenshots lokal unter: {TRIAGE_DIR}")
    print("Naechster Schritt: Issues nach Domaene clustern, dann pro Block 'python Tools/Bugs/github_bug_queue.py show <nr1> <nr2> ...' ausfuehren.")
    return 0


def cmd_show(args: argparse.Namespace) -> int:
    if not INDEX_PATH.exists():
        print("Kein lokaler Triage-Cache gefunden — fuehre zuerst 'triage' aus.", file=sys.stderr)
        return 1

    index = json.loads(INDEX_PATH.read_text(encoding="utf-8"))
    by_num = {int(item["number"]): item for item in index}

    requested: list[int] = []
    for raw in args.numbers:
        for part in str(raw).replace("#", "").split(","):
            part = part.strip()
            if part:
                requested.append(int(part))

    missing = [n for n in requested if n not in by_num]
    if missing:
        print(f"Warnung: Issue(s) nicht im Cache: {missing}", file=sys.stderr)

    for n in requested:
        md_path = ISSUES_DIR / f"{n}.md"
        if md_path.exists():
            print(md_path.read_text(encoding="utf-8").rstrip())
            print("")
    return 0


def _close_single_issue(
    owner: str,
    repo: str,
    token: str,
    issue_num: int,
    comment_body: str,
    state_reason: str = "completed",
    dry_run: bool = False,
) -> None:
    base = f"{API_BASE}/repos/{urllib.parse.quote(owner)}/{urllib.parse.quote(repo)}/issues/{issue_num}"
    if dry_run:
        print(f"[DRY-RUN] Close #{issue_num} ({state_reason}): {comment_body.splitlines()[0]}")
        return

    github_request("POST", f"{base}/comments", token=token, payload={"body": comment_body})
    github_request("PATCH", base, token=token, payload={"state": "closed", "state_reason": state_reason})
    print(f"Closed #{issue_num} ({state_reason})")


def _build_close_comment(commit: str, note: str, tests: str = "", reason: str = "completed") -> str:
    if reason == "not_planned":
        return f"Geschlossen (nicht umgesetzt / Duplikat): {note}".strip()
    parts = ["Behoben im ZSE-Bugfix-Pass."]
    if commit:
        parts.append(f"- **Commit:** `{commit}`")
    if note:
        parts.append(f"- **Fix:** {note}")
    if tests:
        parts.append(f"- **Verifikation:** {tests}")
    return "\n".join(parts)


def cmd_close(args: argparse.Namespace) -> int:
    token = resolve_github_token(args.token)
    if not args.dry_run and not token:
        print("Fehler: Kein GitHub-Token gefunden (ZSE_GITHUB_TOKEN / ZSE_BUG_REPORT_TOKEN).", file=sys.stderr)
        return 1

    entries: list[dict[str, Any]] = []
    if args.batch:
        batch_data = json.loads(Path(args.batch).read_text(encoding="utf-8"))
        if not isinstance(batch_data, list):
            print("Fehler: --batch JSON muss eine Liste von Objekten sein.", file=sys.stderr)
            return 1
        entries = batch_data
    else:
        nums: list[int] = []
        for raw in (args.issues or "").split(","):
            raw = raw.strip().lstrip("#")
            if raw:
                nums.append(int(raw))
        if not nums:
            print("Fehler: Entweder --issues <1,2,3> oder --batch <file.json> angeben.", file=sys.stderr)
            return 1
        for n in nums:
            entries.append({
                "issue": n,
                "commit": args.commit or "",
                "note": args.note or "",
                "tests": args.tests or "",
                "reason": args.reason,
            })

    for item in entries:
        issue_num = int(item["issue"])
        reason = str(item.get("reason") or "completed")
        if reason not in ("completed", "not_planned"):
            reason = "completed"
        comment = str(item.get("comment") or "").strip()
        if not comment:
            comment = _build_close_comment(
                str(item.get("commit") or ""),
                str(item.get("note") or ""),
                str(item.get("tests") or ""),
                reason=reason,
            )
        _close_single_issue(
            args.owner,
            args.repo,
            token,
            issue_num,
            comment,
            state_reason=reason,
            dry_run=args.dry_run,
        )
    return 0


def compute_artifacts_to_purge(
    tickets_tree_entries: list[dict[str, Any]],
    open_ticket_ids: set[str],
) -> tuple[list[str], list[str]]:
    """
    Given recursive entries under the 'tickets' tree (paths relative to 'tickets/', e.g. '<id>/screenshot.jpg'),
    return (full_blob_paths_to_delete, sorted_ticket_ids_to_delete) excluding any open_ticket_ids.
    """
    delete_paths: list[str] = []
    delete_tids: set[str] = set()
    for entry in tickets_tree_entries:
        if entry.get("type") != "blob":
            continue
        rel_path = str(entry.get("path", "")).strip("/")
        if not rel_path:
            continue
        tid = rel_path.split("/", 1)[0]
        if tid in open_ticket_ids:
            continue
        delete_paths.append(f"tickets/{rel_path}")
        delete_tids.add(tid)
    return sorted(delete_paths), sorted(delete_tids)


def cmd_purge_artifacts(args: argparse.Namespace) -> int:
    token = resolve_github_token(args.token)
    if not args.dry_run and not token:
        print("Fehler: Kein GitHub-Token gefunden (ZSE_GITHUB_TOKEN / ZSE_BUG_REPORT_TOKEN).", file=sys.stderr)
        return 1

    # Always check LIVE open issues so we NEVER delete artifacts of an open issue
    open_issues = [parse_issue(i) for i in fetch_open_issues(args.owner, args.repo, token=token)]
    open_ticket_ids = {p["ticket_id"] for p in open_issues if p["ticket_id"]}

    repo_api = f"{API_BASE}/repos/{urllib.parse.quote(args.owner)}/{urllib.parse.quote(args.repo)}"
    ref_path = urllib.parse.quote(args.branch, safe="/")

    try:
        _, ref_data, _ = github_request("GET", f"{repo_api}/git/ref/heads/{ref_path}", token=token)
    except RuntimeError as exc:
        if "HTTP 404" in str(exc):
            print(f"Branch '{args.branch}' existiert nicht — nichts zu bereinigen.")
            return 0
        raise

    head_sha = str(ref_data["object"]["sha"])
    _, commit_data, _ = github_request("GET", f"{repo_api}/git/commits/{head_sha}", token=token)
    base_tree_sha = str(commit_data["tree"]["sha"])

    # Non-recursive root tree lookup to avoid GitHub recursive truncation on large Unity repos
    _, root_tree, _ = github_request("GET", f"{repo_api}/git/trees/{base_tree_sha}", token=token)
    tickets_entry = next(
        (e for e in (root_tree.get("tree") or []) if e.get("path") == "tickets" and e.get("type") == "tree"),
        None,
    )
    if not tickets_entry:
        print(f"Keine 'tickets/'-Artefakte auf '{args.branch}' vorhanden (bereits leer).")
        return 0

    _, tickets_sub, _ = github_request(
        "GET",
        f"{repo_api}/git/trees/{tickets_entry['sha']}?recursive=1",
        token=token,
    )
    delete_paths, delete_tids = compute_artifacts_to_purge(tickets_sub.get("tree") or [], open_ticket_ids)

    if not delete_paths:
        print(
            f"Nichts zu loeschen auf '{args.branch}' "
            f"(alle vorhandenen Tickets gehoeren zu den {len(open_ticket_ids)} offenen Issues)."
        )
        return 0

    if args.dry_run:
        print(
            f"[DRY-RUN] Wuerde {len(delete_tids)} geschlossene/verwaiste Ticket-Ordner "
            f"({len(delete_paths)} Dateien) auf '{args.branch}' in 1 Commit entfernen; "
            f"{len(open_ticket_ids)} offene Tickets bleiben erhalten."
        )
        for tid in delete_tids:
            print(f"  - tickets/{tid}/")
        return 0

    # Atomic tree update: setting sha=None removes each blob cleanly without checking out Assets/
    tree_updates = [
        {"path": p, "mode": "100644", "type": "blob", "sha": None}
        for p in delete_paths
    ]
    _, new_tree, _ = github_request(
        "POST",
        f"{repo_api}/git/trees",
        token=token,
        payload={"base_tree": base_tree_sha, "tree": tree_updates},
    )
    new_tree_sha = str(new_tree["sha"])

    commit_msg = (
        f"chore(alpha-bugs): purge {len(delete_tids)} resolved ticket artifact bundle(s)"
    )
    _, new_commit, _ = github_request(
        "POST",
        f"{repo_api}/git/commits",
        token=token,
        payload={
            "message": commit_msg,
            "tree": new_tree_sha,
            "parents": [head_sha],
        },
    )
    new_commit_sha = str(new_commit["sha"])

    github_request(
        "PATCH",
        f"{repo_api}/git/refs/heads/{ref_path}",
        token=token,
        payload={"sha": new_commit_sha, "force": False},
    )
    fetch_artifacts_branch(args.branch)

    print(
        f"Bereinigt: {len(delete_tids)} Ticket-Ordner ({len(delete_paths)} Dateien) "
        f"auf '{args.branch}' in Commit {new_commit_sha[:7]} entfernt. "
        f"Verbleibende offene Tickets: {len(open_ticket_ids)}."
    )
    return 0


def cmd_status(args: argparse.Namespace) -> int:
    token = resolve_github_token(args.token)
    if args.clean_temp and TRIAGE_DIR.exists():
        shutil.rmtree(TRIAGE_DIR, ignore_errors=True)

    fetch_artifacts_branch(args.branch)
    open_issues = fetch_open_issues(args.owner, args.repo, token=token)
    remote_tickets = list_local_remote_tickets(args.branch)

    print(
        f"GitHub-Queue Status ({args.owner}/{args.repo}): "
        f"Open Issues = {len(open_issues)} | "
        f"Tickets auf '{args.branch}' = {len(remote_tickets)} | "
        f"Temp/BugTriage vorhanden = {TRIAGE_DIR.exists()}"
    )
    if open_issues:
        for i in open_issues:
            print(f"  - Offen: #{i['number']} {i['title']}")
    return 0


# ---------------------------------------------------------------------------
# CLI Entrypoint
# ---------------------------------------------------------------------------

def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(description="ZSE GitHub Alpha Bug Queue Helper")
    p.add_argument("--owner", default=DEFAULT_OWNER)
    p.add_argument("--repo", default=DEFAULT_REPO)
    p.add_argument("--branch", default=DEFAULT_BRANCH)
    p.add_argument("--token", default="", help="Optional GitHub PAT (default: env ZSE_GITHUB_TOKEN)")

    sub = p.add_subparsers(dest="command", required=True)

    sub.add_parser("triage", help="Fetch open issues & screenshots, print compact triage table")

    p_show = sub.add_parser("show", help="Print token-lean digest for specific issue numbers")
    p_show.add_argument("numbers", nargs="+", help="Issue numbers (e.g. 1 8 9 or 1,8,9)")

    p_close = sub.add_parser("close", help="Comment on and close resolved GitHub issues")
    p_close.add_argument("--issues", default="", help="Comma-separated issue numbers (e.g. 1,8)")
    p_close.add_argument("--commit", default="", help="Commit SHA on main")
    p_close.add_argument("--note", default="", help="Concise fix summary")
    p_close.add_argument("--tests", default="", help="Test/verification summary")
    p_close.add_argument("--reason", choices=("completed", "not_planned"), default="completed")
    p_close.add_argument("--batch", default="", help="JSON file with list of {issue, commit, note, tests, reason}")
    p_close.add_argument("--dry-run", action="store_true")

    p_purge = sub.add_parser("purge-artifacts", help="Delete closed ticket folders from alpha-bug-reports in 1 commit")
    p_purge.add_argument("--dry-run", action="store_true")

    p_status = sub.add_parser("status", help="Check remaining open issues & artifact count")
    p_status.add_argument("--clean-temp", action="store_true", help="Remove Temp/BugTriage/")

    return p


def main(argv: list[str] | None = None) -> int:
    if hasattr(sys.stdout, "reconfigure"):
        try:
            sys.stdout.reconfigure(encoding="utf-8", errors="replace")
            sys.stderr.reconfigure(encoding="utf-8", errors="replace")
        except Exception:
            pass
    parser = build_parser()
    args = parser.parse_args(argv)
    if args.command == "triage":
        return cmd_triage(args)
    if args.command == "show":
        return cmd_show(args)
    if args.command == "close":
        return cmd_close(args)
    if args.command == "purge-artifacts":
        return cmd_purge_artifacts(args)
    if args.command == "status":
        return cmd_status(args)
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
