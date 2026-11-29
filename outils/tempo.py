"""La mesure des temps d'un morceau : son tempo, la place de ses temps, sa dérive.

Le temps se lit en échantillons du morceau, à sa fréquence : aucune horloge
du système n'entre dans la mesure. Tout se fait sur le mélange mono.

1. Le flux spectral (trames de 1 024 échantillons, pas de 256) donne le tempo
   grossier : le plus haut pic de son autocorrélation dans l'octave
   [tempo_min, tempo_max[ des réglages. Une octave n'a qu'une lecture.
2. Le peigne de ce tempo, posé sur chaque bloc de huit temps, désigne le bloc
   le plus net : son premier temps est l'ancre.
3. Depuis l'ancre, chaque temps est prévu à une période du précédent, en
   avant puis en arrière, et cherché autour de cet instant sur une fonction
   d'attaque fine : la hausse du logarithme de l'énergie, au pas de 32
   échantillons, affinée par interpolation parabolique. La période suit les
   écarts mesurés : un tempo qui glisse reste suivi, et sa dérive se mesure.
4. Une régression sur les temps vus donne le tempo et le premier temps. Un
   temps isolé, qui s'écarte de plus que le seuil de dérive de la droite
   robuste de ses voisins, est un accident de détection : il est écarté, puis
   la régression refaite.
5. La dérive est, sur chaque fenêtre de `fenetre_derive_temps` temps
   consécutifs, l'écart médian des temps vus à la grille ; la plus grande en
   valeur absolue, en millisecondes. Au-delà du seuil, le morceau est refusé.
"""

from __future__ import annotations

from collections import deque
from dataclasses import dataclass
import math

import numpy as np

from outils.reglages import Reglages, charger

_TRAME_GROSSE = 1024
_PAS_GROS = 256
_TRAME_FINE = 256
_PAS_FIN = 32
_TEMPS_PAR_BLOC = 8
# Les trames analysées ensemble par le flux spectral : la mémoire reste bornée
# quelle que soit la durée du morceau.
_PAQUET = 2048
# La part de chaque nouvel écart mesuré dans la période suivie.
_SUIVI = 0.1
# Les temps vus récents dont la force médiane sert de référence.
_MEMOIRE_FORCE = 16
# L'énergie d'une trame ne descend pas sous -100 dB par échantillon : le
# logarithme d'un silence reste fini.
_PLANCHER = 1e-10


class MorceauRefuse(Exception):
    """Un morceau sur lequel on ne cale pas un jeu, avec sa raison."""

    def __init__(self, raison: str, *, derive_ms: float | None = None, instant: float | None = None):
        super().__init__(raison)
        self.raison = raison
        self.derive_ms = derive_ms
        self.instant = instant


@dataclass(frozen=True)
class Mesure:
    frequence: int
    echantillons: int
    tempo: float  # battements par minute, tiré de la régression
    premier_temps: float  # secondes : l'instant du temps d'indice 0 de la grille suivie
    decalage: float  # secondes : le premier temps de la grille au moins égal à 0, celui de la carte
    instants: np.ndarray  # secondes : chaque temps suivi, NaN quand il n'a pas été vu
    vus: np.ndarray  # booléens : le temps a été vu
    ecartes: np.ndarray  # booléens : vu, mais écarté de la régression comme isolé
    derive_ms: float
    instant_derive: float  # secondes : le milieu de la fenêtre où la dérive culmine
    seuil_derive_ms: float

    @property
    def duree(self) -> float:
        return self.echantillons / self.frequence

    @property
    def periode(self) -> float:
        return 60.0 / self.tempo

    @property
    def refus(self) -> str | None:
        """La raison du refus, ou None quand le morceau est accepté."""
        if self.derive_ms > self.seuil_derive_ms:
            return (f"le tempo flotte : la dérive atteint {self.derive_ms:.1f} ms vers {self.instant_derive:.1f} s, "
                    f"au-delà du seuil de {self.seuil_derive_ms:g} ms")
        return None

    def verifier(self) -> None:
        """Lève `MorceauRefuse` si la dérive dépasse le seuil."""
        raison = self.refus
        if raison:
            raise MorceauRefuse(raison, derive_ms=self.derive_ms, instant=self.instant_derive)


def _mono(signal: np.ndarray) -> np.ndarray:
    x = np.asarray(signal, dtype=np.float64)
    if x.ndim == 1:
        return x
    if x.ndim == 2:
        return x.mean(axis=1)
    raise ValueError(f"un morceau est un tableau (échantillons) ou (échantillons, canaux), reçu la forme {x.shape}")


def _flux(mono: np.ndarray) -> np.ndarray:
    """Le flux spectral : la hausse du spectre compressé d'une trame à la suivante.

    La trame j est centrée sur l'échantillon j × _PAS_GROS du morceau."""
    moitie = _TRAME_GROSSE // 2
    x = np.concatenate([np.zeros(moitie), mono, np.zeros(_TRAME_GROSSE)])
    nombre = (x.size - _TRAME_GROSSE) // _PAS_GROS + 1
    fenetre = np.hanning(_TRAME_GROSSE)
    flux = np.zeros(nombre)
    precedent = None
    for debut in range(0, nombre, _PAQUET):
        indices = np.arange(debut, min(nombre, debut + _PAQUET))[:, None] * _PAS_GROS + np.arange(_TRAME_GROSSE)
        spectres = np.log1p(100.0 * np.abs(np.fft.rfft(x[indices] * fenetre, axis=1)))
        if precedent is None:
            precedent = spectres[:1]
        suite = np.vstack([precedent, spectres])
        flux[debut:debut + spectres.shape[0]] = np.maximum(np.diff(suite, axis=0), 0.0).sum(axis=1)
        precedent = spectres[-1:]
    return flux


def _periode_grossiere(flux: np.ndarray, trames_par_seconde: float, r: Reglages) -> float:
    """La période, en trames, du plus haut pic d'autocorrélation dans l'octave des réglages."""
    f = flux - flux.mean()
    m = f.size
    plus_court = math.floor(60.0 * trames_par_seconde / r.tempo_max) + 1
    plus_long = math.floor(60.0 * trames_par_seconde / r.tempo_min)
    if plus_long + 1 >= m // 2:
        raise MorceauRefuse(f"le morceau est trop court pour y trouver un tempo : {m / trames_par_seconde:.1f} s")
    taille = 1 << (2 * m - 1).bit_length()
    spectre = np.fft.rfft(f, taille)
    auto = np.fft.irfft(spectre * np.conj(spectre), taille)[:m] / (m - np.arange(m))
    l = plus_court + int(np.argmax(auto[plus_court:plus_long + 1]))
    a, b, c = auto[l - 1], auto[l], auto[l + 1]
    courbure = a - 2 * b + c
    decal = 0.5 * (a - c) / courbure if courbure < 0 else 0.0
    return l + float(np.clip(decal, -0.5, 0.5))


def _ancre(flux: np.ndarray, periode: float) -> int:
    """La trame du premier temps du bloc de huit temps que le peigne trouve le plus net."""
    # Un pic du flux s'étale sur une trame voisine : le peigne tolère un pas d'écart.
    lisse = np.maximum(flux, np.maximum(np.roll(flux, 1), np.roll(flux, -1)))
    phases = np.arange(int(math.ceil(periode)))
    dents = periode * np.arange(_TEMPS_PAR_BLOC)
    meilleur, ancre = -1.0, 0
    debut = 0.0
    while debut + periode * _TEMPS_PAR_BLOC < flux.size or debut == 0.0:
        positions = np.rint(debut + phases[:, None] + dents[None, :]).astype(np.int64)
        scores = lisse[np.clip(positions, 0, flux.size - 1)].sum(axis=1)
        p = int(np.argmax(scores))
        if scores[p] > meilleur:
            meilleur, ancre = float(scores[p]), int(positions[p, 0])
        debut += periode * _TEMPS_PAR_BLOC
    return ancre


class _Attaques:
    """La fonction d'attaque fine : la hausse du logarithme de l'énergie d'une trame
    causale de 256 échantillons, d'un pas de 32 au suivant."""

    def __init__(self, mono: np.ndarray, frequence: int):
        x = np.concatenate([np.zeros(_TRAME_FINE), mono])
        cumul = np.concatenate([[0.0], np.cumsum(x * x)])
        fins = np.arange(_TRAME_FINE, x.size + 1, _PAS_FIN)
        energie = np.maximum(cumul[fins] - cumul[fins - _TRAME_FINE], _PLANCHER * _TRAME_FINE)
        log = np.log(energie)
        self.hausse = np.maximum(np.diff(log, prepend=log[0]), 0.0)
        self.frequence = frequence
        # La valeur j juge les échantillons arrivés entre deux fins de trame : elle
        # est datée au milieu de ce pas, en échantillons du morceau.
        self._origine = -_PAS_FIN / 2.0

    def instant(self, j: float) -> float:
        return (j * _PAS_FIN + self._origine) / self.frequence

    def indice(self, instant: float) -> float:
        return (instant * self.frequence - self._origine) / _PAS_FIN

    def chercher(self, centre: float, demi: float) -> tuple[float, float] | None:
        """(instant, force) de la plus forte attaque à `demi` secondes de `centre`."""
        i0 = max(int(math.ceil(self.indice(centre - demi))), 0)
        i1 = min(int(math.floor(self.indice(centre + demi))), self.hausse.size - 1)
        if i1 < i0:
            return None
        j = i0 + int(np.argmax(self.hausse[i0:i1 + 1]))
        decal = 0.0
        if 0 < j < self.hausse.size - 1:
            a, b, c = self.hausse[j - 1], self.hausse[j], self.hausse[j + 1]
            courbure = a - 2 * b + c
            if courbure < 0:
                decal = float(np.clip(0.5 * (a - c) / courbure, -0.5, 0.5))
        return self.instant(j + decal), float(self.hausse[j])


def _suivre(attaques: _Attaques, ancre: float, force_ancre: float, periode: float, sens: int,
            duree: float, r: Reglages) -> list[tuple[float, bool]]:
    """Les temps qui suivent l'ancre dans le sens donné : (instant, vu), dans l'ordre du parcours."""
    temps: list[tuple[float, bool]] = []
    forces = deque([force_ancre], maxlen=_MEMOIRE_FORCE)
    precedent, precedent_vu = ancre, True
    while True:
        demi = r.fenetre_recherche * periode
        prevu = precedent + sens * periode
        if prevu >= duree or prevu < -demi:
            return temps
        trouve = attaques.chercher(prevu, demi)
        vu = trouve is not None and trouve[1] > 0 and trouve[1] >= r.force_min * float(np.median(forces))
        if vu:
            instant = trouve[0]
            forces.append(trouve[1])
            if precedent_vu:
                periode += _SUIVI * (abs(instant - precedent) - periode)
        else:
            instant = prevu
        temps.append((instant, vu))
        precedent, precedent_vu = instant, vu


def _ecart_a_la_tendance(k: np.ndarray, valeurs: np.ndarray, largeur: int) -> np.ndarray:
    """Pour chaque temps, l'écart de sa valeur à la droite de Theil-Sen de ses
    voisins (ceux à moins d'une demi-largeur, lui exclu). Une dérive lisse suit
    cette droite ; un accident isolé s'en écarte, sans la tirer à lui."""
    demi = largeur // 2
    ecarts = np.zeros(k.size)
    for i in range(k.size):
        g = np.searchsorted(k, k[i] - demi, side="left")
        d = np.searchsorted(k, k[i] + demi, side="right")
        voisins = np.r_[g:i, i + 1:d]
        if voisins.size < 2:
            continue
        kv, vv = k[voisins], valeurs[voisins]
        a, b = np.triu_indices(kv.size, 1)
        pente = float(np.median((vv[b] - vv[a]) / (kv[b] - kv[a])))
        origine = float(np.median(vv - pente * kv))
        ecarts[i] = valeurs[i] - (origine + pente * k[i])
    return ecarts


def mesurer(signal: np.ndarray, frequence: int, reglages: Reglages | None = None) -> Mesure:
    """Mesure le tempo, les temps et la dérive d'un morceau.

    Lève `MorceauRefuse` quand rien ne peut être mesuré : un morceau vide,
    muet, trop court, ou où trop peu de temps sont vus. Un morceau mesuré dont
    la dérive dépasse le seuil est rendu : `Mesure.refus` le dit, et
    `Mesure.verifier` le refuse."""
    r = reglages or charger()
    if frequence <= 0:
        raise ValueError(f"la fréquence doit être positive, reçu {frequence}")
    mono = _mono(signal)
    if mono.size == 0:
        raise MorceauRefuse("le morceau est vide : aucun échantillon")
    crete = float(np.max(np.abs(mono)))
    if crete <= 10.0 ** (r.silence_dbfs / 20.0):
        raise MorceauRefuse(f"le morceau est muet : sa crête reste sous {r.silence_dbfs:g} dB")
    duree = mono.size / frequence

    flux = _flux(mono)
    trames_par_seconde = frequence / _PAS_GROS
    periode = _periode_grossiere(flux, trames_par_seconde, r) / trames_par_seconde
    attaques = _Attaques(mono, frequence)
    depart = _ancre(flux, periode * trames_par_seconde) / trames_par_seconde
    trouve = attaques.chercher(depart, r.fenetre_recherche * periode)
    if trouve is None or trouve[1] <= 0:
        raise MorceauRefuse("aucune attaque n'a été trouvée : le morceau n'a pas de temps à suivre")
    ancre, force = trouve

    arriere = _suivre(attaques, ancre, force, periode, -1, duree, r)
    avant = _suivre(attaques, ancre, force, periode, +1, duree, r)
    suivis = arriere[::-1] + [(ancre, True)] + avant
    # Les temps non vus au bord du morceau ne disent rien : la grille les prolonge.
    premier = next(i for i, (_, vu) in enumerate(suivis) if vu)
    dernier = len(suivis) - next(i for i, (_, vu) in enumerate(reversed(suivis)) if vu)
    suivis = suivis[premier:dernier]
    instants = np.array([t for t, _ in suivis])
    vus = np.array([vu for _, vu in suivis])
    instants[~vus] = np.nan
    k = np.arange(instants.size)

    seuil = r.seuil_derive_ms / 1000.0
    k_vus, t_vus = k[vus], instants[vus]
    if k_vus.size < r.temps_min:
        raise MorceauRefuse(f"trop peu de temps vus : {k_vus.size}, il en faut {r.temps_min}")
    pente, origine = np.polyfit(k_vus, t_vus, 1)
    residus = t_vus - (origine + pente * k_vus)
    isoles = np.abs(_ecart_a_la_tendance(k_vus, residus, r.fenetre_derive_temps)) > seuil
    gardes = ~isoles
    if np.count_nonzero(gardes) < r.temps_min:
        raise MorceauRefuse(f"trop peu de temps réguliers : {np.count_nonzero(gardes)}, il en faut {r.temps_min}")
    pente, origine = np.polyfit(k_vus[gardes], t_vus[gardes], 1)
    if pente <= 0:
        raise MorceauRefuse("les temps trouvés ne vont pas en avançant : aucun tempo ne se lit")
    ecartes = np.zeros(instants.size, dtype=bool)
    ecartes[k_vus[isoles]] = True
    # Au bord, un temps écarté n'est souvent que le début du son, pris pour une
    # attaque : la grille commence et finit sur des temps gardés.
    gardes_k = k_vus[gardes]
    premier, dernier = int(gardes_k[0]), int(gardes_k[-1]) + 1
    instants, vus, ecartes = instants[premier:dernier], vus[premier:dernier], ecartes[premier:dernier]
    origine += premier * pente
    k = np.arange(instants.size)
    k_vus, t_vus = k[vus], instants[vus]
    gardes = ~ecartes[vus]

    k_ok, t_ok = k_vus[gardes], t_vus[gardes]
    residus = t_ok - (origine + pente * k_ok)
    n = r.fenetre_derive_temps
    derive, milieu = 0.0, (instants.size - 1) / 2.0
    for debut in range(max(instants.size - n, 0) + 1):
        dans = (k_ok >= debut) & (k_ok < debut + n)
        if np.count_nonzero(dans) * 2 < min(n, instants.size):
            continue
        ecart = abs(float(np.median(residus[dans])))
        if ecart > derive:
            derive, milieu = ecart, debut + (min(n, instants.size) - 1) / 2.0

    tolerance = r.tolerance_debut_ms / 1000.0
    avant_debut = math.floor((origine + tolerance) / pente)
    decalage = max(float(origine - avant_debut * pente), 0.0) + 0.0
    return Mesure(
        frequence=int(frequence),
        echantillons=int(mono.size),
        tempo=60.0 / float(pente),
        premier_temps=float(origine),
        decalage=decalage,
        instants=instants,
        vus=vus,
        ecartes=ecartes,
        derive_ms=derive * 1000.0,
        instant_derive=float(origine + pente * milieu),
        seuil_derive_ms=r.seuil_derive_ms,
    )
