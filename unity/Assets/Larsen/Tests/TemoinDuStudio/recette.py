"""Le témoin du Studio : un FBX tel que le Studio en livre, fabriqué par Blender sans rien dessiner à la main.

    blender -b --factory-startup --python recette.py [-- <dossier de sortie>]

Deux boules lissées posées au sol, chacune de sa matière :
  - « Peinte » porte une texture de 8 × 8 pixels, deux tons froids en damier, embarquée dans le FBX comme celle d'un
    modèle de Meshy ;
  - « Unie » n'a que son ton, sans texture.
L'export reprend les réglages de `outils/assets/blender_pipeline.py` : les textures sont copiées dans le FBX. Il écrit à
côté de lui (ou dans le dossier donné), et rien d'autre, l'image passant par un dossier temporaire :
  - `temoin-studio.fbx` : la texture nommée `Peinte.png` ;
  - `temoin-studio-sans-extension.fbx` : la même, embarquée sous le seul nom `Peinte`, sans extension, comme Blender
    nomme l'image d'un GLB qu'on ne renomme pas.
"""

import sys
import tempfile
from pathlib import Path

import bpy

NOM = "temoin-studio"
NOM_SANS_EXTENSION = "temoin-studio-sans-extension"
COTE_PX = 8
# Les deux tons du damier, tels que l'image les écrit : froids, loin de la couleur du danger.
TON_SOMBRE = (0.2, 0.3, 0.55, 1.0)
TON_CLAIR = (0.75, 0.8, 0.9, 1.0)
# Le ton de la boule unie, tel que Blender l'écrit dans le FBX.
TON_UNI = (0.3, 0.42, 0.5, 1.0)
RAYON_M = 0.5


def dossier_de_sortie():
    argv = sys.argv
    if "--" in argv and len(argv) > argv.index("--") + 1:
        return Path(argv[argv.index("--") + 1]).resolve()
    return Path(__file__).resolve().parent


def principe(matiere):
    if not matiere.node_tree:
        matiere.use_nodes = True
    return next(n for n in matiere.node_tree.nodes if n.type == "BSDF_PRINCIPLED")


def image_du_damier(dossier):
    image = bpy.data.images.new("Peinte", COTE_PX, COTE_PX, alpha=False)
    pixels = []
    for y in range(COTE_PX):
        for x in range(COTE_PX):
            pixels.extend(TON_SOMBRE if (x // 2 + y // 2) % 2 == 0 else TON_CLAIR)
    image.pixels = pixels
    image.filepath_raw = str(dossier / "Peinte.png")
    image.file_format = "PNG"
    image.save()
    return image


def matiere_peinte(image):
    matiere = bpy.data.materials.new("Peinte")
    bsdf = principe(matiere)
    texture = matiere.node_tree.nodes.new("ShaderNodeTexImage")
    texture.image = image
    texture.interpolation = "Closest"
    matiere.node_tree.links.new(texture.outputs["Color"], bsdf.inputs["Base Color"])
    return matiere


def matiere_unie():
    matiere = bpy.data.materials.new("Unie")
    principe(matiere).inputs["Base Color"].default_value = TON_UNI
    matiere.diffuse_color = TON_UNI
    return matiere


def boule(nom, x, matiere):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=RAYON_M, location=(x, 0, RAYON_M))
    objet = bpy.context.active_object
    objet.name = nom
    objet.data.name = nom
    objet.data.materials.append(matiere)
    bpy.ops.object.shade_smooth()
    return objet


def exporter(chemin):
    bpy.ops.export_scene.fbx(
        filepath=str(chemin),
        use_selection=False,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        use_mesh_modifiers=True,
        bake_anim=False,
        path_mode="COPY",
        embed_textures=True,
    )


def main():
    sortie = dossier_de_sortie()
    sortie.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    with tempfile.TemporaryDirectory() as temporaire:
        image = image_du_damier(Path(temporaire))
        boule("Peinte", -0.7, matiere_peinte(image))
        boule("Unie", 0.7, matiere_unie())
        exporter(sortie / (NOM + ".fbx"))
        # Sans chemin, une image empaquetée s'exporte sous son seul nom.
        image.pack()
        image.filepath_raw = ""
        exporter(sortie / (NOM_SANS_EXTENSION + ".fbx"))


main()
