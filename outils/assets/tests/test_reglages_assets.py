"""Tests du chargement strict de `outils/assets/reglages.toml`."""

from __future__ import annotations

import pytest

from outils.assets.reglages import CLASSES_3D, FICHIER, ReglagesAssetsRefuses, charger


def test_les_vrais_reglages_se_chargent_et_couvrent_toutes_les_classes():
    reglages = charger()
    assert reglages.frequence_cible == 48000
    assert "udio" in reglages.outils_interdits
    assert "free" in reglages.forfaits_interdits
    for classe in CLASSES_3D:
        assert reglages.budget_triangles(classe) >= 1000
    with pytest.raises(ReglagesAssetsRefuses, match="classe 3D inconnue"):
        reglages.budget_triangles("vaisseau")


def test_des_reglages_incomplets_ou_incoherents_se_refusent(tmp_path):
    base = FICHIER.read_text(encoding="utf-8")

    def essayer(contenu: str, extrait: str):
        p = tmp_path / "reglages.toml"
        p.write_text(contenu, encoding="utf-8")
        with pytest.raises(ReglagesAssetsRefuses, match=extrait):
            charger(p)

    with pytest.raises(ReglagesAssetsRefuses, match="introuvables"):
        charger(tmp_path / "absent.toml")

    essayer(base + "\n[inconnue]\nx = 1\n", "sections inconnues")
    essayer(base.replace("triangles_heros = 12000", "triangles_heros = 10"), "entier ≥ 100")
    essayer(base.replace("taille_min_m = 0.05", "taille_min_m = 50.0"), "taille_min_m < taille_max_m")
    essayer(base.replace("ratios_lod = [0.5, 0.25]", "ratios_lod = [1.5]"), "ratios_lod")
    essayer(base.replace("cible_crete_dbfs = -1.5", "cible_crete_dbfs = 0.5"), "silence_dbfs < cible_crete_dbfs")
    essayer(base.replace("credits_meshy_max_par_asset = 70", "credits_meshy_max_par_asset = 0"), "entier ≥ 1")
    # Ce que la chaîne demande à Meshy se refuse hors de ce que l'API accepte.
    essayer(base.replace('topologie = "triangle"', 'topologie = "smart-topology"'), "triangle ou quad")
    essayer(base.replace('resolution_texture = "2k"', 'resolution_texture = "16k"'), "2k ou 4k ou 8k")
    essayer(base.replace('pose_personnages = "a-pose"', 'pose_personnages = "assis"'), "a-pose ou t-pose")
    essayer(base.replace("part_du_budget = 0.9", "part_du_budget = 1.5"), "part_du_budget")
    essayer(base.replace("pbr = false", 'pbr = "non"'), "vrai ou faux")
    essayer(base.replace('classes_personnages = ["heros", "ennemi", "boss"]', 'classes_personnages = ["dragon"]'),
            "classes inconnues")
    long = "x" * 801
    essayer(base.replace('style_texture = "', f'style_texture = "{long}', 1), "style_texture dépasse 800")
    essayer(base.replace('style_modele = "', f'style_modele = "{long}', 1), "style_modele dépasse 800")
    essayer(base.replace("prix_geste = 3\n", ""), "ne dit pas : prix_geste")
