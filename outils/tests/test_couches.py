"""Un morceau déposé en couches : chaque piste du jeu est la somme des fichiers de sa couche, sans séparation.

Les dépôts sont de synthèse, écrits dans `tmp_path` : on connaît les vrais
temps et ce que chaque fichier contient. Un refus ne doit rien écrire.
"""

from pathlib import Path

import numpy as np
import pytest
import soundfile as sf

from outils import carte, couches, pistes
from outils.audio import MorceauIllisible
from outils.reglages import charger
from outils.tempo import mesurer
from outils.tests.synthese import RANGEMENT, deposer_en_couches, fabriquer
from outils.tests.test_carte import ECART_MAX, _ecart_max

REGLAGES = charger()
# Un pas de quantification d'un WAV 16 bits.
PAS = 2.0 ** -15


def _relu(dossier: Path, nom: str) -> np.ndarray:
    return sf.read(dossier / nom, dtype="float64", always_2d=True)[0]


def _attendue(dossier: Path, noms) -> np.ndarray:
    """La somme des fichiers relus, calculée ici, sans passer par l'outil."""
    return sum(_relu(dossier, nom) for nom in noms)


def _decouper(dossier: Path) -> couches.Assemblage:
    return couches.assembler(dossier, couches.lire(dossier), REGLAGES)


def _etat(dossier: Path) -> dict[str, tuple[int, int]]:
    """Ce que le dossier contient : un refus ne doit rien y changer."""
    return {p.name: (p.stat().st_size, p.stat().st_mtime_ns) for p in sorted(dossier.iterdir())}


@pytest.fixture(scope="module")
def essai(tmp_path_factory):
    """120 s à 120 battements par minute, 48 000 échantillons par seconde, en stéréo, déposées en cinq fichiers."""
    morceau = fabriquer(duree=120.0, frequence=48_000, tempo=120.0, decalage=0.25)
    depot = deposer_en_couches(morceau, tmp_path_factory.mktemp("depot") / "essai",
                               temps_par_mesure=REGLAGES.temps_par_mesure)
    return morceau, depot, _decouper(depot.dossier)


# --- les quatre pistes ---------------------------------------------------------------------------------------------

def test_les_quatre_pistes_des_couches_ont_la_duree_la_frequence_et_les_canaux_du_depot(essai):
    morceau, _, assemblage = essai
    assert couches.COUCHES == ("percussions", "basse", "reste", "voix")
    assert assemblage.pistes.frequence == 48_000
    assert set(assemblage.pistes.pistes) == set(pistes.NOMS)
    for nom in couches.COUCHES:
        assert assemblage.pistes.pistes[nom].shape == (120 * 48_000, 2), nom
    assert assemblage.complete == 0


@pytest.mark.parametrize("rangement", [
    RANGEMENT,
    {1: ("basse.wav",), 2: ("grosse caisse.wav",), 3: ("choeur.wav", "bruit.wav"), 4: ("nappe.wav",)},
], ids=["rangement_du_depot", "rangement_permute"])
def test_chaque_piste_des_couches_est_la_somme_des_fichiers_que_couches_txt_y_range(tmp_path, rangement):
    morceau = fabriquer(duree=20.0, tempo=120.0)
    depot = deposer_en_couches(morceau, tmp_path / "essai", rangement=rangement)
    assemblage = _decouper(depot.dossier)
    attendues = {couches.COUCHES[k - 1]: _attendue(depot.dossier, noms) for k, noms in rangement.items()}
    for nom, piste in assemblage.pistes.pistes.items():
        assert np.array_equal(piste, attendues[nom]), nom
        # Chaque couche diffère des autres : un fichier rangé ailleurs que dans sa couche se voit.
        for autre, attendue in attendues.items():
            if autre != nom:
                assert np.max(np.abs(piste - attendue)) > 100 * PAS, (nom, autre)


def test_la_somme_des_pistes_des_couches_est_celle_des_fichiers_a_l_echantillon_pres(essai, tmp_path):
    _, depot, assemblage = essai
    ecrites = pistes.ecrire(assemblage.pistes, tmp_path)
    somme = sum(_relu(tmp_path, p.name) for p in ecrites.values())
    fichiers = _attendue(depot.dossier, [n for noms in RANGEMENT.values() for n in noms])
    assert somme.shape == fichiers.shape
    assert np.max(np.abs(somme - fichiers)) <= len(couches.COUCHES) * PAS
    calages = pistes.decalages(fichiers, somme, 48_000, REGLAGES)
    assert len(calages) == 3 and all(c.decalage == 0 for c in calages)


def test_chaque_temps_de_la_carte_des_couches_tombe_a_moins_de_5_ms_du_vrai(essai, tmp_path):
    morceau, _, assemblage = essai
    mesure = mesurer(assemblage.somme, assemblage.pistes.frequence, REGLAGES)
    assert mesure.refus is None
    texte = carte.ecrire(mesure, tmp_path / "carte.txt", nom="essai").read_text(encoding="utf-8")
    ecart = _ecart_max(texte, morceau.temps)
    assert ecart < ECART_MAX, f"un temps de la carte est à {ecart * 1000:.2f} ms du vrai"


def test_un_fichier_ecarte_n_entre_dans_aucune_piste(tmp_path):
    morceau = fabriquer(duree=20.0, tempo=120.0)
    texte = "couche 1 : grosse caisse.wav bruit.wav\ncouche 2 : basse.wav\ncouche 3 : nappe.wav\n" \
            "couche 4 : choeur.wav\necarte : brouillon.wav\n"
    depot = deposer_en_couches(morceau, tmp_path / "essai", couches_txt=texte)
    sf.write(depot.dossier / "brouillon.wav", morceau.signal, morceau.frequence, subtype="PCM_16")
    rangement = couches.lire(depot.dossier)
    assert rangement.ecartes == ("brouillon.wav",)
    assemblage = couches.assembler(depot.dossier, rangement, REGLAGES)
    fichiers = _attendue(depot.dossier, [n for noms in RANGEMENT.values() for n in noms])
    assert np.array_equal(assemblage.somme, fichiers)


def test_un_fichier_des_couches_plus_court_de_30_ms_est_complete_de_silence(tmp_path):
    morceau = fabriquer(duree=20.0, tempo=120.0)
    depot = deposer_en_couches(morceau, tmp_path / "essai")
    court = 30 * 48
    sf.write(depot.dossier / "basse.wav", morceau.couches["basse"][:-court], 48_000, subtype="PCM_16")
    assemblage = _decouper(depot.dossier)
    assert assemblage.complete == court
    basse = assemblage.pistes.pistes["basse"]
    assert basse.shape == morceau.signal.shape
    assert not np.any(basse[-court:])
    assert np.array_equal(basse[:-court], _relu(depot.dossier, "basse.wav"))


# --- les refus -----------------------------------------------------------------------------------------------------

_LIGNES = ["couche 1 : grosse caisse.wav bruit.wav", "couche 2 : basse.wav", "couche 3 : nappe.wav",
           "couche 4 : choeur.wav"]


def _texte(*remplace: tuple[int, str | None], ajoute: str = "") -> str:
    lignes = list(_LIGNES)
    for i, ligne in remplace:
        lignes[i] = ligne
    return "\n".join(l for l in lignes if l is not None) + "\n" + ajoute


@pytest.mark.parametrize("texte,raison", [
    (_texte((1, "basse : basse.wav")), r"illisible, ligne 2 : « basse » n'est ni « couche 1 » à « couche 4 », ni « ecarte »"),
    (_texte(ajoute="couche 5 : rien.wav\n"), r"illisible, ligne 5 : la couche 5 n'existe pas"),
    (_texte((3, "couche 2 : choeur.wav")), r"illisible, ligne 4 : la couche 2 est déjà donnée ligne 2"),
    (_texte((3, None)), r"illisible : il n'a pas de ligne « couche 4 »"),
    (_texte((1, "couche 2 basse.wav")), r"illisible, ligne 2 : « couche 2 basse.wav » n'a pas de « : »"),
    (_texte((2, "couche 3 : nappe.wav notes.txt")), r"illisible, ligne 3 : « notes.txt » ne finit pas par une extension lue"),
    (_texte((1, "couche 2 :"), ajoute="ecarte : basse.wav\n"), r"la couche 2 n'a aucun fichier"),
    (_texte((1, "couche 2 : basse.wav basse.wav")), r"nommé plus d'une fois.* : basse\.wav"),
    (_texte(ajoute="ecarte : nappe.wav\n"), r"nommé plus d'une fois.* : nappe\.wav"),
    (_texte((2, "couche 3 : nappe.wav absent.wav")), r"n'est pas dans le dossier : absent\.wav"),
    (_texte((1, "couche 2 : grosse caisse.wav")).replace("grosse caisse.wav bruit.wav", "bruit.wav"),
     r"n'est rangé ni dans une couche ni sur la ligne « ecarte ».* : basse\.wav"),
], ids=["ligne_inconnue", "couche_5", "couche_en_double", "couche_manquante", "sans_deux_points",
        "nom_sans_extension", "couche_sans_fichier", "nomme_deux_fois", "nomme_deux_fois_dont_ecarte",
        "fichier_absent", "fichier_oublie"])
def test_un_couches_txt_faux_est_refuse_sans_rien_ecrire(tmp_path, texte, raison):
    depot = deposer_en_couches(fabriquer(duree=10.0), tmp_path / "essai", couches_txt=texte)
    avant = _etat(depot.dossier)
    with pytest.raises(couches.CouchesRefusees, match=raison):
        _decouper(depot.dossier)
    assert _etat(depot.dossier) == avant


def test_un_fichier_du_dossier_oublie_dans_couches_txt_est_refuse(tmp_path):
    morceau = fabriquer(duree=10.0)
    depot = deposer_en_couches(morceau, tmp_path / "essai")
    sf.write(depot.dossier / "oublie.flac", morceau.signal, morceau.frequence)
    (depot.dossier / "notes.md").write_text("un fichier qui n'est pas un morceau n'a pas à être rangé")
    avant = _etat(depot.dossier)
    with pytest.raises(couches.CouchesRefusees, match=r"ni sur la ligne « ecarte ».* : oublie\.flac$"):
        couches.lire(depot.dossier)
    assert _etat(depot.dossier) == avant


def test_un_couches_txt_qui_n_est_pas_en_utf8_est_refuse(tmp_path):
    depot = deposer_en_couches(fabriquer(duree=10.0), tmp_path / "essai")
    (depot.dossier / "couches.txt").write_bytes("couche 1 : é.wav\n".encode("latin-1"))
    with pytest.raises(couches.CouchesRefusees, match="illisible : il n'est pas écrit en UTF-8"):
        couches.lire(depot.dossier)


def _reecrire(depot, nom, signal, frequence=48_000):
    sf.write(depot.dossier / nom, signal, frequence, subtype="PCM_16")


@pytest.mark.parametrize("abimer,raison", [
    (lambda m, d: _reecrire(d, "basse.wav", m.couches["basse"][:-51 * 48]),
     r"n'ont pas la même longueur : .* l'écart de 51\.0 ms dépasse la tolérance de 50 ms"),
    (lambda m, d: _reecrire(d, "nappe.wav", m.couches["nappe"], frequence=44_100),
     r"n'ont pas tous la même fréquence : .*nappe\.wav à 44100"),
    (lambda m, d: _reecrire(d, "nappe.wav", m.couches["nappe"][:, 0]),
     r"n'ont pas tous le même nombre de canaux : .*nappe\.wav en 1"),
    (lambda m, d: _reecrire(d, "choeur.wav", np.zeros_like(m.signal)),
     r"la couche 4 \(voix\) est muette : sa crête reste sous -60 dB"),
], ids=["longueurs_de_51_ms", "frequences", "canaux", "couche_muette"])
def test_des_pistes_qui_ne_vont_pas_ensemble_sont_refusees_sans_rien_ecrire(tmp_path, abimer, raison):
    morceau = fabriquer(duree=20.0, tempo=120.0)
    depot = deposer_en_couches(morceau, tmp_path / "essai")
    abimer(morceau, depot)
    avant = _etat(depot.dossier)
    with pytest.raises(couches.CouchesRefusees, match=raison):
        _decouper(depot.dossier)
    assert _etat(depot.dossier) == avant


def test_un_fichier_des_couches_qui_n_est_qu_un_pointeur_lfs_est_illisible(tmp_path):
    depot = deposer_en_couches(fabriquer(duree=10.0), tmp_path / "essai")
    (depot.dossier / "basse.wav").write_text("version https://git-lfs.github.com/spec/v1\noid sha256:" + "0" * 64 + "\n")
    with pytest.raises(MorceauIllisible, match="git lfs pull"):
        _decouper(depot.dossier)


def test_des_couches_dont_le_tempo_glisse_de_120_a_123_sont_refusees(tmp_path):
    morceau = fabriquer(duree=60.0, tempo=120.0, tempo_final=123.0)
    depot = deposer_en_couches(morceau, tmp_path / "essai")
    assemblage = _decouper(depot.dossier)
    mesure = mesurer(assemblage.somme, assemblage.pistes.frequence, REGLAGES)
    assert mesure.refus is not None and mesure.refus.startswith("le tempo flotte")
    assert mesure.derive_ms > 2 * REGLAGES.seuil_derive_ms


# --- la part muette de chaque couche ----------------------------------------------------------------------------------

def test_la_part_muette_de_chaque_couche_compte_les_mesures_entieres_depuis_le_decalage(essai):
    morceau, depot, assemblage = essai
    mesure = mesurer(assemblage.somme, assemblage.pistes.frequence, REGLAGES)
    parts = couches.parts_muettes(assemblage.pistes, mesure, REGLAGES)
    assert list(parts) == list(couches.COUCHES)
    # Calculé depuis la loi de tempo : des mesures de 2 s depuis 0,25 s, dont la dernière entière finit à 118,25 s.
    duree_mesure = REGLAGES.temps_par_mesure * 60.0 / 120.0
    entieres = int((120.0 - 0.25) // duree_mesure)
    assert entieres == 59
    assert depot.mesures_sans_choeur == 30
    for nom in ("percussions", "basse", "reste"):
        assert (parts[nom].muettes, parts[nom].mesures) == (0, entieres), nom
    assert (parts["voix"].muettes, parts["voix"].mesures) == (30, entieres)
    assert parts["voix"].part == pytest.approx(30 / 59)
