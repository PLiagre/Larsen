"""Les gestes git du pilote, sur un vrai dépôt : une origine nue et sa copie,
dans le dossier du test. Ce qui se juge ici : une coupure du réseau ne fait
ni tomber un geste du premier coup, ni perdre le travail d'un passage."""

from pathlib import Path
import subprocess

import pytest

from atelier import depot as depot_mod
from atelier.depot import Depot, DepotErreur

RESET = "fatal: unable to access 'https://github.com/moi/essai.git/': Recv failure: Connection was reset"


def _git(dossier: Path, *args: str) -> str:
    fini = subprocess.run(["git", "-c", "user.name=essai", "-c", "user.email=essai@example.invalid", *args],
                          cwd=dossier, capture_output=True, text=True, encoding="utf-8", errors="replace")
    assert fini.returncode == 0, fini.stderr
    return fini.stdout.strip()


@pytest.fixture
def copie(tmp_path):
    """Une origine nue qui porte `master`, et la copie d'où tourne le pilote."""
    origine = tmp_path / "origine.git"
    _git(tmp_path, "init", "--quiet", "--bare", "--initial-branch=master", str(origine))
    racine = tmp_path / "copie"
    _git(tmp_path, "clone", "--quiet", str(origine), str(racine))
    (racine / "LISEZ.md").write_text("le jeu\n", encoding="utf-8")
    _git(racine, "add", "-A")
    _git(racine, "commit", "--quiet", "-m", "le départ")
    _git(racine, "push", "--quiet", "origin", "HEAD:refs/heads/master")
    _git(racine, "fetch", "--quiet", "origin")
    return racine, origine


@pytest.fixture
def sans_pause(monkeypatch):
    pauses = []
    monkeypatch.setattr(depot_mod, "dormir", pauses.append)
    return pauses


class _Reseau:
    """Le vrai git, sauf les poussées et les fetch que le test fait tomber."""

    def __init__(self, pannes: int, verbe: str = "push", erreur: str = RESET):
        self.pannes, self.verbe, self.erreur = pannes, verbe, erreur
        self.essais = 0

    def __call__(self, argv, cwd):
        if argv[1] == self.verbe:
            self.essais += 1
            if self.essais <= self.pannes:
                return 128, "", self.erreur
        return depot_mod.executer(argv, cwd)


def _etape(depot: Depot, chemin: Path, nom: str, texte: str) -> str:
    (chemin / nom).write_text(texte, encoding="utf-8")
    return depot.enregistrer(chemin, f"Lot #7 — {nom}")


def test_une_poussee_que_le_reseau_coupe_est_rejouee(copie, sans_pause):
    racine, origine = copie
    reseau = _Reseau(pannes=2)
    depot = Depot(racine, "master", executeur=reseau, nom="essai", email="essai@example.invalid")
    chemin = depot.preparer(7, "lot/7-la-parade")
    sha = _etape(depot, chemin, "parade.txt", "120 ms\n")

    depot.pousser(chemin, "lot/7-la-parade")

    assert reseau.essais == 3 and sans_pause == list(depot_mod.PAUSES_DU_RESEAU)
    assert _git(origine, "rev-parse", "refs/heads/lot/7-la-parade") == sha


def test_une_poussee_refusee_pour_une_autre_raison_tombe_tout_de_suite(copie, sans_pause):
    racine, _ = copie
    reseau = _Reseau(pannes=9, erreur="! [rejected] HEAD -> lot/7-la-parade (non-fast-forward)")
    depot = Depot(racine, "master", executeur=reseau, nom="essai", email="essai@example.invalid")
    chemin = depot.preparer(7, "lot/7-la-parade")
    _etape(depot, chemin, "parade.txt", "120 ms\n")

    with pytest.raises(DepotErreur, match="rejected"):
        depot.pousser(chemin, "lot/7-la-parade")
    assert reseau.essais == 1 and sans_pause == [], "rejouer un refus ne le lèverait pas"


def test_un_reseau_qui_ne_revient_pas_finit_par_se_dire(copie, sans_pause):
    racine, _ = copie
    reseau = _Reseau(pannes=9, verbe="fetch")
    depot = Depot(racine, "master", executeur=reseau)

    with pytest.raises(DepotErreur, match="Connection was reset"):
        depot.fetch()
    assert reseau.essais == len(depot_mod.PAUSES_DU_RESEAU) + 1


def test_une_etape_enregistree_sans_etre_poussee_repart_au_passage_suivant(copie, sans_pause):
    """Le défaut payé : la poussée d'une étape tombe, le passage suivant remet
    le chantier sur l'origine, et le travail du meneur est refait de zéro."""
    racine, origine = copie
    depot = Depot(racine, "master", nom="essai", email="essai@example.invalid")
    chemin = depot.preparer("pc", "lot/7-la-parade")
    premiere = _etape(depot, chemin, "parade.txt", "120 ms\n")
    depot.pousser(chemin, "lot/7-la-parade")

    # L'étape suivante est enregistrée, et le réseau tombe pour toute sa poussée.
    depot._executer = _Reseau(pannes=len(depot_mod.PAUSES_DU_RESEAU) + 1)
    perdue = _etape(depot, chemin, "garde.txt", "0,40 s\n")
    with pytest.raises(DepotErreur):
        depot.pousser(chemin, "lot/7-la-parade")
    assert _git(origine, "rev-parse", "refs/heads/lot/7-la-parade") == premiere

    # Le passage suivant, réseau revenu : l'étape repart, rien n'est refait.
    depot._executer = depot_mod.executer
    chemin = depot.preparer("pc", "lot/7-la-parade")

    assert _git(origine, "rev-parse", "refs/heads/lot/7-la-parade") == perdue
    assert depot.tete(chemin) == perdue and (chemin / "garde.txt").read_text(encoding="utf-8") == "0,40 s\n"


def _poussee_tombee(depot: Depot, chemin: Path, branche: str, nom: str, texte: str) -> str:
    """Une étape enregistrée dont la poussée tombe à chaque essai."""
    sha = _etape(depot, chemin, nom, texte)
    depot._executer = _Reseau(pannes=99)
    with pytest.raises(DepotErreur):
        depot.pousser(chemin, branche)
    depot._executer = depot_mod.executer
    return sha


def test_tant_que_l_origine_ne_repond_pas_la_revision_reste_dans_le_chantier(copie, sans_pause):
    racine, _ = copie
    depot = Depot(racine, "master", nom="essai", email="essai@example.invalid")
    chemin = depot.preparer("pc", "lot/7-la-parade")
    gardee = _poussee_tombee(depot, chemin, "lot/7-la-parade", "parade.txt", "120 ms\n")

    depot._executer = _Reseau(pannes=99)
    with pytest.raises(DepotErreur):
        depot.preparer("pc", "lot/7-la-parade")

    assert _git(chemin, "rev-parse", "HEAD") == gardee, "le passage attend ; le travail n'est pas effacé"


def test_ce_qui_n_est_pas_enregistre_est_toujours_efface(copie):
    racine, _ = copie
    depot = Depot(racine, "master", nom="essai", email="essai@example.invalid")
    chemin = depot.preparer("pc", "lot/7-la-parade")
    (chemin / "brouillon.txt").write_text("un passage tombé en route\n", encoding="utf-8")

    chemin = depot.preparer("pc", "lot/7-la-parade")

    assert not (chemin / "brouillon.txt").exists()


def test_un_commit_que_le_pilote_n_a_pas_voulu_pousser_ne_part_pas(copie):
    """Un agent n'enregistre rien lui-même. S'il le fait quand même, son
    commit n'a pas passé le tri du pilote : il ne part pas à sa place."""
    racine, origine = copie
    depot = Depot(racine, "master", nom="essai", email="essai@example.invalid")
    chemin = depot.preparer(7, "lot/7-la-parade")
    (chemin / "atelier.toml").write_text("# réécrit par l'agent\n", encoding="utf-8")
    _git(chemin, "add", "-A")
    _git(chemin, "commit", "--quiet", "-m", "fait par l'agent")

    chemin = depot.preparer(7, "lot/7-la-parade")

    assert "lot/7-la-parade" not in _git(origine, "branch", "--list")
    assert not (chemin / "atelier.toml").exists()


def test_la_revision_d_un_autre_lot_ne_part_sous_aucun_nom(copie, sans_pause):
    """Un chantier du PC passe d'un lot au suivant : ce qu'il porte encore du
    premier n'est pas le travail du second."""
    racine, origine = copie
    depot = Depot(racine, "master", nom="essai", email="essai@example.invalid")
    chemin = depot.preparer("pc", "lot/7-la-parade")
    _poussee_tombee(depot, chemin, "lot/7-la-parade", "parade.txt", "120 ms\n")

    chemin = depot.preparer("pc", "lot/8-le-dash")

    assert _git(origine, "branch", "--list") == "* master"
    assert not (chemin / "parade.txt").exists()
    # Et le chantier ne garde pas la note : revenu au premier lot, il repart de l'origine.
    chemin = depot.preparer("pc", "lot/7-la-parade")
    assert _git(origine, "branch", "--list") == "* master" and not (chemin / "parade.txt").exists()


def test_une_revision_qui_a_diverge_de_l_origine_se_remet_a_zero(copie, sans_pause):
    racine, origine = copie
    depot = Depot(racine, "master", nom="essai", email="essai@example.invalid")
    chemin = depot.preparer("pc", "lot/7-la-parade")
    _etape(depot, chemin, "parade.txt", "120 ms\n")
    depot.pousser(chemin, "lot/7-la-parade")
    # Le chantier garde une révision à pousser, et l'origine a pris une autre suite.
    _poussee_tombee(depot, chemin, "lot/7-la-parade", "locale.txt", "restée ici\n")
    autre = racine.parent / "autre"
    _git(racine.parent, "clone", "--quiet", "--branch", "lot/7-la-parade", str(origine), str(autre))
    (autre / "distante.txt").write_text("venue d'ailleurs\n", encoding="utf-8")
    _git(autre, "add", "-A")
    _git(autre, "commit", "--quiet", "-m", "une autre suite")
    _git(autre, "push", "--quiet", "origin", "HEAD:refs/heads/lot/7-la-parade")
    depot.fetch()

    chemin = depot.preparer("pc", "lot/7-la-parade")

    assert (chemin / "distante.txt").exists() and not (chemin / "locale.txt").exists()
