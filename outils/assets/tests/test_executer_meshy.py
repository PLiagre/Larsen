"""Tests de la recette d'un modèle Meshy : qui doit agir quand Meshy refuse,
manque ou coûterait trop, avant toute dépense."""

from __future__ import annotations

import json
from pathlib import Path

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


def test_un_personnage_se_livre_tel_quel_dans_le_dossier_des_modeles(tmp_path):
    """Le corps riggé par Meshy et ses gestes entrent par `unity/Assets/Larsen/Modeles/<id>/`, quelle que soit
    la `sortie` de la recette ; Blender mesure et photographie le corps, mais sa réexport ne se livre pas."""
    from outils.assets.tests.test_blender_pipeline import _rapport_valide
    meshy = FauxMeshy(prix=1)
    blender: list[list[str]] = []

    def executeur(argv, cwd, env, delai):
        if argv[0] != "blender":
            return meshy(argv, cwd, env, delai)
        blender.append(argv)
        for option, contenu in (("--sortie-fbx", b"FBX-REEXPORT"), ("--sortie-apercu", b"\x89PNG\r\n\x1a\n")):
            cible = Path(argv[argv.index(option) + 1])
            cible.parent.mkdir(parents=True, exist_ok=True)
            cible.write_bytes(contenu)
        Path(argv[argv.index("--sortie-rapport") + 1]).write_text(
            json.dumps(_rapport_valide(animations=[{"nom": "Armature|rest|BaseLayer", "duree_s": 1 / 30}], os=28)),
            encoding="utf-8")
        return 0, "ok", ""

    res = executer_recette(_recette(tmp_path, id="brandr", categorie="animation", classe="heros", hauteur_cible_m=1.85,
                                    actions_meshy={"repos": 89, "attaque": 219}, sortie="unity/Assets/Larsen/Assets/3d/heros"),
                           tmp_path, executeur_cmd=executeur, blender_bin=Path("blender"))
    assert res.ok, res.fautes
    assert res.slot == "modele:brandr"
    modeles = "unity/Assets/Larsen/Modeles/brandr"
    assert sorted(res.fichiers_livres) == sorted(f"{modeles}/{n}" for n in (
        "brandr.fbx", "brandr@repos.fbx", "brandr@attaque.fbx", "provenance.txt"))
    assert any("remplacée par" in n for n in res.notes)
    # Le corps livré est celui de Meshy, pas la réexport de Blender, qui reste avec les fichiers bruts.
    assert (tmp_path / modeles / "brandr.fbx").read_bytes() != b"FBX-REEXPORT"
    assert Path(blender[0][blender[0].index("--sortie-fbx") + 1]).parent == tmp_path / "assets" / "recettes" / "brandr" / "meshy"
    provenance = (tmp_path / modeles / "provenance.txt").read_text(encoding="utf-8")
    assert "outil : Meshy" in provenance and "formule : " in provenance and "date : " in provenance
    # Le squelette demandé est celui que les réglages nomment.
    rig = next(a for a, _ in meshy.appels if a[1:3] == ["rigging", "create"])
    assert rig[rig.index("--skeleton-template") + 1] == "mixamo"


def test_le_corps_d_un_personnage_n_a_pas_a_porter_ses_gestes(tmp_path):
    """Le corps riggé par Meshy n'a qu'une pose de repos d'une image : ses gestes sont des fichiers à part, que
    Unity juge. Le vérificateur du dépôt le lit comme l'exécuteur ; une animation faite par script garde ses clips."""
    from outils.assets.blender_pipeline import verifier_rapport_3d
    from outils.assets.tests.test_blender_pipeline import _rapport_valide
    from outils.assets.verifier import verifier_depot
    rapport = _rapport_valide(animations=[{"nom": "Armature|rest|BaseLayer", "duree_s": 1 / 30}], os=28)
    assert verifier_rapport_3d(rapport, categorie="animation", classe="heros", gestes_a_part=True) == []
    assert any("durée" in f for f in verifier_rapport_3d(rapport, categorie="animation", classe="heros"))
    assert any("armature insuffisante" in f for f in verifier_rapport_3d(
        _rapport_valide(os=2), categorie="animation", classe="heros", gestes_a_part=True))

    for fournisseur, refuse in (("meshy", False), ("blender", True)):
        dossier = _recette(tmp_path / fournisseur, id="brandr", categorie="animation", classe="heros", fournisseur=fournisseur)
        (dossier / "rapport-3d.json").write_text(json.dumps(rapport), encoding="utf-8")
        fautes = verifier_depot(tmp_path / fournisseur)
        assert any("durée" in f for f in fautes) is refuse, (fournisseur, fautes)
