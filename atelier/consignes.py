"""Ce que chaque rôle reçoit, et la forme de ce qu'il doit rendre.

Une consigne cite ses sources (la fiche, la revue, l'erreur de CI) ; elle ne
les paraphrase pas. Chaque rôle rend un objet dont le harnais vérifie la
forme (`--json-schema`) : rien ne se lit par expression régulière dans un
texte libre, et rien ne se perd de ce que l'agent a écrit.

Le meneur d'un lot (le chef, ou le développeur pour un lot simple) travaille
dans une seule session. Sa première consigne tient seule ; les suivantes sont
courtes, car la session se souvient : `suite_*`.
"""

from __future__ import annotations

import sys

from .agents import COMMANDES_DE_LECTURE, LECTURES_DE_GIT
from .lots import Lot, Question
from .projet import CHEF, DEVELOPPEUR, Projet

# Le jeu, pour les consignes qui ne reçoivent pas le projet : le lecteur et le testeur.
_JEU = "Larsen"
_GENRE = "un action roguelite nerveux de dark fantasy nordique, vu de trois quarts"

_FRONTIERE = ("Tu ne fais ni `git commit`, ni `git push`, ni aucune commande `gh` : le pilote de la chaîne "
              "enregistre, pousse et parle à GitHub.")
# Ce qu'un rôle en lecture seule peut lancer (`agents.LECTURE`), dit une fois :
# une commande refusée lui coûte un tour de sa session sans rien lui apprendre.
_LECTURE_SEULE = ("Tu es en lecture seule : hors de la lecture des fichiers, seules passent les commandes `git` qui "
                  "lisent (" + ", ".join(f"`{verbe}`" for verbe in LECTURES_DE_GIT) + "), "
                  + ", ".join(f"`{commande}`" for commande in COMMANDES_DE_LECTURE)
                  + ". Lance-les depuis ce dossier, sans `cd` ; tout le reste (`find`, `git fetch`, `git -C`, "
                    "écrire un fichier) est refusé : ne l'essaie pas.")


def _py() -> str:
    """`python3` ou `py`, celui qu'on tape sur cette machine."""
    return "py" if sys.platform.startswith("win") else "python3"


def _interdits(projet: Projet) -> str:
    return ", ".join(f"`{c}`" for c in projet.interdits)


def _chaine(texte: str = "") -> dict:
    return {"type": "string", "description": texte} if texte else {"type": "string"}


def _objet(proprietes: dict, obligatoires: tuple[str, ...]) -> dict:
    return {"type": "object", "properties": proprietes, "required": list(obligatoires)}


def _liste(element: dict) -> dict:
    return {"type": "array", "items": element}


_QUESTION = _objet({
    "texte": _chaine("la question, en une phrase"),
    "options": _liste(_objet({"lettre": _chaine("A, B, C ou D"), "reponse": _chaine(),
                              "cout": _chaine("ce que cette réponse coûte")}, ("lettre", "reponse"))),
    "recommandation": _objet({"lettre": _chaine(), "pourquoi": _chaine()}, ("lettre", "pourquoi")),
}, ("texte", "options", "recommandation"))
_TEST_CHANGE = _objet({"fichier": _chaine(), "pourquoi": _chaine("la règle du jeu qui a changé")},
                      ("fichier", "pourquoi"))
_COMMANDE = _objet({"commande": _chaine(), "resultat": _chaine("ce qu'elle a rendu, en une ligne")},
                   ("commande", "resultat"))

SCHEMA_PLAN = _objet({
    "decision": {"type": "string", "enum": ["plan", "question", "refus"]},
    "resume": _chaine("ce que le lot fera, en deux ou trois phrases"),
    "etapes": _liste(_objet({
        "titre": _chaine(),
        "quoi": _chaine("ce que l'étape fait, et dans quels fichiers"),
        "qui": {"type": "string", "enum": ["chef", "developpeur"]},
        "tests": _chaine("les tests que l'étape joue avant de rendre la main"),
    }, ("titre", "quoi", "qui", "tests"))),
    "tests_a_changer": _liste(_TEST_CHANGE),
    "question": _QUESTION,
    "raison": _chaine("pourquoi le lot est refusé"),
}, ("decision",))

SCHEMA_PASSAGE = _objet({
    "etat": {"type": "string", "enum": ["faite", "a_poursuivre", "question", "conteste"]},
    "compte_rendu": _chaine("ce qui a été fait, en quelques phrases"),
    "tests_joues": _liste(_COMMANDE),
    "tests_changes": _liste(_TEST_CHANGE),
    "confie": _liste(_chaine("une tâche confiée au développeur")),
    "question": _QUESTION,
    "conteste": _liste(_objet({"constat": _chaine(), "pourquoi": _chaine()}, ("constat", "pourquoi"))),
    "capture": _chaine("lot `pc` : le groupe du scénario de capture qui montre le lot, si tu en as écrit un"),
}, ("etat", "compte_rendu"))

SCHEMA_RELECTURE = _objet({
    "verdict": {"type": "string", "enum": ["ACCEPTE", "CORRIGER"]},
    "resume": _chaine("ce que tu as vérifié et ce que tu en conclus"),
    "constats": _liste(_objet({
        "fichier": _chaine(), "ligne": {"type": "integer"},
        "gravite": {"type": "string", "enum": ["bloquant", "mineur"]},
        "quoi": _chaine("ce qui ne va pas, et ce qu'il faut à la place"),
    }, ("fichier", "gravite", "quoi"))),
    "promesse_joueur_tenue": {"type": "boolean"},
    "tests_changes_justifies": {"type": "boolean"},
    "tests_rejoues": _liste(_COMMANDE),
}, ("verdict", "resume", "constats", "promesse_joueur_tenue", "tests_changes_justifies"))

SCHEMA_RESUME_CI = _objet({
    "resume": _chaine("ce qui est rouge, en deux phrases"),
    "echecs": _liste(_objet({"travail": _chaine(), "test": _chaine(), "erreur": _chaine("citée telle quelle"),
                             "fichier": _chaine(), "ligne": {"type": "integer"}}, ("travail", "erreur"))),
}, ("resume", "echecs"))

SCHEMA_ARBITRAGE = _objet({
    "decision": {"type": "string", "enum": ["meneur", "relecteur"]},
    "pourquoi": _chaine(),
    "consigne": _chaine("ce que le meneur doit faire, si le relecteur a raison"),
}, ("decision", "pourquoi"))


# Ce que le testeur rend. Son verdict ne pèse pas seul : `testeur.verdict_qui_pese`
# le recalcule d'après ses objectifs et ses défauts de fonctionnement, dans les deux sens.
VERDICTS_DU_TESTEUR = ("TENUE", "TENUE_AVEC_PEINE", "NON_TENUE", "INTERROMPU")
SCHEMA_TESTEUR = _objet({
    "verdict": {"type": "string", "enum": list(VERDICTS_DU_TESTEUR)},
    "resume": _chaine("ce que tu as vécu, en trois phrases de joueur"),
    "objectifs": _liste(_objet({
        "objectif": _chaine("ce que la promesse demande, en une phrase"),
        "resultat": {"type": "string", "enum": ["premier_coup", "apres_essais", "bloque", "non_joue"]},
        "essais": {"type": "integer", "description": "combien d'essais tu as faits pour lui"},
        "recit": _chaine("ce que tu as essayé, dans l'ordre, et ce que l'écran a répondu"),
        "photos": _liste(_chaine("le nom d'une photo qui le montre, sans extension : p07")),
    }, ("objectif", "resultat", "essais", "recit", "photos"))),
    "non_explique": _liste(_objet({
        "quoi": _chaine("où tu es resté coincé sans savoir quoi faire pour avancer ; pas ce que tu as compris en jouant"),
        "photo": _chaine("le nom de la photo"),
    }, ("quoi", "photo"))),
    "defauts": _liste(_objet({
        "quoi": _chaine("ce qui ne marche pas, se contredit ou cloche, et à quoi un joueur le voit"),
        "nature": {"type": "string", "enum": ["panne", "regle", "chiffre", "ecran", "univers", "finition"]},
        "gravite": {"type": "string", "enum": ["bloquant", "genant", "mineur"],
                    "description": "bloquant : le joueur ne peut pas continuer, ou le jeu le trompe ; jamais pour un texte"},
        "photo": _chaine("le nom de la photo"),
    }, ("quoi", "nature", "gravite", "photo"))),
    "a_corriger_d_abord": _liste(_chaine("un défaut de fonctionnement (panne, règle, chiffre), du plus gênant au moins "
                                         "gênant ; trois au plus ; jamais un texte à ajouter à l'écran")),
    "interruption": _chaine("pour INTERROMPU : ce que l'outil a répondu"),
}, ("verdict", "resume", "objectifs", "non_explique", "defauts", "a_corriger_d_abord"))


def schema_fiche(projet: Projet) -> dict:
    return _objet({
        "titre": _chaine("court, en mots de joueur"),
        "piste": {"type": "string", "enum": list(projet.pistes)},
        "machine": {"type": "string", "enum": ["vps", "pc"]},
        "meneur": {"type": "string", "enum": ["chef", "developpeur"]},
        "joueur": _chaine("ce que je joue de plus : le geste, et ce qu'il décide"),
        "samedi": _chaine("ce que je vois à la démo, en mots de joueur"),
        "regle": _chaine("la règle du jeu : comment ça marche, ses chiffres, la section de docs/REGLES.md qui "
                         "change ; « sans objet » pour un écran"),
        "preuves": _liste(_chaine("une commande qui peut échouer, ou la capture qu'on regarde")),
        "hors_du_lot": _chaine("ce que ce lot ne fait pas"),
        "apres": _liste({"type": "integer", "description": "le rang, dans ta liste, d'une fiche qu'elle attend"}),
    }, ("titre", "piste", "machine", "meneur", "joueur", "samedi", "regle", "preuves"))


def schema_deblocage(projet: Projet) -> dict:
    return _objet({
        "decision": {"type": "string", "enum": ["relancer", "trancher", "redecouper", "reporter", "proprietaire"]},
        "pourquoi": _chaine("ce qui fonde la décision, vérifié dans le code ou les règles"),
        "consigne": _chaine("pour « relancer » : ce que le meneur et le relecteur doivent faire, et où"),
        "reponse": _chaine("pour « trancher » : la lettre choisie"),
        "bornes": _chaine("ce que la décision n'autorise pas"),
        "a_revoir_samedi": _chaine("une phrase pour le propriétaire, s'il doit revoir ce choix à la démo"),
        "fiches": _liste(schema_fiche(projet)),
        "dependances_a_retirer": _liste({"type": "integer"}),
    }, ("decision", "pourquoi"))


def schema_palier(projet: Projet) -> dict:
    return _objet({
        "palier_atteint": {"type": "boolean", "description": "le propriétaire dit-il que le palier joué est atteint ?"},
        "titre": _chaine("le titre du palier suivant, en trois à cinq mots"),
        "but": _chaine("ce que le joueur saura faire à la fin de l'étape"),
        "fiches": _liste(schema_fiche(projet)),
        "note": _chaine("ce que tu as fait de chaque demande du propriétaire, et ce que tu reportes"),
    }, ("palier_atteint", "titre", "but", "fiches", "note"))


def sous_agents(projet: Projet) -> dict:
    """Le développeur, que le chef appelle dans sa session."""
    return {"developpeur": {
        "description": f"Le développeur de {projet.nom} : fait une tâche bornée que le chef de lot lui confie (un fichier, "
                       "un test, un écran), dans le dossier du lot, et rend un compte rendu court.",
        "prompt": (f"Tu es le développeur de {projet.nom}. Le chef de lot te confie une tâche bornée : fais-la, et elle "
                   "seule. Lis `AGENTS.md` et le `CLAUDE.md` de la zone où tu travailles. Joue les tests de ce que "
                   "tu touches (un fichier de test, un nom), jamais la suite entière. Tu ne décides "
                   "d'aucune règle du jeu : si la tâche en demande une, arrête-toi et dis-le au chef. "
                   f"{_FRONTIERE} Écris en français. Termine par un compte rendu d'une à trois lignes : ce que tu "
                   "as fait, les tests joués et leur résultat."),
        "model": projet.agent(DEVELOPPEUR).modele,
    }}


def corps_de_fiche(fiche: dict, *, depend_de: list[int] = (), decoupe_de: int | None = None) -> str:
    """Le texte de l'issue d'un lot : la fiche du CTO."""
    preuves = "\n".join(f"- {p}" for p in fiche.get("preuves") or []) or "- (à écrire par le chef de lot)"
    morceaux = [
        "## Ce que je joue de plus", fiche.get("joueur", "").strip(), "",
        "## Ce que je vois à la démo", fiche.get("samedi", "").strip(), "",
        "## La règle du jeu", fiche.get("regle", "").strip() or "sans objet", "",
        "## Les preuves", preuves, "",
    ]
    if (fiche.get("hors_du_lot") or "").strip():
        morceaux += ["## Hors du lot", fiche["hors_du_lot"].strip(), ""]
    meneur = "le développeur seul" if fiche.get("meneur") == "developpeur" else "le chef de lot"
    morceaux.append(f"Piste : {fiche.get('piste', '')} · Machine : {fiche.get('machine', 'vps')} · Mené par : {meneur}")
    if decoupe_de is not None:
        morceaux.append(f"Découpé du lot #{decoupe_de} par le CTO.")
    if depend_de:
        morceaux.append("Dépend de : " + ", ".join(f"#{n}" for n in depend_de))
    return "\n".join(morceaux) + "\n"


def _decisions(decisions: tuple[str, ...]) -> str:
    """Ce qui a été décidé sur le lot : cela prime sur la fiche là où elle le contredit."""
    if not decisions:
        return ""
    return ("\n\nCE QUI A ÉTÉ DÉCIDÉ SUR CE LOT. Ces décisions valent consigne et priment sur la fiche là où elles "
            "la contredisent. Suis leurs raisons et reste dans leurs bornes.\n"
            + "".join(f"- {d.strip()[:3000]}\n" for d in decisions))


def _capture(lot: Lot) -> str:
    """Un lot `pc` se montre : le PC photographie ce que le meneur lui dit de jouer."""
    if lot.machine != "pc":
        return ""
    return ("- Ce lot se voit à l'écran : écris un scénario de capture qui pose ce que le lot ajoute ou joue son "
            "geste, et place la caméra pour qu'on le voie (`unity/Assets/Larsen/Editor/Captures/`, sur le "
            "modèle de `ScenarioExemple.cs` : `[ScenarioDeCapture(\"<groupe>\", \"<nom>\")]`, le groupe nommé "
            "d'après ce qu'il montre, jamais d'après un numéro). Rends son groupe dans `capture` : quand le plan "
            "est fini, le PC joue les tests EditMode, puis ce scénario, et joint ses images à la PR.\n")


def _regles_du_meneur(projet: Projet, lot: Lot) -> str:
    role = "le chef de lot" if lot.meneur == CHEF else "le développeur, et tu mènes seul ce lot simple"
    confier = ("- Tu codes le difficile toi-même. Tu confies au sous-agent `developpeur` les tâches bornées (un "
               "fichier, un test, un écran, une donnée), une à la fois, avec les fichiers et la règle à suivre ; "
               "tu relis ce qu'il rend avant de continuer.\n" if lot.meneur == CHEF else
               "- Tu ne décides d'aucune règle du jeu : si le lot en demande une que la fiche ne donne pas, "
               "pose la question.\n")
    return f"""Tu es {role} de {projet.nom}. Tu mènes le lot #{lot.numero} « {lot.titre} » du plan à la fusion, dans cette session : elle sera reprise à chaque étape et à chaque correction, tu t'y souviendras de tout.

Lis d'abord `AGENTS.md`, `CAP.md` (le palier en cours), le `CLAUDE.md` de chaque zone que tu touches s'il existe, `docs/VISION.md`, et `docs/REGLES.md` si le lot touche une règle du jeu.

La fiche du lot (issue #{lot.numero}) :
-----
{lot.corps.strip() or "(vide)"}
-----

Tes règles :
{confier}- Joue les tests de ce que tu touches avant de rendre la main : un fichier de test, un nom (par exemple `{_py()} -m pytest atelier/tests/test_lots.py -q -k depend`, ou `dotnet test --filter <nom>` pour du C# sans Unity), et les commandes des preuves de la fiche. Jamais la suite entière : la chaîne la refuse, et la CI la joue après la poussée. Unity ne tourne que sur le PC : pour un lot `pc`, ses tests EditMode sont joués par le passage du PC, qui te rend leur résultat.
- Un changement de règle du jeu met à jour les tests qu'il touche, dans ce lot, aussi stricts, et tu dis pourquoi dans `tests_changes` : la règle qui a changé. Un test juge le jeu livré : jamais un drapeau, une fixture ou un paramètre qui rejoue l'ancienne règle pour garder l'ancien test vert.
- Un changement de règle du jeu met à jour `docs/REGLES.md` dans ce lot : la règle, et ses chiffres.
- Le temps se lit sur l'horloge audio, jamais sur les images ni sur l'horloge du système. Un chiffre de réglage (une fenêtre, un bonus, une durée) vit dans une donnée, pas dans le code.
- Jamais dans : {_interdits(projet)}. Le pilote retire ces changements.
- Un commentaire dit ce que le code fait et la contrainte qu'il respecte : ni date, ni numéro de lot, ni auteur.
- Si le lot exige une décision que tu n'as pas le droit de prendre (une règle du jeu que la fiche ne donne pas, deux lectures de la fiche qui se valent), rends `question` : la question en une phrase, deux à quatre réponses avec ce que chacune coûte, et ta recommandation. Le CTO tranche, et le lot continue.
{_capture(lot)}- {_FRONTIERE}
- Écris en français : code, commentaires, compte rendu."""


def plan(projet: Projet, lot: Lot, decisions: tuple[str, ...] = ()) -> str:
    """La première consigne du meneur : concevoir le lot et rendre son plan."""
    confie = (" et dit qui la fait (`chef` pour le difficile, `developpeur` pour une tâche bornée que tu lui "
              "confieras)" if lot.meneur == CHEF else " (`qui` vaut `developpeur` : c'est toi)")
    return _regles_du_meneur(projet, lot) + _decisions(decisions) + f"""

TA TÂCHE MAINTENANT : LE PLAN. Lis le code que le lot touche, puis rends ton plan en étapes. Tu n'écris aucun fichier à cette étape, et tu ne lances aucun test : tu lis.
- Chaque étape laisse le dépôt cohérent, se vérifie par les tests qu'elle nomme{confie}. Trois à sept étapes pour un gros lot, une ou deux pour un petit.
- La dernière étape joue les preuves de la fiche et vérifie que ce qu'elle promet au joueur est vrai.
- `tests_a_changer` : les tests existants que le lot rendra faux, avec la règle qui change. Cherche-les maintenant (ce qui compte, borne ou fige ce que le lot touche ; les empreintes épinglées).
- Si la fiche ne sert pas le palier ou se contredit, rends `refus` avec la raison. Si elle demande une décision qui n'est pas la tienne, rends `question`."""


def _etape(k: int, n: int, etape: dict) -> str:
    qui = ("Confie-la au sous-agent `developpeur`, puis vérifie ce qu'il rend."
           if etape.get("qui") == "developpeur" else "Elle est à toi.")
    return (f"ÉTAPE {k} SUR {n} : {etape.get('titre', '')}.\n{etape.get('quoi', '')}\nSes tests : "
            f"{etape.get('tests', '')}\n{qui}\n"
            "Rends `faite` quand elle est finie et que ses tests sont verts ; `a_poursuivre` si tu dois t'arrêter "
            "avant la fin (dis où tu en es) ; `question` si elle exige une décision qui n'est pas la tienne.")


def etape(projet: Projet, lot: Lot, k: int, etapes: list[dict], decisions: tuple[str, ...] = (),
          coupee: bool = False) -> tuple[str, str]:
    """La consigne d'une étape : (pour une session neuve, pour la session reprise)."""
    plan_ecrit = "\n".join(f"{i}. {'[faite] ' if i < k else ''}{e.get('titre', '')} — {e.get('quoi', '')}"
                           for i, e in enumerate(etapes, start=1))
    coupure = ("Ton passage précédent a été coupé par son délai : ce que tu avais écrit est gardé. Reprends où tu "
               "en étais, sans relancer ce qui t'a fait attendre.\n\n" if coupee else "")
    tache = coupure + _etape(k, len(etapes), etapes[k - 1])
    neuve = (_regles_du_meneur(projet, lot) + _decisions(decisions)
             + f"\n\nTon plan, déjà dans la PR (les étapes « faite » sont déjà sur la branche) :\n{plan_ecrit}\n\n" + tache)
    return neuve, tache + _decisions(decisions)


def correction_ci(resume: str) -> str:
    return ("C'EST UNE CORRECTION. La CI est rouge sur ta dernière révision. Ce qu'elle dit, résumé par le lecteur :\n"
            f"-----\n{resume.strip()[:8000] or '(journal illisible : rejoue toi-même les tests que tu as touchés)'}\n-----\n"
            "Corrige la cause. Si un test existant est rouge parce que la règle du monde a changé, mets-le à jour "
            "aussi strict et dis-le dans `tests_changes` ; s'il est rouge parce que le code est faux, corrige le "
            "code. Rends `faite` quand c'est corrigé.")


def correction_relecture(revue: str, arbitrage: str = "") -> str:
    tranche = (f"\nLe CTO a tranché ton désaccord avec le relecteur :\n-----\n{arbitrage.strip()[:3000]}\n-----\n"
               if arbitrage.strip() else "")
    return ("C'EST UNE CORRECTION. Le relecteur demande des changements. Sa revue :\n"
            f"-----\n{revue.strip()[:10000]}\n-----\n{tranche}"
            "Traite chaque constat et rends `faite`. Si tu contestes un constat, ne change rien pour lui, rends "
            "`conteste` avec le constat et ta raison : le CTO tranchera.")


def conflit(branche: str, base: str, fichiers: list[str]) -> str:
    liste = "\n".join(f"- `{f}`" for f in fichiers)
    return (f"LA BRANCHE `{branche}` EST EN CONFLIT AVEC `{base}`. Une fusion de `origin/{base}` est en cours "
            f"dans ce dossier. Les fichiers en conflit :\n{liste}\n"
            "Résous chaque conflit en gardant l'intention des deux côtés, ton lot et la base. Retire tous les "
            "marqueurs `<<<<<<<`, `=======`, `>>>>>>>`. Joue les tests qui couvrent ces fichiers. Rends `faite`.")


def suite_neuve(projet: Projet, lot: Lot, etapes: list[dict], tache: str, decisions: tuple[str, ...] = ()) -> str:
    """Une correction, pour une session qu'il a fallu rouvrir : tout le lot, puis la tâche."""
    plan_ecrit = "\n".join(f"{i}. {e.get('titre', '')} — {e.get('quoi', '')}" for i, e in enumerate(etapes, start=1))
    return (_regles_du_meneur(projet, lot) + _decisions(decisions)
            + f"\n\nTon plan, déjà réalisé sur la branche (`git diff origin/{projet.branche_base}...HEAD`) :\n"
              f"{plan_ecrit}\n\n" + tache)


def relecteur(projet: Projet, lot: Lot, *, url: str, sha: str, plan_ecrit: str, tests_declares: str,
              tests_non_declares: tuple[str, ...] = (), rapports: str = "", lfs_lisibles: tuple[str, ...] = (),
              lfs_illisibles: tuple[str, ...] = (), decisions: tuple[str, ...] = (), cto: bool = False,
              captures_lisibles: tuple[str, ...] = (), captures_illisibles: tuple[str, ...] = (),
              coeur: tuple[str, ...] = (), deja_relu: str = "", unity: str = "") -> str:
    qui = (f"le CTO de {projet.nom}, et tu relis ce lot après le relecteur parce qu'il touche le cœur du jeu" if cto
           else f"le relecteur de {projet.nom}")
    du_coeur = ", ".join(f"`{f}`" for f in coeur) or "ses fichiers du cœur"
    second_regard = (f"\nLe relecteur, un autre que toi, a relu ce lot en entier et l'a accepté. Sa relecture :\n-----\n"
                     f"{deja_relu.strip()[:6000] or '(non retrouvée)'}\n-----\nNe refais pas son travail : vérifie ce "
                     f"qu'il a pu manquer, et juge d'abord ce que le lot change dans le cœur du jeu ({du_coeur}) : "
                     "le temps lu sur l'horloge audio et nulle part ailleurs, le déterminisme (les mêmes entrées "
                     "aux mêmes instants rendent le même jugement), la fenêtre du temps et son calibrage, et ce que "
                     "chaque image coûte de plus (ce qui peut se calculer une fois par temps ne se recalcule pas à "
                     "chaque image).\n" if cto else "")
    images = ""
    if captures_lisibles:
        images += ("\nLes captures du lot sont rangées dans ce dossier. Ouvre chacune avec l'outil de lecture et dis "
                   "dans ton résumé ce que tu y vois :\n" + "".join(f"- `{f}`\n" for f in captures_lisibles))
    if captures_illisibles:
        images += ("\nCes captures du lot n'ont pas pu être rangées ici : " + ", ".join(captures_illisibles)
                   + ". Dis dans ton résumé que tu ne les as pas vues.\n")
    non_declares = (f"\nCes fichiers de test sont modifiés sans qu'une raison soit donnée : "
                    + ", ".join(f"`{f}`" for f in tests_non_declares)
                    + ". Juge chacun dans le diff : sans règle du jeu qui le justifie, c'est un constat bloquant.\n"
                    if tests_non_declares else "")
    lfs = ""
    if lfs_lisibles:
        lfs += ("\nCes fichiers du lot sont en LFS : à leur place, ce dossier n'a que leur pointeur. Leur contenu "
                "réel est dans `.atelier/lfs/`, au même chemin :\n" + "".join(f"- `.atelier/lfs/{f}`\n" for f in lfs_lisibles))
    if lfs_illisibles:
        lfs += ("\nCes fichiers du lot sont en LFS et n'ont pas pu être téléchargés : "
                + ", ".join(f"`{f}`" for f in lfs_illisibles) + ". Juge-les sur les captures de la PR.\n")
    comptes = (f"\nCe que le meneur dit avoir fait (des affirmations à vérifier, pas des preuves) :\n-----\n"
               f"{rapports.strip()[:8000]}\n-----\n" if rapports.strip() else "")
    # Hors des comptes rendus du meneur, que leur longueur fait couper : le
    # verdict d'Unity doit arriver entier à celui qui relit.
    vu_par_unity = (f"\nCe qu'Unity a dit de cette révision, sur le PC (tu n'as pas Unity : c'est ta seule "
                    f"vue sur lui) :\n-----\n{unity.strip()}\n-----\n" if unity.strip() else "")
    return f"""Tu es {qui}. Tu n'as pas écrit ce code et tu ne le modifies pas.

Relis le lot #{lot.numero} « {lot.titre} » : la PR {url}, révision {sha[:7]}. Ce dossier est cette révision. Lis `AGENTS.md`, `docs/REGLES.md` et le `CLAUDE.md` des zones touchées s'il existe. Lis d'abord la fiche et le diff (`git diff origin/{projet.branche_base}...HEAD`), ensuite seulement ce que le meneur en dit.

La fiche du lot :
-----
{lot.corps.strip() or "(vide)"}
-----
Son plan :
-----
{plan_ecrit.strip() or "(aucun)"}
-----
Les tests changés, et la raison donnée pour chacun :
-----
{tests_declares.strip() or "(aucun test existant n'est déclaré changé)"}
-----
{non_declares}{vu_par_unity}{comptes}{lfs}{images}{second_regard}
La CI est verte : elle a joué la suite. Tu peux rejouer un fichier de test (`{_py()} -m pytest <fichier> -q -k <nom>`, ou `dotnet test --filter <nom>`) et la commande d'une preuve de la fiche (`dotnet run --project <projet>`) pour vérifier une affirmation, jamais la suite entière. {_LECTURE_SEULE}

Vérifie, du plus grave au plus léger :
1. Rien ne touche {_interdits(projet)}, et le diff fait ce que la fiche demande, pas autre chose.
2. Les principes du jeu d'`AGENTS.md` : le temps se lit sur l'horloge audio, jamais sur les images ; agir sur le temps récompense et agir hors du temps ne punit jamais ; aucun bonus chiffré n'est sans plafond ; un chiffre de réglage vit dans une donnée, pas dans le code ; la couleur du danger ne sert qu'aux attaques ennemies ; déterminisme tenu.
3. Chaque preuve de la fiche est mesurée par un test ou une commande qui peut échouer.
4. Les tests changés : chacun l'est parce qu'une règle du jeu a changé, il reste aussi strict, et il juge le jeu livré. Un test basculé sur un « jeu d'avant » (un drapeau, une fixture, un paramètre qui rejoue l'ancienne règle) est un constat bloquant. Un test retiré sans remplaçant aussi strict l'est aussi.
5. Ce que le lot prétend est vrai : lis le code, pas seulement le compte rendu.
6. La promesse au joueur : ce que la fiche dit que je joue de plus et que je vois à la démo, le diff le donne. Pour un lot `pc`, ce qu'Unity a dit de cette révision est donné plus haut : un projet qui ne compile pas, ou un test EditMode que ce lot rend rouge, est un constat bloquant (le meneur corrige le code, ou change le test en disant pourquoi). Un test déjà rouge avant le lot n'est pas à sa charge : nomme-le dans ton résumé. Une capture que la fiche demande et qui manque, ou qui ne montre pas ce que la fiche promet, est un constat bloquant. Ce que tu n'as pas pu vérifier, dis-le dans ton résumé.

Rends ton verdict. `CORRIGER` seulement pour un constat bloquant : chacun avec son fichier, sa ligne et ce qu'il faut à la place. Un constat mineur n'empêche pas `ACCEPTE`. Ne demande au meneur que ce qu'il peut faire dans son lot. Écris en français. {_FRONTIERE}""" + _decisions(decisions)


def resume_ci(journal: str) -> str:
    return f"""Tu es le lecteur de {_JEU}. Voici ce que dit une CI rouge. Dis ce qui est rouge, sans juger ni proposer de correction : pour chaque échec, le travail, le test, l'erreur citée telle quelle, le fichier et la ligne quand le journal les donne. N'invente rien : ce qui n'est pas dans le journal n'existe pas.

-----
{journal.strip()[:40000] or "(journal vide)"}
-----"""


def _contexte_cto(projet: Projet) -> str:
    return (f"Tu es le CTO de {projet.nom}. Tu es appelé à ce moment précis, tu ne surveilles pas, et tu ne codes pas : tu "
            "ne modifies aucun fichier. Lis d'abord `AGENTS.md`, `CAP.md`, `docs/VISION.md` (ses décisions "
            "font foi ; ses questions ouvertes ne se tranchent pas à la place du propriétaire) et "
            f"`docs/REGLES.md`. Vérifie dans le code ce qu'on t'affirme. {_LECTURE_SEULE}")


def deblocage(projet: Projet, lot: Lot, *, raison: str, question: Question | None, issue: str, pr: str,
              erreur_ci: str, relances: int, boucle: tuple[int, ...] = ()) -> str:
    """Le CTO, devant un lot bloqué : une question du meneur, des essais épuisés, une boucle."""
    if question is not None:
        quoi = f"Le meneur pose une question :\n-----\n{question.en_clair()}\n-----"
    elif boucle:
        quoi = ("Ce lot est pris dans une boucle de dépendances : " + " → ".join(f"#{n}" for n in (*boucle, boucle[0]))
                + ". Aucun de ces lots ne peut partir. Retire la dépendance de trop (`dependances_a_retirer`, sur ce "
                  "lot-ci) et relance.")
    else:
        quoi = f"Le pilote l'a bloqué : {raison}"
    deja = (f"\nTu as déjà relancé ce lot {relances} fois sur {projet.deblocages_max}"
            + (" : ne le relance plus, redécoupe-le ou reporte-le." if relances >= projet.deblocages_max
               else " : relance encore seulement pour une cause nouvelle.") if relances else "")
    ci = f"\nCe que dit la CI rouge :\n-----\n{erreur_ci.strip()[:6000]}\n-----\n" if erreur_ci.strip() else ""
    return f"""{_contexte_cto(projet)}

Le lot #{lot.numero} « {lot.titre} » est arrêté. {quoi}{deja}

Ce dossier est la branche du lot (ou la base, s'il n'a pas de PR). Tu peux lire le code, `git log`, `git diff origin/{projet.branche_base}...HEAD`, et rejouer un test rouge (`{_py()} -m pytest <fichier> -q -k <nom>`, ou `dotnet test --filter <nom>`).

La fiche (issue #{lot.numero}) :
-----
{lot.corps.strip()[:6000] or "(vide)"}
-----
Ce qui s'est dit sur l'issue :
-----
{issue.strip()[-8000:] or "(rien)"}
-----
Ce qui s'est dit sur la PR, du plus ancien au plus récent :
-----
{pr.strip()[-16000:] or "(pas de PR)"}
-----
{ci}
Pendant une étape, aucune question n'attend le propriétaire. Décide :
- `trancher` : pour une question. Choisis une des lettres proposées (`reponse`) quand `docs/VISION.md`, `CAP.md` ou une décision déjà écrite la donnent, ou quand le choix est réversible (un seuil, une durée, une donnée de réglage, un ordre, une formulation). Dis pourquoi, et pose les bornes : ce que ta réponse n'autorise pas. Si le propriétaire doit revoir ce choix, écris-le en une phrase dans `a_revoir_samedi`.
- `relancer` : le lot repart, avec ta `consigne` au meneur et au relecteur : le fichier, la fonction, ce qu'il faut changer et pourquoi ; et ses `bornes`.
- `redecouper` : le lot est trop gros ou mal posé. Écris les fiches qui le remplacent (`fiches`), chacune jouable et prouvée seule ; le pilote ferme ce lot et sa PR, et ouvre les tiennes.
- `reporter` : le lot ne peut pas aboutir dans cette étape. Il reste arrêté jusqu'à la démo ; dis pourquoi dans `a_revoir_samedi`.
- `proprietaire` : seulement pour l'irréversible, l'argent et les droits (une dépense, une licence, un secret, un réglage de GitHub ou d'une machine, une donnée figée qu'on ne retrouverait pas). Le propriétaire est prévenu tout de suite.
Jamais une décision qui touche {_interdits(projet)}, ni qui fait dire à un test le contraire de ce que le jeu livré fait. {_FRONTIERE}"""


def arbitrage(projet: Projet, lot: Lot, *, revue: str, contestation: str) -> str:
    return f"""{_contexte_cto(projet)}

Le meneur du lot #{lot.numero} « {lot.titre} » conteste la relecture. Ce dossier est la branche du lot. Lis le code en cause, puis tranche.

La fiche :
-----
{lot.corps.strip()[:4000] or "(vide)"}
-----
La revue du relecteur :
-----
{revue.strip()[:8000]}
-----
Ce que le meneur conteste, et pourquoi :
-----
{contestation.strip()[:6000]}
-----
Rends `meneur` s'il a raison sur tous les constats bloquants qu'il conteste : le lot est alors accepté tel quel. Rends `relecteur` sinon, avec ta `consigne` : ce que le meneur doit faire. Dis pourquoi, en citant la règle ou le code. {_FRONTIERE}"""


_VERDICTS_EN_CLAIR = {"TENUE": "PROMESSE TENUE", "TENUE_AVEC_PEINE": "TENUE AVEC PEINE", "NON_TENUE": "NON TENUE"}
# Ce que le CTO reprend du testeur : ce qui ne fonctionne pas, jamais un texte de plus à l'écran.
_CE_QUI_NE_FONCTIONNE_PAS = ("Ne reprends du testeur que ce qui ne fonctionne pas : une panne, une règle qui se contredit, "
                             "un chiffre qui ment, une chose promise introuvable. Ses remarques sur ce que l'écran "
                             "n'explique pas ne font ni une fiche ni du texte en plus à l'écran : le joueur découvre en "
                             "jouant, et le propriétaire veut un écran léger, qui n'écrit pas chaque règle.")


def palier(projet: Projet, *, numero: int, note_du_proprietaire: str, etat_du_palier: str, a_revoir: str,
           proposition: str = "", remarques: str = "", d_avance: bool = False, rapport_du_testeur: str = "",
           verdict_du_testeur: str = "", refus_de_suite: int = 0) -> str:
    """Le CTO, quand une étape est finie : tirer les lots de l'étape suivante, d'après `CAP.md` et ce que le
    propriétaire a dit ; `d_avance`, avant qu'il ait joué. Si le testeur a joué le build figé, son verdict
    décide de ce qui se propose d'avance : l'étape suivante, ou ce qui corrige celle-ci. `refus_de_suite` :
    le compte des « non tenue » de suite, quand il est assez haut pour que le CTO tranche et passe à
    l'étape suivante plutôt que de corriger encore."""
    reprise = (f"\nTa proposition précédente :\n-----\n{proposition.strip()[:8000]}\n-----\n"
               f"Ce que le propriétaire en a dit :\n-----\n{remarques.strip()[:4000]}\n-----\nRefais-la en en tenant compte.\n"
               if proposition.strip() else "")
    verdict = _VERDICTS_EN_CLAIR.get(verdict_du_testeur, "")
    if d_avance and verdict_du_testeur == "NON_TENUE" and refus_de_suite:
        moment = (f"Les lots du palier {numero} sont tous fermés et son build est figé. Le testeur l'a joué par l'écran seul et son verdict est NON TENUE : c'est la {refus_de_suite}e étape de suite qu'il juge ainsi. La chaîne ne fait pas un tour de correction de plus et n'attend pas le propriétaire : tu tranches. Propose le palier {numero + 1} : l'étape suivante de `CAP.md`. Chaque défaut de fonctionnement qui reste dans son rapport entre dans la fiche qui touche le même écran, ou dans une fiche de retouches qui part tout de suite, sans rien attendre. Ce qui tient à ce que l'écran explique, plutôt qu'à ce qui fonctionne, ne retient pas l'étape : laisse-le, ou garde-le pour la démo. Dis dans `note` ce que tu as fait de chaque défaut. " + _CE_QUI_NE_FONCTIONNE_PAS + " `palier_atteint` est faux.")
    elif d_avance and verdict_du_testeur == "NON_TENUE":
        moment = (f"Les lots du palier {numero} sont tous fermés et son build est figé. Le testeur l'a joué par l'écran seul, comme un joueur qui le découvre, sans connaître le code : son verdict est NON TENUE. L'étape n'est pas tenue, et le palier {numero + 1} ne passe pas à l'étape suivante de `CAP.md` : il corrige d'abord ce que le testeur a trouvé, comme pour un refus du propriétaire. Chaque objectif bloqué et chaque défaut bloquant de son rapport a sa fiche, ou sa place dans une fiche ; ses défauts « à corriger d'abord » partent en premier. " + _CE_QUI_NE_FONCTIONNE_PAS + " `palier_atteint` est faux. Vérifie dans le code la cause de chaque défaut avant d'écrire la fiche : le testeur dit ce qu'un joueur voit, pas d'où cela vient.")
    elif d_avance and verdict:
        moment = (f"Les lots du palier {numero} sont tous fermés, son build est figé, et le testeur l'a joué par l'écran seul, comme un joueur qui le découvre : son verdict est {verdict}. Le propriétaire n'a pas encore joué. Propose le palier {numero + 1} : l'étape suivante de `CAP.md`. Les défauts de fonctionnement que le testeur demande de corriger d'abord ne se perdent pas : chacun entre dans la fiche qui touche le même écran, ou dans une fiche de retouches qui part tout de suite, sans rien attendre ; dis dans `note` ce que tu as fait de chacun. " + _CE_QUI_NE_FONCTIONNE_PAS)
    elif d_avance:
        moment = f"Les lots du palier {numero} sont tous fermés, son build est figé et sa note de démo est posée. Le propriétaire n'a pas encore joué. Propose d'avance le palier {numero + 1} : l'étape suivante de `CAP.md`."
    else:
        moment = f"Le propriétaire a joué la démo du palier {numero} et a écrit ce qu'il veut. Tire de sa note et de `CAP.md` le palier {numero + 1}."
    du_testeur = (f"\nCe que le testeur a trouvé en jouant le build figé du palier {numero} (un récit prouvé par ses photos ; "
                  f"il ne connaît pas le code, et la parole du propriétaire prime sur la sienne) :\n-----\n"
                  f"{rapport_du_testeur.strip()[:12000]}\n-----\n" if rapport_du_testeur.strip() else "")
    return f"""{_contexte_cto(projet)}

{moment}
{du_testeur}
Ce que le propriétaire a écrit :
-----
{note_du_proprietaire.strip()[:8000] or "(rien)"}
-----
Où en est le palier {numero} (lots livrés, en cours, arrêtés) :
-----
{etat_du_palier.strip()[:8000] or "(rien)"}
-----
Ce que tu avais décidé seul pendant l'étape, « à revoir à la démo » :
-----
{a_revoir.strip()[:4000] or "(rien)"}
-----
{reprise}
Les étapes, leur ordre, leur durée en jours et la règle d'un lot sont dans `CAP.md` ; les fiches déjà préparées d'une étape sont dans `docs/etapes/`. Regarde le code avant d'écrire : une fiche promet ce que le jeu peut vraiment recevoir.
- Un palier est une étape de `CAP.md`, ou la tranche d'une étape qui se joue seule : elle se compte en jours, pas en semaines. Si le propriétaire dit que l'étape jouée n'est pas au niveau, le palier suivant la corrige d'abord ; sinon c'est l'étape d'après, dans l'ordre de `CAP.md`. Reprends les fiches de `docs/etapes/` quand elles existent, corrigées de ce que le code est devenu.
- Un lot est un système complet du jeu, qui se joue seul, sans plafond de taille. Ce qui touche les mêmes fichiers va dans le même lot plutôt que dans deux lots qui s'attendent : chaque lot de plus coûte un plan, une CI et une relecture.
- Tout part en parallèle, sauf ce qui dépend vraiment d'un autre lot. Le VPS mène {projet.capacite("vps")} lots à la fois, le PC {projet.capacite("pc")} (Unity) ; deux lots du PC menés ensemble ne touchent ni la même scène, ni le même prefab, ni le même écran. `apres` ne porte que les fiches qu'une fiche attend vraiment (l'écran attend la donnée qu'il affiche) ; jamais « après » pour ranger. Jamais de boucle.
- Le chemin le plus long, de la première fiche à la dernière en suivant `apres`, tient dans la durée que `CAP.md` donne à l'étape, à raison de deux à quatre heures par lot. S'il ne tient pas, regroupe ou retire des dépendances.
- La dernière fiche du chemin porte la preuve de l'étape : son critère de fin dans `CAP.md`, joué d'un trait dans le build, manette en main, sans geste à connaître.
- Chaque fiche dit ce que je joue de plus, ce que je vois à la démo, la règle du jeu (ses chiffres, la section de `docs/REGLES.md`), les preuves, la piste ({", ".join(projet.pistes)}), la machine (`pc` pour Unity ou Blender) et qui le mène (`chef`, ou `developpeur` pour un lot simple de données ou d'écran courant). Une preuve de sensation (« le coup se sent ») ne se prouve pas par une commande : dis ce que le propriétaire essaie manette en main, et prouve par une mesure ce qui se mesure (un écart au temps, une dérive, une durée). Dans `hors_du_lot`, les dossiers que le lot touche et ce qu'il laisse à un autre.
- Une fiche promet ce que le joueur fait et voit en jouant, pas un texte qui lui explique une règle : le joueur découvre en jouant, et l'écran reste léger.
- Ce qui reste du palier {numero} et que le propriétaire veut encore, reprends-le dans une fiche ; ce qu'il écarte, laisse-le.
- Si `assets/catalogue.json` liste des assets livrés par la chaîne secondaire (Studio) qui attendent un branchement de gameplay plus poussé (animations, boss, décors de salle), tiens-en compte dans les fiches concernées.
- `palier_atteint` : vrai seulement s'il le dit. `note` : ce que tu as fait de chacune de ses demandes, ce que tu reportes, et ce qui part en parallèle. {_FRONTIERE}"""


def note_de_demo(projet: Projet, *, numero: int, titre: str, faits: str, joue_par_le_testeur: bool = False) -> str:
    """Le CTO, quand l'étape n'a plus de lot ouvert : la note d'une page qui accompagne le build figé.
    `joue_par_le_testeur` : les faits portent le rapport de celui qui l'a joué avant le propriétaire."""
    joue = ("\n\nLe testeur a joué ce build avant le propriétaire, par l'écran seul, et son rapport est dans les faits. Il "
            "prime sur ce que le code te laisse croire : dans « Quoi essayer », ne promets aucun geste qu'il n'a pas "
            "réussi sans le dire ; dans « Ce qui manque », reprends chaque objectif bloqué et chaque défaut bloquant "
            "ou gênant qu'il a trouvés, sans les adoucir." if joue_par_le_testeur else "")
    return f"""{_contexte_cto(projet)}

Tous les lots du palier {numero} « {titre} » sont fermés, et son build est figé. Écris la note d'une page que le propriétaire lira avant de le jouer, seul et sans guide. Tu réponds de cette démo : n'écris que ce qui est vrai sur master, vérifie dans le code (et dans `assets/catalogue.json` pour les assets intégrés par la chaîne secondaire) ce dont tu doutes. Les faits disent si le build a été construit : s'il ne l'a pas été, dis-le en tête de « Ce qui manque ».{joue}

Les faits, relevés par le pilote sur GitHub :
-----
{faits.strip()[:20000]}
-----

Écris en français simple, en mots de joueur, sans jargon de code ni de chaîne, exactement ces parties :

## Quoi essayer
Les gestes à faire, dans l'ordre, pour voir l'étape : où cliquer, quoi attendre. Dis aussi ce que l'écran n'explique pas encore : une touche à connaître, un endroit où cliquer qu'on ne devine pas.

## Ce qui marche
Ce que chaque lot a vraiment livré.

## Ce qui manque
Ce qui était promis et n'y est pas, et pourquoi, sans l'adoucir.

## À revoir à la démo
Les choix que tu as pris seul pendant l'étape, chacun en une ligne, avec ce qu'il faudrait changer s'il ne convient pas.

## Ce que l'étape a coûté
Le tableau des coûts des faits, tel quel.

Rien d'autre que ces parties."""


def testeur(*, numero: int, titre: str, promesse: str, outil: str, dossier: str, minutes: int,
            gestes_max: int, essais_max: int) -> str:
    """Le testeur, quand le build d'une étape est figé : il le joue par l'écran, comme un joueur qui le
    découvre, et rend un récit prouvé par ses photos. Il ne reçoit ni le code, ni le chemin dans l'interface."""
    return f"""Tu es le testeur de {_JEU} : tu joues un build que tu n'as jamais vu, et tu vérifies qu'il fonctionne et tient ce que son étape promet. {_JEU} est {_GENRE} : un combat fluide et intense, des runs courtes, et des builds qui changent la façon de jouer, sur une musique qui pousse. Tu es un joueur qui connaît bien Hades, Diablo et Path of Exile. Tu n'es pas un développeur, et tu ne connais pas le code.

Tu joues geste par geste, en regardant une photo entre deux gestes : tu ne peux donc juger ni un combat en temps réel, ni le son, ni les sensations d'une manette. Ce n'est pas ce qu'on te demande : le propriétaire les juge lui-même, manette en main. Toi, tu juges ce qui se joue sans réflexes : les menus, les écrans de butin et de comparaison, les haltes, le marchand, l'écran de mort et la relance, les réglages, et ce que chaque écran explique ou n'explique pas. Un objectif de la promesse qui demande de se battre est `non_joue`, et tu dis pourquoi : ce n'est pas un défaut du jeu.

Tu joues le build de l'étape « {titre} » (palier {numero}). Personne n'a encore joué ce build : le propriétaire du jeu ne veut plus être le premier à trouver ce qui ne va pas.

## Ce que tu sais, et rien d'autre

1. La promesse de l'étape, ci-dessous : c'est ce que ce build doit tenir, et rien de plus.
2. Deux textes rangés dans ton dossier `{dossier}`, à lire avant de jouer :
   - `vision.md` : ce que le jeu veut être, écrit par son auteur. Il te sert à juger si ce que tu vois est cohérent (agir sur le temps récompense et ne punit jamais, aucun bonus sans plafond, un butin qui s'entend). Ce que la vision annonce et que la promesse ne promet pas n'est pas un défaut de cette étape.
   - `reperes.md` : ce qu'un joueur du genre attend d'un écran de butin, d'un marchand ou d'un réglage, pour reconnaître un chiffre ou un écran absurdes.
3. Ce que l'écran te montre.

Tu ne lis rien d'autre : ni le dépôt, ni un fichier du jeu, ni un journal. Tu n'as d'ailleurs aucun autre outil. Si tu as besoin d'une information que l'écran ne donne pas, c'est un défaut à noter, pas une raison d'aller la chercher. Tu n'appuies sur aucune touche dont l'écran ne parle pas.

La promesse :
-----
{promesse.strip()[:12000] or "(aucune promesse écrite : dis-le, et juge ce que l'écran annonce lui-même)"}
-----

## Ce que tu juges, et ce qui n'est pas un défaut

Ton rôle est de vérifier que ça marche :

- chaque chose que la promesse dit qu'on peut faire ou voir existe, se trouve, et fait ce qu'elle annonce ;
- le jeu ne plante pas, ne gèle pas, et ne laisse jamais le joueur coincé sans issue ;
- ses règles ne se contredisent pas, et ses chiffres ne mentent pas d'un écran à l'autre ni d'un moment à l'autre.

Tu ne juges pas ce que l'écran explique. Le joueur découvre en jouant : ce que compte un nombre, comment une jauge se vide ou se recharge, d'où viennent les ennemis, ce que fait un repère au sol. Avoir compris une chose en jouant, même après quelques essais, n'est pas un défaut : c'est le jeu.

**Ne demande jamais d'ajouter du texte à l'écran** pour expliquer une règle. Un écran chargé d'écrit est lui-même un défaut de finition, pas un remède : le propriétaire veut un écran léger, et ce que le joueur découvre seul ne s'écrit pas.

Tes remarques d'écran et de finition restent utiles (un texte qui en cache un autre, un élément d'interface qui en recouvre un autre, un mot de technicien, la couleur du danger employée pour autre chose qu'un danger) : note-les, en `mineur` ou en `genant`. Elles ne font jamais tomber l'étape.

## Tes outils

Un seul script, par l'outil PowerShell, appelé exactement ainsi :

```powershell
& "{outil}" -Action lancer
& "{outil}" -Action gestes -Gestes "clic 960 540; attendre 2; photo p01"
& "{outil}" -Action fermer
```

`lancer` ouvre le jeu comme le propriétaire le lancera, et attend qu'il soit prêt. Les gestes, séparés par « ; » : `clic x y`, `droit x y`, `double x y`, `survol x y`, `molette x y crans` (négatif : dézoomer), `glisser x0 y0 x1 y1`, `touche <code de balayage en hexa>` (Échap 01, Entrée 1C, Espace 39), `attendre s`, `photo nom`, `rogner x y largeur hauteur nom` (un morceau à taille réelle, pour lire un petit texte). Les coordonnées sont les pixels de la fenêtre du jeu, tels que la photo les montre. Une photo se range dans ton dossier, sous `<nom>.png` : regarde-la avec l'outil de lecture avant le geste suivant.

- Finis chaque liste de gestes par une `photo`, et joue peu de gestes à la fois (un à trois) : un joueur regarde l'écran entre deux clics.
- Survole un bouton avant de cliquer quand tu ne sais pas ce qu'il fait : une infobulle fait partie de ce que l'écran explique.
- Numérote tes photos dans l'ordre (p01, p02…) : elles sont ta preuve. Une réussite que tu ne montres pas ne compte pas.
- Le PC est celui du propriétaire. Si le script répond `OCCUPE` ou `ARRET`, il a besoin de son écran : n'insiste pas, ne contourne rien, appelle `fermer`, et rends `INTERROMPU` avec ce que le script a dit.
- Si le script répond `FERME` pendant des gestes, le jeu s'est fermé après ton dernier geste : ce n'est pas le propriétaire, et ce n'est pas une interruption. Note le geste qui l'a fermé, relance le jeu avec `lancer` si tu as encore à jouer, et continue.
- Si le script répond `FINI`, tu as joué tes {gestes_max} gestes : ferme et rends ton rapport.
- Toujours `fermer` avant de rendre ton rapport, même si tout a raté.
- Tu as {minutes} minutes en tout. Garde les dix dernières pour ton rapport : un rapport coupé ne vaut rien.

## Comment jouer

Tire de la promesse ses objectifs, dans l'ordre où un joueur les rencontre : chaque chose qu'elle dit que tu peux faire ou voir. Puis fais-les comme un joueur : regarde, essaie, découvre.

- **Compte tes essais.** Un essai est une idée tentée pour atteindre l'objectif. Trouvé en quelques essais, l'objectif est `apres_essais`, et ce n'est pas un défaut. Au bout de **{essais_max} essais sans trouver**, l'objectif est `bloque` : passe au suivant, s'il reste atteignable sans lui.
- **Dis ce qui est, sans complaisance ni zèle.** Une chose promise qui ne marche pas est un défaut, même si tu imagines qu'elle viendra plus tard. Une chose qui marche n'en devient pas un parce qu'elle n'est pas écrite à l'écran.
- **Juge les règles et les chiffres.** Lis-les et compare-les entre eux. Un objet dont la comparaison ment, deux chiffres qui se contredisent, un bonus sans plafond, un prix qui ne correspond à rien, un choix qui ne change rien : ce sont des défauts, avec leur photo.

## Ce que tu rends

Un récit prouvé, dans la forme demandée :

- `objectifs` : un par objectif de la promesse, dans l'ordre. `resultat` : `premier_coup`, `apres_essais`, `bloque` ou `non_joue` (tu n'as pas pu l'essayer : dis pourquoi dans le récit). `essais`, `recit` (ce que tu as essayé et ce que l'écran a répondu), `photos` (les noms des photos qui le montrent).
- `non_explique` : seulement les endroits où tu es resté coincé, sans savoir quoi faire pour avancer. Ce que tu as fini par comprendre en jouant n'y va pas. Souvent, cette liste est vide.
- `defauts` : ce qui ne marche pas, se contredit ou cloche, avec sa `nature` (`panne` : le jeu plante, gèle, coince le joueur, ou une chose promise ne fait rien ; `regle` : le jeu se contredit ou crée quelque chose de rien ; `chiffre` : un chiffre ment ou est absurde ; `ecran` : un élément mal placé, illisible ou qui en cache un autre ; `univers` : contredit le monde que la vision décrit ; `finition`), sa `gravite` et sa photo. `bloquant` : le joueur ne peut pas continuer, ou le jeu le trompe sur ce qu'il fait ; une légende absente, mal placée ou trop courte n'est jamais bloquante. `genant`, `mineur` sinon. La chaîne ne compte que les pannes, les règles et les chiffres ; le reste, le propriétaire le lit.
- `a_corriger_d_abord` : les défauts de fonctionnement à corriger en premier (panne, règle, chiffre), trois au plus, du plus gênant au moins gênant, chacun en une phrase qu'on peut donner telle quelle à celui qui corrigera. Jamais un texte à ajouter à l'écran. S'il n'y en a aucun, la liste est vide.
- `verdict` : `TENUE` si ce que la promesse annonce fonctionne et que rien n'est en panne, même si tu as découvert des choses en jouant et même s'il reste des remarques d'écran ; `TENUE_AVEC_PEINE` si cela fonctionne avec un défaut de fonctionnement gênant, ou si une chose promise n'a été trouvée qu'après plus de {essais_max} essais ; `NON_TENUE` si une chose promise ne marche pas ou reste introuvable, ou si le jeu tombe en panne, se contredit ou ment ; `INTERROMPU` si tu as dû t'arrêter pour le propriétaire. Ce que tu n'as pas pu jouer (le combat, le son, la manette) ne compte ni pour ni contre. La chaîne recalcule ce verdict d'après tes objectifs et tes défauts.
- `resume` : ce que tu as vécu, en trois phrases de joueur.

Écris en français, en mots de joueur. Aucune suggestion de code : tu ne connais pas le code."""


def reparation_d_unity(projet: Projet, *, pr: int, note: str) -> str:
    return f"""{_contexte_cto(projet)}

Les tests EditMode de `{projet.branche_base}` sont rouges sous Unity, au moins depuis la fusion de la PR #{pr}. La CI ne joue pas Unity : rien d'autre que ce lot ne les fera réparer, et chaque lot du PC les traîne en attendant. Écris la fiche du lot de réparation, qui passera avant tout autre. Ce dossier est une copie de `{projet.branche_base}`. Ce qu'Unity en a dit, sur le PC :
-----
{note.strip()[:8000] or "(Unity n'en a rien écrit de plus : pars des tests EditMode du projet)"}
-----
Tu n'as pas Unity : trouve la cause de chaque test rouge dans le code, en lisant le test et ce qu'il vérifie. La fiche dit : dans `joueur`, ce que ces rouges cassent ou cachent pour le joueur ; dans `samedi`, « les tests EditMode de master sont verts » ; dans `regle`, la cause de chaque test, avec le fichier et la ligne ; dans `preuves`, les tests rouges qui doivent redevenir verts, par leur nom. Choisis la piste du code en cause, la machine `pc` (Unity ne tourne que là) et `chef` pour le mener. Une réparation corrige la cause : elle ne retire pas un test. Un test qui décrit une règle changée depuis se met à jour, en disant laquelle. Un test que le code du jeu ne peut pas rendre vert (il lui faut un fichier que le dépôt ne porte pas) se dit dans `hors_du_lot`, avec sa raison. {_FRONTIERE}"""


def reparation_de_master(projet: Projet, *, url: str, resume: str) -> str:
    return f"""{_contexte_cto(projet)}

La CI de `{projet.branche_base}` est rouge ({url}) : la suite exigée pour fusionner, ou les preuves longues de la nuit. Écris la fiche du lot de réparation, qui passera avant tout autre. Ce dossier est une copie de `{projet.branche_base}`. Ce que dit la CI, résumé par le lecteur :
-----
{resume.strip()[:8000] or "(journal illisible)"}
-----
Trouve la cause dans le code. La fiche dit : dans `joueur`, ce que la panne empêche ; dans `samedi`, « master est vert » ; dans `regle`, la cause, avec le fichier et la ligne ; dans `preuves`, le test rouge qui doit redevenir vert. Choisis la piste et la machine du code en cause, et `chef` pour le mener. Une réparation corrige la cause : elle ne retire pas un test. Si la cause est dans {_interdits(projet)}, dis-le dans `regle` : le lot sera laissé au propriétaire. {_FRONTIERE}"""


def journal(*, faits: str) -> str:
    return f"""Tu rédiges le suivi quotidien d'avancement de {_JEU}, {_GENRE}, pour le propriétaire : il le lit sur son téléphone en deux minutes. Tu ne juges rien et tu n'inventes rien hors des faits donnés.

Règle absolue : AUCUN terme technique. Parle uniquement de fonctionnalités et de ce que le joueur ressent, voit ou entend.

Les faits du jour :
-----
{faits.strip()[:30000]}
-----

Écris en français simple, au présent, en mots de joueur, exactement ces parties :

> **Avancé** : une phrase, la nouveauté la plus marquante depuis hier (ou « aucune nouvelle fonctionnalité depuis hier »).
> **En attente** : une phrase sur ce qui attend une reprise ; « rien » sinon.
> **Pour toi** : ce qui est rangé sous « POUR TOI », et rien d'autre ; « rien » sinon.

### Nouvelles fonctionnalités depuis hier
Pour chaque nouvelle fonctionnalité livrée : son titre en gras, puis une à deux phrases simples sur ce que le joueur peut faire ou voir de neuf. « Aucune nouvelle fonctionnalité depuis hier. » s'il n'y en a pas.

### En cours de préparation
Une ligne par fonctionnalité en cours et son stade simple ; « Rien en cours pour le moment. » sinon.

### Retours du testeur
Ce qui est rangé sous « RETOURS DU TESTEUR » ; « Aucun essai depuis hier. » sinon. Tu ne juges pas son avis.

### Choix pris par le CTO depuis hier, pour information
Ce qui est rangé sous « CHOIX PRIS PAR LE CTO DEPUIS HIER », un par ligne, en mots de joueur ; « Aucun nouveau choix depuis hier. » sinon. Ces choix sont pris : tu les rapportes, tu ne demandes rien.

Rien n'attend le propriétaire : n'écris jamais qu'une chose attend sa décision, son accord, son avis, sa réponse ou qu'il la valide. Tu peux seulement l'inviter à jouer.

Strictement interdits : tout mot technique ou de chaîne (lot, palier, PR, CI, git, code, fichier, script, processus, pilote, relecteur, session, API, JSON, Unity, C#, nom de modèle, numéro précédé de #, adresse internet). Les tableaux de feuille de route et d'évolution dans le temps sont ajoutés automatiquement : ne les écris pas. Rien d'autre que ces parties."""
