"""La fabrique de morceaux de synthèse : ses vrais temps sont ceux de la loi, et le signal les porte."""

import math

import numpy as np
import pytest
import soundfile as sf

from outils.tests.synthese import ecrire, fabriquer


def _phase(tau, tempo, tempo_final, duree_utile):
    return (tempo * tau + (tempo_final - tempo) * tau**2 / (2.0 * duree_utile)) / 60.0


@pytest.mark.parametrize(
    "reglages",
    [
        dict(frequence=48_000, tempo=120.0, decalage=0.0),
        dict(frequence=44_100, tempo=137.3, decalage=0.3712),
        dict(frequence=48_000, tempo=120.0, decalage=0.0, bruit_placement_ms=2.0, graine=5),
    ],
    ids=["120_bpm", "137_3_bpm_decale", "bruit_2_ms"],
)
def test_chaque_vrai_temps_tombe_sur_une_attaque_de_grosse_caisse(reglages):
    duree = 20.0
    morceau = fabriquer(duree=duree, **reglages)
    frequence = morceau.frequence
    attendu = math.ceil((duree - reglages["decalage"]) * reglages["tempo"] / 60.0)
    assert len(morceau.temps) == attendu
    assert attendu > 30

    caisse = morceau.couches["grosse_caisse"][:, 0]
    milliseconde = frequence // 1000
    for t in morceau.temps:
        premier = math.ceil(t * frequence)
        assert premier < len(caisse)
        avant = caisse[max(premier - milliseconde, 0):premier]
        assert avant.size > 0 or premier == 0  # le premier temps peut tomber à l'échantillon 0
        assert np.all(avant == 0.0), f"du son avant l'attaque du temps {t}"
        assert abs(caisse[premier]) >= 0.5, f"pas d'attaque franche au temps {t}"
        assert (premier / frequence - t) < 1.0 / frequence


@pytest.mark.parametrize("depart,arrivee", [(120.0, 126.0), (126.0, 120.0)])
def test_le_tempo_qui_glisse_allonge_ou_raccourcit_chaque_ecart(depart, arrivee):
    morceau = fabriquer(duree=30.0, tempo=depart, tempo_final=arrivee)
    ecarts = np.diff(morceau.grille)
    assert len(ecarts) > 50
    if arrivee > depart:
        assert np.all(np.diff(ecarts) < 0)
    else:
        assert np.all(np.diff(ecarts) > 0)
    assert ecarts[0] == pytest.approx(60.0 / depart, rel=5e-3)
    assert ecarts[-1] == pytest.approx(60.0 / arrivee, rel=5e-3)


def test_la_grille_qui_glisse_est_la_racine_exacte_de_la_phase():
    decalage, duree = 0.8, 40.0
    morceau = fabriquer(duree=duree, decalage=decalage, tempo=100.0, tempo_final=170.0)
    assert len(morceau.grille) > 80
    phases = _phase(morceau.grille - decalage, 100.0, 170.0, duree - decalage)
    assert np.allclose(phases, np.arange(len(morceau.grille)), atol=1e-9, rtol=0)
    assert morceau.grille[0] == decalage


def test_le_bruit_de_placement_est_borne_et_reproductible():
    reglages = dict(duree=20.0, tempo=150.0, bruit_placement_ms=3.0, graine=11)
    morceau = fabriquer(**reglages)
    ecart = morceau.temps - morceau.grille
    assert np.max(np.abs(ecart)) <= 0.003
    assert np.max(np.abs(ecart)) > 0.0
    assert np.all(np.diff(morceau.temps) > 0)
    assert np.array_equal(fabriquer(**reglages).temps, morceau.temps)
    assert not np.array_equal(fabriquer(**{**reglages, "graine": 12}).temps, morceau.temps)
    sans_bruit = fabriquer(duree=20.0, tempo=150.0)
    assert np.array_equal(sans_bruit.temps, sans_bruit.grille)


def test_le_bruit_de_placement_ne_rend_jamais_un_temps_negatif():
    morceau = fabriquer(duree=5.0, decalage=0.0, bruit_placement_ms=5.0, graine=2)
    assert np.all(morceau.temps >= 0.0)


def test_un_morceau_de_duree_nulle_est_vide():
    morceau = fabriquer(duree=0.0)
    assert morceau.signal.shape == (0, 2)
    assert len(morceau.temps) == 0
    assert len(morceau.grille) == 0
    assert all(couche.shape == (0, 2) for couche in morceau.couches.values())


@pytest.mark.parametrize("reglages", [dict(), dict(tempo=170.0, bruit_placement_ms=2.0), dict(tempo=90.0, tempo_final=170.0)])
def test_le_signal_est_la_somme_des_couches_et_ne_sature_pas(reglages):
    morceau = fabriquer(duree=15.0, **reglages)
    assert set(morceau.couches) == {"grosse_caisse", "basse", "nappe", "bruit"}
    somme = np.zeros_like(morceau.signal)
    for couche in morceau.couches.values():
        assert couche.shape == morceau.signal.shape
        somme = somme + couche
    assert np.array_equal(somme, morceau.signal)
    assert morceau.signal.shape[1] == 2
    assert 0.5 < np.max(np.abs(morceau.signal)) <= 0.9
    # Aucune couche n'est muette, et la grosse caisse domine.
    niveaux = {nom: np.sqrt(np.mean(c**2)) for nom, c in morceau.couches.items()}
    assert all(v > 0 for v in niveaux.values())
    assert max(np.max(np.abs(c)) for c in (morceau.couches["basse"], morceau.couches["nappe"])) < np.max(
        np.abs(morceau.couches["grosse_caisse"])
    )


def test_la_basse_change_de_note_sans_clic():
    morceau = fabriquer(duree=10.0, tempo=120.0)
    basse = morceau.couches["basse"][:, 0]
    saut = np.max(np.abs(np.diff(basse)))
    # Une sinusoïde à 82 Hz de niveau 0,12 avance au plus de 0,12 * 2π * 82 / 48 000 par échantillon.
    assert saut < 0.12 * 2 * np.pi * 82.5 / 48_000 * 1.01


def test_le_morceau_ecrit_se_relit_a_l_identique(tmp_path):
    morceau = fabriquer(duree=5.0, frequence=44_100, tempo=140.0)
    chemin = ecrire(morceau, tmp_path / "sous" / "dossier", nom="essai.wav")
    assert chemin == tmp_path / "sous" / "dossier" / "essai.wav"
    assert chemin.is_file()
    relu, frequence = sf.read(chemin, dtype="float64")
    assert frequence == morceau.frequence
    assert relu.shape == morceau.signal.shape
    assert relu.shape[1] == 2
    assert np.max(np.abs(relu - morceau.signal)) <= 1.0 / 32768.0
    assert np.max(np.abs(relu)) > 0.5


@pytest.mark.parametrize(
    "reglages",
    [
        dict(duree=-1.0),
        dict(frequence=0),
        dict(frequence=-48_000),
        dict(tempo=0.0),
        dict(tempo=-120.0),
        dict(tempo=120.0, tempo_final=0.0),
        dict(decalage=-0.1),
        dict(bruit_placement_ms=-1.0),
        dict(tempo=120.0, bruit_placement_ms=300.0),
        dict(graine=-1),
    ],
)
def test_les_entrees_invalides_levent_une_erreur(reglages):
    with pytest.raises(ValueError):
        fabriquer(**{"duree": 2.0, **reglages})
