"""Le suivi d'avancement du projet : uniquement des fonctionnalités, zéro jargon technique.

La feuille de route fonctionnelle vit dans `docs/suivi/roadmap.json` : les
étapes de la démo jouable, leurs fonctionnalités, leurs durées visées, les
choix pris par le CTO et l'historique jour par jour. Ce module en calcule
l'avancement dans le temps (avance ou retard sur le calendrier visé), collecte
les nouveautés et nouveaux choix du CTO sur GitHub (chaîne et ajouts directs),
vérifie qu'aucun terme technique ne passe dans les textes destinés au
propriétaire, et rend :

- le tableau de bord complet (`SUIVI.md` et l'issue permanente « Suivi de la
  feuille de route ») ;
- le bloc d'avancement et la liste des choix du CTO pour le récapitulatif
  quotidien du matin.
"""

from __future__ import annotations

from dataclasses import dataclass, field
from datetime import date, datetime
import json
from pathlib import Path
import re
import unicodedata

from . import lots
from .github import GitHub
from .lots import Lot
from .projet import CTO, Projet

FICHIER_ROADMAP = Path("docs") / "suivi" / "roadmap.json"
FICHIER_SUIVI = Path("SUIVI.md")
ETIQUETTE_SUIVI = "suivi"
TITRE_FEUILLE_DE_ROUTE = "Suivi de la feuille de route"

STATUTS_ETAPE = ("a_venir", "en_cours", "a_valider", "valide")
STATUTS_FONCTIONNALITE = ("a_faire", "en_cours", "jouable", "valide")
STATUTS_CHOIX = ("a_valider", "valide", "modifie", "reporte")

ETIQUETTES_ETAPE = {
    "valide": "Validée",
    "a_valider": "Jouable — attend ton essai",
    "en_cours": "En cours",
    "a_venir": "À venir",
}
ETIQUETTES_FONCTIONNALITE = {
    "valide": "Validée",
    "jouable": "Jouable (à valider)",
    "en_cours": "En cours",
    "a_faire": "À venir",
}
ICONES_FONCTIONNALITE = {
    "valide": "✅",
    "jouable": "🎮",
    "en_cours": "🔨",
    "a_faire": "⏳",
}
ETIQUETTES_CHOIX = {
    "a_valider": "À valider en jouant",
    "valide": "Validé",
    "modifie": "Modifié",
    "reporte": "Reporté à plus tard",
}


class RoadmapInvalide(ValueError):
    """La donnée de feuille de route est absente, mal formée ou contient du jargon technique."""


# ------------------------------------------------------------------ anti-jargon
_COMMENTAIRE_HTML = re.compile(r"<!--.*?-->", re.S)
_LIEN_MARKDOWN = re.compile(r"\[([^\]]+)\]\([^)]+\)")
_TERMES_TECHNIQUES = (
    re.compile(r"\b(?:PR|CI|API|JSON|VPS|LFS|SDK|XML|UTF-8|PC_ACTIF)\b"),
    re.compile(r"(?<![A-Za-z0-9])C#(?![A-Za-z0-9])"),
    re.compile(r"\b(?:Unity|EditMode|dotnet|pytest|Python|PowerShell|bash)\b", re.I),
    re.compile(r"\b(?:git|commit|commits|merge|push|branch|branches|worktree|worktrees|squash|cron|workflow|workflows|runner|runners|diff|sha)\b", re.I),
    re.compile(r"\b(?:lot|lots|palier|paliers|pilote|relecteur|meneur|lecteur|chantier|chantiers|relecture|session|sessions|processus|script|scripts|asset|assets|prefab|prefabs|code|fichier|fichiers|branche)\b", re.I),
    re.compile(r"\b(?:claude|haiku|opus|sonnet|fable)\b", re.I),
    re.compile(r"\b(?:atelier|coeur|unity|outils|docs)/", re.I),
    re.compile(r"#\d+\b"),
)

_PREFIXE_LIVRAISON = re.compile(r"^(?:Lot\s*#\d+|Palier\s*\d+|Étape\s*\d+)\s*[—:\-–]\s*", re.I)
_NUMERO_ISSUE = re.compile(r"\(\s*#\d+\s*\)|#\d+\b")
_BACKTICKS_CODE = re.compile(r"`([^`]+)`")
_SECTION_CHOIX_CTO = re.compile(
    r"^\*\*(?:Choisi seul|Ce que j'ai décidé seul)[^*]*\*\*\s*\n((?:[ \t]*-\s+.+\n?)+)",
    re.M | re.I,
)


def jargon_detecte(texte: str) -> list[str]:
    """Les termes techniques trouvés dans un texte destiné au propriétaire.
    Les marques HTML invisibles et les adresses de liens Markdown sont ignorées."""
    propre = _COMMENTAIRE_HTML.sub("", texte or "")
    propre = _LIEN_MARKDOWN.sub(r"\1", propre)
    trouves: set[str] = set()
    for motif in _TERMES_TECHNIQUES:
        for match in motif.finditer(propre):
            trouves.add(match.group(0))
    return sorted(trouves)


def nettoyer_titre_livraison(titre: str) -> str:
    """Retire les préfixes de chaîne (« Lot #12 — », « Palier 1 — », « Étape 1 — ») d'un titre."""
    propre = _PREFIXE_LIVRAISON.sub("", (titre or "").strip())
    propre = _NUMERO_ISSUE.sub("", propre)
    propre = re.sub(r"[ \t]{2,}", " ", propre).strip()
    return nettoyer_texte_joueur(propre)


def nettoyer_texte_joueur(texte: str) -> str:
    """Épure un texte venu de GitHub (numéros d'issue, code entre accents graves,
    mots de chaîne courants) pour le rendre lisible sans jargon."""
    propre = _COMMENTAIRE_HTML.sub("", texte or "").strip()
    propre = _BACKTICKS_CODE.sub(r"\1", propre)
    propre = _NUMERO_ISSUE.sub(" ", propre)
    remplacements = (
        (r"\ble palier\b", "l'étape"),
        (r"\bdu palier\b", "de l'étape"),
        (r"\bun palier\b", "une étape"),
        (r"\bce palier\b", "cette étape"),
        (r"\bpaliers\b", "étapes"),
        (r"\bpalier\b", "étape"),
        (r"\bces lots\b", "ces fonctionnalités"),
        (r"\bdes lots\b", "des fonctionnalités"),
        (r"\bles lots\b", "les fonctionnalités"),
        (r"\bce lot\b", "cette fonctionnalité"),
        (r"\ble lot\b", "la fonctionnalité"),
        (r"\bun lot\b", "une fonctionnalité"),
        (r"\blots\b", "fonctionnalités"),
        (r"\blot\b", "fonctionnalité"),
        (r"\bla PR\b", "la livraison"),
        (r"\bla CI\b", "la vérification"),
        (r"\ble pilote\b", "le système"),
        (r"\ble processus\b", "le jeu"),
        (r"\bprocessus\b", "jeu"),
        (r"\bdans la donnée\b", "dans les réglages"),
        (r"\bla donnée\b", "les réglages"),
        (r"\b(?:atelier|coeur|unity|outils|docs)/[A-Za-z0-9_./-]*", "les règles du jeu"),
        (r"\b(?:dotnet|Unity|EditMode|pytest|Python|C#)\s*[0-9.]*", "l'outil de fabrication"),
    )
    for motif, cible in remplacements:
        propre = re.sub(motif, cible, propre, flags=re.I)
    propre = re.sub(r"[ \t]{2,}", " ", propre)
    propre = re.sub(r"\s+([,.])", r"\1", propre)
    return propre.strip()


# ------------------------------------------------------------------ données
@dataclass(frozen=True)
class Fonctionnalite:
    titre: str
    theme: str
    description: str
    statut: str
    date: date | None = None


@dataclass(frozen=True)
class Etape:
    numero: int
    titre: str
    promesse: str
    duree_min_jours: int
    duree_max_jours: int
    statut: str
    debut: date | None
    jouable_le: date | None
    valide_le: date | None
    fonctionnalites: tuple[Fonctionnalite, ...]


@dataclass(frozen=True)
class ChoixCTO:
    id: str
    date: date | None
    theme: str
    decision: str
    raison: str
    reversible: bool
    statut: str


@dataclass(frozen=True)
class Instantane:
    date: date
    etapes_jouables: int
    etapes_validees: int
    fonctionnalites_jouables: int
    fonctionnalites_total: int
    etape_active: str
    resume: str


@dataclass(frozen=True)
class Roadmap:
    projet: str
    objectif: str
    debut_projet: date
    etapes: tuple[Etape, ...]
    apres_tranche: tuple[str, ...]
    choix_cto: tuple[ChoixCTO, ...]
    historique: tuple[Instantane, ...]
    choix_cto_depuis: datetime | None = None


def _lire_date(valeur: object, champ: str, *, obligatoire: bool = False) -> date | None:
    if valeur is None or valeur == "":
        if obligatoire:
            raise RoadmapInvalide(f"{champ} est obligatoire (format AAAA-MM-JJ)")
        return None
    if not isinstance(valeur, str):
        raise RoadmapInvalide(f"{champ} doit être une date AAAA-MM-JJ, pas {valeur!r}")
    try:
        return date.fromisoformat(valeur[:10])
    except ValueError as e:
        raise RoadmapInvalide(f"{champ} illisible : {valeur!r}") from e


def _verifier_sans_jargon(texte: str, contexte: str) -> str:
    trouves = jargon_detecte(texte)
    if trouves:
        raise RoadmapInvalide(f"{contexte} contient du jargon technique interdit : {', '.join(trouves)}")
    return texte


def charger_roadmap(chemin: Path) -> Roadmap:
    """Charge et vérifie `docs/suivi/roadmap.json`. Refuse toute donnée
    incomplète, incohérente ou contenant un terme technique."""
    if not chemin.is_file():
        raise RoadmapInvalide(f"{chemin} introuvable")
    try:
        brut = json.loads(chemin.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as e:
        raise RoadmapInvalide(f"{chemin} illisible : {e}") from e
    if not isinstance(brut, dict):
        raise RoadmapInvalide(f"{chemin} doit porter un objet racine")

    projet = str(brut.get("projet") or "").strip()
    objectif = str(brut.get("objectif") or "").strip()
    if not projet or not objectif:
        raise RoadmapInvalide("projet et objectif sont obligatoires")
    _verifier_sans_jargon(objectif, "objectif")
    debut_projet = _lire_date(brut.get("debut_projet"), "debut_projet", obligatoire=True)
    assert debut_projet is not None

    brut_etapes = brut.get("etapes")
    if not isinstance(brut_etapes, list) or not brut_etapes:
        raise RoadmapInvalide("etapes doit lister au moins une étape")

    etapes: list[Etape] = []
    numeros_vus: set[int] = set()
    for i, e in enumerate(brut_etapes):
        if not isinstance(e, dict):
            raise RoadmapInvalide(f"etapes[{i}] doit être un objet")
        numero = e.get("numero")
        if isinstance(numero, bool) or not isinstance(numero, int) or numero < 0:
            raise RoadmapInvalide(f"etapes[{i}].numero invalide : {numero!r}")
        if numero in numeros_vus:
            raise RoadmapInvalide(f"numéro d'étape en double : {numero}")
        numeros_vus.add(numero)
        titre = _verifier_sans_jargon(str(e.get("titre") or "").strip(), f"étape {numero} (titre)")
        promesse = _verifier_sans_jargon(str(e.get("promesse") or "").strip(), f"étape {numero} (promesse)")
        if not titre or not promesse:
            raise RoadmapInvalide(f"étape {numero} : titre et promesse sont obligatoires")
        dmin, dmax = e.get("duree_min_jours"), e.get("duree_max_jours")
        if (isinstance(dmin, bool) or not isinstance(dmin, int) or dmin < 1
                or isinstance(dmax, bool) or not isinstance(dmax, int) or dmax < dmin):
            raise RoadmapInvalide(f"étape {numero} : durées invalides ({dmin!r} à {dmax!r})")
        statut = str(e.get("statut") or "")
        if statut not in STATUTS_ETAPE:
            raise RoadmapInvalide(f"étape {numero} : statut inconnu {statut!r}")
        brut_f = e.get("fonctionnalites")
        if not isinstance(brut_f, list) or not brut_f:
            raise RoadmapInvalide(f"étape {numero} : au moins une fonctionnalité est attendue")
        foncs: list[Fonctionnalite] = []
        for j, f in enumerate(brut_f):
            if not isinstance(f, dict):
                raise RoadmapInvalide(f"étape {numero}, fonctionnalité {j} doit être un objet")
            ftitre = _verifier_sans_jargon(str(f.get("titre") or "").strip(), f"étape {numero}, fonctionnalité {j} (titre)")
            ftheme = _verifier_sans_jargon(str(f.get("theme") or "").strip(), f"étape {numero}, fonctionnalité {j} (thème)")
            fdesc = _verifier_sans_jargon(str(f.get("description") or "").strip(),
                                          f"étape {numero}, fonctionnalité {j} (description)")
            fstatut = str(f.get("statut") or "")
            if not ftitre or not fdesc:
                raise RoadmapInvalide(f"étape {numero}, fonctionnalité {j} : titre et description obligatoires")
            if fstatut not in STATUTS_FONCTIONNALITE:
                raise RoadmapInvalide(f"étape {numero}, fonctionnalité {j} : statut inconnu {fstatut!r}")
            foncs.append(Fonctionnalite(titre=ftitre, theme=ftheme or "Jeu", description=fdesc, statut=fstatut,
                                        date=_lire_date(f.get("date"), f"étape {numero}, fonctionnalité {j}.date")))
        etapes.append(Etape(
            numero=numero, titre=titre, promesse=promesse, duree_min_jours=dmin, duree_max_jours=dmax,
            statut=statut,
            debut=_lire_date(e.get("debut"), f"étape {numero}.debut"),
            jouable_le=_lire_date(e.get("jouable_le"), f"étape {numero}.jouable_le"),
            valide_le=_lire_date(e.get("valide_le"), f"étape {numero}.valide_le"),
            fonctionnalites=tuple(foncs),
        ))

    apres_tranche = tuple(
        _verifier_sans_jargon(str(x).strip(), f"apres_tranche[{i}]")
        for i, x in enumerate(brut.get("apres_tranche") or []) if str(x).strip()
    )

    choix_cto: list[ChoixCTO] = []
    for i, c in enumerate(brut.get("choix_cto") or []):
        if not isinstance(c, dict):
            raise RoadmapInvalide(f"choix_cto[{i}] doit être un objet")
        cid = str(c.get("id") or f"choix-{i}").strip()
        theme = _verifier_sans_jargon(str(c.get("theme") or "Jeu").strip(), f"choix_cto[{i}].theme")
        decision = _verifier_sans_jargon(str(c.get("decision") or "").strip(), f"choix_cto[{i}].decision")
        raison = _verifier_sans_jargon(str(c.get("raison") or "").strip(), f"choix_cto[{i}].raison")
        statut = str(c.get("statut") or "")
        if not decision:
            raise RoadmapInvalide(f"choix_cto[{i}] : decision est obligatoire")
        if statut not in STATUTS_CHOIX:
            raise RoadmapInvalide(f"choix_cto[{i}] : statut inconnu {statut!r}")
        choix_cto.append(ChoixCTO(
            id=cid, date=_lire_date(c.get("date"), f"choix_cto[{i}].date"),
            theme=theme, decision=decision, raison=raison,
            reversible=bool(c.get("reversible", True)), statut=statut,
        ))

    historique: list[Instantane] = []
    for i, h in enumerate(brut.get("historique") or []):
        if not isinstance(h, dict):
            raise RoadmapInvalide(f"historique[{i}] doit être un objet")
        d = _lire_date(h.get("date"), f"historique[{i}].date", obligatoire=True)
        assert d is not None
        etape_active = _verifier_sans_jargon(str(h.get("etape_active") or "").strip(), f"historique[{i}].etape_active")
        resume = _verifier_sans_jargon(str(h.get("resume") or "").strip(), f"historique[{i}].resume")
        historique.append(Instantane(
            date=d,
            etapes_jouables=int(h.get("etapes_jouables") or 0),
            etapes_validees=int(h.get("etapes_validees") or 0),
            fonctionnalites_jouables=int(h.get("fonctionnalites_jouables") or 0),
            fonctionnalites_total=int(h.get("fonctionnalites_total") or 0),
            etape_active=etape_active,
            resume=resume,
        ))

    return Roadmap(
        projet=projet,
        objectif=objectif,
        debut_projet=debut_projet,
        etapes=tuple(sorted(etapes, key=lambda x: x.numero)),
        apres_tranche=apres_tranche,
        choix_cto=tuple(choix_cto),
        historique=tuple(sorted(historique, key=lambda x: x.date)),
        choix_cto_depuis=_iso_date(brut.get("choix_cto_depuis")) if brut.get("choix_cto_depuis") else None,
    )


def charger_du_projet(racine: Path) -> Roadmap | None:
    """Charge `docs/suivi/roadmap.json` s'il existe dans le projet ; None sinon."""
    chemin = Path(racine) / FICHIER_ROADMAP
    return charger_roadmap(chemin) if chemin.is_file() else None


# ---------------------------------------------------------- calcul du temps
def barre_progression(faits: int, total: int, largeur: int = 10) -> str:
    """Une barre visuelle lisible partout : `██████░░░░`."""
    if total <= 0:
        return "░" * largeur
    ratio = max(0.0, min(1.0, faits / total))
    pleins = round(ratio * largeur)
    return "█" * pleins + "░" * (largeur - pleins)


def duree_en_clair(min_j: int, max_j: int) -> str:
    """Formate une durée en semaines quand ce sont des multiples de 7, en jours sinon."""
    if min_j % 7 == 0 and max_j % 7 == 0:
        smin, smax = min_j // 7, max_j // 7
        if smin == smax:
            return f"{smin} semaine" + ("s" if smin > 1 else "")
        return f"{smin} à {smax} semaines"
    if min_j == max_j:
        return f"{min_j} jour" + ("s" if min_j > 1 else "")
    return f"{min_j} à {max_j} jours"


@dataclass(frozen=True)
class AvancementEtape:
    etape: Etape
    jouables: int
    validees: int
    en_cours: int
    total: int
    pourcentage: int
    jours_reels: int | None
    ecart_calendrier: str


@dataclass(frozen=True)
class Avancement:
    jour_projet: int
    aujourd_hui: date
    etapes: tuple[AvancementEtape, ...]
    fonctionnalites_jouables: int
    fonctionnalites_validees: int
    fonctionnalites_total: int
    pourcentage_jouable: int
    pourcentage_valide: int
    etapes_jouables: int
    etapes_validees: int
    etapes_a_valider: int
    duree_totale_min: int
    duree_totale_max: int
    duree_restante_min: int
    duree_restante_max: int
    statut_calendrier: str
    detail_calendrier: str
    etape_active: str


def _jours_entre(debut: date, fin: date) -> int:
    return max(1, (fin - debut).days)


def calculer_avancement(roadmap: Roadmap, aujourd_hui: date) -> Avancement:
    """Calcule l'avancement fonctionnel et le positionnement dans le temps par
    rapport aux durées visées par la feuille de route. Un retard ne se dit que
    si une étape est notée en cours avec sa date de début ; sans elle, le
    rythme se déclare non calculé plutôt que de compter des jours qui ne sont
    à aucune étape."""
    jour_projet = max(1, (aujourd_hui - roadmap.debut_projet).days + 1) if aujourd_hui >= roadmap.debut_projet else 0
    etapes_calc: list[AvancementEtape] = []
    prevu_accompli_min = 0.0
    prevu_accompli_max = 0.0
    prevu_au_stade_max = 0
    restant_min = 0.0
    restant_max = 0.0

    for e in roadmap.etapes:
        total = len(e.fonctionnalites)
        jouables = sum(1 for f in e.fonctionnalites if f.statut in ("jouable", "valide"))
        validees = sum(1 for f in e.fonctionnalites if f.statut == "valide")
        en_cours = sum(1 for f in e.fonctionnalites if f.statut == "en_cours")
        pct = round(100 * jouables / total) if total else 0
        ratio = jouables / total if total else 0.0

        if e.debut is None:
            jours_reels = None
        else:
            fin = e.valide_le or e.jouable_le or aujourd_hui
            jours_reels = _jours_entre(e.debut, max(e.debut, fin))

        if e.statut == "a_venir" or jours_reels is None:
            ecart = "—"
            restant_min += e.duree_min_jours
            restant_max += e.duree_max_jours
        elif e.statut in ("valide", "a_valider"):
            prevu_accompli_min += e.duree_min_jours
            prevu_accompli_max += e.duree_max_jours
            prevu_au_stade_max += e.duree_max_jours
            if jours_reels < e.duree_min_jours:
                gain = e.duree_min_jours - jours_reels
                ecart = f"En avance ({gain} j gagnés)"
            elif jours_reels <= e.duree_max_jours:
                ecart = "Dans les temps"
            else:
                ecart = f"En retard de {jours_reels - e.duree_max_jours} j"
        else:  # en_cours
            prevu_accompli_min += e.duree_min_jours * ratio
            prevu_accompli_max += e.duree_max_jours * ratio
            prevu_au_stade_max += e.duree_max_jours
            restant_min += e.duree_min_jours * (1.0 - ratio)
            restant_max += e.duree_max_jours * (1.0 - ratio)
            if jours_reels <= e.duree_max_jours:
                ecart = f"Dans les temps (jour {jours_reels} sur {e.duree_max_jours})"
            else:
                ecart = f"En retard de {jours_reels - e.duree_max_jours} j"

        etapes_calc.append(AvancementEtape(
            etape=e, jouables=jouables, validees=validees, en_cours=en_cours,
            total=total, pourcentage=pct, jours_reels=jours_reels, ecart_calendrier=ecart,
        ))

    f_total = sum(x.total for x in etapes_calc)
    f_jouables = sum(x.jouables for x in etapes_calc)
    f_validees = sum(x.validees for x in etapes_calc)
    pct_jouable = round(100 * f_jouables / f_total) if f_total else 0
    pct_valide = round(100 * f_validees / f_total) if f_total else 0
    e_jouables = sum(1 for e in roadmap.etapes if e.statut in ("a_valider", "valide"))
    e_validees = sum(1 for e in roadmap.etapes if e.statut == "valide")
    e_a_valider = sum(1 for e in roadmap.etapes if e.statut == "a_valider")
    d_tot_min = sum(e.duree_min_jours for e in roadmap.etapes)
    d_tot_max = sum(e.duree_max_jours for e in roadmap.etapes)

    accompli_min = round(prevu_accompli_min)
    accompli_max = round(prevu_accompli_max)
    borne_dans_les_temps = prevu_au_stade_max or roadmap.etapes[0].duree_max_jours
    # Les jours qui passent ne se comptent contre le temps visé que s'ils sont à une étape : celle que la
    # feuille de route note en cours, avec sa date de début. Sinon le rythme se déclare non calculé.
    en_cours_datee = any(e.statut == "en_cours" and e.debut is not None for e in roadmap.etapes)
    reste_a_jouer = any(e.statut in ("a_venir", "en_cours") for e in roadmap.etapes)
    fins = [fin for fin in ((e.valide_le or e.jouable_le) for e in roadmap.etapes if e.statut in ("valide", "a_valider"))
            if fin is not None]
    if jour_projet == 0:
        statut_cal = "Pas encore démarré"
        detail_cal = f"Départ prévu le {roadmap.debut_projet:%d/%m/%Y}."
    elif accompli_min > jour_projet:
        avance_min = accompli_min - jour_projet
        avance_max = max(avance_min, accompli_max - jour_projet)
        plage = f"{avance_min} jours" if avance_min == avance_max else f"{avance_min} à {avance_max} jours"
        statut_cal = f"En avance d'environ {plage}"
        detail_cal = (f"Ce qui est déjà jouable correspondait à {duree_en_clair(accompli_min, accompli_max)} "
                      f"sur la feuille de route, réalisé en {jour_projet} jour" + ("s" if jour_projet > 1 else "") + ".")
    elif reste_a_jouer and not en_cours_datee:
        statut_cal = "Rythme non calculé"
        detail_cal = ("Aucune étape n'est notée en cours" + (f" depuis le {max(fins):%d/%m/%Y}" if fins else "")
                      + " : les jours écoulés ne se comptent contre aucun temps visé.")
    elif jour_projet <= borne_dans_les_temps:
        statut_cal = "Dans les temps"
        detail_cal = f"Jour {jour_projet} sur une feuille de route de {duree_en_clair(d_tot_min, d_tot_max)}."
    else:
        retard = jour_projet - borne_dans_les_temps
        statut_cal = f"En retard de {retard} jour" + ("s" if retard > 1 else "")
        detail_cal = (f"Jour {jour_projet}, au-delà du temps visé ({duree_en_clair(accompli_min, borne_dans_les_temps)}) "
                      "pour l'avancement actuel.")
    if e_a_valider:
        pluriel = "s" if e_a_valider > 1 else ""
        detail_cal += (f" {e_a_valider} étape{pluriel} jouable{pluriel} attend"
                       + ("ent" if e_a_valider > 1 else "")
                       + " encore ton essai manette en main pour être validée" + pluriel + ".")

    active_en_cours = next((e for e in roadmap.etapes if e.statut == "en_cours"), None)
    if active_en_cours is not None:
        etape_active = f"{active_en_cours.numero}. {active_en_cours.titre}"
    else:
        jouees = [e for e in roadmap.etapes if e.statut in ("a_valider", "valide")]
        courante = jouees[-1] if jouees else roadmap.etapes[0]
        etape_active = f"{courante.numero}. {courante.titre}"

    return Avancement(
        jour_projet=jour_projet,
        aujourd_hui=aujourd_hui,
        etapes=tuple(etapes_calc),
        fonctionnalites_jouables=f_jouables,
        fonctionnalites_validees=f_validees,
        fonctionnalites_total=f_total,
        pourcentage_jouable=pct_jouable,
        pourcentage_valide=pct_valide,
        etapes_jouables=e_jouables,
        etapes_validees=e_validees,
        etapes_a_valider=e_a_valider,
        duree_totale_min=d_tot_min,
        duree_totale_max=d_tot_max,
        duree_restante_min=round(restant_min),
        duree_restante_max=round(restant_max),
        statut_calendrier=statut_cal,
        detail_calendrier=detail_cal,
        etape_active=etape_active,
    )


# ------------------------------------------------------------ faits GitHub
_SECTION = re.compile(r"^##+ (.+?)\n(.*?)(?=^##+ |\Z)", re.S | re.M)


def _section(corps: str, titre: str) -> str:
    return next((texte.strip() for nom, texte in _SECTION.findall(corps or "") if nom.strip() == titre), "")


def _iso_date(texte: str | None) -> datetime | None:
    try:
        return datetime.fromisoformat((texte or "").replace("Z", "+00:00"))
    except ValueError:
        return None


def statut_en_cours_joueur(liste: list[dict], etat_ci: str = "") -> str:
    """Où en est une fonctionnalité en cours, en mots simples sans jargon."""
    plan = lots.plan_du_lot(liste)
    if plan is None:
        return "en préparation"
    total, faites = int(plan.get("etapes") or 0), len(lots.etapes_faites(liste))
    if faites < total:
        return f"en construction (partie {faites + 1} sur {total})"
    rendus = [m for m in liste if m.get("verdict")]
    verdicts = [m["verdict"] for m in rendus]
    if verdicts and verdicts[-1] == "ACCEPTE":
        return "en vérification finale" if rendus[-1].get("coeur") else "prête, arrivée imminente"
    if verdicts and verdicts[-1] == "CORRIGER":
        return "en ajustement"
    return {"rouge": "en ajustement", "attente": "en vérification"}.get(etat_ci, "en vérification")


def livraisons_recentes(gh: GitHub, projet: Projet, depuis: datetime,
                        prs_fusionnees: list[dict]) -> tuple[list[dict], list[int], dict[int, str]]:
    """Toutes les fonctionnalités livrées depuis `depuis` : celles de la chaîne
    ET celles ajoutées en direct qui portent une section « Ce que je joue de
    plus ». Les retouches internes sans impact joueur sont ignorées.
    Rend (livraisons en mots de joueur, numéros d'issues comptées, titres)."""
    livraisons: list[dict] = []
    comptes: list[int] = []
    titres: dict[int, str] = {}
    for p in prs_fusionnees:
        branche = p.get("headRefName") or ""
        if branche.startswith(projet.prefixe_branche):
            try:
                numero = int(branche[len(projet.prefixe_branche):].split("-", 1)[0])
            except ValueError:
                continue
            issue = gh.issue(numero)
            lot = Lot.de(issue)
            comptes.append(numero)
            titres[numero] = lot.titre
            livraisons.append({
                "numero": numero,
                "titre": nettoyer_titre_livraison(lot.titre),
                "joueur": nettoyer_texte_joueur(_section(lot.corps, "Ce que je joue de plus")),
                "demo": nettoyer_texte_joueur(_section(lot.corps, "Ce que je vois à la démo")),
                "url": p.get("url", ""),
                "commentaires": issue.get("comments") or [],
            })
        elif branche.startswith("direct/"):
            pr_detail = gh.pr(p["number"])
            corps = pr_detail.get("body") or ""
            joueur = _section(corps, "Ce que je joue de plus")
            if not joueur:
                continue
            livraisons.append({
                "numero": None,
                "titre": nettoyer_titre_livraison(p.get("title") or ""),
                "joueur": nettoyer_texte_joueur(joueur),
                "demo": nettoyer_texte_joueur(_section(corps, "Ce que je vois à la démo")),
                "url": p.get("url", ""),
                "commentaires": [],
            })
    return livraisons, comptes, titres


def extraire_choix_note_cto(texte: str) -> list[str]:
    """Les choix réversibles listés par le CTO dans sa note de proposition."""
    trouves: list[str] = []
    for bloc in _SECTION_CHOIX_CTO.findall(texte or ""):
        for ligne in bloc.splitlines():
            item = re.sub(r"^[ \t]*-\s+", "", ligne).strip()
            if item:
                trouves.append(nettoyer_texte_joueur(item))
    return trouves


def choix_cto_depuis_github(gh: GitHub, issues_ouvertes: list[dict],
                            issues_fermees: list[dict], *,
                            depuis: datetime | None = None) -> list[ChoixCTO]:
    """Collecte les choix pris seul par le CTO sur GitHub : décisions sur un
    blocage et choix réversibles notés dans les propositions d'étape. Si
    `depuis` est donné, ignore les commentaires antérieurs (déjà repris dans
    la feuille de route)."""
    trouves: list[ChoixCTO] = []
    vus: set[str] = set()
    toutes = sorted([*issues_ouvertes, *issues_fermees], key=lambda i: i.get("number") or 0)
    for resume in toutes:
        etiquettes = {e["name"] for e in resume.get("labels") or []}
        if lots.ETIQUETTE_LOT not in etiquettes and lots.ETIQUETTE_PALIER not in etiquettes:
            continue
        issue = gh.issue(resume["number"])
        commentaires = issue.get("comments") or []
        titre = nettoyer_titre_livraison(issue.get("title") or "")
        for c in commentaires:
            quand = _iso_date(c.get("createdAt"))
            if depuis is not None and quand is not None and quand <= depuis:
                continue
            jour = quand.date() if quand else None
            for m in lots.marques([c]):
                if m.get("role") != CTO:
                    continue
                if m.get("etat") == lots.DECISION and (m.get("a_revoir") or "").strip():
                    texte = nettoyer_texte_joueur(str(m["a_revoir"]))
                    cle = _normaliser(texte)
                    if cle and cle not in vus:
                        vus.add(cle)
                        statut = "reporte" if m.get("decision") == "reporter" else "a_valider"
                        trouves.append(ChoixCTO(
                            id=f"gh-{resume['number']}-{len(trouves)}",
                            date=jour, theme=titre or "Jeu", decision=texte,
                            raison=nettoyer_texte_joueur(str(m.get("pourquoi") or "")),
                            reversible=True, statut=statut,
                        ))
                elif m.get("etat") == "proposition" and isinstance(m.get("sortie"), dict):
                    note = str(m["sortie"].get("note") or "")
                    for item in extraire_choix_note_cto(note):
                        cle = _normaliser(item)
                        if cle and cle not in vus:
                            vus.add(cle)
                            trouves.append(ChoixCTO(
                                id=f"prop-{resume['number']}-{len(trouves)}",
                                date=jour, theme=titre or "Jeu", decision=item,
                                raison="Choix réversible pris par le CTO à revoir en jouant.",
                                reversible=True, statut="a_valider",
                            ))
    return trouves


def _normaliser(texte: str) -> str:
    plat = unicodedata.normalize("NFKD", texte or "").encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]+", " ", plat).strip()


def fusionner_choix_cto(base: tuple[ChoixCTO, ...] | list[ChoixCTO],
                        github: list[ChoixCTO]) -> list[ChoixCTO]:
    """Combine les choix suivis dans la feuille de route avec les nouveaux choix
    détectés sur GitHub, sans doublon."""
    resultat = list(base)
    connus = [_normaliser(c.decision) + " " + _normaliser(c.raison) for c in resultat]
    for nouveau in github:
        cle = _normaliser(nouveau.decision)
        if not cle:
            continue
        mots = [m for m in cle.split() if len(m) >= 5]
        deja_couvert = any(
            cle in existant or (mots and sum(1 for m in mots if m in existant) / len(mots) >= 0.65)
            for existant in connus
        )
        if not deja_couvert:
            resultat.append(nouveau)
            connus.append(cle)
    return resultat


def historique_depuis_github(gh: GitHub, etiquette_journal: str = "journal") -> list[Instantane]:
    """Relit les instantanés quotidiens posés dans les marques invisibles des
    anciens suivis quotidiens sur GitHub."""
    lus: list[Instantane] = []
    for etat in ("closed", "open"):
        for issue in gh.issues(etat):
            if etiquette_journal not in {e["name"] for e in issue.get("labels") or []}:
                continue
            for m in lots.marques([{"body": issue.get("body") or ""}]):
                bloc = m.get("suivi")
                if not isinstance(bloc, dict) or not bloc.get("date"):
                    continue
                try:
                    d = date.fromisoformat(str(bloc["date"])[:10])
                except ValueError:
                    continue
                lus.append(Instantane(
                    date=d,
                    etapes_jouables=int(bloc.get("etapes_jouables") or 0),
                    etapes_validees=int(bloc.get("etapes_validees") or 0),
                    fonctionnalites_jouables=int(bloc.get("fonctionnalites_jouables") or 0),
                    fonctionnalites_total=int(bloc.get("fonctionnalites_total") or 0),
                    etape_active=nettoyer_texte_joueur(str(bloc.get("etape_active") or "")),
                    resume=nettoyer_texte_joueur(str(bloc.get("resume") or "")),
                ))
    return sorted(lus, key=lambda x: x.date)


def fusionner_historique(base: tuple[Instantane, ...] | list[Instantane],
                         github: list[Instantane] = (),
                         du_jour: Instantane | None = None) -> list[Instantane]:
    """Fusionne l'historique de la feuille de route, celui de GitHub et
    l'instantané du jour : une entrée par date, dans l'ordre chronologique.
    Une date déjà rédigée dans la feuille de route garde son résumé soigné."""
    par_date: dict[date, Instantane] = {}
    dates_de_base: dict[date, Instantane] = {}
    for item in base:
        par_date[item.date] = item
        dates_de_base[item.date] = item
    for item in github:
        if item.date not in dates_de_base:
            par_date[item.date] = item
    if du_jour is not None:
        de_base = dates_de_base.get(du_jour.date)
        existant = par_date.get(du_jour.date)
        resume = (de_base.resume if de_base and de_base.resume
                  else du_jour.resume or (existant.resume if existant else ""))
        par_date[du_jour.date] = Instantane(
            date=du_jour.date,
            etapes_jouables=du_jour.etapes_jouables,
            etapes_validees=du_jour.etapes_validees,
            fonctionnalites_jouables=du_jour.fonctionnalites_jouables,
            fonctionnalites_total=du_jour.fonctionnalites_total,
            etape_active=du_jour.etape_active,
            resume=resume,
        )
    return [par_date[d] for d in sorted(par_date)]


def instantane_du_jour(avancement: Avancement, resume: str = "") -> Instantane:
    """L'instantané d'aujourd'hui, prêt à être enregistré dans l'historique."""
    return Instantane(
        date=avancement.aujourd_hui,
        etapes_jouables=avancement.etapes_jouables,
        etapes_validees=avancement.etapes_validees,
        fonctionnalites_jouables=avancement.fonctionnalites_jouables,
        fonctionnalites_total=avancement.fonctionnalites_total,
        etape_active=avancement.etape_active,
        resume=nettoyer_texte_joueur(resume),
    )


def marque_instantanee(inst: Instantane) -> dict:
    """La représentation compacte d'un instantané dans une marque invisible."""
    return {
        "date": inst.date.isoformat(),
        "etapes_jouables": inst.etapes_jouables,
        "etapes_validees": inst.etapes_validees,
        "fonctionnalites_jouables": inst.fonctionnalites_jouables,
        "fonctionnalites_total": inst.fonctionnalites_total,
        "etape_active": inst.etape_active,
        "resume": inst.resume,
    }


# --------------------------------------------------------------- rendu
def rendre_tableau_roadmap(avancement: Avancement) -> str:
    """Le tableau synthétique de la feuille de route dans le temps, sans jargon."""
    lignes = [
        f"Jour {avancement.jour_projet} — **{avancement.fonctionnalites_jouables} fonctionnalités jouables "
        f"sur {avancement.fonctionnalites_total}** ({avancement.pourcentage_jouable} %) · "
        f"**{avancement.statut_calendrier}**",
        "",
        avancement.detail_calendrier,
        "",
        "| Étape | Avancement | Temps visé | Temps réel | Rythme | État |",
        "|---|---|---|---|---|---|",
    ]
    for item in avancement.etapes:
        e = item.etape
        barre = f"{barre_progression(item.jouables, item.total)} {item.jouables}/{item.total}"
        vise = duree_en_clair(e.duree_min_jours, e.duree_max_jours)
        reel = (f"{item.jours_reels} jour" + ("s" if item.jours_reels > 1 else "")) if item.jours_reels else "—"
        etat = ETIQUETTES_ETAPE[e.statut]
        lignes.append(f"| {e.numero}. {e.titre} | {barre} | {vise} | {reel} | {item.ecart_calendrier} | {etat} |")
    restant = duree_en_clair(avancement.duree_restante_min, avancement.duree_restante_max) if avancement.duree_restante_max else "Terminé"
    lignes.append(
        f"| **Total démo jouable** | **{barre_progression(avancement.fonctionnalites_jouables, avancement.fonctionnalites_total)} "
        f"{avancement.fonctionnalites_jouables}/{avancement.fonctionnalites_total}** "
        f"| **{duree_en_clair(avancement.duree_totale_min, avancement.duree_totale_max)}** "
        f"| **Jour {avancement.jour_projet}** | **Reste estimé : {restant}** "
        f"| **{avancement.etapes_validees}/{len(avancement.etapes)} validées** |"
    )
    return "\n".join(lignes)


def rendre_historique(historique: list[Instantane], debut_projet: date, *, max_lignes: int = 0) -> str:
    """Le tableau chronologique de l'avancement jour par jour."""
    if not historique:
        return "Aucun relevé quotidien enregistré pour le moment."
    lignes_hist = historique[-max_lignes:] if max_lignes > 0 else historique
    lignes = [
        "| Date | Jour | Fonctionnalités jouables | Étape active | Ce qui a avancé |",
        "|---|---|---|---|---|",
    ]
    for h in lignes_hist:
        j = max(1, (h.date - debut_projet).days + 1)
        pct = round(100 * h.fonctionnalites_jouables / h.fonctionnalites_total) if h.fonctionnalites_total else 0
        lignes.append(
            f"| {h.date:%d/%m/%Y} | J+{j} | {h.fonctionnalites_jouables}/{h.fonctionnalites_total} ({pct} %) "
            f"| {h.etape_active or '—'} | {h.resume or 'Pas de nouveauté jouable ce jour-là.'} |"
        )
    return "\n".join(lignes)


def rendre_choix_cto(choix: list[ChoixCTO], *, compact: bool = False) -> str:
    """Le récapitulatif des choix pris seul par le CTO, en mots de joueur."""
    a_valider = [c for c in choix if c.statut == "a_valider"]
    reportes = [c for c in choix if c.statut == "reporte"]
    valides = [c for c in choix if c.statut in ("valide", "modifie")]
    if not choix:
        return "Aucun choix pris seul par le CTO pour le moment."
    if compact:
        lignes = [f"- **{c.theme}** — {c.decision}" for c in a_valider]
        if reportes:
            lignes += [f"- **Reporté** — {c.decision}" for c in reportes]
        return "\n".join(lignes) or "Aucun choix en attente de validation."

    lignes: list[str] = []
    if a_valider:
        lignes += ["### Choix à valider en jouant", ""]
        themes = list(dict.fromkeys(c.theme for c in a_valider))
        for theme in themes:
            lignes.append(f"#### {theme}")
            for c in (x for x in a_valider if x.theme == theme):
                quand = f" *(le {c.date:%d/%m/%Y})*" if c.date else ""
                pourquoi = f" — {c.raison}" if c.raison else ""
                lignes.append(f"- **{c.decision}**{quand}{pourquoi}")
            lignes.append("")
    if reportes:
        lignes += ["### Éléments reportés à plus tard par le CTO", ""]
        for c in reportes:
            quand = f" *(le {c.date:%d/%m/%Y})*" if c.date else ""
            pourquoi = f" — {c.raison}" if c.raison else ""
            lignes.append(f"- **{c.decision}**{quand}{pourquoi}")
        lignes.append("")
    if valides:
        lignes += ["### Choix déjà tranchés", ""]
        for c in valides:
            lignes.append(f"- **{ETIQUETTES_CHOIX[c.statut]}** — {c.decision}")
        lignes.append("")
    return "\n".join(lignes).strip()


def rendre_tableau_de_bord(roadmap: Roadmap, aujourd_hui: date, *,
                           choix_supplementaires: list[ChoixCTO] = (),
                           historique_supplementaire: list[Instantane] = (),
                           en_cours: list[str] = (),
                           pour_toi: list[str] = ()) -> str:
    """Le document complet de suivi (`SUIVI.md` et l'issue permanente GitHub) :
    uniquement des fonctionnalités, suivi dans le temps de la feuille de route
    et récapitulatif complet des choix du CTO."""
    av = calculer_avancement(roadmap, aujourd_hui)
    tous_choix = fusionner_choix_cto(roadmap.choix_cto, list(choix_supplementaires))
    tout_historique = fusionner_historique(roadmap.historique, list(historique_supplementaire))
    a_valider_n = sum(1 for c in tous_choix if c.statut == "a_valider")

    lignes = [
        f"# {roadmap.projet} — Suivi d'avancement",
        "",
        f"> **Objectif** : {roadmap.objectif}",
        f"> **Mise à jour** : {aujourd_hui:%d/%m/%Y} (Jour {av.jour_projet} depuis le lancement le {roadmap.debut_projet:%d/%m/%Y})",
        "",
        "## En un coup d'œil",
        "",
        f"- **Fonctionnalités jouables** : {av.fonctionnalites_jouables} sur {av.fonctionnalites_total} ({av.pourcentage_jouable} % de la démo jouable)",
        f"- **Étapes validées manette en main** : {av.etapes_validees} sur {len(av.etapes)}"
        + (f" ({av.etapes_a_valider} déjà jouable" + ("s" if av.etapes_a_valider > 1 else "")
           + " et en attente de ton essai)" if av.etapes_a_valider else ""),
        f"- **Rythme par rapport à la feuille de route** : {av.statut_calendrier}",
        f"- **Choix pris par le CTO à revoir en jouant** : {a_valider_n}",
    ]
    if pour_toi:
        lignes += ["", "**Ce qui t'attend :**"] + [f"- {item}" for item in pour_toi]
    if en_cours:
        lignes += ["", "**En cours de création :**"] + [f"- {item}" for item in en_cours]

    lignes += [
        "",
        "## Avancement de la feuille de route dans le temps",
        "",
        rendre_tableau_roadmap(av),
        "",
        "## Détail des fonctionnalités par étape",
        "",
    ]
    for item in av.etapes:
        e = item.etape
        vise = duree_en_clair(e.duree_min_jours, e.duree_max_jours)
        lignes += [
            f"### Étape {e.numero} — {e.titre} ({ETIQUETTES_ETAPE[e.statut]})",
            "",
            f"*Objectif joueur :* {e.promesse}",
            "",
            f"*Temps visé :* {vise}"
            + (f" · *Démarrée le {e.debut:%d/%m/%Y}*" if e.debut else "")
            + (f" · *Jouable depuis le {e.jouable_le:%d/%m/%Y}*" if e.jouable_le else "")
            + (f" · *Validée le {e.valide_le:%d/%m/%Y}*" if e.valide_le else ""),
            "",
        ]
        for f in e.fonctionnalites:
            icone = ICONES_FONCTIONNALITE[f.statut]
            quand = f" *(depuis le {f.date:%d/%m/%Y})*" if f.date else ""
            lignes.append(f"- {icone} **{f.titre}** ({f.theme}) — {f.description}{quand}")
        lignes.append("")

    if roadmap.apres_tranche:
        lignes += [
            "### Après la démo jouable",
            "",
            "Fonctionnalités prévues une fois la démo jouable validée, dans un ordre à choisir ensemble :",
            "",
        ] + [f"- ⏳ {item}" for item in roadmap.apres_tranche] + [""]

    lignes += [
        "## Évolution jour par jour",
        "",
        rendre_historique(tout_historique, roadmap.debut_projet),
        "",
        "## Récapitulatif des choix faits par le CTO",
        "",
        "Toutes les décisions prises seul par le CTO pour faire avancer le jeu sans te bloquer. "
        "Chacune est réversible et s'ajuste facilement après ton essai manette en main.",
        "",
        rendre_choix_cto(tous_choix),
        "",
    ]
    return "\n".join(lignes)


def publier_feuille_de_route(gh: GitHub, corps: str) -> int:
    """Crée ou met à jour sur place l'issue permanente « Suivi de la feuille de
    route », pour garder une adresse unique toujours à jour chaque matin."""
    existantes = [i for i in gh.issues("open")
                  if ETIQUETTE_SUIVI in {e["name"] for e in i.get("labels") or []}]
    if existantes:
        numero = max(existantes, key=lambda i: i["number"])["number"]
        gh.corps_de(numero, corps)
        return numero
    numero = gh.creer_issue(TITRE_FEUILLE_DE_ROUTE, corps, [ETIQUETTE_SUIVI])
    try:
        gh.epingler(numero)
    except Exception:  # noqa: BLE001 — trois issues déjà épinglées ne retiennent pas le suivi
        pass
    return numero


def generer_suivi(racine: Path, *, aujourd_hui: date | None = None,
                  gh: GitHub | None = None, ecrire_fichier: bool = False,
                  publier: bool = False) -> str:
    """Produit le tableau de bord complet depuis la feuille de route (et GitHub
    si fourni). Peut écrire `SUIVI.md` et/ou mettre à jour l'issue permanente."""
    roadmap = charger_roadmap(Path(racine) / FICHIER_ROADMAP)
    jour = aujourd_hui or date.today()
    choix_gh: list[ChoixCTO] = []
    hist_gh: list[Instantane] = []
    if gh is not None:
        ouvertes = gh.issues("open")
        fermees = gh.issues("closed")
        choix_gh = choix_cto_depuis_github(gh, ouvertes, fermees, depuis=roadmap.choix_cto_depuis)
        hist_gh = historique_depuis_github(gh)
    texte = rendre_tableau_de_bord(
        roadmap, jour,
        choix_supplementaires=choix_gh,
        historique_supplementaire=hist_gh,
    )
    if ecrire_fichier:
        (Path(racine) / FICHIER_SUIVI).write_text(texte, encoding="utf-8")
    if publier and gh is not None:
        publier_feuille_de_route(gh, texte)
    return texte
