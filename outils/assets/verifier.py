"""Vérification déterministe globale des assets du dépôt.

    python3 -m outils.assets.verifier [--racine .]

Contrôle :
1. validité de `outils/assets/reglages.toml` ;
2. registre `assets/provenance.json` (aucun outil/forfait commercialement
   interdit, aucun fichier déclaré absent, aucun doublon) ;
3. contrôles qualité sur chaque WAV livré, chaque `rapport-3d.json` de recette
   et chaque morceau découpé (`carte.txt` et `releve.txt` accepté).

Code 0 : tout passe. Code 1 : au moins une faute (listée sur stderr).
"""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import sys

from . import blender_pipeline, provenance
from .reglages import ReglagesAssetsRefuses, charger


def verifier_depot(racine: Path) -> list[str]:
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
                fautes.extend(blender_pipeline.verifier_rapport_3d(
                    rapport, reglages,
                    categorie=str(spec.get("categorie", "3d")),
                    classe=str(spec.get("classe", "decor")),
                    effet_joueur=bool(spec.get("effet_joueur", False)),
                ))
    return fautes


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="python3 -m outils.assets.verifier")
    parser.add_argument("--racine", type=Path, default=Path.cwd())
    args = parser.parse_args(argv)
    fautes = verifier_depot(args.racine)
    if fautes:
        for f in fautes:
            print(f"FAIL  {f}", file=sys.stderr)
        return 1
    print("PASS  tous les contrôles d'assets sont verts")
    return 0


if __name__ == "__main__":
    sys.exit(main())
