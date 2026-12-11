"""Tests de la recette d'un modèle Meshy : qui doit agir quand Meshy refuse,
manque ou coûterait trop, avant toute dépense."""

from __future__ import annotations

import json

import pytest

from outils.assets import connecteurs
from outils.assets.executer import executer_recette, gestes_meshy
from outils.assets.tests.test_connecteurs import FauxMeshy


@pytest.fixture(autouse=True)
def _meshy_sans_cmd(monkeypatch, tmp_path):
    monkeypatch.setenv("MESHY_BIN", "meshy")
    monkeypatch.setattr(connecteurs, "FICHIER_JETON_MESHY", tmp_path / "absent")


def _recette(racine, **spec):
    dossier = racine / "assets" / "recettes" / spec["id"]
    dossier.mkdir(parents=True)
    base = {"categorie": "3d", "classe": "decor", "fournisseur": "meshy", "prompt": "A weathered standing stone",
            "sortie": f"unity/Assets/Larsen/Assets/3d/{spec['id']}"}
    (dossier / "spec.json").write_text(json.dumps({**base, **spec}), encoding="utf-8")
    return dossier


def test_une_demande_refusee_par_meshy_est_une_faute_de_la_recette_sans_blender(tmp_path):
    meshy = FauxMeshy(codes={"text-to-3d create": 4})
    res = executer_recette(_recette(tmp_path, id="stele"), tmp_path, executeur_cmd=meshy, blender_bin=tmp_path / "b")
    assert not res.ok and any("Meshy a refusé la demande" in f for f in res.fautes)
    # Blender n'a pas été lancé sur un modèle qui n'existe pas.
    assert meshy.commandes() == ["balance get", "text-to-3d create"]


def test_un_compte_meshy_qui_manque_fait_attendre_l_asset(tmp_path):
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="meshy auth login"):
        executer_recette(_recette(tmp_path, id="stele"), tmp_path, executeur_cmd=FauxMeshy(codes={"balance get": 3}))


def test_le_devis_entier_d_un_personnage_se_compte_avant_la_premiere_depense(tmp_path):
    meshy = FauxMeshy()
    gestes = {f"geste-{i}": i for i in range(20)}
    res = executer_recette(_recette(tmp_path, id="brandr", categorie="animation", classe="heros",
                                    actions_meshy=gestes), tmp_path, executeur_cmd=meshy)
    # 30 (modèle) + 5 (squelette) + 20 × 3 (gestes) = 95 > 70.
    assert any("devis Meshy 95 crédits > plafond 70" in f for f in res.fautes)
    assert meshy.appels == []


def test_une_animation_nomme_chaque_geste_et_son_clip():
    assert gestes_meshy({"actions_meshy": {"Repos": 0, "course": 14}}) == ({"repos": 0, "course": 14}, "")
    assert gestes_meshy({"actions_meshy": [3, 7]}) == ({"clip-3": 3, "clip-7": 7}, "")
    for mauvais in (None, {}, {"repos": "zéro"}, {"re pos": 1}, {"repos": -1}, {"repos": True}):
        gestes, faute = gestes_meshy({"actions_meshy": mauvais})
        assert gestes == {} and "actions_meshy" in faute
