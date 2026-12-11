"""Exécuteur unifié d'une recette d'asset (`assets/recettes/<slug>/spec.json`).

Appelé par le PC (`studio-pc`) ou localement pour produire les fichiers finaux
à partir de la recette préparée par Neon :
- `3d` / `animation` : génère (Blender `bpy` ou Meshy Pro) → nettoie / normalise /
  exporte `.fbx` + `.blend` + aperçu PNG dans Blender 5.2 → contrôle `rapport-3d.json` ;
- `son` : génère (synthèse Python 0 €, SuperCollider ou ElevenLabs) → post-traite
  48 kHz anti-clic + variations → génère aperçu PNG forme d'onde → contrôle WAV ;
- `musique` : génère (synthèse boucle 0 €, SuperCollider, ACE-Step 1.5 MIT ou
  dépôt assisté Suno Pro) → passe dans `outils/decouper.py` (dérive ≤ 15 ms,
  carte des temps et 4 pistes Demucs) → génère aperçu PNG.

Met enfin à jour `assets/provenance.json` et `assets/catalogue.json`.
"""

from __future__ import annotations

import argparse
from dataclasses import dataclass
from datetime import datetime, timezone
import json
from pathlib import Path
import subprocess
import sys

from . import blender_pipeline, connecteurs, provenance
from .reglages import ReglagesAssets, charger


@dataclass
class ResultatRecette:
    ok: bool
    id_asset: str
    categorie: str
    fichiers_livres: list[str]
    apercus: list[Path]
    fautes: list[str]
    notes: list[str]
    slot: str = ""


def _relatif(chemin: Path, racine: Path) -> str:
    return chemin.resolve().relative_to(racine.resolve()).as_posix()


# Le dossier des personnages du jeu : un corps à squelette humanoïde, ses gestes et
# son calage y prennent l'avatar, le rendu à contours et le calage des gestes
# (`unity/Assets/Larsen/Editor/ImportDesModeles.cs`).
DOSSIER_DES_MODELES = "unity/Assets/Larsen/Modeles"
# Le préfixe du slot d'un personnage livré dans `DOSSIER_DES_MODELES` : le jeu le
# prend quand `ReglagesDesModeles` nomme son dossier, pas par le catalogue du Studio.
PREFIXE_MODELE = "modele:"


def est_un_personnage(categorie: str, fournisseur: str) -> bool:
    """Vrai pour la recette d'un personnage de Meshy : son corps riggé et un
    fichier par geste, livrés tels quels dans `DOSSIER_DES_MODELES`."""
    return categorie == "animation" and fournisseur == "meshy"


def texte_de_provenance_meshy(reglages: ReglagesAssets, *, tache_modele: str, tache_rig: str,
                              gestes: dict[str, int], date: str) -> str:
    """La provenance d'un personnage de Meshy (`provenance.txt` de son dossier
    de modèle) : l'outil et ses tâches, la formule sous laquelle il a été
    créé, la date."""
    m = reglages.meshy
    clips = ", ".join(f"{g} {a}" for g, a in gestes.items())
    return "\n".join([
        "# D'où vient ce modèle, et sous quels droits. Un dossier de modèle sans ce fichier est refusé.",
        f"outil : Meshy (API), modèle {m.modele} remaillé et texture {m.modele_texture} (tâche {tache_modele}), "
        f"squelette {m.squelette} (tâche {tache_rig}), gestes de sa bibliothèque d'animations ({clips}) ; "
        "le corps et ses gestes sont livrés tels que Meshy les a rendus",
        f"formule : Meshy {m.forfait.capitalize()}, payante ; ce qu'elle crée appartient au projet, usage commercial compris",
        f"date : {date}",
    ]) + "\n"


def gestes_meshy(spec: dict) -> tuple[dict[str, int], str]:
    """Les gestes qu'une recette d'animation demande à Meshy : `actions_meshy`
    associe le nom de chaque geste à l'identifiant entier de son clip dans la
    bibliothèque de Meshy. Rend les gestes et la faute qui les refuse."""
    brut = spec.get("actions_meshy")
    if brut is None or brut == {} or brut == []:
        return {}, ("`actions_meshy` vide : une animation Meshy nomme chaque geste et l'identifiant de son clip "
                    "(`{\"repos\": <id>, …}`)")
    if isinstance(brut, list):
        brut = {f"clip-{a}": a for a in brut}
    if not isinstance(brut, dict):
        return {}, "`actions_meshy` doit associer chaque geste à l'identifiant de son clip"
    gestes: dict[str, int] = {}
    for geste, action in brut.items():
        nom = str(geste).strip().lower()
        if not nom or not all(c.isalnum() or c in "-_" for c in nom):
            return {}, f"`actions_meshy` : nom de geste {geste!r} invalide (lettres, chiffres, - et _)"
        if isinstance(action, bool) or not isinstance(action, int) or action < 0:
            return {}, f"`actions_meshy` : le geste `{nom}` n'a pas d'identifiant de clip entier ({action!r})"
        gestes[nom] = action
    return gestes, ""


def inferer_slot(spec: dict, id_asset: str, categorie: str) -> str:
    """Déduit le slot logique du jeu (`heros`, `ennemi:<type>`, `sfx:<cle>`, …)
    à partir de `spec.json` si l'auteur de la recette ne l'a pas posé."""
    explicite = str(spec.get("slot") or "").strip().lower()
    if explicite:
        return explicite
    texte = " ".join(
        str(spec.get(k) or "") for k in ("id", "classe", "preset", "prompt", "description")
    ).lower() + " " + id_asset.lower()
    if categorie in ("3d", "animation"):
        classe = str(spec.get("classe") or "decor").strip().lower()
        if classe == "heros":
            return "heros"
        if classe == "boss":
            return "ennemi:boss"
        if classe == "ennemi":
            for type_ennemi in ("tireur", "lourd", "boss", "contact"):
                if type_ennemi in texte:
                    return f"ennemi:{type_ennemi}"
            return "ennemi:contact"
        if classe in ("arme", "objet", "decor"):
            return f"{classe}:{id_asset}"
        return f"objet:{id_asset}"
    if categorie == "son":
        for mots, cle in (
            (("parade", "parry", "renvoi"), "parade"),
            (("dash", "esquive"), "dash"),
            (("ultime", "ultimate"), "ultime"),
            (("geste_juste", "geste-juste", "sur le temps", "tempo"), "geste_juste"),
            (("coup_recu", "coup-recu", "degat", "blesse"), "coup_recu"),
            (("ui_clic", "ui-clic", "bouton", "menu", "clic"), "ui_clic"),
            (("impact", "frappe", "coup", "melee", "mêlée"), "impact"),
        ):
            if any(m in texte for m in mots):
                return f"sfx:{cle}"
        return f"sfx:{id_asset}"
    if categorie == "musique":
        return f"musique:{id_asset}"
    return ""


def _mettre_a_jour_catalogue(chemin_catalogue: Path, entree: dict) -> None:
    if chemin_catalogue.is_file():
        doc = json.loads(chemin_catalogue.read_text(encoding="utf-8"))
    else:
        doc = {"version": 1, "assets": []}
    doc["assets"] = [a for a in doc.get("assets", []) if a.get("id") != entree["id"]]
    doc["assets"].append(entree)
    doc["assets"].sort(key=lambda a: str(a.get("id", "")))
    chemin_catalogue.parent.mkdir(parents=True, exist_ok=True)
    chemin_catalogue.write_text(json.dumps(doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def marquer_integre(chemin_catalogue: Path, id_asset: str, *, slot: str = "", integre: bool = True) -> None:
    """Met à jour le statut d'intégration Unity d'un asset dans `assets/catalogue.json`."""
    if not chemin_catalogue.is_file():
        return
    doc = json.loads(chemin_catalogue.read_text(encoding="utf-8"))
    modifie = False
    for entree in doc.get("assets", []):
        if entree.get("id") == id_asset:
            entree["integre"] = integre
            if slot:
                entree["slot"] = slot
            if integre:
                entree["statut"] = "integre-en-attente-cto"
            modifie = True
            break
    if modifie:
        chemin_catalogue.write_text(json.dumps(doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def executer_recette(dossier_recette: Path, racine: Path, *,
                     fournisseurs: dict[str, str] | None = None,
                     reglages: ReglagesAssets | None = None,
                     blender_bin: Path | None = None,
                     sans_pistes_musique: bool = False,
                     executeur_cmd=None) -> ResultatRecette:
    """Exécute la recette dans `dossier_recette` (`spec.json`) et contrôle le résultat."""
    reglages = reglages or charger()
    racine = Path(racine).resolve()
    dossier_recette = Path(dossier_recette).resolve()
    spec_fichier = dossier_recette / "spec.json"
    if not spec_fichier.is_file():
        return ResultatRecette(False, dossier_recette.name, "?", [], [], [f"spec.json introuvable dans {dossier_recette}"], [])
    spec = json.loads(spec_fichier.read_text(encoding="utf-8"))
    id_asset = str(spec.get("id") or dossier_recette.name)
    categorie = str(spec.get("categorie") or "")
    fournisseur = str(spec.get("fournisseur") or (fournisseurs or {}).get(
        {"3d": "modele_3d", "animation": "animation", "son": "son", "musique": "musique"}.get(categorie, ""), ""
    ))
    prompt = str(spec.get("prompt") or spec.get("description") or id_asset)
    sortie_rel = str(spec.get("sortie") or f"unity/Assets/Larsen/Assets/{categorie}/{id_asset}")
    fautes: list[str] = []
    notes: list[str] = []
    apercus: list[Path] = []
    livres: list[Path] = []
    personnage = est_un_personnage(categorie, fournisseur)
    if personnage:
        # Le dossier d'un personnage porte son nom, que ses fichiers reprennent : `<nom>.fbx`, `<nom>@<geste>.fbx`.
        if not id_asset or not all(c.isascii() and (c.islower() or c.isdigit() or c == "-") for c in id_asset):
            return ResultatRecette(False, id_asset, categorie, [], [], [
                f"`id` {id_asset!r} : un personnage nomme son dossier de modèle en minuscules, chiffres et tirets"], [])
        voulu = f"{DOSSIER_DES_MODELES}/{id_asset}"
        if sortie_rel.rstrip("/") != voulu:
            notes.append(f"`sortie` {sortie_rel!r} remplacée par `{voulu}` : un personnage entre par le dossier des modèles.")
        sortie_rel = voulu
    sortie_dir = (racine / sortie_rel).resolve()
    sortie_dir.mkdir(parents=True, exist_ok=True)

    info_prov = {
        "outil": fournisseur or "local",
        "forfait": "local",
        "licence": "proprietaire-larsen",
        "ia_generative": False,
    }

    if categorie in ("3d", "animation"):
        classe = str(spec.get("classe") or "decor")
        effet_joueur = bool(spec.get("effet_joueur", False))
        hauteur = spec.get("hauteur_cible_m")
        budget = spec.get("budget_triangles") or reglages.budget_triangles(classe)
        generer_lods = bool(spec.get("lods", False))
        script_bpy = dossier_recette / str(spec.get("script_blender") or "generer.py")
        modele_entree: Path | None = None
        clips_meshy: list[Path] = []
        provenance_meshy = ""

        if fournisseur == "meshy":
            script_bpy = None
            gestes, faute_gestes = gestes_meshy(spec) if categorie == "animation" else ({}, "")
            plafond = reglages.credits_meshy_max_par_asset
            resolution = spec.get("resolution_texture")
            devis = connecteurs.devis_meshy(reglages, resolution=resolution, squelette=categorie == "animation",
                                            gestes=len(gestes))
            if faute_gestes:
                fautes.append(faute_gestes)
            elif devis > plafond:
                fautes.append(f"devis Meshy {devis} crédits > plafond {plafond} par asset "
                              "(`credits_meshy_max_par_asset`) : moins de gestes, ou une texture moins grande")
            else:
                # Les fichiers bruts de Meshy restent hors de git (`.gitignore`) : la chaîne les reprend
                # d'un passage à l'autre plutôt que de repayer la même demande.
                bruts = dossier_recette / "meshy"
                appel = {"executeur": executeur_cmd} if executeur_cmd else {}
                try:
                    gen = connecteurs.generer_meshy(
                        prompt, bruts / f"{id_asset}.glb", id_asset=id_asset, classe=classe,
                        budget_triangles=budget, consigne_texture=str(spec.get("consigne_texture") or ""),
                        resolution=resolution, pose=spec.get("pose"), reglages=reglages, **appel,
                    )
                    modele_entree = gen.fichiers[0]
                    notes.append(gen.note)
                    info_prov = {"outil": gen.outil, "forfait": gen.forfait, "licence": gen.licence,
                                 "ia_generative": True}
                    if categorie == "animation":
                        rig_gen = connecteurs.rigger_et_animer_meshy(
                            gen.tache, sortie_dir, id_asset, gestes=gestes, dossier_squelette=bruts,
                            hauteur_m=hauteur, credits_max=plafond - gen.credits_estimes, reglages=reglages, **appel,
                        )
                        # Le corps et ses gestes se livrent tels que Meshy les a rendus : Blender
                        # mesure et photographie le corps, mais sa réexport ne se livre pas.
                        modele_entree = rig_gen.fichiers[0]
                        clips_meshy.extend(rig_gen.fichiers)
                        notes.append(rig_gen.note)
                        provenance_meshy = texte_de_provenance_meshy(
                            reglages, tache_modele=gen.tache, tache_rig=rig_gen.tache, gestes=gestes,
                            date=datetime.now(timezone.utc).date().isoformat())
                except (connecteurs.BudgetDepasse, connecteurs.GenerationRefusee) as e:
                    fautes.append(f"Meshy : {e}")
        else:
            info_prov = {"outil": "blender", "forfait": "local", "licence": "proprietaire-larsen", "ia_generative": False}
            if not script_bpy.is_file():
                fautes.append(f"script Blender introuvable : {script_bpy.name}")

        if not fautes:
            binaire = blender_bin or blender_pipeline.trouver_blender()
            if binaire is None:
                fautes.append("Blender introuvable sur cette machine (installer Blender 5.2 LTS ou poser BLENDER_BIN)")
            else:
                # La réexport d'un personnage de Meshy reste avec ses fichiers bruts, hors du jeu.
                dossier_blender = dossier_recette / "meshy" if personnage else sortie_dir
                dossier_blender.mkdir(parents=True, exist_ok=True)
                fbx = dossier_blender / f"{id_asset}.fbx"
                blend = dossier_blender / f"{id_asset}.blend"
                apercu = dossier_recette / f"{id_asset}_apercu.png"
                rapport_path = dossier_recette / "rapport-3d.json"
                cmd = blender_pipeline.commande_blender(
                    binaire, script_bpy=script_bpy, modele_entree=modele_entree,
                    sortie_fbx=fbx, sortie_blend=blend, sortie_apercu=apercu,
                    sortie_rapport=rapport_path, classe=classe,
                    hauteur_cible_m=hauteur, budget_triangles=budget, generer_lods=generer_lods,
                )
                if executeur_cmd is not None:
                    code, out, err = executeur_cmd(cmd, racine, dict(__import__("os").environ), 1200)
                else:
                    fini = subprocess.run(cmd, cwd=racine, capture_output=True, text=True,
                                          encoding="utf-8", errors="replace", timeout=1200)
                    code, out, err = fini.returncode, fini.stdout, fini.stderr
                if code != 0:
                    fautes.append(f"Blender a échoué (code {code}) : {(err or out).strip()[-300:]}")
                elif not rapport_path.is_file():
                    fautes.append("Blender n'a pas écrit `rapport-3d.json`")
                else:
                    rapport = json.loads(rapport_path.read_text(encoding="utf-8"))
                    # Les gestes d'un personnage sont des fichiers à part, que l'import des modèles
                    # juge dans Unity (avatar, calage, mouvement) : le rapport de son corps n'en a pas.
                    fautes.extend(blender_pipeline.verifier_rapport_3d(
                        rapport, reglages, categorie=categorie, classe=classe,
                        effet_joueur=effet_joueur, gestes_a_part=personnage,
                    ))
                    notes.append(f"3D : {rapport.get('triangles')} triangles, dimensions {rapport.get('dimensions_m')} m.")
                    if not personnage:
                        for candidat in (fbx, blend):
                            if candidat.is_file():
                                livres.append(candidat)
                    # Le corps de Meshy et chacun de ses gestes se livrent tels quels : `<id>.fbx`, `<id>@<geste>.fbx`.
                    livres.extend(c for c in clips_meshy if c.is_file())
                    if provenance_meshy and not fautes:
                        prov_txt = sortie_dir / "provenance.txt"
                        prov_txt.write_text(provenance_meshy, encoding="utf-8")
                        livres.append(prov_txt)
                    if apercu.is_file():
                        apercus.append(apercu)

    elif categorie == "son":
        from . import audio_pipeline
        variations = int(spec.get("variations", 1))
        wav_cible = sortie_dir / f"{id_asset}.wav"
        if fournisseur == "elevenlabs":
            gen = connecteurs.generer_elevenlabs_sfx(
                prompt, wav_cible, duree_s=float(spec.get("duree_s", 1.2)),
                forfait=str(spec.get("forfait_elevenlabs", "starter")), reglages=reglages,
            )
            brut, freq = __import__("soundfile").read(str(wav_cible), always_2d=True, dtype="float64")
            propre, freq = audio_pipeline.post_traiter(brut, freq, reglages)
            audio_pipeline.ecrire_wav(wav_cible, propre, freq)
            livres.append(wav_cible)
            info_prov = {"outil": gen.outil, "forfait": gen.forfait, "licence": gen.licence, "ia_generative": True}
            notes.append(gen.note)
        elif fournisseur == "supercollider":
            script_scd = dossier_recette / str(spec.get("script_scd") or "generer.scd")
            gen = connecteurs.executer_supercollider(
                script_scd, wav_cible, **({"executeur": executeur_cmd} if executeur_cmd else {}),
            )
            livres.append(wav_cible)
            info_prov = {"outil": gen.outil, "forfait": gen.forfait, "licence": gen.licence, "ia_generative": False}
            notes.append(gen.note)
        else:
            recette_audio = spec.get("recette_audio") or {"preset": spec.get("preset", "impact")}
            livres.extend(audio_pipeline.produire_sfx(recette_audio, wav_cible, reglages, variations=variations))
            info_prov = {"outil": "synthese", "forfait": "local", "licence": "proprietaire-larsen", "ia_generative": False}
            notes.append(f"Synthèse procédurale 0 € : {len(livres)} fichier(s) WAV 48 kHz.")

        for wav in livres:
            mesure, errs = audio_pipeline.verifier_wav(wav, reglages, categorie="son")
            fautes.extend(errs)
            if mesure is not None and not errs:
                notes.append(f"{wav.name} : {mesure.duree_s:.3f} s, crête {mesure.crete_dbfs:.1f} dBFS.")
        if livres and not fautes:
            png = dossier_recette / f"{id_asset}_onde.png"
            apercus.append(audio_pipeline.rendre_apercu_wav(livres[0], png))

    elif categorie == "musique":
        from . import audio_pipeline
        bpm = float(spec.get("bpm", 128))
        mesures = int(spec.get("mesures", 16))
        depot_musique = racine / "musique" / "depot"
        morceaux_dir = racine / "musique" / "morceaux"
        source_wav: Path | None = None

        if fournisseur == "suno-depot":
            fiche, trouve = connecteurs.preparer_depot_suno(
                id_asset, prompt, depot_musique, bpm=int(round(bpm)), couches=spec.get("couches"),
            )
            notes.append(f"Fiche Suno Pro écrite : {_relatif(fiche, racine)}")
            if trouve is None:
                fautes.append(f"en attente du morceau Suno Pro dans `musique/depot/{id_asset}.wav`")
            else:
                source_wav = trouve
                info_prov = {"outil": "suno", "forfait": "pro", "licence": "commercial-suno-pro", "ia_generative": True}
        elif fournisseur == "acestep":
            brut = depot_musique / f"{id_asset}.wav"
            gen = connecteurs.generer_acestep(
                prompt, brut, bpm=int(round(bpm)), duree_s=int(spec.get("duree_s", 90)),
                **({"executeur": executeur_cmd} if executeur_cmd else {}),
            )
            source_wav = brut
            info_prov = {"outil": gen.outil, "forfait": gen.forfait, "licence": gen.licence, "ia_generative": True}
            notes.append(gen.note)
        elif fournisseur == "supercollider":
            script_scd = dossier_recette / str(spec.get("script_scd") or "generer.scd")
            brut = depot_musique / f"{id_asset}.wav"
            gen = connecteurs.executer_supercollider(
                script_scd, brut, **({"executeur": executeur_cmd} if executeur_cmd else {}),
            )
            source_wav = brut
            info_prov = {"outil": gen.outil, "forfait": gen.forfait, "licence": gen.licence, "ia_generative": False}
            notes.append(gen.note)
        else:
            brut = depot_musique / f"{id_asset}.wav"
            sig = audio_pipeline.synthetiser_boucle_musicale(bpm, mesures, frequence=reglages.frequence_cible)
            propre, freq = audio_pipeline.post_traiter(sig, reglages.frequence_cible, reglages, decouper_silences=False)
            audio_pipeline.ecrire_wav(brut, propre, freq)
            source_wav = brut
            info_prov = {"outil": "synthese", "forfait": "local", "licence": "proprietaire-larsen", "ia_generative": False}
            notes.append(f"Boucle musicale synthétique 0 € à {bpm:g} BPM ({mesures} mesures).")

        if source_wav is not None and not fautes:
            from outils import decouper
            argv_dec = [str(source_wav), "--sortie", str(morceaux_dir)]
            if sans_pistes_musique:
                argv_dec.append("--sans-pistes")
            code = decouper.main(argv_dec)
            if code != decouper.ACCEPTE:
                fautes.append(f"outils/decouper.py a refusé `{source_wav.name}` (code {code})")
            else:
                dossier_morceau = morceaux_dir / source_wav.stem
                for f in sorted(dossier_morceau.iterdir()):
                    if f.is_file():
                        livres.append(f)
                livres.append(source_wav)
                png = dossier_recette / f"{id_asset}_onde.png"
                apercus.append(audio_pipeline.rendre_apercu_wav(source_wav, png))
                notes.append(f"Découpe acceptée dans `{_relatif(dossier_morceau, racine)}`.")
    else:
        fautes.append(f"catégorie inconnue dans spec.json : {categorie!r}")

    slot = f"{PREFIXE_MODELE}{id_asset}" if personnage else inferer_slot(spec, id_asset, categorie)
    relatifs = [_relatif(p, racine) for p in livres if p.is_file()]
    if not fautes and relatifs:
        chemin_prov = racine / "assets" / "provenance.json"
        provenance.enregistrer_entree(chemin_prov, {
            "id": id_asset,
            "categorie": categorie,
            "fichiers": relatifs,
            "outil": info_prov["outil"],
            "forfait": info_prov["forfait"],
            "licence": info_prov["licence"],
            "usage_commercial_ok": True,
            "ia_generative": info_prov["ia_generative"],
            "date": datetime.now(timezone.utc).date().isoformat(),
            "prompt": prompt,
        }, reglages, racine=racine)
        _mettre_a_jour_catalogue(racine / "assets" / "catalogue.json", {
            "id": id_asset,
            "categorie": categorie,
            "slot": slot,
            "integre": False,
            "statut": "pret-validation",
            "fichiers": relatifs,
            "recette": _relatif(dossier_recette, racine),
            "outil": info_prov["outil"],
        })

    return ResultatRecette(
        ok=not fautes and bool(relatifs),
        id_asset=id_asset,
        categorie=categorie,
        fichiers_livres=relatifs,
        apercus=apercus,
        fautes=fautes,
        notes=notes,
        slot=slot,
    )


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="python3 -m outils.assets.executer")
    parser.add_argument("recette", type=Path, help="dossier de recette contenant spec.json")
    parser.add_argument("--racine", type=Path, default=Path.cwd(), help="racine du dépôt")
    parser.add_argument("--sans-pistes", action="store_true", help="ne pas séparer les pistes Demucs en musique")
    args = parser.parse_args(argv)
    res = executer_recette(args.recette, args.racine, sans_pistes_musique=args.sans_pistes)
    for n in res.notes:
        print(f"INFO  {n}")
    for f in res.fautes:
        print(f"FAIL  {f}", file=sys.stderr)
    return 0 if res.ok else 1


if __name__ == "__main__":
    sys.exit(main())
