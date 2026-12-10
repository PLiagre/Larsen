"""Le suivi quotidien du matin (uniquement des fonctionnalités, zéro jargon) et ce que la chaîne coûte.

Les coûts se relèvent dans les marques invisibles des commentaires sur GitHub
(`atelier couts`). Le suivi quotidien du matin, lui, ne présente au propriétaire
que des fonctionnalités, l'avancement dans le temps de la feuille de route et
les choix faits par le CTO, sans aucun terme technique.
"""

from __future__ import annotations

from datetime import datetime, timedelta, timezone
import json

import pytest

from atelier import consignes, journal, lots, pc, suivi
from atelier.journal import Mesure

from conftest import MAINTENANT, PALIER, Agents, piloter

FICHE = """## Ce que je joue de plus
Je lève une armée.

## Ce que je vois à la démo
Une armée sur la carte.

## La règle du monde
Les soldats sont des habitants. Niveau 2.
"""
FORMULAIRE = "### Ce que je joue de plus\n\nJe trace une route.\n\n### Ce que je vois à la démo\n\nUne route sur la carte.\n"
MATIN = MAINTENANT + timedelta(hours=1)
CE_MATIN = "2026-11-16T08:00:00Z"
PLAN = {"sortie": {"decision": "plan", "resume": "La levée.", "etapes": [
    {"titre": "La règle", "quoi": "armees.py", "qui": "chef", "tests": "test_armees.py"}]}}
FIDELE = """> **Avancé** : on lève enfin une armée.
> **En attente** : rien.
> **Pour toi** : rien.

### Nouvelles fonctionnalités depuis hier

**Lever une armée**
Tu peux désormais lever une armée directement depuis la carte.

### En cours de préparation
- Rien en cours pour le moment.

### Retours du testeur
- Aucun essai depuis hier.

### Choix pris par le CTO depuis hier, pour information
- Aucun nouveau choix depuis hier."""


def _marque(role="chef", cout=0.5, duree=90, **champs):
    """La marque d'un appel mesuré, telle que le pilote la pose."""
    return lots.marque(role=role, agent="claude/x", machine="vps", mesure={"cout": cout, "duree": duree}, **champs)


def _mesure(lot, role, cout=0.5, duree=90, quand=MAINTENANT, **plus):
    return Mesure(lot=lot, role=role, quand=quand, mesure={"cout": cout, "duree": duree, **plus})


def _livre(gh, commentaires=()):
    """Le lot #10, livré ce matin par la PR #50 ; rend la liste des PR fusionnées que GitHub donnera."""
    gh.ajouter_issue(10, "Lever une armée", ("lot", "livre", "monde"), corps=FICHE, etat="CLOSED")
    gh.ajouter_pr(50, "lot/10-lever-une-armee", etat="MERGED", commentaires=commentaires)
    gh.prs_[50]["mergedAt"] = CE_MATIN
    fusionnees = [{"number": 50, "title": "Lot #10", "headRefName": "lot/10-lever-une-armee", "mergedAt": CE_MATIN,
                   "url": "https://x/pull/50"}]
    gh.json = lambda *a: fusionnees
    return fusionnees


def _arrete(gh, *marques_du_cto):
    """Le lot #12, arrêté faute de licence."""
    gh.ajouter_issue(12, "La caserne", ("lot", "bloque", "ville", "pc"), corps=FICHE)
    for texte in (lots.marque(role="pilote", etat=lots.BLOQUE, raison="il faut une licence"), *marques_du_cto):
        gh.commenter_issue(12, texte)


def _avec_roadmap(projet):
    dossier = projet.racine / "docs" / "suivi"
    dossier.mkdir(parents=True, exist_ok=True)
    (dossier / "roadmap.json").write_text(json.dumps({
        "projet": "Essai",
        "objectif": "Une démo jouable complète.",
        "debut_projet": "2026-11-15",
        "etapes": [
            {
                "numero": 0, "titre": "Le départ", "promesse": "Lever une armée.",
                "duree_min_jours": 7, "duree_max_jours": 14, "statut": "a_valider",
                "debut": "2026-11-15", "jouable_le": "2026-11-16", "valide_le": None,
                "fonctionnalites": [
                    {"titre": "Lever une armée", "theme": "Combat",
                     "description": "Le joueur lève une armée sur la carte.", "statut": "jouable", "date": "2026-11-16"},
                ],
            },
            {
                "numero": 1, "titre": "La suite", "promesse": "Agrandir le royaume.",
                "duree_min_jours": 7, "duree_max_jours": 7, "statut": "a_venir",
                "debut": None, "jouable_le": None, "valide_le": None,
                "fonctionnalites": [
                    {"titre": "Construire une caserne", "theme": "Progression",
                     "description": "Recruter de nouvelles troupes.", "statut": "a_faire", "date": None},
                ],
            },
        ],
        "apres_tranche": [],
        "choix_cto": [
            {"id": "c1", "date": "2026-11-15", "theme": "Combat",
             "decision": "Le nombre de soldats est plafonné à 20.",
             "raison": "Garde les batailles lisibles.", "reversible": True, "statut": "a_valider"},
        ],
        "historique": [
            {"date": "2026-11-15", "etapes_jouables": 0, "etapes_validees": 0,
             "fonctionnalites_jouables": 0, "fonctionnalites_total": 2,
             "etape_active": "0. Le départ", "resume": "Lancement du projet."},
        ],
    }, ensure_ascii=False), encoding="utf-8")


# -------------------------------------------------------------- la fiche
def test_une_section_se_lit_dans_la_fiche_comme_dans_le_formulaire():
    assert journal.section(FICHE, "Ce que je joue de plus") == "Je lève une armée."
    assert journal.section(FICHE, "La règle du monde") == "Les soldats sont des habitants. Niveau 2."
    assert journal.section(FORMULAIRE, "Ce que je vois à la démo") == "Une route sur la carte."
    assert journal.section(FORMULAIRE.replace("\n", "\r\n"), "Ce que je joue de plus") == "Je trace une route."


def test_une_section_absente_est_vide():
    assert journal.section(FICHE, "Les preuves") == ""
    assert journal.section(FICHE, "Ce que je joue") == "", "un début de titre n'est pas le titre"
    assert journal.section("", "Ce que je joue de plus") == "" and journal.section(None, "Ce que je joue de plus") == ""


# ------------------------------------------------------------ les mesures
def test_seules_les_marques_d_un_role_qui_portent_une_mesure_comptent():
    commentaires = [{"body": _marque("chef", etat="plan") + "\n" + _marque("lecteur", cout=0.01)},
                    {"body": lots.marque(role="chef", etat="envoye")},
                    {"body": _marque("pilote")}, {"body": _marque("depanneur")},
                    {"body": lots.marque(role="chef", mesure="0,50 $")}, {"body": "Un mot du propriétaire."}]
    lues = journal.mesures_des_commentaires(10, commentaires)
    assert [(m.lot, m.role, m.cout, m.duree) for m in lues] == [(10, "chef", 0.5, 90), (10, "lecteur", 0.01, 90)]


def test_une_mesure_porte_la_date_de_son_commentaire():
    datee, sans_date, illisible = (journal.mesures_des_commentaires(10, [{"body": _marque(), **plus}])[0]
                                   for plus in ({"createdAt": "2026-11-16T09:30:00Z"}, {}, {"createdAt": "hier"}))
    assert datee.quand == datetime(2026, 11, 16, 9, 30, tzinfo=timezone.utc)
    assert sans_date.quand is None and illisible.quand is None


def test_les_mesures_d_un_lot_viennent_de_son_issue_et_de_sa_pr(projet, gh):
    gh.ajouter_issue(10, "Lever une armée")
    gh.commenter_issue(10, _marque("cto", cout=2.0, etat="decision"))
    gh.ajouter_pr(50, "lot/10-lever-une-armee", commentaires=[_marque("chef", etat="plan"), _marque("relecteur", cout=1.0)])
    gh.ajouter_issue(11, "Les frontières")
    gh.commenter_issue(11, _marque("chef", cout=0.25, etat="coupe"))
    lues = journal.mesures_des_lots(gh, projet, [10, 11])
    assert [(m.lot, m.role, m.cout) for m in lues] == [(10, "cto", 2.0), (10, "chef", 0.5), (10, "relecteur", 1.0),
                                                      (11, "chef", 0.25)]


# ------------------------------------------------------------- la table
def test_la_table_compte_et_additionne_par_role_par_lot_et_pour_tous():
    table = journal.table_des_couts([_mesure(10, "chef", 1.0, 600), _mesure(10, "chef", 0.5, 45),
                                     _mesure(11, "chef", 2.25, 15), _mesure(10, "relecteur", 0.75, 30),
                                     _mesure(11, "cto", 3.0, 6)], {10: "Lever une armée"}).splitlines()
    assert table[2:6] == ["| cto | 1 | 6 s | 3.00 $ | — |", "| chef | 3 | 11 min | 3.75 $ | — |",
                          "| relecteur | 1 | 30 s | 0.75 $ | — |", "| **tous** | 5 | 11 min | 7.50 $ | — |"]
    assert table[-2:] == ["| #10 Lever une armée | 3 | 11 min | 2.25 $ | — |", "| #11 | 2 | 21 s | 5.25 $ | — |"]
    assert not [l for l in table if l.startswith(("| developpeur", "| lecteur"))], "un rôle sans appel n'a pas de ligne"


def test_un_appel_coupe_est_compte_a_part_et_sans_cout():
    coupe = Mesure(lot=10, role="chef", quand=MAINTENANT, mesure={"coupe": True, "modeles": {"opus": {"sortie": 200}}})
    table = journal.table_des_couts([_mesure(10, "chef", 0.5, 90), coupe]).splitlines()
    assert coupe.cout == 0.0 and coupe.duree == 0
    assert table[2] == "| chef | 2 | 1 min | 0.50 $ | 1 |" and table[3] == "| **tous** | 2 | 1 min | 0.50 $ | 1 |"


def test_la_table_dit_ou_en_est_l_abonnement_au_dernier_appel():
    table = journal.table_des_couts([
        _mesure(10, "chef", quand=MAINTENANT, limites={"cinq_heures": 0.4, "semaine": 0.12}),
        _mesure(10, "chef", quand=MAINTENANT - timedelta(hours=5), limites={"cinq_heures": 0.9, "semaine": 0.05}),
        _mesure(10, "chef", quand=None, limites={"cinq_heures": 1.0, "semaine": 1.0})])
    assert table.splitlines()[-1] == ("Abonnement, au dernier appel : limite de cinq heures à 40%, limite hebdomadaire "
                                      "à 12% (elle était à 5% au premier appel compté).")
    muette = journal.table_des_couts([_mesure(10, "chef", limites={"cinq_heures": 0.4, "semaine": None})])
    assert muette.endswith("limite de cinq heures à 40%, limite hebdomadaire à non dite.")
    assert "Abonnement" not in journal.table_des_couts([_mesure(10, "chef")]), "sans limite dite, pas de ligne"


def test_sans_mesure_la_table_le_dit():
    assert journal.table_des_couts([]) == "Aucun appel mesuré."


def test_le_cout_d_un_appel_du_pc_et_d_un_appel_coupe_remonte_comme_les_autres(projet, gh, depot, tmp_path):
    """Le défaut : le coût d'un appel du PC restait dans le journal du PC, et un appel coupé n'en avait pas."""
    gh.ajouter_issue(10, "Lever une armée", corps=FICHE)
    gh.ajouter_issue(11, "La caserne", ("lot", "en-cours", "ville", "pc"), corps=FICHE)
    pilote = piloter(projet, gh, depot, Agents({**PLAN, "cout": 1.25}, {"coupe": True}), tmp_path)
    pilote.tour()
    pilote.tour()
    pc.travailler(projet, gh, depot, issue=11, journal=tmp_path / "pc.jsonl",
                  executeur_agents=Agents({**PLAN, "cout": 2.0}))
    mesures = journal.mesures_des_lots(gh, projet, [10, 11])
    assert [(m.lot, m.cout, bool(m.mesure.get("coupe"))) for m in mesures] == [(10, 1.25, False), (10, 0.0, True),
                                                                              (11, 2.0, False)]
    table = journal.couts_du_palier(gh, projet).splitlines()
    assert table[2] == "| chef | 3 | 3 min | 3.25 $ | 1 |"
    assert "| #11 La caserne | 1 | 1 min | 2.00 $ | — |" in table
    assert table[-1].startswith("Abonnement, au dernier appel : limite de cinq heures à 20%")


def test_le_cout_de_la_fiche_de_reparation_remonte(projet, gh, depot, tmp_path, monkeypatch):
    from atelier import traces
    monkeypatch.setattr(traces, "lire_run", lambda depot, run, lignes=80: "FAILED test_faim.py::test_soudure")
    gh.run_master = {"status": "completed", "conclusion": "failure", "databaseId": 77, "url": "https://x/run/77"}
    fiche = {"titre": "Réparer la soudure", "piste": "monde", "machine": "vps", "meneur": "chef",
             "joueur": "Tous les lots attendent.", "samedi": "master est vert", "regle": "faim.py", "preuves": ["pytest"]}
    piloter(projet, gh, depot, Agents({"sortie": fiche, "cout": 2.0}), tmp_path).tour()
    assert gh.issues_[101]["title"] == "Réparer la soudure"
    assert [(m.role, m.cout) for m in journal.mesures_des_lots(gh, projet, [101])] == [("cto", 2.0)]


def test_le_cout_du_cto_sur_l_issue_du_palier_est_compte(projet, gh):
    gh.ajouter_issue(5, PALIER, ("palier",))
    gh.commenter_issue(5, _marque("cto", cout=4.0, etat="proposition"))
    assert "| cto | 1 | 1 min | 4.00 $ | — |" in journal.couts_du_palier(gh, projet).splitlines()


# -------------------------------------------------- où en est chaque lot
def test_a_revoir_samedi_ne_garde_que_les_choix_que_le_cto_a_pris_seul():
    commentaires = [{"body": lots.marque(role="cto", etat="decision", decision="trancher", a_revoir="un homme pour dix foyers")},
                    {"body": lots.marque(role="cto", etat="decision", decision="relancer", a_revoir="  ")},
                    {"body": lots.marque(role="cto", etat="arbitrage", a_revoir="un arbitrage n'est pas un choix")},
                    {"body": lots.marque(role="chef", etat="decision", a_revoir="le chef ne décide pas")},
                    {"body": "à revoir à la démo : un mot du propriétaire"}]
    assert journal.a_revoir_samedi(10, "Lever une armée", commentaires) == ["#10 Lever une armée : un homme pour dix foyers"]


def test_un_lot_en_cours_dit_son_plan_son_etape_sa_relecture_ou_sa_fusion():
    plan = {"role": "chef", "etat": "plan", "etapes": 2}
    faites = [plan, {"role": "chef", "etat": "etape", "etape": 1, "fini": True},
              {"role": "chef", "etat": "etape", "etape": 2, "fini": False}, {"role": "chef", "etat": "etape", "etape": 2, "fini": True}]
    assert journal.ou_en_est([]) == journal.ou_en_est([{"role": "chef", "etat": "coupe"}]) == "son plan s'écrit"
    assert journal.ou_en_est([plan]) == "étape 1 sur 2" and journal.ou_en_est(faites[:3], "attente") == "étape 2 sur 2"
    assert journal.ou_en_est(faites, "attente") == "ses tests tournent"
    assert journal.ou_en_est(faites, "rouge") == "en correction, la CI est rouge"
    assert journal.ou_en_est(faites, "vert") == "en relecture"
    corriger = faites + [{"role": "relecteur", "verdict": "CORRIGER"}]
    assert journal.ou_en_est(corriger, "vert") == "en correction après la relecture"
    assert journal.ou_en_est(corriger + [{"role": "relecteur", "verdict": "ACCEPTE"}], "vert") == "accepté, il attend sa fusion"


# -------------------------------------------------------------- le relevé
def test_le_releve_donne_les_fonctionnalites_livrees_chaine_et_direct_sans_jargon(projet, gh):
    fusionnees = _livre(gh)
    gh.ajouter_pr(60, "direct/nouvelle-arme", etat="MERGED",
                  corps="## Ce que je joue de plus\nJe manie une hache lourde.\n")
    gh.ajouter_pr(61, "direct/refonte", etat="MERGED", corps="Refonte interne sans changement en jeu.")
    fusionnees.append({"number": 40, "title": "La veille", "headRefName": "lot/9-la-veille",
                       "mergedAt": "2026-11-15T10:59:00Z", "url": "u"})
    fusionnees.append({"number": 60, "title": "Étape 1 — La hache lourde", "headRefName": "direct/nouvelle-arme",
                       "mergedAt": CE_MATIN, "url": "u"})
    fusionnees.append({"number": 61, "title": "Refonte", "headRefName": "direct/refonte", "mergedAt": CE_MATIN, "url": "u"})
    r = journal.releve(gh, projet, MATIN)
    assert r.livres == [
        {"titre": "Lever une armée", "joueur": "Je lève une armée.", "demo": "Une armée sur la carte."},
        {"titre": "La hache lourde", "joueur": "Je manie une hache lourde.", "demo": ""},
    ]
    assert suivi.jargon_detecte(r.texte) == []
    assert "Lever une armée" in r.texte and "La hache lourde" in r.texte and "Refonte" not in r.texte


def test_le_releve_dit_ou_en_est_une_fonctionnalite_en_cours_sans_jargon(projet, gh):
    gh.ajouter_issue(11, "Les frontières", ("lot", "en-cours", "interface", "pc"), corps=FICHE)
    gh.ajouter_issue(13, "Les noms des pays", ("lot", "en-cours", "interface"), corps=FICHE)
    gh.ajouter_issue(14, "Pas encore pris", ("lot", "pret", "monde"), corps=FICHE)
    gh.ajouter_pr(51, "lot/11-les-frontieres", ci="attente", commentaires=[
        lots.marque(role="chef", etat="plan", etapes=2), lots.marque(role="chef", etat="etape", etape=1, fini=True)])
    r = journal.releve(gh, projet, MATIN)
    assert r.en_cours == ["Les frontières : en construction (partie 2 sur 2)",
                          "Les noms des pays : en préparation"]
    assert suivi.jargon_detecte(r.texte) == []
    assert "Pas encore pris" not in r.texte


def test_le_releve_dit_la_raison_d_une_fonctionnalite_en_attente(projet, gh):
    _arrete(gh)
    r = journal.releve(gh, projet, MATIN)
    assert r.arretes == ["La caserne : il faut une licence (examiné par le CTO)"]
    assert r.pour_toi == [] and suivi.jargon_detecte(r.texte) == []


def test_ce_que_le_cto_laisse_au_proprietaire_lui_est_dit_sans_que_rien_ne_l_attende(projet, gh):
    """Le journal disait « attend ta décision » d'une fonctionnalité que le CTO avait sortie de l'étape : rien ne
    l'attendait, l'étape avançait sans elle. Il dit maintenant ce qui est : mise de côté, et un mot la relance."""
    _arrete(gh, lots.marque(role="cto", etat="decision", decision="proprietaire", pourquoi="une licence payante"))
    r = journal.releve(gh, projet, MATIN)
    assert r.arretes == ["La caserne : il faut une licence (mis de côté par le CTO : l'étape n'en dépend plus)"]
    assert r.pour_toi == ["La caserne : mis de côté par le CTO (une licence payante). L'étape n'en dépend plus ; "
                          "un mot de toi le relance quand tu veux"]
    assert suivi.jargon_detecte(r.texte) == []


def test_le_pc_en_pause_est_dit_sans_terme_technique(projet, gh):
    assert journal.releve(gh, projet, MATIN).pour_toi == []
    gh.variables_["PC_ACTIF"] = "non"
    r = journal.releve(gh, projet, MATIN)
    assert len(r.pour_toi) == 1 and "en pause" in r.pour_toi[0]
    assert suivi.jargon_detecte(r.texte) == []


def test_la_chaine_en_pause_est_dite_sans_terme_technique(projet, gh):
    gh.variables_["CHAINE_ACTIVE"] = "non"
    r = journal.releve(gh, projet, MATIN)
    assert len(r.pour_toi) == 1 and "chaîne est en pause" in r.pour_toi[0]
    assert suivi.jargon_detecte(r.texte) == []


def test_une_etape_prete_a_jouer_est_dite_au_proprietaire_sans_jargon(projet, gh):
    gh.ajouter_issue(10, "Lever une armée", ("lot", "livre", "monde"), corps=FICHE, etat="CLOSED")
    gh.ajouter_issue(11, "Les frontières", ("lot", "livre", "interface"), corps=FICHE, etat="CLOSED")
    gh.issues_[10]["closedAt"], gh.issues_[11]["closedAt"] = "2026-11-15T12:58:00Z", "2026-11-16T10:02:00Z"
    r = journal.releve(gh, projet, MATIN)
    # La phrase ne demande plus un accord : elle invite à jouer, et dit ce que fait un « oui ».
    assert r.pour_toi == ["L'étape « La première guerre » est prête à être jouée depuis le 16/11 : "
                          "essaie-la manette en main. Ton « oui » lance la suite, et ce que tu écris la fait ajuster"]
    assert suivi.jargon_detecte(r.texte) == []


def test_une_etape_qui_garde_une_fonctionnalite_ouverte_n_est_pas_prete(projet, gh):
    assert journal.releve(gh, projet, MATIN).pour_toi == []
    gh.ajouter_issue(10, "Lever une armée", ("lot", "livre", "monde"), corps=FICHE, etat="CLOSED")
    gh.ajouter_issue(11, "Les frontières", ("lot", "pret", "interface"), corps=FICHE)
    gh.ajouter_issue(20, "Le trésor", ("lot", "livre", "monde"), jalon="Palier 3 — L'argent", corps=FICHE, etat="CLOSED")
    assert journal.releve(gh, projet, MATIN).pour_toi == []


def _etape_videe(gh):
    gh.ajouter_issue(5, PALIER, ("palier",), corps="Je lève une armée.\n\nSes lots : #10")
    gh.ajouter_issue(10, "Lever une armée", ("lot", "livre", "monde"), corps=FICHE, etat="CLOSED")


def test_le_suivi_resume_les_retours_du_testeur_sans_jargon(projet, gh):
    assert journal.releve(gh, projet, MATIN).testeur == []
    _etape_videe(gh)
    gh.commenter_issue(5, "# Le testeur a joué\n\n" + lots.marque(
        role="testeur", etat="joue", verdict="NON_TENUE", a_corriger=["La France n'a pas de ville.", "Le tracé reste rouge"]))
    r = journal.releve(gh, projet, MATIN)
    assert r.testeur == ["Il a essayé « La première guerre » : non tenue. À corriger en priorité : "
                         "La France n'a pas de ville ; Le tracé reste rouge"]
    redaction = journal.redaction_du_pilote(r)
    assert "### Retours du testeur\n- Il a essayé « La première guerre » : non tenue" in redaction
    assert journal.infidele(redaction, r.texte) is None
    assert suivi.jargon_detecte(redaction) == []
    assert "### Retours du testeur\n- Aucun essai depuis hier." in journal.redaction_du_pilote(journal.Releve())


def test_un_testeur_qui_attend_l_ecran_est_dit_au_proprietaire(projet, gh):
    _etape_videe(gh)
    gh.commenter_issue(5, lots.marque(role="testeur", etat=lots.ENVOYE, build="palier-1"))
    r = journal.releve(gh, projet, MATIN)
    assert r.testeur == ["Il est en train d'essayer « La première guerre »"]
    gh.commenter_issue(5, lots.marque(role="testeur", etat=lots.ATTENTE, raison="le propriétaire est au clavier"))
    r = journal.releve(gh, projet, MATIN)
    assert r.testeur == ["Il attend pour essayer « La première guerre » : le propriétaire est au clavier"]
    assert any("attend que ton écran soit libre" in l for l in r.pour_toi)
    assert suivi.jargon_detecte(r.texte) == []


# Ce que le journal ne dit plus : qu'une chose attend la décision, la validation, l'accord ou la réponse du
# propriétaire. « Attend ton essai » reste : c'est une invitation à jouer.
ATTENTES_DU_PROPRIETAIRE = ("ta décision", "te laisse décider", "ton accord", "ta validation", "à valider",
                            "en attente de validation", "ta réponse", "attendent ton", "attend ton avis")


def test_rien_dans_le_journal_n_attend_le_proprietaire(projet, gh):
    """Le défaut : chaque matin, le journal disait que des choix étaient « à valider », qu'une fonctionnalité
    « attend ta décision », que des corrections « attendent ton accord ». La chaîne n'attend pas le propriétaire,
    et le pilote ne pose plus la marque qui faisait dire la dernière phrase : elle ne fait plus rien écrire."""
    _etape_videe(gh)
    gh.commenter_issue(5, lots.marque(role="testeur", etat="joue", verdict="NON_TENUE", a_corriger=[]))
    gh.commenter_issue(5, "@moi : à toi\n\n" + lots.marque(role="pilote", etat="appel", refus=2))
    _arrete(gh, lots.marque(role="cto", etat="decision", decision="proprietaire", pourquoi="une licence payante",
                            a_revoir="la caserne se passe de licence"))
    gh.ajouter_issue(13, "Le marché", ("lot", "bloque", "ville"), corps=FICHE)
    gh.commenter_issue(13, lots.marque(role="pilote", etat=lots.BLOQUE))
    r = journal.releve(gh, projet, MATIN)
    assert r.pour_toi and r.arretes and r.a_revoir, "le relevé porte bien les trois sections qui parlaient d'attendre"
    for ecrit in (r.texte, journal.redaction_du_pilote(r), journal.redaction_du_pilote(journal.Releve()),
                  consignes.journal(faits=r.texte)):
        for attente in ATTENTES_DU_PROPRIETAIRE:
            assert attente not in ecrit.lower(), attente
    assert "attend une décision" not in consignes.journal(faits="") and "ce qui attend une reprise" in consignes.journal(faits="")


@pytest.mark.parametrize("phrase", [
    "Trois choix attendent ton avis.", "La caserne attend ta décision.", "La suite attend encore ton accord.",
    "Ces réglages sont en attente de ta validation.", "Deux choix attendent ta réponse."])
def test_un_lecteur_qui_fait_attendre_le_proprietaire_est_ecarte(phrase):
    """Le défaut : sans que les faits le disent, le lecteur écrivait que des choix « attendent ton avis »."""
    raison = journal.infidele(FIDELE.replace("> **Pour toi** : rien.", f"> **Pour toi** : {phrase}"), "")
    assert raison is not None and "attend" in raison


def test_inviter_le_proprietaire_a_jouer_n_est_pas_le_faire_attendre():
    invite = FIDELE.replace("> **Pour toi** : rien.", "> **Pour toi** : l'étape attend ton essai manette en main ; "
                                                       "le testeur attend que ton écran soit libre.")
    assert journal.infidele(invite, "") is None


def test_le_retour_qui_a_ferme_une_etape_depuis_hier_est_encore_dit(projet, gh):
    _etape_videe(gh)
    gh.commenter_issue(5, lots.marque(role="testeur", etat="joue", verdict="TENUE_AVEC_PEINE", a_corriger=[]))
    gh.issues_[5]["state"] = "CLOSED"
    assert journal.releve(gh, projet, MATIN).testeur == []
    gh.issues_[5]["closedAt"] = CE_MATIN
    assert journal.releve(gh, projet, MATIN).testeur == ["Il a essayé « La première guerre » : tenue avec peine"]
    gh.issues_[5]["closedAt"] = "2026-11-10T08:00:00Z"
    assert journal.releve(gh, projet, MATIN).testeur == []


def test_quand_le_testeur_ouvre_la_suite_l_etape_prete_le_dit(projet, gh):
    from dataclasses import replace
    gh.ajouter_issue(10, "Lever une armée", ("lot", "livre", "monde"), corps=FICHE, etat="CLOSED")
    r = journal.releve(gh, replace(projet, testeur_ouvre=True), MATIN)
    assert len(r.pour_toi) == 1 and "ton avis passe toujours devant" in r.pour_toi[0]
    assert suivi.jargon_detecte(r.texte) == []


def test_le_cout_du_testeur_se_releve_comme_celui_des_autres_roles():
    table = journal.table_des_couts([_mesure(5, "testeur", cout=2.74, duree=584), _mesure(5, "cto", cout=1.0)])
    assert "| testeur | 1 | 9 min | 2.74 $ | — |" in table and "| **tous** | 2 |" in table


def test_les_choix_du_cto_du_journal_sont_ceux_pris_depuis_hier(projet, gh):
    """Le défaut : la section redisait chaque matin tous les choix du CTO depuis le début du projet, plus de trente
    lignes. Elle ne porte que ceux pris depuis le journal précédent ; le suivi de la feuille de route les garde tous."""
    _avec_roadmap(projet)
    chemin = projet.racine / "docs" / "suivi" / "roadmap.json"
    feuille = json.loads(chemin.read_text(encoding="utf-8"))
    feuille["choix_cto"].append({"id": "c0", "date": "2026-11-10", "theme": "Progression",
                                 "decision": "Le marchand ne vend que trois objets.", "raison": "", "reversible": True,
                                 "statut": "a_valider"})
    chemin.write_text(json.dumps(feuille, ensure_ascii=False), encoding="utf-8")
    _livre(gh)
    gh.commenter_issue(10, lots.marque(role="cto", etat="decision", decision="trancher", a_revoir="un homme pour dix foyers"))
    gh.issues_[10]["comments"][-1]["createdAt"] = "2026-11-12T08:00:00Z"
    gh.commenter_issue(10, lots.marque(role="cto", etat="decision", decision="trancher",
                                       a_revoir="le tireur attend deux temps"))
    gh.issues_[10]["comments"].append({"body": lots.marque(role="cto", etat="decision", decision="trancher",
                                                           a_revoir="la porte reste ouverte")})
    r = journal.releve(gh, projet, MATIN)
    assert [c.split(" — ", 1)[1] for c in r.a_revoir] == ["Le nombre de soldats est plafonné à 20.",
                                                         "le tireur attend deux temps"], \
        "ni le choix d'il y a six jours, ni celui d'il y a quatre jours, ni celui dont la date ne se lit pas"
    assert "CHOIX PRIS PAR LE CTO DEPUIS HIER, POUR INFORMATION :\n- " in r.texte
    assert "### Choix pris par le CTO depuis hier, pour information\n- " in journal.redaction_du_pilote(r)
    assert "- Aucun nouveau choix depuis hier." in journal.redaction_du_pilote(journal.Releve())
    for ancien in ("Le marchand ne vend que trois objets.", "un homme pour dix foyers"):
        assert ancien in r.tableau_de_bord, "le récapitulatif complet reste dans le suivi de la feuille de route"


def test_le_releve_rassemble_tous_les_choix_du_cto_feuille_de_route_et_github(projet, gh):
    _avec_roadmap(projet)
    _livre(gh)
    gh.commenter_issue(10, lots.marque(role="cto", etat="decision", decision="trancher", a_revoir="un homme pour dix foyers"))
    gh.ajouter_issue(5, PALIER, ("palier",))
    gh.commenter_issue(5, lots.marque(role="cto", etat="proposition", sortie={
        "note": "**Choisi seul, réversible, à revoir à la démo**\n- Quitter demande une seconde validation.\n",
        "fiches": [],
    }))
    r = journal.releve(gh, projet, MATIN)
    assert any("plafonné à 20" in c for c in r.a_revoir)
    assert any("un homme pour dix foyers" in c for c in r.a_revoir)
    assert any("seconde validation" in c for c in r.a_revoir)
    assert suivi.jargon_detecte(r.texte) == []


def test_le_releve_porte_la_table_des_couts_depuis_hier(projet, gh):
    _livre(gh, commentaires=[_marque("chef", cout=1.5, etat="plan"), _marque("relecteur", cout=0.5, verdict="ACCEPTE")])
    gh.prs_[50]["comments"].append({"body": _marque("chef", cout=40.0), "createdAt": "2026-11-12T08:00:00Z"})
    _arrete(gh, _marque("cto", cout=3.0, etat="decision", decision="reporter"))
    table = journal.releve(gh, projet, MATIN).couts.splitlines()
    assert "| **tous** | 3 | 4 min | 5.00 $ | — |" in table, "l'appel d'il y a quatre jours n'est pas compté"
    assert "| #10 Lever une armée | 2 | 3 min | 2.00 $ | — |" in table and "| #12 La caserne | 1 | 1 min | 3.00 $ | — |" in table
    assert "| **tous** | 4 | 6 min | 45.00 $ | — |" in journal.releve(gh, projet, MATIN, heures=24 * 7).couts.splitlines()
    gh.issues_.clear()
    gh.json = lambda *a: []
    assert journal.releve(gh, projet, MATIN).couts == "Aucun appel mesuré."


# ------------------------------------------------------------- la fidélité
def test_un_texte_hors_gabarit_ou_avec_jargon_est_infidele():
    assert journal.infidele(FIDELE, "") is None
    sans_entete = FIDELE.replace("> **Pour toi** : rien.\n", "")
    assert journal.infidele(sans_entete, "") == "il sort du gabarit (> **Pour toi** : absent)"
    assert "### Nouvelles fonctionnalités depuis hier absent" in journal.infidele("Tout va bien.", "")
    avec_jargon = FIDELE.replace("une armée", "le lot #10 avec Unity et la PR")
    raison = journal.infidele(avec_jargon, "")
    assert raison is not None and "jargon technique" in raison


def test_la_redaction_du_pilote_tient_dans_le_gabarit_sans_jargon(projet, gh):
    vide = journal.redaction_du_pilote(journal.Releve())
    assert journal.infidele(vide, "") is None and suivi.jargon_detecte(vide) == []
    assert "> **Avancé** : aucune nouvelle fonctionnalité depuis hier." in vide
    _livre(gh)
    gh.ajouter_issue(11, "Les frontières", ("lot", "en-cours", "interface"), corps=FICHE)
    _arrete(gh, lots.marque(role="cto", etat="decision", decision="proprietaire", pourquoi="une licence payante",
                            a_revoir="la caserne attend sa licence"))
    r = journal.releve(gh, projet, MATIN)
    redaction = journal.redaction_du_pilote(r)
    assert journal.infidele(redaction, r.texte) is None
    assert suivi.jargon_detecte(redaction) == []
    for attendu in ("> **Avancé** : Lever une armée.",
                    "> **En attente** : La caserne : il faut une licence",
                    "> **Pour toi** : La caserne : mis de côté par le CTO (une licence payante)",
                    "**Lever une armée**\nJe lève une armée. Une armée sur la carte.",
                    "### En cours de préparation\n- Les frontières : en préparation",
                    "### Choix pris par le CTO depuis hier, pour information\n- La caserne — la caserne attend sa licence"):
        assert attendu in redaction


# ----------------------------------------------------------------- écrire
def test_le_texte_fidele_du_lecteur_est_garde_avec_la_roadmap_et_sans_jargon(projet, gh, tmp_path):
    _avec_roadmap(projet)
    _livre(gh, commentaires=[_marque("chef", cout=1.5, etat="plan")])
    agents = Agents({"texte": FIDELE, "cout": 0.04})
    corps = journal.ecrire(gh, projet, maintenant=MATIN, executeur=agents, dossier=tmp_path)
    appel = agents.appels[0]
    assert appel["modele"] == "haiku" and appel["argv"][appel["argv"].index("--tools") + 1] == ""
    assert "--allowedTools" not in appel["argv"] and appel["cwd"] == tmp_path
    assert corps.startswith(FIDELE)
    assert "### Où en est la feuille de route" in corps
    assert "### Évolution dans le temps" in corps
    assert "prix de l'API" not in corps and "claude/haiku" not in corps.split("<!-- atelier")[0]
    assert suivi.jargon_detecte(corps) == []
    marques = lots.marques([{"body": corps}])
    assert marques and marques[-1]["mesure"]["cout"] == 0.04 and marques[-1]["suivi"]["date"] == "2026-11-16"
    # L'issue permanente de la feuille de route a aussi été créée.
    assert any(i["title"] == suivi.TITRE_FEUILLE_DE_ROUTE for i in gh.issues_.values())


@pytest.mark.parametrize("reponse", [
    {"code": 1, "brut": "", "erreur": "panne"},
    {"texte": "Tout va bien, rien à signaler."},
    {"texte": FIDELE.replace("une armée", "le lot #77 en C#")},
], ids=["il se tait", "il sort du gabarit", "il contient du jargon"])
def test_sans_texte_propre_du_lecteur_le_secours_ecrit_sans_jargon(projet, gh, tmp_path, reponse):
    _livre(gh)
    corps = journal.ecrire(gh, projet, maintenant=MATIN, executeur=Agents(reponse), dossier=tmp_path)
    assert corps.startswith("> **Avancé** : Lever une armée.\n> **En attente** : rien.\n> **Pour toi** : L'étape")
    assert suivi.jargon_detecte(corps) == []
    assert "Tout va bien" not in corps and "#77" not in corps
    assert gh.noms_des_gestes() == ["creer_issue", "epingler"], "le suivi quotidien ne se tait jamais"


def test_publier_ouvre_une_issue_l_epingle_et_ferme_celle_d_avant(projet, gh, tmp_path):
    gh.ajouter_issue(90, "Suivi du 15/11/2026", ("journal",), jalon=None)
    gh.ajouter_issue(91, "Un lot qui parle du journal", ("lot", "pret", "monde"))
    journal.ecrire(gh, projet, maintenant=MATIN, executeur=Agents({"texte": FIDELE}), dossier=tmp_path)
    assert gh.issues_[101]["title"] == "Suivi du 16/11/2026" and gh.etiquettes(101) == ["journal"]
    assert gh.issues_[101]["state"] == "OPEN" and gh.issues_[101]["body"].startswith("> **Avancé**")
    assert gh.gestes == [("creer_issue", "Suivi du 16/11/2026"), ("desepingler", 90), ("fermer_issue", 90, False),
                         ("epingler", 101)]
    assert gh.issues_[90]["state"] == "CLOSED" and gh.issues_[91]["state"] == "OPEN"


def test_une_epingle_refusee_ne_retient_pas_le_journal(gh):
    def refuser(numero):
        raise RuntimeError("trois issues sont déjà épinglées")
    gh.ajouter_issue(90, "Suivi de la veille", ("journal",), jalon=None)
    gh.epingler = gh.desepingler = refuser
    assert journal.publier(gh, "Suivi du jour", "le corps") == 101
    assert gh.issues_[90]["state"] == "CLOSED" and gh.issues_[101]["body"] == "le corps"


def test_sans_publication_github_n_est_pas_touche(projet, gh, tmp_path):
    _livre(gh)
    corps = journal.ecrire(gh, projet, maintenant=MATIN, publication=False, executeur=Agents({"texte": FIDELE}),
                           dossier=tmp_path)
    assert corps.startswith(FIDELE) and gh.gestes == [] and set(gh.issues_) == {10}


def test_l_appel_du_lecteur_garde_sa_trace(projet, gh, tmp_path):
    agents = Agents({"texte": "Tout va bien."})
    journal.ecrire(gh, projet, maintenant=MATIN, publication=False, executeur=agents, dossier=tmp_path)
    assert agents.appels[0]["trace"] is not None


# -------------------------------------------------------------- le palier
def test_les_couts_du_palier_comptent_ses_lots_ouverts_et_fermes(projet, gh):
    gh.jalons_.insert(0, {"number": 7, "title": "Palier 0 — Le socle", "state": "closed"})
    gh.ajouter_issue(10, "Lever une armée", ("lot", "livre", "monde"), etat="CLOSED")
    gh.ajouter_pr(50, "lot/10-lever-une-armee", etat="MERGED", commentaires=[_marque("chef", cout=1.5)])
    gh.ajouter_issue(11, "Les frontières", ("lot", "en-cours", "interface"))
    gh.commenter_issue(11, _marque("cto", cout=3.0))
    gh.ajouter_issue(8, "Le socle", ("lot", "livre", "monde"), jalon="Palier 0 — Le socle", etat="CLOSED")
    gh.commenter_issue(8, _marque("chef", cout=100.0))
    gh.ajouter_issue(9, "Hors palier", ("lot", "pret", "monde"), jalon=None)
    gh.commenter_issue(9, _marque("chef", cout=100.0))
    table = journal.couts_du_palier(gh, projet).splitlines()
    assert table[2:5] == ["| cto | 1 | 1 min | 3.00 $ | — |", "| chef | 1 | 1 min | 1.50 $ | — |",
                          "| **tous** | 2 | 3 min | 4.50 $ | — |"]
    assert table[-2:] == ["| #10 Lever une armée | 1 | 1 min | 1.50 $ | — |", "| #11 Les frontières | 1 | 1 min | 3.00 $ | — |"]
    gh.jalons_[1]["state"] = "closed"
    assert journal.couts_du_palier(gh, projet) == "Aucun appel mesuré.", "sans palier ouvert, rien n'est compté"


def test_le_cout_d_une_session_reprise_n_est_pas_compte_deux_fois(projet, gh):
    """Claude rend le cumul de la session : quatre appels à 1, 2, 3 puis 3,5 $ ont coûté 3,5 $, pas 9,5."""
    gh.ajouter_issue(10, "Lever une armée", corps=FICHE)
    for minute, cumul in enumerate((1.0, 2.0, 3.0, 3.5)):
        gh.commenter_issue(10, lots.marque(role="chef", session="s-10", mesure={"cout": cumul, "duree": 60}))
        gh.issues_[10]["comments"][-1]["createdAt"] = f"2026-11-16T10:0{minute}:00Z"
    gh.commenter_issue(10, lots.marque(role="relecteur", mesure={"cout": 0.5, "duree": 60}))
    mesures = journal.mesures_des_lots(gh, projet, [10])
    assert [round(m.cout, 2) for m in mesures] == [1.0, 1.0, 1.0, 0.5, 0.5]
    assert round(sum(m.cout for m in mesures), 2) == 4.0
    gh.commenter_issue(10, lots.marque(role="chef", session="s-10", mesure={"cout": 0.25, "duree": 60}))
    gh.issues_[10]["comments"][-1]["createdAt"] = "2026-11-16T10:09:00Z"
    assert round(journal.mesures_des_lots(gh, projet, [10])[-1].cout, 2) == 0.25
