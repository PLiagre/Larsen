"""Tests des connecteurs externes plafonnés (Meshy, ElevenLabs, SuperCollider, ACE-Step, Suno Pro)."""

from __future__ import annotations

import json
from pathlib import Path

import pytest

from outils.assets import connecteurs
from outils.assets.reglages import charger


@pytest.fixture(autouse=True)
def _meshy_sans_cmd(monkeypatch):
    """Le faux CLI se lance sous un nom fixe, quelle que soit l'installation de la machine."""
    monkeypatch.setenv("MESHY_BIN", "meshy")


class FauxMeshy:
    """Un CLI Meshy dicté : il répond comme le vrai (`--format json`, une
    enveloppe `ok`/`result`/`error`, ses codes de sortie), écrit le fichier
    demandé par `-o`, et compte les crédits sur son solde."""

    def __init__(self, solde: int = 1100, prix: int = 30, codes: dict[str, int] | None = None,
                 dit_son_cout: bool = True):
        self.solde = solde
        self.prix = prix
        self.dit_son_cout = dit_son_cout
        self.codes = codes or {}
        self.appels: list[tuple[list[str], dict[str, str]]] = []

    def commandes(self) -> list[str]:
        return [" ".join(a[1:3]) for a, _ in self.appels]

    def __call__(self, argv, cwd, env, delai):
        self.appels.append((argv, env))
        commande = " ".join(argv[1:3])
        code = self.codes.get(commande, 0)
        if code:
            return code, json.dumps({"ok": False, "result": None,
                                     "error": {"code": "refus_essai", "message": f"refus de {commande}"}}), ""
        if commande == "balance get":
            return 0, json.dumps({"ok": True, "result": {"balance": self.solde}, "error": None}), ""
        if commande == "auth status":
            return 0, json.dumps({"ok": True, "result": {"authenticated": True, "kind": "oauth"}}), ""
        sortie = Path(argv[argv.index("-o") + 1])
        if sortie.exists():
            # Le vrai CLI n'écrit jamais par-dessus les fichiers d'une autre tâche (code 11).
            return 11, json.dumps({"ok": False, "error": {"code": "local_io", "message": f"{sortie} existe"}}), ""
        sortie.write_bytes(b"glTF-essai")
        self.solde -= self.prix
        tache = {"id": f"tache-{len(self.appels)}", "status": "SUCCEEDED"}
        if self.dit_son_cout:
            tache["consumed_credits"] = self.prix
        return 0, json.dumps({"ok": True, "result": {"task_id": tache["id"], "task": tache}, "error": None}), ""


def _valeur(argv: list[str], option: str) -> str:
    return argv[argv.index(option) + 1]


def test_meshy_genere_le_modele_le_plus_fin_au_budget_dans_le_style_et_mesure_la_depense(tmp_path):
    jeton = tmp_path / "meshy.token"
    jeton.write_text("jeton-essai-meshy", encoding="utf-8")
    meshy = FauxMeshy()
    sortie = tmp_path / "meshy" / "stele.glb"
    res = connecteurs.generer_meshy("A weathered standing stone", sortie, id_asset="stele", classe="decor",
                                    budget_triangles=4000, executeur=meshy, fichier_jeton=jeton)

    # Le solde est lu avant de payer ; la dépense est celle que Meshy dit avoir prise.
    assert meshy.commandes() == ["balance get", "text-to-3d create"]
    argv, env = meshy.appels[1]
    reglages = charger()
    assert _valeur(argv, "--prompt") == f"{reglages.meshy.style_modele} A weathered standing stone"
    # Le modèle complet, remaillé sous le budget de la classe : pas un modèle « low poly ».
    assert _valeur(argv, "--ai-model") == reglages.meshy.modele == "meshy-7.5"
    assert "--should-remesh" in argv and _valeur(argv, "--target-polycount") == "3600"
    assert _valeur(argv, "--texture-prompt").startswith(reglages.meshy.style_texture)
    # Chaque demande a son propre fichier, nommé d'après elle.
    assert res.fichiers[0].parent == sortie.parent and res.fichiers[0].name.startswith("stele-")
    assert _valeur(argv, "-o") == str(res.fichiers[0]) and "--wait" in argv and "--pose-mode" not in argv
    assert _valeur(argv, "--operation-id").startswith("larsen-stele-")
    assert argv[-3:] == ["--format", "json", "--no-update-check"]
    # La clé passe par l'environnement, jamais par la ligne de commande.
    assert env["MESHY_API_KEY"] == "jeton-essai-meshy"
    assert all("jeton-essai-meshy" not in mot for argv_i, _ in meshy.appels for mot in argv_i)
    assert res.outil == "meshy" and res.forfait == "pro" and res.licence == "commercial-meshy-pro"
    assert res.credits_estimes == 30 and res.credits_depenses == 30 and res.tache == "tache-2"
    assert json.loads(res.fichiers[0].with_suffix(".json").read_text(encoding="utf-8"))["tache"] == "tache-2"

    # La même demande rejouée reprend le modèle déjà payé, sans aucun appel.
    meshy.appels.clear()
    repris = connecteurs.generer_meshy("A weathered standing stone", sortie, id_asset="stele", classe="decor",
                                       budget_triangles=4000, executeur=meshy, fichier_jeton=jeton)
    assert meshy.appels == [] and repris.credits_depenses == 0 and repris.tache == "tache-2"
    # Une demande changée (une recette corrigée) se repaie dans son propre fichier, et l'ancien s'en va.
    autre = connecteurs.generer_meshy("A weathered standing stone, taller", sortie, id_asset="stele",
                                      classe="decor", budget_triangles=4000, executeur=meshy, fichier_jeton=jeton)
    assert "text-to-3d create" in meshy.commandes() and autre.fichiers[0] != res.fichiers[0]
    assert autre.fichiers[0].is_file() and not res.fichiers[0].exists()

    # Une tâche qui ne dit pas son coût se mesure sur le solde, relu après.
    muet = FauxMeshy(dit_son_cout=False)
    res = connecteurs.generer_meshy("Une stèle", tmp_path / "muet.glb", id_asset="muet", classe="decor",
                                    budget_triangles=4000, executeur=muet, fichier_jeton=jeton)
    assert muet.commandes() == ["balance get", "text-to-3d create", "balance get"] and res.credits_depenses == 30


def test_meshy_pose_un_personnage_bras_ecartes(tmp_path):
    meshy = FauxMeshy()
    connecteurs.generer_meshy("A hooded warrior", tmp_path / "h.glb", id_asset="h", classe="heros",
                              budget_triangles=12000, executeur=meshy, fichier_jeton=tmp_path / "absent")
    argv, env = meshy.appels[1]
    assert _valeur(argv, "--pose-mode") == "a-pose" and _valeur(argv, "--target-polycount") == "10800"


def test_meshy_refuse_avant_de_payer_un_devis_trop_cher_un_solde_trop_bas_ou_un_texte_trop_long(tmp_path):
    meshy = FauxMeshy()
    with pytest.raises(connecteurs.BudgetDepasse, match="devis Meshy 30 crédits > plafond autorisé 20"):
        connecteurs.generer_meshy("Une stèle", tmp_path / "a.glb", id_asset="a", classe="decor",
                                  budget_triangles=4000, credits_max=20, executeur=meshy, fichier_jeton=tmp_path / "absent")
    assert meshy.appels == []

    pauvre = FauxMeshy(solde=10)
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="solde 10 < devis 30"):
        connecteurs.generer_meshy("Une stèle", tmp_path / "a.glb", id_asset="a", classe="decor",
                                  budget_triangles=4000, executeur=pauvre, fichier_jeton=tmp_path / "absent")
    assert pauvre.commandes() == ["balance get"]

    with pytest.raises(connecteurs.GenerationRefusee, match="caractères : Meshy n'en reçoit que 800"):
        connecteurs.generer_meshy("x" * 900, tmp_path / "a.glb", id_asset="a", classe="decor",
                                  budget_triangles=4000, executeur=meshy, fichier_jeton=tmp_path / "absent")
    assert meshy.appels == []


def test_meshy_dit_qui_doit_agir_selon_son_code_de_sortie(tmp_path):
    def generer(codes):
        connecteurs.generer_meshy("Une stèle", tmp_path / "a.glb", id_asset="a", classe="decor",
                                  budget_triangles=4000, executeur=FauxMeshy(codes=codes),
                                  fichier_jeton=tmp_path / "absent")

    # L'outil ou le compte manque : l'asset attend.
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="meshy auth login"):
        generer({"balance get": 3})
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="crédits Meshy épuisés"):
        generer({"text-to-3d create": 9})
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="introuvable"):
        generer({"balance get": 127})
    # La demande est refusée ou la tâche échoue : la recette se corrige.
    with pytest.raises(connecteurs.GenerationRefusee, match="refus de text-to-3d create"):
        generer({"text-to-3d create": 4})
    with pytest.raises(connecteurs.GenerationRefusee, match="a échoué"):
        generer({"text-to-3d create": 1})


def test_meshy_rigge_le_modele_puis_joue_un_clip_par_geste_nomme_comme_les_modeles(tmp_path):
    meshy = FauxMeshy(prix=5)
    res = connecteurs.rigger_et_animer_meshy(
        "tache-modele", tmp_path / "sortie", "brandr", gestes={"repos": 0, "course": 14},
        dossier_squelette=tmp_path / "bruts", hauteur_m=1.9, executeur=meshy, fichier_jeton=tmp_path / "absent")

    assert meshy.commandes() == ["balance get", "rigging create", "animations create", "animations create"]
    rig = meshy.appels[1][0]
    assert _valeur(rig, "--input-task-id") == "tache-modele" and _valeur(rig, "--height-meters") == "1.9"
    # Le squelette est celui que les réglages nomment, et dont Unity reconnaît chaque os.
    assert _valeur(rig, "--skeleton-template") == charger().meshy.squelette == "mixamo"
    # Chaque clip se joue sur le squelette que la tâche de rigging vient de rendre.
    assert {_valeur(a, "--rig-task-id") for a, _ in meshy.appels[2:4]} == {"tache-2"}
    assert [_valeur(a, "--action-id") for a, _ in meshy.appels[2:4]] == ["0", "14"]
    # Le corps et ses gestes se livrent côte à côte, nommés comme `Modeles/<nom>/` les veut ; le corps est
    # celui que Meshy a rendu, octet pour octet, et son fichier brut reste à part.
    assert [p.name for p in res.fichiers] == ["brandr.fbx", "brandr@repos.fbx", "brandr@course.fbx"]
    assert all(p.parent == tmp_path / "sortie" for p in res.fichiers)
    bruts = sorted((tmp_path / "bruts").glob("brandr-squelette-*.fbx"))
    assert len(bruts) == 3 and res.fichiers[0].read_bytes() == next(b for b in bruts if "@" not in b.name).read_bytes()
    assert res.credits_estimes == 5 + 2 * 3 and res.credits_depenses == 3 * 5

    # Rejouée (une recette repassée après une faute de Blender), rien ne se repaie et les clips se relivrent.
    meshy.appels.clear()
    (tmp_path / "sortie" / "brandr@repos.fbx").unlink()
    repris = connecteurs.rigger_et_animer_meshy(
        "tache-modele", tmp_path / "sortie", "brandr", gestes={"repos": 0, "course": 14},
        dossier_squelette=tmp_path / "bruts", hauteur_m=1.9, executeur=meshy, fichier_jeton=tmp_path / "absent")
    assert meshy.appels == [] and repris.credits_depenses == 0 and repris.tache == res.tache
    assert (tmp_path / "sortie" / "brandr@repos.fbx").is_file()

    with pytest.raises(connecteurs.BudgetDepasse, match="plafond 8"):
        connecteurs.rigger_et_animer_meshy("t", tmp_path / "s", "b", gestes={"repos": 0, "course": 14},
                                           credits_max=8, executeur=FauxMeshy(),
                                           fichier_jeton=tmp_path / "absent")


def test_meshy_ne_passe_jamais_un_texte_de_recette_par_cmd_exe(tmp_path, monkeypatch):
    monkeypatch.delenv("MESHY_BIN", raising=False)
    script = tmp_path / "meshy.cmd"
    script.write_text("@echo off", encoding="utf-8")
    monkeypatch.setattr(connecteurs.shutil, "which", lambda nom: str(script))
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="MESHY_BIN"):
        connecteurs.binaire_meshy()

    natif = tmp_path / "node_modules" / "meshy-cli" / "node_modules" / "@meshy-ai" / "cli-win32-x64" / "bin" / "meshy.exe"
    natif.parent.mkdir(parents=True)
    natif.write_bytes(b"MZ")
    assert connecteurs.binaire_meshy() == [str(natif)]

    monkeypatch.setenv("MESHY_BIN", "/opt/meshy/meshy")
    assert connecteurs.binaire_meshy() == ["/opt/meshy/meshy"]


def test_elevenlabs_refuse_le_forfait_gratuit_la_duree_excessive_et_l_absence_de_jeton(tmp_path):
    jeton = tmp_path / "elevenlabs.token"
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="forfait ElevenLabs `free` interdit"):
        connecteurs.generer_elevenlabs_sfx("impact", tmp_path / "a.wav", forfait="free", fichier_jeton=jeton)
    with pytest.raises(connecteurs.BudgetDepasse, match="durée SFX"):
        connecteurs.generer_elevenlabs_sfx("impact", tmp_path / "a.wav", duree_s=99.0, fichier_jeton=jeton)
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="jeton ElevenLabs absent"):
        connecteurs.generer_elevenlabs_sfx("impact", tmp_path / "a.wav", fichier_jeton=jeton)

    # Avec jeton et forfait Starter payant -> écrit un vrai WAV 48 kHz sans exposer la clé hors entête.
    jeton.write_text("jeton-essai-audio", encoding="utf-8")
    recus = {}

    def faux_http(url, entetes, corps):
        recus["url"] = url
        recus["entetes"] = entetes
        return b"\x00\x00" * 4800

    res = connecteurs.generer_elevenlabs_sfx("parade métallique", tmp_path / "parade.wav",
                                             duree_s=0.5, forfait="starter",
                                             fichier_jeton=jeton, requeteur=faux_http)
    assert res.outil == "elevenlabs" and res.forfait == "starter" and (tmp_path / "parade.wav").is_file()
    assert recus["entetes"]["xi-api-key"] == "jeton-essai-audio" and "pcm_48000" in recus["url"]


def test_supercollider_acestep_et_suno_depot(tmp_path):
    # SuperCollider introuvable -> ConnecteurIndisponible.
    with pytest.raises(connecteurs.ConnecteurIndisponible, match="SuperCollider"):
        connecteurs.executer_supercollider(tmp_path / "a.scd", tmp_path / "a.wav",
                                           executeur=lambda *a: (127, "", "not found"))

    # ACE-Step local MIT -> passe le BPM dans le prompt.
    vus = []
    res_ace = connecteurs.generer_acestep("viking electro", tmp_path / "boss.wav", bpm=136, duree_s=60,
                                          executeur=lambda argv, *a: (vus.append(argv) or (0, "ok", "")))
    assert res_ace.licence == "MIT" and res_ace.ia_generative is True
    assert "136 bpm" in vus[0][vus[0].index("--prompt") + 1]

    # Suno Pro dépôt assisté : écrit la fiche prompt, détecte le fichier dès qu'il est posé.
    fiche, trouve = connecteurs.preparer_depot_suno("biome-1", "viking electro", tmp_path / "depot", bpm=128)
    assert fiche.is_file() and trouve is None and "128 BPM" in fiche.read_text(encoding="utf-8")
    (tmp_path / "depot" / "biome-1.wav").write_bytes(b"RIFF")
    _, trouve2 = connecteurs.preparer_depot_suno("biome-1", "viking electro", tmp_path / "depot", bpm=128)
    assert trouve2 == tmp_path / "depot" / "biome-1.wav"
