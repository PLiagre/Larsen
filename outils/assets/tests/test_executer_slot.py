"""Tests de l'inférence de slot logique et du marquage d'intégration Unity dans catalogue.json."""

from __future__ import annotations

import json

from outils.assets.executer import inferer_slot, marquer_integre


def test_inferer_slot_explicite_et_par_defaut():
    assert inferer_slot({"slot": "Ennemi:Tireur"}, "x", "3d") == "ennemi:tireur"
    assert inferer_slot({"classe": "heros"}, "heros-guerrier", "3d") == "heros"
    assert inferer_slot({"classe": "boss"}, "boss-jarl", "3d") == "ennemi:boss"
    assert inferer_slot({"classe": "ennemi"}, "pillard-contact", "3d") == "ennemi:contact"
    assert inferer_slot({"classe": "ennemi", "prompt": "archer tireur runique"}, "ennemi-2", "3d") == "ennemi:tireur"
    assert inferer_slot({"classe": "ennemi", "prompt": "colosse lourd"}, "ennemi-3", "3d") == "ennemi:lourd"
    assert inferer_slot({"classe": "decor"}, "torche-fer", "3d") == "decor:torche-fer"
    assert inferer_slot({"preset": "impact"}, "sfx-impact-melee", "son") == "sfx:impact"
    assert inferer_slot({"prompt": "parade bouclier métallique"}, "sfx-bouclier", "son") == "sfx:parade"
    assert inferer_slot({"prompt": "dash électrique"}, "sfx-esquive", "son") == "sfx:dash"
    assert inferer_slot({}, "piste-arene-01", "musique") == "musique:piste-arene-01"


def test_marquer_integre_met_a_jour_catalogue(tmp_path):
    cat = tmp_path / "catalogue.json"
    cat.write_text(json.dumps({
        "version": 1,
        "assets": [{"id": "heros-guerrier", "categorie": "3d", "slot": "heros", "integre": False, "statut": "pret-validation"}],
    }), encoding="utf-8")
    marquer_integre(cat, "heros-guerrier", slot="heros", integre=True)
    doc = json.loads(cat.read_text(encoding="utf-8"))
    assert doc["assets"][0]["integre"] is True
    assert doc["assets"][0]["slot"] == "heros"
    assert doc["assets"][0]["statut"] == "integre-en-attente-cto"
