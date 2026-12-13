"""Chargement et validation stricte de `outils/assets/reglages.toml`."""

from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
import tomllib

FICHIER = Path(__file__).resolve().parent / "reglages.toml"
CLASSES_3D = ("heros", "ennemi", "boss", "decor", "objet", "arme")
# Les valeurs que l'API de Meshy accepte (`meshy schema text-to-3d create`).
TOPOLOGIES_MESHY = ("triangle", "quad")
RESOLUTIONS_MESHY = ("2k", "4k", "8k")
POSES_MESHY = ("a-pose", "t-pose")
SQUELETTES_MESHY = ("meshyrig", "mixamo", "ue5_mannequin", "max_biped", "unity_humanoid", "maya_human_ik",
                    "blender_rigify_basic_human", "cc5_hd_neutral_base", "daz_genesis9")
# Une consigne de texture ne dépasse pas ce que l'API reçoit.
LONGUEUR_MAX_CONSIGNE_MESHY = 800


class ReglagesAssetsRefuses(ValueError):
    """Un réglage d'asset manque, est inconnu ou sort de son domaine."""


@dataclass(frozen=True)
class ReglagesMeshy:
    """Ce que la chaîne demande à Meshy, et ce que chaque demande coûte."""
    forfait: str
    modele: str
    topologie: str
    part_du_budget: float
    modele_texture: str
    resolution_texture: str
    pbr: bool
    classes_personnages: tuple[str, ...]
    pose_personnages: str
    squelette: str
    style_modele: str
    style_texture: str
    attente_max_s: int
    reconcilier_ecart_s: int
    reconcilier_absente_apres_min: int
    reconcilier_alerte_apres_h: int
    prix_modele_texture: int
    prix_supplement_8k: int
    prix_squelette: int
    prix_geste: int


@dataclass(frozen=True)
class ReglagesAssets:
    triangles: dict[str, int]
    taille_min_m: float
    taille_max_m: float
    tolerance_pivot_z_m: float
    ratios_lod: tuple[float, ...]
    angle_uv_deg: float
    turntable_largeur: int
    turntable_hauteur: int
    danger_teinte_min_deg: float
    danger_teinte_max_deg: float
    danger_saturation_min: float
    danger_valeur_min: float
    os_min: int
    duree_anim_min_s: float
    duree_anim_max_s: float
    ips_cible: int
    frequence_cible: int
    duree_sfx_min_s: float
    duree_sfx_max_s: float
    silence_dbfs: float
    crete_max_dbfs: float
    cible_crete_dbfs: float
    fondu_anti_clic_ms: float
    seuil_clic_bord: float
    seuil_trim_dbfs: float
    marge_trim_ms: float
    credits_meshy_max_par_asset: int
    variations_sfx_max: int
    meshy: "ReglagesMeshy"
    outils_interdits: tuple[str, ...]
    forfaits_interdits: tuple[str, ...]
    outils_locaux_libres: tuple[str, ...]

    def budget_triangles(self, classe: str) -> int:
        if classe not in self.triangles:
            raise ReglagesAssetsRefuses(f"classe 3D inconnue : {classe!r} (connues : {', '.join(CLASSES_3D)})")
        return self.triangles[classe]


def _entier(section: str, bloc: dict, cle: str, *, minimum: int = 1) -> int:
    if cle not in bloc:
        raise ReglagesAssetsRefuses(f"[{section}] ne dit pas : {cle}")
    v = bloc[cle]
    if isinstance(v, bool) or not isinstance(v, int) or v < minimum:
        raise ReglagesAssetsRefuses(f"[{section}].{cle} doit être un entier ≥ {minimum}, pas {v!r}")
    return v


def _flottant(section: str, bloc: dict, cle: str) -> float:
    if cle not in bloc:
        raise ReglagesAssetsRefuses(f"[{section}] ne dit pas : {cle}")
    v = bloc[cle]
    if isinstance(v, bool) or not isinstance(v, (int, float)):
        raise ReglagesAssetsRefuses(f"[{section}].{cle} doit être un nombre, pas {v!r}")
    return float(v)


def _section(doc: dict, nom: str, cles: tuple[str, ...]) -> dict:
    if nom not in doc or not isinstance(doc[nom], dict):
        raise ReglagesAssetsRefuses(f"section [{nom}] manquante")
    bloc = doc[nom]
    inconnues = sorted(set(bloc) - set(cles))
    if inconnues:
        raise ReglagesAssetsRefuses(f"[{nom}] contient des clés inconnues : {', '.join(inconnues)}")
    manquantes = [c for c in cles if c not in bloc]
    if manquantes:
        raise ReglagesAssetsRefuses(f"[{nom}] ne dit pas : {', '.join(manquantes)}")
    return bloc


def _liste_textes(section: str, bloc: dict, cle: str) -> tuple[str, ...]:
    v = bloc[cle]
    if not isinstance(v, list) or not all(isinstance(x, str) and x.strip() for x in v):
        raise ReglagesAssetsRefuses(f"[{section}].{cle} doit être une liste de textes non vides")
    return tuple(x.strip().lower() for x in v)


def _texte(section: str, bloc: dict, cle: str, choix: tuple[str, ...] = ()) -> str:
    v = bloc[cle]
    if not isinstance(v, str) or not v.strip():
        raise ReglagesAssetsRefuses(f"[{section}].{cle} doit être un texte non vide")
    v = v.strip()
    if choix and v not in choix:
        raise ReglagesAssetsRefuses(f"[{section}].{cle} doit valoir {' ou '.join(choix)}, pas {v!r}")
    return v


def _charger_meshy(doc: dict) -> ReglagesMeshy:
    cles = (
        "forfait", "modele", "topologie", "part_du_budget", "modele_texture", "resolution_texture", "pbr",
        "classes_personnages", "pose_personnages", "squelette", "style_modele", "style_texture", "attente_max_s",
        "reconcilier_ecart_s", "reconcilier_absente_apres_min", "reconcilier_alerte_apres_h",
        "prix_modele_texture", "prix_supplement_8k", "prix_squelette", "prix_geste",
    )
    bloc = _section(doc, "meshy", cles)
    part = _flottant("meshy", bloc, "part_du_budget")
    if not (0.1 <= part <= 1.0):
        raise ReglagesAssetsRefuses("[meshy].part_du_budget doit être dans [0,1 ; 1]")
    if not isinstance(bloc["pbr"], bool):
        raise ReglagesAssetsRefuses("[meshy].pbr doit être vrai ou faux")
    classes = _liste_textes("meshy", bloc, "classes_personnages")
    inconnues = [c for c in classes if c not in CLASSES_3D]
    if inconnues:
        raise ReglagesAssetsRefuses(f"[meshy].classes_personnages nomme des classes inconnues : {', '.join(inconnues)}")
    style = _texte("meshy", bloc, "style_texture")
    style_modele = _texte("meshy", bloc, "style_modele")
    for cle, texte in (("style_modele", style_modele), ("style_texture", style)):
        if len(texte) > LONGUEUR_MAX_CONSIGNE_MESHY:
            raise ReglagesAssetsRefuses(f"[meshy].{cle} dépasse {LONGUEUR_MAX_CONSIGNE_MESHY} caractères")
    return ReglagesMeshy(
        forfait=_texte("meshy", bloc, "forfait").lower(),
        modele=_texte("meshy", bloc, "modele"),
        topologie=_texte("meshy", bloc, "topologie", TOPOLOGIES_MESHY),
        part_du_budget=part,
        modele_texture=_texte("meshy", bloc, "modele_texture"),
        resolution_texture=_texte("meshy", bloc, "resolution_texture", RESOLUTIONS_MESHY),
        pbr=bloc["pbr"],
        classes_personnages=classes,
        pose_personnages=_texte("meshy", bloc, "pose_personnages", POSES_MESHY),
        squelette=_texte("meshy", bloc, "squelette", SQUELETTES_MESHY),
        style_modele=style_modele,
        style_texture=style,
        attente_max_s=_entier("meshy", bloc, "attente_max_s", minimum=60),
        reconcilier_ecart_s=_entier("meshy", bloc, "reconcilier_ecart_s", minimum=1),
        # Meshy peut encore créer une tâche quelques minutes après la demande : une
        # opération ne se libère jamais plus tôt.
        reconcilier_absente_apres_min=_entier("meshy", bloc, "reconcilier_absente_apres_min", minimum=5),
        reconcilier_alerte_apres_h=_entier("meshy", bloc, "reconcilier_alerte_apres_h", minimum=1),
        prix_modele_texture=_entier("meshy", bloc, "prix_modele_texture", minimum=1),
        prix_supplement_8k=_entier("meshy", bloc, "prix_supplement_8k", minimum=0),
        prix_squelette=_entier("meshy", bloc, "prix_squelette", minimum=1),
        prix_geste=_entier("meshy", bloc, "prix_geste", minimum=1),
    )


def charger(chemin: Path | str = FICHIER) -> ReglagesAssets:
    chemin = Path(chemin)
    if not chemin.is_file():
        raise ReglagesAssetsRefuses(f"réglages introuvables : {chemin}")
    try:
        with chemin.open("rb") as f:
            doc = tomllib.load(f)
    except (OSError, tomllib.TOMLDecodeError) as e:
        raise ReglagesAssetsRefuses(f"réglages illisibles ({chemin}) : {e}") from e

    sections_connues = {"trois_d", "danger", "animation", "audio", "budgets", "meshy", "licences"}
    inconnues = sorted(set(doc) - sections_connues)
    if inconnues:
        raise ReglagesAssetsRefuses(f"sections inconnues : {', '.join(inconnues)}")

    s3d = _section(doc, "trois_d", (
        *(f"triangles_{c}" for c in CLASSES_3D),
        "taille_min_m", "taille_max_m", "tolerance_pivot_z_m",
        "ratios_lod", "angle_uv_deg", "turntable_largeur", "turntable_hauteur",
    ))
    triangles = {c: _entier("trois_d", s3d, f"triangles_{c}", minimum=100) for c in CLASSES_3D}
    taille_min = _flottant("trois_d", s3d, "taille_min_m")
    taille_max = _flottant("trois_d", s3d, "taille_max_m")
    if not (0 < taille_min < taille_max):
        raise ReglagesAssetsRefuses("[trois_d] : il faut 0 < taille_min_m < taille_max_m")
    tol_pivot = _flottant("trois_d", s3d, "tolerance_pivot_z_m")
    if tol_pivot < 0:
        raise ReglagesAssetsRefuses("[trois_d].tolerance_pivot_z_m doit être ≥ 0")
    ratios = s3d["ratios_lod"]
    if (not isinstance(ratios, list) or not ratios
            or not all(not isinstance(r, bool) and isinstance(r, (int, float)) and 0 < r < 1 for r in ratios)):
        raise ReglagesAssetsRefuses("[trois_d].ratios_lod doit contenir des nombres dans ]0 ; 1[")
    angle_uv = _flottant("trois_d", s3d, "angle_uv_deg")
    if not (1.0 <= angle_uv <= 89.0):
        raise ReglagesAssetsRefuses("[trois_d].angle_uv_deg doit être dans [1 ; 89]")
    t_l = _entier("trois_d", s3d, "turntable_largeur", minimum=128)
    t_h = _entier("trois_d", s3d, "turntable_hauteur", minimum=128)

    sdanger = _section(doc, "danger", ("teinte_min_deg", "teinte_max_deg", "saturation_min", "valeur_min"))
    d_tmin = _flottant("danger", sdanger, "teinte_min_deg")
    d_tmax = _flottant("danger", sdanger, "teinte_max_deg")
    d_smin = _flottant("danger", sdanger, "saturation_min")
    d_vmin = _flottant("danger", sdanger, "valeur_min")
    if not (0.0 <= d_tmin <= 360.0 and 0.0 <= d_tmax <= 360.0):
        raise ReglagesAssetsRefuses("[danger] : les teintes doivent être dans [0 ; 360]")
    if not (0.0 <= d_smin <= 1.0 and 0.0 <= d_vmin <= 1.0):
        raise ReglagesAssetsRefuses("[danger] : saturation_min et valeur_min doivent être dans [0 ; 1]")

    sanim = _section(doc, "animation", ("os_min", "duree_min_s", "duree_max_s", "ips_cible"))
    os_min = _entier("animation", sanim, "os_min", minimum=1)
    d_amin = _flottant("animation", sanim, "duree_min_s")
    d_amax = _flottant("animation", sanim, "duree_max_s")
    if not (0 < d_amin < d_amax):
        raise ReglagesAssetsRefuses("[animation] : il faut 0 < duree_min_s < duree_max_s")
    ips = _entier("animation", sanim, "ips_cible", minimum=12)

    saudio = _section(doc, "audio", (
        "frequence_cible", "duree_sfx_min_s", "duree_sfx_max_s", "silence_dbfs",
        "crete_max_dbfs", "cible_crete_dbfs", "fondu_anti_clic_ms", "seuil_clic_bord",
        "seuil_trim_dbfs", "marge_trim_ms",
    ))
    freq = _entier("audio", saudio, "frequence_cible", minimum=8000)
    d_smin_s = _flottant("audio", saudio, "duree_sfx_min_s")
    d_smax_s = _flottant("audio", saudio, "duree_sfx_max_s")
    if not (0 < d_smin_s < d_smax_s):
        raise ReglagesAssetsRefuses("[audio] : il faut 0 < duree_sfx_min_s < duree_sfx_max_s")
    silence = _flottant("audio", saudio, "silence_dbfs")
    crete_max = _flottant("audio", saudio, "crete_max_dbfs")
    cible_crete = _flottant("audio", saudio, "cible_crete_dbfs")
    if not (silence < cible_crete <= crete_max <= 0.0):
        raise ReglagesAssetsRefuses("[audio] : il faut silence_dbfs < cible_crete_dbfs <= crete_max_dbfs <= 0")
    fondu = _flottant("audio", saudio, "fondu_anti_clic_ms")
    seuil_clic = _flottant("audio", saudio, "seuil_clic_bord")
    seuil_trim = _flottant("audio", saudio, "seuil_trim_dbfs")
    marge_trim = _flottant("audio", saudio, "marge_trim_ms")
    if fondu < 0 or marge_trim < 0 or not (0 < seuil_clic <= 1.0) or seuil_trim >= 0:
        raise ReglagesAssetsRefuses("[audio] : paramètres de fondu/clic/trim hors domaine")

    sbudgets = _section(doc, "budgets", ("credits_meshy_max_par_asset", "variations_sfx_max"))
    credits_meshy = _entier("budgets", sbudgets, "credits_meshy_max_par_asset", minimum=1)
    var_max = _entier("budgets", sbudgets, "variations_sfx_max", minimum=1)

    meshy = _charger_meshy(doc)

    slic = _section(doc, "licences", ("outils_interdits", "forfaits_interdits", "outils_locaux_libres"))
    return ReglagesAssets(
        triangles=triangles,
        taille_min_m=taille_min,
        taille_max_m=taille_max,
        tolerance_pivot_z_m=tol_pivot,
        ratios_lod=tuple(float(r) for r in ratios),
        angle_uv_deg=angle_uv,
        turntable_largeur=t_l,
        turntable_hauteur=t_h,
        danger_teinte_min_deg=d_tmin,
        danger_teinte_max_deg=d_tmax,
        danger_saturation_min=d_smin,
        danger_valeur_min=d_vmin,
        os_min=os_min,
        duree_anim_min_s=d_amin,
        duree_anim_max_s=d_amax,
        ips_cible=ips,
        frequence_cible=freq,
        duree_sfx_min_s=d_smin_s,
        duree_sfx_max_s=d_smax_s,
        silence_dbfs=silence,
        crete_max_dbfs=crete_max,
        cible_crete_dbfs=cible_crete,
        fondu_anti_clic_ms=fondu,
        seuil_clic_bord=seuil_clic,
        seuil_trim_dbfs=seuil_trim,
        marge_trim_ms=marge_trim,
        credits_meshy_max_par_asset=credits_meshy,
        variations_sfx_max=var_max,
        meshy=meshy,
        outils_interdits=_liste_textes("licences", slic, "outils_interdits"),
        forfaits_interdits=_liste_textes("licences", slic, "forfaits_interdits"),
        outils_locaux_libres=_liste_textes("licences", slic, "outils_locaux_libres"),
    )


# ------------------------------------------------- les gestes de Meshy
FICHIER_GESTES_MESHY = Path(__file__).resolve().parent / "gestes_meshy.toml"
# Les jeux de gestes que la table tient : ceux du héros et ceux d'un ennemi.
JEUX_DE_GESTES = ("heros", "ennemi")


@dataclass(frozen=True)
class ClipMeshy:
    """Un clip de la bibliothèque d'animations de Meshy qui tient un geste :
    son identifiant, son nom chez Meshy, et ce qu'il tient mal."""
    action_id: int
    cle: str
    note: str = ""


def charger_gestes_meshy(chemin: Path | str = FICHIER_GESTES_MESHY) -> dict[str, dict[str, ClipMeshy]]:
    """La table geste → clip de `gestes_meshy.toml`, par jeu de gestes, dans
    l'ordre du fichier. Lève `ReglagesAssetsRefuses` sur un jeu inconnu, un
    nom de geste mal formé, un identifiant qui n'est pas un entier positif ou
    un clip sans nom."""
    chemin = Path(chemin)
    try:
        doc = tomllib.loads(chemin.read_text(encoding="utf-8"))
    except (OSError, tomllib.TOMLDecodeError) as e:
        raise ReglagesAssetsRefuses(f"{chemin.name} illisible : {e}") from e
    inconnus = sorted(set(doc) - set(JEUX_DE_GESTES))
    if inconnus:
        raise ReglagesAssetsRefuses(f"{chemin.name} nomme des jeux de gestes inconnus : {', '.join(inconnus)}")
    table: dict[str, dict[str, ClipMeshy]] = {}
    for jeu, gestes in doc.items():
        if not isinstance(gestes, dict) or not gestes:
            raise ReglagesAssetsRefuses(f"[{jeu}] de {chemin.name} ne nomme aucun geste")
        table[jeu] = {}
        for geste, clip in gestes.items():
            if not geste or not all(c.isascii() and (c.islower() or c.isdigit() or c in "-_") for c in geste):
                raise ReglagesAssetsRefuses(f"[{jeu}] : nom de geste {geste!r} mal formé (minuscules, chiffres, - et _)")
            if not isinstance(clip, dict):
                raise ReglagesAssetsRefuses(f"[{jeu}.{geste}] doit dire action_id et cle")
            superflues = sorted(set(clip) - {"action_id", "cle", "note"})
            if superflues:
                raise ReglagesAssetsRefuses(f"[{jeu}.{geste}] contient des clés inconnues : {', '.join(superflues)}")
            action = clip.get("action_id")
            if isinstance(action, bool) or not isinstance(action, int) or action < 0:
                raise ReglagesAssetsRefuses(f"[{jeu}.{geste}].action_id doit être un entier ≥ 0, pas {action!r}")
            cle = clip.get("cle")
            if not isinstance(cle, str) or not cle.strip():
                raise ReglagesAssetsRefuses(f"[{jeu}.{geste}].cle doit nommer le clip chez Meshy")
            note = clip.get("note", "")
            if not isinstance(note, str):
                raise ReglagesAssetsRefuses(f"[{jeu}.{geste}].note doit être un texte")
            table[jeu][geste] = ClipMeshy(action, cle.strip(), note.strip())
    return table
