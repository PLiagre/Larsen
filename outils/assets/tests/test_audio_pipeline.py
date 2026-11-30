"""Tests du pipeline audio 0 € (synthèse, contrôle qualité WAV, PNG forme d'onde, exécuteur son & musique)."""

from __future__ import annotations

import json

import numpy as np
import pytest

from outils.assets import audio_pipeline, executer, verifier


def test_synthese_sfx_variations_apercu_png_et_controle_qualite_vert(tmp_path):
    sortie = tmp_path / "impact.wav"
    fichiers = audio_pipeline.produire_sfx({"preset": "parade"}, sortie, variations=3)
    assert [f.name for f in fichiers] == ["impact.wav", "impact_v2.wav", "impact_v3.wav"]
    for wav in fichiers:
        mesure, fautes = audio_pipeline.verifier_wav(wav, categorie="son")
        assert fautes == [], f"{wav.name}: {fautes}"
        assert mesure is not None and mesure.frequence == 48000
        assert mesure.crete_dbfs <= -0.5 and mesure.crete_dbfs > -60.0
    png = audio_pipeline.rendre_apercu_wav(fichiers[0], tmp_path / "onde.png")
    octets = png.read_bytes()
    assert octets.startswith(b"\x89PNG\r\n\x1a\n") and len(octets) > 500


def test_controle_wav_refuse_muet_ecretage_mauvaise_frequence_et_clic_aux_bornes(tmp_path):
    # 1) Fichier muet.
    muet = audio_pipeline.ecrire_wav(tmp_path / "muet.wav", np.zeros(4800, dtype=np.float64), 48000)
    _, fautes = audio_pipeline.verifier_wav(muet)
    assert any("muet" in f for f in fautes)

    # 2) Écrêtage + mauvaise fréquence + clic aux bornes (signal constant 1.0 à 44100 Hz).
    sature = audio_pipeline.ecrire_wav(tmp_path / "sature.wav", np.ones(4410, dtype=np.float64), 44100)
    _, fautes = audio_pipeline.verifier_wav(sature)
    assert any("fréquence 44100 Hz" in f for f in fautes)
    assert any("écrête" in f for f in fautes)
    assert any("clic aux bornes" in f for f in fautes)

    # 3) Preset inconnu ou trop de variations refusés.
    with pytest.raises(ValueError, match="preset SFX inconnu"):
        audio_pipeline.synthetiser_sfx({"preset": "laser_inconnu"})
    with pytest.raises(ValueError, match="variations"):
        audio_pipeline.produire_sfx({"preset": "impact"}, tmp_path / "x.wav", variations=99)


def test_executer_recette_son_et_musique_et_verifier_depot_vert(tmp_path):
    # Recette SFX complète -> WAV + aperçu PNG + provenance + catalogue + verifier_depot vert.
    rec_son = tmp_path / "assets" / "recettes" / "sfx-parade"
    rec_son.mkdir(parents=True)
    (rec_son / "spec.json").write_text(json.dumps({
        "id": "sfx-parade",
        "categorie": "son",
        "fournisseur": "synthese",
        "preset": "parade",
        "variations": 2,
        "prompt": "Parade d'acier nordique sur le temps",
        "sortie": "unity/Assets/Larsen/Assets/son/combat",
    }), encoding="utf-8")
    res_son = executer.executer_recette(rec_son, tmp_path)
    assert res_son.ok, res_son.fautes
    assert len(res_son.fichiers_livres) == 2
    assert len(res_son.apercus) == 1 and res_son.apercus[0].is_file()

    # Recette musique (boucle 128 BPM) -> découpée par `outils/decouper.py --sans-pistes` -> acceptée !
    rec_mus = tmp_path / "assets" / "recettes" / "biome-nord"
    rec_mus.mkdir(parents=True)
    (rec_mus / "spec.json").write_text(json.dumps({
        "id": "biome-nord",
        "categorie": "musique",
        "fournisseur": "synthese",
        "bpm": 128,
        "mesures": 8,
        "prompt": "Boucle viking électro 128 BPM de référence",
    }), encoding="utf-8")
    res_mus = executer.executer_recette(rec_mus, tmp_path, sans_pistes_musique=True)
    assert res_mus.ok, res_mus.fautes
    assert any(f.endswith("carte.txt") for f in res_mus.fichiers_livres)
    assert any(f.endswith("releve.txt") for f in res_mus.fichiers_livres)

    # Le contrôle global du dépôt passe à 0 faute.
    assert verifier.verifier_depot(tmp_path) == []
    assert verifier.main(["--racine", str(tmp_path)]) == 0
