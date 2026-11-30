"""Registre de provenance commerciale et de déclaration IA Steam (`assets/provenance.json`).

Chaque asset livré par la chaîne secondaire déclare son outil, son forfait,
sa licence, s'il implique de l'IA générative, et le prompt ou script qui l'a
produit. Un outil sans droits commerciaux (Udio) ou un forfait gratuit sur un
service cloud est refusé avant toute validation.
"""

from __future__ import annotations

from datetime import datetime, timezone
import json
from pathlib import Path

from .reglages import ReglagesAssets, charger

CHAMPS_ENTREE = (
    "id", "categorie", "fichiers", "outil", "forfait",
    "licence", "usage_commercial_ok", "ia_generative", "date", "prompt",
)
CATEGORIES = ("3d", "animation", "son", "musique")


def charger_provenance(chemin: Path) -> dict:
    if not chemin.is_file():
        return {"version": 1, "assets": []}
    try:
        lu = json.loads(chemin.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as e:
        raise ValueError(f"provenance illisible ({chemin}) : {e}") from e
    if not isinstance(lu, dict) or not isinstance(lu.get("assets"), list):
        raise ValueError(f"provenance mal formée ({chemin}) : liste `assets` attendue")
    return lu


def valider_entree(entree: dict, reglages: ReglagesAssets, *, racine: Path | None = None) -> list[str]:
    """Vérifie une entrée de provenance. Rend la liste des fautes (vide si conforme)."""
    fautes: list[str] = []
    if not isinstance(entree, dict):
        return ["entrée de provenance non structurée (objet attendu)"]
    identifiant = str(entree.get("id") or "?")
    for champ in CHAMPS_ENTREE:
        if champ not in entree:
            fautes.append(f"{identifiant} : champ obligatoire manquant `{champ}`")
    if fautes:
        return fautes

    if entree["categorie"] not in CATEGORIES:
        fautes.append(f"{identifiant} : catégorie inconnue {entree['categorie']!r}")
    fichiers = entree["fichiers"]
    if not isinstance(fichiers, list) or not fichiers or not all(isinstance(f, str) and f.strip() for f in fichiers):
        fautes.append(f"{identifiant} : `fichiers` doit lister au moins un chemin d'asset")
    elif racine is not None:
        for rel in fichiers:
            cible = racine / rel
            if not cible.is_file():
                fautes.append(f"{identifiant} : fichier déclaré absent `{rel}`")

    outil = str(entree["outil"]).strip().lower()
    forfait = str(entree["forfait"]).strip().lower()
    if not outil:
        fautes.append(f"{identifiant} : `outil` vide")
    if outil in reglages.outils_interdits:
        fautes.append(f"{identifiant} : outil interdit pour un jeu commercial (`{outil}`)")
    if entree["usage_commercial_ok"] is not True:
        fautes.append(f"{identifiant} : `usage_commercial_ok` doit valoir true")
    if not isinstance(entree["ia_generative"], bool):
        fautes.append(f"{identifiant} : `ia_generative` doit être un booléen")
    if outil not in reglages.outils_locaux_libres and forfait in reglages.forfaits_interdits:
        fautes.append(f"{identifiant} : forfait `{forfait}` interdit pour `{outil}` (droits commerciaux requis)")
    if not str(entree["licence"]).strip():
        fautes.append(f"{identifiant} : `licence` vide")
    if not str(entree["prompt"]).strip():
        fautes.append(f"{identifiant} : `prompt` ou description de génération vide")
    return fautes


def verifier_registre(chemin: Path, reglages: ReglagesAssets | None = None, *,
                      racine: Path | None = None, fichiers_livres: list[str] | None = None) -> list[str]:
    """Vérifie tout `provenance.json`, les doublons d'identifiant et les fichiers livrés sans provenance."""
    reglages = reglages or charger()
    try:
        doc = charger_provenance(chemin)
    except ValueError as e:
        return [str(e)]
    fautes: list[str] = []
    vus: set[str] = set()
    couverts: set[str] = set()
    for entree in doc["assets"]:
        identifiant = str(entree.get("id") or "?") if isinstance(entree, dict) else "?"
        if identifiant in vus:
            fautes.append(f"{identifiant} : identifiant en doublon dans {chemin.name}")
        vus.add(identifiant)
        fautes.extend(valider_entree(entree, reglages, racine=racine))
        if isinstance(entree, dict) and isinstance(entree.get("fichiers"), list):
            couverts.update(str(f).replace("\\", "/") for f in entree["fichiers"])
    for f in fichiers_livres or []:
        normalise = str(f).replace("\\", "/")
        if normalise not in couverts:
            fautes.append(f"asset sans fiche de provenance : `{normalise}`")
    return fautes


def enregistrer_entree(chemin: Path, entree: dict, reglages: ReglagesAssets | None = None, *,
                       racine: Path | None = None) -> dict:
    """Valide puis ajoute ou met à jour une entrée dans `assets/provenance.json`."""
    reglages = reglages or charger()
    complete = dict(entree)
    complete.setdefault("date", datetime.now(timezone.utc).date().isoformat())
    fautes = valider_entree(complete, reglages, racine=racine)
    if fautes:
        raise ValueError(" ; ".join(fautes))
    doc = charger_provenance(chemin)
    doc["assets"] = [a for a in doc["assets"] if a.get("id") != complete["id"]]
    doc["assets"].append(complete)
    doc["assets"].sort(key=lambda a: str(a.get("id", "")))
    chemin.parent.mkdir(parents=True, exist_ok=True)
    chemin.write_text(json.dumps(doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    return complete


def rapport_steam(chemin: Path) -> str:
    """Produit le résumé lisible pour le questionnaire de déclaration IA Steam."""
    doc = charger_provenance(chemin)
    ia = [a for a in doc["assets"] if a.get("ia_generative")]
    locaux = [a for a in doc["assets"] if not a.get("ia_generative")]
    lignes = [
        f"Assets suivis : {len(doc['assets'])} ({len(ia)} générés par IA, {len(locaux)} procéduraux/locaux)",
    ]
    if ia:
        par_outil: dict[str, int] = {}
        for a in ia:
            cle = f"{a.get('outil')} ({a.get('forfait')}, {a.get('licence')})"
            par_outil[cle] = par_outil.get(cle, 0) + 1
        lignes.append("Déclaration Steam — outils IA présents :")
        for cle, compte in sorted(par_outil.items()):
            lignes.append(f"- {cle} : {compte} asset(s)")
    else:
        lignes.append("Déclaration Steam : aucun asset IA générative livré.")
    return "\n".join(lignes)
