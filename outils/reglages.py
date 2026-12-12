"""Les réglages de la découpe d'un morceau, lus dans `outils/reglages.toml`.

Chaque chiffre de la mesure et du refus vit dans cette donnée, pas dans le
code. Une clé inconnue, une clé manquante, un type ou un domaine faux sont
refusés avec leur raison : un réglage n'est jamais corrigé en silence.
"""

from __future__ import annotations

from dataclasses import dataclass, fields
from pathlib import Path
import tomllib

CHEMIN = Path(__file__).with_name("reglages.toml")


class ReglagesRefuses(ValueError):
    """Le fichier de réglages est illisible ou faux."""


@dataclass(frozen=True)
class Reglages:
    tempo_min: float
    tempo_max: float
    seuil_derive_ms: float
    fenetre_derive_temps: int
    temps_min: int
    fenetre_recherche: float
    force_min: float
    silence_dbfs: float
    tolerance_debut_ms: float
    modele_separation: str
    calage_portee_ms: float
    calage_extrait_s: float
    tolerance_longueur_ms: float
    temps_par_mesure: int


_ENTIERS = {"fenetre_derive_temps", "temps_min", "temps_par_mesure"}
_TEXTES = {"modele_separation"}


def _valeur(nom: str, valeur: object) -> float | int | str:
    if nom in _TEXTES:
        if not isinstance(valeur, str) or not valeur.strip():
            raise ReglagesRefuses(f"« {nom} » doit être un texte non vide, reçu {valeur!r}")
        return valeur
    # Un booléen est un entier pour Python : il n'est pas un chiffre de réglage.
    if isinstance(valeur, bool) or not isinstance(valeur, (int, float)):
        raise ReglagesRefuses(f"« {nom} » doit être un nombre, reçu {valeur!r}")
    if nom in _ENTIERS:
        if not isinstance(valeur, int):
            raise ReglagesRefuses(f"« {nom} » doit être un entier, reçu {valeur!r}")
        return valeur
    return float(valeur)


def _verifier(r: Reglages) -> None:
    if not 0 < r.tempo_min < r.tempo_max <= 2 * r.tempo_min:
        raise ReglagesRefuses(
            f"le tempo se cherche dans une octave au plus : il faut 0 < tempo_min < tempo_max ≤ 2 × tempo_min, "
            f"reçu [{r.tempo_min:g}, {r.tempo_max:g}[")
    if r.seuil_derive_ms <= 0:
        raise ReglagesRefuses(f"seuil_derive_ms doit être positif, reçu {r.seuil_derive_ms:g}")
    if r.fenetre_derive_temps < 2:
        raise ReglagesRefuses(f"fenetre_derive_temps doit valoir au moins 2, reçu {r.fenetre_derive_temps}")
    if r.temps_min < r.fenetre_derive_temps:
        raise ReglagesRefuses(
            f"temps_min ({r.temps_min}) doit couvrir au moins une fenêtre de dérive ({r.fenetre_derive_temps})")
    # Au-delà d'un quart de temps, la recherche atteindrait la double croche voisine.
    if not 0 < r.fenetre_recherche < 0.25:
        raise ReglagesRefuses(f"fenetre_recherche doit être dans ]0, 0.25[, reçu {r.fenetre_recherche:g}")
    if not 0 <= r.force_min < 1:
        raise ReglagesRefuses(f"force_min doit être dans [0, 1[, reçu {r.force_min:g}")
    if r.silence_dbfs >= 0:
        raise ReglagesRefuses(f"silence_dbfs doit être négatif, reçu {r.silence_dbfs:g}")
    if r.tolerance_debut_ms < 0:
        raise ReglagesRefuses(f"tolerance_debut_ms ne peut pas être négative, reçu {r.tolerance_debut_ms:g}")
    if r.calage_portee_ms <= 0:
        raise ReglagesRefuses(f"calage_portee_ms doit être positive, reçu {r.calage_portee_ms:g}")
    # Un extrait doit contenir toute la portée de part et d'autre de son centre.
    if r.calage_extrait_s * 1000 <= 2 * r.calage_portee_ms:
        raise ReglagesRefuses(
            f"calage_extrait_s ({r.calage_extrait_s:g} s) doit dépasser deux fois calage_portee_ms "
            f"({r.calage_portee_ms:g} ms)")
    if r.tolerance_longueur_ms < 0:
        raise ReglagesRefuses(f"tolerance_longueur_ms ne peut pas être négative, reçu {r.tolerance_longueur_ms:g}")
    if r.temps_par_mesure < 1:
        raise ReglagesRefuses(f"temps_par_mesure doit valoir au moins 1, reçu {r.temps_par_mesure}")


def charger(chemin: Path | str = CHEMIN) -> Reglages:
    """Les réglages lus dans `chemin`, vérifiés."""
    try:
        with open(chemin, "rb") as f:
            doc = tomllib.load(f)
    except OSError as e:
        raise ReglagesRefuses(f"réglages introuvables : {chemin} ({e.strerror})") from e
    except tomllib.TOMLDecodeError as e:
        raise ReglagesRefuses(f"réglages illisibles : {chemin} ({e})") from e
    attendues = [f.name for f in fields(Reglages)]
    inconnues = sorted(set(doc) - set(attendues))
    if inconnues:
        raise ReglagesRefuses(f"clé inconnue dans {chemin} : {', '.join(inconnues)}")
    manquantes = [nom for nom in attendues if nom not in doc]
    if manquantes:
        raise ReglagesRefuses(f"clé manquante dans {chemin} : {', '.join(manquantes)}")
    reglages = Reglages(**{nom: _valeur(nom, doc[nom]) for nom in attendues})
    _verifier(reglages)
    return reglages
