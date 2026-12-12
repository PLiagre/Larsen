"""Un morceau déposé en couches : les pistes telles que le propriétaire les a téléchargées.

Un dossier qui porte un fichier `couches.txt` est un morceau en couches.
`couches.txt` range chaque fichier audio du dossier dans l'une des quatre
couches du jeu, ou l'écarte :

    # les pistes du morceau
    couche 1 : Tambours.wav Chant grave.wav
    couche 2 : Basse.wav
    couche 3 : Guitares.wav
    couche 4 : Choeurs.wav
    ecarte : Synthé.wav

La couche 1 est la base, qui joue toujours ; les trois autres entrent dans
l'ordre. La piste d'une couche est la somme de ses fichiers, et s'écrit sous
le nom que le jeu lit (`COUCHES`). Aucun séparateur n'intervient : les pistes
sont celles du dépôt, à l'échantillon près.

Un nom finit à son extension lue (`audio.EXTENSIONS`) : il peut porter des
espaces, sans guillemets. Une ligne vide, ou qui commence par `#`, ne compte
pas. Le temps se lit en échantillons, à la fréquence du dépôt.
"""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
import re

import numpy as np

from outils import audio
from outils.pistes import NOMS, Pistes
from outils.reglages import Reglages
from outils.tempo import Mesure, MorceauRefuse

FICHIER = "couches.txt"
# La piste de chaque couche, de la couche 1 à la couche 4 : les fichiers que le jeu lit.
COUCHES = ("percussions", "basse", "reste", "voix")

_CLE_COUCHE = re.compile(r"couche\s*(\d+)", re.IGNORECASE)
_CLE_ECARTE = re.compile(r"[eé]carte", re.IGNORECASE)
_EXTENSIONS = "|".join(re.escape(e) for e in audio.EXTENSIONS)
# Un nom : du premier caractère visible jusqu'à la première extension lue suivie d'un blanc ou de la fin.
_NOM = re.compile(rf"\s*(\S.*?(?:{_EXTENSIONS}))(?=\s|$)", re.IGNORECASE)


class CouchesRefusees(MorceauRefuse):
    """Un dépôt en couches que la découpe ne prend pas, avec sa raison."""


@dataclass(frozen=True)
class Rangement:
    couches: tuple[tuple[str, ...], ...]  # les fichiers de chaque couche, de la couche 1 à la couche 4
    ecartes: tuple[str, ...]

    def par_piste(self) -> dict[str, tuple[str, ...]]:
        return dict(zip(COUCHES, self.couches))


@dataclass(frozen=True)
class Assemblage:
    pistes: Pistes  # les quatre pistes, chacune de la forme du dépôt ; aucun calage à vérifier
    complete: int  # échantillons de silence ajoutés au fichier le plus court ; 0 quand tous ont la même longueur

    @property
    def somme(self) -> np.ndarray:
        """La somme des quatre pistes : le morceau dont le tempo se mesure."""
        return sum(self.pistes.pistes[nom] for nom in COUCHES)

    @property
    def canaux(self) -> int:
        x = self.pistes.pistes[COUCHES[0]]
        return 1 if x.ndim == 1 else x.shape[1]


@dataclass(frozen=True)
class PartMuette:
    muettes: int  # mesures entières où la couche reste sous `silence_dbfs`
    mesures: int  # mesures entières du morceau

    @property
    def part(self) -> float:
        return self.muettes / self.mesures if self.mesures else 0.0


def est_en_couches(dossier: Path | str) -> bool:
    return (Path(dossier) / FICHIER).is_file()


def _fichiers_audio(dossier: Path) -> set[str]:
    return {p.name for p in dossier.iterdir() if p.is_file() and p.suffix.lower() in audio.EXTENSIONS}


def _illisible(ligne: int, raison: str) -> CouchesRefusees:
    return CouchesRefusees(f"{FICHIER} est illisible, ligne {ligne} : {raison}")


def _noms(valeur: str, ligne: int) -> list[str]:
    noms, debut, texte = [], 0, valeur.rstrip()
    while debut < len(texte):
        m = _NOM.match(texte, debut)
        if m is None:
            raise _illisible(ligne, f"« {texte[debut:].strip()} » ne finit pas par une extension lue "
                                    f"({', '.join(audio.EXTENSIONS)})")
        noms.append(m.group(1))
        debut = m.end()
    return noms


def lire(dossier: Path | str) -> Rangement:
    """Le rangement de `couches.txt`. Lève `CouchesRefusees` quand il est illisible, qu'une couche
    n'a aucun fichier, ou que les fichiers audio du dossier n'y sont pas nommés chacun une fois."""
    dossier = Path(dossier)
    try:
        # utf-8-sig : le Bloc-notes de Windows peut ouvrir le fichier par une marque d'ordre des octets.
        texte = (dossier / FICHIER).read_text(encoding="utf-8-sig")
    except UnicodeDecodeError:
        raise CouchesRefusees(f"{FICHIER} est illisible : il n'est pas écrit en UTF-8") from None
    except OSError as e:
        raise CouchesRefusees(f"{FICHIER} ne se lit pas : {e.strerror}") from e

    couches: dict[int, tuple[int, list[str]]] = {}
    ecartes: list[str] = []
    for i, ligne in enumerate(texte.splitlines(), start=1):
        if not ligne.strip() or ligne.lstrip().startswith("#"):
            continue
        cle, deux_points, valeur = ligne.partition(":")
        if not deux_points:
            raise _illisible(i, f"« {ligne.strip()} » n'a pas de « : »")
        cle = cle.strip()
        noms = _noms(valeur, i)
        if m := _CLE_COUCHE.fullmatch(cle):
            k = int(m.group(1))
            if not 1 <= k <= len(COUCHES):
                raise _illisible(i, f"la couche {k} n'existe pas : le jeu en a {len(COUCHES)}")
            if k in couches:
                raise _illisible(i, f"la couche {k} est déjà donnée ligne {couches[k][0]}")
            couches[k] = (i, noms)
        elif _CLE_ECARTE.fullmatch(cle):
            ecartes += noms
        else:
            raise _illisible(i, f"« {cle} » n'est ni « couche 1 » à « couche {len(COUCHES)} », ni « ecarte »")
    for k in range(1, len(COUCHES) + 1):
        if k not in couches:
            raise CouchesRefusees(f"{FICHIER} est illisible : il n'a pas de ligne « couche {k} »")
    for k in range(1, len(COUCHES) + 1):
        ligne, noms = couches[k]
        if not noms:
            raise CouchesRefusees(f"la couche {k} n'a aucun fichier ({FICHIER}, ligne {ligne})")

    nommes = [nom for k in sorted(couches) for nom in couches[k][1]] + ecartes
    doubles = sorted({nom for nom in nommes if nommes.count(nom) > 1})
    if doubles:
        raise CouchesRefusees(f"un fichier est nommé plus d'une fois dans {FICHIER} : {', '.join(doubles)}")
    presents = _fichiers_audio(dossier)
    absents = [nom for nom in nommes if nom not in presents]
    if absents:
        raise CouchesRefusees(f"{FICHIER} nomme un fichier qui n'est pas dans le dossier : {', '.join(absents)}")
    oublies = sorted(presents - set(nommes))
    if oublies:
        raise CouchesRefusees(f"un fichier du dossier n'est rangé ni dans une couche ni sur la ligne « ecarte » "
                              f"de {FICHIER} : {', '.join(oublies)}")
    return Rangement(couches=tuple(tuple(couches[k][1]) for k in sorted(couches)), ecartes=tuple(ecartes))


def _tous_pareils(valeurs: dict[str, int], quoi: str, unite: str) -> None:
    if len(set(valeurs.values())) > 1:
        detail = ", ".join(f"{nom} {unite} {v}" for nom, v in valeurs.items())
        raise CouchesRefusees(f"les fichiers n'ont pas tous {quoi} : {detail}")


def assembler(dossier: Path | str, rangement: Rangement, reglages: Reglages) -> Assemblage:
    """Les quatre pistes du dépôt : la somme des fichiers de chaque couche.

    Lève `MorceauIllisible` pour un fichier qui ne se lit pas, et `CouchesRefusees` quand les
    fichiers n'ont pas tous la même fréquence ni les mêmes canaux, que leurs longueurs diffèrent
    de plus de `tolerance_longueur_ms`, ou qu'une couche est muette. En deçà de la tolérance, un
    fichier plus court est complété de silence à sa fin."""
    dossier = Path(dossier)
    lus = {nom: audio.lire(dossier / nom) for noms in rangement.couches for nom in noms}
    _tous_pareils({nom: f for nom, (_, f) in lus.items()}, "la même fréquence", "à")
    _tous_pareils({nom: x.shape[1] for nom, (x, _) in lus.items()}, "le même nombre de canaux", "en")
    frequence = next(iter(lus.values()))[1]

    longueurs = {nom: x.shape[0] for nom, (x, _) in lus.items()}
    long, court = max(longueurs, key=longueurs.get), min(longueurs, key=longueurs.get)
    n, ecart = longueurs[long], longueurs[long] - longueurs[court]
    # En échantillons : l'écart dépasse la tolérance quand 1 000 × écart > tolérance × fréquence.
    if 1000 * ecart > reglages.tolerance_longueur_ms * frequence:
        raise CouchesRefusees(
            f"les fichiers n'ont pas la même longueur : {long} fait {n / frequence:.3f} s, "
            f"{court} {longueurs[court] / frequence:.3f} s ; l'écart de {1000.0 * ecart / frequence:.1f} ms "
            f"dépasse la tolérance de {reglages.tolerance_longueur_ms:g} ms")

    seuil = 10.0 ** (reglages.silence_dbfs / 20.0)
    sommes = {}
    for k, (nom_piste, noms) in enumerate(rangement.par_piste().items(), start=1):
        somme = np.zeros((n, lus[noms[0]][0].shape[1]))
        for nom in noms:
            x = lus[nom][0]
            somme[:x.shape[0]] += x
        if float(np.max(np.abs(somme), initial=0.0)) <= seuil:
            raise CouchesRefusees(f"la couche {k} ({nom_piste}) est muette : "
                                  f"sa crête reste sous {reglages.silence_dbfs:g} dB")
        # Un dépôt mono rend des pistes mono, comme un morceau séparé.
        sommes[nom_piste] = somme[:, 0] if somme.shape[1] == 1 else somme
    return Assemblage(pistes=Pistes(frequence=int(frequence), pistes={nom: sommes[nom] for nom in NOMS}, calages=()),
                      complete=int(ecart))


def bornes_des_mesures(mesure: Mesure, temps_par_mesure: int) -> np.ndarray:
    """Le premier échantillon de chaque mesure entière, puis celui qui suit la dernière.

    Les mesures de `temps_par_mesure` temps partent du décalage de la carte ; le premier
    échantillon d'une mesure est le premier dont l'instant atteint son début. Une mesure
    est entière quand elle finit au plus tard avec le morceau."""
    duree_mesure = temps_par_mesure * mesure.periode
    nombre = int((mesure.duree - mesure.decalage) // duree_mesure) + 2
    bornes = np.ceil((mesure.decalage + np.arange(nombre) * duree_mesure) * mesure.frequence).astype(np.int64)
    return bornes[bornes <= mesure.echantillons]


def parts_muettes(pistes: Pistes, mesure: Mesure, reglages: Reglages) -> dict[str, PartMuette]:
    """Pour chaque couche, les mesures entières où sa crête reste sous `silence_dbfs` : une
    information sur le morceau, pas un refus."""
    if pistes.frequence != mesure.frequence:
        raise ValueError(f"les pistes sont à {pistes.frequence} par seconde, la mesure à {mesure.frequence}")
    bornes = bornes_des_mesures(mesure, reglages.temps_par_mesure)
    seuil = 10.0 ** (reglages.silence_dbfs / 20.0)
    parts = {}
    for nom in COUCHES:
        if bornes.size < 2:
            parts[nom] = PartMuette(muettes=0, mesures=0)
            continue
        x = np.abs(pistes.pistes[nom])
        crete = x.max(axis=1) if x.ndim == 2 else x
        cretes = np.maximum.reduceat(crete[:bornes[-1]], bornes[:-1])
        parts[nom] = PartMuette(muettes=int(np.count_nonzero(cretes <= seuil)), mesures=int(cretes.size))
    return parts
