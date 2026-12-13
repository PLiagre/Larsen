"""Pipeline 3D et animation Blender 5.2 LTS → Unity 6.

Ce module a deux visages :
1. **Hors Blender (Python pur, CI Linux et pilote)** : détecte Blender, construit
   la commande `--background`, valide `rapport-3d.json` contre les budgets de
   `outils/assets/reglages.toml` (triangles, dimensions, pivot au sol, UVs,
   matériaux, squelette/animations, et interdiction de la couleur du danger
   pour un effet joueur).
2. **Dans Blender (`blender --background --python outils/assets/blender_pipeline.py -- …`)** :
   exécute un script `bpy` ou importe un maillage brut (`.glb`/`.fbx`/`.obj`),
   nettoie la géométrie, normalise l'échelle en mètres et le pivot aux pieds,
   décime si le budget de triangles est dépassé, déplie les UVs si absents,
   génère les LODs optionnels, exporte le `.fbx` prêt Unity 6 + le `.blend`
   source, rend une planche 4 vues PNG et écrit `rapport-3d.json`.
"""

from __future__ import annotations

import argparse
import colorsys
import json
import os
from pathlib import Path
import posixpath
import shutil
import sys

if __name__ != "__main__" or "bpy" not in sys.modules:
    try:
        from .reglages import ReglagesAssets, charger
    except ImportError:
        from outils.assets.reglages import ReglagesAssets, charger  # type: ignore[no-redef]


def trouver_blender() -> Path | None:
    """Cherche l'exécutable Blender (variable `BLENDER_BIN`, `PATH`, ou
    installation standard Windows en privilégiant la version la plus récente)."""
    env_bin = os.environ.get("BLENDER_BIN", "").strip()
    if env_bin and Path(env_bin).is_file():
        return Path(env_bin)
    trouve = shutil.which("blender")
    if trouve:
        return Path(trouve)
    racine_win = Path(r"C:\Program Files\Blender Foundation")
    if racine_win.is_dir():
        candidats = sorted(racine_win.glob("Blender */blender.exe"), reverse=True)
        if candidats:
            return candidats[0]
    return None


def commande_blender(blender_bin: Path | str, *, script_bpy: Path | None = None,
                     modele_entree: Path | None = None, sortie_fbx: Path,
                     sortie_blend: Path | None = None, sortie_apercu: Path | None = None,
                     sortie_rapport: Path, classe: str = "decor",
                     hauteur_cible_m: float | None = None, budget_triangles: int | None = None,
                     generer_lods: bool = False) -> list[str]:
    """Construit l'argv exact pour exécuter ce pipeline dans Blender sans écran."""
    if script_bpy is None and modele_entree is None:
        raise ValueError("il faut donner soit `script_bpy`, soit `modele_entree`")
    argv = [
        str(blender_bin), "--background", "--factory-startup",
        "--python-exit-code", "1",
        "--python", str(Path(__file__).resolve()),
        "--",
        "--sortie-fbx", str(sortie_fbx),
        "--sortie-rapport", str(sortie_rapport),
        "--classe", classe,
    ]
    if script_bpy is not None:
        argv += ["--script", str(script_bpy)]
    if modele_entree is not None:
        argv += ["--entree", str(modele_entree)]
    if sortie_blend is not None:
        argv += ["--sortie-blend", str(sortie_blend)]
    if sortie_apercu is not None:
        argv += ["--sortie-apercu", str(sortie_apercu)]
    if hauteur_cible_m is not None:
        argv += ["--hauteur-cible", str(hauteur_cible_m)]
    if budget_triangles is not None:
        argv += ["--budget-triangles", str(budget_triangles)]
    if generer_lods:
        argv.append("--lods")
    return argv


# L'extension qu'une image porte dans le FBX, par format d'image de Blender : Unity
# reconnaît une texture à son extension, et range un fichier sans extension
# comme un fichier quelconque.
EXTENSIONS_DES_IMAGES = {
    "PNG": ".png",
    "JPEG": ".jpg",
    "TARGA": ".tga",
    "TARGA_RAW": ".tga",
    "BMP": ".bmp",
    "TIFF": ".tif",
    "OPEN_EXR": ".exr",
    "HDR": ".hdr",
}


def nom_de_fichier_d_image(nom: str, chemin: str, format_image: str) -> str:
    """Le nom de fichier qu'une image de Blender doit porter dans le FBX pour
    qu'Unity la lise : celui de `chemin` s'il finit par une extension d'image,
    sinon `nom` suivi de l'extension de son format. Une image tirée d'un GLB (la
    texture de Meshy) n'a qu'un nom, sans extension. Rend "" quand le chemin
    convient déjà, ou quand le format n'a pas d'extension connue."""
    connues = set(EXTENSIONS_DES_IMAGES.values()) | {".jpeg", ".tiff"}
    # Un chemin de Blender commence par « // » : il se lit à la façon d'un chemin POSIX, jamais comme un partage réseau.
    if posixpath.splitext(chemin.replace("\\", "/"))[1].lower() in connues:
        return ""
    extension = EXTENSIONS_DES_IMAGES.get(format_image.upper(), "")
    if not extension:
        return ""
    base = posixpath.basename(nom.replace("\\", "/")).strip() or "texture"
    return base if posixpath.splitext(base)[1].lower() == extension else base + extension


def est_couleur_danger(rgb: tuple[float, float, float], reglages: ReglagesAssets) -> bool:
    """Vrai si cette couleur RGB (composantes dans [0 ; 1]) tombe dans la plage
    du vert spectral réservée aux attaques ennemies (`[danger]` de
    reglages.toml). La plage peut traverser 0° (teinte min > teinte max)."""
    r, g, b = (min(max(float(c), 0.0), 1.0) for c in rgb)
    h, s, v = colorsys.rgb_to_hsv(r, g, b)
    teinte_deg = h * 360.0
    if s < reglages.danger_saturation_min or v < reglages.danger_valeur_min:
        return False
    tmin, tmax = reglages.danger_teinte_min_deg, reglages.danger_teinte_max_deg
    if tmin > tmax:
        return teinte_deg >= tmin or teinte_deg <= tmax
    return tmin <= teinte_deg <= tmax


def verifier_rapport_3d(rapport: dict, reglages: ReglagesAssets | None = None, *,
                        categorie: str = "3d", classe: str = "decor",
                        effet_joueur: bool = False, gestes_a_part: bool = False) -> list[str]:
    """Contrôle déterministe de `rapport-3d.json` produit par Blender.
    `gestes_a_part` : le rapport est celui du corps d'un personnage dont
    chaque geste est un fichier à part (Meshy), jugé dans Unity ; ses clips
    (une pose de repos d'une image) ne sont pas des gestes."""
    reglages = reglages or charger()
    fautes: list[str] = []
    if not isinstance(rapport, dict):
        return ["rapport 3D mal formé (objet attendu)"]
    triangles = rapport.get("triangles")
    if not isinstance(triangles, int) or triangles <= 0:
        fautes.append(f"maillage vide ou invalide : triangles={triangles!r}")
    else:
        budget = reglages.budget_triangles(classe)
        if triangles > budget:
            fautes.append(f"budget triangles dépassé pour `{classe}` : {triangles} > {budget}")
    dims = rapport.get("dimensions_m")
    if not isinstance(dims, list) or len(dims) != 3 or not all(isinstance(d, (int, float)) for d in dims):
        fautes.append("dimensions_m absentes ou invalides (liste [x, y, z] attendue)")
    else:
        plus_grande = max(float(d) for d in dims)
        if plus_grande < reglages.taille_min_m or plus_grande > reglages.taille_max_m:
            fautes.append(f"dimensions hors échelle : max={plus_grande:.3f} m hors "
                          f"[{reglages.taille_min_m} ; {reglages.taille_max_m}] m")
    pivot_z = rapport.get("pivot_z_min_m")
    if not isinstance(pivot_z, (int, float)):
        fautes.append("pivot_z_min_m absent du rapport 3D")
    elif abs(float(pivot_z)) > reglages.tolerance_pivot_z_m:
        fautes.append(f"pivot non posé au sol : z_min={pivot_z:.3f} m (tolérance ±{reglages.tolerance_pivot_z_m} m)")
    if not rapport.get("uv_present"):
        fautes.append("aucune couche UV trouvée sur le maillage exporté")
    materiaux = rapport.get("materiaux") or []
    if not materiaux:
        fautes.append("aucun matériau assigné au maillage")
    if effet_joueur:
        for mat in materiaux:
            couleur = mat.get("couleur_rgb") if isinstance(mat, dict) else None
            if isinstance(couleur, list) and len(couleur) == 3 and est_couleur_danger(tuple(couleur), reglages):
                fautes.append(f"matériau `{mat.get('nom', '?')}` utilise la couleur réservée au danger ennemi")
    if categorie == "animation":
        os_compte = rapport.get("os", 0)
        if not isinstance(os_compte, int) or os_compte < reglages.os_min:
            fautes.append(f"armature insuffisante : {os_compte} os (< {reglages.os_min})")
        clips = [] if gestes_a_part else rapport.get("animations") or []
        if not clips and not gestes_a_part:
            fautes.append("aucun clip d'animation trouvé dans le fichier")
        for clip in clips:
            duree = clip.get("duree_s") if isinstance(clip, dict) else None
            nom = clip.get("nom", "?") if isinstance(clip, dict) else "?"
            if not isinstance(duree, (int, float)) or not (reglages.duree_anim_min_s <= duree <= reglages.duree_anim_max_s):
                fautes.append(f"animation `{nom}` : durée {duree!r} s hors "
                              f"[{reglages.duree_anim_min_s} ; {reglages.duree_anim_max_s}] s")
    return fautes


# ------------------------------------------- exécution dans Blender (`bpy`)
def _executer_dans_blender(argv: list[str]) -> int:
    import math
    import bpy
    import bmesh
    from mathutils import Vector

    racine_repo = Path(__file__).resolve().parents[2]
    if str(racine_repo) not in sys.path:
        sys.path.insert(0, str(racine_repo))
    from outils.assets.reglages import charger as charger_reglages

    reglages = charger_reglages()
    parser = argparse.ArgumentParser(prog="blender_pipeline")
    parser.add_argument("--script", type=Path)
    parser.add_argument("--entree", type=Path)
    parser.add_argument("--sortie-fbx", type=Path, required=True)
    parser.add_argument("--sortie-blend", type=Path)
    parser.add_argument("--sortie-apercu", type=Path)
    parser.add_argument("--sortie-rapport", type=Path, required=True)
    parser.add_argument("--classe", default="decor")
    parser.add_argument("--hauteur-cible", type=float)
    parser.add_argument("--budget-triangles", type=int)
    parser.add_argument("--lods", action="store_true")
    args = parser.parse_args(argv)

    # Scène vide avant construction ou import.
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    if args.script is not None:
        code = args.script.read_text(encoding="utf-8")
        exec(compile(code, str(args.script), "exec"), {"__name__": "__main__", "__file__": str(args.script)})
    elif args.entree is not None:
        ext = args.entree.suffix.lower()
        if ext in (".glb", ".gltf"):
            bpy.ops.import_scene.gltf(filepath=str(args.entree))
        elif ext == ".fbx":
            bpy.ops.import_scene.fbx(filepath=str(args.entree))
        elif ext == ".obj":
            bpy.ops.wm.obj_import(filepath=str(args.entree))
        elif ext == ".blend":
            bpy.ops.wm.open_mainfile(filepath=str(args.entree))
        else:
            raise ValueError(f"format 3D non supporté : {ext}")

    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    armatures = [o for o in bpy.data.objects if o.type == "ARMATURE"]
    if not meshes:
        raise RuntimeError("aucun maillage produit dans la scène Blender")

    # 1. Nettoyage géométrique et recalcul des normales.
    for obj in meshes:
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0001)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(obj.data)
        bm.free()
        obj.data.update()

    # 2. Normalisation échelle et pivot au sol (sans casser une armature existante).
    racines = [o for o in bpy.data.objects if o.parent is None and o.type in ("MESH", "ARMATURE")]
    bpy.context.view_layer.update()

    def _bornes():
        coins = [obj.matrix_world @ Vector(c) for obj in meshes for c in obj.bound_box]
        return (
            Vector((min(c.x for c in coins), min(c.y for c in coins), min(c.z for c in coins))),
            Vector((max(c.x for c in coins), max(c.y for c in coins), max(c.z for c in coins))),
        )

    bmin, bmax = _bornes()
    hauteur = bmax.z - bmin.z
    if args.hauteur_cible and hauteur > 1e-5:
        facteur = args.hauteur_cible / hauteur
        for r in racines:
            r.scale = tuple(s * facteur for s in r.scale)
        bpy.context.view_layer.update()
        bmin, bmax = _bornes()

    decalage = Vector(((bmin.x + bmax.x) * 0.5, (bmin.y + bmax.y) * 0.5, bmin.z))
    for r in racines:
        r.location = r.location - decalage
    bpy.context.view_layer.update()

    if not armatures:
        bpy.ops.object.select_all(action="DESELECT")
        for obj in meshes:
            obj.select_set(True)
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
            obj.select_set(False)

    # 3. Contrôle du budget triangles et décimation si nécessaire.
    budget = args.budget_triangles or reglages.budget_triangles(args.classe)

    def _compter_triangles(objets) -> int:
        total = 0
        for obj in objets:
            obj.data.calc_loop_triangles()
            total += len(obj.data.loop_triangles)
        return total

    total_tris = _compter_triangles(meshes)
    if total_tris > budget:
        ratio = max(0.05, (budget * 0.92) / total_tris)
        for obj in meshes:
            mod = obj.modifiers.new(name="DecimateBudget", type="DECIMATE")
            mod.ratio = ratio
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.modifier_apply(modifier=mod.name)
        total_tris = _compter_triangles(meshes)

    # 4. Dépliage UV automatique si absent et matériau par défaut si nu.
    for obj in meshes:
        if not obj.data.uv_layers:
            bpy.ops.object.select_all(action="DESELECT")
            obj.select_set(True)
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.mode_set(mode="EDIT")
            bpy.ops.mesh.select_all(action="SELECT")
            bpy.ops.uv.smart_project(angle_limit=math.radians(reglages.angle_uv_deg))
            bpy.ops.object.mode_set(mode="OBJECT")
        if not obj.data.materials:
            mat = bpy.data.materials.new(name=f"{obj.name}_Mat")
            mat.use_nodes = True
            obj.data.materials.append(mat)

    # 5. Génération de LODs optionnels pour Unity LODGroup.
    if args.lods and not armatures:
        base_meshes = list(meshes)
        for idx, ratio in enumerate(reglages.ratios_lod, start=1):
            for obj in base_meshes:
                copie = obj.copy()
                copie.data = obj.data.copy()
                copie.name = f"{obj.name}_LOD{idx}"
                scene.collection.objects.link(copie)
                mod = copie.modifiers.new(name="DecimateLOD", type="DECIMATE")
                mod.ratio = ratio
                bpy.context.view_layer.objects.active = copie
                bpy.ops.object.modifier_apply(modifier=mod.name)

    # 6. Export FBX prêt pour Unity 6 + sauvegarde .blend source.
    # Chaque image porte dans le FBX un nom de fichier à l'extension de son
    # format : celle d'un GLB n'a qu'un nom, et Unity n'en ferait pas une texture.
    for image in bpy.data.images:
        if image.source != "FILE" and image.packed_file is None:
            continue
        nom = nom_de_fichier_d_image(image.name, image.filepath_raw, image.file_format)
        if nom:
            image.filepath_raw = "//" + nom
    args.sortie_fbx.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=str(args.sortie_fbx),
        use_selection=False,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=not bool(armatures),
        use_mesh_modifiers=True,
        bake_anim=bool(armatures),
        # Les textures (celles d'un modèle importé de Meshy) voyagent dans le FBX :
        # `Larsen.IntegrationStudio` les en extrait, aucune ne reste derrière un
        # chemin absent.
        path_mode="COPY",
        embed_textures=True,
    )
    if args.sortie_blend is not None:
        args.sortie_blend.parent.mkdir(parents=True, exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=str(args.sortie_blend))

    # 7. Rendu aperçu 3/4 (Workbench : rapide et fiable avec ou sans GPU).
    if args.sortie_apercu is not None:
        bmin, bmax = _bornes()
        centre = (bmin + bmax) * 0.5
        rayon = max((bmax - bmin).length * 0.5, 0.5)
        cam_data = bpy.data.cameras.new("ApercuCam")
        cam_obj = bpy.data.objects.new("ApercuCam", cam_data)
        scene.collection.objects.link(cam_obj)
        scene.camera = cam_obj
        cam_obj.location = centre + Vector((rayon * 2.1, -rayon * 2.1, rayon * 1.25))
        direction = centre - cam_obj.location
        cam_obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        scene.render.engine = "BLENDER_WORKBENCH"
        # Un modèle texturé se montre avec ses textures ; sans image, les couleurs de ses matières.
        if any(img.users and img.size[0] > 0 for img in bpy.data.images):
            scene.display.shading.color_type = "TEXTURE"
        else:
            scene.display.shading.color_type = "MATERIAL"
        scene.render.resolution_x = reglages.turntable_largeur
        scene.render.resolution_y = reglages.turntable_hauteur
        scene.render.image_settings.file_format = "PNG"
        args.sortie_apercu.parent.mkdir(parents=True, exist_ok=True)
        scene.render.filepath = str(args.sortie_apercu)
        bpy.ops.render.render(write_still=True)

    # 8. Rapport déterministe pour `verifier_rapport_3d`.
    bmin, bmax = _bornes()
    dims = [round(float(bmax[i] - bmin[i]), 4) for i in range(3)]
    materiaux_rapport = []
    for mat in bpy.data.materials:
        rgb = [0.5, 0.5, 0.5]
        if mat.use_nodes and mat.node_tree:
            bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
            if bsdf is not None:
                val = bsdf.inputs["Base Color"].default_value
                rgb = [round(float(val[0]), 4), round(float(val[1]), 4), round(float(val[2]), 4)]
        materiaux_rapport.append({"nom": mat.name, "couleur_rgb": rgb})
    fps = scene.render.fps or reglages.ips_cible
    animations_rapport = []
    for action in bpy.data.actions:
        debut, fin = action.frame_range
        animations_rapport.append({"nom": action.name, "duree_s": round(max(0.0, (fin - debut) / fps), 4)})
    rapport = {
        "triangles": total_tris,
        "sommets": sum(len(o.data.vertices) for o in meshes),
        "maillages": len(meshes),
        "dimensions_m": dims,
        "pivot_z_min_m": round(float(bmin.z), 4),
        "uv_present": all(bool(o.data.uv_layers) for o in meshes),
        "materiaux": materiaux_rapport,
        "os": sum(len(a.data.bones) for a in armatures),
        "animations": animations_rapport,
    }
    args.sortie_rapport.parent.mkdir(parents=True, exist_ok=True)
    args.sortie_rapport.write_text(json.dumps(rapport, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    apres = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    sys.exit(_executer_dans_blender(apres))
