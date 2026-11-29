"""Les quatre pistes d'un morceau : percussions, basse, voix et le reste, calées sur l'original.

Un séparateur annonce sa fréquence et son nombre de canaux de travail, et
rend les quatre pistes d'un signal qu'il reçoit dans ce format. L'outil fait
le reste :

- il passe le morceau à la fréquence du séparateur par `resample_poly`, dont
  le filtre est centré : aucun retard n'entre ;
- il ramène chaque piste à la fréquence et aux canaux de l'original (un
  morceau mono rend des pistes mono), puis la coupe ou la complète de
  silence à la longueur exacte de l'original ;
- il vérifie le calage : la somme des pistes, intercorrélée avec
  l'original, doit culminer au décalage 0 sur chaque extrait regardé. Sinon
  la séparation est refusée, avec le décalage trouvé.

Le séparateur du jeu est Demucs (licence MIT), sur processeur, sans carte
graphique. torch et demucs ne s'importent qu'à sa construction : le reste
de l'outil, la mesure du tempo et la carte, s'en passe.
"""

from __future__ import annotations

from dataclasses import dataclass
import math
from pathlib import Path
from typing import Protocol

import numpy as np
from scipy.signal import correlate, resample_poly

from outils import audio
from outils.reglages import Reglages, charger
from outils.tempo import MorceauRefuse

NOMS = ("percussions", "basse", "voix", "reste")
INSTALLATION = "py -m pip install -r outils/requirements-separation.txt (python3 sous Linux)"


class SeparateurAbsent(Exception):
    """Le séparateur ne peut pas être construit : torch, demucs ou son modèle manquent."""


class Separateur(Protocol):
    frequence: int  # échantillons par seconde du signal qu'il reçoit et rend
    canaux: int  # canaux du signal qu'il reçoit et rend

    def separer(self, signal: np.ndarray) -> dict[str, np.ndarray]:
        """Les quatre pistes de `signal` (échantillons, canaux), nommées par `NOMS`."""
        ...


@dataclass(frozen=True)
class Calage:
    instant: float  # secondes : le milieu de l'extrait regardé
    decalage: int  # échantillons ; positif quand les pistes sont en retard sur l'original


@dataclass(frozen=True)
class Pistes:
    frequence: int
    pistes: dict[str, np.ndarray]  # dans l'ordre de `NOMS`, chacune de la forme de l'original
    calages: tuple[Calage, ...]

    @property
    def sous_type(self) -> str:
        """`PCM_16` ; `FLOAT` pour les quatre dès qu'une piste dépasse la pleine échelle."""
        crete = max(float(np.max(np.abs(p), initial=0.0)) for p in self.pistes.values())
        return "FLOAT" if crete > 1.0 else "PCM_16"


def _canaux(x: np.ndarray, canaux: int) -> np.ndarray:
    """`x` (échantillons, c) ramené à `canaux` canaux : un mono se double, un stéréo se moyenne."""
    if x.shape[1] == canaux:
        return x
    if x.shape[1] == 1:
        return np.repeat(x, canaux, axis=1)
    if canaux == 1:
        return x.mean(axis=1, keepdims=True)
    raise ValueError(f"impossible de passer de {x.shape[1]} canaux à {canaux}")


def _reechantillonner(x: np.ndarray, depuis: int, vers: int) -> np.ndarray:
    if depuis == vers:
        return x
    pgcd = math.gcd(depuis, vers)
    return resample_poly(x, vers // pgcd, depuis // pgcd, axis=0)


def _a_la_longueur(x: np.ndarray, n: int) -> np.ndarray:
    if x.shape[0] >= n:
        return x[:n]
    return np.vstack([x, np.zeros((n - x.shape[0], x.shape[1]))])


def decalages(original: np.ndarray, somme: np.ndarray, frequence: int, reglages: Reglages) -> tuple[Calage, ...]:
    """Le décalage où l'intercorrélation de `somme` avec `original` culmine, sur des
    extraits du début, du milieu et de la fin. Un extrait muet ne dit rien et
    n'est pas rendu."""
    a_mono = original.mean(axis=1) if original.ndim == 2 else original
    b_mono = somme.mean(axis=1) if somme.ndim == 2 else somme
    n = a_mono.size
    longueur = min(n, int(round(reglages.calage_extrait_s * frequence)))
    portee = min(int(round(reglages.calage_portee_ms * frequence / 1000.0)), longueur - 1)
    calages = []
    for debut in sorted({0, (n - longueur) // 2, n - longueur}):
        a, b = a_mono[debut:debut + longueur], b_mono[debut:debut + longueur]
        if not np.any(a) or not np.any(b):
            continue
        # L'indice j de la corrélation complète est le décalage j - (longueur - 1) de b sur a.
        c = correlate(b, a, mode="full", method="fft")
        centre = longueur - 1
        fenetre = c[centre - portee:centre + portee + 1]
        calages.append(Calage(instant=(debut + longueur / 2) / frequence,
                              decalage=int(np.argmax(fenetre)) - portee))
    return tuple(calages)


def separer(signal: np.ndarray, frequence: int, separateur: Separateur,
            reglages: Reglages | None = None) -> Pistes:
    """Les quatre pistes de `signal`, à sa fréquence, sa longueur et ses canaux.

    Lève `MorceauRefuse` quand le morceau est vide, ou quand les pistes ne sont
    pas calées sur lui."""
    r = reglages or charger()
    x = np.asarray(signal, dtype=np.float64)
    mono = x.ndim == 1
    original = x[:, None] if mono else x
    if original.ndim != 2 or original.shape[1] not in (1, 2):
        raise ValueError(f"la découpe lit un morceau mono ou stéréo, reçu la forme {x.shape}")
    n, canaux = original.shape
    if n == 0:
        raise MorceauRefuse("le morceau est vide : aucun échantillon")

    entree = _reechantillonner(_canaux(original, separateur.canaux), frequence, separateur.frequence)
    sorties = separateur.separer(np.ascontiguousarray(entree, dtype=np.float32))
    if set(sorties) != set(NOMS):
        raise ValueError(f"le séparateur rend {sorted(sorties)}, la découpe attend {list(NOMS)}")
    pistes = {}
    for nom in NOMS:
        p = np.asarray(sorties[nom], dtype=np.float64)
        if p.ndim != 2 or p.shape[1] != separateur.canaux:
            raise ValueError(f"la piste {nom} a la forme {p.shape}, le séparateur annonce {separateur.canaux} canaux")
        p = _a_la_longueur(_canaux(_reechantillonner(p, separateur.frequence, frequence), canaux), n)
        pistes[nom] = p[:, 0] if mono else p

    somme = sum(pistes.values())
    calages = decalages(x, somme, frequence, r)
    if not calages:
        raise MorceauRefuse("le calage des pistes ne peut pas se vérifier : l'original ou leur somme est muet")
    for c in calages:
        if c.decalage != 0:
            raise MorceauRefuse(
                f"les pistes ne sont pas calées sur l'original : leur somme culmine à {c.decalage} échantillons "
                f"({1000.0 * c.decalage / frequence:.2f} ms) vers {c.instant:.1f} s, au lieu de 0")
    return Pistes(frequence=int(frequence), pistes=pistes, calages=calages)


def ecrire(pistes: Pistes, dossier: Path | str) -> dict[str, Path]:
    """Écrit les quatre pistes en WAV dans `dossier`, `<nom>.wav`, toutes au même sous-type."""
    sous_type = pistes.sous_type
    return {nom: audio.ecrire(Path(dossier) / f"{nom}.wav", p, pistes.frequence, sous_type)
            for nom, p in pistes.pistes.items()}


class Demucs:
    """Le séparateur Demucs, sur processeur. Ses sources portent les noms de la découpe."""

    SOURCES = {"drums": "percussions", "bass": "basse", "vocals": "voix", "other": "reste"}

    def __init__(self, modele: str | None = None):
        modele = modele or charger().modele_separation
        try:
            import torch
            from demucs.apply import apply_model
            from demucs.pretrained import get_model
        except ImportError as e:
            raise SeparateurAbsent(f"la séparation demande torch et demucs ({e.name} manque) : {INSTALLATION}") from e
        try:
            self._modele = get_model(modele)
        except Exception as e:  # le modèle se télécharge une fois : réseau, nom inconnu, cache abîmé
            raise SeparateurAbsent(f"le modèle {modele} de Demucs ne se charge pas : {e}") from e
        self._modele.eval()
        if set(self._modele.sources) != set(self.SOURCES):
            raise SeparateurAbsent(f"le modèle {modele} rend {list(self._modele.sources)}, "
                                   f"la découpe attend {sorted(self.SOURCES)}")
        self._torch, self._appliquer = torch, apply_model
        self.modele = modele
        self.frequence = int(self._modele.samplerate)
        self.canaux = int(self._modele.audio_channels)

    def separer(self, signal: np.ndarray) -> dict[str, np.ndarray]:
        torch = self._torch
        wav = torch.from_numpy(np.ascontiguousarray(signal.T, dtype=np.float32))
        # Demucs attend un mélange d'écart type unité ; la mise à l'échelle se défait après.
        ecart = float(wav.mean(0).std()) if wav.shape[1] > 1 else 0.0
        ecart = ecart if math.isfinite(ecart) and ecart > 0 else 1.0
        with torch.no_grad():
            sources = self._appliquer(self._modele, (wav / ecart)[None], device="cpu", progress=False)[0] * ecart
        return {self.SOURCES[nom]: sources[i].numpy().T for i, nom in enumerate(self._modele.sources)}
