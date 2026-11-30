"""Connecteurs d'outils externes pour la chaîne secondaire d'assets.

Trois règles tiennent ici :
- les outils locaux (0 €) marchent sans abonnement tiers : Blender 5.2,
  synthèse Python, SuperCollider (`sclang`), ACE-Step 1.5 (MIT) ;
- les connecteurs cloud (Meshy Pro, ElevenLabs) utilisent des abonnements
  plafonnés (crédits mensuels, jamais de dépassement libre), avec un devis ou
  un plafond vérifié avant toute exécution ;
- aucun secret n'entre dans git, dans un argv ni dans un journal : les jetons
  éventuels vivent dans `~/.atelier/*.token` (mode 600).
"""

from __future__ import annotations

from dataclasses import dataclass
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
from typing import Callable
import urllib.request

from .reglages import ReglagesAssets, charger

Executeur = Callable[[list[str], Path, dict[str, str], int], tuple[int, str, str]]

FICHIER_JETON_MESHY = Path(os.environ.get(
    "ATELIER_JETON_MESHY", str(Path.home() / ".atelier" / "meshy.token")))
FICHIER_JETON_ELEVENLABS = Path(os.environ.get(
    "ATELIER_JETON_ELEVENLABS", str(Path.home() / ".atelier" / "elevenlabs.token")))
_CREDITS = re.compile(r"(\d+)\s*credits?", re.I)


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


def _executer_cmd(argv: list[str], cwd: Path, env: dict[str, str], delai: int) -> tuple[int, str, str]:
    try:
        fini = subprocess.run(argv, cwd=cwd, env=env, capture_output=True, text=True,
                              encoding="utf-8", errors="replace", timeout=delai)
        return fini.returncode, fini.stdout, fini.stderr
    except FileNotFoundError:
        return 127, "", f"binaire introuvable : {argv[0]}"
    except subprocess.TimeoutExpired:
        return 124, "", f"délai dépassé après {delai} s"


def _lire_jeton(chemin: Path) -> str:
    if not chemin.is_file():
        return ""
    return chemin.read_text(encoding="utf-8").strip()


# --------------------------------------------------------------- Meshy Pro CLI
def generer_meshy(prompt: str, sortie: Path, *, triangles_cible: int = 6000,
                  modele: str = "meshy-t2.5", credits_max: int | None = None,
                  reglages: ReglagesAssets | None = None,
                  executeur: Executeur = _executer_cmd,
                  fichier_jeton: Path = FICHIER_JETON_MESHY,
                  cwd: Path | None = None) -> ResultatGeneration:
    """Génère un maillage 3D via `meshy` CLI (abonnement Meshy Pro : crédits
    mensuels inclus). Demande toujours un devis `--dry-run` avant d'exécuter
    et refuse si le coût dépasse `credits_max`."""
    reglages = reglages or charger()
    plafond = credits_max if credits_max is not None else reglages.credits_meshy_max_par_asset
    binaire = shutil.which("meshy") or "meshy"
    env = dict(os.environ)
    jeton = _lire_jeton(fichier_jeton)
    if jeton:
        env["MESHY_API_KEY"] = jeton
    dossier = Path(cwd or sortie.parent)
    dossier.mkdir(parents=True, exist_ok=True)
    sortie = Path(sortie)
    sortie.parent.mkdir(parents=True, exist_ok=True)

    base_cmd = [
        binaire, "make", prompt,
        "--ai-model", modele,
        "--topology", "smart-topology",
        "--target-polycount", str(triangles_cible),
        "-o", str(sortie),
    ]
    code, out, err = executeur([*base_cmd, "--dry-run"], dossier, env, 120)
    if code == 127:
        raise ConnecteurIndisponible("meshy CLI introuvable (`npm install -g meshy-cli` puis `meshy auth login`)")
    if code != 0:
        raise ConnecteurIndisponible(f"devis meshy refusé ({code}) : {(err or out).strip()[:240]}")
    m = _CREDITS.search(f"{out}\n{err}")
    devis = int(m.group(1)) if m else 0
    if devis > plafond:
        raise BudgetDepasse(f"devis Meshy {devis} crédits > plafond autorisé {plafond} crédits")

    code, out, err = executeur(base_cmd, dossier, env, 900)
    if code != 0:
        raise ConnecteurIndisponible(f"génération meshy échouée ({code}) : {(err or out).strip()[:240]}")
    return ResultatGeneration(
        fichiers=(sortie,),
        outil="meshy",
        forfait="pro",
        licence="commercial-meshy-pro",
        ia_generative=True,
        credits_estimes=devis,
        note=f"Modèle {modele}, cible {triangles_cible} triangles, {devis} crédits Meshy Pro.",
    )


def rigger_et_animer_meshy(modele_glb: Path, dossier_sortie: Path, *, actions: list[int] | None = None,
                           credits_max: int | None = None, reglages: ReglagesAssets | None = None,
                           executeur: Executeur = _executer_cmd,
                           fichier_jeton: Path = FICHIER_JETON_MESHY) -> ResultatGeneration:
    """Auto-rigging + animations sur un bipède GLB via `meshy` CLI (abonnement Pro)."""
    reglages = reglages or charger()
    plafond = credits_max if credits_max is not None else reglages.credits_meshy_max_par_asset
    binaire = shutil.which("meshy") or "meshy"
    env = dict(os.environ)
    jeton = _lire_jeton(fichier_jeton)
    if jeton:
        env["MESHY_API_KEY"] = jeton
    dossier_sortie = Path(dossier_sortie)
    dossier_sortie.mkdir(parents=True, exist_ok=True)
    rig_sortie = dossier_sortie / f"{modele_glb.stem}_rig.glb"
    cmd_rig = [binaire, "rig", "--model-url", str(modele_glb), "-o", str(rig_sortie)]
    code, out, err = executeur([*cmd_rig, "--dry-run"], dossier_sortie, env, 120)
    if code == 127:
        raise ConnecteurIndisponible("meshy CLI introuvable")
    if code != 0:
        raise ConnecteurIndisponible(f"devis meshy rig refusé ({code}) : {(err or out).strip()[:240]}")
    m = _CREDITS.search(f"{out}\n{err}")
    devis = int(m.group(1)) if m else 0
    if devis > plafond:
        raise BudgetDepasse(f"devis rigging Meshy {devis} crédits > plafond {plafond}")
    code, out, err = executeur(cmd_rig, dossier_sortie, env, 900)
    if code != 0:
        raise ConnecteurIndisponible(f"rigging meshy échoué ({code}) : {(err or out).strip()[:240]}")
    fichiers = [rig_sortie]
    for action_id in (actions or []):
        anim_sortie = dossier_sortie / f"{modele_glb.stem}_anim_{action_id}.fbx"
        cmd_anim = [binaire, "animate", "--model-url", str(rig_sortie), "--action-id", str(action_id),
                    "-o", str(anim_sortie)]
        c_a, out_a, err_a = executeur(cmd_anim, dossier_sortie, env, 900)
        if c_a != 0:
            raise ConnecteurIndisponible(f"animation meshy {action_id} échouée : {(err_a or out_a).strip()[:200]}")
        fichiers.append(anim_sortie)
    return ResultatGeneration(
        fichiers=tuple(fichiers),
        outil="meshy",
        forfait="pro",
        licence="commercial-meshy-pro",
        ia_generative=True,
        credits_estimes=devis,
        note=f"Auto-rig + {len(actions or [])} clip(s) Meshy Pro.",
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
