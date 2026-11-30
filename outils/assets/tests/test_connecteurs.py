"""Tests des connecteurs externes plafonnés (Meshy Pro, ElevenLabs, SuperCollider, ACE-Step, Suno Pro)."""

from __future__ import annotations

import pytest

from outils.assets import connecteurs


def test_meshy_verifie_le_devis_dry_run_et_bloque_tout_depassement_de_credits(tmp_path):
    appels = []

    def faux_meshy_cher(argv, cwd, env, delai):
        appels.append((argv, env))
        return 0, "Estimated cost: 120 credits", ""

    jeton = tmp_path / "meshy.token"
    jeton.write_text("jeton-essai-meshy", encoding="utf-8")

    with pytest.raises(connecteurs.BudgetDepasse, match="120 crédits > plafond autorisé 40"):
        connecteurs.generer_meshy("Hache viking", tmp_path / "hache.glb",
                                  credits_max=40, executeur=faux_meshy_cher, fichier_jeton=jeton)
    # Le second appel (réel) n'a JAMAIS été exécuté.
    assert len(appels) == 1 and "--dry-run" in appels[0][0]
    assert appels[0][1]["MESHY_API_KEY"] == "jeton-essai-meshy"
    assert not any("jeton-essai-meshy" in a for a in appels[0][0])

    # Sous le plafond : dry-run puis génération réelle.
    appels.clear()

    def faux_meshy_ok(argv, cwd, env, delai):
        appels.append(argv)
        if "--dry-run" in argv:
            return 0, "Estimated cost: 15 credits", ""
        return 0, "saved", ""

    res = connecteurs.generer_meshy("Hache viking", tmp_path / "hache.glb",
                                    credits_max=40, executeur=faux_meshy_ok, fichier_jeton=jeton)
    assert len(appels) == 2 and res.outil == "meshy" and res.forfait == "pro" and res.credits_estimes == 15


def test_elevenlabs_refuse_le_forfait_gratuit_la_duree_excessive_et_l_absence_de_jeton(tmp_path):
    jeton = tmp_path / "elevenlabs.token"
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="forfait ElevenLabs `free` interdit"):
        connecteurs.generer_elevenlabs_sfx("impact", tmp_path / "a.wav", forfait="free", fichier_jeton=jeton)
    with pytest.raises(connecteurs.BudgetDepasse, match="durée SFX"):
        connecteurs.generer_elevenlabs_sfx("impact", tmp_path / "a.wav", duree_s=99.0, fichier_jeton=jeton)
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="jeton ElevenLabs absent"):
        connecteurs.generer_elevenlabs_sfx("impact", tmp_path / "a.wav", fichier_jeton=jeton)

    # Avec jeton et forfait Starter payant -> écrit un vrai WAV 48 kHz sans exposer la clé hors entête.
    jeton.write_text("jeton-essai-audio", encoding="utf-8")
    recus = {}

    def faux_http(url, entetes, corps):
        recus["url"] = url
        recus["entetes"] = entetes
        return b"\x00\x00" * 4800

    res = connecteurs.generer_elevenlabs_sfx("parade métallique", tmp_path / "parade.wav",
                                             duree_s=0.5, forfait="starter",
                                             fichier_jeton=jeton, requeteur=faux_http)
    assert res.outil == "elevenlabs" and res.forfait == "starter" and (tmp_path / "parade.wav").is_file()
    assert recus["entetes"]["xi-api-key"] == "jeton-essai-audio" and "pcm_48000" in recus["url"]


def test_supercollider_acestep_et_suno_depot(tmp_path):
    # SuperCollider introuvable -> ConnecteurIndisponible.
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="SuperCollider"):
        connecteurs.executer_supercollider(tmp_path / "a.scd", tmp_path / "a.wav",
                                           executeur=lambda *a: (127, "", "not found"))

    # ACE-Step local MIT -> passe le BPM dans le prompt.
    vus = []
    res_ace = connecteurs.generer_acestep("viking electro", tmp_path / "boss.wav", bpm=136, duree_s=60,
                                          executeur=lambda argv, *a: (vus.append(argv) or (0, "ok", "")))
    assert res_ace.licence == "MIT" and res_ace.ia_generative is True
    assert "136 bpm" in vus[0][vus[0].index("--prompt") + 1]

    # Suno Pro dépôt assisté : écrit la fiche prompt, détecte le fichier dès qu'il est posé.
    fiche, trouve = connecteurs.preparer_depot_suno("biome-1", "viking electro", tmp_path / "depot", bpm=128)
    assert fiche.is_file() and trouve is None and "128 BPM" in fiche.read_text(encoding="utf-8")
    (tmp_path / "depot" / "biome-1.wav").write_bytes(b"RIFF")
    _, trouve2 = connecteurs.preparer_depot_suno("biome-1", "viking electro", tmp_path / "depot", bpm=128)
    assert trouve2 == tmp_path / "depot" / "biome-1.wav"
