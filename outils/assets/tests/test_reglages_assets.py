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
    essayer(base.replace("credits_meshy_max_par_asset = 40", "credits_meshy_max_par_asset = 0"), "entier ≥ 1")
