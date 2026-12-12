"""Tests du pipeline 3D / animation Blender (sans Blender requis : contrats, couleurs danger, budgets)."""

from __future__ import annotations

import dataclasses
import json
from pathlib import Path
import re

import pytest

from outils.assets import blender_pipeline, executer, verifier
from outils.assets.reglages import charger


def _rapport_valide(**plus) -> dict:
    base = {
        "triangles": 4200,
        "dimensions_m": [0.9, 0.7, 1.85],
        "pivot_z_min_m": 0.002,
        "uv_present": True,
        "materiaux": [{"nom": "AcierFroid", "couleur_rgb": [0.35, 0.45, 0.55]}],
        "os": 22,
        "animations": [{"nom": "Frappe", "duree_s": 0.45}],
    }
    return base | plus


def test_commande_blender_et_rapport_3d_conforme_passent(tmp_path):
    cmd = blender_pipeline.commande_blender(
        Path("/usr/bin/blender"),
        script_bpy=tmp_path / "generer.py",
        sortie_fbx=tmp_path / "heros.fbx",
        sortie_blend=tmp_path / "heros.blend",
        sortie_apercu=tmp_path / "apercu.png",
        sortie_rapport=tmp_path / "rapport-3d.json",
        classe="heros",
        hauteur_cible_m=1.85,
        budget_triangles=12000,
        generer_lods=True,
    )
    assert cmd[:4] == ["/usr/bin/blender", "--background", "--factory-startup", "--python-exit-code"]
    assert "--script" in cmd and "--lods" in cmd and "--hauteur-cible" in cmd
    assert blender_pipeline.verifier_rapport_3d(_rapport_valide(), classe="heros", effet_joueur=True) == []
    assert blender_pipeline.verifier_rapport_3d(_rapport_valide(), categorie="animation", classe="heros") == []


def test_couleur_danger_interdite_aux_effets_joueur_mais_autorisee_aux_ennemis():
    reglages = charger()
    vert_spectral = (0.35, 1.0, 0.6)  # teinte ≈ 143°
    vert_d_eau_vif = (0.2, 1.0, 0.75)  # teinte ≈ 161°
    rouge_vif = (0.95, 0.12, 0.08)  # teinte ≈ 3°
    orange_vif = (0.95, 0.32, 0.05)  # teinte ≈ 18°
    braise = (1.0, 0.45, 0.1)  # teinte ≈ 23°
    bleu_froid = (0.18, 0.58, 0.85)  # teinte ≈ 204°
    rouille_terne = (0.45, 0.28, 0.22)  # saturation/valeur modestes : pas la couleur danger vive

    assert blender_pipeline.est_couleur_danger(vert_spectral, reglages) is True
    assert blender_pipeline.est_couleur_danger(vert_d_eau_vif, reglages) is True
    assert blender_pipeline.est_couleur_danger(rouge_vif, reglages) is False
    assert blender_pipeline.est_couleur_danger(orange_vif, reglages) is False
    assert blender_pipeline.est_couleur_danger(braise, reglages) is False
    assert blender_pipeline.est_couleur_danger(bleu_froid, reglages) is False
    assert blender_pipeline.est_couleur_danger(rouille_terne, reglages) is False

    rapport = _rapport_valide(materiaux=[{"nom": "SlashJoueur", "couleur_rgb": list(vert_spectral)}])
    fautes_joueur = blender_pipeline.verifier_rapport_3d(rapport, reglages, classe="arme", effet_joueur=True)
    assert any("couleur réservée au danger ennemi" in f for f in fautes_joueur)
    # Sur une attaque ennemie (`effet_joueur=False`), la couleur danger est permise.
    assert blender_pipeline.verifier_rapport_3d(rapport, reglages, classe="ennemi", effet_joueur=False) == []

    # La braise est permise aux effets du joueur.
    rapport_braise = _rapport_valide(materiaux=[{"nom": "BraiseDuCoup", "couleur_rgb": list(braise)}])
    fautes_braise = blender_pipeline.verifier_rapport_3d(rapport_braise, reglages, classe="arme", effet_joueur=True)
    assert not any("couleur réservée au danger ennemi" in f for f in fautes_braise)


def test_la_plage_danger_contient_la_teinte_de_danger_mat():
    racine = Path(__file__).resolve().parents[3]
    matiere = racine / "unity" / "Assets" / "Larsen" / "Rendu" / "Danger.mat"
    assert matiere.is_file(), f"racine du dépôt introuvable : {matiere} n'existe pas"
    trouve = re.search(
        r"_BaseColor:\s*\{r:\s*([-\d.eE]+),\s*g:\s*([-\d.eE]+),\s*b:\s*([-\d.eE]+),\s*a:\s*[-\d.eE]+\}",
        matiere.read_text(encoding="utf-8"),
    )
    assert trouve is not None, f"couleur `_BaseColor` non lue dans {matiere}"
    couleur = tuple(float(c) for c in trouve.groups())

    reglages = charger()
    assert blender_pipeline.est_couleur_danger(couleur, reglages) is True, (
        f"la plage [danger] de reglages.toml ne contient pas la couleur de Danger.mat {couleur}")

    # La preuve sait échouer : avec une plage rouge (345° à 25°), la matière n'est pas reconnue.
    plage_rouge = dataclasses.replace(reglages, danger_teinte_min_deg=345.0, danger_teinte_max_deg=25.0)
    assert blender_pipeline.est_couleur_danger(couleur, plage_rouge) is False


def test_verifier_rapport_3d_refuse_budget_pivot_uv_echelle_et_armature(tmp_path):
    assert any("budget triangles" in f for f in blender_pipeline.verifier_rapport_3d(
        _rapport_valide(triangles=99999), classe="decor"))
    assert any("hors échelle" in f for f in blender_pipeline.verifier_rapport_3d(
        _rapport_valide(dimensions_m=[0.001, 0.001, 0.001])))
    assert any("pivot non posé au sol" in f for f in blender_pipeline.verifier_rapport_3d(
        _rapport_valide(pivot_z_min_m=0.8)))
    assert any("UV" in f for f in blender_pipeline.verifier_rapport_3d(_rapport_valide(uv_present=False)))
    assert any("aucun matériau" in f for f in blender_pipeline.verifier_rapport_3d(_rapport_valide(materiaux=[])))
    assert any("armature insuffisante" in f for f in blender_pipeline.verifier_rapport_3d(
        _rapport_valide(os=1), categorie="animation"))
    assert any("aucun clip" in f for f in blender_pipeline.verifier_rapport_3d(
        _rapport_valide(animations=[]), categorie="animation"))

    # Intégration via executer_recette avec un faux binaire Blender qui écrit les sorties + rapport.
    rec = tmp_path / "assets" / "recettes" / "pilier-nord"
    rec.mkdir(parents=True)
    (rec / "generer.py").write_text("# bpy", encoding="utf-8")
    (rec / "spec.json").write_text(json.dumps({
        "id": "pilier-nord", "categorie": "3d", "classe": "decor", "fournisseur": "blender",
        "prompt": "Pilier de pierre gelée et câbles rouillés",
        "sortie": "unity/Assets/Larsen/Assets/3d/decor",
    }), encoding="utf-8")

    def faux_blender(cmd, cwd, env, delai):
        fbx = Path(cmd[cmd.index("--sortie-fbx") + 1])
        rapport_p = Path(cmd[cmd.index("--sortie-rapport") + 1])
        apercu = Path(cmd[cmd.index("--sortie-apercu") + 1])
        fbx.parent.mkdir(parents=True, exist_ok=True)
        fbx.write_bytes(b"FBX-TEST")
        apercu.write_bytes(b"\x89PNG\r\n\x1a\n")
        rapport_p.write_text(json.dumps(_rapport_valide(triangles=1200)), encoding="utf-8")
        return 0, "ok", ""

    res = executer.executer_recette(rec, tmp_path, blender_bin=Path("/usr/bin/blender"), executeur_cmd=faux_blender)
    assert res.ok, res.fautes
    assert verifier.verifier_depot(tmp_path) == []

    # Sans script ni entrée : ValueError.
    with pytest.raises(ValueError):
        blender_pipeline.commande_blender(Path("blender"), sortie_fbx=tmp_path / "a.fbx",
                                          sortie_rapport=tmp_path / "r.json")


@pytest.mark.parametrize(("nom", "chemin", "format_image", "attendu"), [
    # La texture d'un GLB de Meshy : un nom sans extension, ni chemin.
    ("Image_0", "", "JPEG", "Image_0.jpg"),
    ("Image_0", "Image_0", "PNG", "Image_0.png"),
    # Un nom qui porte déjà l'extension de son format la garde, sans la doubler.
    ("Peinte.png", "", "PNG", "Peinte.png"),
    ("textures/packed/Rouille", "", "TARGA", "Rouille.tga"),
    # Un chemin qui finit par une extension d'image convient déjà.
    ("Peinte", "//Peinte.png", "PNG", ""),
    ("Peinte", "C:\\textures\\Peinte.JPEG", "JPEG", ""),
    # Un format sans extension connue ne se renomme pas.
    ("Film", "", "FFMPEG", ""),
])
def test_une_image_porte_l_extension_de_son_format(nom, chemin, format_image, attendu):
    assert blender_pipeline.nom_de_fichier_d_image(nom, chemin, format_image) == attendu
