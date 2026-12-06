"""Le corps témoin du chemin des modèles, fabriqué par Blender sans rien dessiner à la main.

    blender -b --factory-startup --python recette.py [-- <dossier de sortie>]

Il fabrique un squelette humanoïde en T, aux noms d'os de Mixamo, un corps lissé fait de volumes simples, chaque volume
pesé à un seul os, une matière « Temoin » d'un ton froid, et une marche sur place d'une seconde dont la dernière clé est
la première. Il écrit, à côté de lui (ou dans le dossier donné) :
  - `temoin.fbx` : le corps et son squelette, sans animation ;
  - `temoin@marche.fbx` : le squelette seul et la marche cuite.
Aucun os de bout n'est exporté : le squelette est celui qu'Unity relie à un humanoïde.
"""

import math
import sys
from pathlib import Path

import bpy
from mathutils import Euler, Vector

NOM = "temoin"
GESTE = "marche"
IMAGES_PAR_SECONDE = 30
# La marche dure une seconde : de l'image 1 à l'image 31, qui reprend la pose de l'image 1.
PREMIERE_IMAGE = 1
DERNIERE_IMAGE = PREMIERE_IMAGE + IMAGES_PAR_SECONDE
# Le ton froid du témoin, en linéaire : un bleu d'acier, loin de la couleur du danger.
TON = (0.25, 0.38, 0.6, 1.0)

# Les os : nom, parent, tête, queue, en mètres, le personnage debout face à -Y, sa gauche en +X.
OS = [
    ("Hips", None, (0, 0, 0.95), (0, 0, 1.05)),
    ("Spine", "Hips", (0, 0, 1.05), (0, 0, 1.2)),
    ("Spine1", "Spine", (0, 0, 1.2), (0, 0, 1.33)),
    ("Spine2", "Spine1", (0, 0, 1.33), (0, 0, 1.46)),
    ("Neck", "Spine2", (0, 0, 1.5), (0, 0, 1.6)),
    ("Head", "Neck", (0, 0, 1.6), (0, 0, 1.82)),
]
for cote, signe in (("Left", 1), ("Right", -1)):
    OS += [
        (cote + "Shoulder", "Spine2", (signe * 0.04, 0, 1.44), (signe * 0.17, 0, 1.44)),
        (cote + "Arm", cote + "Shoulder", (signe * 0.17, 0, 1.44), (signe * 0.44, 0, 1.44)),
        (cote + "ForeArm", cote + "Arm", (signe * 0.44, 0, 1.44), (signe * 0.69, 0, 1.44)),
        (cote + "Hand", cote + "ForeArm", (signe * 0.69, 0, 1.44), (signe * 0.8, 0, 1.44)),
        (cote + "UpLeg", "Hips", (signe * 0.1, 0, 0.93), (signe * 0.1, 0, 0.51)),
        (cote + "Leg", cote + "UpLeg", (signe * 0.1, 0, 0.51), (signe * 0.1, 0, 0.09)),
        (cote + "Foot", cote + "Leg", (signe * 0.1, 0, 0.09), (signe * 0.1, -0.12, 0.03)),
        (cote + "ToeBase", cote + "Foot", (signe * 0.1, -0.12, 0.03), (signe * 0.1, -0.2, 0.03)),
    ]

# Les volumes du corps : la forme, l'os qui la porte, son milieu, ses demi-dimensions (x, y, z).
VOLUMES = [
    ("sphere", "Hips", (0, 0, 0.98), (0.17, 0.12, 0.12)),
    ("sphere", "Spine", (0, 0, 1.13), (0.15, 0.1, 0.12)),
    ("sphere", "Spine1", (0, 0, 1.27), (0.17, 0.11, 0.12)),
    ("sphere", "Spine2", (0, 0, 1.39), (0.2, 0.12, 0.11)),
    ("cylindre", "Neck", (0, 0, 1.55), (0.05, 0.05, 0.06)),
    ("sphere", "Head", (0, -0.01, 1.7), (0.1, 0.11, 0.12)),
]
for cote, signe in (("Left", 1), ("Right", -1)):
    VOLUMES += [
        ("sphere", cote + "Shoulder", (signe * 0.16, 0, 1.44), (0.07, 0.07, 0.07)),
        ("cylindre_x", cote + "Arm", (signe * 0.305, 0, 1.44), (0.135, 0.05, 0.05)),
        ("sphere", cote + "ForeArm", (signe * 0.44, 0, 1.44), (0.05, 0.05, 0.05)),
        ("cylindre_x", cote + "ForeArm", (signe * 0.565, 0, 1.44), (0.125, 0.042, 0.042)),
        ("sphere", cote + "Hand", (signe * 0.75, 0, 1.44), (0.06, 0.035, 0.05)),
        ("cylindre", cote + "UpLeg", (signe * 0.1, 0, 0.72), (0.075, 0.075, 0.21)),
        ("sphere", cote + "Leg", (signe * 0.1, 0, 0.51), (0.065, 0.065, 0.065)),
        ("cylindre", cote + "Leg", (signe * 0.1, 0, 0.3), (0.058, 0.058, 0.21)),
        ("sphere", cote + "Foot", (signe * 0.1, -0.07, 0.05), (0.055, 0.12, 0.045)),
    ]


def dossier_de_sortie() -> Path:
    if "--" in sys.argv:
        apres = sys.argv[sys.argv.index("--") + 1:]
        if apres:
            return Path(apres[0]).resolve()
    return Path(__file__).resolve().parent


def vider_la_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = IMAGES_PAR_SECONDE
    scene.frame_start = PREMIERE_IMAGE
    scene.frame_end = DERNIERE_IMAGE
    scene.frame_set(PREMIERE_IMAGE)


def fabriquer_le_squelette():
    donnees = bpy.data.armatures.new(NOM)
    squelette = bpy.data.objects.new(NOM, donnees)
    bpy.context.scene.collection.objects.link(squelette)
    bpy.context.view_layer.objects.active = squelette
    bpy.ops.object.mode_set(mode="EDIT")
    for nom, parent, tete, queue in OS:
        os_ = donnees.edit_bones.new(nom)
        os_.head = Vector(tete)
        os_.tail = Vector(queue)
        os_.roll = 0
        if parent is not None:
            os_.parent = donnees.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    return squelette


def fabriquer_un_volume(forme, milieu, demi):
    if forme == "sphere":
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=1, location=milieu)
    else:
        bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=1, depth=2, location=milieu)
    objet = bpy.context.active_object
    if forme == "cylindre_x":
        objet.rotation_euler = Euler((0, math.radians(90), 0))
        objet.scale = (demi[2], demi[1], demi[0])
    else:
        objet.scale = demi
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    # Un cylindre garde ses bords francs aux bouchons ; le reste se lisse.
    bpy.ops.object.shade_smooth()
    return objet


def fabriquer_le_corps(squelette):
    matiere = bpy.data.materials.new("Temoin")
    matiere.diffuse_color = TON
    fond = matiere.node_tree.nodes.get("Principled BSDF")
    if fond is not None:
        fond.inputs["Base Color"].default_value = TON

    morceaux = []
    for forme, os_, milieu, demi in VOLUMES:
        objet = fabriquer_un_volume(forme, milieu, demi)
        groupe = objet.vertex_groups.new(name=os_)
        groupe.add(list(range(len(objet.data.vertices))), 1.0, "REPLACE")
        morceaux.append(objet)

    bpy.ops.object.select_all(action="DESELECT")
    for objet in morceaux:
        objet.select_set(True)
    bpy.context.view_layer.objects.active = morceaux[0]
    bpy.ops.object.join()
    corps = bpy.context.active_object
    corps.name = NOM + "_corps"
    corps.data.name = NOM + "_corps"
    corps.data.materials.clear()
    corps.data.materials.append(matiere)

    corps.parent = squelette
    modificateur = corps.modifiers.new("Squelette", "ARMATURE")
    modificateur.object = squelette
    return corps


def cle(squelette, image, rotations, hauteur):
    """Pose `rotations` (os : angles en degrés autour des axes propres de l'os) et la hauteur du bassin, puis les fige
    à `image`. Les os non nommés reviennent au repos."""
    for pb in squelette.pose.bones:
        pb.rotation_mode = "XYZ"
        angles = rotations.get(pb.name, (0, 0, 0))
        pb.rotation_euler = Euler(tuple(math.radians(a) for a in angles), "XYZ")
        pb.keyframe_insert("rotation_euler", frame=image)
        if pb.name == "Hips":
            pb.location = Vector((0, hauteur, 0))
            pb.keyframe_insert("location", frame=image)


def pose_de_marche(phase):
    """La pose de la marche sur place à `phase` (0 à 1) : les jambes se lèvent l'une après l'autre, les bras descendus
    balancent à l'opposé, le bassin monte au passage d'une jambe à l'autre."""
    s = math.sin(2 * math.pi * phase)
    gauche = max(0.0, s)
    droite = max(0.0, -s)
    # Les bras en T descendent le long du corps (autour de l'axe propre X de l'os), puis balancent d'avant en arrière (autour de son axe propre Y,
    # qui est l'axe de gauche à droite du corps au repos).
    descente = 70
    balancement = 20 * s
    rotations = {
        "LeftUpLeg": (-40 * gauche, 0, 0),
        "LeftLeg": (70 * gauche, 0, 0),
        "LeftFoot": (-20 * gauche, 0, 0),
        "RightUpLeg": (-40 * droite, 0, 0),
        "RightLeg": (70 * droite, 0, 0),
        "RightFoot": (-20 * droite, 0, 0),
        "LeftArm": (-descente, balancement, 0),
        "RightArm": (-descente, balancement, 0),
        "LeftForeArm": (0, 0, -15),
        "RightForeArm": (0, 0, 15),
        "Spine1": (0, 4 * s, 0),
        "Head": (0, -3 * s, 0),
    }
    hauteur = 0.03 * abs(s)
    return rotations, hauteur


def fabriquer_la_marche(squelette):
    action = bpy.data.actions.new(GESTE)
    squelette.animation_data_create()
    squelette.animation_data.action = action
    bpy.context.view_layer.objects.active = squelette
    bpy.ops.object.mode_set(mode="POSE")
    for i in range(0, IMAGES_PAR_SECONDE + 1, IMAGES_PAR_SECONDE // 6):
        phase = (i % IMAGES_PAR_SECONDE) / IMAGES_PAR_SECONDE
        rotations, hauteur = pose_de_marche(phase)
        cle(squelette, PREMIERE_IMAGE + i, rotations, hauteur)
    bpy.ops.object.mode_set(mode="OBJECT")
    return action



def exporter(chemin, objets, avec_animation):
    bpy.ops.object.select_all(action="DESELECT")
    for objet in objets:
        objet.select_set(True)
    bpy.context.view_layer.objects.active = objets[0]
    bpy.ops.export_scene.fbx(
        filepath=str(chemin),
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        use_mesh_modifiers=False,
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        bake_anim=avec_animation,
        bake_anim_use_all_actions=False,
        bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0,
    )


def main():
    sortie = dossier_de_sortie()
    sortie.mkdir(parents=True, exist_ok=True)
    vider_la_scene()
    squelette = fabriquer_le_squelette()
    corps = fabriquer_le_corps(squelette)

    exporter(sortie / (NOM + ".fbx"), [squelette, corps], avec_animation=False)

    fabriquer_la_marche(squelette)
    exporter(sortie / (NOM + "@" + GESTE + ".fbx"), [squelette], avec_animation=True)
    print("TEMOIN : écrit dans " + str(sortie))


if __name__ == "__main__":
    main()
