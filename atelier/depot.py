"""Les gestes git du pilote, dans le dossier de travail d'un lot.

Un lot travaille dans un worktree du dépôt, sous `.atelier/chantiers/<issue>`
(ignoré par git) : la copie principale reste sur la base, et c'est d'elle
que tourne le pilote. Seul le pilote commit et pousse ; l'agent n'a édité
que des fichiers.

Plusieurs tours du pilote tournent en même temps, chacun sur son lot : les
worktrees partagent les références et les objets du dépôt. Chaque geste git
passe donc sous le verrou « git » (`verrous.py`), un à la fois ; un geste
dure quelques secondes, l'agent travaille entre deux.
"""

from __future__ import annotations

import os
from pathlib import Path
import re
import shutil
import subprocess
import time
from typing import Callable

from .verrous import AucunVerrou

Executeur = Callable[[list[str], Path], tuple[int, str, str]]


class DepotErreur(RuntimeError):
    pass


# Ce que git écrit quand le réseau a flanché entre la machine et l'origine :
# la même commande, rejouée un instant plus tard, passe.
_PANNE_DE_RESEAU = re.compile(
    r"unable to access|Could not resolve host|Connection (?:was )?reset|Connection timed out|Connection refused|"
    r"Recv failure|Send failure|remote end hung up|early EOF|RPC failed|HTTP 5\d\d|returned error: 5\d\d|"
    r"Operation timed out|gnutls_handshake|schannel|SSL_ERROR|unexpected disconnect", re.I)
# Les attentes, en secondes, avant de rejouer un geste que le réseau a fait tomber.
PAUSES_DU_RESEAU = (5, 20)
dormir = time.sleep
# La référence, propre à chaque chantier, de la révision que le pilote y a
# enregistrée et n'a pas encore réussi à pousser.
A_POUSSER = "refs/worktree/a-pousser"


def executer(argv: list[str], cwd: Path) -> tuple[int, str, str]:
    fini = subprocess.run(argv, cwd=cwd, capture_output=True, text=True,
                          encoding="utf-8", errors="replace", timeout=600)
    return fini.returncode, fini.stdout, fini.stderr


class Depot:
    # Un geste git qui attend plus que ceci qu'un autre finisse le sien : un
    # tour est bloqué, et on le dit au lieu d'attendre sans fin.
    ATTENTE_GIT = 900

    def __init__(self, racine: Path, base: str, *, executeur: Executeur = executer,
                 nom: str | None = None, email: str | None = None, verrous=None):
        self.racine = Path(racine).resolve()
        self.base = base
        self._executer = executeur
        self.verrous = verrous or AucunVerrou()
        self.nom = nom or os.environ.get("ATELIER_GIT_NOM", "atelier")
        self.email = email or os.environ.get("ATELIER_GIT_EMAIL", "")

    # --------------------------------------------------------------- bas
    def git_code(self, *args: str, cwd: Path | None = None) -> tuple[int, str, str]:
        with self.verrous.tenir("git", attente=self.ATTENTE_GIT):
            return self._executer(["git", *args], Path(cwd or self.racine))

    def git(self, *args: str, cwd: Path | None = None) -> str:
        code, out, err = self.git_code(*args, cwd=cwd)
        if code != 0:
            raise DepotErreur(f"git {' '.join(args[:3])} : {(err or out).strip()[:400]}")
        return out

    def git_reseau(self, *args: str, cwd: Path | None = None) -> str:
        """Un geste git qui parle à l'origine (`fetch`, `push`). Une coupure
        du réseau ne le fait pas tomber du premier coup : il est rejoué après
        chaque pause de `PAUSES_DU_RESEAU`, hors du verrou « git ». Tout autre
        refus (une poussée rejetée, un droit qui manque) tombe tout de suite."""
        for pause in (*PAUSES_DU_RESEAU, None):
            code, out, err = self.git_code(*args, cwd=cwd)
            if code == 0:
                return out
            if pause is None or not _PANNE_DE_RESEAU.search(err or out):
                break
            dormir(pause)
        raise DepotErreur(f"git {' '.join(args[:3])} : {(err or out).strip()[:400]}")

    # ---------------------------------------------------------- chantiers
    def chantier(self, nom: str | int) -> Path:
        return self.racine / ".atelier" / "chantiers" / str(nom)

    def fetch(self) -> None:
        self.git_reseau("fetch", "--quiet", "--prune", "origin")

    def branche_distante(self, branche: str) -> bool:
        code, _, _ = self.git_code("rev-parse", "--verify", "--quiet", f"refs/remotes/origin/{branche}")
        return code == 0

    def preparer(self, nom: str | int, branche: str) -> Path:
        """Le worktree du lot, sur sa branche, à jour de l'origine.

        La branche part de la base si elle n'existe pas encore sur l'origine.
        Ce qui traînait dans le worktree d'un tour précédent est effacé, sauf
        la révision que le pilote y avait enregistrée sans réussir à la
        pousser : elle repart d'abord vers l'origine. C'est le travail d'un
        passage, et l'effacer le ferait refaire.
        """
        chemin = self.chantier(nom)
        self.git("worktree", "prune")
        if (chemin / ".git").exists():
            self._rattraper_la_poussee(chemin, branche)
        depart = f"origin/{branche}" if self.branche_distante(branche) else f"origin/{self.base}"
        if not (chemin / ".git").exists():
            chemin.parent.mkdir(parents=True, exist_ok=True)
            self.git("worktree", "add", "--force", "-B", branche, str(chemin), depart)
        else:
            self.git("checkout", "--force", "-B", branche, depart, cwd=chemin)
            self.git("reset", "--hard", depart, cwd=chemin)
            self.git("clean", "-fd", cwd=chemin)
        return chemin

    def _rattraper_la_poussee(self, chemin: Path, branche: str) -> None:
        """Pousse la révision que `pousser` avait notée dans ce chantier sans
        arriver au bout : le réseau est tombé après l'enregistrement.
        Seulement si le chantier en est resté là, sur cette branche, et que
        la révision prolonge l'origine ; tout autre commit resté ici (un
        autre lot, une histoire qui a divergé, un commit que le pilote n'a
        pas fait) est remis à zéro comme le reste. Si l'origine ne répond
        toujours pas, l'erreur remonte : le passage attend, et la révision
        reste là pour le suivant."""
        code, notee, _ = self.git_code("rev-parse", "--verify", "--quiet", A_POUSSER, cwd=chemin)
        if code != 0:
            return
        _, courante, _ = self.git_code("symbolic-ref", "--quiet", "--short", "HEAD", cwd=chemin)
        _, tete, _ = self.git_code("rev-parse", "HEAD", cwd=chemin)
        origine = f"origin/{branche}" if self.branche_distante(branche) else f"origin/{self.base}"
        if (courante.strip() == branche and tete.strip() == notee.strip()
                and self.git_code("merge-base", "--is-ancestor", origine, "HEAD", cwd=chemin)[0] == 0):
            self.pousser(chemin, branche)
        else:
            self.git_code("update-ref", "-d", A_POUSSER, cwd=chemin)

    def retirer(self, nom: str | int) -> None:
        chemin = self.chantier(nom)
        if (chemin / ".git").exists():
            self.git_code("worktree", "remove", "--force", str(chemin))
        if chemin.exists():
            shutil.rmtree(chemin, ignore_errors=True)
        self.git_code("worktree", "prune")

    # ------------------------------------------------------- changements
    def changements(self, chemin: Path) -> list[str]:
        sortie = self.git("status", "--porcelain", "-z", "--untracked-files=all", cwd=chemin)
        fichiers = []
        morceaux = sortie.split("\0")
        i = 0
        while i < len(morceaux):
            entree = morceaux[i]
            i += 1
            if len(entree) < 4:
                continue
            code, nom = entree[:2], entree[3:]
            if code[0] in "RC":  # renommage : le nom d'origine suit
                i += 1
            fichiers.append(nom)
        return fichiers

    def annuler(self, chemin: Path, fichiers: list[str]) -> None:
        """Remet ces fichiers comme la tête les porte ; efface les nouveaux."""
        suivis = set(self.git("ls-files", "-z", cwd=chemin).split("\0"))
        for f in fichiers:
            if f in suivis:
                self.git("checkout", "HEAD", "--", f, cwd=chemin)
            else:
                cible = Path(chemin) / f
                if cible.is_file():
                    cible.unlink()

    def enregistrer(self, chemin: Path, message: str, *, vide: bool = False) -> str:
        """Enregistre tout ce qui a changé. `vide` : même si rien n'a changé —
        le plan d'un lot ouvre sa PR sans toucher un fichier."""
        self.git("add", "-A", cwd=chemin)
        identite = ["-c", f"user.name={self.nom}"] + (["-c", f"user.email={self.email}"] if self.email else [])
        self.git(*identite, "commit", "--quiet", *(["--allow-empty"] if vide else []), "-m", message, cwd=chemin)
        return self.git("rev-parse", "HEAD", cwd=chemin).strip()

    def pousser(self, chemin: Path, branche: str) -> None:
        """Pousse la tête du chantier sur `branche`. La révision est d'abord
        notée dans le chantier : si la poussée tombe, `preparer` la retrouve
        au passage suivant au lieu de l'effacer."""
        self.git("update-ref", A_POUSSER, "HEAD", cwd=chemin)
        self.git_reseau("push", "--quiet", "-u", "origin", f"HEAD:refs/heads/{branche}", cwd=chemin)
        self.git_code("update-ref", "-d", A_POUSSER, cwd=chemin)

    def tete(self, chemin: Path) -> str:
        return self.git("rev-parse", "HEAD", cwd=chemin).strip()

    # ------------------------------------------------------------ fusion
    def fusionner_base(self, chemin: Path) -> list[str]:
        """Fusionne l'origine de la base. Rend les fichiers en conflit (vide :
        fusion propre, déjà enregistrée)."""
        identite = ["-c", f"user.name={self.nom}"] + (["-c", f"user.email={self.email}"] if self.email else [])
        code, _, _ = self.git_code(*identite, "merge", "--no-edit", f"origin/{self.base}", cwd=chemin)
        if code == 0:
            return []
        conflits = self.git("diff", "--name-only", "--diff-filter=U", cwd=chemin).split()
        if not conflits:
            raise DepotErreur(f"la fusion de origin/{self.base} a échoué sans conflit lisible")
        return conflits

    def marqueurs_restants(self, chemin: Path, fichiers: list[str]) -> list[str]:
        restants = []
        for f in fichiers:
            cible = Path(chemin) / f
            if cible.is_file():
                texte = cible.read_text(encoding="utf-8", errors="replace")
                if any(l.startswith(("<<<<<<< ", ">>>>>>> ")) or l == "=======" for l in texte.splitlines()):
                    restants.append(f)
        return restants

    def conclure_fusion(self, chemin: Path) -> str:
        self.git("add", "-A", cwd=chemin)
        identite = ["-c", f"user.name={self.nom}"] + (["-c", f"user.email={self.email}"] if self.email else [])
        self.git(*identite, "commit", "--quiet", "--no-edit", cwd=chemin)
        return self.tete(chemin)

    # ------------------------------------------------------------ lecture
    def en_retard(self, chemin: Path) -> bool:
        """La base a-t-elle des commits que la branche n'a pas ?"""
        sortie = self.git("rev-list", "--count", f"HEAD..origin/{self.base}", cwd=chemin).strip()
        return int(sortie or 0) > 0

    def diff_base(self, chemin: Path) -> str:
        return self.git("diff", f"origin/{self.base}...HEAD", cwd=chemin)

    def fichiers_du_lot(self, chemin: Path) -> list[str]:
        return self.git("diff", "--name-only", f"origin/{self.base}...HEAD", cwd=chemin).split()

    def etats_du_lot(self, chemin: Path) -> list[tuple[str, str]]:
        """Chaque fichier que le lot change, avec son état (`A` ajouté, `M`
        modifié, `D` retiré, `R` renommé) : c'est de là qu'on lit les tests
        existants qu'un lot touche."""
        lus = []
        for ligne in self.git("diff", "--name-status", f"origin/{self.base}...HEAD", cwd=chemin).splitlines():
            morceaux = ligne.split("	")
            if len(morceaux) >= 2:
                lus.append((morceaux[0], morceaux[1]))
        return lus
