"""Tests du contrôle global des assets face aux fichiers Git LFS récupérés sans leur contenu."""

from __future__ import annotations

from outils.assets import provenance, verifier

REL = "unity/Assets/Larsen/Assets/son/combat/impact.wav"

POINTEUR = (b"version https://git-lfs.github.com/spec/v1\n"
            b"oid sha256:664b21a05427d3fc0da2570fc90e8ca414b2d593a8121a6f357abede1b33bfbf\n"
            b"size 23084\n")


def _depot_avec(tmp_path, contenu: bytes):
    cible = tmp_path / REL
    cible.parent.mkdir(parents=True, exist_ok=True)
    cible.write_bytes(contenu)
    provenance.enregistrer_entree(tmp_path / "assets" / "provenance.json", {
        "id": "sfx-impact",
        "categorie": "son",
        "fichiers": [REL],
        "outil": "synthese",
        "forfait": "local",
        "licence": "proprietaire-larsen",
        "usage_commercial_ok": True,
        "ia_generative": False,
        "date": "2026-12-02",
        "prompt": "Impact de frappe",
    }, racine=tmp_path)
    return tmp_path


def test_un_wav_illisible_qui_n_est_pas_un_pointeur_reste_une_faute(tmp_path):
    depot = _depot_avec(tmp_path, b"RIFF pas un wav")
    non_verifies: list[str] = []
    fautes = verifier.verifier_depot(depot, non_verifies)
    assert any("fichier audio illisible" in f for f in fautes), fautes
    assert non_verifies == []
    assert verifier.main(["--racine", str(depot)]) == 1


def test_un_pointeur_lfs_bien_forme_est_declare_non_verifie_sans_faute(tmp_path, capsys):
    depot = _depot_avec(tmp_path, POINTEUR)
    assert verifier.pointeur_lfs(depot / REL) == ("664b21a05427d3fc0da2570fc90e8ca414b2d593a8121a6f357abede1b33bfbf", 23084)
    non_verifies: list[str] = []
    assert verifier.verifier_depot(depot, non_verifies) == []
    assert len(non_verifies) == 1 and REL in non_verifies[0]
    assert verifier.main(["--racine", str(depot)]) == 0
    sortie = capsys.readouterr().out
    assert "NON VÉRIFIÉ" in sortie and REL in sortie
    assert "1 fichier(s) non vérifié(s)" in sortie


def test_un_pointeur_lfs_mal_forme_est_une_faute(tmp_path):
    for i, contenu in enumerate((
        b"version https://git-lfs.github.com/spec/v1\noid sha256:pas-un-hash\nsize 23084\n",
        b"version https://git-lfs.github.com/spec/v1\noid sha256:" + b"a" * 64 + b"\nsize 0\n",
        b"version https://git-lfs.github.com/spec/v1\n" + b"x" * 2000,
    )):
        depot = _depot_avec(tmp_path / str(i), contenu)
        fautes = verifier.verifier_depot(depot, [])
        assert any("pointeur Git LFS" in f for f in fautes), (contenu[:60], fautes)


def test_un_vrai_wav_n_est_pas_un_pointeur(tmp_path):
    from outils.assets import audio_pipeline
    wav = audio_pipeline.produire_sfx({"preset": "impact"}, tmp_path / "impact.wav", variations=1)[0]
    assert verifier.pointeur_lfs(wav) is None
