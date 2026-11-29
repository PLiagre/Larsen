"""La dérive d'un morceau : un tempo qui glisse est refusé avec son chiffre ; un tempo constant passe."""

import dataclasses
import re

import numpy as np
import pytest

from outils import carte
from outils.reglages import charger
from outils.tempo import MorceauRefuse, mesurer
from outils.tests.synthese import fabriquer

REGLAGES = charger()


def _derive_des_vrais_temps(temps: np.ndarray, fenetre: int) -> float:
    """La dérive telle que docs/REGLES.md la définit, calculée sur les vrais temps
    du morceau : l'écart médian à la droite des moindres carrés, sur chaque
    fenêtre de `fenetre` temps consécutifs ; la plus grande, en ms."""
    k = np.arange(temps.size)
    pente, origine = np.polyfit(k, temps, 1)
    residus = temps - (origine + pente * k)
    return 1000.0 * max(abs(float(np.median(residus[d:d + fenetre]))) for d in range(temps.size - fenetre + 1))


def test_un_tempo_qui_glisse_est_refuse_et_le_message_dit_la_derive(tmp_path):
    morceau = fabriquer(duree=60.0, tempo=120.0, tempo_final=123.0)
    attendue = _derive_des_vrais_temps(morceau.temps, REGLAGES.fenetre_derive_temps)
    assert attendue > 2 * REGLAGES.seuil_derive_ms
    mesure = mesurer(morceau.signal, morceau.frequence)
    with pytest.raises(MorceauRefuse) as refus:
        carte.ecrire(mesure, tmp_path / "carte.txt")
    assert list(tmp_path.iterdir()) == []
    assert refus.value.derive_ms == pytest.approx(attendue, rel=0.2)
    message = str(refus.value)
    chiffres = [float(x) for x in re.findall(r"(\d+(?:\.\d+)?) ms", message)]
    assert chiffres[0] == pytest.approx(attendue, rel=0.2), message
    assert f"{REGLAGES.seuil_derive_ms:g} ms" in message


def test_le_seuil_de_derive_se_lit_dans_les_reglages():
    # Deux glissements choisis depuis le seuil de la donnée : l'un en donne la moitié, l'autre le double.
    unite = _derive_des_vrais_temps(fabriquer(duree=60.0, tempo=120.0, tempo_final=121.0).temps,
                                    REGLAGES.fenetre_derive_temps)
    for facteur, refuse in ((0.5, False), (2.0, True)):
        glissement = facteur * REGLAGES.seuil_derive_ms / unite
        morceau = fabriquer(duree=60.0, tempo=120.0, tempo_final=120.0 + glissement)
        attendue = _derive_des_vrais_temps(morceau.temps, REGLAGES.fenetre_derive_temps)
        assert attendue == pytest.approx(facteur * REGLAGES.seuil_derive_ms, rel=0.1)
        mesure = mesurer(morceau.signal, morceau.frequence)
        assert (mesure.refus is not None) is refuse, f"dérive {mesure.derive_ms:.2f} ms, attendue {attendue:.2f} ms"
    # Le même morceau qui glisse passe sous un seuil plus large : le seuil vient bien de la donnée.
    morceau = fabriquer(duree=60.0, tempo=120.0, tempo_final=123.0)
    large = dataclasses.replace(REGLAGES, seuil_derive_ms=500.0)
    assert mesurer(morceau.signal, morceau.frequence).refus is not None
    assert mesurer(morceau.signal, morceau.frequence, large).refus is None


@pytest.mark.parametrize("bruit_ms", [2.0, 3.0])
def test_un_tempo_constant_avec_du_bruit_de_placement_est_accepte(bruit_ms, tmp_path):
    morceau = fabriquer(duree=60.0, tempo=128.0, bruit_placement_ms=bruit_ms, graine=7)
    mesure = mesurer(morceau.signal, morceau.frequence)
    assert mesure.refus is None
    assert mesure.derive_ms < bruit_ms
    assert mesure.tempo == pytest.approx(128.0, abs=0.01)
    assert carte.ecrire(mesure, tmp_path / "carte.txt").is_file()


def test_un_coup_isole_hors_du_temps_est_ecarte_sans_faire_refuser_le_morceau():
    # La grosse caisse du temps 50 tombe 40 ms trop tard : un accident, pas un tempo qui flotte.
    morceau = fabriquer(duree=60.0, tempo=120.0)
    caisse = morceau.couches["grosse_caisse"].copy()
    debut = int(np.ceil(morceau.temps[50] * morceau.frequence))
    longueur = int(0.1 * morceau.frequence)
    coup = caisse[debut:debut + longueur].copy()
    caisse[debut:debut + longueur] = 0.0
    tard = debut + int(0.04 * morceau.frequence)
    caisse[tard:tard + longueur] = coup
    mesure = mesurer(morceau.signal - morceau.couches["grosse_caisse"] + caisse, morceau.frequence)
    assert mesure.refus is None
    assert np.flatnonzero(mesure.ecartes).tolist() == [50]
    assert mesure.derive_ms < 1.0
