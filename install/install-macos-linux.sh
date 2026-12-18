#!/usr/bin/env bash
set -euo pipefail
TARGET="" ; PROJECT_PATH="" ; DRY_RUN=0
while [[ $# -gt 0 ]]; do
  case "$1" in
    --target) TARGET="${2:-}"; shift 2 ;;
    --project-path) PROJECT_PATH="${2:-}"; shift 2 ;;
    --dry-run) DRY_RUN=1; shift ;;
    *) shift ;;
  esac
done
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
SKILL="$ROOT/skills/egress-path-audit"
case "$TARGET" in
  antigravity-plugin) DEST="$HOME/.gemini/config/plugins/egress-path-qa"; [[ $DRY_RUN -eq 1 ]] && echo "[DryRun] $DEST" || { rm -rf "$DEST"; mkdir -p "$DEST"; cp -R "$ROOT"/{plugin.json,AGENTS.md,GEMINI.md,CLAUDE.md,README.md,rules,templates,skills} "$DEST/"; echo "[OK] $DEST"; } ;;
  antigravity-skill) DEST="$HOME/.gemini/config/skills/egress-path-audit"; [[ $DRY_RUN -eq 1 ]] && echo "[DryRun] $DEST" || { rm -rf "$DEST"; mkdir -p "$(dirname "$DEST")"; cp -R "$SKILL" "$DEST"; echo "[OK] $DEST"; } ;;
  claude) DEST="$HOME/.claude/skills/egress-path-audit"; [[ $DRY_RUN -eq 1 ]] && echo "[DryRun] $DEST" || { rm -rf "$DEST"; mkdir -p "$(dirname "$DEST")"; cp -R "$SKILL" "$DEST"; echo "[OK] $DEST"; } ;;
  codex) DEST="$HOME/.codex/skills/egress-path-audit"; [[ $DRY_RUN -eq 1 ]] && echo "[DryRun] $DEST" || { rm -rf "$DEST"; mkdir -p "$(dirname "$DEST")"; cp -R "$SKILL" "$DEST"; echo "[OK] $DEST"; } ;;
  project) DEST="$PROJECT_PATH/.agents/skills/egress-path-audit"; [[ $DRY_RUN -eq 1 ]] && echo "[DryRun] $DEST" || { rm -rf "$DEST"; mkdir -p "$(dirname "$DEST")"; cp -R "$SKILL" "$DEST"; echo "[OK] $DEST"; } ;;
  *) echo "Invalid target"; exit 1 ;;
esac
