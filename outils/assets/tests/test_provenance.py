"""Tests du registre de provenance commerciale et de déclaration IA Steam."""

from __future__ import annotations

import json

import pytest

from outils.assets import provenance


def _entree(racine, **plus) -> dict:
    cible = racine / "unity" / "Assets" / "Larsen" / "Sons" / "impact.wav"
    cible.parent.mkdir(parents=True, exist_ok=True)
    cible.write_bytes(b"RIFF")
    base = {
        "id": "sfx-impact",
        "categorie": "son",
        "fichiers": ["unity/Assets/Larsen/Sons/impact.wav"],
        "outil": "synthese",
        "forfait": "local",
        "licence": "proprietaire-larsen",
        "usage_commercial_ok": True,
        "ia_generative": False,
        "date": "2026-11-30",
        "prompt": "Impact métallique froid et tambour de guerre",
    }
    return base | plus


def test_provenance_accepte_un_asset_conforme_et_ecrit_le_rapport_steam(tmp_path):
    prov = tmp_path / "assets" / "provenance.json"
    provenance.enregistrer_entree(prov, _entree(tmp_path), racine=tmp_path)
    assert provenance.verifier_registre(prov, racine=tmp_path) == []
    assert "aucun asset IA générative" in provenance.rapport_steam(prov)

    # Ajoute un asset IA sur abonnement payant commercial (Meshy Pro) -> accepté et déclaré pour Steam.
    fbx = tmp_path / "unity" / "Assets" / "Larsen" / "heros.fbx"
    fbx.parent.mkdir(parents=True, exist_ok=True)
    fbx.write_bytes(b"FBX")
    provenance.enregistrer_entree(prov, {
        "id": "heros-3d",
        "categorie": "3d",
        "fichiers": ["unity/Assets/Larsen/heros.fbx"],
        "outil": "meshy",
        "forfait": "pro",
        "licence": "commercial-meshy-pro",
        "usage_commercial_ok": True,
        "ia_generative": True,
        "prompt": "Guerrier viking futuriste en ruine",
    }, racine=tmp_path)
    assert provenance.verifier_registre(prov, racine=tmp_path) == []
    rapport = provenance.rapport_steam(prov)
    assert "1 générés par IA" in rapport and "meshy (pro, commercial-meshy-pro)" in rapport


def test_provenance_refuse_udio_les_forfaits_gratuits_les_fichiers_manquants_et_les_orphelins(tmp_path):
    prov = tmp_path / "assets" / "provenance.json"

    # Udio interdit.
    with pytest.raises(ValueError, match="outil interdit.*udio"):
        provenance.enregistrer_entree(prov, _entree(tmp_path, outil="udio", forfait="pro"), racine=tmp_path)

    # Forfait gratuit sur un générateur cloud interdit.
    with pytest.raises(ValueError, match="forfait `free` interdit"):
        provenance.enregistrer_entree(prov, _entree(tmp_path, outil="elevenlabs", forfait="free"), racine=tmp_path)

    # Usage non commercial interdit.
    with pytest.raises(ValueError, match="usage_commercial_ok"):
        provenance.enregistrer_entree(prov, _entree(tmp_path, usage_commercial_ok=False), racine=tmp_path)

    # Fichier manquant sur disque refusé.
    with pytest.raises(ValueError, match="fichier déclaré absent"):
        provenance.enregistrer_entree(prov, _entree(tmp_path, fichiers=["inexistant.wav"]), racine=tmp_path)

    # Doublon et fichier orphelin refusés par verifier_registre.
    entree = _entree(tmp_path)
    prov.parent.mkdir(parents=True, exist_ok=True)
    prov.write_text(json.dumps({"version": 1, "assets": [entree, entree]}), encoding="utf-8")
    fautes = provenance.verifier_registre(prov, racine=tmp_path,
                                          fichiers_livres=["unity/Assets/Larsen/orphelin.fbx"])
    assert any("doublon" in f for f in fautes)
    assert any("sans fiche de provenance" in f for f in fautes)
