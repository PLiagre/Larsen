"""Les captures : une image par lot qui touche ce qu'on voit.

Une capture se range sur la branche orpheline `journal`, sous
`captures/<AAAA-MM-JJ>/`, et s'affiche par son adresse
`raw.githubusercontent.com` : c'est ce qu'un commentaire d'issue montre
partout, téléphone compris, sans Pages ni jeton. La branche n'a aucun
contrôle et ne déclenche aucune CI.

Seul le PC photographie : Unity dépose ses images, et le passage du lot les
publie par ici. Un lot du VPS (le cœur, les outils) ne montre rien à l'écran.
"""

from __future__ import annotations

from pathlib import Path
import re
import shutil
import subprocess
from typing import Callable

from .depot import Depot

BRANCHE = "journal"


def adresse(depot_github: str, chemin: str) -> str:
    return f"https://raw.githubusercontent.com/{depot_github}/{BRANCHE}/{chemin}"


def publier(depot: Depot, depot_github: str, fichiers: list[Path], dossier: str) -> list[str]:
    """Pousse les images sur la branche `journal` ; rend leurs adresses. Une
    publication à la fois (verrou « captures ») : les tours parallèles et le
    journal partagent le même worktree de la branche."""
    fichiers = [Path(f) for f in fichiers if Path(f).is_file()]
    if not fichiers:
        return []
    with depot.verrous.tenir("captures", attente=depot.ATTENTE_GIT):
        return _publier(depot, depot_github, fichiers, dossier)


def _publier(depot: Depot, depot_github: str, fichiers: list[Path], dossier: str) -> list[str]:
    chemin = depot.racine / ".atelier" / "journal"
    depot.git_code("worktree", "prune")
    if not (chemin / ".git").exists():
        chemin.parent.mkdir(parents=True, exist_ok=True)
        if depot.branche_distante(BRANCHE):
            depot.git("worktree", "add", "--force", "-B", BRANCHE, str(chemin), f"origin/{BRANCHE}")
        else:
            # La branche naît vide (git ≥ 2.42) : extraire master pour tout
            # effacer ensuite coûterait le dépôt entier, LFS compris.
            depot.git_code("branch", "-D", BRANCHE)
            depot.git("worktree", "add", "--orphan", "-b", BRANCHE, str(chemin))
            (chemin / "README.md").write_text(
                "# journal\n\nLes captures de la chaîne de Larsen, une par lot. Branche orpheline : "
                "aucun code, aucune CI.\n", encoding="utf-8")
    else:
        if depot.branche_distante(BRANCHE):
            depot.git("checkout", "--force", "-B", BRANCHE, f"origin/{BRANCHE}", cwd=chemin)
    cible = chemin / "captures" / dossier
    cible.mkdir(parents=True, exist_ok=True)
    rangees = []
    for f in fichiers:
        shutil.copy2(f, cible / f.name)
        rangees.append(f"captures/{dossier}/{f.name}")
    depot.enregistrer(chemin, f"Captures : {dossier}")
    depot.git_reseau("push", "--quiet", "origin", f"HEAD:refs/heads/{BRANCHE}", cwd=chemin)
    return [adresse(depot_github, r) for r in rangees]


# Où les images d'un lot sont rangées dans son chantier, pour celui qui le
# relit : il est en lecture seule et ne sait pas les sortir de la branche.
DOSSIER = Path(".atelier") / "captures"
# Au plus tant d'images par relecture, les plus récentes : chacune pèse dans
# ce que le relecteur lit.
IMAGES_MAX = 12
_CHEMIN_D_IMAGE = r"/(captures/[\w./-]+\.(?:png|jpe?g))"

Lecteur = Callable[[str], bytes]


def du_lot(commentaires: list[dict], depot_github: str) -> list[str]:
    """Les images du lot sur la branche `journal`, telles que les
    commentaires de sa PR les citent : leurs chemins dans la branche, de la
    plus ancienne à la plus récente, chacune une fois, `IMAGES_MAX` au plus.
    Une image republiée sous le même nom ne compte qu'à sa dernière citation."""
    motif = re.compile(re.escape(adresse(depot_github, "")).rstrip("/") + _CHEMIN_D_IMAGE)
    vues: dict[str, str] = {}
    for c in commentaires:
        for chemin in motif.findall(c.get("body") or ""):
            if ".." in chemin:
                continue
            nom = chemin.rsplit("/", 1)[-1]
            vues.pop(nom, None)
            vues[nom] = chemin
    return list(vues.values())[-IMAGES_MAX:]


def lire_sur_le_journal(depot: Depot, chemin: str) -> bytes:
    """Les octets d'une image de la branche `journal`, telle que le dernier
    `fetch` l'a reçue."""
    fini = subprocess.run(["git", "cat-file", "blob", f"origin/{BRANCHE}:{chemin}"], cwd=depot.racine,
                          capture_output=True, timeout=120)
    if fini.returncode != 0:
        raise OSError(fini.stderr.decode("utf-8", "replace").strip()[:200] or f"git cat-file : code {fini.returncode}")
    return fini.stdout


def rendre_lisibles(chantier: Path, chemins: list[str], lire: Lecteur) -> tuple[list[str], list[str]]:
    """Range dans `chantier/.atelier/captures/` les images dont on donne le
    chemin sur la branche `journal`. Rend (les fichiers rangés, relatifs au
    chantier ; les images qui n'ont pas pu l'être, avec leur raison)."""
    lisibles, illisibles = [], []
    for chemin in chemins:
        nom = chemin.rsplit("/", 1)[-1]
        try:
            contenu = lire(chemin)
            cible = Path(chantier) / DOSSIER / nom
            cible.parent.mkdir(parents=True, exist_ok=True)
            cible.write_bytes(contenu)
        except Exception as e:  # noqa: BLE001 — une image manquée se dit, elle ne casse pas la relecture
            illisibles.append(f"{nom} ({str(e)[:120]})")
            continue
        lisibles.append((DOSSIER / nom).as_posix())
    return lisibles, illisibles
