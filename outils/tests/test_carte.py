"""La carte des temps d'un morceau de synthèse : chaque vrai temps à moins de 5 ms du temps de la carte."""

import re

import numpy as np
import pytest

from outils import carte
from outils.tempo import MorceauRefuse, mesurer
from outils.tests.synthese import fabriquer

# Ce que la fiche promet : chaque temps de la carte à moins de 5 ms du vrai.
ECART_MAX = 0.005
_NOMBRE = re.compile(r"-?\d+(\.\d+)?")


def _lire(texte: str) -> tuple[float, float]:
    """(tempo, decalage) d'une carte à tempo constant, lue selon docs/REGLES.md :
    `#` ouvre un commentaire, une clé en minuscules et une valeur par ligne, un
    nombre à point décimal ; une carte à tempo constant n'a pas de `temps`."""
    valeurs: dict[str, float] = {}
    for ligne in texte.splitlines():
        mots = ligne.split("#", 1)[0].split()
        if not mots:
            continue
        cle, *nombres = mots
        assert cle in ("tempo", "decalage"), f"clé inattendue : {ligne!r}"
        assert cle not in valeurs, f"« {cle} » donné deux fois"
        assert len(nombres) == 1, f"« {cle} » attend une seule valeur : {ligne!r}"
        assert _NOMBRE.fullmatch(nombres[0]), f"nombre hors du format de la carte : {nombres[0]!r}"
        valeurs[cle] = float(nombres[0])
    assert set(valeurs) == {"tempo", "decalage"}
    assert valeurs["tempo"] > 0 and valeurs["decalage"] >= 0
    return valeurs["tempo"], valeurs["decalage"]


def _ecart_max(texte: str, vrais: np.ndarray) -> float:
    """Le plus grand écart entre un vrai temps et le temps de même indice de la carte, calculé depuis k."""
    tempo, decalage = _lire(texte)
    k = np.arange(vrais.size)
    return float(np.max(np.abs(decalage + k * 60.0 / tempo - vrais)))


def _decouper(signal, frequence, dossier):
    """Mesure puis écrit la carte : ce que la découpe fait d'un morceau."""
    return carte.ecrire(mesurer(signal, frequence), dossier / "carte.txt", nom="essai")


CAS = [
    dict(frequence=48_000, tempo=120.0),
    dict(frequence=44_100, tempo=137.3, decalage=0.3712),
    dict(frequence=48_000, tempo=128.0, bruit_placement_ms=2.0, graine=3),
]


@pytest.mark.parametrize("reglages", CAS, ids=["120_bpm_48k", "137_3_bpm_44k_decale", "128_bpm_bruit_2_ms"])
def test_chaque_temps_de_la_carte_tombe_a_moins_de_5_ms_du_vrai(reglages, tmp_path):
    morceau = fabriquer(duree=120.0, **reglages)
    assert morceau.temps.size > 200
    chemin = _decouper(morceau.signal, morceau.frequence, tmp_path)
    texte = chemin.read_text(encoding="utf-8")
    ecart = _ecart_max(texte, morceau.temps)
    assert ecart < ECART_MAX, f"un temps de la carte est à {ecart * 1000:.2f} ms du vrai"


def test_un_tempo_faux_de_0_01_battement_par_minute_sort_des_5_ms(tmp_path):
    # La preuve peut échouer : sur 120 s, 0,01 battement par minute d'erreur décale le dernier temps d'environ 10 ms.
    morceau = fabriquer(duree=120.0, tempo=120.0)
    texte = _decouper(morceau.signal, morceau.frequence, tmp_path).read_text(encoding="utf-8")
    tempo, _ = _lire(texte)
    faux = re.sub(r"^tempo .*$", f"tempo {carte.nombre(tempo + 0.01)}", texte, flags=re.MULTILINE)
    assert _ecart_max(texte, morceau.temps) < ECART_MAX
    assert _ecart_max(faux, morceau.temps) > ECART_MAX


def test_la_carte_n_a_que_tempo_et_decalage_et_resume_la_mesure_en_commentaires(tmp_path):
    morceau = fabriquer(duree=30.0, tempo=150.0, decalage=0.2)
    chemin = _decouper(morceau.signal, morceau.frequence, tmp_path)
    brut = chemin.read_bytes()
    assert brut.endswith(b"\n") and b"\r" not in brut
    texte = brut.decode("utf-8")
    cles = [l.split()[0] for l in texte.splitlines() if l.split("#", 1)[0].strip()]
    assert cles == ["tempo", "decalage"]
    commentaires = [l for l in texte.splitlines() if l.startswith("#")]
    assert any("essai" in l for l in commentaires)
    assert any("dérive" in l and "seuil" in l for l in commentaires)
    tempo, decalage = _lire(texte)
    assert tempo == pytest.approx(150.0, abs=0.01)
    assert decalage == pytest.approx(0.2, abs=0.002)


def test_le_debut_du_son_avant_le_premier_temps_n_est_pas_compte_comme_un_temps(tmp_path):
    # La basse et la nappe sonnent dès le premier échantillon ; le premier temps tombe 0,41 s plus tard.
    morceau = fabriquer(duree=30.0, tempo=132.0, decalage=0.41)
    mesure = mesurer(morceau.signal, morceau.frequence)
    assert mesure.vus.size == morceau.temps.size
    assert int(mesure.vus.sum()) == morceau.temps.size and not mesure.ecartes.any()
    assert mesure.decalage == pytest.approx(0.41, abs=0.002)


def test_un_morceau_mono_se_mesure_comme_un_morceau_stereo(tmp_path):
    morceau = fabriquer(duree=30.0, frequence=44_100, tempo=100.0)
    chemin = _decouper(morceau.signal.mean(axis=1), morceau.frequence, tmp_path)
    assert _ecart_max(chemin.read_text(encoding="utf-8"), morceau.temps) < ECART_MAX


def test_un_morceau_vide_est_refuse_sans_carte(tmp_path):
    morceau = fabriquer(duree=0.0)
    with pytest.raises(MorceauRefuse, match="vide"):
        _decouper(morceau.signal, morceau.frequence, tmp_path)
    assert list(tmp_path.iterdir()) == []


def test_un_morceau_muet_est_refuse_sans_carte(tmp_path):
    with pytest.raises(MorceauRefuse, match="muet"):
        _decouper(np.zeros((48_000 * 10, 2)), 48_000, tmp_path)
    assert list(tmp_path.iterdir()) == []


def test_un_morceau_sans_attaque_n_a_pas_de_carte(tmp_path):
    # Une nappe seule : du son, mais aucun temps à suivre.
    morceau = fabriquer(duree=30.0)
    with pytest.raises(MorceauRefuse):
        _decouper(morceau.couches["nappe"], morceau.frequence, tmp_path)
    assert list(tmp_path.iterdir()) == []


@pytest.mark.parametrize("valeur,attendu", [(120.0, "120"), (0.0, "0"), (-0.0, "0"), (1e-12, "0"),
                                            (137.3, "137.3"), (0.3712, "0.3712"), (1e7 + 0.5, "10000000.5")])
def test_un_nombre_de_la_carte_a_un_point_et_pas_d_exposant(valeur, attendu):
    assert carte.nombre(valeur) == attendu


def test_un_nombre_infini_n_entre_pas_dans_la_carte():
    with pytest.raises(ValueError):
        carte.nombre(float("inf"))
