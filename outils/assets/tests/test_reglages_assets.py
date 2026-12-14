"""Tests du chargement strict de `outils/assets/reglages.toml`."""

from __future__ import annotations

import pytest

import re
from pathlib import Path

from outils.assets.reglages import (
    CLASSES_3D, FICHIER, FICHIER_GESTES_MESHY, ReglagesAssetsRefuses, charger, charger_gestes_meshy,
)


def test_les_vrais_reglages_se_chargent_et_couvrent_toutes_les_classes():
    reglages = charger()
    assert reglages.frequence_cible == 48000
    assert "udio" in reglages.outils_interdits
    assert "free" in reglages.forfaits_interdits
    for classe in CLASSES_3D:
        assert reglages.budget_triangles(classe) >= 1000
    with pytest.raises(ReglagesAssetsRefuses, match="classe 3D inconnue"):
        reglages.budget_triangles("vaisseau")


def test_des_reglages_incomplets_ou_incoherents_se_refusent(tmp_path):
    base = FICHIER.read_text(encoding="utf-8")

    def essayer(contenu: str, extrait: str):
        p = tmp_path / "reglages.toml"
        p.write_text(contenu, encoding="utf-8")
        with pytest.raises(ReglagesAssetsRefuses, match=extrait):
            charger(p)

    with pytest.raises(ReglagesAssetsRefuses, match="introuvables"):
        charger(tmp_path / "absent.toml")

    essayer(base + "\n[inconnue]\nx = 1\n", "sections inconnues")
    essayer(base.replace("triangles_heros = 12000", "triangles_heros = 10"), "entier ≥ 100")
    essayer(base.replace("taille_min_m = 0.05", "taille_min_m = 50.0"), "taille_min_m < taille_max_m")
    essayer(base.replace("ratios_lod = [0.5, 0.25]", "ratios_lod = [1.5]"), "ratios_lod")
    essayer(base.replace("cible_crete_dbfs = -1.5", "cible_crete_dbfs = 0.5"), "silence_dbfs < cible_crete_dbfs")
    essayer(base.replace("credits_meshy_max_par_asset = 70", "credits_meshy_max_par_asset = 0"), "entier ≥ 1")
    # Ce que la chaîne demande à Meshy se refuse hors de ce que l'API accepte.
    essayer(base.replace('topologie = "triangle"', 'topologie = "smart-topology"'), "triangle ou quad")
    essayer(base.replace('resolution_texture = "2k"', 'resolution_texture = "16k"'), "2k ou 4k ou 8k")
    essayer(base.replace('pose_personnages = "a-pose"', 'pose_personnages = "assis"'), "a-pose ou t-pose")
    essayer(base.replace('squelette = "mixamo"', 'squelette = "dragon"'), "mixamo")
    essayer(base.replace("part_du_budget = 0.9", "part_du_budget = 1.5"), "part_du_budget")
    essayer(base.replace("pbr = false", 'pbr = "non"'), "vrai ou faux")
    essayer(base.replace('classes_personnages = ["heros", "ennemi", "boss"]', 'classes_personnages = ["dragon"]'),
            "classes inconnues")
    long = "x" * 801
    essayer(base.replace('style_texture = "', f'style_texture = "{long}', 1), "style_texture dépasse 800")
    essayer(base.replace('style_modele = "', f'style_modele = "{long}', 1), "style_modele dépasse 800")
    essayer(base.replace("prix_geste = 3\n", ""), "ne dit pas : prix_geste")
    # Meshy peut encore créer une tâche quelques minutes après la demande : une création en suspens ne se
    # libère jamais plus tôt.
    essayer(base.replace("reconcilier_absente_apres_min = 15", "reconcilier_absente_apres_min = 2"), "entier ≥ 5")
    essayer(base.replace("reconcilier_alerte_apres_h = 3\n", ""), "ne dit pas : reconcilier_alerte_apres_h")


CALAGE_DES_GESTES = Path(__file__).resolve().parents[3] / "unity" / "Assets" / "Larsen" / "Modeles" / "CalageDesGestes.cs"


def _gestes_du_jeu(champ: str) -> list[str]:
    """Les gestes qu'un jeu nomme, lus dans `CalageDesGestes.cs`, dans l'ordre : la table de Meshy doit les tenir.

    Un élément est une chaîne entre guillemets ou le nom d'une constante `public const string` du même fichier.
    """
    source = CALAGE_DES_GESTES.read_text(encoding="utf-8")
    trouve = re.search(rf"\b{champ}\s*=\s*\{{([^}}]*)\}}", source)
    assert trouve, f"{champ} introuvable dans {CALAGE_DES_GESTES.name}"
    gestes: list[str] = []
    for element in re.findall(r'"[^"]*"|[A-Za-z_]\w*', trouve.group(1)):
        if element.startswith('"'):
            gestes.append(element[1:-1])
            continue
        constante = re.search(rf'\bconst\s+string\s+{element}\s*=\s*"([^"]+)"\s*;', source)
        assert constante, f"constante {element} (de {champ}) introuvable dans {CALAGE_DES_GESTES.name}"
        gestes.append(constante.group(1))
    return gestes


def fautes_des_gestes_du_heros(gestes: list[str], exiges: list[str], facultatifs: list[str]) -> list[str]:
    """Les fautes d'une liste de gestes de `[heros]`, dans l'ordre de la table ; vide si elle tient.

    Les gestes exigés viennent d'abord, tous, dans leur ordre ; puis, s'il y en a, des gestes facultatifs seulement,
    sans doublon et dans l'ordre des facultatifs (un sous-ensemble ordonné est permis).
    """
    fautes: list[str] = []
    for geste in exiges:
        if geste not in gestes:
            fautes.append(f"le geste exigé « {geste} » manque")
    for geste in dict.fromkeys(gestes):
        if geste not in exiges and geste not in facultatifs:
            fautes.append(f"le geste « {geste} » est inconnu du jeu")
        if gestes.count(geste) > 1:
            fautes.append(f"le geste « {geste} » est en double")
    # L'ordre ne se juge que sur les gestes connus et présents, une fois les manques et les inconnus dits.
    connus = [g for g in dict.fromkeys(gestes) if g in exiges or g in facultatifs]
    presents_exiges = [g for g in connus if g in exiges]
    if presents_exiges != [g for g in exiges if g in presents_exiges]:
        fautes.append(f"les gestes exigés sont hors de leur ordre : {presents_exiges}")
    presents_facultatifs = [g for g in connus if g in facultatifs]
    if presents_facultatifs != [g for g in facultatifs if g in presents_facultatifs]:
        fautes.append(f"les gestes facultatifs sont hors de leur ordre : {presents_facultatifs}")
    # Aucun exigé ne vient après un facultatif.
    premier_facultatif = next((i for i, g in enumerate(connus) if g in facultatifs), len(connus))
    for geste in connus[premier_facultatif:]:
        if geste in exiges:
            fautes.append(f"le geste exigé « {geste} » vient après un geste facultatif")
    return fautes


def test_la_table_des_gestes_meshy_tient_les_gestes_exiges_et_facultatifs_du_heros_et_ceux_d_un_ennemi():
    table = charger_gestes_meshy()
    exiges = _gestes_du_jeu("GESTES_DU_HEROS")
    facultatifs = _gestes_du_jeu("GESTES_FACULTATIFS_DU_HEROS")
    assert exiges and facultatifs and not set(exiges) & set(facultatifs)
    assert fautes_des_gestes_du_heros(list(table["heros"]), exiges, facultatifs) == []
    # Les `ClipMeshy` portent l'action Meshy (un entier, jamais un booléen) et la clé du clip.
    for geste, clip in table["heros"].items():
        assert isinstance(clip.action_id, int) and not isinstance(clip.action_id, bool), f"heros.{geste}"
        assert clip.cle, f"heros.{geste}"
    assert list(table["ennemi"]) == _gestes_du_jeu("GESTES_D_UN_ENNEMI")
    # Une course, une marche ou une projection se prend sur place : c'est le jeu qui déplace le corps.
    for jeu, geste in (("heros", "course"), ("ennemi", "marche"), ("ennemi", "projection")):
        assert table[jeu][geste].cle.endswith("_inplace"), f"{jeu}.{geste}"


def test_une_table_des_gestes_du_heros_hors_du_jeu_se_refuse(tmp_path):
    exiges = _gestes_du_jeu("GESTES_DU_HEROS")
    facultatifs = _gestes_du_jeu("GESTES_FACULTATIFS_DU_HEROS")
    assert len(exiges) >= 3 and len(facultatifs) >= 3

    def fautes_nommant(gestes: list[str], nomme: str | None) -> list[str]:
        fautes = fautes_des_gestes_du_heros(gestes, exiges, facultatifs)
        assert fautes, f"{gestes} aurait dû être refusée"
        if nomme is not None:
            assert any(nomme in faute for faute in fautes), f"{nomme} non nommé dans {fautes}"
        return fautes

    complete = exiges + facultatifs
    # Un geste inconnu du jeu, un exigé qui manque, un doublon et un désordre sont refusés, le geste nommé.
    fautes_nommant(complete + ["attaque-4"], "attaque-4")
    fautes_nommant([g for g in complete if g != "parade"], "parade")
    fautes_nommant(exiges + [facultatifs[1], facultatifs[0]], facultatifs[1])
    fautes_nommant(exiges + [facultatifs[0], facultatifs[0]], facultatifs[0])
    fautes_nommant([exiges[1], exiges[0]] + exiges[2:], exiges[1])
    fautes_nommant([facultatifs[0]] + exiges, exiges[0])
    # Ce qui tient : les exigés seuls, avec tous les facultatifs, ou avec un sous-ensemble ordonné.
    assert fautes_des_gestes_du_heros(exiges, exiges, facultatifs) == []
    assert fautes_des_gestes_du_heros(complete, exiges, facultatifs) == []
    assert fautes_des_gestes_du_heros(exiges + [facultatifs[0]], exiges, facultatifs) == []
    assert fautes_des_gestes_du_heros(exiges + [facultatifs[0], facultatifs[-1]], exiges, facultatifs) == []
    # Le chargeur accepte un geste de plus ; c'est ce test qui le refuse.
    forgee = tmp_path / "gestes.toml"
    forgee.write_text(FICHIER_GESTES_MESHY.read_text(encoding="utf-8").rstrip("\n")
                      + '\n\n[heros.attaque-4]\naction_id = 1\ncle = "x"\n', encoding="utf-8")
    table = charger_gestes_meshy(forgee)
    assert "attaque-4" in table["heros"]
    fautes = fautes_des_gestes_du_heros(list(table["heros"]), exiges, facultatifs)
    assert fautes and any("attaque-4" in faute for faute in fautes)


def test_une_table_des_gestes_mal_formee_se_refuse(tmp_path):
    def essayer(contenu: str, extrait: str):
        p = tmp_path / "gestes.toml"
        p.write_text(contenu, encoding="utf-8")
        with pytest.raises(ReglagesAssetsRefuses, match=extrait):
            charger_gestes_meshy(p)

    essayer('[boss.repos]\naction_id = 1\ncle = "x"\n', "jeux de gestes inconnus")
    essayer('[heros."Re pos"]\naction_id = 1\ncle = "x"\n', "mal formé")
    essayer('[heros.repos]\naction_id = -1\ncle = "x"\n', "entier ≥ 0")
    essayer('[heros.repos]\naction_id = true\ncle = "x"\n', "entier ≥ 0")
    essayer('[heros.repos]\naction_id = 1\ncle = ""\n', "nommer le clip")
    essayer('[heros.repos]\naction_id = 1\ncle = "x"\nprix = 3\n', "clés inconnues")
    essayer("[heros]\n", "aucun geste")
