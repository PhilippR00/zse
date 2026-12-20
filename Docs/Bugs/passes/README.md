# ZSE Bugfix-Pass-Logs (konfliktfrei)

Jeder Bugfix-Pass legt hier **eine eigene kleine Markdown-Datei** an statt `Docs/Bugs/BUGLOG.md` parallel zu editieren.
Dadurch bleiben parallele `/zse-bugs`- und `/zse-feature`-Worktrees merge-konfliktfrei.

## Dateiname

`YYYY-MM-DD-<slug>.md` (z. B. `2026-12-21-pass-11-hub-ui.md`)

## Vorlage

```markdown
# Bugfix-Pass: <slug> (YYYY-MM-DD)

- Branch: `fix/<slug>` · PR: `#<nr>` · Commit auf `main`: `<short-sha>`
- Verifikation: `X/X` grün · Console `0 Errors / 0 Warnings` · `netcode list_worlds == []`

| Issue | Bereich | Ursache & Fix | Commit | Verifikation |
|---|---|---|---|---|
| `#43` | UI / Hub | Kurzbeschreibung | `<sha>` | PlayMode + Screenshot |
```

`Docs/Bugs/BUGLOG.md` bleibt das historische Gesamtarchiv (Regeln §1 & Pässe 1–11) und wird bei Parallelbetrieb **nicht** auf Arbeits-Branches geändert.
