#!/usr/bin/env bash
# Installer ou vérifier la chaîne secondaire (Studio) sur le VPS, sans sudo.
# Rejouable : conserve la configuration existante et ne touche jamais aux clés API.
#
#   atelier/crons/installer_studio.sh [--installer-agy] [--a-sec]
#
# 1. vérifie ou installe Antigravity CLI (`agy` dans ~/.local/bin) ;
# 2. pose les permissions headless sûres dans ~/.gemini/antigravity-cli/settings.json
#    (jamais --dangerously-skip-permissions, useG1Credits=false, git push/gh refusés) ;
# 3. installe les dépendances Python des outils audio (`outils/requirements.txt`)
#    dans ~/.atelier/venv ;
# 4. joue `python3 -m atelier studio-veille`.
set -euo pipefail

_self="${BASH_SOURCE[0]}"
[ -L "$_self" ] && _self="$(readlink -f "$_self")"
CRONS="$(cd -P "$(dirname "$_self")" && pwd)"
# shellcheck source=lib.sh
. "$CRONS/lib.sh"
atelier_defauts
atelier_pythonpath
DEPOT="$(cd -P "$CRONS/../.." && pwd)"

installer_agy=0
a_sec=0
while (( $# )); do
  case "$1" in
    --installer-agy) installer_agy=1; shift ;;
    --a-sec) a_sec=1; shift ;;
    -h|--help) sed -n '2,12p' "$_self"; exit 0 ;;
    *) dire "argument inconnu : $1"; exit 2 ;;
  esac
done

echo "═══ la chaîne secondaire (Studio) : installation VPS ═══"
echo "    dépôt $DEPOT"

echo "[1] Antigravity CLI (agy)"
if command -v agy >/dev/null 2>&1; then
  echo "    déjà installé : $(agy --version 2>/dev/null | head -n 1 || echo ok)"
elif (( installer_agy )); then
  if (( a_sec )); then
    echo "    (à sec) curl -fsSL https://antigravity.google/cli/install.sh | bash"
  else
    curl -fsSL https://antigravity.google/cli/install.sh | bash
    echo "    installé — lance ensuite 'agy' une fois en interactif (SSH accepté) pour connecter ton compte Google AI Pro/Ultra."
  fi
else
  echo "    absent : relance avec --installer-agy ou exécute : curl -fsSL https://antigravity.google/cli/install.sh | bash"
fi

echo "[2] permissions headless Antigravity (~/.gemini/antigravity-cli/settings.json)"
settings="$HOME/.gemini/antigravity-cli/settings.json"
if (( a_sec )); then
  echo "    (à sec) mettrait à jour $settings (useG1Credits=false, permissions ciblées)"
else
  mkdir -p "$(dirname "$settings")"
  python3 - "$settings" "$DEPOT" <<'PY'
import json
from pathlib import Path
import sys

chemin = Path(sys.argv[1])
depot = sys.argv[2]
doc = {}
if chemin.is_file():
    try:
        doc = json.loads(chemin.read_text(encoding="utf-8"))
    except ValueError:
        doc = {}

# Aucun dépassement automatique en crédits payants hors forfait.
doc["useG1Credits"] = False
doc.setdefault("agentMode", "accept-edits")
trusted = list(doc.get("trustedWorkspaces") or [])
if depot not in trusted:
    trusted.append(depot)
doc["trustedWorkspaces"] = trusted

perms = doc.setdefault("permissions", {})
allow = list(perms.get("allow") or [])
for regle in (
    "write_file(assets/)",
    "write_file(musique/depot/)",
    "command(python3 -m outils.assets.verifier*)",
    "command(python3 -m pytest outils/assets/tests*)",
):
    if regle not in allow:
        allow.append(regle)
perms["allow"] = allow

deny = list(perms.get("deny") or [])
for regle in (
    "command(git push*)",
    "command(git commit*)",
    "command(gh *)",
    "write_file(atelier/)",
    "write_file(.github/)",
    "write_file(coeur/)",
    "write_file(atelier.toml)",
):
    if regle not in deny:
        deny.append(regle)
perms["deny"] = deny

chemin.write_text(json.dumps(doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
PY
  echo "    écrit : $settings"
fi

echo "[3] dépendances Python d'outils/assets"
if [[ -f "$DEPOT/outils/requirements.txt" ]]; then
  if (( a_sec )); then
    echo "    (à sec) pip install -r $DEPOT/outils/requirements.txt"
  elif [[ -x "$HOME/.atelier/venv/bin/python3" ]]; then
    "$HOME/.atelier/venv/bin/python3" -m pip install --quiet -r "$DEPOT/outils/requirements.txt"
    echo "    à jour dans ~/.atelier/venv"
  else
    echo "    venv absent : lance d'abord atelier/crons/installer.sh"
  fi
fi

echo "[4] veille de la chaîne secondaire"
sans_cles python3 -m atelier --projet "$DEPOT" studio-veille || true
