"""Des morceaux de synthèse dont on connaît les vrais temps.

Les vrais temps sont calculés depuis la loi de tempo, jamais mesurés sur le
signal : chaque grosse caisse est rendue analytiquement, son attaque tombe à
la fraction d'échantillon près et son premier échantillon non nul est
`ceil(t * frequence)`. Un test fabrique ses morceaux dans son `tmp_path`,
jamais dans le dépôt.
"""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path

import numpy as np
import soundfile as sf

# Niveaux fixes des couches. Chaque couche est bornée par son niveau (la grosse
# caisse ne se chevauche jamais, le bruit est uniforme) : le pic du mélange
# est au plus leur somme, 0,84.
_NIVEAU_GROSSE_CAISSE = 0.6
_NIVEAU_BASSE = 0.12
_NIVEAU_NAPPE = 0.1
_NIVEAU_BRUIT = 0.02

_DUREE_MAX_COUP = 0.2
_PART_MAX_ECART = 0.6
_FONDU_COUP = 0.01
_CONSTANTE_ENVELOPPE = 0.06
_HAUTEUR_DEBUT = 150.0
_HAUTEUR_FIN = 50.0
_CONSTANTE_HAUTEUR = 0.03

_NOTES_BASSE = (0, 3, 5, 7, 3, 0, 10, 7)  # demi-tons au-dessus de 55 Hz
_TEMPS_PAR_NOTE = 4


@dataclass(frozen=True)
class Morceau:
    signal: np.ndarray  # (n, 2), float64, stéréo : la somme des couches
    frequence: int  # échantillons par seconde
    temps: np.ndarray  # les vrais temps, en secondes : là où chaque grosse caisse attaque
    grille: np.ndarray  # les mêmes temps sans le bruit de placement : la loi de tempo seule
    couches: dict[str, np.ndarray]  # chacune (n, 2), leur somme vaut `signal`


def _verifier(frequence, duree, decalage, tempo, tempo_final, bruit_placement_ms, graine):
    if frequence <= 0:
        raise ValueError(f"La fréquence doit être positive, reçu {frequence}.")
    if duree < 0:
        raise ValueError(f"La durée ne peut pas être négative, reçu {duree}.")
    if tempo <= 0:
        raise ValueError(f"Le tempo doit être positif, reçu {tempo}.")
    if tempo_final is not None and tempo_final <= 0:
        raise ValueError(f"Le tempo final doit être positif, reçu {tempo_final}.")
    if decalage < 0:
        raise ValueError(f"Le décalage ne peut pas être négatif, reçu {decalage}.")
    if bruit_placement_ms < 0:
        raise ValueError(f"Le bruit de placement ne peut pas être négatif, reçu {bruit_placement_ms}.")
    if graine < 0:
        raise ValueError(f"La graine ne peut pas être négative, reçu {graine}.")


def _grille(duree, decalage, tempo, tempo_final):
    """Les temps de la loi de tempo qui tombent avant `duree`."""
    etendue = duree - decalage
    if etendue <= 0:
        return np.zeros(0)
    if tempo_final is None:
        nombre = int(np.ceil(etendue * tempo / 60.0)) + 2
        k = np.arange(nombre, dtype=np.float64)
        t = decalage + k * 60.0 / tempo
    else:
        # φ(τ) = (tempo·τ + (tempo_final − tempo)·τ²/(2D)) / 60 vaut k :
        # a·τ² + b·τ − 60k = 0, résolu dans la forme stable de la racine.
        a = (tempo_final - tempo) / (2.0 * etendue)
        phase_finale = (tempo + (tempo_final - tempo) / 2.0) * etendue / 60.0
        k = np.arange(int(np.floor(phase_finale)) + 2, dtype=np.float64)
        discriminant = np.maximum(tempo * tempo + 240.0 * a * k, 0.0)
        tau = 120.0 * k / (tempo + np.sqrt(discriminant))
        t = decalage + tau
    return t[t < duree]


def _place(temps, bruit_placement_ms, graine, grille):
    if bruit_placement_ms <= 0 or temps.size == 0:
        return temps.copy()
    bruit = bruit_placement_ms / 1000.0
    if grille.size > 1 and bruit >= np.min(np.diff(grille)) / 2.0:
        raise ValueError(
            f"Le bruit de placement ({bruit_placement_ms} ms) dépasse la moitié du plus petit écart entre deux temps."
        )
    decalages = np.random.default_rng(graine).uniform(-bruit, bruit, size=temps.size)
    return np.maximum(temps + decalages, 0.0)


def _grosse_caisse(temps, n, frequence):
    couche = np.zeros((n, 2))
    if temps.size == 0 or n == 0:
        return couche
    longueur = _DUREE_MAX_COUP
    if temps.size > 1:
        longueur = min(longueur, _PART_MAX_ECART * float(np.min(np.diff(temps))))
    fondu = min(_FONDU_COUP, longueur / 4.0)
    for t in temps:
        debut = int(np.ceil(t * frequence))
        fin = min(debut + int(np.ceil(longueur * frequence)) + 1, n)
        if debut >= fin:
            continue
        tau = np.maximum(np.arange(debut, fin) / frequence - t, 0.0)
        phase = 2.0 * np.pi * (
            _HAUTEUR_FIN * tau
            + (_HAUTEUR_DEBUT - _HAUTEUR_FIN) * _CONSTANTE_HAUTEUR * (1.0 - np.exp(-tau / _CONSTANTE_HAUTEUR))
        )
        coup = np.cos(phase) * np.exp(-tau / _CONSTANTE_ENVELOPPE)
        reste = longueur - tau
        coup = np.where(
            reste <= 0.0,
            0.0,
            np.where(
                reste >= fondu,
                coup,
                coup * 0.5 * (1.0 + np.cos(np.pi * (1.0 - reste / fondu))),
            ),
        )
        couche[debut:fin, :] = (_NIVEAU_GROSSE_CAISSE * coup)[:, None]
    return couche


def _basse(grille, n, frequence):
    instants = np.arange(n) / frequence
    if grille.size:
        battement = np.maximum(np.searchsorted(grille, instants, side="right") - 1, 0)
    else:
        battement = np.zeros(n, dtype=np.int64)
    demi_tons = np.asarray(_NOTES_BASSE, dtype=np.float64)[(battement // _TEMPS_PAR_NOTE) % len(_NOTES_BASSE)]
    hauteur = 55.0 * 2.0 ** (demi_tons / 12.0)
    phase = 2.0 * np.pi * np.cumsum(hauteur) / frequence  # phase continue : pas de clic
    voix = _NIVEAU_BASSE * np.sin(phase)
    return np.stack([voix, voix], axis=1)


def _nappe(n, frequence):
    instants = np.arange(n) / frequence
    couche = np.zeros((n, 2))
    notes = (220.0, 277.18, 329.63)
    for cote, desaccord in enumerate((0.0, 0.7)):
        for i, note in enumerate(notes):
            hauteur = note * (1.0 + 0.002 * (i + 1)) + desaccord * (i + 1)
            lenteur = 0.07 + 0.03 * i + 0.01 * cote
            amplitude = 0.5 + 0.5 * np.sin(2.0 * np.pi * lenteur * instants + i + 2.0 * cote)
            couche[:, cote] += amplitude * np.sin(2.0 * np.pi * hauteur * instants + 0.9 * i)
    return _NIVEAU_NAPPE * couche / len(notes)


def _bruit(n, graine):
    rng = np.random.default_rng(graine)
    return _NIVEAU_BRUIT * rng.uniform(-1.0, 1.0, size=(n, 2))


def fabriquer(
    *,
    frequence: int = 48_000,
    duree: float = 30.0,
    decalage: float = 0.0,
    tempo: float = 120.0,
    tempo_final: float | None = None,
    bruit_placement_ms: float = 0.0,
    graine: int = 0,
) -> Morceau:
    """Un morceau de `duree` secondes dont les temps suivent la loi de tempo.

    Le premier temps tombe à `decalage`. À tempo constant, le temps k tombe à
    `decalage + k * 60 / tempo` ; sinon le tempo glisse linéairement de
    `tempo` à `tempo_final` entre `decalage` et `duree`.
    """
    _verifier(frequence, duree, decalage, tempo, tempo_final, bruit_placement_ms, graine)
    n = int(round(duree * frequence))
    grille = _grille(duree, decalage, tempo, tempo_final)
    temps = _place(grille, bruit_placement_ms, graine, grille)
    couches = {
        "grosse_caisse": _grosse_caisse(temps, n, frequence),
        "basse": _basse(grille, n, frequence),
        "nappe": _nappe(n, frequence),
        "bruit": _bruit(n, graine),
    }
    signal = np.zeros((n, 2))
    for couche in couches.values():
        signal = signal + couche
    return Morceau(signal=signal, frequence=frequence, temps=temps, grille=grille, couches=couches)


def ecrire(morceau: Morceau, dossier: Path, nom: str = "morceau.wav", sous_type: str = "PCM_16") -> Path:
    """Écrit le morceau en WAV dans `dossier` (créé au besoin) et rend son chemin."""
    dossier = Path(dossier)
    dossier.mkdir(parents=True, exist_ok=True)
    chemin = dossier / nom
    sf.write(chemin, morceau.signal, morceau.frequence, subtype=sous_type)
    return chemin
