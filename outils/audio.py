"""Lire un morceau et écrire une piste, par soundfile.

Un morceau se lit tel quel : sa fréquence, ses canaux, chacun de ses
échantillons, en flottants. Un fichier qui n'est qu'un pointeur LFS (le
contenu n'a pas été tiré) est refusé avec la consigne qui le tire.
"""

from __future__ import annotations

from pathlib import Path

import numpy as np
import soundfile as sf

# Les formats qu'un morceau déposé peut prendre ; tous passent en LFS (.gitattributes).
EXTENSIONS = (".wav", ".flac", ".ogg", ".mp3")
_POINTEUR_LFS = b"version https://git-lfs.github.com/spec/v1"


class MorceauIllisible(Exception):
    """Un fichier qui ne se lit pas comme un morceau, avec sa raison."""


def lire(chemin: Path | str) -> tuple[np.ndarray, int]:
    """(signal de forme (échantillons, canaux) en float64, fréquence)."""
    chemin = Path(chemin)
    try:
        with open(chemin, "rb") as f:
            tete = f.read(len(_POINTEUR_LFS))
    except OSError as e:
        raise MorceauIllisible(f"{chemin} : introuvable ou illisible ({e.strerror})") from e
    if tete == _POINTEUR_LFS:
        raise MorceauIllisible(f"{chemin} n'est qu'un pointeur LFS : son contenu n'a pas été tiré. "
                               f"Lance `git lfs pull --include \"{chemin.as_posix()}\"`, puis recommence.")
    try:
        signal, frequence = sf.read(chemin, dtype="float64", always_2d=True)
    except (sf.SoundFileError, RuntimeError, TypeError) as e:
        raise MorceauIllisible(f"{chemin} ne se lit pas comme un morceau : {e}") from e
    return signal, int(frequence)


def ecrire(chemin: Path | str, signal: np.ndarray, frequence: int, sous_type: str) -> Path:
    """Écrit `signal` en WAV au sous-type donné (`PCM_16`, `FLOAT`), et rend son chemin."""
    chemin = Path(chemin)
    chemin.parent.mkdir(parents=True, exist_ok=True)
    sf.write(chemin, signal, frequence, subtype=sous_type, format="WAV")
    return chemin
