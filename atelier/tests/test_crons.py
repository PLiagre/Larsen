"""La cadence : qui se réveille à quelle minute. Joué par bash, comme le cron."""

from __future__ import annotations

from pathlib import Path
import shutil
import subprocess
import sys

import pytest

from conftest import RACINE

PROFIL = RACINE / "atelier" / "crons" / "profils" / "jour.sh"
# Sous Windows, `bash` du PATH est souvent le lanceur de WSL : on prend Git Bash.
_GIT_BASH = Path("C:/Program Files/Git/bin/bash.exe")
BASH = str(_GIT_BASH) if sys.platform.startswith("win") and _GIT_BASH.exists() else shutil.which("bash")
pytestmark = pytest.mark.skipif(BASH is None or (sys.platform.startswith("win") and not _GIT_BASH.exists()),
                                reason="pas de bash utilisable")


def _roles(quand: str, jour_semaine: str = "3") -> list[str]:
    # `date +%u` est remplacé : le jour de la semaine se choisit, il ne s'attend pas.
    script = f'date() {{ echo {jour_semaine}; }}; . "{PROFIL.as_posix()}"; roles_du_moment "{quand}"'
    fini = subprocess.run([BASH, "-c", script], capture_output=True, text=True, check=True)
    return fini.stdout.split()


@pytest.mark.parametrize("quand,roles", [
    ("06:45", ["veille"]),
    ("07:15", ["journal"]),
    ("07:20", ["pilote"]),
    ("07:21", ["pilote"]),
    ("07:22", ["pilote"]),
    ("07:23", ["demo"]),
    ("07:27", ["studio"]),
    ("00:00", ["pilote"]),
    ("23:58", ["pilote"]),
    ("23:59", ["pilote"]),
])
def test_qui_se_reveille(quand, roles):
    assert _roles(quand) == roles


def test_la_demo_se_regarde_toutes_les_dix_minutes_tous_les_jours():
    """Le défaut : la démo ne se figeait que le vendredi à 18:15, et une étape finie le dimanche attendait cinq jours."""
    for jour in ("1", "5", "7"):
        assert _roles("18:13", jour) == ["demo"]
        assert _roles("03:03", jour) == ["demo"]
    assert _roles("18:23") == ["demo"] and _roles("18:19") == ["pilote"]


def test_le_studio_passe_toutes_les_dix_minutes_sans_collision():
    """La chaîne secondaire d'assets se réveille aux minutes :x7, sans jamais
    chevaucher le pilote, la démo (:x3), la veille (06:45) ou le journal (07:15)."""
    heure = [f"10:{m:02d}" for m in range(60)]
    studio_tours = [q for q in heure if "studio" in _roles(q)]
    assert studio_tours == ["10:07", "10:17", "10:27", "10:37", "10:47", "10:57"]
    for q in studio_tours:
        assert _roles(q) == ["studio"], f"collision sur {q}"
    assert _roles("18:17") == ["studio"]


def test_le_prochain_reveil():
    script = (f'. "{PROFIL.as_posix()}"; prochain_reveil 07:21; prochain_reveil 07:22; '
              'prochain_reveil 23:59; prochain_reveil 09:08; prochain_reveil 06:44; prochain_reveil 07:14')
    fini = subprocess.run([BASH, "-c", script], capture_output=True, text=True, check=True)
    assert fini.stdout.split("\n")[:6] == ["07:22 pilote", "07:24 pilote", "00:00 pilote", "09:09 pilote",
                                            "06:46 pilote", "07:16 pilote"]


def test_le_pilote_passe_a_chaque_minute_que_personne_d_autre_ne_prend():
    """Le défaut payé : à un tour toutes les deux minutes, chaque geste d'un lot attendait une minute en
    moyenne, dix par lot. Le répartiteur lance les rôles d'une minute l'un après l'autre : le pilote ne
    partage donc jamais la sienne, il attendrait derrière la démo ou le studio."""
    heure = [f"10:{m:02d}" for m in range(60)]
    tours = [q for q in heure if "pilote" in _roles(q)]
    assert len(tours) == 48
    assert all(_roles(q) == ["pilote"] for q in tours)
    assert all(_roles(q) for q in heure), "aucune minute sans réveil"
    assert _roles("06:45") == ["veille"] and _roles("07:15") == ["journal"]


def test_les_scripts_que_cron_et_le_proprietaire_lancent_sont_executables_dans_git():
    """Le défaut : entrés dans le dépôt depuis Windows, ils étaient en 100644, et le VPS répondait
    « Permission denied » à l'installeur comme à cron. Un script qui se lance porte un shebang ; ceux que
    d'autres lisent (`lib.sh`, les profils) n'en portent pas."""
    import subprocess

    crons = RACINE / "atelier" / "crons"
    sortie = subprocess.run(["git", "ls-files", "-s", "--", "atelier/crons"], cwd=RACINE, capture_output=True,
                            text=True, encoding="utf-8", check=True).stdout
    modes = {ligne.split("\t", 1)[1]: ligne.split()[0] for ligne in sortie.splitlines()}
    lances = [f for f in sorted(crons.rglob("*")) if f.is_file() and f.read_bytes().startswith(b"#!")]
    assert len(lances) >= 4, "le répartiteur, le tour, l'installeur et la boucle au moins"
    for script in lances:
        chemin = script.relative_to(RACINE).as_posix()
        assert modes.get(chemin) == "100755", f"{chemin} est en {modes.get(chemin)} : git update-index --chmod=+x {chemin}"
