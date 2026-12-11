"""Ce que la chaîne appelle dans le projet Unity y existe sous le nom qu'elle emploie.

Le PC lance Unity par des noms écrits de ce côté-ci (une méthode d'éditeur, des arguments, une assembly de tests,
un exécutable) : renommer l'un d'eux d'un seul côté ne casse aucune compilation, et le passage d'un lot ne
photographierait ou ne construirait plus rien. Ces tests lisent le vrai projet : ils ne lancent pas Unity.
"""

from __future__ import annotations

import json
from pathlib import Path
import re

import pytest

from atelier import pc, testeur
from conftest import RACINE

UNITY = RACINE / pc.PROJET_UNITY
BUILD = RACINE / ".github" / "workflows" / "build-nuit.yml"


def _sources() -> dict[Path, str]:
    """Le code du projet, hors des packs achetés."""
    trouves = {f: f.read_text(encoding="utf-8") for f in (UNITY / "Assets").rglob("*.cs") if "Vendor" not in f.parts}
    assert trouves, f"aucun script sous {UNITY / 'Assets'} : le projet Unity n'est pas là"
    return trouves


def _porte(methode: str) -> list[Path]:
    """Les fichiers qui portent `Espace.Classe.Methode`, statique, publique et sans argument : ce que
    `-executeMethod` sait appeler."""
    espace, classe, nom = methode.rsplit(".", 2)
    return [f for f, texte in _sources().items()
            if re.search(rf"\bnamespace\s+{re.escape(espace)}\s*$", texte, re.M)
            and re.search(rf"\bpublic\s+static\s+class\s+{re.escape(classe)}\b", texte)
            and re.search(rf"\bpublic\s+static\s+void\s+{re.escape(nom)}\s*\(\s*\)", texte)]


def _arguments_du_jeu(argv: list[str]) -> list[str]:
    """Les arguments que seul le projet sait lire : ceux qui portent son nom."""
    return [a for a in argv if re.fullmatch(r"-larsen[A-Z]\w*", a)]


@pytest.fixture
def unity_dicte(monkeypatch):
    """Unity n'est pas lancé : on garde la ligne de commande que le PC lui aurait passée."""
    lignes: list[list[str]] = []
    monkeypatch.setattr(pc, "_lancer_unity", lambda argv, delai: lignes.append(argv) or 0)
    return lignes


def test_la_version_d_unity_se_lit_dans_le_projet():
    assert re.fullmatch(r"\d+\.\d+\.\d+\w+", pc.unity_de(UNITY).parent.parent.name)


def test_la_methode_de_capture_existe_dans_le_projet():
    assert len(_porte(pc.METHODE_CAPTURE)) == 1, pc.METHODE_CAPTURE
    assert not _porte("Larsen.Capture.MethodeQuiNExistePas"), "la recherche trouverait n'importe quoi"


def test_la_capture_lit_les_arguments_que_le_pc_lui_passe(unity_dicte, tmp_path):
    pc.compiler_et_photographier(RACINE, tmp_path / "captures", scenario="exemple")
    arguments = _arguments_du_jeu(unity_dicte[0])
    assert len(arguments) == 2, "le dossier des captures et le groupe du scénario"
    [source] = _porte(pc.METHODE_CAPTURE)
    for argument in arguments:
        assert f'"{argument}"' in source.read_text(encoding="utf-8"), f"{argument} n'est lu nulle part dans {source.name}"


def test_l_integration_studio_existe_et_lit_les_arguments_du_pc(unity_dicte, tmp_path):
    pc.integrer_asset_studio(RACINE, "heros", ["unity/Assets/Larsen/Assets/3d/heros/heros.fbx"], tmp_path / "int")
    arguments = _arguments_du_jeu(unity_dicte[0])
    assert set(arguments) == {"-larsenSlot", "-larsenChemins"}
    [source] = _porte(pc.METHODE_INTEGRATION_STUDIO)
    texte = source.read_text(encoding="utf-8")
    for argument in arguments:
        assert f'"{argument}"' in texte, f"{argument} n'est lu nulle part dans {source.name}"
    for classe in pc.TESTS_STUDIO.split(";"):
        nom_classe = classe.rsplit(".", 1)[-1]
        assert any(re.search(rf"\bclass\s+{re.escape(nom_classe)}\b", src) for src in _sources().values()), classe


def test_un_personnage_de_modeles_se_photographie_et_s_integre_avec_ce_que_le_projet_lit(unity_dicte, tmp_path):
    """Le groupe `studio-personnage` lit le nom du personnage que le PC passe ; la réussite de son intégration
    se dit avec le mot que le PC cherche dans le journal."""
    from atelier import studio_pc
    pc.compiler_et_photographier(RACINE, tmp_path / "captures", scenario=studio_pc._scenario_capture_studio("modele:brandr"),
                                 modele=studio_pc._modele_du_slot("modele:brandr"))
    argv = unity_dicte[0]
    assert argv[argv.index("-larsenModele") + 1] == "brandr"
    groupe = argv[argv.index("-larsenScenario") + 1]
    scenarios = [texte for texte in _sources().values() if f'[ScenarioDeCapture("{groupe}"' in texte]
    assert len(scenarios) == 1, f"aucun scénario du groupe {groupe}"
    assert '"-larsenModele"' in scenarios[0], f"le groupe {groupe} ne lit pas -larsenModele"
    [source] = _porte(pc.METHODE_INTEGRATION_STUDIO)
    texte = source.read_text(encoding="utf-8")
    assert f'"{studio_pc.PREFIXE_MODELE}"' in texte, "IntegrationStudio ne reconnaît pas le slot d'un personnage"
    assert f'"{pc.REUSSITES_DE_L_INTEGRATION[0]}"' in texte, "le mot de la réussite n'est pas celui que le PC lit"


@pytest.mark.parametrize("slot", ["decor:porte-arene", "objet:gilet-de-cuir-brut", "arme:hache-du-grand-ampli"])
def test_un_objet_du_catalogue_se_photographie_avec_ce_que_le_projet_lit(unity_dicte, tmp_path, slot):
    """Le groupe que le PC nomme pour un décor, un objet ou une arme lit le slot que le PC passe, et le catalogue
    du Studio range un modèle sous ce préfixe."""
    from atelier import studio_pc
    pc.compiler_et_photographier(RACINE, tmp_path / "captures", scenario=studio_pc._scenario_capture_studio(slot),
                                 slot=studio_pc._objet_du_slot(slot))
    argv = unity_dicte[0]
    assert argv[argv.index("-larsenSlot") + 1] == slot
    groupe = argv[argv.index("-larsenScenario") + 1]
    scenarios = [texte for texte in _sources().values() if f'[ScenarioDeCapture("{groupe}"' in texte]
    assert len(scenarios) == 1, f"aucun scénario du groupe {groupe}"
    assert '"-larsenSlot"' in scenarios[0], f"le groupe {groupe} ne lit pas -larsenSlot"
    assert "ModeleObjet(" in scenarios[0], f"le groupe {groupe} ne cherche pas le modèle dans le catalogue"
    [catalogue] = [texte for f, texte in _sources().items() if f.name == "CatalogueDesAssetsStudio.cs"]
    prefixe = slot.split(":", 1)[0]
    assert f'prefixe == "{prefixe}"' in catalogue, f"le catalogue ne range rien sous {prefixe}:"


def test_chaque_assembly_de_tests_a_sa_definition(unity_dicte, tmp_path):
    pc.jouer_les_tests(RACINE, tmp_path / "tests")
    argv = unity_dicte[0]
    voulues = argv[argv.index("-assemblyNames") + 1].split(";")
    definies = {json.loads(f.read_text(encoding="utf-8"))["name"]: f for f in (UNITY / "Assets").rglob("*.asmdef")
                if "Vendor" not in f.parts}
    assert voulues and all(voulues)
    for nom in voulues:
        assert nom in definies, f"aucune définition d'assembly ne s'appelle {nom}"
        assert any(definies[nom].parent.rglob("*.cs")), f"{nom} n'a aucun test : Unity jouerait zéro cas"


def test_le_build_fige_appelle_une_methode_et_un_argument_qui_existent():
    texte = BUILD.read_text(encoding="utf-8")
    [methode] = re.findall(r"'-executeMethod',\s*'([\w.]+)'", texte)
    sources = _porte(methode)
    assert len(sources) == 1, methode
    arguments = _arguments_du_jeu(re.findall(r"'(-\w+)'", texte))
    assert len(arguments) == 1, "le dossier où le joueur s'écrit"
    assert f'"{arguments[0]}"' in sources[0].read_text(encoding="utf-8")


def test_le_joueur_porte_partout_le_meme_nom():
    """Le build l'écrit, son workflow vérifie qu'il est là, le testeur le cherche pour le lancer."""
    [methode] = re.findall(r"'-executeMethod',\s*'([\w.]+)'", BUILD.read_text(encoding="utf-8"))
    [executable] = re.findall(r'const\s+string\s+EXECUTABLE\s*=\s*"([^"]+)"', _porte(methode)[0].read_text(encoding="utf-8"))
    assert executable.endswith(".exe")
    for lecteur in (BUILD, Path(testeur.__file__), testeur.OUTIL):
        assert executable in lecteur.read_text(encoding="utf-8"), f"{lecteur.name} ne cherche pas {executable}"
    reglages = (UNITY / "ProjectSettings" / "ProjectSettings.asset").read_text(encoding="utf-8")
    assert re.search(rf"^\s*productName: {re.escape(executable[:-4])}\s*$", reglages, re.M), \
        "le processus et la fenêtre du jeu portent le nom du produit"


def test_la_premiere_scene_du_build_existe():
    """Sans scène au build, ni la capture ni le build ne partent."""
    reglages = (UNITY / "ProjectSettings" / "EditorBuildSettings.asset").read_text(encoding="utf-8")
    scenes = re.findall(r"- enabled: 1\s+path: (\S+)", reglages)
    assert scenes, "aucune scène active dans la liste du build"
    for scene in scenes:
        assert (UNITY / scene).is_file(), scene


def test_le_travail_unity_extrait_et_surveille_ce_que_le_projet_lit_hors_de_son_dossier():
    """Le défaut : `unity.yml` n'extrayait que `unity/`. Le jour où le projet a lu le cœur comme un paquet
    local (`file:../../coeur/…`), Unity n'a plus trouvé son `package.json` sur le runner, et le travail est
    resté rouge sur un projet qui compilait. La référence vient du manifeste des paquets, pas d'une liste."""
    manifeste = json.loads((UNITY / "Packages" / "manifest.json").read_text(encoding="utf-8"))
    locaux = [valeur[len("file:"):] for valeur in manifeste["dependencies"].values() if valeur.startswith("file:")]
    dossiers = {pc.PROJET_UNITY.as_posix()}
    for chemin in locaux:
        paquet = (UNITY / "Packages" / chemin).resolve()
        assert (paquet / "package.json").is_file(), f"le paquet local {chemin} n'a pas de package.json"
        dossiers.add(paquet.relative_to(RACINE.resolve()).parts[0])
    texte = (RACINE / ".github" / "workflows" / "unity.yml").read_text(encoding="utf-8")
    [bloc] = re.findall(r"sparse-checkout: \|\n((?:[ ]+\S+\n)+)", texte)
    extraits = set(bloc.split())
    surveilles = set(re.findall(r'- "([^"*]+)/\*\*"', texte))
    for dossier in sorted(dossiers):
        assert dossier in extraits, f"unity.yml n'extrait pas {dossier}/ : Unity n'y trouverait pas ce qu'il lit"
        assert dossier in surveilles, f"une poussée sur {dossier}/ ne relance pas unity.yml"

