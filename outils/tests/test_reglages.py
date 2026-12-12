"""Les réglages de la découpe : la donnée se lit, et une donnée fausse est refusée."""

import pytest

from outils.reglages import CHEMIN, ReglagesRefuses, charger


def test_les_reglages_du_depot_se_lisent():
    r = charger()
    assert r.tempo_min < r.tempo_max <= 2 * r.tempo_min
    assert r.seuil_derive_ms > 0
    assert r.temps_min >= r.fenetre_derive_temps
    assert r.tolerance_longueur_ms >= 0
    assert isinstance(r.temps_par_mesure, int) and r.temps_par_mesure >= 1


def _ecrire(tmp_path, remplace: dict[str, str] | None = None, ajoute: str = "", retire: str = ""):
    lignes = []
    for ligne in CHEMIN.read_text(encoding="utf-8").splitlines():
        cle = ligne.split("=", 1)[0].strip()
        if cle == retire:
            continue
        if remplace and cle in remplace:
            ligne = f"{cle} = {remplace[cle]}"
        lignes.append(ligne)
    chemin = tmp_path / "reglages.toml"
    chemin.write_text("\n".join(lignes) + "\n" + ajoute, encoding="utf-8")
    return chemin


@pytest.mark.parametrize("remplace,raison", [
    ({"tempo_max": "171"}, "octave"),
    ({"tempo_min": "0"}, "octave"),
    ({"seuil_derive_ms": "0"}, "seuil_derive_ms"),
    ({"seuil_derive_ms": "true"}, "nombre"),
    ({"fenetre_derive_temps": "16.5"}, "entier"),
    ({"temps_min": "8"}, "temps_min"),
    ({"fenetre_recherche": "0.3"}, "fenetre_recherche"),
    ({"force_min": "1"}, "force_min"),
    ({"silence_dbfs": "0"}, "silence_dbfs"),
    ({"tolerance_debut_ms": "-1"}, "tolerance_debut_ms"),
    ({"modele_separation": '""'}, "modele_separation"),
    ({"modele_separation": "3"}, "modele_separation"),
    ({"calage_portee_ms": "0"}, "calage_portee_ms"),
    ({"calage_extrait_s": "0.4"}, "calage_extrait_s"),
    ({"tolerance_longueur_ms": "-1"}, "tolerance_longueur_ms"),
    ({"temps_par_mesure": "0"}, "temps_par_mesure"),
    ({"temps_par_mesure": "2.5"}, "entier"),
])
def test_un_reglage_hors_de_son_domaine_est_refuse(tmp_path, remplace, raison):
    with pytest.raises(ReglagesRefuses, match=raison):
        charger(_ecrire(tmp_path, remplace))


def test_une_cle_inconnue_ou_manquante_est_refusee(tmp_path):
    with pytest.raises(ReglagesRefuses, match="inconnue.*seuil_derive"):
        charger(_ecrire(tmp_path, ajoute="seuil_derive = 3\n"))
    with pytest.raises(ReglagesRefuses, match="manquante.*temps_min"):
        charger(_ecrire(tmp_path, retire="temps_min"))


def test_un_fichier_absent_ou_illisible_est_refuse(tmp_path):
    with pytest.raises(ReglagesRefuses, match="introuvables"):
        charger(tmp_path / "absent.toml")
    illisible = tmp_path / "illisible.toml"
    illisible.write_text("tempo_min = = 3\n", encoding="utf-8")
    with pytest.raises(ReglagesRefuses, match="illisibles"):
        charger(illisible)
