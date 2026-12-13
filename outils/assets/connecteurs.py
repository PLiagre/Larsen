"""Connecteurs d'outils externes pour la chaîne secondaire d'assets.

Trois règles tiennent ici :
- les outils locaux (0 €) marchent sans abonnement tiers : Blender 5.2,
  synthèse Python, SuperCollider (`sclang`), ACE-Step 1.5 (MIT) ;
- les connecteurs cloud (Meshy, ElevenLabs) utilisent des abonnements
  plafonnés (crédits mensuels, jamais de dépassement libre), avec un devis ou
  un plafond vérifié avant toute exécution ;
- aucun secret n'entre dans git, dans un argv ni dans un journal : les jetons
  éventuels vivent dans `~/.atelier/*.token` (mode 600).
"""

from __future__ import annotations

from dataclasses import dataclass
from datetime import datetime, timedelta, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
from typing import Callable
import urllib.request

from .reglages import (LONGUEUR_MAX_CONSIGNE_MESHY, POSES_MESHY, RESOLUTIONS_MESHY, ReglagesAssets,
                       charger)

Executeur = Callable[[list[str], Path, dict[str, str], int], tuple[int, str, str]]

FICHIER_JETON_MESHY = Path(os.environ.get(
    "ATELIER_JETON_MESHY", str(Path.home() / ".atelier" / "meshy.token")))
FICHIER_JETON_ELEVENLABS = Path(os.environ.get(
    "ATELIER_JETON_ELEVENLABS", str(Path.home() / ".atelier" / "elevenlabs.token")))


class ConnecteurIndisponible(RuntimeError):
    """L'outil configuré manque ou n'est pas authentifié sur cette machine."""


class BudgetDepasse(RuntimeError):
    """L'opération demandée dépasse le plafond de crédits configuré."""


@dataclass(frozen=True)
class ResultatGeneration:
    fichiers: tuple[Path, ...]
    outil: str
    forfait: str
    licence: str
    ia_generative: bool
    credits_estimes: int = 0
    note: str = ""
    # L'identifiant de la tâche chez l'outil, quand il en rend un.
    tache: str = ""
    # Les crédits réellement partis ; -1 quand ils n'ont pas été mesurés.
    credits_depenses: int = -1


def _executer_cmd(argv: list[str], cwd: Path, env: dict[str, str], delai: int) -> tuple[int, str, str]:
    try:
        fini = subprocess.run(argv, cwd=cwd, env=env, capture_output=True, text=True,
                              encoding="utf-8", errors="replace", timeout=delai)
        return fini.returncode, fini.stdout, fini.stderr
    except FileNotFoundError:
        return 127, "", f"binaire introuvable : {argv[0]}"
    except subprocess.TimeoutExpired:
        return 124, "", f"délai dépassé après {delai} s"


def _maintenant() -> datetime:
    return datetime.now(timezone.utc)


def _lire_jeton(chemin: Path) -> str:
    if not chemin.is_file():
        return ""
    return chemin.read_text(encoding="utf-8").strip()


# --------------------------------------------------------------- Meshy (CLI)
# Le CLI officiel (`npm install -g meshy-cli`) rend un seul document JSON par
# commande (`--format json`) : `ok`, `result`, `error`. Ses codes de sortie
# disent qui doit agir. Ceux-ci disent que l'outil, le compte ou le réseau
# manque : l'asset attend, sans essai compté.
_MESHY_INDISPONIBLE = {
    2: "le CLI Meshy refuse ses options : sa version a changé ce que la chaîne lui envoie",
    3: "connexion Meshy absente ou expirée : `meshy auth login` dans la session du PC",
    5: "Meshy ne trouve pas la tâche demandée",
    6: "Meshy limite le débit (429)",
    7: "Meshy est injoignable (réseau)",
    8: "la tâche Meshy n'a pas fini dans le délai ; elle continue chez Meshy",
    9: "crédits Meshy épuisés, ou forfait sans accès à l'API (402)",
    10: "Meshy n'a pas dit si la tâche est créée : elle n'est pas relancée à l'aveugle",
    124: "le CLI Meshy a dépassé son délai",
    127: "meshy CLI introuvable (`npm install -g meshy-cli` puis `meshy auth login`)",
}
# Ceux-ci disent que la demande elle-même est refusée : la recette se corrige.
_MESHY_REFUS = {
    1: "la tâche Meshy a échoué ou a été annulée",
    4: "Meshy a refusé la demande (400/422)",
}


class GenerationRefusee(RuntimeError):
    """Meshy a refusé ou raté ce que la recette demande : la recette se corrige."""


def _enveloppe_meshy(sortie: str) -> dict:
    try:
        doc = json.loads(sortie.strip() or "{}")
    except json.JSONDecodeError:
        return {}
    return doc if isinstance(doc, dict) else {}


def _detail_meshy(enveloppe: dict, out: str, err: str) -> str:
    erreur = enveloppe.get("error")
    if isinstance(erreur, dict):
        morceaux = [str(erreur.get(k)) for k in ("code", "message", "hint") if erreur.get(k)]
        if morceaux:
            return " — ".join(morceaux)[:300]
    return (err or out).strip()[-300:]


def binaire_meshy() -> list[str]:
    """La commande qui lance le CLI Meshy sans passer par un shell. Sous
    Windows, npm n'installe qu'un script `meshy.cmd` : `cmd.exe` relirait le
    texte d'une recette (`&`, `|`, `%`) comme des commandes. On lance donc le
    binaire natif que le paquet embarque (ou `MESHY_BIN`), jamais le script."""
    pose = os.environ.get("MESHY_BIN", "").strip()
    if pose:
        return [pose]
    trouve = shutil.which("meshy")
    if not trouve:
        return ["meshy"]
    if Path(trouve).suffix.lower() not in (".cmd", ".bat"):
        return [trouve]
    racine = Path(trouve).parent / "node_modules"
    for motif in ("meshy-cli/node_modules/@meshy-ai/cli-*/bin/meshy.exe", "@meshy-ai/cli-*/bin/meshy.exe"):
        natifs = sorted(racine.glob(motif))
        if natifs:
            return [str(natifs[0])]
    raise ConnecteurIndisponible(f"le CLI Meshy n'est trouvé que par son script {Path(trouve).name} : "
                                 "poser MESHY_BIN vers son meshy.exe (jamais de texte de recette à travers cmd.exe)")


def appeler_meshy(args: list[str], *, executeur: Executeur = _executer_cmd, env: dict[str, str] | None = None,
                  cwd: Path | None = None, delai: int = 120, reglages: ReglagesAssets | None = None) -> dict:
    """Lance une commande du CLI Meshy et rend son `result`. Lève
    `ConnecteurIndisponible` quand l'outil ou le compte manque,
    `GenerationRefusee` quand la demande est refusée ou que la tâche échoue.
    Une création dont Meshy n'a pas dit si elle est partie (code 10) se
    réconcilie d'abord (`reconcilier_operation_meshy`), puis se rejoue une
    fois sous le même `--operation-id` : elle rend la tâche retrouvée, ou
    repart si Meshy n'en avait créé aucune. Tant que ce n'est pas sûr, elle
    lève `OperationMeshyEnSuspens` sans rien recréer."""
    argv = [*binaire_meshy(), *args, "--format", "json", "--no-update-check"]
    cwd = Path(cwd or Path.cwd())
    env = env if env is not None else dict(os.environ)
    code, out, err = executeur(argv, cwd, env, delai)
    if code == 10 and "--operation-id" in args[:-1]:
        reconcilier_operation_meshy(args[args.index("--operation-id") + 1], reglages=reglages,
                                    executeur=executeur, env=env, cwd=cwd)
        code, out, err = executeur(argv, cwd, env, delai)
    return _lire_reponse_meshy(code, out, err)


def _lire_reponse_meshy(code: int, out: str, err: str) -> dict:
    enveloppe = _enveloppe_meshy(out)
    if code == 0 and enveloppe.get("ok") is True:
        resultat = enveloppe.get("result")
        return resultat if isinstance(resultat, dict) else {}
    detail = _detail_meshy(enveloppe, out, err)
    if code in _MESHY_REFUS:
        raise GenerationRefusee(f"{_MESHY_REFUS[code]} : {detail}")
    raison = _MESHY_INDISPONIBLE.get(code, f"meshy a rendu le code {code}")
    raise ConnecteurIndisponible(f"{raison} : {detail}")


# ------------------------------------------- Meshy : une création en suspens
# Le CLI note chaque création dans son journal avant de l'envoyer. Quand le
# passage qui l'envoyait est coupé, le journal la garde `started`, sans tâche,
# même si Meshy l'a créée : chaque rejeu du même `--operation-id` rend alors le
# code 10. La chaîne la tranche comme `meshy operations resolve --help` le
# demande, d'après la liste des tâches du compte.

# Le type de tâche qu'une création fait naître, tel que `meshy tasks list` le nomme.
_TYPE_DE_TACHE_MESHY = {"text-to-3d.create": "text-to-3d", "rigging.create": "rig", "animations.create": "animate"}
# Les états du journal où l'issue d'une création reste inconnue.
_ETATS_EN_SUSPENS = ("started", "unknown")
# `meshy tasks list` rend au plus 100 tâches par page, et 255 pages.
_TAILLE_PAGE_MESHY = 100
_PAGES_MAX_MESHY = 255


class OperationMeshyEnSuspens(ConnecteurIndisponible):
    """Meshy n'a pas dit si une création est partie, et la chaîne ne peut pas
    encore trancher : l'asset attend, rien n'est écrit ni recréé. Son message
    dit pourquoi ; `alerte` dit que l'attente a passé le seuil où le
    propriétaire doit la voir, ou que sa durée ne se mesure pas."""

    def __init__(self, message: str, *, operation: str, depuis_s: float, alerte: bool):
        super().__init__(message)
        self.operation = operation
        self.depuis_s = depuis_s
        self.alerte = alerte


def _instant_iso(valeur) -> datetime | None:
    if not isinstance(valeur, str) or not valeur.strip():
        return None
    try:
        quand = datetime.fromisoformat(valeur.strip().replace("Z", "+00:00"))
    except ValueError:
        return None
    return quand if quand.tzinfo else quand.replace(tzinfo=timezone.utc)


def _instant_ms(valeur) -> datetime | None:
    """Une date de `meshy tasks list` : des millisecondes depuis l'époque Unix."""
    if isinstance(valeur, bool) or not isinstance(valeur, (int, float)) or valeur <= 0:
        return None
    return datetime.fromtimestamp(valeur / 1000, tz=timezone.utc)


def _duree(secondes: float) -> str:
    minutes = max(0, int(secondes // 60))
    return f"{minutes} min" if minutes < 60 else f"{minutes // 60} h {minutes % 60:02d}"


def _taches_autour(debut: datetime, ecart: timedelta, appel: Callable[[list[str]], dict]) -> tuple[list[dict], bool]:
    """Les tâches du compte créées à moins de `ecart` de `debut`, lues page
    après page, la plus récente d'abord, jusqu'à passer `debut - ecart`. Rend
    aussi vrai quand la lecture est allée jusque-là : sinon, une absence ne
    prouve rien. Une tâche sans date lisible arrête tout."""
    trouvees: list[dict] = []
    for page in range(1, _PAGES_MAX_MESHY + 1):
        res = appel(["tasks", "list", "--page-size", str(_TAILLE_PAGE_MESHY), "--page-num", str(page),
                     "--sort-by", "-created_at"])
        donnees = res.get("data")
        if not isinstance(donnees, list):
            raise ConnecteurIndisponible(f"`meshy tasks list` n'a pas rendu de liste à la page {page}")
        plus_ancienne = None
        for tache in donnees:
            quand = _instant_ms(tache.get("created_at")) if isinstance(tache, dict) else None
            if quand is None:
                raise ConnecteurIndisponible(f"une tâche de la page {page} n'a pas de date de création lisible")
            plus_ancienne = quand if plus_ancienne is None else min(plus_ancienne, quand)
            if abs(quand - debut) <= ecart:
                trouvees.append(tache)
        if res.get("has_more") is not True or (plus_ancienne is not None and plus_ancienne < debut - ecart):
            return trouvees, True
    return trouvees, False


def reconcilier_operation_meshy(operation: str, *, reglages: ReglagesAssets | None = None,
                                executeur: Executeur = _executer_cmd, env: dict[str, str] | None = None,
                                cwd: Path | None = None, maintenant: Callable[[], datetime] | None = None) -> str:
    """Tranche la création `operation`, dont Meshy n'a pas dit si elle est
    partie, et rend ce qui a été écrit au journal du CLI : `--task-id <tâche>`
    quand une seule tâche lui revient, `--not-created` quand, passé
    `[meshy].reconcilier_absente_apres_min`, la liste relue jusqu'à son début
    n'en montre aucune. Les lectures et la résolution passent par
    l'identifiant de la création (`env`). Dans tout autre cas, lève
    `OperationMeshyEnSuspens` sans rien écrire : la création ne se rejoue pas."""
    m = (reglages or charger()).meshy
    instant = (maintenant or _maintenant)()
    depuis = -1.0
    ressource = "?"

    def appel(args: list[str]) -> dict:
        return appeler_meshy(args, executeur=executeur, env=env, cwd=cwd)

    def suspendre(raison: str) -> OperationMeshyEnSuspens:
        alerte = depuis < 0 or depuis >= m.reconcilier_alerte_apres_h * 3600
        duree = f"depuis {_duree(depuis)}" if depuis >= 0 else "depuis un temps qui ne se mesure pas"
        if not alerte:
            texte = (f"création Meshy `{operation}` ({ressource}) en suspens {duree} : {raison}. "
                     "L'asset attend, sans rien recréer.")
        else:
            texte = (f"🚨 création Meshy `{operation}` ({ressource}) en suspens {duree} "
                     f"(seuil {m.reconcilier_alerte_apres_h} h) : {raison}. Pour trancher à la main, avec le "
                     f"compte du PC : `meshy operations show {operation}`, puis "
                     f"`meshy operations resolve {operation} --task-id <tâche>` si Meshy l'a créée, "
                     "`--not-created` sinon.")
        return OperationMeshyEnSuspens(texte, operation=operation, depuis_s=depuis, alerte=alerte)

    try:
        op = appel(["operations", "show", operation]).get("operation")
    except (ConnecteurIndisponible, GenerationRefusee) as e:
        raise suspendre(f"son journal ne se lit pas ({e})") from e
    if not isinstance(op, dict):
        raise suspendre("le journal du CLI ne la connaît pas")
    ressource = str(op.get("resource") or "?")
    debut = _instant_iso(op.get("started_at"))
    if debut is not None:
        depuis = (instant - debut).total_seconds()
    if op.get("state") not in _ETATS_EN_SUSPENS:
        raise suspendre(f"son journal la dit `{op.get('state')}` : rien à réconcilier")
    genre = _TYPE_DE_TACHE_MESHY.get(ressource)
    if genre is None:
        raise suspendre(f"aucun type de tâche connu pour `{ressource}`")
    if debut is None:
        raise suspendre("son journal n'a pas de début lisible")
    ecart = m.reconcilier_ecart_s
    try:
        portees = {str(o["task_id"]) for o in appel(["operations", "list"]).get("operations") or []
                   if isinstance(o, dict) and o.get("task_id") and o.get("operation_id") != operation}
        autour, complete = _taches_autour(debut, timedelta(seconds=ecart), appel)
    except (ConnecteurIndisponible, GenerationRefusee) as e:
        raise suspendre(f"la liste des tâches ne se lit pas ({e})") from e
    # Une tâche créée pendant la lecture décale les pages : la même peut s'y lire deux fois.
    possibles = list(dict.fromkeys(str(t["id"]) for t in autour
                                   if t.get("type") == genre and t.get("id") and str(t["id"]) not in portees))
    if len(possibles) > 1:
        raise suspendre(f"{len(possibles)} tâches `{genre}` créées à moins de {ecart} s de son début, qu'aucune autre "
                        f"opération ne porte ({', '.join(possibles)}) : la chaîne ne choisit pas")
    if possibles:
        resolution = ["--task-id", possibles[0]]
    elif not complete:
        raise suspendre(f"la liste des tâches ne se relit pas jusqu'à son début en {_PAGES_MAX_MESHY} pages")
    elif depuis < m.reconcilier_absente_apres_min * 60:
        raise suspendre(f"aucune tâche `{genre}` autour de son début, mais trop tôt pour conclure : Meshy peut "
                        f"encore la créer ({_duree(depuis)} sur {m.reconcilier_absente_apres_min} min)")
    else:
        resolution = ["--not-created"]
    try:
        appel(["operations", "resolve", operation, *resolution])
    except (ConnecteurIndisponible, GenerationRefusee) as e:
        raise suspendre(f"`meshy operations resolve {' '.join(resolution)}` est refusé ({e})") from e
    return " ".join(resolution)


def _env_meshy(fichier_jeton: Path) -> dict[str, str]:
    """L'environnement d'un appel Meshy : la clé de `~/.atelier/meshy.token`
    si elle existe, sinon la connexion que `meshy auth login` a rangée."""
    env = dict(os.environ)
    jeton = _lire_jeton(fichier_jeton)
    if jeton:
        env["MESHY_API_KEY"] = jeton
    return env


def solde_meshy(*, executeur: Executeur = _executer_cmd, env: dict[str, str] | None = None,
                cwd: Path | None = None) -> int:
    """Les crédits restants du compte Meshy (`meshy balance get`)."""
    res = appeler_meshy(["balance", "get"], executeur=executeur, env=env, cwd=cwd)
    solde = res.get("balance")
    if isinstance(solde, bool) or not isinstance(solde, int):
        raise ConnecteurIndisponible(f"Meshy n'a pas rendu de solde lisible : {res!r}"[:300])
    return solde


def _id_tache(resultat: dict) -> str:
    tache = resultat.get("task")
    if isinstance(tache, dict) and tache.get("id"):
        return str(tache["id"])
    if resultat.get("task_id"):
        return str(resultat["task_id"])
    soumission = resultat.get("submission")
    if isinstance(soumission, dict) and soumission.get("task_id"):
        return str(soumission["task_id"])
    return ""


def _credits_de_la_tache(resultat: dict) -> int:
    """Les crédits que Meshy dit avoir pris pour cette tâche
    (`task.consumed_credits`) ; -1 quand il ne le dit pas."""
    tache = resultat.get("task")
    credits = tache.get("consumed_credits") if isinstance(tache, dict) else None
    return credits if isinstance(credits, int) and not isinstance(credits, bool) and credits >= 0 else -1


def _id_operation(*morceaux: str) -> str:
    """Un identifiant d'opération que le CLI accepte (lettres, chiffres, « . »,
    « _ », « - ») : la même demande rejouée rend la tâche déjà créée."""
    brut = "-".join(("larsen", *morceaux))
    return "".join(c if c.isascii() and (c.isalnum() or c in "._-") else "-" for c in brut)[:120]


def _empreinte(demande: dict) -> str:
    return hashlib.sha256(json.dumps(demande, sort_keys=True, ensure_ascii=False).encode("utf-8")).hexdigest()[:16]


def _ranger_les_anciens(dossier: Path, base: str, garde: str) -> None:
    """Retire les fichiers bruts des demandes précédentes de `base` : seuls
    restent ceux de la demande `garde`. Le CLI n'écrit jamais par-dessus les
    fichiers d'une autre tâche ; chaque demande a donc les siens."""
    for f in dossier.glob(f"{base}-*"):
        reste = f.name[len(base) + 1:]
        empreinte = reste[:16]
        if len(empreinte) == 16 and all(c in "0123456789abcdef" for c in empreinte) and empreinte != garde:
            f.unlink(missing_ok=True)


def _lire_memoire(chemin: Path) -> dict:
    try:
        doc = json.loads(chemin.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError):
        return {}
    return doc if isinstance(doc, dict) else {}


def devis_meshy(reglages: ReglagesAssets, *, resolution: str | None = None, squelette: bool = False,
                gestes: int = 0) -> int:
    """Le coût en crédits d'un asset Meshy, tiré de la grille de prix de
    `[meshy]` : le modèle texturé, puis le squelette et chaque geste."""
    m = reglages.meshy
    total = m.prix_modele_texture + (m.prix_supplement_8k if (resolution or m.resolution_texture) == "8k" else 0)
    if squelette:
        total += m.prix_squelette + m.prix_geste * max(0, gestes)
    return total


def demande_modele_meshy(prompt: str, *, classe: str, budget_triangles: int, reglages: ReglagesAssets,
                         consigne_texture: str = "", resolution: str | None = None,
                         pose: str | None = None) -> dict:
    """Le corps de la tâche Text to 3D que la chaîne envoie : le modèle le
    plus fin, remaillé sous le budget de la classe, peint dans le style de
    `[meshy].style_texture`. Lève `GenerationRefusee` sur un texte trop long."""
    m = reglages.meshy
    description = (prompt or "").strip()
    if not description:
        raise GenerationRefusee("prompt vide : Meshy ne génère rien sans description")
    prompt = f"{m.style_modele} {description}"
    texture = " ".join(t for t in (m.style_texture, (consigne_texture or "").strip()) if t)
    for nom, texte in (("prompt (style compris)", prompt), ("consigne de texture (style compris)", texture)):
        if len(texte) > LONGUEUR_MAX_CONSIGNE_MESHY:
            raise GenerationRefusee(f"{nom} de {len(texte)} caractères : Meshy n'en reçoit que "
                                    f"{LONGUEUR_MAX_CONSIGNE_MESHY}")
    resolution = resolution or m.resolution_texture
    if resolution not in RESOLUTIONS_MESHY:
        raise GenerationRefusee(f"résolution de texture {resolution!r} inconnue de Meshy ({', '.join(RESOLUTIONS_MESHY)})")
    if pose is None and classe in m.classes_personnages:
        pose = m.pose_personnages
    if pose is not None and pose not in POSES_MESHY:
        raise GenerationRefusee(f"pose {pose!r} inconnue de Meshy ({', '.join(POSES_MESHY)})")
    demande = {
        "prompt": prompt,
        "ai_model": m.modele,
        "should_remesh": True,
        "topology": m.topologie,
        "target_polycount": max(100, int(budget_triangles * m.part_du_budget)),
        "texture_model": m.modele_texture,
        "texture_resolution": resolution,
        "texture_prompt": texture,
        "enable_pbr": m.pbr,
        "target_formats": ["glb"],
    }
    if pose:
        demande["pose_mode"] = pose
    return demande


def _args_modele(demande: dict) -> list[str]:
    args = [
        "text-to-3d", "create",
        "--prompt", demande["prompt"],
        "--ai-model", demande["ai_model"],
        "--topology", demande["topology"],
        "--target-polycount", str(demande["target_polycount"]),
        "--texture-model", demande["texture_model"],
        "--texture-resolution", demande["texture_resolution"],
        "--texture-prompt", demande["texture_prompt"],
        "--target-formats", ",".join(demande["target_formats"]),
    ]
    if demande.get("should_remesh"):
        args.append("--should-remesh")
    if demande.get("enable_pbr"):
        args.append("--enable-pbr")
    if demande.get("pose_mode"):
        args += ["--pose-mode", demande["pose_mode"]]
    return args


def _verifier_solde(devis: int, *, executeur: Executeur, env: dict[str, str], cwd: Path) -> int:
    solde = solde_meshy(executeur=executeur, env=env, cwd=cwd)
    if solde < devis:
        raise ConnecteurIndisponible(f"crédits Meshy insuffisants : solde {solde} < devis {devis} "
                                     "(le solde revient au renouvellement mensuel)")
    return solde


def _depense(avant: int, *, executeur: Executeur, env: dict[str, str], cwd: Path) -> int:
    """Les crédits réellement partis, mesurés sur le solde ; -1 quand le
    solde ne se relit pas."""
    try:
        return max(0, avant - solde_meshy(executeur=executeur, env=env, cwd=cwd))
    except (ConnecteurIndisponible, GenerationRefusee):
        return -1


def generer_meshy(prompt: str, sortie: Path, *, id_asset: str, classe: str, budget_triangles: int,
                  consigne_texture: str = "", resolution: str | None = None, pose: str | None = None,
                  credits_max: int | None = None, reglages: ReglagesAssets | None = None,
                  executeur: Executeur = _executer_cmd,
                  fichier_jeton: Path = FICHIER_JETON_MESHY) -> ResultatGeneration:
    """Génère un modèle texturé avec Meshy (Text to 3D) et l'écrit en GLB à
    côté de `sortie`, sous un nom tiré de la demande (`<nom>-<empreinte>.glb`).
    Le devis, tiré de `[meshy]`, est refusé au-delà de `credits_max` avant tout
    appel payant ; le solde est lu avant. Une demande identique ne se paie
    qu'une fois : son modèle déjà rendu est repris, et `--operation-id` fait
    rendre au CLI la tâche déjà créée plutôt que d'en créer une autre."""
    reglages = reglages or charger()
    plafond = credits_max if credits_max is not None else reglages.credits_meshy_max_par_asset
    dossier = Path(sortie).parent
    dossier.mkdir(parents=True, exist_ok=True)
    demande = demande_modele_meshy(prompt, classe=classe, budget_triangles=budget_triangles, reglages=reglages,
                                   consigne_texture=consigne_texture, resolution=resolution, pose=pose)
    empreinte = _empreinte(demande)
    base = Path(sortie).stem
    sortie = dossier / f"{base}-{empreinte}.glb"
    memoire = dossier / f"{base}-{empreinte}.json"
    deja = _lire_memoire(memoire)
    forfait = reglages.meshy.forfait
    licence = f"commercial-meshy-{forfait}"
    if sortie.is_file() and deja.get("empreinte") == empreinte and deja.get("tache"):
        return ResultatGeneration(
            fichiers=(sortie,), outil="meshy", forfait=forfait, licence=licence, ia_generative=True,
            credits_estimes=int(deja.get("devis") or 0), tache=str(deja["tache"]), credits_depenses=0,
            note=f"Modèle Meshy repris de la tâche {deja['tache']} (même demande) : aucun crédit dépensé.",
        )
    devis = devis_meshy(reglages, resolution=demande["texture_resolution"])
    if devis > plafond:
        raise BudgetDepasse(f"devis Meshy {devis} crédits > plafond autorisé {plafond} crédits")
    env = _env_meshy(fichier_jeton)
    avant = _verifier_solde(devis, executeur=executeur, env=env, cwd=dossier)
    attente = reglages.meshy.attente_max_s
    resultat = appeler_meshy(
        [*_args_modele(demande), "--wait", "--timeout", str(attente), "-o", str(sortie),
         "--operation-id", _id_operation(id_asset, empreinte)],
        executeur=executeur, env=env, cwd=dossier, delai=attente + 300, reglages=reglages,
    )
    tache = _id_tache(resultat)
    if not sortie.is_file():
        raise ConnecteurIndisponible(f"Meshy n'a pas rendu le GLB de la tâche {tache or '?'} ({sortie.name})")
    depense = _credits_de_la_tache(resultat)
    if depense < 0:
        depense = _depense(avant, executeur=executeur, env=env, cwd=dossier)
    memoire.write_text(json.dumps({
        "empreinte": empreinte, "tache": tache, "devis": devis, "depense": depense, "demande": demande,
    }, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    _ranger_les_anciens(dossier, base, empreinte)
    mesure = f"{depense} crédits pris par Meshy" if depense >= 0 else "dépense non mesurée"
    return ResultatGeneration(
        fichiers=(sortie,), outil="meshy", forfait=forfait, licence=licence, ia_generative=True,
        credits_estimes=devis, tache=tache, credits_depenses=depense,
        note=(f"Meshy {demande['ai_model']} remaillé à {demande['target_polycount']} triangles, texture "
              f"{demande['texture_model']} {demande['texture_resolution']} : devis {devis} crédits, {mesure} "
              f"(tâche {tache or '?'})."),
    )


def rigger_et_animer_meshy(tache_modele: str, dossier_sortie: Path, nom: str, *, gestes: dict[str, int],
                           dossier_squelette: Path | None = None, hauteur_m: float | None = None,
                           credits_max: int | None = None, reglages: ReglagesAssets | None = None,
                           executeur: Executeur = _executer_cmd,
                           fichier_jeton: Path = FICHIER_JETON_MESHY) -> ResultatGeneration:
    """Pose un squelette humanoïde (`[meshy].squelette`) sur le modèle de la
    tâche `tache_modele`, puis joue un clip de la bibliothèque de Meshy par
    geste. Livre dans `dossier_sortie`, comme `Assets/Larsen/Modeles/<nom>/`
    les nomme, le corps riggé `<nom>.fbx` puis un FBX par geste,
    `<nom>@<geste>.fbx`, et les rend dans cet ordre. Le corps se livre tel que
    Meshy l'a rendu, comme ses gestes : un corps réexporté n'aurait plus le
    squelette sur lequel ses gestes ont été joués. Les fichiers bruts restent
    dans `dossier_squelette` ; ce qui est déjà rendu pour la même demande se
    reprend sans repayer."""
    reglages = reglages or charger()
    if not tache_modele:
        raise ConnecteurIndisponible("aucune tâche Meshy à rigger : le modèle n'a pas rendu d'identifiant")
    plafond = credits_max if credits_max is not None else reglages.credits_meshy_max_par_asset
    dossier_sortie = Path(dossier_sortie)
    dossier_squelette = Path(dossier_squelette or dossier_sortie)
    for d in (dossier_sortie, dossier_squelette):
        d.mkdir(parents=True, exist_ok=True)
    m = reglages.meshy
    devis = m.prix_squelette + m.prix_geste * len(gestes)
    if devis > plafond:
        raise BudgetDepasse(f"devis squelette et gestes Meshy {devis} crédits > plafond {plafond}")
    empreinte = _empreinte({"tache": tache_modele, "hauteur": hauteur_m, "squelette": m.squelette})
    # Les fichiers bruts du squelette portent leur propre préfixe : ranger ceux d'une
    # demande précédente ne touche jamais au modèle rangé dans le même dossier.
    prefixe = f"{nom}-squelette"
    base = f"{prefixe}-{empreinte}"
    corps = dossier_squelette / f"{base}.fbx"
    memoire = dossier_squelette / f"{base}.json"
    tache_rig = str(_lire_memoire(memoire).get("tache") or "") if corps.is_file() else ""
    bruts = {g: dossier_squelette / f"{base}@{g}.fbx" for g in gestes}
    a_payer = (0 if tache_rig else m.prix_squelette) + m.prix_geste * sum(not f.is_file() for f in bruts.values())
    env = _env_meshy(fichier_jeton)
    avant = _verifier_solde(a_payer, executeur=executeur, env=env, cwd=dossier_squelette) if a_payer else -1
    attente = m.attente_max_s
    pris: list[int] = []
    if not tache_rig:
        args_rig = ["rigging", "create", "--input-task-id", tache_modele, "--skeleton-template", m.squelette]
        if hauteur_m:
            args_rig += ["--height-meters", f"{float(hauteur_m):g}"]
        res_rig = appeler_meshy(
            [*args_rig, "--wait", "--timeout", str(attente), "-o", str(corps),
             "--operation-id", _id_operation(nom, "rig", empreinte)],
            executeur=executeur, env=env, cwd=dossier_squelette, delai=attente + 300, reglages=reglages,
        )
        tache_rig = _id_tache(res_rig)
        if not corps.is_file() or not tache_rig:
            raise ConnecteurIndisponible(f"Meshy n'a pas rendu le corps riggé (tâche {tache_rig or '?'})")
        memoire.write_text(json.dumps({"tache": tache_rig, "modele": tache_modele}, ensure_ascii=False) + "\n",
                           encoding="utf-8")
        pris.append(_credits_de_la_tache(res_rig))
    livre = dossier_sortie / f"{nom}.fbx"
    shutil.copyfile(corps, livre)
    fichiers = [livre]
    for geste, action in gestes.items():
        brut = bruts[geste]
        if not brut.is_file():
            res_geste = appeler_meshy(
                ["animations", "create", "--rig-task-id", tache_rig, "--action-id", str(action),
                 "--wait", "--timeout", str(attente), "-o", str(brut),
                 "--operation-id", _id_operation(nom, geste, str(action), empreinte)],
                executeur=executeur, env=env, cwd=dossier_squelette, delai=attente + 300, reglages=reglages,
            )
            if not brut.is_file():
                raise ConnecteurIndisponible(f"Meshy n'a pas rendu le geste `{geste}` (clip {action})")
            pris.append(_credits_de_la_tache(res_geste))
        clip = dossier_sortie / f"{nom}@{geste}.fbx"
        shutil.copyfile(brut, clip)
        fichiers.append(clip)
    _ranger_les_anciens(dossier_squelette, prefixe, empreinte)
    if not pris:
        depense = 0
    elif all(c >= 0 for c in pris):
        depense = sum(pris)
    else:
        depense = _depense(avant, executeur=executeur, env=env, cwd=dossier_squelette) if avant >= 0 else -1
    mesure = f"{depense} crédits pris par Meshy" if depense >= 0 else "dépense non mesurée"
    return ResultatGeneration(
        fichiers=tuple(fichiers), outil="meshy", forfait=m.forfait, licence=f"commercial-meshy-{m.forfait}",
        ia_generative=True, credits_estimes=devis, tache=tache_rig, credits_depenses=depense,
        note=f"Squelette Meshy et {len(gestes)} geste(s) : devis {devis} crédits, {mesure} (tâche {tache_rig}).",
    )


# --------------------------------------------------------------- ElevenLabs
def generer_elevenlabs_sfx(prompt: str, sortie: Path, *, duree_s: float = 1.5,
                           forfait: str = "starter", reglages: ReglagesAssets | None = None,
                           fichier_jeton: Path = FICHIER_JETON_ELEVENLABS,
                           requeteur=None) -> ResultatGeneration:
    """Génère un effet sonore via ElevenLabs Sound Effects v2 sur les crédits
    mensuels d'un abonnement payant (Starter/Creator). Le jeton reste dans
    `~/.atelier/elevenlabs.token` (mode 600), jamais dans un argv."""
    reglages = reglages or charger()
    if forfait.strip().lower() in reglages.forfaits_interdits:
        raise ConnecteurIndisponible(f"forfait ElevenLabs `{forfait}` interdit : un forfait payant est requis "
                                     "pour les droits commerciaux")
    if duree_s <= 0 or duree_s > reglages.duree_sfx_max_s:
        raise BudgetDepasse(f"durée SFX ElevenLabs {duree_s} s hors ]0 ; {reglages.duree_sfx_max_s}] s")
    jeton = _lire_jeton(fichier_jeton)
    if not jeton:
        raise ConnecteurIndisponible(f"jeton ElevenLabs absent ({fichier_jeton}) — créer le fichier en mode 600")
    corps = json.dumps({
        "text": prompt,
        "duration_seconds": round(float(duree_s), 2),
        "prompt_influence": 0.4,
    }).encode("utf-8")
    url = "https://api.elevenlabs.io/v1/sound-generation?output_format=pcm_48000"
    entetes = {"xi-api-key": jeton, "Content-Type": "application/json"}
    if requeteur is not None:
        octets = requeteur(url, entetes, corps)
    else:
        req = urllib.request.Request(url, data=corps, headers=entetes, method="POST")
        with urllib.request.urlopen(req, timeout=120) as rep:
            octets = rep.read()
    sortie = Path(sortie)
    sortie.parent.mkdir(parents=True, exist_ok=True)
    # PCM 16-bit signé mono 48 kHz encapsulé proprement en WAV.
    import wave
    with wave.open(str(sortie), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(reglages.frequence_cible)
        w.writeframes(octets)
    return ResultatGeneration(
        fichiers=(sortie,),
        outil="elevenlabs",
        forfait=forfait,
        licence="commercial-elevenlabs-sfx",
        ia_generative=True,
        note=f"ElevenLabs Sound Effects v2 ({duree_s:.2f} s, forfait {forfait}).",
    )


# --------------------------------------------------------------- SuperCollider (0 €)
def executer_supercollider(script_scd: Path, sortie_wav: Path, *,
                           executeur: Executeur = _executer_cmd) -> ResultatGeneration:
    """Exécute un script SuperCollider (`sclang`) sans écran (0 €, 100 % libre)."""
    binaire = shutil.which("sclang") or "sclang"
    sortie_wav = Path(sortie_wav)
    sortie_wav.parent.mkdir(parents=True, exist_ok=True)
    env = dict(os.environ) | {"LARSEN_SORTIE_WAV": str(sortie_wav)}
    code, out, err = executeur([binaire, str(script_scd)], script_scd.parent, env, 300)
    if code == 127:
        raise ConnecteurIndisponible("SuperCollider (`sclang`) introuvable sur cette machine")
    if code != 0:
        raise ConnecteurIndisponible(f"sclang a échoué ({code}) : {(err or out).strip()[:240]}")
    return ResultatGeneration(
        fichiers=(sortie_wav,),
        outil="supercollider",
        forfait="local",
        licence="proprietaire-larsen",
        ia_generative=False,
        note=f"Rendu procédural SuperCollider ({script_scd.name}).",
    )


# --------------------------------------------------------------- ACE-Step 1.5 (0 €, MIT, PC GPU)
def generer_acestep(prompt: str, sortie_wav: Path, *, bpm: int = 128, duree_s: int = 90,
                    paroles: str = "[instrumental]",
                    executeur: Executeur = _executer_cmd) -> ResultatGeneration:
    """Génère un morceau en local avec ACE-Step 1.5 (licence MIT, GPU PC, 0 €)."""
    binaire = os.environ.get("ACESTEP_BIN") or shutil.which("acestep") or "acestep"
    sortie_wav = Path(sortie_wav)
    sortie_wav.parent.mkdir(parents=True, exist_ok=True)
    prompt_complet = f"{prompt}, {bpm} bpm, steady tempo, constant beat"
    cmd = [
        binaire, "--prompt", prompt_complet, "--lyrics", paroles,
        "--duration", str(int(duree_s)), "--output", str(sortie_wav),
    ]
    code, out, err = executeur(cmd, sortie_wav.parent, dict(os.environ), 1800)
    if code == 127:
        raise ConnecteurIndisponible("ACE-Step 1.5 (`acestep`) introuvable sur cette machine (GPU PC requis)")
    if code != 0:
        raise ConnecteurIndisponible(f"ACE-Step a échoué ({code}) : {(err or out).strip()[:240]}")
    return ResultatGeneration(
        fichiers=(sortie_wav,),
        outil="acestep",
        forfait="local",
        licence="MIT",
        ia_generative=True,
        note=f"ACE-Step 1.5 local (MIT), cible {bpm} BPM, {duree_s} s.",
    )


# --------------------------------------------------------------- Suno Pro (dépôt assisté)
def preparer_depot_suno(nom: str, prompt: str, depot_musique: Path, *, bpm: int = 128,
                        couches: list[str] | None = None) -> tuple[Path, Path | None]:
    """Prépare la fiche de prompt Suno Pro dans `musique/depot/<nom>.prompt.md`
    et retourne aussi le fichier audio déjà déposé par le propriétaire s'il existe."""
    depot_musique = Path(depot_musique)
    depot_musique.mkdir(parents=True, exist_ok=True)
    fiche = depot_musique / f"{nom}.prompt.md"
    detail_couches = "\n".join(f"- {c}" for c in (couches or [
        "tambours de guerre et chants tribaux",
        "basse darksynth",
        "guitares metal",
        "chœurs et orchestre",
    ]))
    fiche.write_text(
        f"# Brief musique Suno Pro — `{nom}`\n\n"
        f"- **Tempo constant exigé** : {bpm} BPM (refusé par `outils/decouper.py` si dérive > 15 ms)\n"
        f"- **Forfait requis** : Suno Pro ou Premier actif au moment de la génération et du téléchargement "
        "(droits commerciaux Steam ; jamais le forfait gratuit)\n"
        f"- **Où déposer le fichier téléchargé** : `musique/depot/{nom}.wav` (ou `.mp3`/`.flac`)\n\n"
        f"## Prompt à coller\n\n```\n{prompt}\n```\n\n"
        f"## Empilement des couches visé\n\n{detail_couches}\n",
        encoding="utf-8",
    )
    trouve = None
    for ext in (".wav", ".flac", ".ogg", ".mp3"):
        candidat = depot_musique / f"{nom}{ext}"
        if candidat.is_file():
            trouve = candidat
            break
    return fiche, trouve
