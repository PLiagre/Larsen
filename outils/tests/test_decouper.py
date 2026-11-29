"""La commande de découpe : son relevé, ses fichiers et ses codes de sortie. Tout s'écrit dans `tmp_path`."""

import re

import numpy as np
import pytest
import soundfile as sf

from outils import decouper, pistes
from outils.reglages import charger
from outils.tests.substituts import Partage
from outils.tests.synthese import ecrire, fabriquer

REGLAGES = charger()
SIX = {"percussions.wav", "basse.wav", "voix.wav", "reste.wav", "carte.txt", "releve.txt"}


@pytest.fixture
def sans_demucs(monkeypatch):
    """Construire Demucs fait échouer le test : la commande ne doit pas en avoir besoin."""
    def interdit(*_, **__):
        raise AssertionError("Demucs a été construit")
    monkeypatch.setattr(pistes, "Demucs", interdit)


def _ligne(texte: str, cle: str) -> str:
    return next(l for l in texte.splitlines() if l.startswith(cle))


def test_un_morceau_a_tempo_constant_donne_le_code_0_ses_six_fichiers_et_son_releve(tmp_path, capsys, sans_demucs):
    morceau = ecrire(fabriquer(duree=40.0, tempo=128.0, decalage=0.25), tmp_path / "depot", nom="essai.wav")
    sortie = tmp_path / "morceaux"
    separateur = Partage(frequence=44_100)
    assert decouper.main([str(morceau.parent), "--sortie", str(sortie)], separateur=separateur) == 0
    imprime = capsys.readouterr().out
    assert {p.name for p in (sortie / "essai").iterdir()} == SIX
    assert sorted(p.name for p in sortie.iterdir()) == ["essai"]
    releve = (sortie / "essai" / "releve.txt").read_text(encoding="utf-8")
    assert imprime == releve
    assert float(re.search(r"([\d.]+) battements", _ligne(releve, "tempo trouvé")).group(1)) == pytest.approx(128.0, abs=0.01)
    assert float(re.search(r"([\d.]+) s", _ligne(releve, "premier temps")).group(1)) == pytest.approx(0.25, abs=0.002)
    derive = float(re.search(r"([\d.]+) ms", _ligne(releve, "dérive")).group(1))
    assert derive < REGLAGES.seuil_derive_ms
    assert f"seuil {REGLAGES.seuil_derive_ms:g} ms" in releve
    assert _ligne(releve, "verdict").endswith("accepté")
    assert "1920000 échantillons à 48000 par seconde, 2 canaux" in _ligne(releve, "durée")
    for nom in ("percussions", "basse", "voix", "reste"):
        info = sf.info(sortie / "essai" / f"{nom}.wav")
        assert (info.frames, info.samplerate, info.channels) == (40 * 48_000, 48_000, 2)
        assert f"{nom}.wav" in releve
    assert "calage de leur somme (échantillons) : 0 à" in releve


def test_un_morceau_qui_glisse_donne_le_code_1_sans_pistes_et_le_releve_dit_la_derive(tmp_path, capsys, sans_demucs):
    morceau = ecrire(fabriquer(duree=60.0, tempo=120.0, tempo_final=123.0), tmp_path, nom="glisse.wav")
    separateur = Partage()
    assert decouper.main([str(morceau), "--sortie", str(tmp_path / "morceaux")], separateur=separateur) == 1
    imprime = capsys.readouterr().out
    assert separateur.recu is None, "un morceau refusé ne se sépare pas"
    assert not (tmp_path / "morceaux").exists()
    derive = float(re.search(r"([\d.]+) ms", _ligne(imprime, "dérive")).group(1))
    assert derive > 2 * REGLAGES.seuil_derive_ms
    verdict = _ligne(imprime, "verdict")
    assert "refusé" in verdict and f"{derive:.1f} ms" in verdict


def test_un_fichier_illisible_donne_le_code_2_dans_le_releve(tmp_path, capsys, sans_demucs):
    faux = tmp_path / "faux.wav"
    faux.write_bytes(b"RIFF n'importe quoi")
    assert decouper.main([str(faux), "--sortie", str(tmp_path / "morceaux")], separateur=Partage()) == 2
    assert "ne se lit pas" in _ligne(capsys.readouterr().out, "verdict")
    pointeur = tmp_path / "pointeur.wav"
    pointeur.write_text("version https://git-lfs.github.com/spec/v1\noid sha256:" + "0" * 64 + "\nsize 9\n")
    assert decouper.main([str(pointeur), "--sortie", str(tmp_path / "morceaux")], separateur=Partage()) == 2
    assert "git lfs pull" in capsys.readouterr().out
    assert not (tmp_path / "morceaux").exists()


def test_un_morceau_ni_mono_ni_stereo_donne_le_code_2_sans_rien_ecrire(tmp_path, capsys, sans_demucs):
    morceau = fabriquer(duree=40.0)
    chemin = tmp_path / "six.wav"
    sf.write(chemin, np.tile(morceau.signal, (1, 3)), morceau.frequence, subtype="PCM_16")
    separateur = Partage()
    assert decouper.main([str(chemin), "--sortie", str(tmp_path / "morceaux")], separateur=separateur) == 2
    assert "6 canaux" in _ligne(capsys.readouterr().out, "verdict")
    assert separateur.recu is None and not (tmp_path / "morceaux").exists()


def test_un_argument_faux_ou_un_dossier_vide_donne_le_code_2(tmp_path, capsys, sans_demucs):
    with pytest.raises(SystemExit) as sortie:
        decouper.main(["--inconnu"])
    assert sortie.value.code == 2
    assert "argument refusé" in capsys.readouterr().err
    (tmp_path / "vide").mkdir()
    assert decouper.main([str(tmp_path / "vide")], separateur=Partage()) == 2
    assert "aucun morceau" in capsys.readouterr().err
    assert decouper.main([str(tmp_path / "absent.wav"), "--sortie", str(tmp_path / "m")], separateur=Partage()) == 2


def test_un_morceau_refuse_parmi_d_autres_donne_le_code_1_et_le_releve_de_chacun(tmp_path, capsys, sans_demucs):
    depot = tmp_path / "depot"
    ecrire(fabriquer(duree=40.0, tempo=110.0), depot, nom="a-bon.wav")
    ecrire(fabriquer(duree=60.0, tempo=120.0, tempo_final=123.0), depot, nom="b-glisse.wav")
    sortie = tmp_path / "morceaux"
    assert decouper.main([str(depot), "--sortie", str(sortie)], separateur=Partage()) == 1
    imprime = capsys.readouterr().out
    assert [l.split()[-1] for l in imprime.splitlines() if l.startswith("verdict")][0] == "accepté"
    assert imprime.count("verdict") == 2
    assert sorted(p.name for p in sortie.iterdir()) == ["a-bon"]


def test_sans_pistes_le_releve_et_la_carte_s_ecrivent_sans_separateur(tmp_path, capsys, sans_demucs):
    morceau = ecrire(fabriquer(duree=40.0, tempo=100.0), tmp_path, nom="essai.wav")
    sortie = tmp_path / "morceaux"
    assert decouper.main([str(morceau), "--sortie", str(sortie), "--sans-pistes"]) == 0
    assert {p.name for p in (sortie / "essai").iterdir()} == {"carte.txt", "releve.txt"}
    assert "accepté" in capsys.readouterr().out


def test_un_separateur_absent_donne_le_code_2_avec_l_installation(tmp_path, capsys, monkeypatch):
    def absent(*_, **__):
        raise pistes.SeparateurAbsent("la séparation demande torch et demucs : " + pistes.INSTALLATION)
    monkeypatch.setattr(pistes, "Demucs", absent)
    morceau = ecrire(fabriquer(duree=40.0), tmp_path, nom="essai.wav")
    assert decouper.main([str(morceau), "--sortie", str(tmp_path / "morceaux")]) == 2
    assert "requirements-separation" in capsys.readouterr().err
    assert not (tmp_path / "morceaux").exists()


def test_une_nouvelle_decoupe_remplace_l_ancienne_en_entier(tmp_path, capsys, sans_demucs):
    morceau = ecrire(fabriquer(duree=40.0, tempo=100.0), tmp_path, nom="essai.wav")
    sortie = tmp_path / "morceaux"
    assert decouper.main([str(morceau), "--sortie", str(sortie)], separateur=Partage()) == 0
    (sortie / "essai" / "vieux.txt").write_text("d'avant")
    assert decouper.main([str(morceau), "--sortie", str(sortie), "--sans-pistes"]) == 0
    assert {p.name for p in (sortie / "essai").iterdir()} == {"carte.txt", "releve.txt"}
    assert sorted(p.name for p in sortie.iterdir()) == ["essai"]
