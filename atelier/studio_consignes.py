"""Consignes et schémas JSON structurés pour la chaîne secondaire (Studio).

Le chef d'orchestre est Gemini 4 Neon (effort très élevé `xhigh`) appelé par
Antigravity CLI (`agy`). Chaque appel impose un schéma JSON strict
(`--json-schema`) afin que le pilote ne devine rien dans un texte libre.
"""

from __future__ import annotations

from typing import Iterable

from .projet import Projet

_FRONTIERE = (
    "Tu ne fais ni `git commit`, ni `git push`, ni aucune commande `gh` : "
    "le pilote de la chaîne secondaire enregistre, pousse, ouvre les issues/PR "
    "et dialogue avec GitHub."
)


def _chaine(texte: str = "") -> dict:
    return {"type": "string", "description": texte} if texte else {"type": "string"}


def _objet(proprietes: dict, obligatoires: tuple[str, ...]) -> dict:
    return {"type": "object", "properties": proprietes, "required": list(obligatoires)}


def _liste(element: dict) -> dict:
    return {"type": "array", "items": element}


SCHEMA_AUDIT_STUDIO = _objet({
    "resume": _chaine("ce que tu as lu dans le projet et ta stratégie d'assets en deux ou trois phrases"),
    "demandes": _liste(_objet({
        "id": _chaine("identifiant court en minuscules avec tirets, ex. brandr ou sfx-parade"),
        "titre": _chaine("titre clair en français pour l'issue GitHub"),
        "categorie": {"type": "string", "enum": ["3d", "animation", "son"]},
        "classe": _chaine("pour 3d/animation : heros, ennemi, boss, decor, objet ou arme ; sinon vide"),
        "slot": _chaine("emplacement logique d'import automatique dans le jeu : heros, ennemi:contact, ennemi:tireur, ennemi:lourd, ennemi:boss, sfx:impact, sfx:parade, sfx:dash, sfx:geste_juste, sfx:ultime, sfx:coup_recu, sfx:ui_clic, objet:<id>, arme:<id>, decor:<id>, modele:<id> (un personnage de Meshy, livré dans unity/Assets/Larsen/Modeles/<id>)"),
        "machine": {"type": "string", "enum": ["vps", "pc"]},
        "pourquoi": _chaine("ce que cet asset remplace ou habille dans la tranche, et l'étape de CAP.md qu'il sert"),
        "brief_artistique": _chaine("direction artistique précise, tenue de docs/VISION.md : silhouette, matières, pose, ambiance, timbres"),
        "specs_techniques": _chaine("budget de triangles, dimensions, squelette et gestes attendus, format WAV, durée, variations, règles de lisibilité"),
        "sortie_attendue": _chaine("chemin cible dans le dépôt (ex. unity/Assets/Larsen/Assets/3d/heros)"),
        "fournisseur_recommande": _chaine("l'outil, pris parmi les fournisseurs configurés dans atelier.toml"),
    }, ("id", "titre", "categorie", "slot", "machine", "pourquoi", "brief_artistique", "specs_techniques", "sortie_attendue"))),
}, ("resume", "demandes"))

SCHEMA_PREPARATION_STUDIO = _objet({
    "etat": {"type": "string", "enum": ["pret_execution", "question", "refus"]},
    "dossier_recette": _chaine("chemin relatif du dossier contenant spec.json (ex. assets/recettes/brandr)"),
    "resume": _chaine("ce que la recette construit et comment elle respecte la direction artistique"),
    "execution_pc": {"type": "boolean", "description": "true si la recette demande Blender, un commit LFS binaire, GPU ou Unity"},
    "note_proprietaire": _chaine("ce que le CTO devra regarder ou écouter pour valider l'asset"),
    "raison": _chaine("si question ou refus : la raison précise"),
}, ("etat", "dossier_recette", "resume", "execution_pc"))

SCHEMA_RETOUCHE_STUDIO = _objet({
    "etat": {"type": "string", "enum": ["pret_execution", "bloque"]},
    "dossier_recette": _chaine("chemin relatif du dossier contenant spec.json"),
    "resume": _chaine("ce qui a été corrigé suite au retour ou à l'échec du contrôle"),
    "execution_pc": {"type": "boolean"},
    "raison": _chaine("si bloque : pourquoi l'asset ne peut pas avancer seul"),
}, ("etat", "dossier_recette", "resume", "execution_pc"))

SCHEMA_VALIDATION_CTO_STUDIO = _objet({
    "verdict": {"type": "string", "enum": ["ACCEPTE", "CORRIGER"]},
    "resume": _chaine("synthèse claire en français de ce que tu as vu sur les aperçus et vérifié dans le dépôt"),
    "da_respectee": {"type": "boolean", "description": "vrai si la silhouette, les matières et l'ambiance tiennent la direction artistique de docs/VISION.md, et si l'asset ne porte pas la couleur du danger"},
    "integration_valide": {"type": "boolean", "description": "vrai si l'asset est proprement intégré dans CatalogueDesAssetsStudio (un personnage, slot modele:<id>, dans unity/Assets/Larsen/Modeles/<id>/), sans shader rose ni régression Unity"},
    "provenance_conforme": {"type": "boolean", "description": "vrai si assets/provenance.json et assets/catalogue.json sont complets et conformes à la licence et à Steam"},
    "constats": _liste(_objet({
        "gravite": {"type": "string", "enum": ["bloquant", "mineur"]},
        "quoi": _chaine("constat précis et actionnable pour Neon si bloquant"),
    }, ("gravite", "quoi"))),
}, ("verdict", "resume", "da_respectee", "integration_valide", "provenance_conforme", "constats"))


# Ce que `docs/VISION.md` décide et qu'un asset doit tenir. La vision fait foi :
# ce rappel sert seulement à ce qu'aucune consigne ne parte sans lui.
_LE_MONDE = (
    "une dark fantasy nordique, épique et sincère, sans futur ni machines : les dieux sont morts, "
    "la halle des morts est close, et les guerriers tombés errent sans pouvoir y entrer"
)
_LA_TRANCHE = (
    "un lieu (un champ de tertres : des tombes sous la neige, des pierres dressées, des feux funéraires), "
    "un héros (Brandr, un guerrier tombé), trois guerriers morts (le pillard décharné, au contact ; "
    "l'archer de tertre, à distance ; le porte-bouclier, le lourd), un boss (le roi de tertre), "
    "une halte (la veilleuse de feu, une vivante), une arme (celle qui tranche) et les objets qui existent déjà"
)
_DIRECTION_ARTISTIQUE = (
    "un rendu stylisé à contours (des aplats de couleur, des ombres franches, des contours marqués), "
    "une palette froide à accents chauds (les bleus et les gris du nord, la neige et l'acier, relevés par "
    "la braise et l'or), des silhouettes distinctes d'un coup d'œil en vue de trois quarts"
)
_IDENTITE = (
    "Identité originale : rien ne se reprend d'un autre jeu, ni des sagas mot pour mot "
    "(ni personnage, ni emblème, ni dieu nommé, ni créature)."
)
# La vision et les contrôles ne réservent pas la même couleur au danger : un
# asset qui évite les deux passe les contrôles, quelle que soit celle que le
# jeu porte.
_COULEUR_DU_DANGER = (
    "La couleur du danger ne sert qu'aux attaques ennemies. La vision la veut vert spectral, une lueur froide de "
    "feu follet ; le contrôle des assets refuse encore la plage `[danger]` de `outils/assets/reglages.toml`, et le "
    "jeu lit la sienne sur `unity/Assets/Larsen/Rendu/Danger.mat`. Aucun asset ne porte ni l'une ni l'autre : "
    "la braise et l'or reviennent au héros, hors de cette plage."
)
_LA_VISION_FAIT_FOI = (
    "`docs/VISION.md` fait foi. Une fiche, une recette ou un asset déjà livré peut dater d'un univers que la vision "
    "a quitté (un futur en ruine, des amplis, des machines sonores) : on garde ce à quoi l'asset sert dans le jeu, "
    "et on tient sa direction de la vision."
)
_LES_SONS = (
    "Un son du combat est fabriqué par synthèse, mais il sonne comme le monde (l'acier, la neige, la braise, "
    "un tambour de guerre), jamais comme une machine ou un synthétiseur. Court et net, il ne dépend pas de la "
    "musique et passe au-dessus d'elle."
)

# La clé de `[studio.fournisseurs]` qui dit d'où vient chaque catégorie de modèle.
_FOURNISSEUR_DES_MODELES = {"3d": "modele_3d", "animation": "animation"}


def _fournisseur(projet: Projet, categorie: str) -> str:
    """L'outil que la configuration donne à une catégorie de modèle : un
    script Blender tant qu'elle n'en nomme pas d'autre."""
    fournisseurs = projet.studio.fournisseurs if projet.studio else {}
    return fournisseurs.get(_FOURNISSEUR_DES_MODELES[categorie], "blender")


def _regle_des_modeles(projet: Projet) -> str:
    """Ce que Neon peut demander en modèles. Les modèles de la tranche
    viennent de Meshy : une catégorie que la configuration ferait encore
    fabriquer par script reste fermée, son modèle serait refait."""
    par_script = [c for c in _FOURNISSEUR_DES_MODELES if _fournisseur(projet, c) == "blender"]
    lignes = ["- Les modèles 3D de la tranche viennent de Meshy : des personnages à squelette humanoïde, "
              "sur lesquels se jouent de vraies animations."]
    if par_script:
        categories = " ni en ".join(f"`{c}`" for c in par_script)
        cles = " et ".join(f"`{_FOURNISSEUR_DES_MODELES[c]}`" for c in par_script)
        lignes.append(f"  Ne demande rien en {categories} : dans `atelier.toml`, {cles} "
                      f"{'valent' if len(par_script) > 1 else 'vaut'} `blender`, et un modèle fait par script serait refait.")
    if "animation" not in par_script:
        lignes.append("  Un personnage se demande en `animation`, sous le slot `modele:<id>` : c'est elle qui lui donne son "
                      "squelette et ses gestes (`3d` ne rend qu'un maillage : un décor, un objet, une arme). Brandr d'abord, "
                      "puis ceux que l'étape en cours demande.")
    if len(par_script) < len(_FOURNISSEUR_DES_MODELES):
        lignes.append("  Chaque génération dépense les crédits de l'abonnement : un modèle par demande, jamais deux "
                      "demandes pour le même modèle, et pas plus que `credits_meshy_max_par_asset` "
                      "(`outils/assets/reglages.toml`).")
    return "\n".join(lignes)


def _fournisseurs_texte(projet: Projet) -> str:
    studio = projet.studio
    if studio is None:
        return "non configuré"
    return "\n".join(f"- `{k}` : `{v}`" for k, v in studio.fournisseurs.items())


def _interdits_texte(projet: Projet) -> str:
    interdits = list(projet.interdits)
    if projet.studio:
        interdits += list(projet.studio.interdits_supplementaires)
    return ", ".join(f"`{c}`" for c in interdits)


def _arborescence_projet(projet: Projet, *, limite: int = 120) -> str:
    """Liste compacte des fichiers pertinents du jeu (sans .meta) pour éviter que
    Neon lance une commande shell `ls`/`find`, refusée en mode headless `agy`."""
    lignes: list[str] = []
    for dossier in ("unity/Assets/Larsen", "musique", "assets/recettes"):
        base = projet.racine / dossier
        if not base.is_dir():
            continue
        fichiers = sorted(
            p.relative_to(projet.racine).as_posix()
            for p in base.rglob("*")
            if p.is_file() and not p.name.endswith(".meta") and p.name != ".gitkeep"
        )
        if not fichiers:
            lignes.append(f"- `{dossier}/` : (vide)")
            continue
        for rel in fichiers:
            if len(lignes) >= limite:
                lignes.append(f"- … (tronqué à {limite} entrées)")
                return "\n".join(lignes)
            lignes.append(f"- `{rel}`")
    return "\n".join(lignes) or "- (aucun fichier trouvé dans unity/Assets/Larsen, musique ou assets/recettes)"


_SANS_SHELL_HEADLESS = (
    "RÈGLE CRITIQUE (mode non interactif `agy -p`) : n'exécute JAMAIS de commande de terminal / shell "
    "(`run_command`, Bash, `ls`, `find`, `python3`, `git`, `gh`). En mode sans écran, toute commande shell "
    "est refusée automatiquement et coupe immédiatement ton tour sans sortie JSON. Utilise exclusivement "
    "les outils natifs de lecture/écriture de fichiers."
)


def audit_projet(projet: Projet, *, ouvertes: Iterable[str], fermees: Iterable[str],
                 places_libres: int) -> str:
    """Consigne donnée à Neon (lecture seule) pour lire le projet et décider
    quels assets créer ensuite."""
    deja_ouverts = "\n".join(f"- {t}" for t in ouvertes) or "- (aucune demande ouverte)"
    deja_livres = "\n".join(f"- {t}" for t in fermees) or "- (aucun asset encore livré)"
    arbo = _arborescence_projet(projet)
    return f"""Tu es Neon, chef d'orchestre de la chaîne secondaire de création d'assets de {projet.nom}.
Ton rôle : lire l'état réel du projet et décider seul quels assets fabriquer ensuite pour finir la tranche du jeu.

{_SANS_SHELL_HEADLESS}

Lis uniquement avec les outils de lecture de fichiers (sans aucune commande shell) :
1. `docs/VISION.md` : « L'univers », « La direction artistique », « Le combat » et « La tranche polie » ;
2. `CAP.md` : « Rien de neuf avant la tranche tenue » et « La finition », pour savoir quelle étape est en cours et laquelle suit ;
3. `docs/REGLES.md` (ce que le jeu fait aujourd'hui : ses silhouettes, ses couleurs, les sons déjà branchés) ;
4. `assets/catalogue.json`, `assets/provenance.json` et `outils/assets/reglages.toml`.

Le jeu : {_LE_MONDE}.
La tranche à finir : {_LA_TRANCHE}.
{_LA_VISION_FAIT_FOI}

Arborescence actuelle de `unity/Assets/Larsen/`, `musique/` et `assets/recettes/` (fournie ici pour t'éviter toute exploration shell) :
{arbo}

Fournisseurs configurés dans `atelier.toml` (ne propose aucun autre outil : toute dépense revient au propriétaire) :
{_fournisseurs_texte(projet)}

Demandes d'assets déjà ouvertes (ne crée aucun doublon) :
{deja_ouverts}

Assets déjà livrés :
{deja_livres}

Ce qui borne tes demandes :
- Le jeu ne grossit plus. Un asset remplace ou habille ce qui existe déjà dans la tranche. Aucun ne sert un lieu, une arme, un ennemi ou un objet de plus, ni ce qui est gelé : le second lieu et son boss, les armes qui piquent et qui écrasent.
- Sers l'étape en cours de `CAP.md`, puis celle qui suit, et dis laquelle dans `pourquoi`.
{_regle_des_modeles(projet)}
- Ne demande aucune musique : la chaîne n'en génère pas, le propriétaire produit les morceaux.
- Les sons du combat restent à toi : l'impact, la parade, le dash, le coup reçu, la réussite d'un geste sur le temps, l'ultime, l'interface. {_LES_SONS}
- Un asset déjà livré qui porte encore l'univers quitté se refait par une demande neuve : le même `slot`, un nouvel identifiant, et ce qu'elle remplace dit dans `pourquoi`.
- Direction artistique : {_DIRECTION_ARTISTIQUE}. {_IDENTITE}
- {_COULEUR_DU_DANGER}
- Répartition VPS / PC : marque `machine: "pc"` dès que la production demande Blender, Meshy, un binaire Git LFS (`.fbx`, `.blend`, `.wav`, `.png`) ou Unity.
- Propose au plus {places_libres} demande(s), concrètes et bornées (un asset cohérent par issue). Si la tranche n'a besoin d'aucun asset que tu puisses demander, rends une liste `demandes` vide.
- Tu es en lecture seule : n'édite aucun fichier et n'exécute aucune commande shell. {_FRONTIERE}
Écris tout en français clair et rends uniquement l'objet JSON conforme au schéma."""


def corps_issue_asset(demande: dict) -> str:
    """Texte Markdown de l'issue GitHub créée pour une demande d'asset."""
    lignes = [
        f"## Pourquoi cet asset\n{demande.get('pourquoi', '').strip()}",
        f"## Direction artistique\n{demande.get('brief_artistique', '').strip()}",
        f"## Spécifications techniques\n{demande.get('specs_techniques', '').strip()}",
        (f"## Cible\n- Identifiant : `{demande.get('id', '')}`\n"
         f"- Catégorie : `{demande.get('categorie', '')}`"
         + (f" · Classe : `{demande['classe']}`" if demande.get("classe") else "")
         + (f" · Slot : `{demande['slot']}`" if demande.get("slot") else "") + "\n"
         f"- Machine : `{demande.get('machine', 'pc')}`\n"
         f"- Sortie attendue : `{demande.get('sortie_attendue', '')}`\n"
         f"- Fournisseur recommandé : `{demande.get('fournisseur_recommande', 'auto')}`"),
    ]
    return "\n\n".join(lignes) + "\n"


_SLOTS = ("`heros`, `ennemi:contact`, `ennemi:tireur`, `ennemi:lourd`, `ennemi:boss`, `sfx:impact`, `sfx:parade`, "
          "`sfx:dash`, `sfx:geste_juste`, `sfx:ultime`, `sfx:coup_recu`, `sfx:ui_clic`, `objet:<id>`, `arme:<id>`, "
          "`decor:<id>` ou `modele:<id>` (un personnage de Meshy, livré dans `unity/Assets/Larsen/Modeles/<id>/`)")

# Où un personnage de Meshy est livré : son dossier porte son identifiant.
_DOSSIER_DES_PERSONNAGES = "unity/Assets/Larsen/Modeles"
# Le nom de chaque jeu de gestes dans la consigne, et la classe de la recette qui le prend.
_JEUX_DE_GESTES = {"heros": "un héros (`classe: \"heros\"`)", "ennemi": "un ennemi (`classe: \"ennemi\"` ou `\"boss\"`)"}


def _table_des_gestes_meshy() -> str:
    """Les clips de Meshy qui tiennent chaque geste, lus dans
    `outils/assets/gestes_meshy.toml` : la seule source des `actions_meshy`."""
    from outils.assets.reglages import charger_gestes_meshy
    lignes = []
    for jeu, gestes in charger_gestes_meshy().items():
        clips = ", ".join(f'"{g}": {c.action_id}' for g, c in gestes.items())
        lignes.append(f"   - pour {_JEUX_DE_GESTES.get(jeu, jeu)} : `{{{clips}}}`")
        lignes.extend(f"     · `{g}` ({c.cle}) : {c.note}" for g, c in gestes.items() if c.note)
    return "\n".join(lignes)


def _recette_d_un_personnage(champs: str) -> str:
    """La recette d'un personnage de Meshy : son squelette et ses gestes
    viennent de Meshy, son calage de Unity, et il est livré tel quel dans le
    dossier des modèles du jeu."""
    return f"""{champs}.
   - `id` : le nom du personnage en minuscules, chiffres et tirets ; c'est le nom de son dossier, `{_DOSSIER_DES_PERSONNAGES}/<id>`, qui est sa `sortie`, et son `slot` est `modele:<id>`.
   - `actions_meshy` : le geste → identifiant du clip de son jeu de gestes, recopié de cette table, sans en retirer, en ajouter ni en inventer un :
{_table_des_gestes_meshy()}
     Reporte dans `note_proprietaire` ce que la table dit d'un geste mal tenu.
2. Le personnage vient de Meshy (`fournisseur: "meshy"`) : n'écris aucun script Blender. Le `prompt` (en anglais, 600 caractères au plus) décrit le personnage seul (sa silhouette, ses matières, sa pose), pas le jeu : la chaîne y ajoute le style du jeu, et peint la texture dans ce style. Pour qu'un squelette s'y pose : un bipède debout, en pose neutre, les bras écartés du corps. Un héros tient son arme dans la main droite : écris-le, le jeu ne prend pas un héros les mains vides. `consigne_texture` (facultative, 300 caractères au plus) précise ses couleurs et ses matières, et `budget_triangles` borne le maillage.
   Sur le PC, Meshy pose le squelette et joue chaque clip ; le corps et ses gestes sont livrés tels quels dans `{_DOSSIER_DES_PERSONNAGES}/<id>/` (`<id>.fbx`, `<id>@<geste>.fbx`, `provenance.txt`), puis `Larsen.IntegrationStudio.Integrer` les importe en humanoïde sur le rendu à contours, extrait la texture du corps, mesure le calage de ses gestes (`calage.txt`) et le photographie jouant son coup avant la validation du CTO. Il n'entre pas au catalogue des assets : le jeu le prend quand `ReglagesDesModeles` nomme son dossier, ce que fait la chaîne principale."""


def _recette_d_un_modele(projet: Projet, categorie: str, dossier_recette: str) -> str:
    """Ce que la recette d'un modèle contient, selon l'outil qui le fabrique :
    Meshy rend le maillage d'après un texte, Blender d'après un script."""
    champs = ("   - `classe` (`heros`|`ennemi`|`boss`|`decor`|`objet`|`arme`), `hauteur_cible_m`, `budget_triangles`, "
              "`effet_joueur` (bool : vrai pour tout ce qui est au joueur), `lods` (bool)")
    suite = ("   Sur le PC, `outils/assets/blender_pipeline.py` exportera le FBX Unity 6, puis `Larsen.IntegrationStudio.Integrer` "
             "bâtira ses matières sur le rendu à contours des personnages (`Larsen/AContours`, la texture "
             "embarquée pour ton), le reliera au `slot` dans "
             "`CatalogueDesAssetsStudio.asset` et photographiera le rendu en jeu avant la validation du CTO.")
    if _fournisseur(projet, categorie) == "meshy":
        if categorie == "animation":
            return _recette_d_un_personnage(champs)
        return f"""{champs}.
2. Le modèle vient de Meshy (`fournisseur: "meshy"`) : n'écris aucun script Blender. Le `prompt` (en anglais, 600 caractères au plus) décrit le modèle seul (sa silhouette, ses matières, sa pose), pas le jeu : la chaîne y ajoute le style du jeu, et peint la texture dans ce style. `consigne_texture` (facultative, 300 caractères au plus) précise ses couleurs et ses matières, et `budget_triangles` borne le maillage.
{suite}"""
    return f"""{champs}, `script_blender` (`generer.py`).
2. Écris `{dossier_recette}/generer.py`, un script Python `bpy` autonome et propre (compatible Blender 5.2 LTS) qui construit le maillage stylisé, ses matières Principled BSDF en aplats, dans la palette de la vision, son armature et ses actions d'animation si `categorie == "animation"`.
{suite}"""


def preparer_asset(projet: Projet, *, numero: int, titre: str, corps: str, categorie: str,
                   dossier_recette: str) -> str:
    """Consigne donnée à Neon (sur le VPS) pour rédiger la recette exécutable
    d'un asset dans `assets/recettes/<slug>/`."""
    entete = f"""Tu es Neon, chef d'orchestre de la chaîne secondaire d'assets de {projet.nom}.
Tu prépares la demande d'asset #{numero} « {titre} » (catégorie : `{categorie}`).

{_SANS_SHELL_HEADLESS}

Fiche de la demande :
-----
{corps.strip() or "(vide)"}
-----
"""
    if categorie == "musique":
        return f"""{entete}
La chaîne ne génère pas de musique : le propriétaire produit les morceaux. N'écris aucun fichier et rends `etat: "refus"`, avec cette raison. {_FRONTIERE}
Rends uniquement l'objet JSON conforme au schéma."""
    if categorie in _FOURNISSEUR_DES_MODELES:
        outil = _fournisseur(projet, categorie)
        pipeline = "`outils/assets/blender_pipeline.py`"
        recette = _recette_d_un_modele(projet, categorie, dossier_recette)
    else:
        outil = (projet.studio.fournisseurs if projet.studio else {}).get("son", "synthese")
        pipeline = "`outils/assets/audio_pipeline.py`"
        recette = f"""   - `variations` (1 à 4), `duree_s`, et si `fournisseur == "synthese"`, `recette_audio` (`duree_s`, `couches` avec `forme`, `freq_debut`, `freq_fin`, `filtre_hz`, `gain`, `attaque_ms`, `declin_ms`) ; si `fournisseur == "supercollider"`, `script_scd` (`generer.scd`).
2. Le timbre : {_LES_SONS}"""
    return f"""{entete}
Le jeu : {_LE_MONDE}.
{_LA_VISION_FAIT_FOI} Si tu t'écartes de la fiche pour suivre la vision, dis-le dans `resume`.

Fournisseurs actifs (`atelier.toml`) :
{_fournisseurs_texte(projet)}

Lis `docs/VISION.md` (« L'univers », « La direction artistique »), `outils/assets/reglages.toml`, `outils/assets/executer.py` et {pipeline} avant d'écrire.

Ce que tu dois produire dans `{dossier_recette}/` :
1. `{dossier_recette}/spec.json` contenant au minimum :
   - `id`, `categorie` (`{categorie}`), `slot` (emplacement d'import automatique dans le jeu : {_SLOTS}), `fournisseur` (`{outil}` : celui qu'`atelier.toml` donne à cette catégorie), `prompt` (description complète, reprise dans la fiche de provenance Steam), `sortie` (chemin cible dans le dépôt).
{recette}
3. Ne génère PAS de gros binaires Git LFS sur le VPS : mets `execution_pc: true` dès que la recette doit exécuter Blender ou Meshy, produire des `.fbx`/`.blend`/`.wav`/`.png` en LFS ou vérifier Unity.

Règles strictes :
- Direction artistique : {_DIRECTION_ARTISTIQUE}. {_IDENTITE}
- {_COULEUR_DU_DANGER}
- Ne touche jamais : {_interdits_texte(projet)}.
- Aucune clé d'API ni secret dans les fichiers.
- N'exécute aucune commande shell : le PC lancera `outils.assets.executer`, `outils.assets.verifier` et l'import Unity. {_FRONTIERE}
Écris en français clair et rends uniquement l'objet JSON conforme au schéma."""


def retoucher_asset(projet: Projet, *, numero: int, titre: str, motif: str,
                    dossier_recette: str, fautes: list[str] | None = None,
                    retour_humain: str = "") -> str:
    """Consigne courte de reprise de session pour corriger un échec technique,
    un retour du CTO (Fable) ou une demande du propriétaire."""
    bloc_fautes = "\n".join(f"- {f}" for f in (fautes or []))
    details = []
    if retour_humain.strip():
        details.append(f"Retour reçu sur la PR ({motif}) :\n-----\n{retour_humain.strip()}\n-----")
    if bloc_fautes:
        details.append(f"Points bloquants à corriger :\n{bloc_fautes}")
    return f"""Reprise sur l'asset #{numero} « {titre} » ({motif}).

{_SANS_SHELL_HEADLESS}

{chr(10).join(details)}

Corrige la recette dans `{dossier_recette}/` (`spec.json`, `generer.py`, `recette_audio` ou script associé) pour répondre exactement à ce retour, en respectant `outils/assets/reglages.toml` et la direction artistique de `docs/VISION.md`, qui fait foi sur la fiche.
Ne touche jamais {_interdits_texte(projet)}. N'exécute aucune commande shell. {_FRONTIERE}
Rends uniquement l'objet JSON conforme au schéma."""


def valider_asset_cto(projet: Projet, *, numero: int, titre: str, corps_issue: str,
                      url_pr: str, sha: str, dossier_recette: str, slot: str,
                      rapport_pc: str, captures_lisibles: Iterable[str] = (),
                      captures_illisibles: Iterable[str] = ()) -> str:
    """Consigne donnée au CTO (Fable, lecture seule) pour valider un asset produit
    par Neon, importé automatiquement dans Unity, et décider de la fusion."""
    lisibles = list(captures_lisibles)
    illisibles = list(captures_illisibles)
    bloc_captures = ""
    if lisibles:
        bloc_captures += (
            "\nAperçus publiés par le PC et téléchargés localement (regarde chaque image avec ton outil de lecture avant de juger) :\n"
            + "".join(f"- `{c}`\n" for c in lisibles)
        )
    if illisibles:
        bloc_captures += (
            "\nCes aperçus n'ont pas pu être téléchargés localement : "
            + ", ".join(illisibles)
            + ". Mentionne dans ton résumé ce que tu n'as pas pu voir.\n"
        )
    return f"""Tu es le CTO de {projet.nom}. Tu es en lecture seule : tu ne modifies aucun fichier.

La chaîne secondaire (Studio, dirigée par Neon) vient de produire et d'intégrer automatiquement dans le jeu l'asset #{numero} « {titre} » (PR {url_pr}, révision `{sha[:7]}`, slot `{slot or "(non précisé)"}`, recette `{dossier_recette}`).

Lis d'abord `docs/VISION.md`, `docs/REGLES.md`, `assets/catalogue.json`, `assets/provenance.json`, `{dossier_recette}/spec.json` (et `rapport-3d.json` s'il existe), ainsi que `unity/Assets/Larsen/Studio/Resources/CatalogueDesAssetsStudio.asset` s'il existe. Regarde ensuite chaque capture listée ci-dessous.

Fiche de la demande d'asset :
-----
{corps_issue.strip()[:4000] or "(vide)"}
-----

Compte rendu du PC (production, import Unity, tests EditMode, capture en jeu) :
-----
{rapport_pc.strip()[:6000] or "(aucun compte rendu)"}
-----
{bloc_captures}
Vérifie dans l'ordre, du plus grave au plus léger :
1. **Direction artistique & lisibilité (`da_respectee`)** :
   - La silhouette est-elle immédiatement lisible en vue de trois quarts (pas de bouillie géométrique, proportions cohérentes avec un héros/ennemi en jeu) ?
   - L'asset tient-il `docs/VISION.md` ? Le jeu : {_LE_MONDE}. Sa direction artistique : {_DIRECTION_ARTISTIQUE}. {_IDENTITE}
   - {_LA_VISION_FAIT_FOI} Juge d'après la vision, pas d'après la fiche.
   - Un son ne s'écoute pas d'ici : lis son `prompt` et sa `recette_audio` dans `spec.json`, regarde sa forme d'onde, et dis dans ton résumé que tu ne l'as pas entendu. {_LES_SONS}
   - **Règle non négociable** : {_COULEUR_DU_DANGER}
2. **Import automatique et intégration en jeu (`integration_valide`)** :
   - L'asset est-il bien relié au bon `slot` dans `CatalogueDesAssetsStudio.asset` et déclaré `integre: true` dans `assets/catalogue.json` ? Un personnage (slot `modele:<id>`) n'entre pas au catalogue Unity : il est dans `unity/Assets/Larsen/Modeles/<id>/`, avec un fichier par geste, son `calage.txt` mesuré et sa texture dans `Textures/` ; sa capture le montre jouant son coup. Le jeu le prendra quand la chaîne principale nommera son dossier : ce n'est pas une intégration ratée.
   - Sur les captures Unity en jeu (si 3D/animation), le modèle se peint à contours comme les personnages (des aplats, une ombre franche, un contour sombre), aucun matériau rose/magenta (shader manquant), échelle et ancrage au sol cohérents, tests Unity Studio verts. Un décor, un objet ou une arme y est posé au sol à côté du héros, à sa propre taille : son échelle, son ton et son contour se jugent aux siens.
   - Aucun fichier interdit ({_interdits_texte(projet)}) n'a été touché.
3. **Provenance et droits Steam (`provenance_conforme`)** :
   - `assets/provenance.json` décrit l'outil, la licence commerciale et la mention IA générative exacte.

Verdict :
- Rends **`ACCEPTE`** si l'asset est propre, intégré et fidèle à la DA — même si des finitions restent possibles dans un lot ultérieur (note-les en `mineur`). Ta validation active alors la fusion automatique dans `{projet.branche_base}` : l'asset entrera immédiatement dans le jeu.
- Rends **`CORRIGER`** uniquement pour un constat **`bloquant`** (shader rose, couleur du danger, silhouette illisible ou cassée, univers que la vision a quitté, mauvais slot, intégration ratée, provenance manquante). Chaque constat bloquant doit dire précisément à Neon quoi corriger dans `{dossier_recette}/`.

Écris en français clair et rends uniquement l'objet JSON conforme au schéma. {_FRONTIERE}"""


SCHEMA_DEBLOCAGE_CTO_STUDIO = _objet({
    "decision": {"type": "string", "enum": ["relancer", "abandonner", "attendre"]},
    "consigne": _chaine("si relancer : ce que Neon doit faire, précis et faisable dans sa recette"),
    "pourquoi": _chaine("ce que tu as vérifié et la raison de ta décision"),
}, ("decision", "consigne", "pourquoi"))


def debloquer_asset_cto(projet: Projet, *, numero: int, titre: str, corps_issue: str, raison: str,
                        issue: str, pr: str, dossier_recette: str, relances: int, relances_max: int) -> str:
    """Consigne donnée au CTO (Fable, lecture seule) devant un asset arrêté : il
    décide seul de la suite, le propriétaire n'est jamais attendu."""
    deja = (f"\nTu as déjà relancé cet asset {relances} fois sur {relances_max}"
            + (" : ne le relance plus." if relances >= relances_max else " : relance encore seulement pour une cause nouvelle.")
            if relances else "")
    return f"""Tu es le CTO de {projet.nom}. Tu es en lecture seule : tu ne modifies aucun fichier. Rien n'attend le propriétaire : c'est toi qui décides.

La chaîne secondaire (Studio, dirigée par Neon) a arrêté l'asset #{numero} « {titre} » (recette `{dossier_recette}`). Raison donnée : {raison.strip()[:3000] or "(non précisée : lis les commentaires)"}{deja}

Fiche de la demande d'asset :
-----
{corps_issue.strip()[:4000] or "(vide)"}
-----

Derniers commentaires de l'issue :
-----
{issue.strip()[:6000] or "(aucun)"}
-----

Derniers commentaires de la PR :
-----
{pr.strip()[:8000] or "(aucune PR)"}
-----

Vérifie dans le dépôt ce qu'on t'affirme : la branche de l'asset est extraite ici, et `origin/{projet.branche_base}` porte le code le plus récent (`git log`, `git show` en lecture). Puis décide :
- **`relancer`** si Neon peut aboutir : sa recette est à corriger, ou la cause hors de sa recette (un test, le code du jeu) est réparée sur `{projet.branche_base}` — la branche de l'asset reprend la base avant chaque passage. Ta `consigne` dit à Neon précisément quoi faire.
- **`attendre`** si la cause est hors de la recette et pas encore réparée sur `{projet.branche_base}` (un test rouge, un défaut du code du jeu) : la chaîne principale doit la corriger. Dis dans `pourquoi` quel défaut, où. Tu regarderas l'asset de nouveau plus tard.
- **`abandonner`** si l'asset ne sert plus le jeu, sort de la tranche (`CAP.md`, « Rien de neuf avant la tranche tenue »), ou ne peut pas aboutir : l'issue et sa PR sont fermées.

{_LA_VISION_FAIT_FOI} Un asset qui sert encore la tranche se relance, en disant à Neon de reprendre sa direction d'après la vision.

Si l'asset était validé et que sa PR ne peut pas reprendre `{projet.branche_base}` (un conflit hors des registres d'assets, qui se remettent à jour seuls) : attendre n'y change rien. `relancer` en disant à Neon ce que sa recette doit cesser de toucher, ou `abandonner` si l'asset ne peut pas entrer sans ce fichier.

Neon ne touche jamais au code C# ni aux tests Unity ({_interdits_texte(projet)}) : ne lui demande pas de le faire.

Écris en français clair et rends uniquement l'objet JSON conforme au schéma. {_FRONTIERE}"""
