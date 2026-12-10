"""Consignes et schémas JSON structurés pour la chaîne secondaire (Studio).

Le chef d'orchestre est Gemini 4 Neon (effort très élevé `xhigh`) appelé par
Antigravity CLI (`agy`). Chaque appel impose un schéma JSON strict
(`--json-schema`) afin que le pilote ne devine rien dans un texte libre.
"""

from __future__ import annotations

import json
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
        "id": _chaine("identifiant court en minuscules avec tirets, ex. heros-guerrier ou sfx-parade"),
        "titre": _chaine("titre clair en français pour l'issue GitHub"),
        "categorie": {"type": "string", "enum": ["3d", "animation", "son", "musique"]},
        "classe": _chaine("pour 3d/animation : heros, ennemi, boss, decor, objet ou arme ; sinon vide"),
        "slot": _chaine("emplacement logique d'import automatique dans le jeu : heros, ennemi:contact, ennemi:tireur, ennemi:lourd, ennemi:boss, sfx:impact, sfx:parade, sfx:dash, sfx:geste_juste, sfx:ultime, sfx:coup_recu, sfx:ui_clic, objet:<id>, arme:<id>, decor:<id>, musique:<id>"),
        "machine": {"type": "string", "enum": ["vps", "pc"]},
        "pourquoi": _chaine("pourquoi le jeu a besoin de cet asset maintenant, relié à CAP.md / VISION.md"),
        "brief_artistique": _chaine("direction artistique précise : silhouettes, matériaux, ambiance, timbres"),
        "specs_techniques": _chaine("budget triangles/dimensions/format WAV/tempo BPM/couches/règles de lisibilité"),
        "sortie_attendue": _chaine("chemin cible dans le dépôt (ex. unity/Assets/Larsen/Assets/3d/heros)"),
        "fournisseur_recommande": _chaine("outil recommandé selon la config : blender, synthese, meshy, elevenlabs, acestep, suno-depot, supercollider"),
    }, ("id", "titre", "categorie", "slot", "machine", "pourquoi", "brief_artistique", "specs_techniques", "sortie_attendue"))),
}, ("resume", "demandes"))

SCHEMA_PREPARATION_STUDIO = _objet({
    "etat": {"type": "string", "enum": ["pret_execution", "question", "refus"]},
    "dossier_recette": _chaine("chemin relatif du dossier contenant spec.json (ex. assets/recettes/heros-guerrier)"),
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
    "da_respectee": {"type": "boolean", "description": "vrai si silhouette, matériaux, ambiance sombre nordique/cyberpunk et règle couleur du danger sont respectés"},
    "integration_valide": {"type": "boolean", "description": "vrai si l'asset est proprement intégré dans CatalogueDesAssetsStudio (ou musique/morceaux/), sans shader rose ni régression Unity"},
    "provenance_conforme": {"type": "boolean", "description": "vrai si assets/provenance.json et assets/catalogue.json sont complets et conformes à la licence et à Steam"},
    "constats": _liste(_objet({
        "gravite": {"type": "string", "enum": ["bloquant", "mineur"]},
        "quoi": _chaine("constat précis et actionnable pour Neon si bloquant"),
    }, ("gravite", "quoi"))),
}, ("verdict", "resume", "da_respectee", "integration_valide", "provenance_conforme", "constats"))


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
Ton rôle : lire l'état réel du projet et décider de façon autonome quels assets (3D, animation, son, musique) créer ensuite pour faire progresser le jeu.

{_SANS_SHELL_HEADLESS}

Lis uniquement avec les outils de lecture de fichiers (sans aucune commande shell) :
1. `docs/VISION.md` (direction artistique, univers, musique viking électro en 4 couches, règles de lisibilité) ;
2. `CAP.md` (l'étape en cours et ce qui manque pour la tranche jouable) ;
3. `docs/REGLES.md` (silhouettes, couleurs, horloge audio, réglages existants) ;
4. `assets/catalogue.json`, `assets/provenance.json` et `outils/assets/reglages.toml`.

Arborescence actuelle de `unity/Assets/Larsen/`, `musique/` et `assets/recettes/` (fournie ici pour t'éviter toute exploration shell) :
{arbo}

Fournisseurs actuellement configurés dans `atelier.toml` (respecte ces fournisseurs ; ne propose aucune API payante hors abonnement configuré) :
{_fournisseurs_texte(projet)}

Demandes d'assets déjà ouvertes (ne crée aucun doublon) :
{deja_ouverts}

Assets déjà livrés :
{deja_livres}

Contraintes non négociables :
- Direction artistique : 3D stylisée simple (caractère par la silhouette, la lumière et les matières), ambiance sombre (rouille, froid du nord, touche cyberpunk), identité originale (rien repris d'un autre jeu).
- Lisibilité du combat : la couleur du danger (rouge/orangé vif) est réservée exclusivement aux attaques ennemies ; jamais sur un effet ou matériau du joueur.
- Musique : viking électro à tempo strictement constant (dérive ≤ 15 ms exigée par `outils/decouper.py`), empilement en 4 couches.
- Répartition VPS / PC : marque `machine: "pc"` dès que la production demande Blender, un binaire Git LFS (`.fbx`, `.blend`, `.wav`, `.png`), un GPU (ACE-Step) ou Unity.
- Propose au plus {places_libres} demande(s) prioritaire(s), concrètes, bornées (un asset cohérent par issue). Si le jeu n'a besoin d'aucun nouvel asset pour l'instant, rends une liste `demandes` vide.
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


def preparer_asset(projet: Projet, *, numero: int, titre: str, corps: str, categorie: str,
                   dossier_recette: str) -> str:
    """Consigne donnée à Neon (sur le VPS) pour rédiger la recette exécutable
    d'un asset dans `assets/recettes/<slug>/`."""
    fourn_map = projet.studio.fournisseurs if projet.studio else {}
    return f"""Tu es Neon, chef d'orchestre de la chaîne secondaire d'assets de {projet.nom}.
Tu prépares la demande d'asset #{numero} « {titre} » (catégorie : `{categorie}`).

{_SANS_SHELL_HEADLESS}

Fiche de la demande :
-----
{corps.strip() or "(vide)"}
-----

Fournisseurs actifs (`atelier.toml`) :
{_fournisseurs_texte(projet)}

Lis `docs/VISION.md`, `outils/assets/reglages.toml`, `outils/assets/executer.py` et `outils/assets/blender_pipeline.py` (ou `audio_pipeline.py`) avant d'écrire.

Ce que tu dois produire dans `{dossier_recette}/` :
1. `{dossier_recette}/spec.json` contenant au minimum :
   - `id`, `categorie` (`{categorie}`), `slot` (emplacement d'import automatique dans le jeu : `heros`, `ennemi:contact`, `ennemi:tireur`, `ennemi:lourd`, `ennemi:boss`, `sfx:impact`, `sfx:parade`, `sfx:dash`, `sfx:geste_juste`, `sfx:ultime`, `sfx:coup_recu`, `sfx:ui_clic`, `objet:<id>`, `arme:<id>`, `decor:<id>` ou `musique:<id>`), `fournisseur` (choisi parmi les fournisseurs actifs : {json.dumps(fourn_map, ensure_ascii=False)}), `prompt` (description complète pour la fiche de provenance Steam), `sortie` (chemin cible dans le dépôt).
   - Pour `3d` / `animation` : `classe` (`heros`|`ennemi`|`boss`|`decor`|`objet`|`arme`), `hauteur_cible_m`, `budget_triangles`, `effet_joueur` (bool), `lods` (bool), `script_blender` (`generer.py` quand `fournisseur == "blender"`).
   - Pour `son` : `variations` (1 à 4), `duree_s`, et si `fournisseur == "synthese"`, `recette_audio` (`duree_s`, `couches` avec `forme`, `freq_debut`, `freq_fin`, `filtre_hz`, `gain`, `attaque_ms`, `declin_ms`) ; si `fournisseur == "supercollider"`, `script_scd` (`generer.scd`).
   - Pour `musique` : `bpm` (entre 85 et 165), `mesures`, `duree_s`, `couches` (4 couches viking électro).
2. Si `fournisseur == "blender"` : écris `{dossier_recette}/generer.py`, un script Python `bpy` autonome et propre (compatible Blender 5.2 LTS) qui construit le maillage stylisé, ses matières Principled BSDF cohérentes avec la DA (rouille, froid du nord, touche cyberpunk, jamais la couleur du danger sur un effet joueur), son armature et ses actions d'animation si `categorie == "animation"`.
   Sur le PC, `outils/assets/blender_pipeline.py` exportera le FBX Unity 6, puis `Larsen.IntegrationStudio.Integrer` convertira automatiquement ses matières en `Universal Render Pipeline/Lit`, le reliera au `slot` dans `CatalogueDesAssetsStudio.asset` et photographiera le rendu en jeu avant validation par le CTO.
3. Ne génère PAS de gros binaires Git LFS sur le VPS : mets `execution_pc: true` dès que la recette doit exécuter Blender, produire des `.fbx`/`.blend`/`.wav`/`.png` en LFS, utiliser un GPU ou vérifier Unity.

Règles strictes :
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

Corrige la recette dans `{dossier_recette}/` (`spec.json`, `generer.py`, `recette_audio` ou script associé) pour répondre exactement à ce retour tout en respectant `outils/assets/reglages.toml` et la DA de `docs/VISION.md`.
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
   - L'esthétique respecte-t-elle `docs/VISION.md` (3D stylisée simple, ambiance sombre rouille/froid du nord/touche cyberpunk, identité originale) ?
   - **Règle non négociable** : la couleur du danger (rouge/orangé vif) n'apparaît JAMAIS sur le héros, ses effets ou un décor non dangereux.
2. **Import automatique et intégration en jeu (`integration_valide`)** :
   - L'asset est-il bien relié au bon `slot` dans `CatalogueDesAssetsStudio.asset` (ou découpé dans `musique/morceaux/` pour la musique) et déclaré `integre: true` dans `assets/catalogue.json` ?
   - Sur les captures Unity en jeu (si 3D/animation), aucun matériau rose/magenta (shader manquant), échelle et ancrage au sol cohérents, tests Unity Studio verts.
   - Aucun fichier interdit ({_interdits_texte(projet)}) n'a été touché.
3. **Provenance et droits Steam (`provenance_conforme`)** :
   - `assets/provenance.json` décrit l'outil, la licence commerciale et la mention IA générative exacte.

Verdict :
- Rends **`ACCEPTE`** si l'asset est propre, intégré et fidèle à la DA — même si des finitions restent possibles dans un lot ultérieur (note-les en `mineur`). Ta validation active alors la fusion automatique dans `{projet.branche_base}` : l'asset entrera immédiatement dans le jeu.
- Rends **`CORRIGER`** uniquement pour un constat **`bloquant`** (shader rose, mauvaise couleur de danger, silhouette illisible ou cassée, mauvais slot, intégration ratée, provenance manquante). Chaque constat bloquant doit dire précisément à Neon quoi corriger dans `{dossier_recette}/`.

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
- **`abandonner`** si l'asset ne sert plus le jeu, contredit `docs/VISION.md`, ou ne peut pas aboutir : l'issue et sa PR sont fermées.

Si l'asset était validé et que sa PR ne peut pas reprendre `{projet.branche_base}` (un conflit hors des registres d'assets, qui se remettent à jour seuls) : attendre n'y change rien. `relancer` en disant à Neon ce que sa recette doit cesser de toucher, ou `abandonner` si l'asset ne peut pas entrer sans ce fichier.

Neon ne touche jamais au code C# ni aux tests Unity ({_interdits_texte(projet)}) : ne lui demande pas de le faire.

Écris en français clair et rends uniquement l'objet JSON conforme au schéma. {_FRONTIERE}"""
