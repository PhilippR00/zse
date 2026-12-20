#!/usr/bin/env python3
"""
ZSE Parallel Worktree, Branch, Unity-Gate & GitHub PR Sync CLI.

Zero external dependencies (Python 3 stdlib only). Reuses token resolution and
HTTP helpers from Tools/Bugs/github_bug_queue.py (never prints tokens).

Workflow:
  1. start       Create a dedicated Git branch (fix/* or feat/*) + worktree on
                 M:\\ZSE-Worktrees (configurable), register a scope claim in
                 .git/zse-claims/, and check for overlaps against active work.
  2. status      Show main repo state, Unity lock holder, active worktrees,
                 claims, gate records, and remote fix/* / feat/* branches.
  3. overlap     Compare real git diffs (or declared scopes) across active
                 branches/claims; exit 2 on hard file/scene/builder conflicts.
  4. lock        Acquire the shared atomic Unity/Main mutex (.git/zse-unity.lock,
                 outside Temp/ because `unity close` wipes Temp/).
  5. unlock      Release the Unity/Main mutex (owner-checked unless --force).
  6. gate          Under the Unity lock, merge origin/main + <branch> onto a
                   temporary integrate/<slug> branch in the main checkout.
  7. gate-capture  Under the Unity lock, capture local Unity/scene/asset changes
                   from the main checkout back onto <branch>, push, clean main,
                   and run a fresh gate.
  8. gate-abort    Abort an active gate and switch main checkout back to `main`.
  9. land          Verify zero drift vs. gated SHAs, merge via GitHub PR API
                   (default --mode pr) or fast-forward (--mode ff), confirm the
                   commit is on origin/main, clean up worktree/branch/claim, and
                   release the lock.
  10. cleanup      Safely remove a merged or explicitly abandoned worktree/claim.
"""

from __future__ import annotations

import argparse
import ctypes
import datetime as dt
import json
import os
import re
import sys
import urllib.error
import urllib.parse
from pathlib import Path
from typing import Any
import subprocess

REPO_TOOLS_BUGS = Path(__file__).resolve().parents[1] / "Bugs"
if str(REPO_TOOLS_BUGS) not in sys.path:
    sys.path.insert(0, str(REPO_TOOLS_BUGS))

import github_bug_queue as ghq  # noqa: E402

DEFAULT_OWNER = ghq.DEFAULT_OWNER
DEFAULT_REPO = ghq.DEFAULT_REPO
DEFAULT_WORKTREE_ROOT = Path(r"M:\ZSE-Worktrees")
DEFAULT_STALE_MINUTES = 120

DOMAIN_ALIASES: dict[str, list[str]] = {
    "core": [
        "Assets/_Project/Scripts/Core.Simulation/",
        "Assets/_Project/Data/",
        "Tests.Headless/",
    ],
    "runtime": ["Assets/_Project/Scripts/Game.Runtime/"],
    "coop": ["Assets/_Project/Scripts/Game.Runtime/"],
    "netcode": ["Assets/_Project/Scripts/Game.Runtime/"],
    "ui": ["Assets/_Project/UI/"],
    "blender": ["Tools/Blender/", "Assets/_Project/Art/"],
    "assets": ["Tools/Blender/", "Tools/ArtPipeline/", "Assets/_Project/Art/"],
    "worldgen": [
        "Tools/WorldGen/",
        "Tools/UnityBuilders/WorldCompilerEditor.cs",
        "Assets/_Project/Scenes/",
    ],
    "map": [
        "Tools/WorldGen/",
        "Tools/UnityBuilders/WorldCompilerEditor.cs",
        "Assets/_Project/Scenes/",
    ],
    "scenes": ["Assets/_Project/Scenes/"],
    "launcher": ["Tools/Launcher/", "Tools/Launcher.Tests/"],
    "bugs": ["Tools/Bugs/", "Docs/Bugs/passes/"],
    "docs": ["Docs/"],
    "workflow": ["Tools/Workflow/"],
}

HARD_EXTENSIONS = {
    ".unity",
    ".prefab",
    ".asset",
    ".mat",
    ".controller",
    ".anim",
    ".fbx",
    ".png",
    ".tga",
    ".psd",
    ".shadergraph",
    ".rendertexture",
}

HARD_PREFIXES = (
    "Tools/Blender/",
    "Tools/UnityBuilders/",
    "Tools/ArtPipeline/",
    "Assets/_Project/Scenes/",
    "ProjectSettings/",
    "Packages/",
)

HARD_EXACT_FILES = {
    "Docs/Bugs/BUGLOG.md",
}

EXIT_OK = 0
EXIT_ERROR = 1
EXIT_CONFLICT = 2
EXIT_DRIFT = 3


class SyncError(RuntimeError):
    def __init__(self, message: str, code: int = EXIT_ERROR) -> None:
        super().__init__(message)
        self.code = code


# ---------------------------------------------------------------------------
# Generic helpers
# ---------------------------------------------------------------------------

def utc_now_iso() -> str:
    return dt.datetime.now(dt.timezone.utc).replace(microsecond=0).isoformat()


def parse_iso_utc(raw: str) -> dt.datetime | None:
    if not raw:
        return None
    try:
        parsed = dt.datetime.fromisoformat(raw.replace("Z", "+00:00"))
        if parsed.tzinfo is None:
            parsed = parsed.replace(tzinfo=dt.timezone.utc)
        return parsed
    except ValueError:
        return None


def norm_rel_path(raw: str) -> str:
    text = raw.strip().replace("\\", "/")
    while text.startswith("./"):
        text = text[2:]
    return text.lstrip("/")


def sanitize_slug(raw: str) -> str:
    slug = re.sub(r"[^a-z0-9-]+", "-", raw.strip().lower()).strip("-")
    slug = re.sub(r"-{2,}", "-", slug)
    if not slug:
        raise SyncError(f"Ungültiger Name/Slug: {raw!r}")
    return slug[:48].strip("-")


def branch_key(branch: str) -> str:
    key = branch.strip().replace("/", "__").replace("\\", "__")
    key = re.sub(r"[^A-Za-z0-9._-]+", "_", key)
    if not key or ".." in key:
        raise SyncError(f"Ungültiger Branch-Name: {branch!r}")
    return key


def branch_to_slug(branch: str) -> str:
    if branch.startswith("fix/"):
        return f"bugs-{sanitize_slug(branch[4:])}"
    if branch.startswith("feat/"):
        return f"feat-{sanitize_slug(branch[5:])}"
    return sanitize_slug(branch.replace("/", "-"))


def expand_scopes(raw_scopes: str) -> list[str]:
    result: list[str] = []
    seen: set[str] = set()
    for token in raw_scopes.split(","):
        cleaned = token.strip()
        if not cleaned:
            continue
        low = cleaned.lower()
        expanded = DOMAIN_ALIASES.get(low, [norm_rel_path(cleaned)])
        for item in expanded:
            if item and item not in seen:
                seen.add(item)
                result.append(item)
    return result


def is_pid_alive(pid: int) -> bool | None:
    if pid <= 0:
        return None
    if sys.platform == "win32":
        kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel32.OpenProcess.argtypes = [ctypes.c_uint32, ctypes.c_int, ctypes.c_uint32]
        kernel32.OpenProcess.restype = ctypes.c_void_p
        kernel32.GetExitCodeProcess.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.c_uint32)]
        kernel32.GetExitCodeProcess.restype = ctypes.c_int
        kernel32.CloseHandle.argtypes = [ctypes.c_void_p]
        kernel32.CloseHandle.restype = ctypes.c_int

        process_query_limited_info = 0x1000
        still_active = 259
        ctypes.set_last_error(0)
        handle = kernel32.OpenProcess(process_query_limited_info, 0, pid)
        if not handle:
            err = ctypes.get_last_error()
            # ERROR_ACCESS_DENIED (5) means the process exists.
            return True if err == 5 else False
        try:
            exit_code = ctypes.c_uint32()
            ok = kernel32.GetExitCodeProcess(handle, ctypes.byref(exit_code))
            if not ok:
                return None
            return exit_code.value == still_active
        finally:
            kernel32.CloseHandle(handle)
    try:
        os.kill(pid, 0)
        return True
    except ProcessLookupError:
        return False
    except PermissionError:
        return True


def emit(payload: Any, as_json: bool, text_lines: list[str] | None = None) -> None:
    if as_json:
        print(json.dumps(payload, indent=2, ensure_ascii=False))
    elif text_lines is not None:
        for line in text_lines:
            print(line)
    else:
        print(payload)


def read_json_file(path: Path) -> dict[str, Any] | None:
    if not path.exists():
        return None
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
        return data if isinstance(data, dict) else None
    except (OSError, json.JSONDecodeError):
        return None


def write_json_atomic(path: Path, data: dict[str, Any]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(path.suffix + ".tmp")
    tmp.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    os.replace(tmp, path)


# ---------------------------------------------------------------------------
# Git context & wrappers
# ---------------------------------------------------------------------------

def run_git(
    cwd: Path,
    args: list[str],
    check: bool = True,
) -> subprocess.CompletedProcess[str]:
    proc = subprocess.run(
        ["git", "-C", str(cwd), *args],
        text=True,
        capture_output=True,
        encoding="utf-8",
        errors="replace",
    )
    if check and proc.returncode != 0:
        err = (proc.stderr or proc.stdout).strip()
        raise SyncError(f"git {' '.join(args)} fehlgeschlagen (Exit {proc.returncode}): {err}")
    return proc


class RepoContext:
    def __init__(self, start_dir: Path | None = None) -> None:
        probe = (start_dir or Path.cwd()).resolve()
        # Allow running from Tools/Workflow/ even if cwd is elsewhere.
        if run_git(probe, ["rev-parse", "--git-dir"], check=False).returncode != 0:
            probe = Path(__file__).resolve().parents[2]
        common_raw = run_git(probe, ["rev-parse", "--git-common-dir"]).stdout.strip()
        common_path = Path(common_raw)
        if not common_path.is_absolute():
            common_path = (probe / common_path).resolve()
        else:
            common_path = common_path.resolve()
        self.common_dir = common_path
        self.main_root = self._discover_main_root(probe, common_path)
        self.claims_dir = common_path / "zse-claims"
        self.gates_dir = common_path / "zse-gates"
        self.lock_file = common_path / "zse-unity.lock"

    @staticmethod
    def _discover_main_root(probe: Path, common_dir: Path) -> Path:
        wts = list_worktrees(probe)
        if wts:
            return Path(wts[0]["path"]).resolve()
        return common_dir.parent.resolve()

    def claim_path(self, branch: str) -> Path:
        return self.claims_dir / f"{branch_key(branch)}.json"

    def gate_path(self, branch: str) -> Path:
        return self.gates_dir / f"{branch_key(branch)}.json"

    def load_claims(self) -> list[dict[str, Any]]:
        if not self.claims_dir.exists():
            return []
        claims: list[dict[str, Any]] = []
        for fp in sorted(self.claims_dir.glob("*.json")):
            data = read_json_file(fp)
            if data and data.get("branch"):
                claims.append(data)
        return claims

    def load_gates(self) -> list[dict[str, Any]]:
        if not self.gates_dir.exists():
            return []
        gates: list[dict[str, Any]] = []
        for fp in sorted(self.gates_dir.glob("*.json")):
            data = read_json_file(fp)
            if data and data.get("branch"):
                gates.append(data)
        return gates


def list_worktrees(repo_dir: Path) -> list[dict[str, str]]:
    proc = run_git(repo_dir, ["worktree", "list", "--porcelain"], check=False)
    if proc.returncode != 0:
        return []
    entries: list[dict[str, str]] = []
    current: dict[str, str] = {}
    for line in proc.stdout.splitlines():
        if not line.strip():
            if current:
                entries.append(current)
                current = {}
            continue
        if " " in line:
            k, v = line.split(" ", 1)
            current[k] = v.strip()
        else:
            current[line.strip()] = "true"
    if current:
        entries.append(current)
    for entry in entries:
        if "worktree" in entry and "path" not in entry:
            entry["path"] = entry["worktree"]
        ref = entry.get("branch", "")
        if ref.startswith("refs/heads/"):
            entry["branch_short"] = ref[len("refs/heads/"):]
        else:
            entry["branch_short"] = "(detached)"
    return entries


def get_worktree_for_branch(repo_dir: Path, branch: str) -> Path | None:
    for entry in list_worktrees(repo_dir):
        if entry.get("branch_short") == branch:
            return Path(entry["path"]).resolve()
    return None


def git_has_ref(repo_dir: Path, ref: str) -> bool:
    return run_git(repo_dir, ["rev-parse", "--verify", "--quiet", ref], check=False).returncode == 0


def git_sha(repo_dir: Path, ref: str) -> str:
    return run_git(repo_dir, ["rev-parse", ref]).stdout.strip()


def git_current_branch(repo_dir: Path) -> str:
    return run_git(repo_dir, ["rev-parse", "--abbrev-ref", "HEAD"]).stdout.strip()


def git_status_lines(repo_dir: Path, untracked_all: bool = False) -> list[str]:
    args = ["status", "--porcelain", "-uall"] if untracked_all else ["status", "--porcelain"]
    proc = run_git(repo_dir, args)
    return [line for line in proc.stdout.splitlines() if line.strip()]


def git_is_ancestor(repo_dir: Path, ancestor_ref: str, desc_ref: str) -> bool:
    proc = run_git(repo_dir, ["merge-base", "--is-ancestor", ancestor_ref, desc_ref], check=False)
    return proc.returncode == 0


def git_ahead_behind(repo_dir: Path, base_ref: str, target_ref: str) -> tuple[int, int]:
    proc = run_git(repo_dir, ["rev-list", "--left-right", "--count", f"{base_ref}...{target_ref}"], check=False)
    if proc.returncode != 0:
        return (0, 0)
    parts = proc.stdout.strip().split()
    if len(parts) != 2:
        return (0, 0)
    return (int(parts[0]), int(parts[1]))


def git_changed_files(repo_dir: Path, base_ref: str, target_ref: str) -> list[str]:
    proc = run_git(repo_dir, ["diff", "--name-only", f"{base_ref}...{target_ref}"], check=False)
    if proc.returncode != 0:
        return []
    return sorted({norm_rel_path(line) for line in proc.stdout.splitlines() if line.strip()})


def git_uncommitted_files(worktree_dir: Path) -> list[str]:
    files: set[str] = set()
    for line in git_status_lines(worktree_dir, untracked_all=True):
        if len(line) >= 4:
            raw = line[3:].strip()
            if " -> " in raw:
                raw = raw.split(" -> ", 1)[1].strip()
            if raw.startswith('"') and raw.endswith('"'):
                raw = raw[1:-1]
            files.add(norm_rel_path(raw))
    return sorted(files)


def git_remote_branches(repo_dir: Path, prefixes: tuple[str, ...] = ("fix/", "feat/")) -> list[str]:
    proc = run_git(repo_dir, ["for-each-ref", "--format=%(refname:short)", "refs/remotes/origin/"], check=False)
    if proc.returncode != 0:
        return []
    out: list[str] = []
    for line in proc.stdout.splitlines():
        name = line.strip()
        if name.startswith("origin/"):
            short = name[len("origin/"):]
            if short == "HEAD":
                continue
            if any(short.startswith(p) for p in prefixes):
                out.append(short)
    return sorted(set(out))


def git_fetch_origin(repo_dir: Path, no_fetch: bool) -> None:
    if no_fetch:
        return
    if run_git(repo_dir, ["remote", "get-url", "origin"], check=False).returncode != 0:
        return
    run_git(repo_dir, ["fetch", "--prune", "origin"])


def resolve_base_ref(repo_dir: Path, explicit_base: str = "") -> str:
    if explicit_base:
        return explicit_base
    if git_has_ref(repo_dir, "refs/remotes/origin/main"):
        return "origin/main"
    if git_has_ref(repo_dir, "refs/heads/main"):
        return "main"
    raise SyncError("Weder origin/main noch lokaler Branch main gefunden.")


def parse_github_owner_repo(repo_dir: Path, owner_override: str, repo_override: str) -> tuple[str, str]:
    if owner_override and repo_override:
        return owner_override, repo_override
    proc = run_git(repo_dir, ["remote", "get-url", "origin"], check=False)
    url = proc.stdout.strip()
    if url:
        m = re.search(r"github\.com[:/](?P<owner>[^/]+)/(?P<repo>[^/.]+?)(?:\.git)?$", url)
        if m:
            return owner_override or m.group("owner"), repo_override or m.group("repo")
    return owner_override or DEFAULT_OWNER, repo_override or DEFAULT_REPO


# ---------------------------------------------------------------------------
# Overlap / Conflict detection
# ---------------------------------------------------------------------------

def _cmp_path(path: str) -> str:
    return path.lower() if sys.platform == "win32" else path


def _strip_meta(path: str) -> str:
    if path.lower().endswith(".meta"):
        return path[:-5]
    return path


def is_hard_path(path: str) -> bool:
    p = norm_rel_path(path)
    if not p:
        return False
    base_p = _strip_meta(p)
    cmp_p = _cmp_path(base_p)
    cmp_exact = {_cmp_path(f) for f in HARD_EXACT_FILES}
    if cmp_p in cmp_exact:
        return True
    for pref in HARD_PREFIXES:
        pref_dir = _cmp_path(pref).rstrip("/")
        if cmp_p == pref_dir or cmp_p.startswith(pref_dir + "/"):
            return True
    ext = Path(base_p).suffix.lower()
    if ext in HARD_EXTENSIONS:
        return True
    return False


def paths_overlap(a: str, b: str) -> bool:
    pa = norm_rel_path(a)
    pb = norm_rel_path(b)
    if not pa or not pb:
        return False
    # Normalize .meta to its asset/folder path and compare on segment boundaries.
    sa = _cmp_path(_strip_meta(pa)).rstrip("/")
    sb = _cmp_path(_strip_meta(pb)).rstrip("/")
    if not sa or not sb:
        return False
    if sa == sb:
        return True
    if sb.startswith(sa + "/"):
        return True
    if sa.startswith(sb + "/"):
        return True
    return False


def compare_target_against_other(
    target_paths: list[str],
    target_is_real_files: bool,
    other_paths: list[str],
    other_is_real_files: bool,
) -> tuple[list[str], list[str]]:
    """Return (hard_conflicts, soft_warnings)."""
    hard: set[str] = set()
    soft: set[str] = set()

    for tp in target_paths:
        for op in other_paths:
            if not paths_overlap(tp, op):
                continue
            label = f"{tp} <-> {op}" if tp != op else tp
            both_real = target_is_real_files and other_is_real_files
            tp_base = _strip_meta(norm_rel_path(tp))
            op_base = _strip_meta(norm_rel_path(op))
            is_exact_file = (
                not tp.endswith("/")
                and not op.endswith("/")
                and _cmp_path(tp_base) == _cmp_path(op_base)
                and (target_is_real_files or other_is_real_files or bool(Path(tp_base).suffix))
            )
            if both_real or is_exact_file or is_hard_path(tp) or is_hard_path(op):
                hard.add(label)
            else:
                soft.add(label)

    # Secondary soft warning when both touch different files inside the same folder prefix.
    if target_is_real_files and other_is_real_files and not hard:
        t_dirs = {
            _cmp_path(str(Path(p).parent).replace("\\", "/")): str(Path(p).parent).replace("\\", "/")
            for p in target_paths
            if "/" in p and not p.endswith("/")
        }
        o_dirs = {
            _cmp_path(str(Path(p).parent).replace("\\", "/"))
            for p in other_paths
            if "/" in p and not p.endswith("/")
        }
        for common_key in sorted(set(t_dirs) & o_dirs):
            common = t_dirs[common_key]
            if common and common != ".":
                soft.add(f"gleicher Ordner: {common}/")

    return sorted(hard), sorted(soft)


def collect_branch_footprint(ctx: RepoContext, branch: str, base_ref: str) -> tuple[list[str], bool]:
    """Return (paths, is_real_files)."""
    files: set[str] = set()
    target_ref = ""
    if git_has_ref(ctx.main_root, f"refs/heads/{branch}"):
        target_ref = f"refs/heads/{branch}"
    elif git_has_ref(ctx.main_root, f"refs/remotes/origin/{branch}"):
        target_ref = f"refs/remotes/origin/{branch}"
    if target_ref:
        files.update(git_changed_files(ctx.main_root, base_ref, target_ref))
    wt = get_worktree_for_branch(ctx.main_root, branch)
    if wt and wt.exists():
        files.update(git_uncommitted_files(wt))
    claim = read_json_file(ctx.claim_path(branch))
    claim_scopes = (
        [norm_rel_path(str(s)) for s in claim["scopes"] if str(s).strip()]
        if claim and isinstance(claim.get("scopes"), list)
        else []
    )
    if files:
        # Preserve declared hard scopes even after the branch starts editing other files.
        for s in claim_scopes:
            if is_hard_path(s):
                files.add(s)
        return sorted(files), True
    if claim_scopes:
        return claim_scopes, False
    return [], False


def evaluate_overlaps(
    ctx: RepoContext,
    target_branch: str,
    target_paths: list[str],
    target_is_real_files: bool,
    base_ref: str,
) -> dict[str, Any]:
    candidates: set[str] = set()
    for claim in ctx.load_claims():
        candidates.add(str(claim["branch"]))
    for rb in git_remote_branches(ctx.main_root):
        candidates.add(rb)
    for wt in list_worktrees(ctx.main_root):
        b = wt.get("branch_short", "")
        if b and b not in ("main", "(detached)") and not b.startswith("integrate/"):
            candidates.add(b)
    candidates.discard(target_branch)

    findings: list[dict[str, Any]] = []
    has_hard = False
    for other in sorted(candidates):
        other_paths, other_real = collect_branch_footprint(ctx, other, base_ref)
        if not other_paths:
            continue
        hard, soft = compare_target_against_other(
            target_paths,
            target_is_real_files,
            other_paths,
            other_real,
        )
        if hard or soft:
            if hard:
                has_hard = True
            findings.append(
                {
                    "other_branch": other,
                    "other_source": "files" if other_real else "scopes",
                    "hard": hard,
                    "soft": soft,
                }
            )
    return {
        "branch": target_branch,
        "source": "files" if target_is_real_files else "scopes",
        "paths_checked": target_paths,
        "has_hard_conflict": has_hard,
        "findings": findings,
    }


# ---------------------------------------------------------------------------
# Unity Lock helpers
# ---------------------------------------------------------------------------

def read_lock_status(ctx: RepoContext, stale_minutes: int = DEFAULT_STALE_MINUTES) -> dict[str, Any]:
    data = read_json_file(ctx.lock_file)
    if not data:
        if ctx.lock_file.exists():
            try:
                st = ctx.lock_file.stat()
                age_sec = max(0.0, dt.datetime.now(dt.timezone.utc).timestamp() - st.st_mtime)
                if st.st_size == 0 and age_sec <= 5.0:
                    return {
                        "locked": True,
                        "corrupt": False,
                        "initializing": True,
                        "stale": False,
                        "dead_pid": False,
                        "owner": "(initializing)",
                        "branch": "",
                        "age_minutes": 0.0,
                    }
            except OSError:
                pass
            return {
                "locked": True,
                "corrupt": True,
                "stale": True,
                "dead_pid": False,
                "owner": "",
                "branch": "",
                "age_minutes": None,
            }
        return {"locked": False}
    acquired = parse_iso_utc(str(data.get("acquired_at", "")))
    age_min: float | None = None
    if acquired:
        age_min = round((dt.datetime.now(dt.timezone.utc) - acquired).total_seconds() / 60.0, 1)
    pid = int(data.get("pid") or 0)
    alive = is_pid_alive(pid) if pid > 0 else None
    dead_pid = alive is False
    stale = bool(dead_pid or (age_min is not None and age_min >= stale_minutes))
    return {
        "locked": True,
        "corrupt": False,
        "owner": data.get("owner", ""),
        "branch": data.get("branch", ""),
        "pid": pid,
        "pid_alive": alive,
        "dead_pid": dead_pid,
        "acquired_at": data.get("acquired_at", ""),
        "age_minutes": age_min,
        "stale": stale,
    }


def acquire_lock(
    ctx: RepoContext,
    owner: str,
    branch: str = "",
    pid: int = 0,
    force_stale: bool = False,
    stale_minutes: int = DEFAULT_STALE_MINUTES,
) -> dict[str, Any]:
    if not owner.strip():
        raise SyncError("--owner darf nicht leer sein.")
    payload = {
        "owner": owner.strip(),
        "branch": branch.strip(),
        "pid": pid,
        "acquired_at": utc_now_iso(),
    }
    ctx.lock_file.parent.mkdir(parents=True, exist_ok=True)

    for attempt in range(2):
        try:
            fd = os.open(str(ctx.lock_file), os.O_CREAT | os.O_EXCL | os.O_WRONLY)
            try:
                os.write(fd, (json.dumps(payload, indent=2, ensure_ascii=False) + "\n").encode("utf-8"))
            finally:
                os.close(fd)
            return payload
        except FileExistsError:
            cur = read_lock_status(ctx, stale_minutes=stale_minutes)
            if (
                not cur.get("corrupt")
                and not cur.get("initializing")
                and cur.get("owner") == owner.strip()
                and cur.get("branch", "") == branch.strip()
            ):
                return cur
            if force_stale and cur.get("stale") and attempt == 0:
                stale_tmp = ctx.lock_file.with_name(
                    f"{ctx.lock_file.name}.stale.{os.getpid()}.{dt.datetime.now(dt.timezone.utc).timestamp():.6f}"
                )
                try:
                    os.rename(ctx.lock_file, stale_tmp)
                except FileNotFoundError:
                    continue
                except OSError:
                    pass
                else:
                    stale_tmp.unlink(missing_ok=True)
                    continue
            if cur.get("corrupt"):
                raise SyncError(
                    f"Unity-Lock ist korrupt ({ctx.lock_file}) — ggf. --force-stale.",
                    code=EXIT_CONFLICT,
                )
            hint = " (STALE/tote PID — ggf. --force-stale)" if cur.get("stale") else ""
            raise SyncError(
                f"Unity-Lock ist bereits belegt von '{cur.get('owner')}' "
                f"(Branch: {cur.get('branch') or '-'}, seit {cur.get('acquired_at') or '?'}){hint}.",
                code=EXIT_CONFLICT,
            )
    raise SyncError("Unity-Lock konnte nicht erworben werden.")


def release_lock(ctx: RepoContext, owner: str, force: bool = False) -> bool:
    if not ctx.lock_file.exists():
        return False
    cur = read_lock_status(ctx)
    if not force and cur.get("owner") != owner.strip():
        raise SyncError(
            f"Unity-Lock gehört '{cur.get('owner')}', nicht '{owner}'. Nutze --force nur bei verwaistem Lock.",
            code=EXIT_CONFLICT,
        )
    ctx.lock_file.unlink(missing_ok=True)
    return True


def require_lock_owner(ctx: RepoContext, owner: str, branch: str = "") -> dict[str, Any]:
    cur = read_lock_status(ctx)
    if not cur.get("locked"):
        raise SyncError("Kein aktiver Unity-Lock gefunden. Bitte zuerst `zse_sync.py lock --owner ...` ausführen.")
    if cur.get("owner") != owner.strip():
        raise SyncError(
            f"Unity-Lock gehört '{cur.get('owner')}', nicht '{owner}'.",
            code=EXIT_CONFLICT,
        )
    lock_branch = str(cur.get("branch") or "")
    if branch and lock_branch and lock_branch != branch:
        raise SyncError(
            f"Unity-Lock ist auf Branch '{lock_branch}' gebunden, nicht '{branch}'.",
            code=EXIT_CONFLICT,
        )
    return cur


# ---------------------------------------------------------------------------
# GitHub PR API helpers (uses github_bug_queue token resolution, zero leaks)
# ---------------------------------------------------------------------------

def github_pr_find_or_create(
    owner: str,
    repo: str,
    branch: str,
    title: str,
    body: str,
    base: str = "main",
    token: str = "",
) -> dict[str, Any]:
    tok = token or ghq.resolve_github_token()
    if not tok:
        raise SyncError(
            "Kein GitHub-Token gefunden (ZSE_GITHUB_TOKEN). "
            "Für --mode pr wird ein Token mit `Pull requests: Read and write` benötigt."
        )
    query = urllib.parse.urlencode({"state": "open", "head": f"{owner}:{branch}", "base": base})
    try:
        _, existing, _ = ghq.github_request(
            "GET",
            f"{ghq.API_BASE}/repos/{owner}/{repo}/pulls?{query}",
            tok,
        )
    except (RuntimeError, urllib.error.URLError, TimeoutError) as exc:
        raise SyncError(
            f"PR-Suche fehlgeschlagen (prüfe `Pull requests: Read and write` auf ZSE_GITHUB_TOKEN / Netzwerk): {exc}"
        ) from exc
    if isinstance(existing, list) and existing:
        return existing[0]
    try:
        _, created, _ = ghq.github_request(
            "POST",
            f"{ghq.API_BASE}/repos/{owner}/{repo}/pulls",
            tok,
            payload={
                "title": title,
                "head": branch,
                "base": base,
                "body": body,
            },
        )
        return created
    except (RuntimeError, urllib.error.URLError, TimeoutError) as exc:
        raise SyncError(
            f"PR-Erstellung fehlgeschlagen (prüfe `Pull requests: Read and write` auf ZSE_GITHUB_TOKEN): {exc}"
        ) from exc


def github_pr_merge(
    owner: str,
    repo: str,
    pr_number: int,
    expected_head_sha: str,
    commit_title: str = "",
    token: str = "",
) -> dict[str, Any]:
    tok = token or ghq.resolve_github_token()
    if not tok:
        raise SyncError("Kein GitHub-Token gefunden (ZSE_GITHUB_TOKEN).")
    payload: dict[str, Any] = {
        "merge_method": "merge",
        "sha": expected_head_sha,
    }
    if commit_title:
        payload["commit_title"] = commit_title
    try:
        _, result, _ = ghq.github_request(
            "PUT",
            f"{ghq.API_BASE}/repos/{owner}/{repo}/pulls/{pr_number}/merge",
            tok,
            payload=payload,
        )
        return result
    except (RuntimeError, urllib.error.URLError, TimeoutError) as exc:
        raise SyncError(
            f"PR #{pr_number} Merge fehlgeschlagen (prüfe `Pull requests: Read and write` / Conflicts): {exc}"
        ) from exc


def github_delete_remote_branch(
    repo_dir: Path,
    owner: str,
    repo: str,
    branch: str,
    token: str = "",
    already_fetched: bool = False,
) -> bool:
    if branch in ("main", "alpha-bug-reports"):
        return False
    if not already_fetched and run_git(repo_dir, ["remote", "get-url", "origin"], check=False).returncode == 0:
        run_git(repo_dir, ["fetch", "--prune", "origin"], check=False)
    if not git_has_ref(repo_dir, f"refs/remotes/origin/{branch}"):
        return True
    # Try git push --delete first (works with credential helper / SSH / PAT).
    proc = run_git(repo_dir, ["push", "origin", "--delete", branch], check=False)
    if proc.returncode == 0:
        return True
    tok = token or ghq.resolve_github_token()
    if not tok:
        return False
    encoded = urllib.parse.quote(branch, safe="/")
    try:
        ghq.github_request(
            "DELETE",
            f"{ghq.API_BASE}/repos/{owner}/{repo}/git/refs/heads/{encoded}",
            tok,
        )
        return True
    except (RuntimeError, urllib.error.URLError, TimeoutError):
        return False


# ---------------------------------------------------------------------------
# Subcommands
# ---------------------------------------------------------------------------

def cmd_start(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    git_fetch_origin(ctx.main_root, args.no_fetch)
    base_ref = resolve_base_ref(ctx.main_root, args.base)
    base_sha = git_sha(ctx.main_root, base_ref)

    slug = sanitize_slug(args.name)
    prefix = "fix" if args.type == "bugs" else "feat"
    branch = f"{prefix}/{slug}"
    wt_dir_name = f"{args.type}-{slug}"
    wt_root = Path(args.worktree_root or os.environ.get("ZSE_WORKTREE_ROOT", str(DEFAULT_WORKTREE_ROOT)))
    wt_path = (wt_root / wt_dir_name).resolve()

    if wt_path.exists():
        raise SyncError(f"Worktree-Pfad existiert bereits: {wt_path}")
    if git_has_ref(ctx.main_root, f"refs/heads/{branch}"):
        raise SyncError(f"Lokaler Branch existiert bereits: {branch}")
    if git_has_ref(ctx.main_root, f"refs/remotes/origin/{branch}"):
        raise SyncError(f"Remote-Branch existiert bereits auf origin: origin/{branch}")

    scopes = expand_scopes(args.scope)
    if not scopes:
        raise SyncError("Bitte mindestens einen Bereich/Pfad über --scope angeben.")

    overlap = evaluate_overlaps(ctx, branch, scopes, target_is_real_files=False, base_ref=base_ref)
    if overlap["has_hard_conflict"] and not args.allow_overlap:
        lines = [f"HARD-CONFLICT beim Start von '{branch}' (abbruch; --allow-overlap nur bewusst nutzen):"]
        for f in overlap["findings"]:
            if f["hard"]:
                lines.append(f"  vs {f['other_branch']} ({f['other_source']}): {', '.join(f['hard'])}")
        emit({"ok": False, "overlap": overlap}, args.json, lines)
        return EXIT_CONFLICT

    wt_root.mkdir(parents=True, exist_ok=True)
    run_git(ctx.main_root, ["worktree", "add", "-b", branch, str(wt_path), base_sha])

    pushed = False
    if not args.no_push and run_git(ctx.main_root, ["remote", "get-url", "origin"], check=False).returncode == 0:
        proc = run_git(wt_path, ["push", "-u", "origin", branch], check=False)
        pushed = proc.returncode == 0

    claim = {
        "branch": branch,
        "type": args.type,
        "slug": slug,
        "owner": args.owner or f"{args.type}-{slug}",
        "worktree": str(wt_path),
        "scopes": scopes,
        "base_ref": base_ref,
        "base_sha": base_sha,
        "created_at": utc_now_iso(),
        "pushed_on_start": pushed,
    }
    write_json_atomic(ctx.claim_path(branch), claim)

    dotnet_out = wt_path / "Temp" / "bin_worker"
    dotnet_obj = wt_path / "Temp" / "obj_worker"
    payload = {
        "ok": True,
        "claim": claim,
        "overlap": overlap,
        "dotnet_test_hint": (
            f"dotnet test \"{wt_path / 'Tests.Headless' / 'ZSE.Core.Simulation.Tests.csproj'}\" "
            f"-p:BaseOutputPath=\"{dotnet_out}\\\\\" "
            f"-p:BaseIntermediateOutputPath=\"{dotnet_obj}\\\\\""
        ),
    }
    lines = [
        f"WORKTREE={wt_path}",
        f"BRANCH={branch}",
        f"OWNER={claim['owner']}",
        f"BASE={base_ref} ({base_sha[:7]})",
        f"PUSHED={pushed}",
        f"SCOPES={', '.join(scopes)}",
        f"DOTNET_HINT={payload['dotnet_test_hint']}",
    ]
    for f in overlap["findings"]:
        if f["soft"]:
            lines.append(f"SOFT-WARN vs {f['other_branch']}: {', '.join(f['soft'])}")
    emit(payload, args.json, lines)
    return EXIT_OK


def cmd_status(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    git_fetch_origin(ctx.main_root, args.no_fetch)
    base_ref = resolve_base_ref(ctx.main_root)
    base_sha = git_sha(ctx.main_root, base_ref)
    main_branch = git_current_branch(ctx.main_root)
    main_dirty = bool(git_status_lines(ctx.main_root))
    lock_info = read_lock_status(ctx)

    claims_by_branch = {str(c["branch"]): c for c in ctx.load_claims()}
    gates_by_branch = {str(g["branch"]): g for g in ctx.load_gates()}
    wt_by_branch: dict[str, dict[str, str]] = {}
    for wt in list_worktrees(ctx.main_root):
        b = wt.get("branch_short", "")
        if b:
            wt_by_branch[b] = wt

    all_branches = sorted(
        (set(claims_by_branch) | set(gates_by_branch) | set(git_remote_branches(ctx.main_root)))
        | {b for b in wt_by_branch if b not in ("main", "(detached)") and not b.startswith("integrate/")}
    )

    branch_rows: list[dict[str, Any]] = []
    for b in all_branches:
        ref = ""
        if git_has_ref(ctx.main_root, f"refs/heads/{b}"):
            ref = f"refs/heads/{b}"
        elif git_has_ref(ctx.main_root, f"refs/remotes/origin/{b}"):
            ref = f"refs/remotes/origin/{b}"
        behind, ahead = git_ahead_behind(ctx.main_root, base_ref, ref) if ref else (0, 0)
        wt = wt_by_branch.get(b)
        dirty_count = len(git_status_lines(Path(wt["path"]))) if wt and Path(wt["path"]).exists() else 0
        claim = claims_by_branch.get(b)
        gate = gates_by_branch.get(b)
        branch_rows.append(
            {
                "branch": b,
                "worktree": wt["path"] if wt else (claim.get("worktree") if claim else ""),
                "ahead": ahead,
                "behind": behind,
                "dirty_files": dirty_count,
                "scopes": claim.get("scopes", []) if claim else [],
                "gated": bool(gate),
                "gate_base_sha": gate.get("base_sha", "")[:7] if gate else "",
                "remote_only": ref.startswith("refs/remotes/"),
            }
        )

    payload = {
        "main_root": str(ctx.main_root),
        "main_branch": main_branch,
        "main_dirty": main_dirty,
        "base_ref": base_ref,
        "base_sha": base_sha,
        "lock": lock_info,
        "branches": branch_rows,
    }
    lines = [
        f"Main-Checkout: {ctx.main_root} | Branch: {main_branch} | Dirty: {main_dirty} | {base_ref}: {base_sha[:7]}",
    ]
    if lock_info["locked"]:
        if lock_info.get("corrupt"):
            lines.append(f"Unity-Lock: KORRUPT ({ctx.lock_file}) [CORRUPT/STALE]")
        else:
            extra = " [STALE]" if lock_info.get("stale") else ""
            lines.append(
                f"Unity-Lock: BELEGT durch '{lock_info.get('owner')}' "
                f"(Branch: {lock_info.get('branch') or '-'}, Alter: {lock_info.get('age_minutes')} min){extra}"
            )
    else:
        lines.append("Unity-Lock: FREI")
    if not branch_rows:
        lines.append("Aktive Arbeits-Branches: keine")
    else:
        lines.append(f"Aktive Arbeits-Branches ({len(branch_rows)}):")
        for row in branch_rows:
            g = f" | GATED@{row['gate_base_sha']}" if row["gated"] else ""
            wt_txt = row["worktree"] or "(remote-only)"
            lines.append(
                f"  - {row['branch']} (+{row['ahead']}/-{row['behind']}, dirty={row['dirty_files']}{g}) -> {wt_txt}"
            )
    emit(payload, args.json, lines)
    return EXIT_OK


def cmd_overlap(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    git_fetch_origin(ctx.main_root, args.no_fetch)
    base_ref = resolve_base_ref(ctx.main_root)
    if args.branch:
        branch = args.branch
    else:
        if run_git(Path.cwd(), ["rev-parse", "--git-dir"], check=False).returncode != 0:
            raise SyncError("Außerhalb eines Git-Repositories: bitte --branch <name> angeben oder aus einem Arbeits-Worktree aufrufen.")
        branch = git_current_branch(Path.cwd())
    if branch in ("main", "HEAD", "(detached)"):
        raise SyncError("Bitte --branch <name> angeben oder aus einem Arbeits-Worktree aufrufen.")
    target_paths, target_real = collect_branch_footprint(ctx, branch, base_ref)
    result = evaluate_overlaps(ctx, branch, target_paths, target_real, base_ref)

    lines = [f"Overlap-Check für '{branch}' (Basis: {result['source']}, {len(target_paths)} Einträge):"]
    if not result["findings"]:
        lines.append("  OK — keine Überschneidungen mit aktiven Branches/Claims.")
    else:
        for f in result["findings"]:
            if f["hard"]:
                lines.append(f"  HARD vs {f['other_branch']} ({f['other_source']}): {', '.join(f['hard'])}")
            if f["soft"]:
                lines.append(f"  SOFT vs {f['other_branch']} ({f['other_source']}): {', '.join(f['soft'])}")
    emit(result, args.json, lines)
    return EXIT_CONFLICT if result["has_hard_conflict"] else EXIT_OK


def cmd_lock(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    data = acquire_lock(
        ctx,
        owner=args.owner,
        branch=args.branch or "",
        pid=args.pid,
        force_stale=args.force_stale,
        stale_minutes=args.stale_minutes,
    )
    emit(
        {"ok": True, "lock": data},
        args.json,
        [f"LOCK_ACQUIRED owner={data['owner']} branch={data.get('branch') or '-'} file={ctx.lock_file}"],
    )
    return EXIT_OK


def cmd_unlock(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    released = release_lock(ctx, owner=args.owner, force=args.force)
    emit(
        {"ok": True, "released": released},
        args.json,
        [f"LOCK_RELEASED={released}"],
    )
    return EXIT_OK


def _run_gate(
    ctx: RepoContext,
    branch: str,
    owner: str,
    no_fetch: bool = False,
    allow_local: bool = False,
) -> tuple[int, dict[str, Any], list[str]]:
    require_lock_owner(ctx, owner=owner, branch=branch)
    git_fetch_origin(ctx.main_root, no_fetch)

    if git_status_lines(ctx.main_root):
        raise SyncError(
            f"Main-Checkout {ctx.main_root} ist nicht sauber! Bitte vor `gate` bereinigen."
        )

    base_ref = resolve_base_ref(ctx.main_root)
    base_sha = git_sha(ctx.main_root, base_ref)
    has_local = git_has_ref(ctx.main_root, f"refs/heads/{branch}")
    has_remote = git_has_ref(ctx.main_root, f"refs/remotes/origin/{branch}")
    if not has_local and not has_remote:
        raise SyncError(f"Branch '{branch}' weder lokal noch auf origin gefunden.")

    if has_local and has_remote and not allow_local:
        local_sha = git_sha(ctx.main_root, f"refs/heads/{branch}")
        remote_sha = git_sha(ctx.main_root, f"refs/remotes/origin/{branch}")
        if local_sha != remote_sha:
            raise SyncError(
                f"Branch '{branch}' ist nicht synchron mit origin/{branch} "
                f"(local {local_sha[:7]} vs remote {remote_sha[:7]}). Bitte zuerst pushen!"
            )
        branch_sha = remote_sha
    elif has_remote and not allow_local:
        branch_sha = git_sha(ctx.main_root, f"refs/remotes/origin/{branch}")
    elif not allow_local and run_git(ctx.main_root, ["remote", "get-url", "origin"], check=False).returncode == 0:
        raise SyncError(
            f"Branch '{branch}' ist noch nicht auf origin gepusht. Bitte zuerst pushen (`git push -u origin {branch}`)."
        )
    else:
        branch_sha = git_sha(ctx.main_root, f"refs/heads/{branch}")

    if git_is_ancestor(ctx.main_root, branch_sha, base_sha):
        raise SyncError(f"Branch '{branch}' hat keine neuen Commits gegenüber {base_ref}.")

    integrate_branch = f"integrate/{branch_to_slug(branch)}"
    run_git(ctx.main_root, ["checkout", "-B", integrate_branch, base_sha])
    merge_proc = run_git(
        ctx.main_root,
        ["merge", "--no-ff", "--no-edit", "-m", f"chore(gate): integrate {branch}", branch_sha],
        check=False,
    )
    if merge_proc.returncode != 0:
        conflicts = [
            norm_rel_path(line)
            for line in run_git(ctx.main_root, ["diff", "--name-only", "--diff-filter=U"], check=False).stdout.splitlines()
            if line.strip()
        ]
        run_git(ctx.main_root, ["merge", "--abort"], check=False)
        run_git(ctx.main_root, ["checkout", "main"], check=True)
        run_git(ctx.main_root, ["branch", "-D", integrate_branch], check=False)
        lines = [f"MERGE_CONFLICT beim Gate für '{branch}' gegen {base_ref} ({base_sha[:7]}):"]
        for c in conflicts:
            lines.append(f"  - {c}")
        lines.append("Konflikt im Worktree (merge/rebase origin/main) lösen, pushen und `gate` erneut starten.")
        return EXIT_CONFLICT, {"ok": False, "conflicts": conflicts, "base_sha": base_sha, "branch_sha": branch_sha}, lines

    integrate_sha = git_sha(ctx.main_root, "HEAD")
    gate_data = {
        "branch": branch,
        "integrate_branch": integrate_branch,
        "base_ref": base_ref,
        "base_sha": base_sha,
        "branch_sha": branch_sha,
        "integrate_sha": integrate_sha,
        "owner": owner,
        "created_at": utc_now_iso(),
    }
    write_json_atomic(ctx.gate_path(branch), gate_data)
    lines = [
        f"GATE_READY branch={branch} integrate={integrate_branch}",
        f"BASE_SHA={base_sha[:7]} | BRANCH_SHA={branch_sha[:7]} | INTEGRATE_SHA={integrate_sha[:7]}",
        f"MAIN_CHECKOUT={ctx.main_root} steht jetzt auf '{integrate_branch}' für Unity-Tests + neon-verifier.",
    ]
    return EXIT_OK, {"ok": True, "gate": gate_data}, lines


def cmd_gate(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    rc, payload, lines = _run_gate(
        ctx,
        branch=args.branch,
        owner=args.owner,
        no_fetch=args.no_fetch,
        allow_local=args.allow_local,
    )
    emit(payload, args.json, lines)
    return rc


def cmd_gate_capture(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    require_lock_owner(ctx, owner=args.owner, branch=args.branch)
    branch = args.branch
    message = args.message.strip()
    if not message:
        raise SyncError("--message darf nicht leer sein.")

    gate = read_json_file(ctx.gate_path(branch))
    if not gate:
        raise SyncError(f"Kein aktiver Gate-Eintrag für '{branch}'. Bitte zuerst `zse_sync.py gate` ausführen.")

    integrate_branch = str(gate["integrate_branch"])
    gate_integrate_sha = str(gate["integrate_sha"])
    cur_main_branch = git_current_branch(ctx.main_root)
    if cur_main_branch != integrate_branch:
        raise SyncError(
            f"Main-Checkout {ctx.main_root} steht auf '{cur_main_branch}' statt auf '{integrate_branch}'.",
            code=EXIT_DRIFT,
        )
    if git_has_ref(ctx.main_root, "MERGE_HEAD"):
        raise SyncError(f"Main-Checkout {ctx.main_root} befindet sich mitten in einem Merge. Bitte erst auflösen oder `gate-abort`.")

    wt = get_worktree_for_branch(ctx.main_root, branch)
    if not wt or not wt.exists():
        raise SyncError(f"Kein aktiver Worktree für Branch '{branch}' gefunden.")
    if git_status_lines(wt):
        raise SyncError(f"Worktree {wt} hat uncommittete Änderungen. Bitte zuerst committen oder bereinigen.")

    orig_head = git_sha(ctx.main_root, "HEAD")
    if orig_head != gate_integrate_sha and not git_is_ancestor(ctx.main_root, gate_integrate_sha, orig_head):
        raise SyncError(
            f"DRIFT: '{integrate_branch}' ({orig_head[:7]}) basiert nicht mehr auf dem Gate-Stand ({gate_integrate_sha[:7]}).",
            code=EXIT_DRIFT,
        )

    dirty_lines = git_status_lines(ctx.main_root)
    has_extra_commits = orig_head != gate_integrate_sha
    if not dirty_lines and not has_extra_commits:
        raise SyncError(
            f"Keine lokalen Änderungen oder neuen Commits auf '{integrate_branch}' in {ctx.main_root} zum Übernehmen."
        )

    made_temp_commit = False
    try:
        if dirty_lines:
            run_git(ctx.main_root, ["add", "-A"])
            if run_git(ctx.main_root, ["diff", "--cached", "--quiet"], check=False).returncode != 0:
                run_git(ctx.main_root, ["commit", "--no-verify", "-m", "chore(gate-capture): temporary snapshot"])
                made_temp_commit = True
        capture_tip = git_sha(ctx.main_root, "HEAD")
        if capture_tip == gate_integrate_sha:
            raise SyncError("Keine effektiven Dateiänderungen nach Staging gefunden.")

        squashed_sha = run_git(
            ctx.main_root,
            ["commit-tree", f"{capture_tip}^{{tree}}", "-p", gate_integrate_sha, "-m", message],
        ).stdout.strip()

        cp_proc = run_git(wt, ["cherry-pick", "--no-commit", squashed_sha], check=False)
        if cp_proc.returncode != 0:
            conflicts = [
                norm_rel_path(line)
                for line in run_git(wt, ["diff", "--name-only", "--diff-filter=U"], check=False).stdout.splitlines()
                if line.strip()
            ]
            run_git(wt, ["cherry-pick", "--abort"], check=False)
            if made_temp_commit:
                run_git(ctx.main_root, ["reset", "--mixed", orig_head], check=False)
            lines = [f"GATE_CAPTURE_CONFLICT beim Übernehmen nach '{branch}' ({wt}):"]
            for c in conflicts:
                lines.append(f"  - {c}")
            if not conflicts:
                err_txt = (cp_proc.stderr or cp_proc.stdout).strip()
                if err_txt:
                    lines.append(f"  {err_txt}")
            emit({"ok": False, "branch": branch, "conflicts": conflicts}, args.json, lines)
            return EXIT_CONFLICT

        if not git_status_lines(wt):
            if made_temp_commit:
                run_git(ctx.main_root, ["reset", "--mixed", orig_head], check=False)
            raise SyncError("Keine effektiven Änderungen im Worktree nach `gate-capture`.")

        run_git(wt, ["commit", "-m", message])
        new_branch_sha = git_sha(wt, "HEAD")
        pushed = False
        if not args.allow_local and run_git(ctx.main_root, ["remote", "get-url", "origin"], check=False).returncode == 0:
            run_git(wt, ["push", "-u", "origin", branch])
            pushed = True
    except SyncError:
        if made_temp_commit:
            run_git(ctx.main_root, ["reset", "--mixed", orig_head], check=False)
        raise

    # Changes are safely committed (and pushed) on <branch>: clean main_root cleanly (leaves gitignored Library/Temp intact).
    run_git(ctx.main_root, ["reset", "--hard", gate_integrate_sha])

    rc, gate_payload, gate_lines = _run_gate(
        ctx,
        branch=branch,
        owner=args.owner,
        no_fetch=args.no_fetch,
        allow_local=args.allow_local,
    )
    payload: dict[str, Any] = {
        **gate_payload,
        "branch": branch,
        "captured_sha": new_branch_sha,
        "pushed": pushed,
    }
    lines = [
        f"GATE_CAPTURED branch={branch} commit={new_branch_sha[:7]} pushed={pushed}",
        *gate_lines,
    ]
    emit(payload, args.json, lines)
    return rc


def _abort_gate_checkout(ctx: RepoContext, branch: str, remove_gate: bool = True) -> None:
    gate = read_json_file(ctx.gate_path(branch))
    integrate_branch = str(gate.get("integrate_branch") or f"integrate/{branch_to_slug(branch)}") if gate else f"integrate/{branch_to_slug(branch)}"
    if git_has_ref(ctx.main_root, "MERGE_HEAD"):
        run_git(ctx.main_root, ["merge", "--abort"])
    if git_current_branch(ctx.main_root) != "main":
        run_git(ctx.main_root, ["checkout", "main"], check=True)
    if git_current_branch(ctx.main_root) != "main":
        raise SyncError(f"Konnte Main-Checkout {ctx.main_root} nicht sauber auf 'main' zurückwechseln.")
    if git_has_ref(ctx.main_root, f"refs/heads/{integrate_branch}"):
        run_git(ctx.main_root, ["branch", "-D", integrate_branch], check=False)
    if remove_gate:
        ctx.gate_path(branch).unlink(missing_ok=True)


def cmd_gate_abort(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    require_lock_owner(ctx, owner=args.owner, branch=args.branch)
    _abort_gate_checkout(ctx, args.branch, remove_gate=True)
    unlocked = False
    if args.unlock:
        unlocked = release_lock(ctx, owner=args.owner)
    emit(
        {"ok": True, "branch": args.branch, "unlocked": unlocked},
        args.json,
        [f"GATE_ABORTED branch={args.branch} main_checkout=main unlocked={unlocked}"],
    )
    return EXIT_OK


def _remove_worktree_and_refs(
    ctx: RepoContext,
    branch: str,
    force: bool = False,
    base_ref: str = "",
) -> dict[str, Any]:
    removed_wt = ""
    wt = get_worktree_for_branch(ctx.main_root, branch)
    if wt and wt.exists():
        dirty = git_status_lines(wt)
        if dirty and not force:
            raise SyncError(f"Worktree {wt} hat uncommittete Änderungen ({len(dirty)} Einträge). Abbruch.")
        # Checked clean above (ignored build output like Temp/bin_* may exist), so --force is safe.
        run_git(ctx.main_root, ["worktree", "remove", "--force", str(wt)])
        removed_wt = str(wt)
    run_git(ctx.main_root, ["worktree", "prune"], check=False)

    deleted_local_branch = False
    if git_has_ref(ctx.main_root, f"refs/heads/{branch}"):
        if force:
            run_git(ctx.main_root, ["branch", "-D", branch])
        else:
            proc = run_git(ctx.main_root, ["branch", "-d", branch], check=False)
            if proc.returncode != 0:
                verify_ref = base_ref or resolve_base_ref(ctx.main_root)
                if git_is_ancestor(ctx.main_root, f"refs/heads/{branch}", verify_ref):
                    run_git(ctx.main_root, ["branch", "-D", branch])
                else:
                    raise SyncError(
                        f"Lokaler Branch '{branch}' ist nicht in '{verify_ref}' enthalten — "
                        f"wird ohne --force nicht gelöscht."
                    )
        deleted_local_branch = True

    ctx.claim_path(branch).unlink(missing_ok=True)
    ctx.gate_path(branch).unlink(missing_ok=True)
    return {
        "removed_worktree": removed_wt,
        "deleted_local_branch": deleted_local_branch,
    }


def cmd_land(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    require_lock_owner(ctx, owner=args.owner, branch=args.branch)
    branch = args.branch
    gate = read_json_file(ctx.gate_path(branch))
    if not gate:
        raise SyncError(f"Kein aktiver Gate-Eintrag für '{branch}'. Bitte zuerst `zse_sync.py gate` ausführen.")

    if git_status_lines(ctx.main_root):
        raise SyncError(f"Main-Checkout {ctx.main_root} hat uncommittete Änderungen. Abbruch vor `land`.")

    integrate_branch = str(gate["integrate_branch"])
    integrate_sha = str(gate["integrate_sha"])
    cur_main_branch = git_current_branch(ctx.main_root)
    cur_main_sha = git_sha(ctx.main_root, "HEAD")
    if cur_main_branch != integrate_branch or cur_main_sha != integrate_sha:
        raise SyncError(
            f"DRIFT erkannt: Main-Checkout {ctx.main_root} steht auf '{cur_main_branch}' ({cur_main_sha[:7]}) "
            f"statt auf dem geprüften Gate '{integrate_branch}' ({integrate_sha[:7]}). "
            f"Falls im Unity-Gate Szenen/Assets gebaut wurden, zuerst `zse_sync.py gate-capture` "
            f"(oder erneut `gate`) ausführen, damit keine Änderungen beim Merge verloren gehen!",
            code=EXIT_DRIFT,
        )

    wt_branch = get_worktree_for_branch(ctx.main_root, branch)
    if wt_branch and wt_branch.exists() and git_status_lines(wt_branch):
        raise SyncError(f"Worktree {wt_branch} hat uncommittete Änderungen. Bitte zuerst committen oder bereinigen.")

    git_fetch_origin(ctx.main_root, args.no_fetch)
    base_ref = resolve_base_ref(ctx.main_root)
    current_base_sha = git_sha(ctx.main_root, base_ref)
    if current_base_sha != gate["base_sha"]:
        raise SyncError(
            f"DRIFT erkannt: {base_ref} ist seit `gate` weitergezogen "
            f"({gate['base_sha'][:7]} -> {current_base_sha[:7]}). Bitte erneut `gate` + Verifikation ausführen!",
            code=EXIT_DRIFT,
        )

    if git_has_ref(ctx.main_root, "refs/heads/main") and git_has_ref(ctx.main_root, "refs/remotes/origin/main"):
        if not git_is_ancestor(ctx.main_root, "refs/heads/main", "refs/remotes/origin/main"):
            raise SyncError(
                "Lokaler Branch 'main' enthält Commits, die nicht auf origin/main liegen (divergent). "
                "Abbruch vor dem Merge, damit `main` sauber fast-forwardbar bleibt.",
                code=EXIT_DRIFT,
            )

    if git_has_ref(ctx.main_root, f"refs/heads/{branch}"):
        cur_branch_sha = git_sha(ctx.main_root, f"refs/heads/{branch}")
    else:
        cur_branch_sha = git_sha(ctx.main_root, f"refs/remotes/origin/{branch}")
    if cur_branch_sha != gate["branch_sha"]:
        raise SyncError(
            f"DRIFT erkannt: Branch '{branch}' hat sich seit `gate` geändert "
            f"({gate['branch_sha'][:7]} -> {cur_branch_sha[:7]}). Bitte erneut `gate` + Verifikation ausführen!",
            code=EXIT_DRIFT,
        )

    branch_sha = str(gate["branch_sha"])
    pr_number: int | None = None
    pr_url = ""
    owner_gh, repo_gh = parse_github_owner_repo(ctx.main_root, args.github_owner, args.github_repo)

    if args.mode == "pr":
        # Guarantee remote branch matches exact gated commit.
        remote_ref = f"refs/remotes/origin/{branch}"
        if not git_has_ref(ctx.main_root, remote_ref) or git_sha(ctx.main_root, remote_ref) != branch_sha:
            run_git(ctx.main_root, ["push", "origin", f"{branch_sha}:refs/heads/{branch}"])

        pr_title = args.title or run_git(ctx.main_root, ["log", "-1", "--format=%s", branch_sha]).stdout.strip()
        if args.body_file:
            pr_body = Path(args.body_file).read_text(encoding="utf-8")
        elif args.body:
            pr_body = args.body
        else:
            pr_body = (
                f"Automatisch geprüft & gelandet über `zse_sync.py`.\n\n"
                f"- Branch: `{branch}` (`{branch_sha[:7]}`)\n"
                f"- Gated gegen `origin/main` (`{current_base_sha[:7]}`)"
            )
        pr_obj = github_pr_find_or_create(
            owner=owner_gh,
            repo=repo_gh,
            branch=branch,
            title=pr_title,
            body=pr_body,
            base="main",
        )
        pr_number = int(pr_obj["number"])
        pr_url = str(pr_obj.get("html_url", ""))
        github_pr_merge(
            owner=owner_gh,
            repo=repo_gh,
            pr_number=pr_number,
            expected_head_sha=branch_sha,
            commit_title=f"{pr_title} (#{pr_number})",
        )
        run_git(ctx.main_root, ["fetch", "--prune", "origin"])
        final_main_sha = git_sha(ctx.main_root, "refs/remotes/origin/main")
        if not git_is_ancestor(ctx.main_root, branch_sha, final_main_sha):
            raise SyncError(f"Sicherheitsabbruch: {branch_sha[:7]} ist nach PR #{pr_number} nicht auf origin/main sichtbar!")
        run_git(ctx.main_root, ["checkout", "main"])
        run_git(ctx.main_root, ["merge", "--ff-only", "origin/main"])
        deleted_remote = github_delete_remote_branch(
            ctx.main_root, owner_gh, repo_gh, branch, already_fetched=True
        )
    else:
        run_git(ctx.main_root, ["checkout", "main"])
        if git_has_ref(ctx.main_root, "refs/remotes/origin/main"):
            run_git(ctx.main_root, ["merge", "--ff-only", "origin/main"])
        run_git(ctx.main_root, ["merge", "--ff-only", integrate_sha])
        run_git(ctx.main_root, ["push", "origin", "main"])
        run_git(ctx.main_root, ["fetch", "--prune", "origin"])
        final_main_sha = git_sha(ctx.main_root, "refs/remotes/origin/main")
        if not git_is_ancestor(ctx.main_root, branch_sha, final_main_sha):
            raise SyncError(f"Sicherheitsabbruch: {branch_sha[:7]} ist nach Push nicht auf origin/main sichtbar!")
        deleted_remote = github_delete_remote_branch(
            ctx.main_root, owner_gh, repo_gh, branch, already_fetched=True
        )

    if git_has_ref(ctx.main_root, f"refs/heads/{integrate_branch}"):
        run_git(ctx.main_root, ["branch", "-D", integrate_branch], check=False)

    cleanup_info = _remove_worktree_and_refs(ctx, branch, force=False, base_ref=final_main_sha)
    unlocked = False
    if not args.keep_lock:
        unlocked = release_lock(ctx, owner=args.owner)

    payload = {
        "ok": True,
        "landed_on_origin_main": True,
        "branch": branch,
        "main_sha": final_main_sha,
        "mode": args.mode,
        "pr_number": pr_number,
        "pr_url": pr_url,
        "deleted_remote_branch": deleted_remote,
        "unlocked": unlocked,
        **cleanup_info,
    }
    pr_txt = f" | pr=#{pr_number}" if pr_number else ""
    lines = [
        f"LANDED_ON_ORIGIN_MAIN=true | main_sha={final_main_sha[:7]}{pr_txt} | branch={branch}",
        f"REMOTE_DELETED={deleted_remote} | WORKTREE_REMOVED={bool(cleanup_info['removed_worktree'])} | UNLOCKED={unlocked}",
    ]
    if pr_url:
        lines.append(f"PR_URL={pr_url}")
    emit(payload, args.json, lines)
    return EXIT_OK


def cmd_cleanup(args: argparse.Namespace) -> int:
    ctx = RepoContext()
    git_fetch_origin(ctx.main_root, args.no_fetch)
    base_ref = resolve_base_ref(ctx.main_root)
    branch = args.branch
    if branch in ("main", "alpha-bug-reports"):
        raise SyncError(f"Geschützter Branch '{branch}' darf nicht bereinigt werden.")

    if not args.force:
        refs_to_check: list[str] = []
        if git_has_ref(ctx.main_root, f"refs/heads/{branch}"):
            refs_to_check.append(f"refs/heads/{branch}")
        if args.delete_remote and git_has_ref(ctx.main_root, f"refs/remotes/origin/{branch}"):
            refs_to_check.append(f"refs/remotes/origin/{branch}")
        elif not refs_to_check and git_has_ref(ctx.main_root, f"refs/remotes/origin/{branch}"):
            refs_to_check.append(f"refs/remotes/origin/{branch}")
        for ref in refs_to_check:
            if not git_is_ancestor(ctx.main_root, ref, base_ref):
                raise SyncError(
                    f"Branch '{branch}' ({ref}) enthält Commits, die noch nicht in {base_ref} liegen. "
                    f"Abbruch (nutze --force nur zum bewussten Verwerfen)."
                )

    gate = read_json_file(ctx.gate_path(branch))
    integrate_branch = (
        str(gate.get("integrate_branch"))
        if gate and gate.get("integrate_branch")
        else f"integrate/{branch_to_slug(branch)}"
    )
    if git_current_branch(ctx.main_root) == integrate_branch:
        lock_info = read_lock_status(ctx)
        if lock_info.get("locked") and not args.force:
            lock_owner = str(lock_info.get("owner") or "")
            if not args.owner or lock_owner != args.owner.strip():
                raise SyncError(
                    f"Main-Checkout steht auf '{integrate_branch}' und Unity-Lock gehört '{lock_owner or '?'}'. "
                    f"Bitte zuerst `gate-abort` / `unlock` ausführen oder passenden --owner angeben.",
                    code=EXIT_CONFLICT,
                )
        if git_has_ref(ctx.main_root, "MERGE_HEAD"):
            run_git(ctx.main_root, ["merge", "--abort"])
        run_git(ctx.main_root, ["checkout", "main"], check=True)
    if git_has_ref(ctx.main_root, f"refs/heads/{integrate_branch}"):
        run_git(ctx.main_root, ["branch", "-D", integrate_branch], check=False)

    cleanup_info = _remove_worktree_and_refs(ctx, branch, force=args.force, base_ref=base_ref)
    deleted_remote = False
    if args.delete_remote:
        owner_gh, repo_gh = parse_github_owner_repo(ctx.main_root, "", "")
        deleted_remote = github_delete_remote_branch(
            ctx.main_root, owner_gh, repo_gh, branch, already_fetched=not args.no_fetch
        )
    emit(
        {"ok": True, "branch": branch, "deleted_remote_branch": deleted_remote, **cleanup_info},
        args.json,
        [
            f"CLEANUP_OK branch={branch} worktree_removed={bool(cleanup_info['removed_worktree'])} "
            f"local_branch_deleted={cleanup_info['deleted_local_branch']} remote_deleted={deleted_remote}"
        ],
    )
    return EXIT_OK


# ---------------------------------------------------------------------------
# Argument parser
# ---------------------------------------------------------------------------

def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(description="ZSE Parallel Worktree, Unity-Gate & GitHub PR Sync CLI")
    sub = p.add_subparsers(dest="command", required=True)

    p_start = sub.add_parser("start", help="Create branch + worktree + scope claim")
    p_start.add_argument("--type", choices=["bugs", "feat"], required=True)
    p_start.add_argument("--name", required=True, help="Short slug, e.g. pass11 or loot-filter")
    p_start.add_argument("--scope", required=True, help="Comma-separated paths or aliases (core,ui,coop,worldgen,...)")
    p_start.add_argument("--owner", default="", help="Optional owner label (defaults to <type>-<slug>)")
    p_start.add_argument("--worktree-root", default="", help="Override worktree root (default M:\\ZSE-Worktrees)")
    p_start.add_argument("--base", default="", help="Base git ref (default origin/main)")
    p_start.add_argument("--no-fetch", action="store_true")
    p_start.add_argument("--no-push", action="store_true")
    p_start.add_argument("--allow-overlap", action="store_true")
    p_start.add_argument("--json", action="store_true")
    p_start.set_defaults(func=cmd_start)

    p_status = sub.add_parser("status", help="Show lock, worktrees, claims, and remote branches")
    p_status.add_argument("--no-fetch", action="store_true")
    p_status.add_argument("--json", action="store_true")
    p_status.set_defaults(func=cmd_status)

    p_ov = sub.add_parser("overlap", help="Check diffs/scopes against active branches & claims")
    p_ov.add_argument("--branch", default="")
    p_ov.add_argument("--no-fetch", action="store_true")
    p_ov.add_argument("--json", action="store_true")
    p_ov.set_defaults(func=cmd_overlap)

    p_lock = sub.add_parser("lock", help="Acquire shared Unity/Main mutex")
    p_lock.add_argument("--owner", required=True)
    p_lock.add_argument("--branch", default="")
    p_lock.add_argument("--pid", type=int, default=0)
    p_lock.add_argument("--stale-minutes", type=int, default=DEFAULT_STALE_MINUTES)
    p_lock.add_argument("--force-stale", action="store_true")
    p_lock.add_argument("--json", action="store_true")
    p_lock.set_defaults(func=cmd_lock)

    p_unlock = sub.add_parser("unlock", help="Release shared Unity/Main mutex")
    p_unlock.add_argument("--owner", required=True)
    p_unlock.add_argument("--force", action="store_true")
    p_unlock.add_argument("--json", action="store_true")
    p_unlock.set_defaults(func=cmd_unlock)

    p_gate = sub.add_parser("gate", help="Merge origin/main + branch on integrate/<slug> under lock")
    p_gate.add_argument("--branch", required=True)
    p_gate.add_argument("--owner", required=True)
    p_gate.add_argument("--no-fetch", action="store_true")
    p_gate.add_argument("--allow-local", action="store_true")
    p_gate.add_argument("--json", action="store_true")
    p_gate.set_defaults(func=cmd_gate)

    p_gc = sub.add_parser(
        "gate-capture",
        help="Capture local Unity/scene/asset changes from main checkout onto branch, push, and re-gate",
    )
    p_gc.add_argument("--branch", required=True)
    p_gc.add_argument("--owner", required=True)
    p_gc.add_argument("--message", required=True, help="Commit message for captured changes on <branch>")
    p_gc.add_argument("--no-fetch", action="store_true")
    p_gc.add_argument("--allow-local", action="store_true")
    p_gc.add_argument("--json", action="store_true")
    p_gc.set_defaults(func=cmd_gate_capture)

    p_ga = sub.add_parser("gate-abort", help="Abort active gate and return main checkout to main")
    p_ga.add_argument("--branch", required=True)
    p_ga.add_argument("--owner", required=True)
    p_ga.add_argument("--unlock", action="store_true")
    p_ga.add_argument("--json", action="store_true")
    p_ga.set_defaults(func=cmd_gate_abort)

    p_land = sub.add_parser("land", help="Land verified branch onto origin/main (PR API or FF)")
    p_land.add_argument("--branch", required=True)
    p_land.add_argument("--owner", required=True)
    p_land.add_argument("--mode", choices=["pr", "ff"], default="pr")
    p_land.add_argument("--title", default="")
    p_land.add_argument("--body", default="")
    p_land.add_argument("--body-file", default="")
    p_land.add_argument("--github-owner", default="")
    p_land.add_argument("--github-repo", default="")
    p_land.add_argument("--keep-lock", action="store_true")
    p_land.add_argument("--no-fetch", action="store_true")
    p_land.add_argument("--json", action="store_true")
    p_land.set_defaults(func=cmd_land)

    p_cl = sub.add_parser("cleanup", help="Safely remove merged/abandoned worktree & claim")
    p_cl.add_argument("--branch", required=True)
    p_cl.add_argument("--owner", default="")
    p_cl.add_argument("--force", action="store_true")
    p_cl.add_argument("--delete-remote", action="store_true")
    p_cl.add_argument("--no-fetch", action="store_true")
    p_cl.add_argument("--json", action="store_true")
    p_cl.set_defaults(func=cmd_cleanup)

    return p


def main(argv: list[str] | None = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)
    try:
        return int(args.func(args))
    except SyncError as exc:
        if getattr(args, "json", False):
            print(json.dumps({"ok": False, "error": str(exc)}, ensure_ascii=False))
        else:
            print(f"ERROR: {exc}", file=sys.stderr)
        return exc.code


if __name__ == "__main__":
    raise SystemExit(main())
