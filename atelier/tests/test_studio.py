"""Tests de la chaîne secondaire d'assets (Studio) et du harnais Antigravity CLI (`agy`).

Couvre :
- le chargement et les refus de `[studio]` dans `atelier.toml` ;
- le harnais Antigravity dans `atelier/agents.py` (argv `gemini-4-neon-xhigh`,
  effort `xhigh`, environnement sans clé API Gemini/Google, passage de la
  consigne par fichier temporaire avec `stdin=DEVNULL`, lecture NDJSON
  `init`/`step_update`/`result`, détection des statuts hors `SUCCESS`, reprise
  sur session inconnue) ;
- la boucle complète de `PiloteStudio` (audit autonome Neon, préparation VPS,
  retrait des chemins interdits, envoi `asset-pc.yml`, respect de `PC_ACTIF`
  et `STUDIO_ACTIF`, retouches après échec ou retour propriétaire, validation
  propriétaire `oui` obligatoire, clôture après fusion, étanchéité stricte
  avec la chaîne principale `lot`) ;
- `studio_pc.travailler` et `studio_pc.repondre_au_silence` (jamais
  d'auto-fusion sans accord du propriétaire).
"""

from __future__ import annotations

from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
import shutil
import subprocess
import sys
import textwrap

import pytest

from atelier import agents as agents_mod
from atelier import lots, studio, studio_pc
from atelier.agents import Appel
from atelier.projet import Agent, ProjetIncomplet, charger
from outils.assets.executer import ResultatRecette

from conftest import FauxDepot, FauxGitHub, MAINTENANT, RACINE, TOML, piloter

NEON = Agent("antigravity", "gemini-4-neon", "xhigh")

BLOC_STUDIO = """
[outils]
claude = 4
antigravity = 2

[studio]
actif = true
prefixe_branche = "asset/"
categories = ["3d", "animation", "son", "musique"]
chef_orchestre = "antigravity/gemini-4-neon@xhigh"
delai = 2700
en_attente_max = 3
corrections_max = 2
validation_cto = false
validation_proprietaire = true
dossier_assets = "assets"
credits_meshy_max = 40
interdits_supplementaires = ["coeur/"]

[studio.machines]
vps = 1
pc = 1

[studio.fournisseurs]
modele_3d = "blender"
animation = "blender"
son = "synthese"
musique = "synthese"
"""


def flux_agy(*, reponse: str = "", sortie: dict | None = None, conversation_id: str = "conv-neon-1",
             status: str = "SUCCESS", erreur: str = "", denied_actions: list | None = None,
             coupe: bool = False) -> str:
    """Flux NDJSON exact tel que l'émet `agy --output-format stream-json` (charges imbriquées sous init/step_update/result)."""
    lignes = [
        {"event": "init", "conversation_id": conversation_id,
         "init": {"cwd": "/repo", "model": "gemini-4-neon-xhigh", "permission_mode": "request-review"}},
        {"event": "step_update", "step_update": {"conversation_id": conversation_id, "state": "DONE",
                                                 "step_type": "agent_response",
                                                 "text_delta": reponse or "analyse en cours"}},
    ]
    if not coupe:
        corps = {
            "conversation_id": conversation_id,
            "status": status,
            "response": reponse,
            "num_turns": 3,
            "duration_seconds": 42.4,
            "usage": {
                "input_tokens": 1200,
                "output_tokens": 350,
                "thinking_tokens": 900,
                "cache_read_tokens": 400,
            },
        }
        if sortie is not None:
            corps["structured_output"] = sortie
        if erreur:
            corps["error"] = erreur
        if denied_actions:
            corps["denied_actions"] = denied_actions
        lignes.append({"event": "result", "result": corps})
    return "\n".join(json.dumps(l, ensure_ascii=False) for l in lignes)


class AgentsAgy:
    """Doublure d'exécuteur qui simule Antigravity CLI (`agy`) et enregistre chaque appel."""

    def __init__(self, *reponses):
        self.reponses = list(reponses)
        self.appels: list[dict] = []

    def __call__(self, argv, cwd, env, delai, consigne, trace):
        rep = dict(self.reponses.pop(0))
        conv = argv[argv.index("--conversation") + 1] if "--conversation" in argv else ""
        self.appels.append({
            "argv": argv, "cwd": Path(cwd), "env": env, "delai": delai,
            "consigne": consigne, "trace": trace,
            "modele": argv[argv.index("--model") + 1],
            "reprise": "--conversation" in argv,
            "conversation": conv,
        })
        for nom, contenu in (rep.get("fichiers") or {}).items():
            cible = Path(cwd) / nom
            cible.parent.mkdir(parents=True, exist_ok=True)
            cible.write_text(contenu, encoding="utf-8")
        brut = rep.get("brut")
        if brut is None:
            brut = flux_agy(
                reponse=rep.get("reponse", ""),
                sortie=rep.get("sortie"),
                conversation_id=rep.get("conversation_id", conv or f"conv-{len(self.appels)}"),
                status=rep.get("status", "SUCCESS"),
                erreur=rep.get("erreur_flux", ""),
                denied_actions=rep.get("denied_actions"),
                coupe=bool(rep.get("coupe")),
            )
        if trace is not None:
            Path(trace).parent.mkdir(parents=True, exist_ok=True)
            Path(trace).write_text(brut, encoding="utf-8")
        code = agents_mod.CODE_COUPE if rep.get("coupe") else rep.get("code", 0)
        return code, brut, rep.get("err", "")


@pytest.fixture
def projet_studio(tmp_path):
    (tmp_path / "atelier.toml").write_text(TOML + BLOC_STUDIO, encoding="utf-8")
    return charger(tmp_path)


# ------------------------------------------------------- config [studio]
def test_le_vrai_atelier_toml_configure_neon_xhigh_meshy_pour_les_modeles_et_les_personnages():
    vrai = charger(RACINE)
    assert vrai.studio is not None
    assert str(vrai.studio.chef_orchestre) == "antigravity/gemini-4-neon@xhigh"
    assert vrai.studio.validation_cto is True
    assert vrai.studio.validation_proprietaire is False
    # Les modèles 3D et les personnages (`animation`) viennent de Meshy : un personnage entre par
    # `unity/Assets/Larsen/Modeles/<id>/`, son squelette et ses gestes avec lui.
    assert vrai.studio.fournisseurs == {
        "modele_3d": "meshy", "animation": "meshy", "son": "synthese", "musique": "synthese",
    }
    assert vrai.studio.interdit("coeur/Horloge.cs", vrai.interdits)
    assert vrai.studio.interdit("atelier/studio.py", vrai.interdits)
    assert not vrai.studio.interdit("assets/recettes/heros/spec.json", vrai.interdits)


def test_la_config_studio_refuse_les_fautes_de_modele_fournisseur_et_budget(tmp_path):
    def essayer(extra, *fautes):
        (tmp_path / "atelier.toml").write_text(TOML + extra, encoding="utf-8")
        with pytest.raises(ProjetIncomplet) as exc:
            charger(tmp_path)
        for f in fautes:
            assert f in str(exc.value)

    essayer("\n[studio]\nactif = true\n", "[studio] ne nomme pas : chef_orchestre")
    essayer('\n[studio]\nchef_orchestre = "antigravity/gpt-5@xhigh"\n', "modèles Gemini 4 de l'abonnement Antigravity")
    essayer('\n[studio]\nchef_orchestre = "antigravity/gemini-4-neon@max"\n', "ne connaît pas l'effort 'max'")
    essayer('\n[studio]\nchef_orchestre = "antigravity/gemini-4-neon@xhigh"\ncredits_meshy_max = 0\n',
            "[studio].credits_meshy_max doit être un entier ≥ 1")
    essayer('\n[studio]\nchef_orchestre = "antigravity/gemini-4-neon@xhigh"\nactif = "oui"\n',
            "[studio].actif doit être true ou false")
    essayer('\n[studio]\nchef_orchestre = "antigravity/gemini-4-neon@xhigh"\nvalidation_cto = "oui"\n',
            "[studio].validation_cto doit être true ou false")
    essayer('\n[studio]\nchef_orchestre = "antigravity/gemini-4-neon@xhigh"\n[studio.fournisseurs]\nson = "udio"\n',
            "[studio.fournisseurs].son refuse 'udio'")
    essayer('\n[studio]\nchef_orchestre = "antigravity/gemini-4-neon@xhigh"\n[studio.fournisseurs]\nvideo = "runway"\n',
            "[studio.fournisseurs] ne connaît pas 'video'")


# --------------------------------------------------- harnais Antigravity CLI
def test_argv_et_environnement_antigravity_garantissent_abonnement_et_xhigh(monkeypatch):
    for cle in ("GEMINI_API_KEY", "GOOGLE_API_KEY", "GOOGLE_GENAI_API_KEY", "AGY_ADC_AUTH", "ANTHROPIC_API_KEY"):
        monkeypatch.setenv(cle, "cle-interdite")
    env = agents_mod.environnement("antigravity")
    assert not (set(agents_mod.CLES_API) & set(env))
    assert env["AGY_CLI_DISABLE_AUTO_UPDATE"] == "true"

    schema = {"type": "object", "properties": {"ok": {"type": "boolean"}}, "required": ["ok"]}
    argv_plan = agents_mod.argv(NEON, Appel(role="studio-audit", consigne="Audit secret", lecture_seule=True,
                                            schema=schema), reprise=False, delai=2700)
    assert argv_plan[:4] == ["agy", "-p", agents_mod.INVITE_AGY, "--model"]
    assert argv_plan[argv_plan.index("--model") + 1] == "gemini-4-neon-xhigh"
    assert argv_plan[argv_plan.index("--effort") + 1] == "xhigh"
    assert argv_plan[argv_plan.index("--mode") + 1] == "plan"
    assert argv_plan[argv_plan.index("--output-format") + 1] == "stream-json"
    assert argv_plan[argv_plan.index("--print-timeout") + 1] == "2700s"
    assert json.loads(argv_plan[argv_plan.index("--json-schema") + 1]) == schema
    assert "--conversation" not in argv_plan
    assert not any("Audit secret" in x for x in argv_plan)
    # Ne jamais passer --agent (bug de quota 4x sur agy 1.5.x).
    assert "--agent" not in argv_plan

    argv_reprise = agents_mod.argv(NEON, Appel(role="studio-neon", consigne="x", lecture_seule=False,
                                               session="conv-42", reprendre=True), reprise=True)
    assert argv_reprise[argv_reprise.index("--mode") + 1] == "accept-edits"
    assert argv_reprise[argv_reprise.index("--conversation") + 1] == "conv-42"


def test_executer_ecrit_puis_nettoie_la_consigne_agy_avec_stdin_ferme(tmp_path):
    """Vrai sous-processus Python : prouve que la consigne passe par `.atelier/consigne-studio.md`,
    que `stdin` est fermé (aucun blocage non-TTY), que les charges imbriquées `init`/`result`
    d'`agy --output-format stream-json` se lisent bien, et que le fichier temporaire est supprimé."""
    script = tmp_path / "faux_agy.py"
    script.write_text(textwrap.dedent("""\
        import json, pathlib, sys
        assert sys.stdin.read() == ""
        consigne = pathlib.Path(".atelier/consigne-studio.md").read_text(encoding="utf-8")
        print(json.dumps({"event": "init", "conversation_id": "conv-reel",
                          "init": {"cwd": ".", "model": "gemini-4-neon-xhigh"}}))
        print(json.dumps({"event": "result",
                          "result": {"conversation_id": "conv-reel", "status": "SUCCESS",
                                     "response": "LU:" + consigne, "structured_output": {"ok": True},
                                     "duration_seconds": 1.2, "num_turns": 1,
                                     "usage": {"input_tokens": 5, "output_tokens": 7, "thinking_tokens": 11}}}))
    """), encoding="utf-8")
    chantier = tmp_path / "chantier"
    chantier.mkdir()
    commande = [sys.executable, str(script), "-p", agents_mod.INVITE_AGY]
    code, brut, err = agents_mod.executer(commande, chantier, dict(), 30, "Bonjour Neon", None)
    assert code == 0 and err == ""
    assert not (chantier / agents_mod.FICHIER_CONSIGNE_AGY).exists(), "la consigne temporaire doit être effacée"
    lecture = agents_mod.lire_flux(brut)
    assert lecture.fini and lecture.session == "conv-reel"
    assert lecture.texte == "LU:Bonjour Neon"
    assert lecture.sortie == {"ok": True}
    assert lecture.mesure["modeles"]["gemini-4-neon-xhigh"]["reflexion"] == 11


def test_lire_flux_antigravity_signale_les_statuts_hors_success_et_reprend_session_inconnue(tmp_path):
    # Enveloppe plate `--output-format json` également prise en charge.
    plat = json.dumps({"conversation_id": "conv-plat", "status": "SUCCESS", "response": '{"ok": true}',
                       "structured_output": {"ok": True}, "duration_seconds": 2.0, "num_turns": 1})
    lec_plat = agents_mod.lire_flux(plat)
    assert lec_plat.fini and lec_plat.session == "conv-plat" and lec_plat.sortie == {"ok": True}

    # Sonde lecture seule sur flux imbriqué `stream-json`.
    ok_sonde, detail_sonde = agents_mod.sonder(NEON, "studio-neon", lecture_seule=True,
                                               executeur=AgentsAgy({"reponse": "OK\n"}))
    assert ok_sonde and "OK" in detail_sonde

    # Même si agy sort en code 0, status != SUCCESS (imbriqué sous result) doit devenir une erreur (code 1).
    exec_err = AgentsAgy({"status": "ERROR", "erreur_flux": "tool denied", "code": 0})
    res = agents_mod.invoquer(NEON, Appel(role="studio-neon", consigne="x", lecture_seule=False), tmp_path, 60,
                              executeur=exec_err)
    assert not res.reussi and res.code == 1 and "tool denied" in res.texte

    # Modèle refusé -> attente (`appel`), avec le message exact d'agy.
    exec_modele = AgentsAgy({"status": "ERROR", "erreur_flux": 'invalid model selection (--model "x")', "code": 1})
    res_m = agents_mod.invoquer(NEON, Appel(role="studio-neon", consigne="x", lecture_seule=False), tmp_path, 60,
                                executeur=exec_modele)
    assert res_m.attente and "refuse l'appel" in res_m.raison

    # Quota épuisé -> attente (pas un échec).
    exec_quota = AgentsAgy({"status": "ERROR", "erreur_flux": "429 quota exceeded", "code": 1})
    res_q = agents_mod.invoquer(NEON, Appel(role="studio-neon", consigne="x", lecture_seule=False), tmp_path, 60,
                                executeur=exec_quota)
    assert res_q.attente and "quota" in res_q.raison

    # Conversation introuvable -> relance automatique à neuf sans --conversation.
    exec_reprise = AgentsAgy(
        {"code": 1, "brut": "", "err": "Error: conversation conv-perdue not found"},
        {"sortie": {"etat": "pret_execution"}, "conversation_id": "conv-nouvelle"},
    )
    res_r = agents_mod.invoquer(
        NEON, Appel(role="studio-neon", consigne="complet", suite="court", lecture_seule=False,
                    session="conv-perdue", reprendre=True),
        tmp_path, 60, executeur=exec_reprise,
    )
    assert res_r.reussi and res_r.session == "conv-nouvelle" and res_r.neuve is True
    assert exec_reprise.appels[0]["reprise"] is True and exec_reprise.appels[0]["consigne"] == "court"
    assert exec_reprise.appels[1]["reprise"] is False and exec_reprise.appels[1]["consigne"] == "complet"


# ---------------------------------------------- boucle complète PiloteStudio
def test_audit_autonome_neon_ouvre_des_issues_sans_doublon_et_respecte_le_plafond(projet_studio, tmp_path):
    gh = FauxGitHub()
    depot = FauxDepot(tmp_path / "depot")
    depot.gh = gh
    # Une issue déjà existante (ne doit pas être dupliquée).
    gh.ajouter_issue(10, "Héros guerrier viking", etiquettes=("asset", "pret", "3d", "pc"),
                     corps="Identifiant : `heros-guerrier`")
    agents = AgentsAgy({
        "sortie": {
            "resume": "Il manque le son d'impact et un ennemi lourd.",
            "demandes": [
                {
                    "id": "heros-guerrier",  # doublon -> ignoré
                    "titre": "Héros guerrier viking",
                    "categorie": "3d",
                    "classe": "heros",
                    "machine": "pc",
                    "pourquoi": "déjà là",
                    "brief_artistique": "idem",
                    "specs_techniques": "idem",
                    "sortie_attendue": "unity/Assets/Larsen/Assets/3d/heros",
                },
                {
                    "id": "sfx-impact-lourd",
                    "titre": "Impact d'attaque lourde",
                    "categorie": "son",
                    "machine": "pc",
                    "pourquoi": "retour de coup",
                    "brief_artistique": "métal rouillé + tambour",
                    "specs_techniques": "WAV 48 kHz, 3 variations",
                    "sortie_attendue": "unity/Assets/Larsen/Assets/son/combat",
                },
                {
                    "id": "ennemi-lourd",
                    "titre": "Ennemi lourd blindé",
                    "categorie": "3d",
                    "classe": "ennemi",
                    "machine": "vps",  # catégorie 3d force l'étiquette pc
                    "pourquoi": "silhouette distincte",
                    "brief_artistique": "armure froide et rouille",
                    "specs_techniques": "<= 8000 triangles",
                    "sortie_attendue": "unity/Assets/Larsen/Assets/3d/ennemi-lourd",
                },
            ],
        },
    })
    # Issue #10 est `pret` donc le pilote va d'abord la prendre si on la laisse `pret` :
    # on la passe `en-attente-validation` pour tester l'étape d'audit autonome directement.
    gh.etiqueter(10, ajouter=("en-attente-validation",), retirer=("pret",))
    ps = studio.PiloteStudio(projet_studio, gh, depot, journal=tmp_path / "studio.jsonl",
                             executeur_agents=agents, maintenant=lambda: MAINTENANT)
    ps.tour()
    assert len(agents.appels) == 1
    assert agents.appels[0]["modele"] == "gemini-4-neon-xhigh"
    creees = [g[1] for g in gh.gestes if g[0] == "creer_issue"]
    assert creees == ["Impact d'attaque lourde", "Ennemi lourd blindé"]
    # Vérifie que l'issue 3D porte bien l'étiquette `pc` même si Neon avait proposé `vps`.
    nouvelles = [i for i in gh.issues("open") if i["title"] == "Ennemi lourd blindé"]
    assert {"asset", "pret", "3d", "pc"} <= {e["name"] for e in nouvelles[0]["labels"]}


def test_cycle_complet_vps_pc_correction_retouche_et_validation_proprietaire(projet_studio, tmp_path):
    gh = FauxGitHub()
    depot = FauxDepot(tmp_path / "depot")
    depot.gh = gh
    gh.ajouter_issue(20, "Hache runique du héros", etiquettes=("asset", "pret", "3d", "pc"),
                     corps="Identifiant : `hache-runique`\nArme du héros.")

    # 1) VPS : Neon prépare la recette, touche à tort `coeur/Horloge.cs` et `atelier.toml` -> retirés.
    agents = AgentsAgy(
        {
            "conversation_id": "conv-hache",
            "sortie": {
                "etat": "pret_execution",
                "dossier_recette": "assets/recettes/hache-runique",
                "resume": "Hache stylisée rouille + acier froid.",
                "execution_pc": True,
                "note_proprietaire": "Vérifier la silhouette trois quarts.",
            },
            "fichiers": {
                "assets/recettes/hache-runique/spec.json": '{"id":"hache-runique","categorie":"3d"}',
                "assets/recettes/hache-runique/generer.py": "# bpy",
                "coeur/Horloge.cs": "// interdit",
                "atelier.toml": "# interdit",
            },
        },
        # 3) VPS (après échec PC) : Neon reprend sa session conv-hache et corrige.
        {
            "conversation_id": "conv-hache",
            "sortie": {
                "etat": "pret_execution",
                "dossier_recette": "assets/recettes/hache-runique",
                "resume": "Couleur danger retirée de l'effet joueur.",
                "execution_pc": True,
            },
            "fichiers": {
                "assets/recettes/hache-runique/generer.py": "# bpy corrige",
            },
        },
        # 5) VPS (après demande de retouche du propriétaire) : Neon reprend conv-hache.
        {
            "conversation_id": "conv-hache",
            "sortie": {
                "etat": "pret_execution",
                "dossier_recette": "assets/recettes/hache-runique",
                "resume": "Lame agrandie de 15 %.",
                "execution_pc": True,
            },
            "fichiers": {
                "assets/recettes/hache-runique/generer.py": "# bpy retouche",
            },
        },
    )
    horloge = [MAINTENANT]
    ps = studio.PiloteStudio(projet_studio, gh, depot, journal=tmp_path / "studio.jsonl",
                             executeur_agents=agents, maintenant=lambda: horloge[0], seul=20)
    ps.tour()

    # Fichiers interdits annulés avant commit, PR brouillon ouverte, asset-pc.yml déclenché.
    assert ("annuler", ("atelier.toml", "coeur/Horloge.cs")) in depot.gestes
    prs = gh.prs_ouvertes()
    assert len(prs) == 1
    pr_num = prs[0]["number"]
    assert prs[0]["isDraft"] is True
    assert ("lancer_workflow", "asset-pc.yml",
            {"issue": "20", "chantier": "asset-pc", "recette": "assets/recettes/hache-runique"}) in gh.gestes
    assert "fusion_auto" not in gh.noms_des_gestes()

    # 2) PC échoue au contrôle qualité (couleur danger) -> echec_controle, pas de prêt-validation ni fusion.
    def exec_ko(dossier, racine, **_):
        return ResultatRecette(False, "hache-runique", "3d", [], [],
                               ["matériau `Lame` utilise la couleur réservée au danger ennemi"], [])

    lignes_ko = studio_pc.travailler(
        projet_studio, gh, depot, issue=20, recette="assets/recettes/hache-runique",
        maintenant=lambda: horloge[0], executer_fn=exec_ko, verifier_fn=lambda _: [],
        publier=lambda *a: [],
    )
    assert "echec-controle" in lignes_ko[0]
    assert "en-cours" in gh.etiquettes(20)
    assert "fusion_auto" not in gh.noms_des_gestes()

    # 3) Tour VPS suivant : Neon reprend conv-hache pour corriger et renvoie au PC.
    ps.tour()
    assert agents.appels[1]["reprise"] is True and agents.appels[1]["conversation"] == "conv-hache"
    assert "couleur réservée au danger" in agents.appels[1]["consigne"]

    # 4) PC réussit -> aperçu publié, PR prête, issue en-attente-validation, JAMAIS de fusion_auto !
    def exec_ok(dossier, racine, **_):
        png = dossier / "hache-runique_apercu.png"
        png.parent.mkdir(parents=True, exist_ok=True)
        png.write_bytes(b"\x89PNG\r\n\x1a\n")
        return ResultatRecette(
            True, "hache-runique", "3d",
            ["unity/Assets/Larsen/Assets/3d/hache/hache-runique.fbx"],
            [png], [], ["3D : 1800 triangles"],
        )

    lignes_ok = studio_pc.travailler(
        projet_studio, gh, depot, issue=20, recette="assets/recettes/hache-runique",
        maintenant=lambda: horloge[0], executer_fn=exec_ok, verifier_fn=lambda _: [],
        integrer_fn=None, tests_unity=lambda *a: (5, 0, ""), capturer_fn=None,
        publier=lambda d, dep, imgs, pref: ["https://img/hache.png"],
    )
    assert "pret-validation" in lignes_ok[0]
    assert gh.pr(pr_num)["isDraft"] is False
    assert "en-attente-validation" in gh.etiquettes(20)
    assert "https://img/hache.png" in gh.dits(pr_num, pr=True)
    assert "5 tests verts" in gh.dits(pr_num, pr=True)
    assert "fusion_auto" not in gh.noms_des_gestes(), "aucune PR d'asset ne fusionne sans accord propriétaire"

    # Un commentaire d'un autre compte que le propriétaire est ignoré.
    gh.prs_[pr_num]["comments"].append({"body": "oui", "author": {"login": "inconnu"},
                                        "createdAt": MAINTENANT.isoformat()})
    ps.tour()
    assert "fusion_auto" not in gh.noms_des_gestes()

    # 5) Le propriétaire demande une retouche -> retour en-cours, Neon reprend conv-hache et renvoie au PC.
    gh.prs_[pr_num]["comments"].append({"body": "Agrandis la lame de 15 %, trop fine en vue trois quarts.",
                                        "author": {"login": "moi"}, "createdAt": MAINTENANT.isoformat()})
    ps.tour()
    assert agents.appels[2]["reprise"] is True and agents.appels[2]["conversation"] == "conv-hache"
    assert "Agrandis la lame" in agents.appels[2]["consigne"]
    assert "en-cours" in gh.etiquettes(20)

    # PC rejoue avec succès.
    studio_pc.travailler(
        projet_studio, gh, depot, issue=20, recette="assets/recettes/hache-runique",
        maintenant=lambda: horloge[0], executer_fn=exec_ok, verifier_fn=lambda _: [],
        integrer_fn=None, tests_unity=lambda *a: (5, 0, ""), capturer_fn=None,
        publier=lambda *a: ["https://img/hache2.png"],
    )
    assert "en-attente-validation" in gh.etiquettes(20)

    # 6) Le propriétaire répond `oui` -> fusion_auto activée !
    gh.prs_[pr_num]["comments"].append({"body": "oui", "author": {"login": "moi"},
                                        "createdAt": MAINTENANT.isoformat()})
    ps.tour()
    assert ("fusion_auto", pr_num) in gh.gestes

    # 7) Une fois la PR fusionnée sur GitHub, le tour suivant clôt l'issue en `livre` et nettoie le chantier.
    gh.prs_[pr_num]["state"] = "MERGED"
    gh.prs_[pr_num]["mergedAt"] = (MAINTENANT + timedelta(minutes=2)).isoformat()
    ps.tour()
    assert gh.issue(20)["state"] == "CLOSED"
    assert "livre" in gh.etiquettes(20)
    assert ("retirer", "asset-20") in depot.gestes


def test_pauses_et_filet_de_securite_pc_et_etancheite_avec_la_chaine_principale(projet_studio, tmp_path):
    gh = FauxGitHub()
    depot = FauxDepot(tmp_path / "depot")
    depot.gh = gh
    gh.ajouter_issue(30, "Son de parade", etiquettes=("asset", "pret", "son", "pc"))
    gh.ajouter_issue(31, "Lot de code combat", etiquettes=("lot", "pret", "monde"))

    # STUDIO_ACTIF = non met la chaîne secondaire en pause sans appeler Neon.
    gh.variables_["STUDIO_ACTIF"] = "non"
    agents_vide = AgentsAgy()
    ps = studio.PiloteStudio(projet_studio, gh, depot, journal=tmp_path / "studio.jsonl",
                             executeur_agents=agents_vide, maintenant=lambda: MAINTENANT)
    assert ps.tour() == ["RIEN — chaîne secondaire en pause"]
    assert not agents_vide.appels

    # La chaîne principale (`Pilote`) ignore complètement l'issue `asset` #30 (seul #31 est un lot).
    p_code = piloter(projet_studio, gh, depot, agents_vide, tmp_path)
    assert [l.numero for l in p_code._ouvertes() if l.est_un_lot] == [31]
    gh.issues_.pop(31)
    assert p_code.tour() == ["RIEN"]
    assert not agents_vide.appels and gh.etiquettes(30) == ["asset", "pret", "son", "pc"]
    gh.ajouter_issue(31, "Lot de code combat", etiquettes=("lot", "pret", "monde"))

    # La chaîne secondaire (`PiloteStudio`) ignore complètement l'issue `lot` #31.
    gh.variables_.pop("STUDIO_ACTIF")
    ouvertes, _ = ps._ranger()
    assert [d.numero for d in ouvertes] == [30]

    # Filet de sécurité `repondre_au_silence` quand le job PC tombe hors Python.
    gh.ajouter_pr(200, "asset/30-son-de-parade", commentaires=[
        studio.marque_studio(etat=studio.ENVOYE, recette="assets/recettes/son-de-parade",
                             quand=MAINTENANT.isoformat(timespec="seconds"))
    ])
    msg = studio_pc.repondre_au_silence(projet_studio, gh, issue=30, raison="runner coupé",
                                        maintenant=lambda: MAINTENANT)
    assert "attente marquée" in msg
    marques = studio.marques_studio(gh.pr(200)["comments"])
    assert marques[-1]["etat"] == studio.ATTENTE_PC


def test_relance_automatique_agy_sur_action_refusee_et_json_en_bloc_markdown(projet_studio, tmp_path):
    """En mode headless `agy -p`, une commande shell refusée sort en code 0 + status SUCCESS
    avec `structured_output: null` et `denied_actions`. `invoquer` relance une seule fois sur
    la même conversation pour récupérer la sortie JSON sans commande shell."""
    schema = {"type": "object", "properties": {"resume": {"type": "string"}, "demandes": {"type": "array"}},
              "required": ["resume", "demandes"]}
    exec_recup = AgentsAgy(
        {
            "conversation_id": "conv-audit-1",
            "reponse": "Je vais explorer le dépôt...",
            "denied_actions": [{"action": "command", "display_name": "Bash"}],
        },
        {
            "conversation_id": "conv-audit-1",
            "reponse": '```json\n{"resume": "ok", "demandes": []}\n```',
        },
    )
    res = agents_mod.invoquer(
        NEON, Appel(role="studio-audit", consigne="Audite", lecture_seule=True, schema=schema),
        tmp_path, 60, executeur=exec_recup,
    )
    assert res.reussi and res.sortie == {"resume": "ok", "demandes": []}
    assert len(exec_recup.appels) == 2
    assert exec_recup.appels[1]["reprise"] is True and exec_recup.appels[1]["conversation"] == "conv-audit-1"
    assert "Bash (command)" in exec_recup.appels[1]["consigne"]

    # Si le deuxième essai échoue encore sur une action refusée, on s'arrête et on nomme l'action.
    exec_echec = AgentsAgy(
        {"conversation_id": "conv-2", "denied_actions": [{"action": "command", "display_name": "Bash"}]},
        {"conversation_id": "conv-2", "denied_actions": [{"action": "command", "display_name": "Bash"}]},
    )
    res_ko = agents_mod.invoquer(
        NEON, Appel(role="studio-audit", consigne="Audite", lecture_seule=True, schema=schema),
        tmp_path, 60, executeur=exec_echec,
    )
    assert len(exec_echec.appels) == 2 and res_ko.sortie is None
    assert "Bash (command)" in res_ko.texte and res_ko.mesure["actions_refusees"] == ["Bash (command)"]

    # La consigne d'audit embarque l'arborescence réelle (sans .meta) et interdit les commandes shell.
    (projet_studio.racine / "unity" / "Assets" / "Larsen" / "Heros").mkdir(parents=True)
    (projet_studio.racine / "unity" / "Assets" / "Larsen" / "Heros" / "Heros.cs").write_text("//", encoding="utf-8")
    (projet_studio.racine / "unity" / "Assets" / "Larsen" / "Heros" / "Heros.cs.meta").write_text("", encoding="utf-8")
    from atelier import studio_consignes
    consigne = studio_consignes.audit_projet(projet_studio, ouvertes=[], fermees=[], places_libres=2)
    assert "unity/Assets/Larsen/Heros/Heros.cs" in consigne
    assert "Heros.cs.meta" not in consigne
    assert "n'exécute JAMAIS de commande de terminal / shell" in consigne


class AgentsMixtes:
    """Doublure gérant à la fois Antigravity CLI (`agy` pour Neon) et Claude Code (`claude` pour le CTO Fable)."""

    def __init__(self, *reponses):
        self.reponses = list(reponses)
        self.appels: list[dict] = []

    def __call__(self, argv, cwd, env, delai, consigne, trace):
        from conftest import flux as flux_claude
        rep = dict(self.reponses.pop(0))
        est_agy = Path(argv[0]).name.startswith("agy")
        conv = argv[argv.index("--conversation") + 1] if "--conversation" in argv else ""
        self.appels.append({
            "outil": "antigravity" if est_agy else "claude",
            "argv": argv, "cwd": Path(cwd), "consigne": consigne,
            "modele": argv[argv.index("--model") + 1],
            "reprise": "--conversation" in argv,
            "conversation": conv,
            "lecture_seule": ("plan" in argv) if est_agy else ("--disallowedTools" in argv or "--allowedTools" in argv),
        })
        for nom, contenu in (rep.get("fichiers") or {}).items():
            cible = Path(cwd) / nom
            cible.parent.mkdir(parents=True, exist_ok=True)
            cible.write_text(contenu, encoding="utf-8")
        if est_agy:
            brut = flux_agy(
                reponse=rep.get("reponse", ""),
                sortie=rep.get("sortie"),
                conversation_id=rep.get("conversation_id", conv or f"conv-{len(self.appels)}"),
                status=rep.get("status", "SUCCESS"),
            )
        else:
            brut = flux_claude(
                texte=rep.get("reponse", ""),
                sortie=rep.get("sortie"),
                session=rep.get("session", f"cto-{len(self.appels)}"),
                coupe=bool(rep.get("coupe")),
            )
        if trace is not None:
            Path(trace).parent.mkdir(parents=True, exist_ok=True)
            Path(trace).write_text(brut, encoding="utf-8")
        code = agents_mod.CODE_COUPE if rep.get("coupe") else rep.get("code", 0)
        return code, brut, rep.get("err", "")


def test_cycle_complet_import_auto_et_validation_cto_fable(tmp_path):
    """Bout en bout : Neon prépare le héros -> PC exécute Blender, appelle `integrer_fn` (slot heros),
    joue `pc.TESTS_STUDIO`, capture le rendu réel dans l'arène (`studio-heros`), publie les deux PNG et
    passe en `pret_relecture_cto` -> le CTO (Fable) reçoit les captures téléchargées -> un `ACCEPTE`
    incohérent est basculé en `CORRIGER` -> Neon reprend sa session -> PC réimporte -> CTO `ACCEPTE` ->
    `fusion_auto` activée -> PR fusionnée clôt l'issue en `livre`."""
    from atelier import captures, pc
    (tmp_path / "atelier.toml").write_text(
        TOML + BLOC_STUDIO.replace("validation_cto = false", "validation_cto = true")
                          .replace("validation_proprietaire = true", "validation_proprietaire = false"),
        encoding="utf-8",
    )
    projet_cto = charger(tmp_path)
    gh = FauxGitHub()
    depot = FauxDepot(tmp_path / "depot")
    depot.gh = gh
    gh.ajouter_issue(
        40, "Modèle 3D du héros",
        corps="- Identifiant : `heros-guerrier`\n- Slot : `heros`\n",
        etiquettes=("asset", "pret", "3d", "pc"),
    )

    agents = AgentsMixtes(
        # 1. Neon prépare la recette.
        {
            "conversation_id": "conv-heros",
            "fichiers": {"assets/recettes/heros-guerrier/spec.json": '{"id":"heros-guerrier","slot":"heros"}'},
            "sortie": {
                "etat": "pret_execution", "dossier_recette": "assets/recettes/heros-guerrier",
                "resume": "Héros viking cyber prêt.", "execution_pc": True,
            },
        },
        # 2. CTO Fable rend un ACCEPTE incohérent (integration_valide=False) -> pilote bascule en CORRIGER !
        {
            "sortie": {
                "verdict": "ACCEPTE",
                "resume": "Silhouette lisible mais matière rose sur l'épaulette.",
                "da_respectee": True,
                "integration_valide": False,
                "provenance_conforme": True,
                "constats": [{"gravite": "bloquant", "quoi": "Corriger le matériau de l'épaulette en URP Lit"}],
            },
        },
        # 3. Neon reprend conv-heros pour corriger.
        {
            "conversation_id": "conv-heros",
            "fichiers": {"assets/recettes/heros-guerrier/generer.py": "# matiere corrigee\n"},
            "sortie": {
                "etat": "pret_execution", "dossier_recette": "assets/recettes/heros-guerrier",
                "resume": "Matériau de l'épaulette corrigé.", "execution_pc": True,
            },
        },
        # 4. CTO Fable valide proprement -> ACCEPTE -> fusion_auto !
        {
            "sortie": {
                "verdict": "ACCEPTE",
                "resume": "Héros lisible en vue 3/4, URP Lit propre dans l'arène, provenance conforme.",
                "da_respectee": True,
                "integration_valide": True,
                "provenance_conforme": True,
                "constats": [{"gravite": "mineur", "quoi": "On pourra ajouter un cape animée plus tard"}],
            },
        },
    )

    blocs_png: dict[str, bytes] = {}

    def faux_publier(d, dep, fichiers, dossier):
        urls = []
        for f in fichiers:
            chemin_journal = f"captures/{dossier}/{Path(f).name}"
            blocs_png[chemin_journal] = Path(f).read_bytes()
            urls.append(captures.adresse(dep, chemin_journal))
        return urls

    ps = studio.PiloteStudio(
        projet_cto, gh, depot, journal=tmp_path / "studio.jsonl",
        executeur_agents=agents, maintenant=lambda: MAINTENANT, seul=40,
        lecteur_captures=lambda chemin: blocs_png[chemin],
    )

    # 1) Neon prépare -> envoi PC.
    ps.tour()
    pr_num = gh.pr_de_branche("asset/40-modele-3d-du-heros")["number"]
    assert agents.appels[0]["outil"] == "antigravity"

    # 2) PC produit + importe Unity + tests filtrés + capture Unity -> pret_relecture_cto (JAMAIS fusion_auto).
    appels_int: list[tuple[str, list[str]]] = []
    filtres_tests: list[str] = []
    scenarios_cap: list[str] = []

    def exec_heros(dossier, racine, **_):
        cat = racine / "assets" / "catalogue.json"
        cat.parent.mkdir(parents=True, exist_ok=True)
        cat.write_text(json.dumps({"version": 1, "assets": [
            {"id": "heros-guerrier", "categorie": "3d", "slot": "heros", "integre": False, "statut": "pret-validation"}
        ]}), encoding="utf-8")
        png = dossier / "heros-guerrier_apercu.png"
        png.parent.mkdir(parents=True, exist_ok=True)
        png.write_bytes(b"\x89PNGblender")
        return ResultatRecette(
            True, "heros-guerrier", "3d",
            ["unity/Assets/Larsen/Assets/3d/heros/heros-guerrier.fbx"],
            [png], [], ["3D : 3200 triangles"], slot="heros",
        )

    def faux_integrer(chantier, slot, chemins, sortie):
        appels_int.append((slot, list(chemins)))
        chantier_pc.append(Path(chantier))
        return True, "INTEGRATION STUDIO : slot `heros` relié à 1 asset(s)"

    chantier_pc: list[Path] = []

    catalogue_apres_integration: list[dict] = []

    def faux_tests(chantier, sortie, *, filtre=""):
        filtres_tests.append(filtre)
        catalogue_apres_integration.append(
            json.loads((Path(chantier) / "assets" / "catalogue.json").read_text(encoding="utf-8"))
        )
        return 12, 0, ""

    def faux_capture(chantier, sortie, *, scenario="", modele="", slot=""):
        scenarios_cap.append(scenario)
        assert modele == "" and slot == "", "seuls un personnage de `Modeles/` et un objet du catalogue se nomment"
        sortie.mkdir(parents=True, exist_ok=True)
        img = sortie / "Arene--vue-proche.png"
        img.write_bytes(b"\x89PNGunity")
        return True, [img], ""

    lignes_pc = studio_pc.travailler(
        projet_cto, gh, depot, issue=40, recette="assets/recettes/heros-guerrier",
        maintenant=lambda: MAINTENANT, executer_fn=exec_heros, verifier_fn=lambda _: [],
        integrer_fn=faux_integrer, tests_unity=faux_tests, capturer_fn=faux_capture,
        publier=faux_publier,
    )
    assert "pret-relecture-cto" in lignes_pc[0]
    assert appels_int == [("heros", ["unity/Assets/Larsen/Assets/3d/heros/heros-guerrier.fbx"])]
    assert filtres_tests == [pc.TESTS_STUDIO]
    assert scenarios_cap == ["studio-heros"]
    assert "en-cours" in gh.etiquettes(40)
    assert "fusion_auto" not in gh.noms_des_gestes()
    # catalogue.json a bien été marqué intégré avant l'enregistrement git.
    assert catalogue_apres_integration[0]["assets"][0]["integre"] is True

    # 3) Tour VPS : CTO Fable relit avec les 2 captures téléchargées ; son ACCEPTE incohérent devient CORRIGER.
    ps.tour()
    appel_cto_1 = agents.appels[1]
    assert appel_cto_1["outil"] == "claude" and "fable" in appel_cto_1["modele"]
    assert ".atelier/captures/heros-guerrier_apercu.png" in appel_cto_1["consigne"]
    assert ".atelier/captures/heros-guerrier_unity_Arene--vue-proche.png" in appel_cto_1["consigne"]
    assert (appel_cto_1["cwd"] / ".atelier" / "captures" / "heros-guerrier_unity_Arene--vue-proche.png").is_file()
    assert "fusion_auto" not in gh.noms_des_gestes()
    assert studio.marques_studio(gh.pr(pr_num)["comments"])[-1]["etat"] == studio.RETOUCHE_CTO

    # 4) Tour VPS suivant : Neon reprend conv-heros avec le constat du CTO.
    ps.tour()
    assert agents.appels[2]["outil"] == "antigravity"
    assert agents.appels[2]["reprise"] is True and agents.appels[2]["conversation"] == "conv-heros"
    assert "épaulette" in agents.appels[2]["consigne"]

    # 5) PC ré-exécute et repasse en pret_relecture_cto.
    studio_pc.travailler(
        projet_cto, gh, depot, issue=40, recette="assets/recettes/heros-guerrier",
        maintenant=lambda: MAINTENANT, executer_fn=exec_heros, verifier_fn=lambda _: [],
        integrer_fn=faux_integrer, tests_unity=faux_tests, capturer_fn=faux_capture,
        publier=faux_publier,
    )

    # 6) Tour VPS : CTO Fable rend ACCEPTE -> fusion_auto activée !
    ps.tour()
    assert agents.appels[3]["outil"] == "claude" and "fable" in agents.appels[3]["modele"]
    assert ("fusion_auto", pr_num) in gh.gestes
    assert studio.marques_studio(gh.pr(pr_num)["comments"])[-1]["etat"] == studio.VALIDE_CTO

    # 7) Une fois fusionnée sur GitHub, le tour suivant ferme l'issue en `livre`.
    gh.prs_[pr_num]["state"] = "MERGED"
    gh.prs_[pr_num]["mergedAt"] = (MAINTENANT + timedelta(minutes=1)).isoformat()
    ps.tour()
    assert gh.issue(40)["state"] == "CLOSED" and "livre" in gh.etiquettes(40)


def test_validation_cto_puis_proprietaire_et_blocage_apres_echecs(tmp_path):
    """Avec `validation_cto = true` ET `validation_proprietaire = true`, l'accord du CTO
    passe la PR en `en-attente-validation` sans activer `fusion_auto` tant que le propriétaire
    n'a pas validé ; deux échecs CTO sur la même révision bloquent l'asset pour le propriétaire."""
    (tmp_path / "atelier.toml").write_text(
        TOML + BLOC_STUDIO.replace("validation_cto = false", "validation_cto = true"),
        encoding="utf-8",
    )
    projet_double = charger(tmp_path)
    gh = FauxGitHub()
    depot = FauxDepot(tmp_path / "depot")
    depot.gh = gh
    gh.ajouter_issue(41, "Ennemi contact", etiquettes=("asset", "en-cours", "3d", "pc"))
    gh.ajouter_pr(301, "asset/41-ennemi-contact", commentaires=[
        studio.marque_studio(etat=studio.PRET_RELECTURE_CTO, sha="abcdef123456",
                             recette="assets/recettes/ennemi-contact", slot="ennemi:contact"),
    ])

    agents = AgentsMixtes(
        {"sortie": None, "code": 1},
        {"sortie": None, "code": 1},
    )
    ps = studio.PiloteStudio(projet_double, gh, depot, journal=tmp_path / "studio.jsonl",
                             executeur_agents=agents, maintenant=lambda: MAINTENANT, seul=41)
    ps.tour()
    assert studio.marques_studio(gh.pr(301)["comments"])[-1]["etat"] == studio.ECHEC_CTO
    ps.tour()
    ps.tour()  # 3e tour : 2 échecs déjà enregistrés sur ce sha -> bloque.
    assert "bloque" in gh.etiquettes(41)

    # Cas double garde (CTO ACCEPTE + validation_proprietaire=True -> en-attente-validation sans fusion_auto).
    gh.ajouter_issue(42, "SFX impact", etiquettes=("asset", "en-cours", "son", "pc"))
    gh.ajouter_pr(302, "asset/42-sfx-impact", commentaires=[
        studio.marque_studio(etat=studio.PRET_RELECTURE_CTO, sha="123456abcdef",
                             recette="assets/recettes/sfx-impact", slot="sfx:impact"),
    ])
    agents_ok = AgentsMixtes({
        "sortie": {
            "verdict": "ACCEPTE", "resume": "SFX propre.",
            "da_respectee": True, "integration_valide": True, "provenance_conforme": True, "constats": [],
        },
    })
    ps2 = studio.PiloteStudio(projet_double, gh, depot, journal=tmp_path / "studio2.jsonl",
                              executeur_agents=agents_ok, maintenant=lambda: MAINTENANT, seul=42)
    ps2.tour()
    assert "en-attente-validation" in gh.etiquettes(42)
    assert "fusion_auto" not in gh.noms_des_gestes()




def test_un_asset_bloque_passe_au_cto_qui_relance_fait_attendre_ou_abandonne(projet_studio, tmp_path):
    """Un asset arrêté n'appelle jamais le propriétaire : le CTO le relance avec
    une consigne (Neon reprend, compte de corrections remis à zéro, base fusionnée),
    le fait attendre (regardé de nouveau après `ATTENTE_CTO`), ou l'abandonne."""
    gh = FauxGitHub()
    depot = FauxDepot(tmp_path / "depot")
    depot.gh = gh
    gh.ajouter_issue(50, "Masse de ferraille", etiquettes=("asset", "bloque", "3d", "pc"),
                     corps="Identifiant : `masse`")
    gh.issues_[50]["comments"].append({"body": "Neon a arrêté : test Unity rouge sur master.\n"
                                       + studio.marque_studio(etat=studio.BLOQUE, raison="test Unity rouge",
                                                              session="conv-masse"),
                                       "author": {"login": "moi"}})
    marques_pr = [studio.marque_studio(etat=studio.ECHEC_CONTROLE, recette="assets/recettes/masse",
                                       fautes=["Unity EditMode en échec"], session="conv-masse")] * 3
    gh.ajouter_pr(400, "asset/50-masse-de-ferraille", commentaires=marques_pr)

    horloge = [MAINTENANT]
    agents = AgentsMixtes(
        {"sortie": {"decision": "attendre", "consigne": "", "pourquoi": "le test est rouge sur master"}},
        {"sortie": {"decision": "relancer", "consigne": "Rejoue la recette : le test est réparé sur master.",
                    "pourquoi": "réparé"}},
        {"conversation_id": "conv-masse",
         "sortie": {"etat": "pret_execution", "dossier_recette": "assets/recettes/masse",
                    "resume": "Recette rejouée.", "execution_pc": True}},
    )
    ps = studio.PiloteStudio(projet_studio, gh, depot, journal=tmp_path / "studio.jsonl",
                             executeur_agents=agents, maintenant=lambda: horloge[0], seul=50)

    # Le CTO fait attendre : l'asset reste bloqué, sans mention du propriétaire.
    ps.tour()
    assert agents.appels[0]["outil"] == "claude" and agents.appels[0]["lecture_seule"]
    assert "test Unity rouge" in agents.appels[0]["consigne"]
    assert "bloque" in gh.etiquettes(50)
    assert "@moi" not in gh.dits(50)
    ps.tour()
    assert len(agents.appels) == 1, "une attente décidée n'est pas redemandée avant son terme"

    # L'attente échue, le CTO relance : Neon reprend sa session avec la consigne, base fusionnée,
    # et les trois échecs d'avant ne le rebloquent pas.
    horloge[0] = MAINTENANT + studio.PiloteStudio.ATTENTE_CTO
    ps.tour()
    assert "en-cours" in gh.etiquettes(50) and "bloque" not in gh.etiquettes(50)
    ps.tour()
    neon = agents.appels[2]
    assert neon["outil"] == "antigravity" and neon["conversation"] == "conv-masse"
    assert "le test est réparé sur master" in neon["consigne"]
    assert "relance du CTO" in neon["consigne"] and "retour propriétaire" not in neon["consigne"]
    assert ("fusionner_base",) in depot.gestes
    assert ("lancer_workflow", "asset-pc.yml",
            {"issue": "50", "chantier": "asset-pc", "recette": "assets/recettes/masse"}) in gh.gestes

    # Un abandon ferme l'issue et sa PR.
    gh.ajouter_issue(51, "Vieux décor", etiquettes=("asset", "bloque", "3d", "pc"))
    gh.ajouter_pr(401, "asset/51-vieux-decor")
    ps2 = studio.PiloteStudio(projet_studio, gh, depot, journal=tmp_path / "studio2.jsonl",
                              executeur_agents=AgentsMixtes({"sortie": {"decision": "abandonner", "consigne": "",
                                                                        "pourquoi": "hors vision"}}),
                              maintenant=lambda: MAINTENANT, seul=51)
    ps2.tour()
    assert gh.issue(51)["state"] == "CLOSED"
    assert ("fermer_pr", 401) in [g[:2] for g in gh.gestes]


def test_un_asset_bloque_occupe_sa_place_dans_le_plafond_de_l_audit(projet_studio, tmp_path):
    gh = FauxGitHub()
    depot = FauxDepot(tmp_path / "depot")
    depot.gh = gh
    for n in (60, 61, 62):
        gh.ajouter_issue(n, f"Asset {n}", etiquettes=("asset", "bloque", "son", "pc"))
        gh.issues_[n]["comments"].append({"body": studio.marque_studio(
            etat=studio.DECISION_CTO, decision="attendre", quand=MAINTENANT.isoformat()), "author": {"login": "moi"}})
    agents = AgentsAgy()
    ps = studio.PiloteStudio(projet_studio, gh, depot, journal=tmp_path / "studio.jsonl",
                             executeur_agents=agents, maintenant=lambda: MAINTENANT)
    ps.tour()
    assert not agents.appels, "trois assets bloqués remplissent le plafond : pas d'audit"


# ------------------------------------------- un asset validé sort toujours seul
BLOC_PRODUCTION = (BLOC_STUDIO.replace("validation_cto = false", "validation_cto = true")
                   .replace("validation_proprietaire = true", "validation_proprietaire = false"))
REGISTRES = ["assets/catalogue.json", "assets/provenance.json",
             "unity/Assets/Larsen/Studio/Resources/CatalogueDesAssetsStudio.asset"]
RIEN_A_OUVRIR = {"sortie": {"resume": "rien à ouvrir", "demandes": []}}
ACCEPTE = {"sortie": {"verdict": "ACCEPTE", "resume": "Propre.", "da_respectee": True,
                      "integration_valide": True, "provenance_conforme": True, "constats": []}}


@pytest.fixture
def projet_production(tmp_path):
    """Le Studio réglé comme en production : le CTO valide, la fusion suit seule."""
    (tmp_path / "atelier.toml").write_text(TOML + BLOC_PRODUCTION, encoding="utf-8")
    return charger(tmp_path)


class DepotQuiNote(FauxDepot):
    """Un faux dépôt qui retient aussi les commandes git que le pilote passe en direct."""

    def git_code(self, *args, cwd=None):
        self.gestes.append(("git", *args))
        return 0, "", ""


def _studio(projet, tmp_path, agents, *, gh=None, horloge=None, **plus):
    gh = gh or FauxGitHub()
    depot = DepotQuiNote(tmp_path / "depot")
    depot.gh = gh
    horloge = horloge if horloge is not None else [MAINTENANT]
    ps = studio.PiloteStudio(projet, gh, depot, journal=tmp_path / "studio.jsonl", executeur_agents=agents,
                             maintenant=lambda: horloge[0], garder_les_traces=False, **plus)
    return gh, depot, ps


def _asset_valide(gh, numero, pr, *, sha="a" * 40, **de_la_pr):
    """Un asset que le CTO a validé, et dont la PR est encore ouverte."""
    gh.ajouter_issue(numero, f"SFX {numero}", etiquettes=("asset", "en-cours", "son", "pc"))
    recette = f"assets/recettes/sfx-{numero}"
    return gh.ajouter_pr(pr, f"asset/{numero}-sfx-{numero}", sha=sha, commentaires=[
        studio.marque_studio(etat=studio.PRET_RELECTURE_CTO, sha=sha, recette=recette, slot="sfx:impact",
                             session=f"conv-{numero}"),
        studio.marque_studio(etat=studio.VALIDE_CTO, sha=sha, recette=recette, slot="sfx:impact",
                             session=f"conv-{numero}"),
    ], **de_la_pr)


def _passage_du_pc(projet, gh, depot, numero):
    """Le passage du PC sur l'asset, avec une recette, un Unity et une publication dictés."""
    def recette(dossier, racine, **_):
        catalogue = racine / "assets" / "catalogue.json"
        catalogue.parent.mkdir(parents=True, exist_ok=True)
        catalogue.write_text(json.dumps({"version": 1, "assets": [{"id": f"sfx-{numero}", "categorie": "son"}]}),
                             encoding="utf-8")
        return ResultatRecette(True, f"sfx-{numero}", "son", [f"unity/Assets/Larsen/Assets/son/sfx-{numero}.wav"],
                               [], [], [], slot="sfx:impact")

    return studio_pc.travailler(
        projet, gh, depot, issue=numero, recette=f"assets/recettes/sfx-{numero}", maintenant=lambda: MAINTENANT,
        executer_fn=recette, verifier_fn=lambda _: [], integrer_fn=lambda *_: (True, "slot relié"),
        tests_unity=lambda chantier, sortie, filtre="": (12, 0, ""), capturer_fn=None, publier=lambda *_: [])


def test_une_creation_meshy_en_suspens_depuis_longtemps_s_annonce_au_proprietaire(projet_production, tmp_path):
    """Une attente que la chaîne ne lèvera pas seule, et qui dure, prend son propre titre sur la PR et y passe
    entière, avec la commande qui tranche à la main ; une attente ordinaire garde le sien. Le passage attend
    dans les deux cas : la marque reste `attente`, et le pilote le renverra."""
    from outils.assets.connecteurs import OperationMeshyEnSuspens
    gh, depot, _ = _studio(projet_production, tmp_path, AgentsMixtes())
    _asset_valide(gh, 95, 96)
    commande = "`meshy operations resolve larsen-brandr-ultime-238 --task-id <tâche>`"

    def passage(alerte: bool) -> str:
        def recette(dossier, racine, **_):
            raise OperationMeshyEnSuspens(("🚨 " if alerte else "") + "création Meshy en suspens : "
                                          + "deux tâches possibles, " * 12 + commande,
                                          operation="larsen-brandr-ultime-238", depuis_s=0, alerte=alerte)

        with pytest.raises(OperationMeshyEnSuspens):
            studio_pc.travailler(projet_production, gh, depot, issue=95, recette="assets/recettes/sfx-95",
                                 maintenant=lambda: MAINTENANT, executer_fn=recette, verifier_fn=lambda _: [],
                                 integrer_fn=None, tests_unity=None, capturer_fn=None, publier=lambda *_: [])
        assert studio.marques_studio(gh.pr(96)["comments"])[-1]["etat"] == studio.ATTENTE_PC
        return gh.pr(96)["comments"][-1]["body"]

    ordinaire = passage(alerte=False)
    assert ordinaire.startswith("⏳ **PC Studio** — passage en attente : OperationMeshyEnSuspens: ")
    longue = passage(alerte=True)
    assert longue.startswith("🚨 **PC Studio** — attente longue, à toi de trancher : 🚨 création Meshy")
    assert commande in longue and studio.marques_studio(gh.pr(96)["comments"])[-1].get("alerte") is True


def test_un_asset_valide_dont_la_pr_est_en_conflit_sort_seul(projet_production, tmp_path):
    """Deux assets validés sur la même base : le premier fusionné met l'autre en conflit sur les
    registres. Le pilote renvoie la PR au PC, qui reprend la base, y prend les registres tels
    qu'elle les porte et rejoue la recette, qui y remet l'entrée de l'asset : une seule poussée.
    Le verdict du CTO vaut pour la révision rejouée : il n'est pas rappelé, et la fusion suit."""
    agents = AgentsMixtes()
    gh, depot, ps = _studio(projet_production, tmp_path, agents, seul=91)
    _asset_valide(gh, 91, 94, mergeable="CONFLICTING")
    depot.conflits_ = list(REGISTRES)

    ps.tour()
    assert ("lancer_workflow", "asset-pc.yml",
            {"issue": "91", "chantier": "asset-pc", "recette": "assets/recettes/sfx-91"}) in gh.gestes
    assert studio.marques_studio(gh.pr(94)["comments"])[-1]["etat"] == studio.ENVOYE
    assert "pousser" not in depot.noms_des_gestes(), "le pilote essaie la fusion, il ne la pousse pas"
    assert not agents.appels and "fusion_auto" not in gh.noms_des_gestes()

    du_pilote = len(depot.gestes)
    _passage_du_pc(projet_production, gh, depot, 91)
    du_pc = depot.gestes[du_pilote:]
    assert ("git", "checkout", "--theirs", "--", *REGISTRES) in du_pc and ("git", "merge", "--abort") not in du_pc
    assert [g for g in du_pc if g[0] in ("enregistrer", "pousser")] == [
        ("enregistrer", "fusion de la base"),
        ("enregistrer", "Asset #91 — livrables générés et intégrés sur PC (sfx-91)"),
        ("pousser", "asset/91-sfx-91")]

    gh.prs_[94]["mergeable"] = "MERGEABLE"
    ps.tour()
    derniere = studio.marques_studio(gh.pr(94)["comments"])[-1]
    assert (derniere["etat"], derniere["sha"], derniere["reconduite"]) == (studio.VALIDE_CTO, depot.tete_, True)
    assert ("fusion_auto", 94) in gh.gestes and gh.tetes_fusionnees == [depot.tete_]
    assert not agents.appels, "une remise à jour ne rappelle pas le CTO"


def test_une_fusion_armee_est_retiree_quand_la_revision_jugee_va_changer(projet_production, tmp_path):
    """Une fusion automatique armée vaut pour toute révision poussée ensuite : GitHub ferait entrer
    la révision rejouée par le PC, la correction de Neon ou la retouche demandée dès sa CI verte,
    avant que quiconque l'ait jugée. Le pilote la retire avant de laisser changer la révision."""
    armee = {"mergeMethod": "SQUASH"}

    gh, depot, ps = _studio(projet_production, tmp_path / "conflit", AgentsMixtes(), seul=91)
    _asset_valide(gh, 91, 94, mergeable="CONFLICTING")["autoMergeRequest"] = dict(armee)
    depot.conflits_ = list(REGISTRES)
    ps.tour()
    noms = gh.noms_des_gestes()
    assert ("desarmer_fusion", 94) in gh.gestes and noms.index("desarmer_fusion") < noms.index("lancer_workflow")
    assert gh.pr(94)["autoMergeRequest"] is None

    gh, depot, ps = _studio(projet_production, tmp_path / "rouge", AgentsMixtes(), seul=92)
    _asset_valide(gh, 92, 95, ci="rouge")["autoMergeRequest"] = dict(armee)
    gh.table_ci = "tests\tfail\t1m2s\t\toutils : fichier audio illisible\ngitleaks\tpass\t9s\t\t"
    ps.tour()
    assert ("desarmer_fusion", 95) in gh.gestes
    assert studio.marques_studio(gh.pr(95)["comments"])[-1]["etat"] == studio.ECHEC_CONTROLE

    neon = {"conversation_id": "conv-93", "sortie": {"etat": "pret_execution", "resume": "WAV régénéré.",
                                                      "dossier_recette": "assets/recettes/sfx-93",
                                                      "execution_pc": True}}
    gh, depot, ps = _studio(projet_production, tmp_path / "retouche", AgentsMixtes(neon), seul=93)
    pr = _asset_valide(gh, 93, 96, ci="attente")
    pr["autoMergeRequest"] = dict(armee)
    pr["comments"].append({"body": "Le coup manque de grave, refais-le.", "author": {"login": "moi"},
                           "createdAt": MAINTENANT.isoformat()})
    ps.tour()
    noms = gh.noms_des_gestes()
    assert ("desarmer_fusion", 96) in gh.gestes
    assert studio.RETOUCHE_DEMANDEE in [m["etat"] for m in studio.marques_studio(gh.pr(96)["comments"])]

    gh, depot, ps = _studio(projet_production, tmp_path / "verte", AgentsMixtes(), seul=97)
    _asset_valide(gh, 97, 98, ci="attente")["autoMergeRequest"] = dict(armee)
    ps.tour()
    assert "desarmer_fusion" not in gh.noms_des_gestes(), "une révision validée qui attend sa CI reste armée"
    assert gh.pr(98)["autoMergeRequest"] == armee


def test_le_verdict_ne_vaut_pour_la_revision_rejouee_que_si_rien_de_juge_n_a_change():
    livree = {"etat": studio.PRET_RELECTURE_CTO, "integre": True}
    verdict, envoi, attente = ({"etat": e} for e in (studio.VALIDE_CTO, studio.ENVOYE, studio.ATTENTE_PC))
    assert studio.validation_reconductible([livree, verdict, envoi, livree])
    assert studio.validation_reconductible([livree, verdict, envoi, attente, envoi, livree])
    assert not studio.validation_reconductible([livree, verdict, envoi, dict(livree, integre=False)]), \
        "Unity n'a pas relié l'asset rejoué : le CTO le relit"
    assert not studio.validation_reconductible([livree, envoi, livree]), "jamais validé"
    assert not studio.validation_reconductible(
        [livree, verdict, {"etat": studio.ECHEC_CONTROLE}, {"etat": studio.PREPARE}, envoi, livree]), \
        "Neon y a retouché depuis le verdict"


def test_les_remises_a_jour_partent_une_a_la_fois(projet_production, tmp_path):
    """Deux PR validées en conflit sur les registres : remises à jour ensemble, la première entrée
    remettrait l'autre en conflit, et son passage au PC serait perdu. La seconde attend que la
    première soit entrée."""
    agents = AgentsMixtes(dict(RIEN_A_OUVRIR))
    gh, depot, ps = _studio(projet_production, tmp_path, agents)
    for numero in (91, 92):
        _asset_valide(gh, numero, 900 + numero, mergeable="CONFLICTING")
    depot.conflits_ = list(REGISTRES)

    def envoyes():
        return [g[2]["issue"] for g in gh.gestes if g[0] == "lancer_workflow"]

    ps.tour()
    ps.tour()
    assert envoyes() == ["91"]

    # Le PC a rejoué le premier, sa validation est reconduite : le second attend toujours qu'il entre.
    _passage_du_pc(projet_production, gh, depot, 91)
    gh.prs_[991]["mergeable"] = "MERGEABLE"
    ps.tour()
    assert ("fusion_auto", 991) in gh.gestes and envoyes() == ["91"]

    gh.prs_[991].update(state="MERGED", mergedAt="2026-12-10T10:00:00Z")
    ps.tour()
    assert gh.issue(91)["state"] == "CLOSED" and "livre" in gh.etiquettes(91)
    assert envoyes() == ["91", "92"]
    # L'audit du premier tour n'a rien demandé : la même consigne n'est pas reposée au second.
    assert [a["outil"] for a in agents.appels] == ["antigravity"], "un audit, et jamais le CTO"


class GitHubQuiCalcule(FauxGitHub):
    """GitHub ne sait pas tout de suite si une PR peut entrer : à la première lecture d'une PR,
    il répond `UNKNOWN`, et la valeur calculée aux suivantes."""

    def pr(self, numero):
        self.lues = getattr(self, "lues", set())
        pr = super().pr(numero)
        if numero in self.lues:
            return pr
        self.lues.add(numero)
        return dict(pr, mergeable="UNKNOWN")


def test_une_pr_dont_github_calcule_encore_l_etat_ne_retient_pas_les_autres(projet_production, tmp_path):
    """Deux PR validées en conflit, que GitHub dit d'abord `UNKNOWN` : aucune n'est tenue pour en
    route vers la fusion, sinon chacune attendrait l'autre et rien ne partirait."""
    gh, depot, ps = _studio(projet_production, tmp_path, AgentsMixtes(), gh=GitHubQuiCalcule())
    for numero in (91, 92):
        _asset_valide(gh, numero, 900 + numero, mergeable="CONFLICTING")
    depot.conflits_ = list(REGISTRES)

    ps.tour()
    assert [g[2]["issue"] for g in gh.gestes if g[0] == "lancer_workflow"] == ["91"]


def test_une_pr_validee_attend_sans_rien_dire_quand_le_pc_est_en_pause(projet_production, tmp_path):
    """Le PC en pause n'est pas une remise à jour qui échoue : rien ne se prépare, rien ne s'écrit."""
    gh, depot, ps = _studio(projet_production, tmp_path, AgentsMixtes(), seul=91)
    gh.variables_["PC_ACTIF"] = "non"
    _asset_valide(gh, 91, 94, mergeable="CONFLICTING")
    depot.conflits_ = ["unity/Assets/Larsen/Heros/Heros.cs"]

    ps.tour()
    ps.tour()
    assert not depot.gestes and "lancer_workflow" not in gh.noms_des_gestes()
    assert not gh.dits(91) and gh.etiquettes(91) == ["asset", "en-cours", "son", "pc"]


def test_une_revision_validee_qui_n_est_plus_la_tete_repasse_par_le_pc(projet_production, tmp_path):
    """La fusion ne vaut que pour la révision jugée : si la branche a bougé depuis, la demander
    échouerait à chaque tour. La PR repasse par le PC, comme une PR en conflit."""
    gh, depot, ps = _studio(projet_production, tmp_path, AgentsMixtes(), seul=91)
    _asset_valide(gh, 91, 94)["headRefOid"] = "b" * 40

    ps.tour()
    assert "fusion_auto" not in gh.noms_des_gestes()
    assert [g[2]["issue"] for g in gh.gestes if g[0] == "lancer_workflow"] == ["91"]


def test_une_remise_a_jour_qui_echoue_deux_fois_passe_au_cto(projet_production, tmp_path):
    """Un conflit hors des registres ne se résout pas seul : la fusion est annulée, l'échec se dit
    sur l'issue, et au deuxième le CTO tranche. Le propriétaire n'est jamais appelé."""
    agents = AgentsMixtes({"sortie": {"decision": "abandonner", "consigne": "", "pourquoi": "à refaire"}})
    gh, depot, ps = _studio(projet_production, tmp_path, agents, seul=91)
    _asset_valide(gh, 91, 94, mergeable="CONFLICTING")
    depot.conflits_ = ["assets/catalogue.json", "unity/Assets/Larsen/Heros/Heros.cs"]

    ps.tour()
    assert ("git", "merge", "--abort") in depot.gestes and "pousser" not in depot.noms_des_gestes()
    assert "en-cours" in gh.etiquettes(91) and "lancer_workflow" not in gh.noms_des_gestes()
    assert "Heros.cs" in gh.dits(91)
    ps.tour()
    assert "bloque" in gh.etiquettes(91) and "en-cours" not in gh.etiquettes(91)
    assert studio.marques_studio(gh.issue(91)["comments"])[-1]["etat"] == studio.BLOQUE
    assert not agents.appels and "@moi" not in gh.dits(91)
    ps.tour()
    assert [a["outil"] for a in agents.appels] == ["claude"] and "Heros.cs" in agents.appels[0]["consigne"]
    assert "attendre n'y change rien" in agents.appels[0]["consigne"]
    assert gh.issue(91)["state"] == "CLOSED" and gh.pr(94)["state"] == "CLOSED"


def test_la_fusion_d_un_asset_valide_se_rearme_et_ne_ferme_pas_l_audit(projet_production, tmp_path):
    """Une fusion que GitHub n'a pas armée est redemandée au tour suivant, une fois ; et trois assets
    validés qui attendent leur CI ne remplissent pas `en_attente_max` : l'audit passe."""
    agents = AgentsAgy(dict(RIEN_A_OUVRIR), dict(RIEN_A_OUVRIR))
    gh, depot, ps = _studio(projet_production, tmp_path, agents)
    for numero in (91, 92, 96):
        _asset_valide(gh, numero, 900 + numero, ci="attente")

    ps.tour()
    assert [g for g in gh.gestes if g[0] == "fusion_auto"] == [("fusion_auto", 991), ("fusion_auto", 992),
                                                                ("fusion_auto", 996)]
    assert gh.tetes_fusionnees == ["a" * 40] * 3
    assert len(agents.appels) == 1 and "Propose au plus 3 demande(s)" in agents.appels[0]["consigne"]
    ps.tour()
    assert gh.noms_des_gestes().count("fusion_auto") == 3, "une fusion armée ne se redemande pas"


def test_une_fusion_que_github_refuse_ne_fait_pas_partir_un_second_agent(projet_production, tmp_path):
    """Le verdict est posé avant la fusion : si GitHub la refuse, le tour s'arrête là comme après
    tout appel, et le suivant redemande la fusion sans rappeler le CTO."""
    from atelier.github import GitHubErreur

    agents = AgentsMixtes(dict(ACCEPTE), dict(ACCEPTE))
    gh, depot, ps = _studio(projet_production, tmp_path, agents)
    for numero in (91, 92):
        gh.ajouter_issue(numero, f"SFX {numero}", etiquettes=("asset", "en-cours", "son", "pc"))
        gh.ajouter_pr(900 + numero, f"asset/{numero}-sfx-{numero}", ci="attente", commentaires=[
            studio.marque_studio(etat=studio.PRET_RELECTURE_CTO, sha="a" * 40, recette=f"assets/recettes/sfx-{numero}")])
    armer, refus = gh.fusion_auto, [GitHubErreur("gh pr merge : GraphQL: Pull request is in unstable status")]
    gh.fusion_auto = lambda numero, tete=None: (_ for _ in ()).throw(refus.pop()) if refus else armer(numero, tete)

    ps.tour()
    assert len(agents.appels) == 1 and "fusion_auto" not in gh.noms_des_gestes()
    assert studio.marques_studio(gh.pr(991)["comments"])[-1]["etat"] == studio.VALIDE_CTO
    ps.tour()
    assert [g for g in gh.gestes if g[0] == "fusion_auto"] == [("fusion_auto", 991), ("fusion_auto", 992)]
    assert len(agents.appels) == 2, "le premier asset n'est pas relu, le second l'est"


def test_une_pr_d_asset_rouge_n_est_pas_fusionnee_et_revient_a_neon_avec_le_journal(projet_production, tmp_path):
    agents = AgentsMixtes(
        dict(ACCEPTE),
        {"conversation_id": "conv-73", "sortie": {"etat": "pret_execution", "resume": "WAV régénéré.",
                                                   "dossier_recette": "assets/recettes/sfx-73",
                                                   "execution_pc": True}},
    )
    gh, depot, ps = _studio(projet_production, tmp_path, agents)
    gh.ajouter_issue(73, "SFX 73", etiquettes=("asset", "en-cours", "son", "pc"))
    gh.ajouter_pr(173, "asset/73-sfx-73", ci="rouge", commentaires=[
        studio.marque_studio(etat=studio.PRET_RELECTURE_CTO, sha="a" * 40, recette="assets/recettes/sfx-73",
                             session="conv-73")])
    gh.table_ci = "tests\tfail\t1m2s\t\toutils : fichier audio illisible, Format not recognised\ngitleaks\tpass\t9s\t\t"

    ps.tour()
    assert "fusion_auto" not in gh.noms_des_gestes(), "une PR rouge n'est pas mise en fusion"
    marques = studio.marques_studio(gh.pr(173)["comments"])
    assert [m["etat"] for m in marques[-2:]] == [studio.VALIDE_CTO, studio.ECHEC_CONTROLE]
    assert "tests" in " ".join(marques[-1]["fautes"]) and "Format not recognised" in marques[-1]["retour"]
    ps.tour()
    neon = agents.appels[1]
    assert neon["outil"] == "antigravity" and neon["conversation"] == "conv-73"
    assert "Format not recognised" in neon["consigne"] and "`tests`" in neon["consigne"]


QUOTA_AGY = {"status": "ERROR", "code": 1, "erreur_flux":
             "Individual quota reached. Please upgrade your subscription to increase your limits. Resets in 2h30m0s."}


def test_un_refus_de_quota_vaut_pour_le_tour_et_attend_le_retour_annonce(projet_production, tmp_path):
    """Deux assets et l'audit attendent Neon, dont le quota est vide : un seul appel refusé, dit une
    fois sur l'issue, et plus aucun avant l'heure que l'outil annonce. Les marques d'attente ne
    cachent pas l'état de l'asset : au retour, Neon reprend la consigne du CTO."""
    horloge = [MAINTENANT]
    agents = AgentsAgy(dict(QUOTA_AGY), dict(QUOTA_AGY),
                       {"conversation_id": "conv-40", "sortie": {
                           "etat": "pret_execution", "dossier_recette": "assets/recettes/m40",
                           "resume": "Repris.", "execution_pc": True}})
    gh, depot, ps = _studio(projet_production, tmp_path, agents, horloge=horloge)
    relance = dict(etat=studio.RETOUCHE_DEMANDEE, retour="Reprends la base : le test est réparé.", relance=True)
    gh.ajouter_issue(40, "Modele 40", etiquettes=("asset", "en-cours", "3d", "pc"))
    gh.issues_[40]["comments"].append({"body": studio.marque_studio(
        recette="assets/recettes/m40", session="conv-40", **relance), "author": {"login": "moi"}})
    gh.ajouter_issue(41, "Modele 41", etiquettes=("asset", "en-cours", "3d", "pc"))
    gh.ajouter_pr(941, "asset/41-modele-41", commentaires=[studio.marque_studio(
        recette="assets/recettes/m41", session="conv-41", **relance)])

    ps.tour()
    assert len(agents.appels) == 1, "un refus de quota vaut pour tout le tour"
    attentes = studio.attentes_d_outil(gh.issue(40)["comments"])
    assert [(a["outil"], a["rappel"]) for a in attentes] == [
        ("antigravity", (MAINTENANT + timedelta(hours=2, minutes=30)).isoformat(timespec="seconds"))]
    assert "@moi" not in gh.dits(40) and not gh.dits(41)
    for minutes in (10, 20, 140):
        horloge[0] = MAINTENANT + timedelta(minutes=minutes)
        ps.tour()
    assert len(agents.appels) == 1, "aucun appel avant le retour annoncé"
    assert len(studio.attentes_d_outil(gh.issue(40)["comments"])) == 1, "l'attente se dit une fois"

    horloge[0] = MAINTENANT + timedelta(minutes=151)
    ps.tour()
    assert len(agents.appels) == 2 and len(studio.attentes_d_outil(gh.issue(40)["comments"])) == 2
    horloge[0] += timedelta(hours=2, minutes=31)
    ps.tour()
    assert len(agents.appels) == 3 and agents.appels[2]["reprise"] and agents.appels[2]["conversation"] == "conv-40"
    assert "le test est réparé" in agents.appels[2]["consigne"], "l'état de l'asset se lit sous ses attentes"


def test_un_audit_refuse_pour_quota_n_est_pas_rappele_a_chaque_tour(projet_production, tmp_path):
    """L'audit n'a pas d'issue où dire son attente : elle se dit sur le premier asset en cours, que
    chaque tour relit. Un asset validé qui attend sa fusion ne retient pas l'audit, il le porte."""
    horloge = [MAINTENANT]
    agents = AgentsAgy(dict(QUOTA_AGY), dict(RIEN_A_OUVRIR))
    gh, depot, ps = _studio(projet_production, tmp_path, agents, horloge=horloge)
    _asset_valide(gh, 91, 94, ci="attente")

    for minutes in (0, 10, 140):
        horloge[0] = MAINTENANT + timedelta(minutes=minutes)
        ps.tour()
    assert len(agents.appels) == 1 and len(studio.attentes_d_outil(gh.issue(91)["comments"])) == 1
    assert studio.marques_studio(gh.pr(94)["comments"])[-1]["etat"] == studio.VALIDE_CTO
    horloge[0] = MAINTENANT + timedelta(minutes=151)
    ps.tour()
    assert len(agents.appels) == 2


def test_un_audit_sans_demande_n_est_pas_repose_tant_que_rien_n_a_change(projet_production, tmp_path):
    """Neon n'a rien à demander : la même consigne ne lui est pas reposée à chaque tour. Elle l'est dès
    qu'elle change (un fournisseur, la file, les fichiers du jeu), et au bout du délai sinon. L'audit n'a
    pas d'issue : sa réponse se dit sur la dernière demande d'asset, ouverte ou fermée."""
    horloge = [MAINTENANT]
    agents = AgentsAgy(dict(RIEN_A_OUVRIR), dict(RIEN_A_OUVRIR), dict(RIEN_A_OUVRIR), dict(RIEN_A_OUVRIR))
    gh, depot, ps = _studio(projet_production, tmp_path, agents, horloge=horloge)
    gh.ajouter_issue(39, "SFX plus ancien", etiquettes=("asset", "livre", "son"), etat="CLOSED")
    gh.ajouter_issue(40, "SFX livré", etiquettes=("asset", "livre", "son"), etat="CLOSED")

    for minutes in (0, 10, 600):
        horloge[0] = MAINTENANT + timedelta(minutes=minutes)
        ps.tour()
    assert len(agents.appels) == 1, "une consigne identique a été reposée à Neon"
    assert len(studio.audits_sans_demande(gh.issue(40)["comments"])) == 1 and not gh.issue(39)["comments"]
    assert not studio.marques_studio(gh.issue(40)["comments"]), "la réponse de l'audit passe pour un état de l'asset"

    # La consigne change : Neon est rappelé tout de suite.
    meshy = _avec_fournisseurs(projet_production, modele_3d="meshy", animation="meshy")
    _, _, ps_meshy = _studio(meshy, tmp_path, agents, gh=gh, horloge=horloge)
    ps_meshy.tour()
    assert len(agents.appels) == 2

    # Un audit demandé à la main passe devant l'attente.
    _, _, ps_force = _studio(projet_production, tmp_path, agents, gh=gh, horloge=horloge, forcer_audit=True)
    ps_force.tour()
    assert len(agents.appels) == 3

    # Rien n'a changé, mais le délai est passé.
    ps.tour()
    assert len(agents.appels) == 3
    horloge[0] += studio.PiloteStudio.ATTENTE_AUDIT + timedelta(minutes=1)
    ps.tour()
    assert len(agents.appels) == 4


def test_un_audit_refuse_pour_quota_sans_asset_en_cours_n_est_pas_martele(projet_production, tmp_path):
    """Sans asset en cours, le refus de quota de l'audit se dit sur la dernière demande d'asset, que
    l'audit relit avant d'appeler."""
    horloge = [MAINTENANT]
    agents = AgentsAgy(dict(QUOTA_AGY), dict(RIEN_A_OUVRIR))
    gh, depot, ps = _studio(projet_production, tmp_path, agents, horloge=horloge)
    gh.ajouter_issue(40, "SFX livré", etiquettes=("asset", "livre", "son"), etat="CLOSED")

    for minutes in (0, 10, 140):
        horloge[0] = MAINTENANT + timedelta(minutes=minutes)
        ps.tour()
    assert len(agents.appels) == 1 and len(studio.attentes_d_outil(gh.issue(40)["comments"])) == 1
    horloge[0] = MAINTENANT + timedelta(minutes=151)
    ps.tour()
    assert len(agents.appels) == 2


def test_le_delai_d_un_quota_se_derive_de_ce_que_dit_l_outil_et_reste_borne():
    defaut, maximum = timedelta(hours=1), timedelta(hours=6)

    def rappel(raison):
        return studio.rappel_apres_quota(raison, MAINTENANT, defaut=defaut, maximum=maximum) - MAINTENANT

    assert rappel("agy : quota épuisé (« Resets in 18m17s. »)") == timedelta(minutes=18, seconds=17)
    assert rappel("agy : quota épuisé (« Individual quota reached. Resets in 135h49m38s. »)") == maximum
    assert rappel("claude : quota épuisé (« usage limit reached »)") == defaut
    assert rappel("agy : quota épuisé (« Resets in . »)") == defaut


def test_une_issue_fermee_par_la_fusion_passe_livre_et_son_chantier_est_retire(projet_production, tmp_path):
    """GitHub ferme l'issue à la fusion (« Closes #n ») avant le tour du pilote : il la range quand
    même, sans rien y écrire d'autre que son étiquette. Un asset abandonné n'est pas touché."""
    gh, depot, ps = _studio(projet_production, tmp_path, AgentsAgy(), seul=0)
    gh.ajouter_issue(50, "Modele 50", etiquettes=("asset", "en-cours", "3d", "pc"), etat="CLOSED")
    gh.ajouter_pr(950, "asset/50-modele-50", etat="MERGED")["mergedAt"] = "2026-12-06T07:38:57Z"
    gh.ajouter_issue(51, "Modele 51", etiquettes=("asset", "bloque", "3d", "pc"), etat="CLOSED")
    gh.ajouter_pr(951, "asset/51-modele-51", etat="CLOSED")

    ps.tour()
    assert gh.etiquettes(50) == ["asset", "3d", "pc", "livre"] and ("retirer", "asset-50") in depot.gestes
    assert gh.etiquettes(51) == ["asset", "bloque", "3d", "pc"] and ("retirer", "asset-51") not in depot.gestes
    assert not gh.issue(50)["comments"] and "fermer_issue" not in gh.noms_des_gestes()
    gestes = len(gh.gestes)
    ps.tour()
    assert len(gh.gestes) == gestes, "une issue rangée ne se range pas deux fois"


def test_rien_dans_les_consignes_de_neon_ne_fait_attendre_le_proprietaire():
    from atelier import studio_consignes
    note = studio_consignes.SCHEMA_PREPARATION_STUDIO["properties"]["note_proprietaire"]["description"]
    assert "CTO" in note and "propriétaire" not in note


# ------------------------------------------- les consignes suivent la vision
# Ce que la vision a quitté : un futur en ruine, ses machines sonores, sa
# musique en quatre couches. Une consigne qui le porte encore fait fabriquer
# des assets que le CTO doit refuser.
MOTS_DE_L_ANCIEN_UNIVERS = ("viking", "cyberpunk", "électro", "electro", "rouille", "4 couches",
                            "roguelite musical", "sur scène")
FICHE_DE_NEON = RACINE / ".agents" / "skills" / "larsen-studio-orchestrateur" / "SKILL.md"


def _avec_fournisseurs(projet, **fournisseurs):
    from dataclasses import replace
    return replace(projet, studio=replace(projet.studio, fournisseurs={**projet.studio.fournisseurs, **fournisseurs}))


def _toutes_les_consignes_du_studio(projet) -> dict[str, str]:
    from atelier import studio_consignes as sc
    textes = {
        "audit": sc.audit_projet(projet, ouvertes=[], fermees=[], places_libres=2),
        "retouche": sc.retoucher_asset(projet, numero=7, titre="Brandr", motif="retour du CTO (Fable)",
                                       dossier_recette="assets/recettes/brandr", fautes=["silhouette illisible"]),
        "validation": sc.valider_asset_cto(projet, numero=7, titre="Brandr", corps_issue="fiche", url_pr="https://x/pr/8",
                                           sha="abcdef123", dossier_recette="assets/recettes/brandr", slot="heros",
                                           rapport_pc="compte rendu"),
        "déblocage": sc.debloquer_asset_cto(projet, numero=7, titre="Brandr", corps_issue="fiche", raison="arrêté",
                                            issue="", pr="", dossier_recette="assets/recettes/brandr",
                                            relances=0, relances_max=2),
    }
    for categorie in ("3d", "animation", "son", "musique"):
        textes[f"préparation ({categorie})"] = sc.preparer_asset(
            projet, numero=7, titre="Brandr", corps="fiche", categorie=categorie,
            dossier_recette="assets/recettes/brandr")
    for nom in ("SCHEMA_AUDIT_STUDIO", "SCHEMA_PREPARATION_STUDIO", "SCHEMA_RETOUCHE_STUDIO",
                "SCHEMA_VALIDATION_CTO_STUDIO", "SCHEMA_DEBLOCAGE_CTO_STUDIO"):
        textes[nom] = json.dumps(getattr(sc, nom), ensure_ascii=False)
    return textes


def test_aucune_consigne_du_studio_ne_porte_l_ancien_univers(projet_studio):
    lus = 0
    for projet in (projet_studio, _avec_fournisseurs(projet_studio, modele_3d="meshy", animation="meshy")):
        for nom, texte in _toutes_les_consignes_du_studio(projet).items():
            lus += 1
            restes = [mot for mot in MOTS_DE_L_ANCIEN_UNIVERS if mot in texte.lower()]
            assert not restes, f"{nom} porte encore {restes}"
    assert lus == 2 * 13, "une consigne n'a pas été lue"

    fiche = FICHE_DE_NEON.read_text(encoding="utf-8").lower()
    assert len(fiche) > 500, "la fiche que Neon charge n'a pas été lue"
    restes = [mot for mot in MOTS_DE_L_ANCIEN_UNIVERS if mot in fiche]
    assert not restes, f"la fiche de Neon porte encore {restes}"
    for jeu in ("hades", "diablo"):
        assert jeu not in fiche, f"la fiche de Neon situe le jeu par un autre jeu : {jeu}"


def test_l_audit_de_neon_sert_la_finition_d_une_tranche(projet_studio):
    from atelier import studio_consignes
    consigne = studio_consignes.audit_projet(projet_studio, ouvertes=[], fermees=[], places_libres=2)
    # Le monde et la tranche que la vision décide.
    for repere in ("dark fantasy nordique", "Brandr", "champ de tertres", "roi de tertre", "veilleuse de feu"):
        assert repere in consigne, repere
    # Le jeu ne grossit plus : un asset habille ce qui existe, dans l'étape que le cap mène.
    assert "ne grossit plus" in consigne and "Rien de neuf avant la tranche tenue" in consigne
    assert "gelé" in consigne
    # La chaîne ne génère pas de musique.
    assert "Ne demande aucune musique" in consigne
    # La vision passe devant une fiche ou une recette qui la contredit.
    assert "fait foi" in consigne


def test_neon_ne_demande_un_modele_que_si_meshy_le_fabrique(projet_studio):
    from atelier import studio_consignes

    def audit(projet):
        return studio_consignes.audit_projet(projet, ouvertes=[], fermees=[], places_libres=2)

    # Par script, un modèle serait refait : Neon n'en demande aucun.
    par_script = audit(projet_studio)
    assert "Ne demande rien en `3d` ni en `animation`" in par_script
    assert "Brandr d'abord" not in par_script

    # Le modèle vient de Meshy, l'animation encore d'un script : seule l'animation est fermée.
    a_moitie = audit(_avec_fournisseurs(projet_studio, modele_3d="meshy"))
    assert "Ne demande rien en `animation`" in a_moitie and "en `3d`" not in a_moitie

    # Meshy branché : les personnages à squelette, le héros d'abord, sous le plafond de crédits.
    branche = audit(_avec_fournisseurs(projet_studio, modele_3d="meshy", animation="meshy"))
    assert "Ne demande rien en" not in branche
    assert "Brandr d'abord" in branche and "squelette" in branche
    assert "credits_meshy_max_par_asset" in branche and "credits_meshy_max_par_asset" not in par_script


def test_un_personnage_de_modeles_se_photographie_par_son_nom():
    """Le slot `modele:<nom>` montre le personnage livré dans `Modeles/<nom>/` : la capture le pose par son nom."""
    assert studio_pc._scenario_capture_studio("modele:brandr") == "studio-personnage"
    assert studio_pc._modele_du_slot("modele:brandr") == "brandr"
    assert studio_pc._scenario_capture_studio("heros") == "studio-heros" and studio_pc._modele_du_slot("heros") == ""
    assert studio_pc._modele_du_slot("decor:porte-arene") == ""


@pytest.mark.parametrize("slot", ["decor:porte-arene", "objet:gilet-de-cuir-brut", "arme:hache-du-grand-ampli"])
def test_un_decor_un_objet_une_arme_se_photographient_par_leur_slot(slot):
    """Le catalogue range un décor, un objet ou une arme sous son slot entier : la capture `studio-decor` le pose
    à côté du héros par ce slot."""
    assert studio_pc._scenario_capture_studio(slot) == "studio-decor"
    assert studio_pc._objet_du_slot(slot) == slot
    assert studio_pc._modele_du_slot(slot) == ""


@pytest.mark.parametrize("slot, scenario", [
    ("heros", "studio-heros"), ("ennemi:lourd", "studio-ennemis"), ("modele:brandr", "studio-personnage"),
    ("sfx:impact", ""), ("", ""),
])
def test_seul_un_objet_du_catalogue_se_nomme_par_son_slot(slot, scenario):
    assert studio_pc._scenario_capture_studio(slot) == scenario
    assert studio_pc._objet_du_slot(slot) == ""


def test_le_pc_photographie_un_decor_en_jeu_par_son_slot(projet_studio, tmp_path):
    """Bout en bout côté PC : un décor intégré au catalogue part à la capture `studio-decor` avec son slot, et
    sa photo en jeu rejoint les aperçus que le CTO relira."""
    gh = FauxGitHub()
    depot = FauxDepot(tmp_path / "depot")
    depot.gh = gh
    gh.ajouter_issue(52, "Modèle 3D de la porte de l'arène",
                     corps="- Identifiant : `porte-arene`\n- Slot : `decor:porte-arene`\n",
                     etiquettes=("asset", "en-cours", "3d", "pc"))

    def recette(dossier, racine, **_):
        catalogue = racine / "assets" / "catalogue.json"
        catalogue.parent.mkdir(parents=True, exist_ok=True)
        catalogue.write_text(json.dumps({"version": 1, "assets": [
            {"id": "porte-arene", "categorie": "3d", "slot": "decor:porte-arene", "integre": False}
        ]}), encoding="utf-8")
        return ResultatRecette(True, "porte-arene", "3d", ["unity/Assets/Larsen/Assets/3d/decor/porte-arene.fbx"],
                               [], [], [], slot="decor:porte-arene")

    captures_demandees: list[dict] = []

    def capture(chantier, sortie, *, scenario="", modele="", slot=""):
        captures_demandees.append({"scenario": scenario, "modele": modele, "slot": slot})
        sortie.mkdir(parents=True, exist_ok=True)
        image = sortie / "Arene--a-cote-du-heros.png"
        image.write_bytes(b"\x89PNGunity")
        return True, [image], ""

    publiees: list[str] = []
    studio_pc.travailler(
        projet_studio, gh, depot, issue=52, recette="assets/recettes/porte-arene", maintenant=lambda: MAINTENANT,
        executer_fn=recette, verifier_fn=lambda _: [], integrer_fn=lambda *_: (True, "slot relié"),
        tests_unity=lambda chantier, sortie, filtre="": (12, 0, ""), capturer_fn=capture,
        publier=lambda d, dep, images, dossier: publiees.extend(Path(i).name for i in images) or [],
    )
    assert captures_demandees == [{"scenario": "studio-decor", "modele": "", "slot": "decor:porte-arene"}]
    assert publiees == ["porte-arene_unity_Arene--a-cote-du-heros.png"]
    assert "1 photo(s) (studio-decor)" in gh.dits(52)


def test_la_recette_d_un_modele_suit_son_fournisseur(projet_studio):
    from atelier import studio_consignes

    def preparation(projet, categorie):
        return studio_consignes.preparer_asset(projet, numero=7, titre="Brandr", corps="fiche", categorie=categorie,
                                               dossier_recette="assets/recettes/brandr")

    par_script = preparation(projet_studio, "animation")
    assert "generer.py" in par_script and "actions_meshy" not in par_script

    meshy = preparation(_avec_fournisseurs(projet_studio, modele_3d="meshy", animation="meshy"), "animation")
    assert "actions_meshy" in meshy and "squelette" in meshy
    assert "generer.py" not in meshy, "un modèle de Meshy ne s'écrit pas en script Blender"
    # Un personnage : son dossier dans les modèles du jeu, son slot, et les clips de la table, jamais inventés.
    assert "unity/Assets/Larsen/Modeles/<id>" in meshy and "`modele:<id>`" in meshy
    from outils.assets.reglages import charger_gestes_meshy
    for jeu, gestes in charger_gestes_meshy().items():
        assert "{" + ", ".join(f'"{g}": {c.action_id}' for g, c in gestes.items()) + "}" in meshy, jeu
        for g, c in gestes.items():
            assert not c.note or c.note in meshy, f"la note de {jeu}.{g} n'arrive pas à Neon"
    # Un modèle sans squelette ne reçoit pas la table des gestes.
    objet = preparation(_avec_fournisseurs(projet_studio, modele_3d="meshy", animation="meshy"), "3d")
    assert "actions_meshy" not in objet and "gestes_meshy" not in objet

    # Une demande de musique ne se prépare pas : la chaîne n'en génère pas.
    musique = preparation(projet_studio, "musique")
    assert "ne génère pas de musique" in musique and '`etat: "refus"`' in musique
    assert "bpm" not in musique


def test_le_cto_juge_un_asset_d_apres_la_vision_pas_d_apres_sa_fiche(projet_studio):
    from atelier import studio_consignes
    consigne = studio_consignes.valider_asset_cto(
        projet_studio, numero=7, titre="Coup reçu", corps_issue="fiche", url_pr="https://x/pr/8", sha="abcdef123",
        dossier_recette="assets/recettes/sfx-coup-recu", slot="sfx:coup_recu", rapport_pc="compte rendu")
    assert "fait foi" in consigne and "dark fantasy nordique" in consigne
    # Les deux couleurs que le contrôle et la vision réservent au danger.
    assert "vert spectral" in consigne and "outils/assets/reglages.toml" in consigne
    # Un son ne s'écoute pas depuis une session : sa recette se lit.
    assert "recette_audio" in consigne
    da = studio_consignes.SCHEMA_VALIDATION_CTO_STUDIO["properties"]["da_respectee"]["description"]
    assert "docs/VISION.md" in da
    # Un personnage de `Modeles/` n'entre pas au catalogue Unity : le CTO ne le prend pas pour une intégration ratée.
    assert "modele:<id>" in consigne and "unity/Assets/Larsen/Modeles/<id>/" in consigne


def _git(dossier, *args):
    fini = subprocess.run(["git", "-c", "user.name=essai", "-c", "user.email=essai@example.invalid",
                           "-c", "core.autocrlf=false", *args],
                          cwd=dossier, capture_output=True, text=True, encoding="utf-8")
    assert fini.returncode == 0, f"git {' '.join(args)} : {fini.stderr}"
    return fini.stdout


@pytest.mark.skipif(shutil.which("git") is None, reason="git n'est pas installé")
def test_un_conflit_de_registres_prend_la_base_et_la_recette_rejouee_y_remet_son_entree(tmp_path):
    """Sur un vrai dépôt git : deux assets ajoutent leur entrée aux mêmes registres. La fusion de la
    base se conclut avec les registres de la base, et l'écriture que le PC rejoue y remet l'entrée de
    l'asset, une seule fois. Un conflit sur un autre fichier annule la fusion et rend la branche intacte."""
    from atelier.depot import Depot
    from outils.assets import executer as exec_recette

    catalogue, unity = REGISTRES[0], REGISTRES[2]
    _git(tmp_path, "init", "--quiet", "--bare", "--initial-branch=master", "origine.git")
    _git(tmp_path, "clone", "--quiet", "origine.git", "clone")
    clone = tmp_path / "clone"
    _git(clone, "config", "core.autocrlf", "false")

    def ecrire(asset, note=None):
        exec_recette._mettre_a_jour_catalogue(clone / catalogue, {"id": asset, "categorie": "son"})
        cible = clone / unity
        cible.parent.mkdir(parents=True, exist_ok=True)
        cible.write_text((cible.read_text(encoding="utf-8") if cible.is_file() else "sons:\n")
                         + f"  - cle: {asset}\n", encoding="utf-8", newline="\n")
        if note:
            (clone / "note.md").write_text(note, encoding="utf-8", newline="\n")
        _git(clone, "add", "-A")
        _git(clone, "commit", "--quiet", "-m", f"asset {asset}")

    def ids():
        return [a["id"] for a in json.loads((clone / catalogue).read_text(encoding="utf-8"))["assets"]]

    ecrire("a", note="base\n")
    _git(clone, "push", "--quiet", "origin", "HEAD:master")
    for branche, asset, note in (("asset/7-x", "x", None), ("asset/8-y", "y", "asset\n")):
        _git(clone, "checkout", "--quiet", "-b", branche, "origin/master")
        ecrire(asset, note=note)
    _git(clone, "checkout", "--quiet", "-B", "master", "origin/master")
    ecrire("b", note="master\n")
    _git(clone, "push", "--quiet", "origin", "HEAD:master")
    sur_master = (clone / unity).read_text(encoding="utf-8")

    depot = Depot(clone, "master", email="pilote@example.invalid")
    depot.fetch()

    _git(clone, "checkout", "--quiet", "asset/7-x")
    assert studio_pc._reprendre_la_base(depot, clone) == []
    assert ids() == ["a", "b"] and (clone / unity).read_text(encoding="utf-8") == sur_master
    assert not _git(clone, "status", "--porcelain") and len(_git(clone, "rev-list", "--parents", "-n", "1", "HEAD").split()) == 3
    exec_recette._mettre_a_jour_catalogue(clone / catalogue, {"id": "x", "categorie": "son"})
    exec_recette._mettre_a_jour_catalogue(clone / catalogue, {"id": "x", "categorie": "son"})
    assert ids() == ["a", "b", "x"], "l'écriture d'une entrée la remplace : la rejouer ne la double pas"

    _git(clone, "checkout", "--quiet", "--force", "asset/8-y")
    tete = _git(clone, "rev-parse", "HEAD")
    assert "note.md" in studio_pc._reprendre_la_base(depot, clone)
    assert _git(clone, "rev-parse", "HEAD") == tete and not _git(clone, "status", "--porcelain")
    assert ids() == ["a", "y"]


# ------------------------------------------- une attente du PC qui dure
MESHY_EN_SUSPENS = ("ConnecteurIndisponible: Meshy n'a pas dit si la tâche est créée : elle n'est pas relancée "
                    "à l'aveugle : submission_unknown")


def _asset_qui_attend(gh, numero, pr, *, attentes, premiere, derniere, raison=MESHY_EN_SUSPENS,
                      titre="Personnage animé du héros"):
    """Un asset en cours dont chaque passage au PC est revenu en attente, de `premiere` à `derniere`,
    comme celui du héros du 12/12 : renvoyé, revenu en attente, sans jamais avancer."""
    gh.ajouter_issue(numero, titre, etiquettes=("asset", "en-cours", "animation", "pc"))
    recette = f"assets/recettes/asset-{numero}"
    commentaires = [studio.marque_studio(etat=studio.PREPARE, recette=recette, session=f"conv-{numero}")]
    pas = (derniere - premiere) / max(attentes - 1, 1)
    for i in range(attentes):
        quand = premiere + pas * i
        commentaires += [
            "Exécution envoyée au PC.\n" + studio.marque_studio(
                etat=studio.ENVOYE, chantier="asset-pc", recette=recette, session=f"conv-{numero}",
                quand=(quand - timedelta(seconds=15)).isoformat(timespec="seconds")),
            f"⏳ **PC Studio** — passage en attente : {raison}\n" + studio.marque_studio(
                etat=studio.ATTENTE_PC, recette=recette, quand=quand.isoformat(timespec="seconds")),
        ]
    return gh.ajouter_pr(pr, f"asset/{numero}-{lots.slug(titre)}", commentaires=commentaires)


def _envois(gh, numero):
    return [g for g in gh.gestes if g[0] == "lancer_workflow" and g[2]["issue"] == str(numero)]


def test_une_attente_qui_dure_est_renvoyee_de_plus_en_plus_loin_jamais_au_dela_de_deux_heures():
    """Du 12/12 à 4 h au 13/12 à 9 h, la demande du héros a été renvoyée au PC 58 fois, à chaque fois
    revenue en attente pour la même cause. Le délai double maintenant à chaque attente de suite."""
    premier, maximum = timedelta(minutes=15), timedelta(hours=2)
    assert [studio.delai_de_renvoi(n, premier=premier, maximum=maximum) for n in range(1, 8)] == [
        timedelta(minutes=m) for m in (15, 30, 60, 120, 120, 120, 120)]
    assert studio.delai_de_renvoi(10_000, premier=premier, maximum=maximum) == maximum
    envoi, attente = {"etat": studio.ENVOYE}, {"etat": studio.ATTENTE_PC}
    assert studio.attentes_de_suite([attente, {"etat": studio.PREPARE}, envoi, attente, envoi, attente]) == [
        attente, attente], "une recette refaite remet le compte à zéro"
    assert studio.attentes_de_suite([envoi, attente, envoi]) == [attente], "un envoi n'est pas une avancée"
    assert studio.attentes_de_suite([{"etat": studio.PRET_RELECTURE_CTO}]) == []


def test_le_pilote_espace_les_renvois_d_une_attente_qui_revient(projet_production, tmp_path):
    horloge = [MAINTENANT]
    gh, _, ps = _studio(projet_production, tmp_path, AgentsMixtes(), horloge=horloge, seul=60)
    _asset_qui_attend(gh, 60, 263, attentes=2, premiere=MAINTENANT - timedelta(minutes=50),
                      derniere=MAINTENANT - timedelta(minutes=20))
    ps.tour()
    assert _envois(gh, 60) == [], "deux attentes de suite : renvoi au bout d'une demi-heure, pas d'un quart d'heure"
    horloge[0] = MAINTENANT + timedelta(minutes=11)
    ps.tour()
    assert len(_envois(gh, 60)) == 1

    gh, _, ps = _studio(projet_production, tmp_path / "une", AgentsMixtes(), seul=61)
    _asset_qui_attend(gh, 61, 264, attentes=1, premiere=MAINTENANT - timedelta(minutes=16),
                      derniere=MAINTENANT - timedelta(minutes=16))
    ps.tour()
    assert len(_envois(gh, 61)) == 1, "une première attente repart au bout d'un quart d'heure, comme avant"


def _prete_derriere(gh, numero):
    gh.ajouter_issue(numero, "Personnage animé du pillard", etiquettes=("asset", "pret", "animation", "pc"),
                     corps="Identifiant : `pillard`")
    return AgentsAgy({"conversation_id": f"conv-{numero}", "sortie": {
        "etat": "pret_execution", "dossier_recette": "assets/recettes/pillard", "resume": "Pillard.",
        "execution_pc": True},
        "fichiers": {"assets/recettes/pillard/spec.json": '{"id":"pillard","categorie":"animation"}'}})


def test_une_attente_longue_s_annonce_une_fois_et_laisse_sa_place_sur_le_pc(projet_production, tmp_path):
    """Pendant les 29 h où le héros attendait, le pillard et le porte-bouclier, prêts, n'ont pas eu le PC : il
    n'en mène qu'un, et le héros le gardait. Au-delà de trois heures sans avancer, l'attente se dit une fois,
    et la demande suivante prend le PC ; l'asset qui attend reste en cours et repart seul plus tard."""
    horloge, gh = [MAINTENANT], FauxGitHub()
    agents = _prete_derriere(gh, 62)
    agents.reponses.append(RIEN_A_OUVRIR)  # l'audit du deuxième tour, la file ayant de la place
    gh, _, ps = _studio(projet_production, tmp_path, agents, gh=gh, horloge=horloge)
    _asset_qui_attend(gh, 60, 263, attentes=5, premiere=MAINTENANT - timedelta(hours=4),
                      derniere=MAINTENANT - timedelta(minutes=10))
    ps.tour()

    annonces = [c["body"] for c in gh.pr(263)["comments"] if "🚨 **Studio**" in c["body"]]
    assert len(annonces) == 1
    assert annonces[0].startswith("🚨 **Studio** — cet asset attend le PC depuis 4 h sans avancer (5 passages")
    assert "Meshy n'a pas dit si la tâche est créée" in annonces[0]
    assert studio.marques_studio(gh.pr(263)["comments"])[-1]["etat"] == studio.ATTENTE_PC, \
        "l'annonce ne change pas où en est l'asset"
    assert _envois(gh, 60) == [], "cinq attentes de suite : le renvoi attend deux heures"
    assert "en-cours" in gh.etiquettes(60)
    assert "en-cours" in gh.etiquettes(62) and len(agents.appels) == 1, "la demande suivante a pris le PC"
    assert len(_envois(gh, 62)) == 1

    horloge[0] = MAINTENANT + timedelta(minutes=10)
    ps.tour()
    assert sum("🚨 **Studio**" in c["body"] for c in gh.pr(263)["comments"]) == 1, "l'attente se dit une fois"

    horloge[0] = MAINTENANT + timedelta(hours=1, minutes=51)
    ps.tour()
    assert len(_envois(gh, 60)) == 1, "l'asset qui attend repart seul au bout de deux heures"


def test_avant_trois_heures_l_asset_qui_attend_garde_sa_place(projet_production, tmp_path):
    # Neon n'est appelé que pour l'audit, la file ayant de la place : il n'a rien à ouvrir.
    gh, _, ps = _studio(projet_production, tmp_path, AgentsAgy(RIEN_A_OUVRIR))
    _prete_derriere(gh, 62)
    _asset_qui_attend(gh, 60, 263, attentes=4, premiere=MAINTENANT - timedelta(hours=2, minutes=50),
                      derniere=MAINTENANT - timedelta(minutes=10))
    ps.tour()
    assert "pret" in gh.etiquettes(62) and _envois(gh, 62) == []
    assert not any("🚨 **Studio**" in c["body"] for c in gh.pr(263)["comments"])


def test_le_journal_du_matin_dit_l_asset_que_le_pc_ne_fabrique_plus_sans_jargon(projet_production):
    """Personne n'était prévenu : le PC écrit sous le compte du propriétaire, qui ne reçoit pas de
    notification de ses propres commentaires. Le journal du matin le lui dit."""
    from atelier import journal, suivi
    gh = FauxGitHub()
    _asset_qui_attend(gh, 60, 263, attentes=5, premiere=MAINTENANT - timedelta(hours=29),
                      derniere=MAINTENANT - timedelta(minutes=10))
    _asset_qui_attend(gh, 70, 270, attentes=3, premiere=MAINTENANT - timedelta(hours=4),
                      derniere=MAINTENANT - timedelta(minutes=5), titre="Pierre dressée",
                      raison="le chantier `asset-pc` est déjà occupé")
    _asset_qui_attend(gh, 80, 280, attentes=2, premiere=MAINTENANT - timedelta(minutes=40),
                      derniere=MAINTENANT - timedelta(minutes=5), titre="Talisman")
    pour_toi = journal.releve(gh, projet_production, MAINTENANT).pour_toi
    assert pour_toi == [
        "« Personnage animé du héros » ne se fabrique plus depuis 29 h : l'ordinateur dédié au jeu répond "
        "« Meshy n'a pas dit si la tâche est créée » ([le détail](https://x/pull/263)). "
        "Il repart seul dès que la cause est levée",
        "« Pierre dressée » ne se fabrique plus depuis 4 h sur l'ordinateur dédié au jeu "
        "([le détail](https://x/pull/270)). Il repart seul dès que la cause est levée",
    ]
    assert suivi.jargon_detecte("\n".join(pour_toi)) == []
