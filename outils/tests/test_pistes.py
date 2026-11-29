"""Les quatre pistes : même durée, même fréquence et mêmes canaux que l'original, au même échantillon de départ.

Les séparateurs de substitution travaillent à une autre fréquence que
l'original et rendent des échantillons de trop : l'outil doit tout ramener.
Les preuves marquées `longue` font travailler le vrai Demucs.
"""

from pathlib import Path
import time

import numpy as np
import pytest
import soundfile as sf

from outils import audio, pistes
from outils.reglages import charger
from outils.tempo import MorceauRefuse
from outils.tests.synthese import fabriquer

REGLAGES = charger()
DEPOT = Path(__file__).resolve().parents[2] / "musique" / "depot"


class _Partage:
    """Coupe le mélange en quatre parts de gains fixes, à sa propre fréquence, avec des échantillons de trop."""

    def __init__(self, frequence=44_100, canaux=2, en_trop=7, decalage_ms=0.0, gain=1.0):
        self.frequence, self.canaux = frequence, canaux
        self.en_trop, self.decalage_ms, self.gain = en_trop, decalage_ms, gain
        self.recu = None

    def separer(self, signal):
        self.recu = signal
        assert signal.ndim == 2 and signal.shape[1] == self.canaux and signal.dtype == np.float32
        x = signal.astype(np.float64)
        retard = int(round(self.decalage_ms * self.frequence / 1000.0))
        if retard:
            x = np.vstack([np.zeros((retard, self.canaux)), x[:-retard]])
        x = np.vstack([x, np.tile(x[-1:], (self.en_trop, 1))])
        parts = dict(zip(pistes.NOMS, (0.4, 0.3, 0.2, 0.1)))
        return {nom: self.gain * part * x for nom, part in parts.items()}


def _decalage_de_la_somme(original: np.ndarray, somme: np.ndarray, portee: int) -> int:
    """Le décalage, en échantillons, où culmine l'intercorrélation de la somme avec l'original, calculée ici
    directement, décalage par décalage, sur les cinq premières secondes."""
    a = original.mean(axis=1) if original.ndim == 2 else original
    b = somme.mean(axis=1) if somme.ndim == 2 else somme
    n = min(a.size, 5 * 48_000)
    a, b = a[:n], b[:n]
    valeurs = [float(np.dot(b[max(d, 0):n + min(d, 0)], a[max(-d, 0):n - max(d, 0)])) for d in range(-portee, portee + 1)]
    return int(np.argmax(valeurs)) - portee


def _relire(chemins: dict[str, Path]):
    lues = {nom: sf.read(chemin, dtype="float64", always_2d=True) for nom, chemin in chemins.items()}
    return {nom: x for nom, (x, _) in lues.items()}, {nom: f for nom, (_, f) in lues.items()}


def _controler(original: np.ndarray, frequence: int, chemins: dict[str, Path]):
    """Les quatre fichiers relus : même nombre d'échantillons, même fréquence, mêmes canaux, somme calée."""
    assert set(chemins) == set(pistes.NOMS)
    lues, frequences = _relire(chemins)
    canaux = 1 if original.ndim == 1 else original.shape[1]
    for nom, x in lues.items():
        assert frequences[nom] == frequence, nom
        assert x.shape == (original.shape[0], canaux), nom
    somme = sum(lues.values())
    assert _decalage_de_la_somme(original, somme, portee=200) == 0
    return lues


def test_les_pistes_ont_la_duree_la_frequence_et_les_canaux_de_l_original(tmp_path):
    morceau = fabriquer(duree=45.0, frequence=48_000)
    separateur = _Partage(frequence=44_100, en_trop=7)
    resultat = pistes.separer(morceau.signal, morceau.frequence, separateur)
    assert separateur.recu.shape[0] == 45 * 44_100
    assert resultat.sous_type == "PCM_16"
    # Le début, le milieu et la fin sont regardés : 45 s font trois extraits distincts.
    assert [round(c.instant) for c in resultat.calages] == [10, 22, 35]
    assert all(c.decalage == 0 for c in resultat.calages)
    lues = _controler(morceau.signal, morceau.frequence, pistes.ecrire(resultat, tmp_path))
    assert np.corrcoef(sum(lues.values())[:, 0], morceau.signal[:, 0])[0, 1] > 0.99
    assert sf.info(tmp_path / "percussions.wav").subtype == "PCM_16"


def test_un_morceau_mono_rend_quatre_pistes_mono(tmp_path):
    morceau = fabriquer(duree=8.0, frequence=44_100)
    mono = morceau.signal.mean(axis=1)
    separateur = _Partage(frequence=48_000, en_trop=3)
    resultat = pistes.separer(mono, morceau.frequence, separateur)
    assert separateur.recu.shape == (8 * 48_000, 2)
    assert all(p.shape == mono.shape for p in resultat.pistes.values())
    _controler(mono, morceau.frequence, pistes.ecrire(resultat, tmp_path))
    assert sf.info(tmp_path / "voix.wav").channels == 1


def test_un_separateur_court_est_complete_a_la_longueur_de_l_original(tmp_path):
    morceau = fabriquer(duree=6.0, frequence=48_000)

    class _Court(_Partage):
        def separer(self, signal):
            return {nom: p[:-100] for nom, p in super().separer(signal).items()}

    resultat = pistes.separer(morceau.signal, morceau.frequence, _Court(frequence=48_000, en_trop=0))
    _controler(morceau.signal, morceau.frequence, pistes.ecrire(resultat, tmp_path))
    assert np.all(resultat.pistes["basse"][-100:] == 0.0)


def test_un_separateur_qui_decale_de_10_ms_est_refuse_avec_le_decalage(tmp_path):
    morceau = fabriquer(duree=10.0, frequence=48_000)
    with pytest.raises(MorceauRefuse, match=r"pas calées.*\(10\.00 ms\)"):
        pistes.separer(morceau.signal, morceau.frequence, _Partage(frequence=44_100, decalage_ms=10.0))
    # Le contrôle du test voit le même défaut : il peut échouer.
    retard = 480
    somme = np.vstack([np.zeros((retard, 2)), morceau.signal[:-retard]])
    assert _decalage_de_la_somme(morceau.signal, somme, portee=1000) == retard


def test_des_pistes_au_dela_de_la_pleine_echelle_passent_toutes_en_flottant(tmp_path):
    morceau = fabriquer(duree=5.0, frequence=48_000)
    resultat = pistes.separer(morceau.signal, morceau.frequence, _Partage(frequence=48_000, gain=4.0))
    assert np.max(np.abs(resultat.pistes["percussions"])) > 1.0
    assert resultat.sous_type == "FLOAT"
    chemins = pistes.ecrire(resultat, tmp_path)
    assert {sf.info(c).subtype for c in chemins.values()} == {"FLOAT"}
    lues, _ = _relire(chemins)
    assert np.max(np.abs(lues["percussions"])) > 1.0


def test_un_separateur_qui_ne_rend_pas_les_quatre_pistes_est_refuse():
    morceau = fabriquer(duree=3.0)

    class _Trois(_Partage):
        def separer(self, signal):
            sorties = super().separer(signal)
            del sorties["voix"]
            return sorties

    with pytest.raises(ValueError, match="voix"):
        pistes.separer(morceau.signal, morceau.frequence, _Trois())


def test_un_morceau_vide_n_a_pas_de_pistes():
    with pytest.raises(MorceauRefuse, match="vide"):
        pistes.separer(np.zeros((0, 2)), 48_000, _Partage())


def test_un_pointeur_lfs_est_refuse_avec_la_consigne_qui_le_tire(tmp_path):
    chemin = tmp_path / "morceau.wav"
    chemin.write_text("version https://git-lfs.github.com/spec/v1\noid sha256:" + "0" * 64 + "\nsize 123\n")
    with pytest.raises(audio.MorceauIllisible, match="git lfs pull"):
        audio.lire(chemin)


def test_sans_torch_ni_demucs_le_separateur_dit_comment_l_installer(monkeypatch):
    monkeypatch.setitem(__import__("sys").modules, "demucs", None)
    with pytest.raises(pistes.SeparateurAbsent, match="requirements-separation"):
        pistes.Demucs("htdemucs")


def _demucs():
    try:
        return pistes.Demucs(REGLAGES.modele_separation)
    except pistes.SeparateurAbsent as e:
        pytest.fail(f"la preuve longue demande le vrai séparateur : {e}")


@pytest.mark.longue
def test_demucs_separe_un_morceau_de_synthese_en_pistes_calees(tmp_path):
    morceau = fabriquer(duree=20.0, frequence=48_000)
    separateur = _demucs()
    debut = time.perf_counter()
    resultat = pistes.separer(morceau.signal, morceau.frequence, separateur)
    print(f"séparation de {morceau.signal.shape[0] / morceau.frequence:.0f} s en {time.perf_counter() - debut:.1f} s")
    lues = _controler(morceau.signal, morceau.frequence, pistes.ecrire(resultat, tmp_path))
    caisse = morceau.couches["grosse_caisse"][:, 0]

    def part_de_caisse(x):
        return abs(float(np.corrcoef(x[:, 0], caisse)[0, 1]))

    parts = {nom: part_de_caisse(x) for nom, x in lues.items()}
    assert max(parts, key=parts.get) == "percussions", parts
    assert parts["percussions"] > 0.8, parts


def _morceaux_deposes() -> list[Path]:
    if not DEPOT.is_dir():
        return []
    return sorted(p for p in DEPOT.iterdir() if p.suffix.lower() in audio.EXTENSIONS)


@pytest.mark.longue
def test_demucs_separe_chaque_morceau_depose(tmp_path):
    deposes = _morceaux_deposes()
    if not deposes:
        pytest.fail(f"aucun morceau dans {DEPOT} : un échantillon vide ne prouve rien. "
                    f"Dépose un morceau ({', '.join(audio.EXTENSIONS)}), puis rejoue.")
    separateur = _demucs()
    for chemin in deposes:
        signal, frequence = audio.lire(chemin)
        resultat = pistes.separer(signal, frequence, separateur)
        _controler(signal, frequence, pistes.ecrire(resultat, tmp_path / chemin.stem))
