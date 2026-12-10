"""L'étape se montre et se décide, sur son issue : la démo dès qu'elle est vidée, l'étape suivante d'avance.

Le défaut que ces tests gardent : le palier suivant se décidait hors de la
chaîne, et rien ne reliait ce que le propriétaire avait dit en jouant aux lots
ouverts le lundi. Tout se dit maintenant sur l'issue du palier : la note de
démo, la note du propriétaire, la proposition du CTO, le « oui ».
"""

from __future__ import annotations

from dataclasses import replace
from datetime import timedelta
import json
from pathlib import Path

import pytest

from atelier import consignes, lots, palier
from atelier.lots import Lot
from atelier.projet import charger

from conftest import MAINTENANT, PALIER, Agents, piloter

FICHE = "## Ce que je joue de plus\nJe lève une armée.\n\n## Ce que je vois à la démo\nUne armée sur la carte.\n"
QUOTA = {"code": 1, "brut": "", "erreur": "You've hit your 5-hour limit"}
NOTE = {"texte": "## Quoi essayer\nLève une armée, puis marche sur Biskra.\n\n## Ce qui marche\nLa levée.\n\n"
                 "## Ce qui manque\nLa caserne.\n\n## À revoir à la démo\nRien.\n\n## Ce que l'étape a coûté\nPeu."}
PLAN = {"sortie": {"decision": "plan", "resume": "La paix.", "etapes": [
    {"titre": "Le traité", "quoi": "paix.py", "qui": "chef", "tests": "test_paix.py"}]}}
SUIVANT = "Palier 2 — La paix et les alliés"


def _fiche(titre, piste, **plus):
    return {"titre": titre, "piste": piste, "machine": "vps", "meneur": "chef", "joueur": f"Je joue : {titre}.",
            "samedi": f"Je vois : {titre}.", "regle": "Niveau 2.", "preuves": ["py -m pytest jeu/sim/tests/test_paix.py -q"],
            **plus}


def _proposition(*fiches, **plus):
    """Ce que rend le CTO pour le palier suivant : par défaut, un lot par piste, l'écran après la règle."""
    fiches = fiches or (_fiche("Traiter la paix", "monde"), _fiche("Les murs vus de la ville", "ville", machine="pc"),
                        _fiche("L'écran des relations", "interface", machine="pc", meneur="developpeur", apres=[1]))
    return {"sortie": {"palier_atteint": True, "titre": "La paix et les alliés", "but": "Le joueur traite la paix.",
                       "note": "La paix d'abord ; l'argent est reporté.", "fiches": list(fiches), **plus}}


@pytest.fixture
def gh(gh):
    """Un GitHub où le palier 1 a son issue, la #5."""
    gh.ajouter_issue(5, PALIER, ("palier",), corps="Ses lots : #10, #11, #12")
    return gh


def _semaine(gh):
    """Les lots du palier 1 : un livré, un en cours, un arrêté, un pas commencé ; et un lot d'un autre palier."""
    gh.ajouter_issue(10, "Lever une armée", ("lot", "livre", "monde"), corps=FICHE, etat="CLOSED")
    gh.ajouter_pr(50, "lot/10-lever-une-armee", etat="MERGED", commentaires=[
        lots.marque(role="chef", etat="plan", etapes=1, mesure={"cout": 1.5, "duree": 120})])
    gh.commenter_issue(10, lots.marque(role="cto", etat="decision", decision="trancher", a_revoir="un homme pour dix foyers"))
    gh.ajouter_issue(11, "Les frontières", ("lot", "en-cours", "interface", "pc"), corps=FICHE)
    gh.ajouter_pr(51, "lot/11-les-frontieres", commentaires=[
        lots.marque(role="chef", etat="plan", etapes=2), lots.marque(role="chef", etat="etape", etape=1, fini=True)])
    gh.ajouter_issue(12, "La caserne", ("lot", "bloque", "ville", "pc"), corps=FICHE)
    gh.commenter_issue(12, lots.marque(role="pilote", etat=lots.BLOQUE, raison="il faut une licence"))
    gh.ajouter_issue(13, "Les noms des pays", ("lot", "pret", "interface"), corps=FICHE)
    gh.ajouter_issue(14, "Abandonné", ("lot", "bloque", "monde"), corps=FICHE, etat="CLOSED")
    gh.ajouter_issue(20, "Le trésor", ("lot", "pret", "monde"), jalon="Palier 3 — L'argent", corps=FICHE)


def _reponse(pilote):
    gh = pilote.gh
    courant = lots.palier_courant(lots.paliers(gh.jalons()))
    return palier.reponse(pilote, courant, [Lot.de(i) for i in gh.issues("open")], [Lot.de(i) for i in gh.issues("closed")])


def _propose(projet, gh, depot, tmp_path, *suite, proposition=None, note="La guerre se joue. Maintenant la paix, et des alliés."):
    """Le propriétaire a écrit sa note, et le CTO a proposé le palier suivant."""
    gh.commentaire_humain(5, note)
    agents = Agents(proposition or _proposition(), *suite)
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    assert _reponse(pilote) is True
    return pilote, agents


def _marques(gh, numero=5):
    return lots.marques(gh.issues_[numero]["comments"])


# --------------------------------------------------------------- l'accord
@pytest.mark.parametrize("texte", ["oui", "OK", "oui, lance", "Go !", "  Oui.\n", "d'accord", "Validé", "c'est bon, vas-y"])
def test_un_mot_vaut_accord(texte):
    assert palier.est_un_accord(texte)


@pytest.mark.parametrize("texte", [
    "non", "", None, "Pas la paix : je veux d'abord l'argent, et la caserne dans la ville.",
    "oui mais la caserne d'abord et aussi les alliés avant la paix, et retire l'écran des relations de la liste",
    "Je dis oui", "ouistiti", "okay", "Lancement repoussé"])
def test_une_reorientation_un_refus_ou_un_long_oui_mais_ne_vaut_pas_accord(texte):
    assert not palier.est_un_accord(texte)


def test_l_issue_du_palier_est_la_plus_recente_qui_porte_l_etiquette(gh):
    gh.ajouter_issue(6, SUIVANT, ("palier",), jalon=SUIVANT)
    gh.ajouter_issue(7, "Palier 3 — un lot qui en parle", ("lot", "pret", "monde"))
    ouvertes = [Lot.de(i) for i in gh.issues("open")]
    assert palier.issue_du_palier(gh, ouvertes).numero == 6
    assert palier.issue_du_palier(gh, [l for l in ouvertes if l.numero == 7]) is None


# ------------------------------------------- la parole du propriétaire
def test_ce_qu_un_autre_compte_ecrit_n_est_pas_la_parole_du_proprietaire(projet, gh, depot, tmp_path):
    gh.commenter_issue(5, "# La démo du palier 1\n\n" + lots.marque(role="cto", etat=palier.DEMO, jour="2026-11-13"))
    gh.commentaire_humain(5, "Un robot passe.", auteur="github-actions[bot]")
    agents = Agents()
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    avant = list(gh.gestes)
    assert _reponse(pilote) is False
    assert agents.appels == [] and gh.gestes == avant


def test_sans_issue_de_palier_la_parole_du_proprietaire_ne_fait_rien(projet, gh, depot, tmp_path):
    gh.issues_[5]["state"] = "CLOSED"
    agents = Agents()
    assert _reponse(piloter(projet, gh, depot, agents, tmp_path)) is False and agents.appels == []


def test_la_note_du_proprietaire_appelle_le_cto_en_lecture_seule(projet, gh, depot, tmp_path):
    _, agents = _propose(projet, gh, depot, tmp_path)
    argv = agents.appels[0]["argv"]
    assert agents.modeles() == ["fable"] and agents.appels[0]["cwd"] == projet.racine
    assert argv[argv.index("--permission-mode") + 1] == "default"
    assert "Edit" in argv[argv.index("--disallowedTools") + 1]
    assert '"palier_atteint"' in argv[argv.index("--json-schema") + 1] and '"fiches"' in argv[argv.index("--json-schema") + 1]


def test_la_consigne_de_la_proposition_porte_la_note_l_etat_des_lots_et_les_choix_a_revoir(projet, gh, depot, tmp_path):
    _semaine(gh)
    gh.commenter_issue(5, "# La démo du palier 1\n\n" + lots.marque(role="cto", etat=palier.DEMO, jour="2026-11-13"))
    gh.issues_[5]["comments"].insert(0, {"body": "Une vieille idée, d'avant la démo.", "author": {"login": "moi"}})
    _, agents = _propose(projet, gh, depot, tmp_path)
    consigne = agents.appels[0]["consigne"]
    for attendu in ("Tire de sa note et de `CAP.md` le palier 2", "La guerre se joue. Maintenant la paix, et des alliés.",
                    "- #10 « Lever une armée » (monde) : livré", "  Ce que je joue de plus : Je lève une armée.",
                    "- #11 « Les frontières » (interface) : en cours, étape 2 sur 2",
                    "- #12 « La caserne » (ville) : arrêté : il faut une licence",
                    "- #13 « Les noms des pays » (interface) : pas commencé",
                    "- #14 « Abandonné » (monde) : fermé sans être livré",
                    "- #10 Lever une armée : un homme pour dix foyers"):
        assert attendu in consigne
    assert "Le trésor" not in consigne, "un lot d'un autre palier n'est pas de celui-ci"
    assert "Une vieille idée" not in consigne, "la note part de la démo"
    assert "Ta proposition précédente" not in consigne


def test_la_proposition_est_posee_lisible_sur_l_issue_du_palier(projet, gh, depot, tmp_path):
    pilote, _ = _propose(projet, gh, depot, tmp_path)
    pose = gh.issues_[5]["comments"][-1]["body"]
    for attendu in ("🤖 **CTO** (claude/fable@high) propose le palier suivant, d'après ce que tu as écrit.", "## " + SUIVANT, "Le joueur traite la paix.",
                    "### 1. Traiter la paix\n*monde · vps · mené par le chef de lot*",
                    "### 3. L'écran des relations\n*interface · pc · mené par le développeur seul · après 1*",
                    "**Ce que je joue de plus** : Je joue : Les murs vus de la ville.",
                    "**Ce que je vois à la démo** : Je vois : Les murs vus de la ville.",
                    "- py -m pytest jeu/sim/tests/test_paix.py -q",
                    "### Ce que j'ai fait de ta note\nLa paix d'abord ; l'argent est reporté.", "**Réponds « oui »**"):
        assert attendu in pose
    assert "⚠️" not in pose
    assert pilote.lignes[-1] == "#5 palier proposé [claude/fable@high] — palier 2, 3 lot(s)"
    assert not [g for g in gh.gestes if g[0] in ("creer_issue", "creer_jalon")], "rien ne s'ouvre avant le « oui »"


def test_la_marque_de_la_proposition_porte_les_fiches_et_ce_qu_elle_a_coute(projet, gh, depot, tmp_path):
    _propose(projet, gh, depot, tmp_path, proposition=_proposition(
        _fiche("Traiter la paix", "monde"), {"piste": "ville", "joueur": "une fiche sans titre"}, "pas une fiche",
        _fiche("Les murs vus de la ville", "ville"), _fiche("L'écran des relations", "interface")))
    marque = _marques(gh)[-1]
    assert (marque["role"], marque["etat"], marque["machine"]) == ("cto", palier.PROPOSITION, "vps")
    assert marque["mesure"]["cout"] == 0.5
    assert [f["titre"] for f in marque["sortie"]["fiches"]] == ["Traiter la paix", "Les murs vus de la ville",
                                                               "L'écran des relations"], "une fiche sans titre est écartée"
    assert marque["sortie"]["fiches"][0]["joueur"] == "Je joue : Traiter la paix." and marque["sortie"]["palier_atteint"]


def test_une_etape_d_un_seul_front_se_propose_sans_alerte(projet, gh, depot, tmp_path):
    """Une étape mène un front à la fois : une proposition sans lot de ville n'est pas un défaut."""
    _propose(projet, gh, depot, tmp_path, proposition=_proposition(_fiche("Traiter la paix", "monde")))
    assert "⚠️" not in gh.issues_[5]["comments"][-1]["body"]


def test_une_fois_la_proposition_posee_le_cto_attend_la_reponse(projet, gh, depot, tmp_path):
    pilote, agents = _propose(projet, gh, depot, tmp_path)
    assert _reponse(pilote) is False and len(agents.appels) == 1


def test_si_le_proprietaire_corrige_le_cto_repropose_avec_sa_proposition_d_avant(projet, gh, depot, tmp_path):
    pilote, agents = _propose(projet, gh, depot, tmp_path, _proposition(_fiche("Traiter la paix", "monde"), titre="La paix"))
    gh.commentaire_humain(5, "Retire les alliés et l'écran des relations : la paix seule.")
    assert _reponse(pilote) is True and agents.modeles() == ["fable", "fable"]
    consigne = agents.appels[1]["consigne"]
    for attendu in ("Ta proposition précédente", "### 3. L'écran des relations", "Ce que le propriétaire en a dit",
                    "Retire les alliés et l'écran des relations : la paix seule.",
                    "La guerre se joue. Maintenant la paix, et des alliés."):
        assert attendu in consigne
    propositions = [m for m in _marques(gh) if m.get("etat") == palier.PROPOSITION]
    assert [m["sortie"]["titre"] for m in propositions] == ["La paix et les alliés", "La paix"]
    assert "## Palier 2 — La paix" in gh.issues_[5]["comments"][-1]["body"]


def test_le_oui_ouvre_le_palier_sans_appeler_personne(projet, gh, depot, tmp_path):
    pilote, agents = _propose(projet, gh, depot, tmp_path)
    gh.commentaire_humain(5, "Oui, lance.")
    assert _reponse(pilote) is False and len(agents.appels) == 1, "aucun agent n'est appelé pour ouvrir"
    assert ("creer_jalon", SUIVANT) in gh.gestes
    assert [gh.issues_[n]["title"] for n in (101, 102, 103)] == ["Traiter la paix", "Les murs vus de la ville",
                                                                "L'écran des relations"]
    assert all(gh.issues_[n]["milestone"]["title"] == SUIVANT and gh.issues_[n]["state"] == "OPEN" for n in (101, 102, 103))
    assert pilote.lignes[-1] == f"#104 palier ouvert — {SUIVANT} : #101, #102, #103"


def test_chaque_lot_ouvert_a_ses_etiquettes_sa_fiche_et_ce_qu_il_attend(projet, gh, depot, tmp_path):
    pilote, _ = _propose(projet, gh, depot, tmp_path)
    gh.commentaire_humain(5, "oui")
    _reponse(pilote)
    assert gh.etiquettes(101) == ["lot", "pret", "monde"]
    assert gh.etiquettes(102) == ["lot", "pret", "ville", "pc"]
    assert gh.etiquettes(103) == ["lot", "pret", "interface", "pc", "simple"]
    relations = Lot.de(gh.issue(103))
    assert relations.dependances == {101} and "Dépend de : #101" in relations.corps
    assert not Lot.de(gh.issue(101)).dependances and not Lot.de(gh.issue(102)).dependances
    assert "## Ce que je joue de plus\nJe joue : L'écran des relations." in relations.corps
    assert "## Ce que je vois à la démo\nJe vois : L'écran des relations." in relations.corps
    assert (relations.palier, relations.machine, relations.meneur) == (2, "pc", "developpeur")


def test_un_lot_qui_attend_une_fiche_placee_apres_lui_garde_sa_dependance(projet, gh, depot, tmp_path):
    ecran_d_abord = _proposition(_fiche("L'écran des relations", "interface", apres=[2]), _fiche("Traiter la paix", "monde"),
                                 _fiche("Les murs vus de la ville", "ville"))
    pilote, _ = _propose(projet, gh, depot, tmp_path, proposition=ecran_d_abord)
    assert "· après 2*" in gh.issues_[5]["comments"][-1]["body"]
    gh.commentaire_humain(5, "oui")
    _reponse(pilote)
    ecran = next(Lot.de(i) for i in gh.issues("open") if i["title"] == "L'écran des relations")
    regle = next(Lot.de(i) for i in gh.issues("open") if i["title"] == "Traiter la paix")
    assert ecran.dependances == {regle.numero}


def test_le_oui_ouvre_l_issue_du_palier_suivant_et_ferme_le_palier_joue(projet, gh, depot, tmp_path):
    pilote, _ = _propose(projet, gh, depot, tmp_path)
    gh.commentaire_humain(5, "oui")
    _reponse(pilote)
    nouvelle = gh.issues_[104]
    assert nouvelle["title"] == SUIVANT and gh.etiquettes(104) == ["palier"] and nouvelle["milestone"]["title"] == SUIVANT
    assert "Le joueur traite la paix." in nouvelle["body"] and "Ses lots : #101, #102, #103" in nouvelle["body"]
    assert ("epingler", 104) in gh.gestes and ("desepingler", 5) in gh.gestes
    assert gh.issues_[5]["state"] == "CLOSED" and ("fermer_jalon", 1) in gh.gestes
    assert [(p.numero, p.ouvert) for p in lots.paliers(gh.jalons())] == [(1, False), (2, True)]
    ouvertes = [Lot.de(i) for i in gh.issues("open")]
    assert palier.issue_du_palier(gh, ouvertes).numero == 104
    assert _reponse(pilote) is False and len([g for g in gh.gestes if g[0] == "creer_jalon"]) == 1, "le « oui » ne joue qu'une fois"


def test_un_oui_ouvre_la_derniere_proposition(projet, gh, depot, tmp_path):
    pilote, _ = _propose(projet, gh, depot, tmp_path, _proposition(_fiche("Traiter la paix", "monde"), titre="La paix"))
    gh.commentaire_humain(5, "Sans les alliés.")
    _reponse(pilote)
    gh.commentaire_humain(5, "ok")
    _reponse(pilote)
    assert ("creer_jalon", "Palier 2 — La paix") in gh.gestes
    assert [g[1] for g in gh.gestes if g[0] == "creer_issue"] == ["Traiter la paix", "Palier 2 — La paix"]


def test_un_oui_sans_proposition_n_ouvre_rien(projet, gh, depot, tmp_path):
    gh.commentaire_humain(5, "oui")
    pilote = piloter(projet, gh, depot, Agents(_proposition()), tmp_path)
    _reponse(pilote)
    assert not [g for g in gh.gestes if g[0] in ("creer_jalon", "creer_issue", "fermer_issue", "fermer_jalon")]
    assert gh.issues_[5]["state"] == "OPEN" and set(gh.issues_) == {5}


def test_quand_le_quota_manque_rien_n_est_pose_et_on_reessaie(projet, gh, depot, tmp_path):
    gh.commentaire_humain(5, "Maintenant la paix.")
    agents = Agents(QUOTA, _proposition())
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    assert _reponse(pilote) is True
    assert gh.gestes == [] and _marques(gh) == [], "une attente ne laisse rien sur l'issue"
    assert any("attente" in l and "quota épuisé" in l for l in pilote.lignes)
    assert _reponse(pilote) is True and _marques(gh)[-1]["etat"] == palier.PROPOSITION


@pytest.mark.parametrize("reponse, raison", [
    ({"sortie": {"palier_atteint": True, "titre": "La paix", "but": "…", "note": "…", "fiches": []}}, "sans fiche"),
    ({"code": 1, "brut": "", "erreur": "panne"}, "code 1"), ({"coupe": True}, "coupé par son délai")])
def test_un_cto_qui_ne_rend_aucune_fiche_ne_pose_pas_de_proposition(projet, gh, depot, tmp_path, reponse, raison):
    gh.commentaire_humain(5, "Maintenant la paix.")
    pilote = piloter(projet, gh, depot, Agents(reponse), tmp_path)
    assert _reponse(pilote) is True
    assert pilote.lignes[-1].startswith("#5 CTO en échec") and raison in pilote.lignes[-1]
    assert not [m for m in _marques(gh) if m.get("etat") == palier.PROPOSITION]
    assert not [g for g in gh.gestes if g[0] in ("creer_issue", "creer_jalon")]


def test_un_cto_coupe_en_proposant_laisse_sa_mesure_sur_l_issue(projet, gh, depot, tmp_path):
    gh.commentaire_humain(5, "Maintenant la paix.")
    _reponse(piloter(projet, gh, depot, Agents({"coupe": True}), tmp_path))
    assert [m for m in _marques(gh) if m.get("role") == "cto" and m["mesure"].get("coupe")]


def test_le_oui_d_un_autre_que_le_proprietaire_n_ouvre_rien(projet, gh, depot, tmp_path):
    pilote, _ = _propose(projet, gh, depot, tmp_path)
    gh.commentaire_humain(5, "oui", auteur="un-inconnu")
    _reponse(pilote)
    assert "creer_jalon" not in gh.noms_des_gestes() and gh.issues_[5]["state"] == "OPEN"


def test_un_seul_tour_a_la_fois_fait_proposer_le_palier(projet, gh, depot, tmp_path):
    """Le défaut : le CTO travaillait encore à sa proposition quand le tour suivant, deux minutes plus tard, relisait
    la même note sans réponse et l'appelait de nouveau. Deux appels sont partis pour une seule note."""
    from atelier.verrous import AucunVerrou

    class UnAutreTourTientLePalier(AucunVerrou):
        gestes: list = []

        def prendre(self, nom):
            self.gestes.append(("prendre", nom))
            return nom != "palier"

        def lacher(self, nom):
            self.gestes.append(("lacher", nom))

    gh.commentaire_humain(5, "Maintenant la paix.")
    agents = Agents(_proposition())
    occupe = UnAutreTourTientLePalier()
    piloter(projet, gh, depot, agents, tmp_path, verrous=occupe).tour()
    assert agents.appels == [] and ("prendre", "palier") in occupe.gestes
    assert ("lacher", "palier") not in occupe.gestes, "on ne rend pas un verrou qu'on n'a pas pris"
    libre = piloter(projet, gh, depot, agents, tmp_path)
    libre.tour()
    assert agents.modeles() == ["fable"] and _marques(gh)[-1]["etat"] == palier.PROPOSITION


def test_le_verrou_du_palier_est_rendu_meme_si_la_proposition_casse(projet, gh, depot, tmp_path, monkeypatch):
    from atelier.github import GitHubErreur
    from atelier.verrous import AucunVerrou

    class Compte(AucunVerrou):
        tenus: list = []

        def prendre(self, nom):
            self.tenus.append(nom)
            return True

        def lacher(self, nom):
            self.tenus.remove(nom)

    def casse(*a, **k):
        raise GitHubErreur("GitHub ne répond pas")

    monkeypatch.setattr(palier, "reponse", casse)
    verrous = Compte()
    piloter(projet, gh, depot, Agents(), tmp_path, verrous=verrous).tour()
    assert "palier" not in verrous.tenus


# ------------------------------------- l'étape vidée : sa démo, puis la suivante d'avance
def _vide(gh):
    """Les deux lots du palier 1 sont fermés, et sa démo n'est pas posée."""
    gh.ajouter_issue(10, "Lever une armée", ("lot", "livre", "monde"), corps=FICHE, etat="CLOSED")
    gh.ajouter_issue(11, "Les frontières", ("lot", "livre", "interface", "pc"), corps=FICHE, etat="CLOSED")


def _d_avance(pilote):
    gh = pilote.gh
    courant = lots.palier_courant(lots.paliers(gh.jalons()))
    return palier.d_avance(pilote, courant, [Lot.de(i) for i in gh.issues("open")], [Lot.de(i) for i in gh.issues("closed")])


def _demo_posee(gh):
    gh.commenter_issue(5, "# La démo\n\n" + lots.marque(role="cto", etat=palier.DEMO, jour="2026-11-16"))


def test_la_demo_part_des_que_l_etape_n_a_plus_de_lot_ouvert_quel_que_soit_le_jour(projet, gh, depot, tmp_path):
    """Le défaut : trois lots livrés le dimanche, et un build figé le vendredi seulement. Le build se fige au
    premier regard ; la note suit le verdict du testeur, qui joue ce build avant elle."""
    _vide(gh)
    pilote = piloter(projet, gh, depot, Agents(NOTE), tmp_path)
    palier.demo_si_videe(pilote)
    assert ("lancer_workflow", "build-nuit.yml", {"nom": "palier-1"}) in gh.gestes
    _verdict(gh, "TENUE")
    corps = palier.demo_si_videe(pilote)
    assert corps.startswith("# La démo du palier 1") and _marques(gh)[-1]["etat"] == palier.DEMO


def test_la_demo_ne_part_pas_tant_qu_un_lot_de_l_etape_est_ouvert(projet, gh, depot, tmp_path):
    _vide(gh)
    gh.ajouter_issue(12, "La caserne", ("lot", "en-cours", "ville", "pc"), corps=FICHE)
    agents = Agents(NOTE)
    assert palier.demo_si_videe(piloter(projet, gh, depot, agents, tmp_path)) == \
        "RIEN — l'étape a encore des lots ouverts : #12"
    assert not agents.appels and gh.gestes == []


def test_un_lot_reporte_et_ceux_qui_l_attendent_ne_retiennent_pas_la_demo(projet, gh, depot, tmp_path):
    """Le défaut : un lot reporté à la démo restait ouvert, et la démo attendait qu'il n'y ait plus aucun lot
    ouvert : l'étape attendait le propriétaire."""
    _vide(gh)
    gh.ajouter_issue(12, "La caserne", ("lot", "bloque", "ville"), corps=FICHE)
    gh.commenter_issue(12, lots.marque(role="pilote", etat=lots.BLOQUE, raison="la règle est mal posée"))
    gh.ajouter_issue(13, "Les recrues", ("lot", "pret", "ville"), corps=FICHE + "\nDépend de : #12\n")
    pilote = piloter(projet, gh, depot, Agents(NOTE), tmp_path)
    assert palier.demo_si_videe(pilote) == "RIEN — l'étape a encore des lots ouverts : #12, #13", \
        "le CTO n'a pas encore regardé le lot"
    gh.commenter_issue(12, lots.marque(role="cto", etat="decision", decision="reporter", a_revoir="à repenser"))
    palier.demo_si_videe(pilote)
    assert ("lancer_workflow", "build-nuit.yml", {"nom": "palier-1"}) in gh.gestes


def test_un_lot_que_le_cto_peut_encore_mener_retient_la_demo(projet, gh, depot, tmp_path):
    _vide(gh)
    gh.ajouter_issue(12, "La caserne", ("lot", "bloque", "ville"), corps=FICHE)
    gh.commenter_issue(12, lots.marque(role="pilote", etat=lots.BLOQUE, raison="x"))
    gh.commenter_issue(12, lots.marque(role="cto", etat="echec"))
    assert palier.demo_si_videe(piloter(projet, gh, depot, Agents(NOTE), tmp_path)) == \
        "RIEN — l'étape a encore des lots ouverts : #12", "un seul échec du CTO : il sera rappelé"


def test_la_demo_ne_part_pas_pour_une_etape_sans_lot_ni_deux_fois(projet, gh, depot, tmp_path):
    agents = Agents(NOTE)
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    assert palier.demo_si_videe(pilote) == "RIEN — l'étape n'a encore aucun lot"
    _vide(gh)
    palier.demo_si_videe(pilote)
    _verdict(gh, "TENUE")
    palier.demo_si_videe(pilote)
    assert palier.demo_si_videe(pilote) == "RIEN — la note de démo de l'étape est déjà posée"
    assert len(agents.appels) == 1 and _envois_au_pc(gh) == ["build-nuit.yml", "testeur-pc.yml"], "un build, un testeur"


def test_la_demo_posee_le_cto_propose_l_etape_suivante_sans_attendre_le_proprietaire(projet, gh, depot, tmp_path):
    """Le défaut : le palier suivant ne se proposait qu'après la note du propriétaire, puis attendait son
    « oui » : deux allers-retours après avoir joué. Proposé d'avance, un seul « oui » l'ouvre."""
    _vide(gh)
    _demo_posee(gh)
    agents = Agents(_proposition())
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    assert _d_avance(pilote) is True
    consigne, pose = agents.appels[0]["consigne"], gh.issues_[5]["comments"][-1]["body"]
    assert "Le propriétaire n'a pas encore joué" in consigne and "`docs/etapes/`" in consigne
    assert "d'avance : tu n'as pas encore joué celle-ci" in pose and "## Palier 2 — La paix et les alliés" in pose
    assert _marques(gh)[-1]["etat"] == palier.PROPOSITION
    assert _d_avance(pilote) is False and len(agents.appels) == 1, "une fois proposée, elle attend la réponse"
    gh.commentaire_humain(5, "oui")
    assert _reponse(pilote) is False and len(agents.appels) == 1, "le oui ouvre sans appeler personne"
    assert lots.palier_courant(lots.paliers(gh.jalons())).numero == 2


@pytest.mark.parametrize("prepare", [
    lambda gh: None,                                                      # la démo n'est pas posée
    lambda gh: (_demo_posee(gh), gh.commentaire_humain(5, "La carte est illisible.")),  # le propriétaire a parlé
    lambda gh: (_demo_posee(gh), gh.commenter_issue(5, lots.marque(role="cto", etat=palier.PROPOSITION, sortie={}))),
], ids=["sans démo", "le propriétaire a écrit", "une proposition attend"])
def test_l_etape_suivante_ne_se_propose_d_avance_qu_apres_la_demo_et_une_seule_fois(projet, gh, depot, tmp_path, prepare):
    _vide(gh)
    prepare(gh)
    agents = Agents(_proposition())
    assert _d_avance(piloter(projet, gh, depot, agents, tmp_path)) is False and not agents.appels


def test_si_le_proprietaire_corrige_l_etape_proposee_d_avance_le_cto_la_refait_avec_sa_note(projet, gh, depot, tmp_path):
    _vide(gh)
    _demo_posee(gh)
    agents = Agents(_proposition(), _proposition(_fiche("La carte qu'on reconnaît", "interface", machine="pc")))
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    _d_avance(pilote)
    gh.commentaire_humain(5, "Je n'ai pas su démarrer. Corrige l'accueil avant d'aller plus loin.")
    assert _reponse(pilote) is True
    consigne = agents.appels[1]["consigne"]
    assert "Je n'ai pas su démarrer." in consigne and "Ta proposition précédente" in consigne
    assert "La carte qu'on reconnaît" in gh.issues_[5]["comments"][-1]["body"]


def test_un_cto_qui_ne_rend_pas_l_etape_d_avance_est_rappele_espace_et_jamais_abandonne(projet, gh, depot, tmp_path):
    """Le défaut : après deux échecs du CTO, l'étape ne repartait que si le propriétaire écrivait sur son issue.
    La règle a changé : passé deux échecs, le CTO est rappelé une heure après le dernier, sans fin."""
    _vide(gh)
    _demo_posee(gh)
    agents = Agents({"code": 1}, {"code": 1}, _proposition())
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    assert _d_avance(pilote) is True and _d_avance(pilote) is True
    assert _d_avance(pilote) is False and len(agents.appels) == 2, "dans l'heure, il n'est pas rappelé à chaque tour"
    dit = gh.issues_[5]["comments"][-1]["body"]
    assert "Le pilote le rappelle dans une heure" in dit and "écris de nouveau" not in gh.dits(5)
    pilote.maintenant = lambda: MAINTENANT + timedelta(hours=1)
    assert _d_avance(pilote) is True and _marques(gh)[-1]["etat"] == palier.PROPOSITION, "l'heure passée, il est rappelé"


def test_le_tour_du_pilote_propose_l_etape_suivante_apres_la_demo(projet, gh, depot, tmp_path):
    _vide(gh)
    _demo_posee(gh)
    agents = Agents(_proposition())
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    pilote.tour()
    assert agents.modeles() == ["fable"] and _marques(gh)[-1]["etat"] == palier.PROPOSITION


# ------------------------------------------------------------ la démo
def test_la_demo_pose_la_note_du_cto_sur_l_issue_du_palier(projet, gh, depot, tmp_path):
    _semaine(gh)
    agents = Agents(NOTE)
    corps = palier.demo(piloter(projet, gh, depot, agents, tmp_path))
    pose = gh.issues_[5]["comments"][-1]["body"]
    assert pose.startswith(corps) and corps.startswith("# La démo du palier 1 — La première guerre\n")
    assert "Le build figé : `D:\\Larsen\\builds\\palier-1\\Jouer.cmd`\n" in corps
    assert "## Quoi essayer\nLève une armée, puis marche sur Biskra." in corps
    assert corps.endswith("<sub>Écrit par le CTO (claude/fable@high).</sub>")
    marque = _marques(gh)[-1]
    assert (marque["role"], marque["etat"], marque["jour"]) == ("cto", palier.DEMO, "2026-11-16")
    assert marque["mesure"]["cout"] == 0.5
    argv = agents.appels[0]["argv"]
    assert agents.modeles() == ["fable"] and argv[argv.index("--permission-mode") + 1] == "default"


def test_la_demo_lance_le_build_fige_du_palier(projet, gh, depot, tmp_path):
    palier.demo(piloter(projet, gh, depot, Agents(NOTE), tmp_path))
    assert [g for g in gh.gestes if g[0] == "lancer_workflow"] == [("lancer_workflow", "build-nuit.yml", {"nom": "palier-1"})]


def test_la_note_de_demo_attend_que_le_build_soit_construit(projet, gh, depot, tmp_path, monkeypatch):
    """Le défaut : la note partait dès le build lancé, et disait « je ne sais pas si le build de ce soir a abouti »."""
    siestes = []
    monkeypatch.setattr(palier, "dormir", siestes.append)
    gh.builds_ = [None, {"status": "in_progress", "conclusion": None, "url": "https://x/run/9"},
                  {"status": "completed", "conclusion": "success", "url": "https://x/run/9"}]
    agents = Agents(NOTE)
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    corps = palier.demo(pilote)
    assert siestes == [palier.PAS_DU_BUILD] * 2, "deux regards sans build fini, puis il l'est"
    assert gh.regards_du_build[0] == ("build-nuit.yml", "2026-11-16T09:58:00Z"), "deux minutes avant le lancement"
    assert ("LE BUILD FIGÉ : D:\\Larsen\\builds\\palier-1 (lancer palier-1\\Jouer.cmd) — construit à l'instant "
            "(https://x/run/9)\n") in agents.appels[0]["consigne"]
    assert "Le build figé : `D:\\Larsen\\builds\\palier-1\\Jouer.cmd`\n" in corps
    assert any(l.startswith("#5 build figé") and "construit" in l for l in pilote.lignes)


@pytest.mark.parametrize("builds, fait, en_tete", [
    ([{"status": "completed", "conclusion": "failure", "url": "https://x/run/9"}],
     "⚠️ sa construction a échoué (https://x/run/9) : le dossier porte un build plus ancien, ou rien",
     "Pas de build figé à jouer (⚠️ sa construction a échoué : https://x/run/9)\n"),
    ([{"status": "queued", "conclusion": None, "url": "https://x/run/9"}] * 60,
     "⚠️ pas encore construit après 50 minutes d'attente (https://x/run/9)",
     "Pas de build figé à jouer (⚠️ pas encore construit après 50 minutes d'attente)\n"),
], ids=["le build échoue", "le build ne finit pas"])
def test_un_build_rate_ou_inacheve_est_dit_au_cto_et_en_tete_de_la_note(projet, gh, depot, tmp_path, monkeypatch,
                                                                         builds, fait, en_tete):
    """Le défaut : la note d'un build raté montrait `Jouer.cmd` dans un dossier vide. L'en-tête a changé : sans
    build, elle dit qu'il n'y en a pas, et ni elle ni les faits du CTO ne nomment un lanceur."""
    monkeypatch.setattr(palier, "dormir", lambda secondes: None)
    gh.builds_ = list(builds)
    agents = Agents(NOTE)
    corps = palier.demo(piloter(projet, gh, depot, agents, tmp_path))
    assert fait in agents.appels[0]["consigne"] and en_tete in corps
    assert "LE BUILD FIGÉ : aucun à jouer — " in agents.appels[0]["consigne"]
    assert "Jouer.cmd" not in corps and "Jouer.cmd" not in agents.appels[0]["consigne"]
    assert len(gh.regards_du_build) <= palier.ATTENTE_DU_BUILD // palier.PAS_DU_BUILD + 1, "l'attente a une fin"
    assert _marques(gh)[-1]["etat"] == palier.DEMO, "une démo ne se tait jamais"


def test_le_run_du_build_est_le_dernier_lance_a_la_main_depuis_le_lancement():
    import json

    from atelier.github import GitHub

    runs = [{"status": "completed", "conclusion": "success", "url": "la-semaine-d-avant", "createdAt": "2026-11-13T17:15:00Z"},
            {"status": "in_progress", "conclusion": None, "url": "ce-soir", "createdAt": "2026-11-20T17:15:41Z"}]
    vus = []

    def executeur(argv, entree):
        vus.append(argv)
        return 0, json.dumps(runs), ""

    vrai = GitHub("moi/essai", executeur)
    assert vrai.run_lance("build-nuit.yml", "2026-11-20T17:13:00Z")["url"] == "ce-soir"
    assert vrai.run_lance("build-nuit.yml", "2026-11-20T18:00:00Z") is None, "GitHub ne montre pas encore le run"
    assert vus[0][vus[0].index("--event") + 1] == "workflow_dispatch" and "--json" in vus[0]


def test_la_consigne_de_la_demo_porte_l_etat_de_chaque_lot_les_choix_a_revoir_et_les_couts(projet, gh, depot, tmp_path):
    _semaine(gh)
    agents = Agents(NOTE)
    palier.demo(piloter(projet, gh, depot, agents, tmp_path))
    consigne = agents.appels[0]["consigne"]
    for attendu in ("Tous les lots du palier 1 « La première guerre » sont fermés, et son build est figé",
                    "LE BUILD FIGÉ : D:\\Larsen\\builds\\palier-1 (lancer palier-1\\Jouer.cmd)",
                    "- #10 « Lever une armée » (monde) : livré", "  Ce que je vois à la démo : Une armée sur la carte.",
                    "- #11 « Les frontières » (interface) : en cours, étape 2 sur 2",
                    "- #12 « La caserne » (ville) : arrêté : il faut une licence",
                    "- #13 « Les noms des pays » (interface) : pas commencé",
                    "À REVOIR À LA DÉMO :\n- #10 Lever une armée : un homme pour dix foyers",
                    "CE QUE L'ÉTAPE A COÛTÉ :\n| rôle | appels |", "| chef | 1 | 2 min | 1.50 $ | — |",
                    "| #10 Lever une armée | 1 | 2 min | 1.50 $ | — |"):
        assert attendu in consigne
    assert "Le trésor" not in consigne


@pytest.mark.parametrize("reponse, pourquoi", [
    ({"code": 1, "brut": "", "erreur": "panne"}, "code 1"), (QUOTA, "quota épuisé"),
    ({"texte": "Tout marche, bon jeu !"}, "Le CTO n'a pas rendu sa note")])
def test_si_le_cto_se_tait_ou_sort_du_gabarit_les_faits_sont_poses_tels_quels(projet, gh, depot, tmp_path, reponse, pourquoi):
    _semaine(gh)
    corps = palier.demo(piloter(projet, gh, depot, Agents(reponse), tmp_path))
    assert gh.issues_[5]["comments"][-1]["body"].startswith(corps)
    for attendu in ("Le CTO n'a pas rendu sa note", pourquoi, "LES LOTS DU PALIER :\n- #10 « Lever une armée » (monde) : livré",
                    "À REVOIR À LA DÉMO :\n- #10 Lever une armée : un homme pour dix foyers", "| chef | 1 | 2 min | 1.50 $ | — |",
                    "<sub>Écrit par le pilote, à partir des faits.</sub>"):
        assert attendu in corps
    assert "bon jeu" not in corps and _marques(gh)[-1]["etat"] == palier.DEMO, "une démo ne se tait jamais"


def test_une_seconde_fois_le_meme_jour_ne_repose_rien(projet, gh, depot, tmp_path):
    agents = Agents(NOTE)
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    palier.demo(pilote)
    avant = list(gh.gestes)
    assert palier.demo(pilote) == "RIEN — la note de démo du 2026-11-16 est déjà posée"
    assert gh.gestes == avant and len(agents.appels) == 1 and len(gh.issues_[5]["comments"]) == 1


def test_le_lendemain_la_note_se_repose(projet, gh, depot, tmp_path):
    gh.commenter_issue(5, "# La démo d'hier\n\n" + lots.marque(role="cto", etat=palier.DEMO, jour="2026-11-15"))
    palier.demo(piloter(projet, gh, depot, Agents(NOTE), tmp_path))
    assert [m["jour"] for m in _marques(gh)] == ["2026-11-15", "2026-11-16"]


def test_pc_en_pause_le_build_n_est_pas_lance_et_la_note_le_dit(projet, gh, depot, tmp_path):
    gh.variables_["PC_ACTIF"] = "non"
    corps = palier.demo(piloter(projet, gh, depot, Agents(NOTE), tmp_path))
    assert "lancer_workflow" not in gh.noms_des_gestes()
    assert "Pas de build figé à jouer (le PC est en pause : il n'a pas été construit)" in corps
    assert "Jouer.cmd" not in corps, "aucun lanceur n'est montré pour un build qui n'existe pas"
    assert "## Quoi essayer" in corps and _marques(gh)[-1]["etat"] == palier.DEMO


def test_sans_publication_la_demo_ne_touche_pas_github(projet, gh, depot, tmp_path):
    corps = palier.demo(piloter(projet, gh, depot, Agents(NOTE), tmp_path), publication=False)
    assert "## Quoi essayer" in corps and gh.gestes == [] and gh.issues_[5]["comments"] == []


def test_sans_issue_de_palier_la_demo_ne_fait_rien(projet, gh, depot, tmp_path):
    gh.fermer_issue(5)
    agents = Agents()
    assert palier.demo(piloter(projet, gh, depot, agents, tmp_path)) == "RIEN — aucune issue de palier ouverte"
    assert agents.appels == [] and "lancer_workflow" not in gh.noms_des_gestes()


# ------------------------------------------------- les étapes préparées
ETAPES = sorted((Path(__file__).resolve().parents[2] / "docs" / "etapes").glob("etape-*.json"))


def test_une_etape_au_moins_est_preparee_d_avance():
    assert ETAPES, "docs/etapes/ ne porte aucune étape : la suivante ne partirait pas dès que celle-ci est jouée"


@pytest.mark.parametrize("fichier", ETAPES, ids=lambda f: f.name)
def test_une_etape_preparee_a_la_forme_d_un_palier_et_ne_s_attend_pas_en_rond(fichier):
    """Le CTO la reprend pour proposer l'étape : une fiche bancale ferait un lot sans preuve ou sans machine.
    Elle se juge sur le vrai `atelier.toml` : ses pistes sont celles du jeu."""
    etape = json.loads(fichier.read_text(encoding="utf-8"))
    schema = consignes.schema_palier(charger(Path(__file__).resolve().parents[2]))
    assert set(schema["required"]) <= set(etape) and etape["titre"].strip() and etape["but"].strip()
    forme = schema["properties"]["fiches"]["items"]
    fiches = etape["fiches"]
    assert fiches, "une étape sans lot"
    for rang, fiche in enumerate(fiches, start=1):
        assert set(fiche) <= set(forme["properties"]), f"fiche {rang} : un champ que le palier ne connaît pas"
        for champ in forme["required"]:
            assert fiche.get(champ), f"fiche {rang} : « {champ} » manque"
        for champ in ("piste", "machine", "meneur"):
            assert fiche[champ] in forme["properties"][champ]["enum"], f"fiche {rang} : {champ} = {fiche[champ]}"
        assert all(isinstance(k, int) and 1 <= k <= len(fiches) and k != rang for k in fiche.get("apres") or [])

    def attend(rang: int, vus: tuple[int, ...] = ()) -> None:
        assert rang not in vus, f"les fiches s'attendent en rond : {(*vus, rang)}"
        for k in fiches[rang - 1].get("apres") or []:
            attend(k, (*vus, rang))

    for rang in range(1, len(fiches) + 1):
        attend(rang)
    assert any(not f.get("apres") for f in fiches), "aucune fiche ne part tout de suite"


# ------------------------------------------------------ l'étape entière
def test_une_etape_va_de_ses_lots_fermes_au_premier_lot_de_la_suivante_sur_un_seul_oui(projet, gh, depot, tmp_path):
    _semaine(gh)
    for numero in (11, 12, 13):
        gh.fermer_issue(numero)
    agents = Agents(NOTE, _proposition(), PLAN)
    pilote = piloter(projet, gh, depot, agents, tmp_path)

    # L'étape n'a plus de lot ouvert : le build figé et le testeur, sans attendre un jour de la semaine ; puis la
    # note de démo, dès qu'il a rendu son verdict.
    palier.demo_si_videe(pilote)
    assert _marques(gh)[-1]["etat"] == lots.ENVOYE
    _verdict(gh, "TENUE")
    palier.demo_si_videe(pilote)
    assert _marques(gh)[-1]["etat"] == palier.DEMO

    # Au tour suivant, le CTO propose l'étape suivante d'avance ; puis il attend.
    assert pilote.tour() == ["#5 appel [claude/fable@high] — cto : 0.50 $, 4 tours, 90 s",
                             "#5 palier proposé [claude/fable@high] — palier 2, 3 lot(s)"]
    assert pilote.tour() == ["RIEN"], "le CTO attend la réponse"

    # Le propriétaire a joué : son « oui » ouvre le palier 2 ; au tour suivant, son premier lot est pris.
    gh.commentaire_humain(5, "oui")
    assert pilote.tour() == [f"#104 palier ouvert — {SUIVANT} : #101, #102, #103"]
    assert lots.palier_courant(lots.paliers(gh.jalons())).numero == 2
    pilote.tour()
    assert "en-cours" in gh.etiquettes(101) and "pret" in gh.etiquettes(102) and "pret" in gh.etiquettes(103)
    assert agents.modeles() == ["fable", "fable", "opus"] and "Je joue : Traiter la paix." in agents.appels[2]["consigne"]
    assert any(p["headRefName"] == "lot/101-traiter-la-paix" for p in gh.prs_.values())


# ------------------------------------- le testeur joue le build figé avant la note de démo
@pytest.mark.parametrize("verdict", ["NON_TENUE", "TENUE_AVEC_PEINE"])
def test_la_proposition_du_cto_ne_corrige_que_ce_qui_ne_fonctionne_pas(projet, verdict):
    """Le défaut : les remarques du testeur sur ce que l'écran n'écrivait pas devenaient un palier entier de texte."""
    consigne = consignes.palier(projet, numero=3, note_du_proprietaire="", etat_du_palier="", a_revoir="",
                                d_avance=True, rapport_du_testeur="Le délai du combo n'est écrit nulle part.",
                                verdict_du_testeur=verdict)
    assert "ne fonctionne pas" in consigne
    assert "découvre en jouant" in consigne and "texte" in consigne


# Le défaut que ces tests gardent : le premier à jouer le build d'une étape était le propriétaire. La note de
# démo partait dès le build construit, écrite par un CTO qui n'avait pas joué, et l'étape suivante se proposait
# sur une étape que personne n'avait vue tourner.
RAPPORT = ("# Le testeur a joué le palier 1 — La première guerre\n\n**Verdict : {clair}**\n\n## À corriger d'abord\n"
           "1. La France n'a pas de ville, et rien ne mène au Zab.\n")


def _il_y_a(**duree):
    return (MAINTENANT - timedelta(**duree)).isoformat(timespec="seconds")


def _testeur(gh, etat, *, quand=None, **champs):
    """Une marque du testeur sur l'issue de l'étape : son envoi par le pilote, ou sa réponse du PC."""
    gh.commenter_issue(5, "🤖 testeur\n\n" + lots.marque(role="testeur", etat=etat, quand=quand or _il_y_a(minutes=1),
                                                        build="palier-1", **champs))


def _verdict(gh, verdict):
    clair = {"TENUE": "PROMESSE TENUE", "TENUE_AVEC_PEINE": "TENUE AVEC PEINE", "NON_TENUE": "NON TENUE"}[verdict]
    gh.commenter_issue(5, RAPPORT.format(clair=clair) + "\n" + lots.marque(
        role="testeur", etat="joue", verdict=verdict, build="palier-1", quand=_il_y_a(minutes=1),
        a_corriger=["La France n'a pas de ville, et rien ne mène au Zab."]))


def _envois_au_pc(gh):
    return [g[1] for g in gh.gestes if g[0] == "lancer_workflow"]


@pytest.fixture
def projet_ouvert(projet):
    """Le dépôt tel que `atelier.toml` le règle : le verdict du testeur ouvre l'étape suivante."""
    return replace(projet, testeur_ouvre=True, testeur_refus_max=2)


def test_l_etape_videe_fige_son_build_puis_envoie_le_testeur_avant_toute_note(projet, gh, depot, tmp_path):
    _vide(gh)
    agents = Agents()
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    dit = palier.demo_si_videe(pilote)
    assert _envois_au_pc(gh) == ["build-nuit.yml", "testeur-pc.yml"], "le build figé d'abord, le testeur ensuite"
    assert agents.appels == [], "le CTO n'écrit pas sa note avant que le testeur ait joué"
    marque = _marques(gh)[-1]
    assert (marque["role"], marque["etat"], marque["build"]) == ("testeur", lots.ENVOYE, "palier-1")
    assert not [m for m in _marques(gh) if m.get("etat") == palier.DEMO] and "testeur" in dit


def test_le_testeur_ne_part_pas_tant_qu_un_lot_de_l_etape_est_ouvert(projet, gh, depot, tmp_path):
    _vide(gh)
    gh.ajouter_issue(12, "La caserne", ("lot", "en-cours", "ville", "pc"), corps=FICHE)
    palier.demo_si_videe(piloter(projet, gh, depot, Agents(), tmp_path))
    assert _envois_au_pc(gh) == [] and _marques(gh) == []


def test_tant_que_le_testeur_joue_la_note_attend_et_rien_ne_repart(projet, gh, depot, tmp_path):
    _vide(gh)
    agents = Agents()
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    palier.demo_si_videe(pilote)
    avant = list(gh.gestes)
    assert palier.demo_si_videe(pilote).startswith("RIEN — le testeur")
    assert gh.gestes == avant and agents.appels == []


@pytest.mark.parametrize("etat, depuis, renvoye", [
    (lots.ATTENTE, {"minutes": 5}, False), (lots.ATTENTE, {"minutes": 20}, True),
    (lots.ENVOYE, {"hours": 2}, False), (lots.ENVOYE, {"hours": 4}, True),
    (lots.ECHEC, {"minutes": 20}, True)],
    ids=["attente fraîche", "attente d'un quart d'heure", "envoi en cours", "envoi resté sans réponse", "échec"])
def test_un_testeur_qui_attend_ou_se_tait_est_renvoye_sans_refaire_le_build(projet, gh, depot, tmp_path, etat, depuis,
                                                                            renvoye):
    _vide(gh)
    _testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=5))
    _testeur(gh, etat, quand=_il_y_a(**depuis), raison="le propriétaire est au clavier")
    agents = Agents()
    palier.demo_si_videe(piloter(projet, gh, depot, agents, tmp_path))
    assert _envois_au_pc(gh) == (["testeur-pc.yml"] if renvoye else []) and agents.appels == []
    assert (_marques(gh)[-1]["etat"] == lots.ENVOYE) == (renvoye or etat == lots.ENVOYE)


def test_le_verdict_rendu_le_cto_ecrit_la_note_avec_le_rapport_du_testeur(projet, gh, depot, tmp_path):
    _vide(gh)
    _testeur(gh, lots.ENVOYE)
    _verdict(gh, "TENUE_AVEC_PEINE")
    agents = Agents(NOTE)
    corps = palier.demo_si_videe(piloter(projet, gh, depot, agents, tmp_path))
    consigne = agents.appels[0]["consigne"]
    assert "CE QUE LE TESTEUR A TROUVÉ" in consigne and "La France n'a pas de ville, et rien ne mène au Zab." in consigne
    assert "Le testeur l'a joué avant toi : **TENUE AVEC PEINE**" in corps
    assert _envois_au_pc(gh) == [], "le build est déjà figé : il ne se refait pas"
    assert _marques(gh)[-1]["etat"] == palier.DEMO


@pytest.mark.parametrize("prepare, pourquoi", [
    (lambda gh: (_testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=7)),
                 _testeur(gh, lots.ATTENTE, quand=_il_y_a(minutes=20), raison="le propriétaire est au clavier")),
     "le propriétaire est au clavier"),
    (lambda gh: (_testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=1)), _testeur(gh, lots.ECHEC, raison="aucune photo"),
                 _testeur(gh, lots.ENVOYE), _testeur(gh, lots.COUPE, raison="coupé par son délai")),
     "coupé par son délai"),
], ids=["six heures sans bureau", "deux passages sans récit"])
def test_un_testeur_qui_ne_peut_pas_jouer_ne_retient_pas_la_note(projet, gh, depot, tmp_path, prepare, pourquoi):
    """Une démo ne se tait jamais : sans testeur, la note part, dit qu'il n'a pas joué, et le propriétaire juge."""
    _vide(gh)
    prepare(gh)
    agents = Agents(NOTE)
    corps = palier.demo_si_videe(piloter(projet, gh, depot, agents, tmp_path))
    assert "Le testeur n'a pas pu le jouer" in corps and pourquoi in corps
    assert _marques(gh)[-1]["etat"] == palier.DEMO and _envois_au_pc(gh) == []


def test_un_testeur_en_pause_n_est_pas_envoye_et_la_note_part_sans_lui(projet, gh, depot, tmp_path):
    _vide(gh)
    gh.variables_["TESTEUR_ACTIF"] = "non"
    corps = palier.demo_si_videe(piloter(projet, gh, depot, Agents(NOTE), tmp_path))
    assert _envois_au_pc(gh) == ["build-nuit.yml"], "le build se fige, le testeur ne part pas"
    assert "Le testeur n'a pas pu le jouer (le testeur est en pause)" in corps
    assert _marques(gh)[-1]["etat"] == palier.DEMO


def test_un_testeur_mis_en_pause_pendant_son_passage_ne_retient_plus_la_note(projet, gh, depot, tmp_path):
    _vide(gh)
    _testeur(gh, lots.ENVOYE)
    gh.variables_["TESTEUR_ACTIF"] = "non"
    corps = palier.demo_si_videe(piloter(projet, gh, depot, Agents(NOTE), tmp_path))
    assert "le testeur est en pause" in corps and _envois_au_pc(gh) == []
    assert _marques(gh)[-1]["etat"] == palier.DEMO


RATE = {"status": "completed", "conclusion": "failure", "url": "https://x/run/9"}


def test_un_build_rate_est_relance_une_fois_puis_la_note_part_sans_build_ni_testeur(projet, gh, depot, tmp_path,
                                                                                    monkeypatch):
    """Le défaut : un build raté une seule fois, et la note partait aussitôt en montrant un `Jouer.cmd` qui
    n'existait pas. La règle a changé : le build a deux essais, comptés par une marque du pilote."""
    monkeypatch.setattr(palier, "dormir", lambda secondes: None)
    _vide(gh)
    gh.builds_ = [dict(RATE), dict(RATE)]
    agents = Agents(NOTE)
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    dit = palier.demo_si_videe(pilote)
    assert dit.startswith("RIEN — le build figé palier-1 n'est pas construit") and agents.appels == []
    manque = _marques(gh)[-1]
    assert (manque["role"], manque["etat"], manque["build"], manque["resultat"]) == (
        "pilote", palier.BUILD_MANQUE, "palier-1", "rate")
    corps = palier.demo_si_videe(pilote)
    assert _envois_au_pc(gh) == ["build-nuit.yml"] * 2, "relancé une fois ; il n'y a rien à jouer, le testeur ne part pas"
    assert "Pas de build figé à jouer (⚠️ sa construction a échoué, 2 fois de suite : https://x/run/9)" in corps
    assert "Jouer.cmd" not in corps and "LE BUILD FIGÉ : aucun à jouer — " in agents.appels[0]["consigne"]
    assert _marques(gh)[-1]["etat"] == palier.DEMO, "la chaîne n'attend pas un build qui ne vient pas"


def test_un_build_reussi_au_second_essai_part_au_testeur(projet, gh, depot, tmp_path, monkeypatch):
    monkeypatch.setattr(palier, "dormir", lambda secondes: None)
    _vide(gh)
    gh.builds_ = [dict(RATE)]
    agents = Agents()
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    palier.demo_si_videe(pilote)
    palier.demo_si_videe(pilote)
    assert _envois_au_pc(gh) == ["build-nuit.yml", "build-nuit.yml", "testeur-pc.yml"] and agents.appels == []
    assert _marques(gh)[-1]["etat"] == lots.ENVOYE


@pytest.mark.parametrize("etat, manques, refaire", [
    ("rate", 0, True), ("inacheve", 0, True), ("rate", 1, False), ("inacheve", 1, False), ("rate", 5, False),
    ("construit", 0, False), ("pause", 0, False), ("sans", 0, False)])
def test_un_build_manque_a_deux_essais_et_un_pc_en_pause_aucun(etat, manques, refaire):
    assert palier.build_a_refaire(etat, manques) is refaire


def test_pc_en_pause_la_note_de_l_etape_videe_part_sans_attendre_et_sans_lanceur(projet, gh, depot, tmp_path):
    _vide(gh)
    gh.variables_["PC_ACTIF"] = "non"
    corps = palier.demo_si_videe(piloter(projet, gh, depot, Agents(NOTE), tmp_path))
    assert "lancer_workflow" not in gh.noms_des_gestes(), "ni build ni testeur"
    assert "Pas de build figé à jouer (le PC est en pause : il n'a pas été construit)" in corps
    assert "Jouer.cmd" not in corps and _marques(gh)[-1]["etat"] == palier.DEMO


def test_chaine_en_pause_la_demo_ne_fige_rien_n_envoie_personne_et_n_appelle_pas_le_cto(projet, gh, depot, tmp_path):
    """Le défaut : `CHAINE_ACTIVE = non` arrêtait le pilote, pas la démo : elle figeait un build, envoyait le
    testeur et appelait le CTO sur une chaîne mise en pause."""
    _vide(gh)
    gh.variables_["CHAINE_ACTIVE"] = "non"
    agents = Agents(NOTE)
    assert palier.demo_si_videe(piloter(projet, gh, depot, agents, tmp_path)) == "RIEN — chaîne en pause (CHAINE_ACTIVE = non)"
    assert gh.gestes == [] and agents.appels == [] and gh.issues_[5]["comments"] == []


# Le défaut que ces tests gardent : dix-neuf envois du testeur pour une seule étape. Un passage arrêté en route
# répondait « attente » après avoir joué, une attente ne comptait pour rien, et le testeur repartait tous les quarts d'heure.
def _arrete(gh, gestes, **depuis):
    _testeur(gh, lots.ATTENTE, quand=_il_y_a(**depuis), gestes=gestes,
             raison=f"il a dû s'arrêter après {gestes} gestes : chrome est au premier plan")


@pytest.mark.parametrize("prepare, quoi", [
    (lambda gh: (_testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=2)), _arrete(gh, 53, minutes=20)), "renvoyer"),
    (lambda gh: (_testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=2)), _arrete(gh, 53, hours=1),
                 _testeur(gh, lots.ENVOYE, quand=_il_y_a(minutes=50)), _arrete(gh, 41, minutes=20)), "noter"),
    (lambda gh: (_testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=2)), _testeur(gh, lots.ECHEC, raison="aucune photo"),
                 _testeur(gh, lots.ENVOYE, quand=_il_y_a(minutes=50)), _arrete(gh, 41, minutes=20)), "noter"),
    (lambda gh: (_testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=2)), _arrete(gh, 0, hours=1),
                 _testeur(gh, lots.ENVOYE, quand=_il_y_a(minutes=50)), _arrete(gh, 0, minutes=20)), "renvoyer"),
    (lambda gh: (_testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=2)),
                 _testeur(gh, lots.ATTENTE, quand=_il_y_a(hours=1), raison="le propriétaire est au clavier"),
                 _testeur(gh, lots.ENVOYE, quand=_il_y_a(minutes=50)),
                 _testeur(gh, lots.ATTENTE, quand=_il_y_a(minutes=20), raison="le propriétaire est au clavier")), "renvoyer"),
], ids=["un passage arrêté", "deux passages arrêtés", "un échec et un passage arrêté", "arrêté avant le premier geste",
        "le bureau n'était pas libre"])
def test_un_passage_arrete_apres_des_gestes_compte_et_deux_font_partir_la_note(gh, prepare, quoi):
    _vide(gh)
    prepare(gh)
    assert palier.suite_du_testeur(_marques(gh), MAINTENANT)[0] == quoi


def test_deux_passages_arretes_en_route_et_la_note_part_sans_le_testeur(projet, gh, depot, tmp_path):
    _vide(gh)
    _testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=2))
    _arrete(gh, 53, hours=1)
    _testeur(gh, lots.ENVOYE, quand=_il_y_a(minutes=50))
    _arrete(gh, 41, minutes=20)
    corps = palier.demo_si_videe(piloter(projet, gh, depot, Agents(NOTE), tmp_path))
    assert "Le testeur n'a pas pu le jouer (2 passages sans récit prouvé" in corps and "chrome est au premier plan" in corps
    assert _envois_au_pc(gh) == [], "il n'est pas renvoyé une troisième fois"
    assert "Jouer.cmd" in corps and _marques(gh)[-1]["etat"] == palier.DEMO, "le build existe : la note le montre"


def _joue(projet, gh, depot, tmp_path, verdict, *reponses):
    """L'étape est vidée, le testeur a rendu son verdict, et la note de démo est posée."""
    _vide(gh)
    _testeur(gh, lots.ENVOYE)
    _verdict(gh, verdict)
    agents = Agents(NOTE, *reponses)
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    palier.demo_si_videe(pilote)
    return pilote, agents


def test_tenue_ouvre_l_etape_suivante_sans_attendre_le_proprietaire(projet_ouvert, gh, depot, tmp_path):
    pilote, agents = _joue(projet_ouvert, gh, depot, tmp_path, "TENUE_AVEC_PEINE", _proposition())
    assert pilote.tour()[-1] == "#5 palier proposé [claude/fable@high] — palier 2, 3 lot(s)"
    consigne = agents.appels[1]["consigne"]
    assert "TENUE AVEC PEINE" in consigne and "La France n'a pas de ville, et rien ne mène au Zab." in consigne
    assert pilote.tour() == [f"#104 palier ouvert — {SUIVANT} : #101, #102, #103"], "aucun « oui » n'a été écrit"
    ouvert = next(m for m in lots.marques([{"body": gh.issues_[104]["body"]}]) if m.get("etat") == "ouvert")
    assert (ouvert["par"], ouvert["verdict"], ouvert["refus"]) == ("testeur", "TENUE_AVEC_PEINE", 0)
    assert "ton « non »" in gh.issues_[104]["body"], "le propriétaire sait qu'il peut encore refuser"
    assert len(agents.appels) == 2, "ouvrir n'appelle personne"


def test_sans_le_reglage_le_verdict_du_testeur_n_ouvre_rien(projet, gh, depot, tmp_path):
    pilote, _ = _joue(projet, gh, depot, tmp_path, "TENUE", _proposition())
    pilote.tour()
    assert pilote.tour() == ["RIEN"] and "creer_jalon" not in gh.noms_des_gestes()
    gh.commentaire_humain(5, "oui")
    assert pilote.tour() == [f"#104 palier ouvert — {SUIVANT} : #101, #102, #103"]


def test_non_tenue_bloque_l_etape_suivante_et_fait_proposer_la_correction(projet, gh, depot, tmp_path):
    pilote, agents = _joue(projet, gh, depot, tmp_path, "NON_TENUE", _proposition())
    assert "Le testeur l'a joué avant toi : **NON TENUE**" in gh.dits(5)
    pilote.tour()
    consigne = agents.appels[1]["consigne"]
    assert "NON TENUE" in consigne and "corrige d'abord" in consigne and "rien ne mène au Zab" in consigne
    assert "Propose d'avance le palier 2 : l'étape suivante de `CAP.md`" not in consigne
    proposition = _marques(gh)[-1]
    assert proposition["etat"] == palier.PROPOSITION and proposition["corrige"] is True
    assert proposition["sortie"]["palier_atteint"] is False, "un palier non tenu n'est jamais dit atteint"
    assert "le testeur a jugé l'étape non tenue" in gh.issues_[5]["comments"][-1]["body"]
    assert pilote.tour() == ["RIEN"] and "creer_jalon" not in gh.noms_des_gestes(), "sans le réglage, rien ne s'ouvre"


def test_non_tenue_ouvre_un_tour_de_correction_et_un_seul(projet_ouvert, gh, depot, tmp_path):
    pilote, _ = _joue(projet_ouvert, gh, depot, tmp_path, "NON_TENUE", _proposition())
    pilote.tour()
    assert pilote.tour() == [f"#104 palier ouvert — {SUIVANT} : #101, #102, #103"]
    corps = gh.issues_[104]["body"]
    ouvert = next(m for m in lots.marques([{"body": corps}]) if m.get("etat") == "ouvert")
    assert (ouvert["par"], ouvert["verdict"], ouvert["corrige"], ouvert["refus"]) == ("testeur", "NON_TENUE", 5, 1)
    assert "corrige le palier 1" in corps and "non tenu" in corps


def test_deux_non_tenue_de_suite_et_le_cto_tranche_sans_appeler_le_proprietaire(projet_ouvert, gh, depot, tmp_path):
    """Le propriétaire ne veut pas que la chaîne l'attende : au bout de `refus_max` corrections, le CTO passe à
    l'étape suivante en y emportant les défauts, et elle s'ouvre seule."""
    gh.issues_[5]["body"] += "\n" + lots.marque(role="pilote", etat="ouvert", par="testeur", verdict="NON_TENUE",
                                                corrige=3, refus=1)
    pilote, agents = _joue(projet_ouvert, gh, depot, tmp_path, "NON_TENUE", _proposition())
    pilote.tour()
    consigne = agents.appels[1]["consigne"]
    assert "tu tranches" in consigne and "l'étape suivante de `CAP.md`" in consigne
    assert "ne passe pas à l'étape suivante" not in consigne, "pas un tour de correction de plus"
    proposition = _marques(gh)[-1]
    assert "corrige" not in proposition and proposition["sortie"]["tranche"] is True
    assert "tranche" in gh.issues_[5]["comments"][-1]["body"]
    assert not [c for c in gh.issues_[5]["comments"] if "@moi" in (c.get("body") or "")], "personne n'est appelé"
    assert pilote.tour() == [f"#104 palier ouvert — {SUIVANT} : #101, #102, #103"] and len(agents.appels) == 2
    ouvert = next(m for m in lots.marques([{"body": gh.issues_[104]["body"]}]) if m.get("etat") == "ouvert")
    assert ouvert["refus"] == 0 and "corrige" not in ouvert, "le compte repart : ce palier ne corrige pas"
    assert "corrige le palier" not in gh.issues_[104]["body"]


def test_si_le_proprietaire_a_parle_la_suite_est_reproposee_puis_s_ouvre_sans_son_oui(projet_ouvert, gh, depot,
                                                                                      tmp_path):
    pilote, agents = _joue(projet_ouvert, gh, depot, tmp_path, "TENUE", _proposition(), _proposition())
    gh.commentaire_humain(5, "Non : la carte est laide. Corrige-la avant d'aller plus loin.")
    pilote.tour()
    assert "la carte est laide" in agents.appels[1]["consigne"]
    assert "creer_jalon" not in gh.noms_des_gestes(), "sa parole fait reproposer avant d'ouvrir"
    assert pilote.tour() == [f"#104 palier ouvert — {SUIVANT} : #101, #102, #103"], "puis la chaîne repart seule"
    ouvert = next(m for m in lots.marques([{"body": gh.issues_[104]["body"]}]) if m.get("etat") == "ouvert")
    assert ouvert["par"] == "cto" and len(agents.appels) == 2


def test_ce_que_le_proprietaire_ecrit_apres_la_reproposition_la_fait_refaire(projet_ouvert, gh, depot, tmp_path):
    pilote, agents = _joue(projet_ouvert, gh, depot, tmp_path, "TENUE", _proposition(), _proposition(),
                           _proposition())
    gh.commentaire_humain(5, "Non : la carte est laide.")
    pilote.tour()
    gh.commentaire_humain(5, "Et la musique trop forte.")
    pilote.tour()
    assert "la musique trop forte" in agents.appels[2]["consigne"] and "creer_jalon" not in gh.noms_des_gestes()


def test_sans_verdict_du_testeur_la_suite_s_ouvre_aussi(projet_ouvert, gh, depot, tmp_path):
    """Un testeur qui n'a pas pu jouer ne fait pas attendre la chaîne non plus."""
    _vide(gh)
    _testeur(gh, lots.ENVOYE, quand=_il_y_a(hours=7))
    _testeur(gh, lots.ATTENTE, quand=_il_y_a(minutes=20), raison="le propriétaire est au clavier")
    agents = Agents(NOTE, _proposition())
    pilote = piloter(projet_ouvert, gh, depot, agents, tmp_path)
    palier.demo_si_videe(pilote)
    pilote.tour()
    assert "sans t'attendre" in gh.issues_[5]["comments"][-1]["body"]
    assert pilote.tour() == [f"#104 palier ouvert — {SUIVANT} : #101, #102, #103"]
    assert "Ouvert sur la proposition du CTO" in gh.issues_[104]["body"]


def test_un_lot_reporte_se_ferme_quand_l_etape_suivante_s_ouvre(projet_ouvert, gh, depot, tmp_path):
    pilote, _ = _joue(projet_ouvert, gh, depot, tmp_path, "TENUE", _proposition())
    gh.ajouter_issue(12, "La caserne", ("lot", "bloque", "ville", "pc"), corps=FICHE)
    gh.commenter_issue(12, lots.marque(role="pilote", etat=lots.BLOQUE, raison="déjà fait"))
    gh.commenter_issue(12, lots.marque(role="cto", etat="decision", decision="reporter", a_revoir="déjà fait"))
    pilote.tour()
    pilote.tour()
    assert ("fermer_issue", 12, True) in gh.gestes, "il ne repartirait jamais seul"


def test_ce_que_le_proprietaire_ecrit_pendant_que_le_testeur_joue_compte(projet_ouvert, gh, depot, tmp_path):
    """Le build figé est prêt avant la note : s'il le joue et écrit avant elle, sa parole ne se perd pas."""
    _vide(gh)
    _testeur(gh, lots.ENVOYE)
    gh.commentaire_humain(5, "J'ai joué : je n'ai pas su entrer dans la ville.")
    agents = Agents(_proposition())
    pilote = piloter(projet_ouvert, gh, depot, agents, tmp_path)
    pilote.tour()
    assert "je n'ai pas su entrer dans la ville" in agents.appels[0]["consigne"]


def test_une_etape_va_de_ses_lots_fermes_a_la_suivante_sans_le_proprietaire(projet_ouvert, gh, depot, tmp_path):
    _vide(gh)
    agents = Agents(NOTE, _proposition(), PLAN)
    pilote = piloter(projet_ouvert, gh, depot, agents, tmp_path)
    palier.demo_si_videe(pilote)            # le build figé, puis le testeur envoyé au PC
    _verdict(gh, "TENUE")                   # le PC répond : il a joué
    palier.demo_si_videe(pilote)            # la note de démo, avec son rapport
    pilote.tour()                           # le CTO propose l'étape suivante
    pilote.tour()                           # le verdict l'ouvre
    pilote.tour()                           # son premier lot est pris
    assert lots.palier_courant(lots.paliers(gh.jalons())).numero == 2 and "en-cours" in gh.etiquettes(101)
    assert agents.modeles() == ["fable", "fable", "opus"]
    assert not [c for c in gh.issues_[5]["comments"] if lots.ecrit_par_le_proprietaire(c, "moi")]


# ------------------------------------- un CTO qui ne rend pas la suite est rappelé, sans fin
# Le défaut que ces tests gardent : après deux échecs du CTO, l'issue disait « Il ne sera pas rappelé seul : écris
# de nouveau ici pour le relancer », et l'étape attendait le propriétaire.
@pytest.mark.parametrize("ages, rappele", [
    ([], True), ([5], True), ([10, 5], False), ([200, 59], False), ([200, 60], True), ([200, 61], True),
    ([300, 200, 10], False), ([300, 200, 90], True)],
    ids=["aucun échec", "un échec", "deux échecs frais", "un peu moins d'une heure", "une heure", "plus d'une heure",
         "trois échecs, le dernier frais", "trois échecs, le dernier ancien"])
def test_le_cto_est_rappele_au_tour_suivant_puis_une_heure_apres_son_dernier_echec(ages, rappele):
    echecs = [{"role": "cto", "etat": lots.ECHEC, "quand": _il_y_a(minutes=age)} for age in ages]
    assert palier.cto_a_rappeler(echecs, MAINTENANT) is rappele


def test_un_echec_dont_l_instant_ne_se_lit_pas_ne_retient_pas_le_rappel():
    echecs = [{"role": "cto", "etat": lots.ECHEC, "quand": ""}, {"role": "cto", "etat": lots.COUPE}]
    assert palier.cto_a_rappeler(echecs, MAINTENANT) is True, "sans instant lisible, l'étape ne reste pas arrêtée"


def test_apres_une_parole_du_proprietaire_le_cto_en_echec_est_rappele_sans_qu_il_recrive(projet, gh, depot, tmp_path):
    gh.commentaire_humain(5, "Maintenant la paix.")
    agents = Agents({"code": 1}, {"coupe": True}, _proposition())
    pilote = piloter(projet, gh, depot, agents, tmp_path)
    assert _reponse(pilote) is True and _reponse(pilote) is True
    assert _reponse(pilote) is False and len(agents.appels) == 2, "dans l'heure, il n'est pas rappelé à chaque tour"
    assert "écris de nouveau" not in gh.dits(5) and "Le pilote le rappelle dans une heure" in gh.dits(5)
    pilote.maintenant = lambda: MAINTENANT + timedelta(minutes=61)
    assert _reponse(pilote) is True and _marques(gh)[-1]["etat"] == palier.PROPOSITION, "sans que le propriétaire récrive"


@pytest.mark.parametrize("pose_a, rappele", [("2026-11-16T09:30:00Z", False), ("2026-11-16T08:59:00Z", True)],
                         ids=["il y a une demi-heure", "il y a plus d'une heure"])
def test_un_echec_sans_instant_dans_sa_marque_prend_celui_de_son_commentaire(projet, gh, depot, tmp_path, pose_a, rappele):
    """Les échecs posés avant que leur marque porte son instant se datent par leur commentaire, tel que GitHub l'écrit."""
    _vide(gh)
    _demo_posee(gh)
    for _ in range(2):
        gh.issues_[5]["comments"].append({"body": "🤖 **CTO** n'a pas rendu le palier suivant.\n\n"
                                                  + lots.marque(role="cto", etat=lots.ECHEC),
                                          "author": {"login": "moi"}, "createdAt": pose_a})
    agents = Agents(_proposition())
    assert _d_avance(piloter(projet, gh, depot, agents, tmp_path)) is rappele and len(agents.appels) == int(rappele)
