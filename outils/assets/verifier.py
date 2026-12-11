"""Vérification déterministe globale des assets du dépôt.

    python3 -m outils.assets.verifier [--racine .]

Contrôle :
1. validité de `outils/assets/reglages.toml` ;
2. registre `assets/provenance.json` (aucun outil/forfait commercialement
   interdit, aucun fichier déclaré absent, aucun doublon) ;
3. contrôles qualité sur chaque WAV livré, chaque `rapport-3d.json` de recette
   et chaque morceau découpé (`carte.txt` et `releve.txt` accepté).

Un WAV suivi par Git LFS et récupéré sans LFS (le checkout de la CI) n'est
qu'un pointeur de quelques lignes : son contenu n'est pas là, et sa qualité ne
peut pas se mesurer. Un pointeur bien formé est déclaré « NON VÉRIFIÉ » sur
stdout, sans faute ; un pointeur mal formé, ou un fichier illisible qui n'est
pas un pointeur, reste une faute. Là où LFS est récupéré (le PC), chaque WAV
est mesuré.

Code 0 : tout passe. Code 1 : au moins une faute (listée sur stderr).
"""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
import sys

from . import blender_pipeline, provenance
from .executer import est_un_personnage
from .reglages import ReglagesAssetsRefuses, charger

# La première ligne d'un pointeur Git LFS, et la taille au-delà de laquelle un fichier n'en est pas un (la
# spécification les borne à 1024 octets).
ENTETE_LFS = b"version https://git-lfs.github.com/spec/v1\n"
TAILLE_MAX_D_UN_POINTEUR = 1024
_OID_LFS = re.compile(r"sha256:([0-9a-f]{64})")


def pointeur_lfs(chemin: Path) -> tuple[str, int] | None:
    """Le pointeur Git LFS que `chemin` porte à la place de son contenu : `(oid sha256, taille annoncée)`.
    `None` si c'est un vrai fichier. Lève `ValueError` sur un pointeur mal formé."""
    with Path(chemin).open("rb") as f:
        debut = f.read(TAILLE_MAX_D_UN_POINTEUR + 1)
    if not debut.startswith(ENTETE_LFS):
        return None
    if len(debut) > TAILLE_MAX_D_UN_POINTEUR:
        raise ValueError(f"commence comme un pointeur Git LFS mais dépasse {TAILLE_MAX_D_UN_POINTEUR} octets")
    champs: dict[str, str] = {}
    for ligne in debut.decode("ascii").splitlines()[1:]:
        cle, _, valeur = ligne.partition(" ")
        champs[cle] = valeur
    oid = _OID_LFS.fullmatch(champs.get("oid", ""))
    taille = champs.get("size", "")
    if oid is None or not taille.isdigit() or int(taille) <= 0:
        raise ValueError(f"pointeur Git LFS mal formé (oid « {champs.get('oid', '')} », size « {taille} »)")
    return oid.group(1), int(taille)


def verifier_depot(racine: Path, non_verifies: list[str] | None = None) -> list[str]:
    """Les fautes du dépôt. Ce qui n'a pas pu se mesurer (un pointeur Git LFS sans son contenu) s'ajoute à
    `non_verifies`, quand elle est donnée."""
    racine = Path(racine).resolve()
    try:
        reglages = charger()
    except ReglagesAssetsRefuses as e:
        return [f"réglages invalides : {e}"]

    fautes: list[str] = []
    chemin_prov = racine / "assets" / "provenance.json"
    if chemin_prov.is_file():
        fautes.extend(provenance.verifier_registre(chemin_prov, reglages, racine=racine))
        try:
            doc = provenance.charger_provenance(chemin_prov)
        except ValueError:
            doc = {"assets": []}
        for entree in doc["assets"]:
            if not isinstance(entree, dict):
                continue
            cat = entree.get("categorie")
            for rel in entree.get("fichiers") or []:
                cible = racine / rel
                if not cible.is_file():
                    continue
                if cible.suffix.lower() == ".wav" and cat == "son":
                    try:
                        pointeur = pointeur_lfs(cible)
                    except ValueError as e:
                        fautes.append(f"{rel} : {e}")
                        continue
                    if pointeur is not None:
                        if non_verifies is not None:
                            non_verifies.append(f"{rel} : pointeur Git LFS ({pointeur[1]} octets annoncés), contenu "
                                                "absent de ce checkout : la qualité du son n'est pas mesurée ici")
                        continue
                    from . import audio_pipeline
                    _, errs = audio_pipeline.verifier_wav(cible, reglages, categorie="son")
                    fautes.extend(errs)
                elif cible.name == "releve.txt" and cat == "musique":
                    texte = cible.read_text(encoding="utf-8", errors="replace")
                    if "verdict        accepté" not in texte:
                        fautes.append(f"{rel} : la découpe musicale n'est pas marquée `accepté`")

    recettes = racine / "assets" / "recettes"
    if recettes.is_dir():
        for spec_path in sorted(recettes.glob("*/spec.json")):
            try:
                spec = json.loads(spec_path.read_text(encoding="utf-8"))
            except (OSError, json.JSONDecodeError) as e:
                fautes.append(f"{spec_path.relative_to(racine).as_posix()} illisible : {e}")
                continue
            rapport_3d = spec_path.parent / "rapport-3d.json"
            if rapport_3d.is_file():
                try:
                    rapport = json.loads(rapport_3d.read_text(encoding="utf-8"))
                except (OSError, json.JSONDecodeError) as e:
                    fautes.append(f"{rapport_3d.relative_to(racine).as_posix()} illisible : {e}")
                    continue
                categorie = str(spec.get("categorie", "3d"))
                fautes.extend(blender_pipeline.verifier_rapport_3d(
                    rapport, reglages,
                    categorie=categorie,
                    classe=str(spec.get("classe", "decor")),
                    effet_joueur=bool(spec.get("effet_joueur", False)),
                    gestes_a_part=est_un_personnage(categorie, str(spec.get("fournisseur", ""))),
                ))
    return fautes


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="python3 -m outils.assets.verifier")
    parser.add_argument("--racine", type=Path, default=Path.cwd())
    args = parser.parse_args(argv)
    non_verifies: list[str] = []
    fautes = verifier_depot(args.racine, non_verifies)
    for n in non_verifies:
        print(f"NON VÉRIFIÉ  {n}")
    if fautes:
        for f in fautes:
            print(f"FAIL  {f}", file=sys.stderr)
        return 1
    if non_verifies:
        print(f"PASS  les contrôles d'assets sont verts ; {len(non_verifies)} fichier(s) non vérifié(s), sans leur contenu Git LFS")
    else:
        print("PASS  tous les contrôles d'assets sont verts")
    return 0


if __name__ == "__main__":
    sys.exit(main())
