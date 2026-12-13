"""Le suivi quotidien du matin, et ce que la chaîne coûte.

Chaque matin, les faits se relèvent en Python depuis la feuille de route
(`docs/suivi/roadmap.json`) et GitHub : nouvelles fonctionnalités jouables
depuis hier (chaîne et ajouts directs), fonctionnalités en préparation,
blocages éventuels, retours du testeur, choix pris par le CTO depuis hier, et
avancement de la feuille de route dans le temps. Rien n'y attend une décision
du propriétaire : le journal informe, et l'invite à jouer.

Le texte visible du récapitulatif ne contient aucun terme technique : uniquement
des fonctionnalités et l'avancement du jeu. Si le lecteur se tait, sort du
gabarit ou laisse passer du jargon technique, la rédaction de secours prend le
relais à partir des mêmes faits : le suivi quotidien ne se tait jamais.

Chaque suivi quotidien est sa propre issue, épinglée ; celle de la veille se
ferme, et l'issue permanente « Suivi de la feuille de route » est mise à jour
sur place. Les coûts restent relevés séparément (`atelier couts`) dans les
marques invisibles des commentaires.
"""

from __future__ import annotations

from dataclasses import dataclass, field
from datetime import datetime, timedelta, timezone
from pathlib import Path
import re

from . import agents as agents_mod
from . import consignes, lots, studio, suivi
from .github import GitHub
from .lots import Lot
from .projet import CTO, LECTEUR, ROLES, TESTEUR, Projet

ETIQUETTE_JOURNAL = "journal"
_ENTETES = (
    "> **Avancé** :",
    "> **En attente** :",
    "> **Pour toi** :",
    "### Nouvelles fonctionnalités depuis hier",
)
_SECTION = re.compile(r"^##+ (.+?)\n(.*?)(?=^##+ |\Z)", re.S | re.M)
_PREFIXE_PALIER = re.compile(r"^Palier\s+\d+\s*[—:\-–]\s*", re.I)
# Ce qu'un journal ne dit pas : qu'une chose attend la décision, l'accord ou la réponse du propriétaire. La
# chaîne ne l'attend pas. Son essai, lui, peut s'attendre : c'est une invitation à jouer.
_ATTEND_LE_PROPRIETAIRE = re.compile(
    r"\b(?:attend(?:ent)?(?:\s+(?:encore|toujours))?|en attente de)\s+(?:ton|ta|tes)\s+"
    r"(?:décisions?|validations?|accords?|avis|réponses?|retours?|feu vert|choix|arbitrages?|confirmations?|aval)\b",
    re.I)


def _date(texte: str | None) -> datetime | None:
    try:
        return datetime.fromisoformat((texte or "").replace("Z", "+00:00"))
    except ValueError:
        return None


def _nom_etape_joueur(titre: str) -> str:
    return suivi.nettoyer_texte_joueur(_PREFIXE_PALIER.sub("", (titre or "").strip())) or "cette étape"


def section(corps: str, titre: str) -> str:
    """Une section de la fiche d'un lot (« Ce que je joue de plus »…)."""
    return next((texte.strip() for nom, texte in _SECTION.findall(corps or "") if nom.strip() == titre), "")


# ------------------------------------------------------------------ coûts
@dataclass(frozen=True)
class Mesure:
    """Ce qu'un appel a coûté, tel que sa marque le dit."""

    lot: int
    role: str
    quand: datetime | None
    mesure: dict
    session: str | None = None

    @property
    def cout(self) -> float:
        valeur = self.mesure.get("cout")
        return float(valeur) if isinstance(valeur, (int, float)) else 0.0

    @property
    def duree(self) -> int:
        return int(self.mesure.get("duree") or 0)


def mesures_des_commentaires(numero: int, commentaires: list[dict]) -> list[Mesure]:
    """Les mesures que portent les marques de ces commentaires."""
    lues = []
    for c in commentaires or []:
        quand = _date(c.get("createdAt"))
        for m in lots.marques([c]):
            if isinstance(m.get("mesure"), dict) and m.get("role") in ROLES:
                lues.append(Mesure(lot=numero, role=m["role"], quand=quand, mesure=m["mesure"],
                                   session=m.get("session")))
    return lues


def couts_par_appel(mesures: list[Mesure]) -> list[Mesure]:
    """Claude rend le coût d'une session depuis son premier appel, pas celui de
    l'appel : pour une session reprise, le coût d'un appel est ce cumul moins
    celui de l'appel d'avant. Une session rouverte à neuf repart de zéro : son
    cumul, plus petit que le précédent, est son coût. Un appel coupé n'a rien
    dit ; ce qu'il a coûté entre dans l'appel suivant de sa session."""
    cumuls: dict[str, float] = {}
    rendues = list(mesures)
    for rang in sorted(range(len(mesures)), key=lambda i: (mesures[i].quand is not None, mesures[i].quand, i)):
        m = mesures[rang]
        cumul = m.mesure.get("cout")
        if not m.session or not isinstance(cumul, (int, float)):
            continue
        avant = cumuls.get(m.session)
        cumuls[m.session] = float(cumul)
        if avant is not None and cumul >= avant:
            rendues[rang] = Mesure(lot=m.lot, role=m.role, quand=m.quand, session=m.session,
                                   mesure={**m.mesure, "cout": round(cumul - avant, 6)})
    return rendues


def mesures_des_lots(gh: GitHub, projet: Projet, numeros: list[int]) -> list[Mesure]:
    """Toutes les mesures de ces issues : celles de leur texte (la fiche
    d'une réparation, un journal du matin), de leurs commentaires et de leur PR."""
    lues: list[Mesure] = []
    for numero in numeros:
        issue = gh.issue(numero)
        lues += mesures_des_commentaires(numero, [{"body": issue.get("body"), "createdAt": issue.get("createdAt")}])
        lues += mesures_des_commentaires(numero, issue.get("comments") or [])
        resume = gh.pr_de_branche(Lot.de(issue).branche(projet.prefixe_branche))
        if resume is not None:
            lues += mesures_des_commentaires(numero, gh.pr(resume["number"]).get("comments") or [])
    return couts_par_appel(lues)


def issues_hors_lot(gh: GitHub) -> dict[int, str]:
    """Les issues où la chaîne laisse un coût sans que ce soit un lot :
    celle du palier en cours (les propositions et la note de démo du CTO, les
    passages du testeur), et les suivis quotidiens parus depuis qu'elle est
    ouverte (le lecteur)."""
    ouvertes = gh.issues("open")
    du_palier = [i for i in ouvertes if lots.ETIQUETTE_PALIER in {e["name"] for e in i.get("labels") or []}]
    trouvees = {i["number"]: "le palier (CTO, testeur)" for i in du_palier}
    debuts = [d for d in (_date(i.get("createdAt")) for i in du_palier) if d is not None]
    if not du_palier:
        return trouvees
    for issue in [*ouvertes, *gh.issues("closed")]:
        if ETIQUETTE_JOURNAL not in {e["name"] for e in issue.get("labels") or []}:
            continue
        paru = _date(issue.get("createdAt"))
        if not debuts or paru is None or paru >= min(debuts):
            trouvees[issue["number"]] = "le journal du matin"
    return trouvees


def _minutes(secondes: int) -> str:
    return f"{secondes // 60} min" if secondes >= 60 else f"{secondes} s"


def table_des_couts(mesures: list[Mesure], titres: dict[int, str] | None = None) -> str:
    """Ce que la chaîne a coûté, par rôle puis par lot. Le coût est celui du
    prix de l'API, notionnel sous un abonnement ; un appel coupé n'a pas dit
    le sien, il est compté à part. La dernière ligne dit où en sont les
    limites de l'abonnement d'après le dernier appel."""
    if not mesures:
        return "Aucun appel mesuré."
    titres = titres or {}

    def ligne(nom: str, siennes: list[Mesure]) -> str:
        coupes = sum(1 for m in siennes if m.mesure.get("coupe"))
        return (f"| {nom} | {len(siennes)} | {_minutes(sum(m.duree for m in siennes))} | "
                f"{sum(m.cout for m in siennes):.2f} $ | {coupes or '—'} |")

    lignes = ["| rôle | appels | durée | coût (prix de l'API) | coupés |", "|---|---|---|---|---|"]
    lignes += [ligne(role, [m for m in mesures if m.role == role]) for role in ROLES
               if any(m.role == role for m in mesures)]
    lignes.append(ligne("**tous**", mesures))
    lignes += ["", "| lot | appels | durée | coût (prix de l'API) | coupés |", "|---|---|---|---|---|"]
    for numero in sorted({m.lot for m in mesures}):
        nom = f"#{numero}" + (f" {titres[numero]}" if titres.get(numero) else "")
        lignes.append(ligne(nom, [m for m in mesures if m.lot == numero]))
    datees = sorted((m for m in mesures if m.quand and isinstance(m.mesure.get("limites"), dict)),
                    key=lambda m: m.quand)
    if datees:
        semaines = [m.mesure["limites"].get("semaine") for m in datees
                    if isinstance(m.mesure["limites"].get("semaine"), (int, float))]
        derniere = datees[-1].mesure["limites"]

        def part(valeur) -> str:
            return f"{valeur:.0%}" if isinstance(valeur, (int, float)) else "non dite"

        lignes += ["", f"Abonnement, au dernier appel : limite de cinq heures à {part(derniere.get('cinq_heures'))}, "
                       f"limite hebdomadaire à {part(derniere.get('semaine'))}"
                       + (f" (elle était à {part(semaines[0])} au premier appel compté)" if semaines else "") + "."]
    return "\n".join(lignes)


# ------------------------------------------------------------------ faits
@dataclass
class Releve:
    """Les faits fonctionnels du matin, et les vues calculées sur la feuille de route."""

    texte: str = ""
    livres: list[dict] = field(default_factory=list)
    en_cours: list[str] = field(default_factory=list)
    arretes: list[str] = field(default_factory=list)
    a_revoir: list[str] = field(default_factory=list)
    testeur: list[str] = field(default_factory=list)
    pour_toi: list[str] = field(default_factory=list)
    couts: str = ""
    roadmap_tableau: str = ""
    historique_tableau: str = ""
    tableau_de_bord: str = ""
    instantane: dict | None = None


def a_revoir_samedi(numero: int, titre: str, commentaires: list[dict]) -> list[str]:
    """Les choix que le CTO a pris seul sur ce lot, à revoir à la démo."""
    return [f"#{numero} {titre} : {m['a_revoir']}" for m in lots.marques(commentaires)
            if m.get("role") == CTO and m.get("etat") == lots.DECISION and (m.get("a_revoir") or "").strip()]


def ou_en_est(liste: list[dict], etat_ci: str = "") -> str:
    """Où en est un lot en cours, en une ligne, d'après les marques de sa PR."""
    plan = lots.plan_du_lot(liste)
    if plan is None:
        return "son plan s'écrit"
    total, faites = int(plan.get("etapes") or 0), len(lots.etapes_faites(liste))
    if faites < total:
        return f"étape {faites + 1} sur {total}"
    rendus = [m for m in liste if m.get("verdict")]
    verdicts = [m["verdict"] for m in rendus]
    if verdicts and verdicts[-1] == "ACCEPTE":
        # La marque `coeur` : le relecteur a accepté, et le CTO relit à son tour.
        return ("accepté par le relecteur, le CTO relit le cœur du moteur" if rendus[-1].get("coeur")
                else "accepté, il attend sa fusion")
    if verdicts and verdicts[-1] == "CORRIGER":
        return "en correction après la relecture"
    return {"rouge": "en correction, la CI est rouge", "attente": "ses tests tournent"}.get(etat_ci, "en relecture")


# Ce que le testeur a rendu, en mots de joueur (`testeur.EN_CLAIR`, que ce module ne peut pas importer).
_VERDICTS = {"TENUE": "promesse tenue", "TENUE_AVEC_PEINE": "tenue avec peine", "NON_TENUE": "non tenue"}


def du_testeur(gh: GitHub, depuis: datetime) -> tuple[list[str], list[str]]:
    """Ce que le testeur a constaté en essayant une étape, en mots de joueur
    sans aucun terme technique."""
    faits, pour_toi = [], []
    etapes = [(i, etat == "open") for etat in ("open", "closed") for i in gh.issues(etat)
              if lots.ETIQUETTE_PALIER in {e["name"] for e in i.get("labels") or []}]
    for issue, ouverte in sorted(etapes, key=lambda x: x[0]["number"]):
        if not ouverte and (_date(issue.get("closedAt")) or depuis) <= depuis:
            continue
        commentaires = gh.issue(issue["number"]).get("comments") or []
        siennes = [m for m in lots.marques(commentaires) if m.get("role") == TESTEUR]
        if not siennes:
            continue
        nom = _nom_etape_joueur(issue["title"])
        verdicts = [m for m in siennes if m.get("verdict") in _VERDICTS]
        if verdicts:
            d_abord = " ; ".join(suivi.nettoyer_texte_joueur(str(x)).rstrip(".")
                                 for x in verdicts[-1].get("a_corriger") or [] if str(x).strip())
            faits.append(f"Il a essayé « {nom} » : {_VERDICTS[verdicts[-1]['verdict']]}"
                         + (f". À corriger en priorité : {d_abord}" if d_abord else ""))
        elif ouverte and siennes[-1].get("etat") == lots.ATTENTE:
            raison = suivi.nettoyer_texte_joueur(str(siennes[-1].get("raison") or ""))
            faits.append(f"Il attend pour essayer « {nom} »" + (f" : {raison}" if raison else ""))
            pour_toi.append(f"Le testeur attend que ton écran soit libre pour essayer « {nom} » "
                            "(il se lance après dix minutes sans clavier ni souris)")
        elif ouverte:
            faits.append(f"Il est en train d'essayer « {nom} »")
    return faits, pour_toi


def palier_vide(palier, ouverts: list[Lot], fermees: list[dict], ouvre: bool = False) -> str:
    """Ce que le suivi dit au propriétaire quand l'étape en cours n'a plus
    aucune fonctionnalité ouverte : une invitation à l'essayer manette en
    main, et ce qui lance la suite."""
    if palier is None or any(l.palier == palier.numero for l in ouverts):
        return ""
    siens = [i for i in fermees if Lot.de(i).est_un_lot and Lot.de(i).palier == palier.numero]
    if not siens:
        return ""
    dernier = max((d for d in (_date(i.get("closedAt")) for i in siens) if d is not None), default=None)
    depuis = f" depuis le {dernier:%d/%m}" if dernier else ""
    nom = _nom_etape_joueur(palier.titre)
    if ouvre:
        return (f"L'étape « {nom} » est prête à être jouée{depuis} : le testeur l'essaie et la suite peut démarrer "
                "d'après son retour. Joue-la quand tu veux : ton avis passe toujours devant")
    return (f"L'étape « {nom} » est prête à être jouée{depuis} : essaie-la manette en main. Ton « oui » lance la "
            "suite, et ce que tu écris la fait ajuster")


def fusionnees_depuis(gh: GitHub, depuis: datetime) -> list[dict]:
    """Les PR fusionnées depuis `depuis`, de la plus ancienne à la plus récente."""
    prs = gh.json("pr", "list", "-R", gh.depot, "--state", "merged", "--limit", "60", "--json",
                  "number,title,headRefName,mergedAt,url") or []
    return sorted((p for p in prs if (_date(p.get("mergedAt")) or depuis) > depuis), key=lambda p: p["mergedAt"])


def releve(gh: GitHub, projet: Projet, maintenant: datetime, *, heures: int = 24) -> Releve:
    """Ce qui a avancé depuis `heures` heures, formulé uniquement en
    fonctionnalités de jeu, avec le suivi de la feuille de route dans le temps."""
    from .github import etat_des_controles
    r = Releve()
    depuis = maintenant - timedelta(hours=heures)
    brut_ouvertes = gh.issues("open")
    brut_fermees = gh.issues("closed")
    ouvertes = [Lot.de(i) for i in brut_ouvertes]
    des_lots = [l for l in ouvertes if l.est_un_lot]
    palier = lots.palier_courant(lots.paliers(gh.jalons()))
    etape_nom = _nom_etape_joueur(palier.titre) if palier else "en cours de définition"

    prs_recentes = fusionnees_depuis(gh, depuis)
    livraisons, comptes, titres = suivi.livraisons_recentes(gh, projet, depuis, prs_recentes)

    lignes = [f"ÉTAPE ACTIVE : {etape_nom}", ""]
    lignes.append(f"NOUVELLES FONCTIONNALITÉS DEPUIS HIER ({len(livraisons)}) :")
    for liv in livraisons:
        r.livres.append({
            "titre": liv["titre"],
            "joueur": liv["joueur"],
            "demo": liv["demo"],
        })
        lignes += [
            f"- {liv['titre']}",
            f"  Ce que le joueur peut faire de plus : {liv['joueur'] or '(non précisé)'}",
            f"  Ce qu'on voit en jeu : {liv['demo'] or '(non précisé)'}",
        ]
    if not livraisons:
        lignes.append("- (aucune nouvelle fonctionnalité depuis hier)")

    lignes += ["", "FONCTIONNALITÉS EN COURS DE PRÉPARATION :"]
    for lot in des_lots:
        if lot.etat != "en-cours":
            continue
        comptes.append(lot.numero)
        titres[lot.numero] = lot.titre
        resume = gh.pr_de_branche(lot.branche(projet.prefixe_branche))
        pr = gh.pr(resume["number"]) if resume else None
        etat = (suivi.statut_en_cours_joueur(lots.marques(pr.get("comments") or []), etat_des_controles(pr)[0])
                if pr else "en préparation")
        r.en_cours.append(f"{suivi.nettoyer_titre_livraison(lot.titre)} : {etat}")
    lignes += [f"- {l}" for l in r.en_cours] or ["- (aucune)"]

    lignes += ["", "FONCTIONNALITÉS EN ATTENTE :"]
    for lot in des_lots:
        if lot.etat != "bloque":
            continue
        comptes.append(lot.numero)
        titres[lot.numero] = lot.titre
        commentaires = gh.issue(lot.numero).get("comments") or []
        trouve = lots.dernier_blocage(commentaires)
        raison = suivi.nettoyer_texte_joueur((trouve[1].get("raison") if trouve else "") or "arrêt sans raison écrite")
        decisions = [m for m in lots.marques(commentaires) if m.get("role") == CTO and m.get("etat") == lots.DECISION]
        # Ce que le CTO laisse au propriétaire sort de l'étape : elle avance sans, et rien ne l'attend.
        suite = {"reporter": "reporté à la prochaine démo par le CTO",
                 "proprietaire": "mis de côté par le CTO : l'étape n'en dépend plus"}.get(
            decisions[-1].get("decision") if decisions else "",
            "reporté à la prochaine démo : le CTO n'a pas pu décider" if lots.attend_la_demo(commentaires)
            else "examiné par le CTO")
        titre_propre = suivi.nettoyer_titre_livraison(lot.titre)
        r.arretes.append(f"{titre_propre} : {raison} ({suite})")
        if decisions and decisions[-1].get("decision") == "proprietaire":
            pourquoi = suivi.nettoyer_texte_joueur(str(decisions[-1].get("pourquoi") or raison))
            r.pour_toi.append(f"{titre_propre} : mis de côté par le CTO ({pourquoi}). L'étape n'en dépend plus ; "
                              "un mot de toi le relance quand tu veux")
    lignes += [f"- {l}" for l in r.arretes] or ["- (aucune)"]

    vide = palier_vide(palier, des_lots, brut_fermees, projet.testeur_ouvre)
    if vide:
        r.pour_toi.append(vide)
    r.testeur, du_proprietaire = du_testeur(gh, depuis)
    r.pour_toi += du_proprietaire
    # Un asset que le PC ne produit plus depuis des heures : seule une main sur le PC lève souvent la cause.
    r.pour_toi += studio.attentes_longues(gh, projet, maintenant, studio.PiloteStudio.ATTENTE_LONGUE,
                                          issues=brut_ouvertes)
    if not gh.chaine_active():
        r.pour_toi.append("La chaîne est en pause : le travail sur le jeu attend sa reprise")
    if not gh.pc_actif():
        r.pour_toi.append("L'ordinateur dédié au jeu est en pause : les nouveautés visuelles et de combat attendent sa reprise")

    # Tous les choix faits par le CTO : feuille de route + nouveaux choix sur GitHub. Le journal ne redit que
    # ceux datés depuis le journal précédent, au jour près ; un choix sans date n'y entre pas. Le suivi de la
    # feuille de route les garde tous.
    roadmap = suivi.charger_du_projet(projet.racine)
    choix_gh = suivi.choix_cto_depuis_github(gh, brut_ouvertes, brut_fermees,
                                             depuis=roadmap.choix_cto_depuis if roadmap else None)
    tous_choix = suivi.fusionner_choix_cto(roadmap.choix_cto if roadmap else (), choix_gh)
    hier = depuis.date()
    r.a_revoir = [
        f"{c.theme} — {c.decision}"
        for c in tous_choix
        if c.statut in ("a_valider", "reporte") and c.date is not None and c.date >= hier
    ]

    lignes += ["", "RETOURS DU TESTEUR :"]
    lignes += [f"- {l}" for l in r.testeur] or ["- (aucun essai depuis hier)"]
    lignes += ["", "CHOIX PRIS PAR LE CTO DEPUIS HIER, POUR INFORMATION :"]
    lignes += [f"- {l}" for l in r.a_revoir] or ["- (aucun)"]
    lignes += ["", "POUR TOI :"]
    lignes += [f"- {l}" for l in r.pour_toi] or ["- (rien)"]

    if roadmap is not None:
        jour = maintenant.date()
        avancement = suivi.calculer_avancement(roadmap, jour)
        if r.livres:
            titres_liv = " ; ".join(l["titre"] for l in r.livres[:3])
            suite_liv = f" et {len(r.livres) - 3} autres" if len(r.livres) > 3 else ""
            resume_jour = titres_liv + suite_liv
        elif r.en_cours:
            resume_jour = f"{len(r.en_cours)} fonctionnalité(s) en préparation"
        else:
            resume_jour = "En attente d'essai manette en main"
        inst = suivi.instantane_du_jour(avancement, resume_jour)
        r.instantane = suivi.marque_instantanee(inst)
        hist_gh = suivi.historique_depuis_github(gh, ETIQUETTE_JOURNAL)
        hist_complet = suivi.fusionner_historique(roadmap.historique, hist_gh, inst)
        r.roadmap_tableau = suivi.rendre_tableau_roadmap(avancement)
        r.historique_tableau = suivi.rendre_historique(hist_complet, roadmap.debut_projet, max_lignes=7)
        r.tableau_de_bord = suivi.rendre_tableau_de_bord(
            roadmap, jour,
            choix_supplementaires=choix_gh,
            historique_supplementaire=[*hist_gh, inst],
            en_cours=r.en_cours,
            pour_toi=r.pour_toi,
        )
        lignes += ["", "AVANCEMENT FEUILLE DE ROUTE :",
                   f"- Jour {avancement.jour_projet} · {avancement.fonctionnalites_jouables}/{avancement.fonctionnalites_total} "
                   f"fonctionnalités jouables ({avancement.pourcentage_jouable} %) · {avancement.statut_calendrier}"]

    hors_lot = issues_hors_lot(gh)
    mesures = [m for m in mesures_des_lots(gh, projet, sorted({*comptes, *hors_lot}))
               if m.quand is None or m.quand > depuis]
    r.couts = table_des_couts(mesures, titres | hors_lot)
    r.texte = "\n".join(lignes)
    return r


# ---------------------------------------------------------------- écrire
def publier(gh: GitHub, titre: str, corps: str) -> int:
    """Une issue par suivi quotidien, épinglée ; celles d'avant se désépinglent
    et se ferment : l'issue ouverte est toujours celle du jour."""
    anciennes = [i["number"] for i in gh.issues("open")
                 if ETIQUETTE_JOURNAL in {e["name"] for e in i.get("labels") or []}]
    numero = gh.creer_issue(titre, corps, [ETIQUETTE_JOURNAL])
    for n in anciennes:
        try:
            gh.desepingler(n)
        except Exception:  # noqa: BLE001 — une issue jamais épinglée ne retient pas le suivi
            pass
        gh.fermer_issue(n, f"Remplacé par {titre}.")
    try:
        gh.epingler(numero)
    except Exception:  # noqa: BLE001 — trois issues déjà épinglées ne retiennent pas le suivi
        pass
    return numero


def infidele(texte: str, faits_du_matin: str) -> str | None:
    """Pourquoi le texte du lecteur est écarté : il sort du gabarit, laisse
    passer un terme technique, fait attendre au propriétaire autre chose que
    son essai, ou cite un numéro hors des faits. None s'il est fidèle."""
    manquantes = [e for e in _ENTETES if e not in texte]
    if manquantes:
        return f"il sort du gabarit ({', '.join(manquantes)} absent)"
    jargon = suivi.jargon_detecte(texte)
    if jargon:
        return "il contient du jargon technique (" + ", ".join(jargon) + ")"
    attente = _ATTEND_LE_PROPRIETAIRE.search(texte)
    if attente:
        return f"il dit qu'une chose attend le propriétaire (« {attente.group(0)} »)"
    inconnus = sorted({n for n in re.findall(r"#(\d+)", texte)} - set(re.findall(r"#(\d+)", faits_du_matin))
                      - set(re.findall(r"/pull/(\d+)", faits_du_matin)))
    if inconnus:
        return "il cite " + ", ".join(f"#{n}" for n in inconnus) + ", que les faits ne donnent pas"
    return None


def redaction_du_pilote(r: Releve) -> str:
    """Le récapitulatif quotidien, rédigé directement à partir des faits,
    uniquement en fonctionnalités et sans terme technique."""
    avance = " ; ".join(l["titre"] for l in r.livres[:3]) or "aucune nouvelle fonctionnalité depuis hier"
    lignes = [
        f"> **Avancé** : {avance}.",
        f"> **En attente** : {'; '.join(r.arretes) or 'rien'}.",
        f"> **Pour toi** : {'; '.join(r.pour_toi) or 'rien'}.",
        "",
        "### Nouvelles fonctionnalités depuis hier",
    ]
    for l in r.livres:
        detail = " ".join(x for x in (l.get("joueur"), l.get("demo")) if x).strip()
        lignes += ["", f"**{l['titre']}**", detail] if detail else ["", f"**{l['titre']}**"]
    if not r.livres:
        lignes.append("Aucune nouvelle fonctionnalité depuis hier.")
    lignes += ["", "### En cours de préparation"] + ([f"- {l}" for l in r.en_cours] or ["- Rien en cours pour le moment."])
    lignes += ["", "### Retours du testeur"] + ([f"- {l}" for l in r.testeur] or ["- Aucun essai depuis hier."])
    lignes += ["", "### Choix pris par le CTO depuis hier, pour information"] + (
        [f"- {l}" for l in r.a_revoir] or ["- Aucun nouveau choix depuis hier."])
    return "\n".join(lignes)


def _assembler_corps(redaction: str, r: Releve) -> str:
    """Ajoute les blocs chiffrés et chronologiques de la feuille de route,
    calculés de façon exacte sans passer par un modèle."""
    morceaux = [redaction.strip()]
    if r.roadmap_tableau:
        morceaux += ["", "### Où en est la feuille de route", "", r.roadmap_tableau]
    if r.historique_tableau:
        morceaux += ["", "### Évolution dans le temps", "", r.historique_tableau]
    return "\n".join(morceaux)


def ecrire(gh: GitHub, projet: Projet, *, maintenant: datetime | None = None, publication: bool = True,
           executeur=agents_mod.executer, dossier: Path | None = None) -> str:
    """Le suivi quotidien du matin : uniquement des fonctionnalités, l'avancement
    de la feuille de route dans le temps et les choix que le CTO a pris depuis hier."""
    maintenant = maintenant or datetime.now(timezone.utc)
    r = releve(gh, projet, maintenant)
    appel = agents_mod.Appel(role=LECTEUR, lecture_seule=True, sans_outil=True, consigne=consignes.journal(faits=r.texte))
    res = agents_mod.invoquer(projet.agent(LECTEUR), appel, dossier or projet.racine, projet.delai(LECTEUR),
                              executeur=executeur, trace=agents_mod.nom_de_trace("journal", LECTEUR, maintenant))
    if not (res.reussi and res.texte.strip()):
        pourquoi = f"Le lecteur n'a pas répondu ({res.raison or f'code {res.code}'})"
    else:
        pourquoi = infidele(res.texte, r.texte)
    redaction = redaction_du_pilote(r) if pourquoi else res.texte.strip()
    corps = _assembler_corps(redaction, r)
    champs_marque: dict = {"role": LECTEUR, "etat": "journal", "agent": str(projet.agent(LECTEUR))}
    if res.mesure:
        champs_marque["mesure"] = res.mesure
    if r.instantane is not None:
        champs_marque["suivi"] = r.instantane
    if res.mesure or r.instantane is not None:
        # La mesure et l'instantané du jour vivent dans la marque invisible :
        # rien de technique n'apparaît au lecteur, et l'historique s'accumule seul.
        corps += "\n\n" + lots.marque(**champs_marque)
    if publication:
        publier(gh, f"Suivi du {maintenant:%d/%m/%Y}", corps)
        if r.tableau_de_bord:
            suivi.publier_feuille_de_route(gh, r.tableau_de_bord)
    return corps


def couts_du_palier(gh: GitHub, projet: Projet) -> str:
    """Ce que le palier en cours a coûté depuis son premier appel, par rôle et par lot."""
    palier = lots.palier_courant(lots.paliers(gh.jalons()))
    siens = [Lot.de(i) for etat in ("open", "closed") for i in gh.issues(etat)]
    siens = [l for l in siens if l.est_un_lot and palier is not None and l.palier == palier.numero]
    hors_lot = issues_hors_lot(gh)
    mesures = mesures_des_lots(gh, projet, sorted({*(l.numero for l in siens), *hors_lot}))
    return table_des_couts(mesures, {l.numero: l.titre for l in siens} | hors_lot)
