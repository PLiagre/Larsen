"""Le suivi d'avancement fonctionnel : feuille de route dans le temps, choix du CTO et garde anti-jargon."""

from __future__ import annotations

from datetime import date, datetime, timezone
import json

import pytest

from atelier import lots, suivi

from conftest import MAINTENANT, PALIER, RACINE


def _mini_roadmap(**surcharges) -> dict:
    base = {
        "projet": "Larsen",
        "objectif": "Une démo jouable complète à la manette.",
        "debut_projet": "2026-11-29",
        "etapes": [
            {
                "numero": 0,
                "titre": "Le temps tient",
                "promesse": "Sentir chaque geste juste dans l'arène.",
                "duree_min_jours": 7,
                "duree_max_jours": 14,
                "statut": "a_valider",
                "debut": "2026-11-29",
                "jouable_le": "2026-11-29",
                "valide_le": None,
                "fonctionnalites": [
                    {"titre": "Frapper sur le temps", "theme": "Combat",
                     "description": "Un geste juste donne un bonus et fait éclater l'anneau.",
                     "statut": "jouable", "date": "2026-11-29"},
                    {"titre": "Musique en couches", "theme": "Musique et rythme",
                     "description": "Le combo fait monter le morceau.",
                     "statut": "jouable", "date": "2026-11-29"},
                ],
            },
            {
                "numero": 1,
                "titre": "Une salle qui se joue",
                "promesse": "Nettoyer une salle à vagues et relancer vite.",
                "duree_min_jours": 7,
                "duree_max_jours": 7,
                "statut": "a_venir",
                "debut": None,
                "jouable_le": None,
                "valide_le": None,
                "fonctionnalites": [
                    {"titre": "Trois ennemis", "theme": "Combat",
                     "description": "Contact, tireur et lourd avec chacun son rythme.",
                     "statut": "a_faire", "date": None},
                    {"titre": "Relance rapide", "theme": "Confort et lisibilité",
                     "description": "Repartir en moins de cinq secondes après une chute.",
                     "statut": "a_faire", "date": None},
                ],
            },
        ],
        "apres_tranche": ["Nouvelles armes", "Hub vivant"],
        "choix_cto": [
            {
                "id": "plafond-combo",
                "date": "2026-11-29",
                "theme": "Musique et rythme",
                "decision": "Le combo s'arrête à 24.",
                "raison": "Un coup reçu fait toujours retomber la musique.",
                "reversible": True,
                "statut": "a_valider",
            }
        ],
        "historique": [
            {
                "date": "2026-11-29",
                "etapes_jouables": 1,
                "etapes_validees": 0,
                "fonctionnalites_jouables": 2,
                "fonctionnalites_total": 4,
                "etape_active": "0. Le temps tient",
                "resume": "Premier prototype jouable.",
            }
        ],
    }
    base.update(surcharges)
    return base


def _ecrire_roadmap(tmp_path, contenu: dict):
    chemin = tmp_path / "roadmap.json"
    chemin.write_text(json.dumps(contenu, ensure_ascii=False, indent=2), encoding="utf-8")
    return chemin


# --------------------------------------------------------------- anti-jargon
def test_le_detecteur_de_jargon_attrape_les_termes_techniques_et_laisse_les_mots_de_joueur():
    sale = "La PR #24 a fusionné le lot dans coeur/ avec Unity et C#, CI verte, modèle haiku."
    trouves = suivi.jargon_detecte(sale)
    for attendu in ("PR", "#24", "lot", "coeur/", "Unity", "C#", "CI", "haiku"):
        assert attendu in trouves
    propre = ("Le CTO a réglé la tolérance à ±90 ms pour PC et Steam Deck. "
              "Le testeur a essayé le combat, le boss et son build. "
              "[voir](https://github.com/PLiagre/Larsen/pull/24) "
              "<!-- atelier {\"role\": \"lecteur\", \"lot\": 12} -->")
    assert suivi.jargon_detecte(propre) == []


def test_nettoyer_titre_et_texte_retire_les_marques_de_chaine():
    assert suivi.nettoyer_titre_livraison("Lot #12 — La pause et les réglages") == "La pause et les réglages"
    assert suivi.nettoyer_titre_livraison("Étape 1 — Trois ennemis (#29)") == "Trois ennemis"
    propre = suivi.nettoyer_texte_joueur("Le palier #24 et ses lots ferment le processus (`Application.Quit`).")
    assert suivi.jargon_detecte(propre) == []
    assert "étape" in propre and "fonctionnalités" in propre


# ------------------------------------------------------------- validation
def test_la_vraie_feuille_de_route_du_depot_est_valide_et_sans_jargon():
    roadmap = suivi.charger_roadmap(RACINE / suivi.FICHIER_ROADMAP)
    assert roadmap.projet == "Larsen"
    assert [e.numero for e in roadmap.etapes] == [0, 1, 2, 3, 4, 5, 6, 7]
    assert len(roadmap.choix_cto) >= 10
    assert roadmap.historique
    suivi_md = (RACINE / suivi.FICHIER_SUIVI).read_text(encoding="utf-8")
    assert suivi.jargon_detecte(suivi_md) == []
    for etape in roadmap.etapes:
        assert etape.titre in suivi_md
    for choix in roadmap.choix_cto:
        assert choix.decision in suivi_md


def test_une_feuille_de_route_invalide_ou_avec_jargon_est_refusee(tmp_path):
    with pytest.raises(suivi.RoadmapInvalide, match="introuvable"):
        suivi.charger_roadmap(tmp_path / "absent.json")

    avec_jargon = _mini_roadmap()
    avec_jargon["etapes"][0]["fonctionnalites"][0]["description"] = "Écrit en C# pour Unity dans le lot #1."
    with pytest.raises(suivi.RoadmapInvalide, match="jargon technique"):
        suivi.charger_roadmap(_ecrire_roadmap(tmp_path, avec_jargon))

    mauvaise_duree = _mini_roadmap()
    mauvaise_duree["etapes"][0]["duree_min_jours"] = 10
    mauvaise_duree["etapes"][0]["duree_max_jours"] = 5
    with pytest.raises(suivi.RoadmapInvalide, match="durées invalides"):
        suivi.charger_roadmap(_ecrire_roadmap(tmp_path, mauvaise_duree))

    sans_etape = _mini_roadmap(etapes=[])
    with pytest.raises(suivi.RoadmapInvalide, match="au moins une étape"):
        suivi.charger_roadmap(_ecrire_roadmap(tmp_path, sans_etape))

    mauvais_statut = _mini_roadmap()
    mauvais_statut["choix_cto"][0]["statut"] = "inconnu"
    with pytest.raises(suivi.RoadmapInvalide, match="statut inconnu"):
        suivi.charger_roadmap(_ecrire_roadmap(tmp_path, mauvais_statut))


# --------------------------------------------------------- suivi dans le temps
def test_calculer_avancement_distingue_avance_dans_les_temps_et_retard(tmp_path):
    # En avance : étape 0 (7 à 14 jours) déjà jouable au jour 2.
    roadmap = suivi.charger_roadmap(_ecrire_roadmap(tmp_path, _mini_roadmap()))
    av = suivi.calculer_avancement(roadmap, date(2026, 11, 30))
    assert av.jour_projet == 2
    assert (av.fonctionnalites_jouables, av.fonctionnalites_total, av.pourcentage_jouable) == (2, 4, 50)
    assert av.etapes_jouables == 1 and av.etapes_validees == 0 and av.etapes_a_valider == 1
    assert "En avance" in av.statut_calendrier
    assert "attend encore ton essai" in av.detail_calendrier
    assert av.etapes[0].ecart_calendrier == "En avance (6 j gagnés)"

    # Dans les temps : étape 0 en cours au jour 5 sur 14 jours max.
    en_cours = _mini_roadmap()
    en_cours["etapes"][0]["statut"] = "en_cours"
    en_cours["etapes"][0]["jouable_le"] = None
    en_cours["etapes"][0]["fonctionnalites"][1]["statut"] = "en_cours"
    av_temps = suivi.calculer_avancement(suivi.charger_roadmap(_ecrire_roadmap(tmp_path, en_cours)), date(2026, 12, 3))
    assert av_temps.jour_projet == 5
    assert av_temps.statut_calendrier == "Dans les temps"
    assert av_temps.etapes[0].ecart_calendrier == "Dans les temps (jour 4 sur 14)"

    # En retard : étape 0 toujours en cours au jour 20 (budget max 14 jours).
    av_retard = suivi.calculer_avancement(suivi.charger_roadmap(_ecrire_roadmap(tmp_path, en_cours)), date(2026, 12, 18))
    assert av_retard.jour_projet == 20
    assert av_retard.statut_calendrier == "En retard de 6 jours"
    assert av_retard.etapes[0].ecart_calendrier == "En retard de 5 j"


def _etape_jouee_puis_rien(**suivante) -> dict:
    """L'étape 0 validée en six jours sur sept à quatorze, et l'étape 1 telle que la feuille de route la note."""
    feuille = _mini_roadmap()
    feuille["etapes"][0].update(statut="valide", jouable_le="2026-12-03", valide_le="2026-12-04")
    for f in feuille["etapes"][0]["fonctionnalites"]:
        f["statut"] = "valide"
    feuille["etapes"][1].update(suivante)
    return feuille


def test_sans_etape_notee_en_cours_le_retard_ne_se_calcule_pas_il_se_declare_inconnu(tmp_path):
    """Le défaut : l'étape 0 validée, la suivante jamais notée « en cours » dans la feuille de route, et le suivi
    annonçait chaque matin un jour de retard de plus : il comptait les jours du projet contre le temps visé de la
    seule étape notée. Ces jours ne sont à aucune étape : le retard ne s'en déduit pas, et le suivi le dit."""
    feuille = suivi.charger_roadmap(_ecrire_roadmap(tmp_path, _etape_jouee_puis_rien()))
    av = suivi.calculer_avancement(feuille, date(2026, 12, 20))
    assert av.jour_projet == 22 and "retard" not in av.statut_calendrier.lower()
    assert av.statut_calendrier == "Rythme non calculé"
    assert "04/12/2026" in av.detail_calendrier and "aucune étape n'est notée en cours" in av.detail_calendrier.lower()
    assert av.etapes[0].ecart_calendrier == "En avance (2 j gagnés)", "l'étape jouée, elle, a ses vraies dates"
    tableau = suivi.rendre_tableau_de_bord(feuille, date(2026, 12, 20))
    assert "Rythme non calculé" in tableau and "En retard" not in tableau and suivi.jargon_detecte(tableau) == []

    # Une étape notée en cours sans sa date de début ne dit pas davantage à quoi les jours ont servi.
    sans_date = suivi.charger_roadmap(_ecrire_roadmap(tmp_path, _etape_jouee_puis_rien(statut="en_cours")))
    assert suivi.calculer_avancement(sans_date, date(2026, 12, 20)).statut_calendrier == "Rythme non calculé"


def test_avec_l_etape_en_cours_et_sa_date_le_retard_se_calcule(tmp_path):
    en_cours = suivi.charger_roadmap(_ecrire_roadmap(tmp_path, _etape_jouee_puis_rien(statut="en_cours", debut="2026-12-05")))
    assert suivi.calculer_avancement(en_cours, date(2026, 12, 9)).statut_calendrier == "Dans les temps"
    tard = suivi.calculer_avancement(en_cours, date(2026, 12, 22))
    assert tard.statut_calendrier == "En retard de 3 jours" and tard.etapes[1].ecart_calendrier == "En retard de 10 j"


def test_le_tableau_de_bord_est_sans_jargon_et_porte_roadmap_historique_et_choix_cto(tmp_path):
    roadmap = suivi.charger_roadmap(_ecrire_roadmap(tmp_path, _mini_roadmap()))
    texte = suivi.rendre_tableau_de_bord(roadmap, date(2026, 11, 30))
    assert suivi.jargon_detecte(texte) == []
    for attendu in (
        "## En un coup d'œil",
        "## Avancement de la feuille de route dans le temps",
        "## Détail des fonctionnalités par étape",
        "## Évolution jour par jour",
        "## Récapitulatif des choix faits par le CTO",
        "Le combo s'arrête à 24.",
        "En avance",
        "█████░░░░░ 2/4",
    ):
        assert attendu in texte


# --------------------------------------------------------- faits GitHub
def test_livraisons_recentes_inclut_la_chaine_et_les_fonctionnalites_en_direct_sans_bruit_interne(projet, gh):
    gh.ajouter_issue(10, "Le héros en main", ("lot", "livre", "combat"),
                     corps="## Ce que je joue de plus\nJe marche et je frappe.\n", etat="CLOSED")
    gh.ajouter_pr(50, "lot/10-le-heros-en-main", etat="MERGED")
    gh.ajouter_pr(51, "direct/trois-ennemis", etat="MERGED",
                  corps="## Ce que je joue de plus\nJ'affronte trois ennemis différents.\n")
    gh.ajouter_pr(52, "direct/reglage-atelier", etat="MERGED",
                  corps="Ajustement interne des scripts de la chaîne.\n")
    prs = [
        {"number": 50, "title": "Lot #10 — Le héros en main", "headRefName": "lot/10-le-heros-en-main",
         "mergedAt": "2026-11-16T08:00:00Z", "url": "https://x/pull/50"},
        {"number": 51, "title": "Étape 1 — Trois ennemis", "headRefName": "direct/trois-ennemis",
         "mergedAt": "2026-11-16T08:30:00Z", "url": "https://x/pull/51"},
        {"number": 52, "title": "Réglage interne", "headRefName": "direct/reglage-atelier",
         "mergedAt": "2026-11-16T09:00:00Z", "url": "https://x/pull/52"},
    ]
    livraisons, comptes, _ = suivi.livraisons_recentes(gh, projet, MAINTENANT, prs)
    assert [l["titre"] for l in livraisons] == ["Le héros en main", "Trois ennemis"]
    assert livraisons[1]["joueur"] == "J'affronte trois ennemis différents."
    assert comptes == [10]


def test_choix_cto_depuis_github_extrait_decisions_et_propositions_et_deduplique(gh):
    gh.ajouter_issue(5, PALIER, ("palier",))
    note_prop = (
        "Résumé.\n\n**Choisi seul, réversible, à revoir à la démo**\n"
        "- Quitter demande une seconde validation.\n"
        "- Le combo s'arrête à 24.\n\n**Reporté**\n- Écran titre.\n"
    )
    gh.commenter_issue(5, lots.marque(role="cto", etat="proposition", sortie={"note": note_prop, "fiches": []}))
    gh.ajouter_issue(10, "La pause", ("lot", "en-cours", "interface"))
    gh.commenter_issue(10, lots.marque(role="cto", etat="decision", decision="trancher",
                                       a_revoir="La musique continue pendant la pause",
                                       pourquoi="Pour calibrer à l'oreille"))
    extraits = suivi.choix_cto_depuis_github(gh, gh.issues("open"), gh.issues("closed"))
    decisions = [c.decision for c in extraits]
    assert "Quitter demande une seconde validation." in decisions
    assert "La musique continue pendant la pause" in decisions

    base = [suivi.ChoixCTO(id="c1", date=date(2026, 11, 29), theme="Musique et rythme",
                           decision="Le combo s'arrête à 24.", raison="Pour faire retomber le morceau.",
                           reversible=True, statut="a_valider")]
    fusionnes = suivi.fusionner_choix_cto(base, extraits)
    assert sum(1 for c in fusionnes if "24" in c.decision) == 1, "pas de doublon avec la feuille de route"
    assert any("seconde validation" in c.decision for c in fusionnes)

    # Avec `depuis`, les anciens commentaires déjà repris dans la feuille de route sont ignorés.
    apres = suivi.choix_cto_depuis_github(gh, gh.issues("open"), gh.issues("closed"),
                                          depuis=MAINTENANT)
    assert apres == []
    gh.issues_[10]["comments"].append({
        "body": lots.marque(role="cto", etat="decision", decision="trancher",
                            a_revoir="Le tireur attend deux temps avant son tir"),
        "createdAt": "2026-11-20T09:00:00Z",
    })
    nouveaux = suivi.choix_cto_depuis_github(gh, gh.issues("open"), gh.issues("closed"),
                                             depuis=MAINTENANT)
    assert [c.decision for c in nouveaux] == ["Le tireur attend deux temps avant son tir"]


def test_historique_se_reconstruit_depuis_les_anciens_suivis_github(gh):
    marque_hier = lots.marque(role="lecteur", etat="journal", suivi={
        "date": "2026-11-30", "etapes_jouables": 2, "etapes_validees": 0,
        "fonctionnalites_jouables": 12, "fonctionnalites_total": 22,
        "etape_active": "1. Une salle qui se joue", "resume": "Relance rapide ajoutée.",
    })
    gh.ajouter_issue(40, "Suivi du 30/11/2026", ("journal",), jalon=None,
                     corps="Contenu.\n\n" + marque_hier, etat="CLOSED")
    lus = suivi.historique_depuis_github(gh)
    assert len(lus) == 1 and lus[0].date == date(2026, 11, 30) and lus[0].fonctionnalites_jouables == 12
    base = [suivi.Instantane(date=date(2026, 11, 29), etapes_jouables=1, etapes_validees=0,
                             fonctionnalites_jouables=8, fonctionnalites_total=22,
                             etape_active="0. Le temps tient", resume="Début.")]
    complet = suivi.fusionner_historique(base, lus)
    assert [h.date for h in complet] == [date(2026, 11, 29), date(2026, 11, 30)]


def test_publier_feuille_de_route_cree_puis_met_a_jour_sur_place(gh):
    n1 = suivi.publier_feuille_de_route(gh, "Version 1")
    assert gh.issues_[n1]["title"] == suivi.TITRE_FEUILLE_DE_ROUTE
    assert gh.etiquettes(n1) == [suivi.ETIQUETTE_SUIVI]
    assert ("epingler", n1) in gh.gestes
    n2 = suivi.publier_feuille_de_route(gh, "Version 2")
    assert n2 == n1 and gh.issues_[n1]["body"] == "Version 2"
    assert len([i for i in gh.issues_.values() if i["title"] == suivi.TITRE_FEUILLE_DE_ROUTE]) == 1


def test_statut_en_cours_joueur_ne_laisse_passer_aucun_jargon():
    plan = {"role": "chef", "etat": "plan", "etapes": 3}
    faites = [plan, {"role": "chef", "etat": "etape", "etape": 1, "fini": True},
              {"role": "chef", "etat": "etape", "etape": 2, "fini": True},
              {"role": "chef", "etat": "etape", "etape": 3, "fini": True}]
    etats = [
        suivi.statut_en_cours_joueur([]),
        suivi.statut_en_cours_joueur([plan]),
        suivi.statut_en_cours_joueur(faites, "attente"),
        suivi.statut_en_cours_joueur(faites, "rouge"),
        suivi.statut_en_cours_joueur(faites, "vert"),
        suivi.statut_en_cours_joueur(faites + [{"role": "relecteur", "verdict": "CORRIGER"}], "vert"),
        suivi.statut_en_cours_joueur(faites + [{"role": "relecteur", "verdict": "ACCEPTE", "coeur": True}], "vert"),
        suivi.statut_en_cours_joueur(faites + [{"role": "relecteur", "verdict": "ACCEPTE"}], "vert"),
    ]
    assert etats[0] == "en préparation"
    assert etats[1] == "en construction (partie 1 sur 3)"
    assert etats[-2] == "en vérification finale"
    assert etats[-1] == "prête, arrivée imminente"
    for e in etats:
        assert suivi.jargon_detecte(e) == [], e
