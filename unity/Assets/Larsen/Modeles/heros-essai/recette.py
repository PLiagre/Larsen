"""Le corps d'essai du héros, ses neuf gestes et ses trois gestes facultatifs, fabriqués par Blender sans rien dessiner à
la main.

    blender -b --factory-startup --python recette.py [-- <dossier de sortie>]

Il fabrique le squelette humanoïde en T du témoin (noms d'os de Mixamo), un corps lissé fait de volumes simples, chacun
pesé à un seul os, et une lame (pommeau, fusée, garde, lame d'environ 0,9 m) pesée tout entière sur la main droite. Deux
matières : « HerosEssai », d'un bleu d'acier sombre, et « Lame », d'un acier clair ; aucune n'est verte, la couleur du
danger. Il écrit, à côté de lui (ou dans le dossier donné) :
  - `heros-essai.fbx` : le corps et son squelette, sans animation ;
  - `heros-essai@<geste>.fbx` : le squelette seul et un geste cuit, à 60 images par seconde, pour chacun des neuf gestes
    et des trois facultatifs (le revers du deuxième coup, le coup lourd du troisième, la fente du coup de dash) ;
  - `calage.txt` : une ligne par geste, s'il boucle, les mètres d'un cycle de course, les instants d'un coup ou d'une garde ;
  - `provenance.txt` : l'outil, la formule et la date.
Chaque geste se joue sur place : le bassin ne bouge que sur la verticale. Sa durée est celle de `GESTES`, arrondie à
l'image ; une boucle finit sur sa première pose.

Une pose se décrit par le bassin (sa hauteur et son orientation), le torse et la tête (relatifs à ce qui les porte), la
place des poignets et la direction de la lame (dans le repère du torse), et la place des chevilles (au sol). Les bras et
les jambes en sont tirés par une résolution à deux os, le coude et le genou pliés dans leur plan.

Rejouée, la recette réécrit les mêmes octets : l'export FBX tire ses identifiants du hachage des noms, que Python
brouille à chaque lancement, et date son en-tête de l'heure. La recette se relance donc avec un hachage fixe, et l'en-tête
porte la date de la provenance.
"""

import datetime
import math
import os
import subprocess
import sys
from pathlib import Path

import bpy
from mathutils import Euler, Matrix, Quaternion, Vector

NOM = "heros-essai"
IMAGES_PAR_SECONDE = 60
# La date de la provenance, et celle qu'écrit l'en-tête de chaque fichier FBX.
DATE = "2026-12-06"
# Les tons, en linéaire : un bleu d'acier sombre pour le corps, un acier clair pour la lame.
TON_DU_CORPS = (0.2, 0.28, 0.42, 1.0)
TON_DE_LA_LAME = (0.72, 0.76, 0.82, 1.0)

# Les gestes : nom, durée voulue en secondes, s'il boucle, mètres parcourus en un cycle, repère (genre, début, fin).
# Les durées sont celles de `ReglagesDuHeros.asset` ; ce sont des chiffres de départ.
GESTES = [
    ("repos", 2.0, True, None, None),
    ("course", 0.5, True, 3.5, None),
    ("attaque", 0.40, False, None, ("coup", 0.08, 0.18)),
    ("speciale", 0.72, False, None, ("coup", 0.25, 0.37)),
    ("ultime", 0.62, False, None, ("coup", 0.20, 0.32)),
    ("dash", 0.18, False, None, None),
    ("parade", 0.65, False, None, ("garde", 0.06, 0.40)),
    ("coup-recu", 0.20, False, None, None),
    ("chute", 0.40, False, None, None),
    # Les gestes facultatifs : le deuxième et le troisième coup de la suite, et le coup de dash, chacun à la durée et à la
    # fenêtre de son coup (élan, coup, récupération).
    ("attaque-2", 0.34, False, None, ("coup", 0.06, 0.14)),
    ("attaque-3", 0.52, False, None, ("coup", 0.12, 0.22)),
    ("coup-de-dash", 0.32, False, None, ("coup", 0.04, 0.12)),
]

# Les os : nom, parent, tête, queue, en mètres, le personnage debout face à -Y, sa gauche en +X. Ceux du témoin.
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

# Les volumes du corps : la forme, l'os qui la porte, son milieu, ses demi-dimensions (x, y, z). Ceux du témoin.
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

# La lame, dans la main droite au repos (le bras en T) : la poignée traverse le poing d'arrière en avant, la lame pointe
# devant le personnage (-Y), son plat dressé (sa largeur sur Z). Forme, milieu, demi-dimensions, matière.
MAIN_DROITE = (-0.75, 0.0, 1.44)
DIRECTION_DE_LA_LAME = Vector((0, -1, 0))
PIECES_DE_LA_LAME = [
    ("sphere", (-0.75, 0.115, 1.44), (0.032, 0.032, 0.032), "Lame"),
    ("cylindre_y", (-0.75, 0.0, 1.44), (0.021, 0.09, 0.021), "HerosEssai"),
    ("boite", (-0.75, -0.1, 1.44), (0.025, 0.02, 0.13), "Lame"),
]
# La lame elle-même : sa section en losange (demi-épaisseur sur X, demi-largeur sur Z), de la garde au talon de la pointe,
# puis la pointe.
LAME_DEBUT_Y = -0.12
LAME_TALON_Y = -0.9
LAME_POINTE_Y = -1.02
LAME_DEMI_EPAISSEUR = 0.012
LAME_DEMI_LARGEUR = 0.04

# La pole des coudes et des genoux au repos : le coude part vers l'arrière, le genou vers l'avant. C'est elle qui fixe
# l'axe autour duquel ils plient.
POLE_DU_COUDE = Vector((0, 1, 0))
POLE_DU_GENOU = Vector((0, -1, 0))


def dossier_de_sortie() -> Path:
    if "--" in sys.argv:
        apres = sys.argv[sys.argv.index("--") + 1:]
        if apres:
            return Path(apres[0]).resolve()
    return Path(__file__).resolve().parent


# ----- la scène, le squelette, le corps -----

def vider_la_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = IMAGES_PAR_SECONDE
    scene.render.fps_base = 1.0
    scene.frame_start = 0
    scene.frame_set(0)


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


# Les volumes sont écrits sommet par sommet, faces tournées vers l'extérieur : les primitives de Blender ne numérotent
# pas toujours leurs faces dans le même ordre, et le fichier changerait d'une passe à l'autre.
SEGMENTS_DE_LA_SPHERE = 24
ANNEAUX_DE_LA_SPHERE = 12
COTES_DU_CYLINDRE = 20


def sphere_unite():
    s, r = SEGMENTS_DE_LA_SPHERE, ANNEAUX_DE_LA_SPHERE
    sommets = [(0.0, 0.0, 1.0)]
    for k in range(1, r):
        theta = math.pi * k / r
        for j in range(s):
            phi = 2 * math.pi * j / s
            sommets.append((math.sin(theta) * math.cos(phi), math.sin(theta) * math.sin(phi), math.cos(theta)))
    sommets.append((0.0, 0.0, -1.0))
    bas = len(sommets) - 1

    def v(k, j):
        return 1 + (k - 1) * s + j % s

    faces = [(0, v(1, j), v(1, j + 1)) for j in range(s)]
    for k in range(1, r - 1):
        faces += [(v(k, j), v(k + 1, j), v(k + 1, j + 1), v(k, j + 1)) for j in range(s)]
    faces += [(bas, v(r - 1, j + 1), v(r - 1, j)) for j in range(s)]
    return sommets, faces


def cylindre_unite():
    n = COTES_DU_CYLINDRE
    sommets = [(math.cos(2 * math.pi * j / n), math.sin(2 * math.pi * j / n), z) for z in (-1.0, 1.0) for j in range(n)]
    faces = [(j, (j + 1) % n, n + (j + 1) % n, n + j) for j in range(n)]
    faces.append(tuple(n + j for j in range(n)))
    faces.append(tuple(reversed(range(n))))
    return sommets, faces


def boite_unite():
    sommets = [(x, y, z) for z in (-1.0, 1.0) for y in (-1.0, 1.0) for x in (-1.0, 1.0)]
    faces = [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)]
    return sommets, faces


def fabriquer_un_volume(forme, milieu, demi):
    """Les sommets (en place) et les faces d'un volume. Un cylindre a sa longueur sur Z, sur X (`cylindre_x`) ou sur Y
    (`cylindre_y`) ; `demi` est toujours rangé (x, y, z)."""
    if forme == "sphere":
        sommets, faces = sphere_unite()
    elif forme == "boite":
        sommets, faces = boite_unite()
    else:
        sommets, faces = cylindre_unite()
    if forme == "cylindre_x":
        sommets = [(z, y, -x) for x, y, z in sommets]
    elif forme == "cylindre_y":
        sommets = [(x, z, -y) for x, y, z in sommets]
    place = [tuple(m + d * c for m, d, c in zip(milieu, demi, sommet)) for sommet in sommets]
    return place, faces


def fabriquer_la_lame():
    """La lame en losange, de la garde à la pointe."""
    x, _, z = MAIN_DROITE
    t, l = LAME_DEMI_EPAISSEUR, LAME_DEMI_LARGEUR
    section = [(0, l), (t, 0), (0, -l), (-t, 0)]
    sommets = [(x + dx, LAME_DEBUT_Y, z + dz) for dx, dz in section]
    sommets += [(x + dx, LAME_TALON_Y, z + dz) for dx, dz in section]
    sommets.append((x, LAME_POINTE_Y, z))
    faces = [(0, 1, 2, 3)]
    for i in range(4):
        j = (i + 1) % 4
        faces.append((4 + i, 4 + j, j, i))
        faces.append((8, 4 + j, 4 + i))
    return sommets, faces


def matiere(nom, ton):
    m = bpy.data.materials.new(nom)
    m.diffuse_color = ton
    fond = m.node_tree.nodes.get("Principled BSDF") if m.node_tree is not None else None
    if fond is not None:
        fond.inputs["Base Color"].default_value = ton
    return m


def fabriquer_le_corps(squelette):
    matieres = {"HerosEssai": matiere("HerosEssai", TON_DU_CORPS), "Lame": matiere("Lame", TON_DE_LA_LAME)}

    morceaux = []
    for forme, os_, milieu, demi in VOLUMES:
        morceaux.append((fabriquer_un_volume(forme, milieu, demi), os_, "HerosEssai"))
    for forme, milieu, demi, nom_de_matiere in PIECES_DE_LA_LAME:
        morceaux.append((fabriquer_un_volume(forme, milieu, demi), "RightHand", nom_de_matiere))
    morceaux.append((fabriquer_la_lame(), "RightHand", "Lame"))

    # Un seul maillage, les morceaux dans l'ordre de la liste, chacun pesé à son os ; tout est lissé.
    noms_des_matieres = list(matieres)
    sommets, faces, matiere_des_faces, os_des_sommets = [], [], [], []
    for (ses_sommets, ses_faces), os_, nom_de_matiere in morceaux:
        debut = len(sommets)
        sommets += ses_sommets
        os_des_sommets += [os_] * len(ses_sommets)
        faces += [tuple(debut + i for i in face) for face in ses_faces]
        matiere_des_faces += [noms_des_matieres.index(nom_de_matiere)] * len(ses_faces)

    maillage = bpy.data.meshes.new(NOM + "_corps")
    maillage.from_pydata(sommets, [], faces)
    for nom_de_matiere in noms_des_matieres:
        maillage.materials.append(matieres[nom_de_matiere])
    maillage.polygons.foreach_set("material_index", matiere_des_faces)
    maillage.polygons.foreach_set("use_smooth", [True] * len(faces))
    maillage.update()
    corps = bpy.data.objects.new(NOM + "_corps", maillage)
    bpy.context.scene.collection.objects.link(corps)
    for os_ in dict.fromkeys(os_des_sommets):
        groupe = corps.vertex_groups.new(name=os_)
        groupe.add([i for i, o in enumerate(os_des_sommets) if o == os_], 1.0, "REPLACE")

    corps.parent = squelette
    modificateur = corps.modifiers.new("Squelette", "ARMATURE")
    modificateur.object = squelette
    return corps


# ----- les poses -----

class Repos:
    """Le squelette au repos : pour chaque os, sa tête, sa direction, son orientation et son parent."""

    def __init__(self, squelette):
        self.tete, self.direction, self.orientation, self.parent = {}, {}, {}, {}
        for os_ in squelette.data.bones:
            self.tete[os_.name] = os_.head_local.copy()
            self.direction[os_.name] = (os_.tail_local - os_.head_local).normalized()
            self.orientation[os_.name] = os_.matrix_local.to_quaternion()
            self.parent[os_.name] = os_.parent.name if os_.parent else None
        self.ordre = [nom for nom, _, _, _ in OS]

    def longueur(self, os_, enfant):
        return (self.tete[enfant] - self.tete[os_]).length


def rotation(angles):
    """Les angles en degrés autour des axes X (la gauche du personnage), Y (son dos) et Z (le haut), X d'abord."""
    return Euler(tuple(math.radians(a) for a in angles), "XYZ").to_quaternion()


def base(a, b):
    a = a.normalized()
    b = (b - a * a.dot(b)).normalized()
    return Matrix((a, b, a.cross(b))).transposed()


def repere(a0, b0, a, b):
    """La rotation qui porte `a0` sur `a`, et `b0` dans le plan de `a` et `b`."""
    return (base(a, b) @ base(a0, b0).transposed()).to_quaternion()


def axe_de_pliure(direction, pole):
    p = pole - direction * pole.dot(direction)
    return p.normalized().cross(direction).normalized()


def deux_os(debut, cible, l1, l2, pole):
    """La résolution d'un bras ou d'une jambe : la direction du premier os, celle du second, et l'axe de la pliure. Le
    coude (ou le genou) part du côté de `pole` ; une cible hors d'atteinte est ramenée au bout du membre tendu."""
    v = cible - debut
    w = v.normalized()
    d = min(max(v.length, abs(l1 - l2) + 1e-3), l1 + l2 - 1e-3)
    p = pole - w * pole.dot(w)
    if p.length < 1e-6:
        p = w.orthogonal()
    p.normalize()
    a = (l1 * l1 - l2 * l2 + d * d) / (2 * d)
    h = math.sqrt(max(0.0, l1 * l1 - a * a))
    coude = debut + w * a + p * h
    bout = debut + w * d
    return (coude - debut).normalized(), (bout - coude).normalized(), p.cross(w).normalized()


def poser(repos, p):
    """Les rotations de chaque os dans le repère du squelette (l'écart à son repos), et la hauteur ajoutée au bassin."""
    q = {}
    bassin = rotation(p["bassin"])
    torse = bassin @ rotation(p["torse"])
    tete = torse @ rotation(p["tete"])
    q["Hips"] = bassin
    q["Spine"] = bassin.slerp(torse, 1 / 3)
    q["Spine1"] = bassin.slerp(torse, 2 / 3)
    q["Spine2"] = torse
    q["Neck"] = torse.slerp(tete, 0.5)
    q["Head"] = tete
    q["LeftShoulder"] = q["RightShoulder"] = torse

    position = {"Hips": repos.tete["Hips"] + Vector((0, 0, p["dz"]))}

    def tete_de(os_):
        if os_ not in position:
            parent = repos.parent[os_]
            position[os_] = tete_de(parent) + q[parent] @ (repos.tete[os_] - repos.tete[parent])
        return position[os_]

    def du_torse(point):
        return tete_de("Spine2") + torse @ (Vector(point) - repos.tete["Spine2"])

    for cote, main, coude in (("Right", "md", "cd"), ("Left", "mg", "cg")):
        bras, avant, poing = cote + "Arm", cote + "ForeArm", cote + "Hand"
        u, f, n = deux_os(tete_de(bras), du_torse(p[main]), repos.longueur(bras, avant), repos.longueur(avant, poing),
                          torse @ Vector(p[coude]))
        u0 = repos.direction[bras]
        n0 = axe_de_pliure(u0, POLE_DU_COUDE)
        q[bras] = repere(u0, n0, u, n)
        q[avant] = repere(u0, n0, f, n)
        q[poing] = q[avant]

    # La main droite oriente la lame : la lame suit exactement sa direction, le poignet plie juste ce qu'il faut.
    lame = (torse @ Vector(p["lame"])).normalized()
    f = q["RightForeArm"] @ repos.direction["RightForeArm"]
    doigts = f - lame * f.dot(lame)
    if doigts.length < 1e-4:
        doigts = lame.orthogonal()
    q["RightHand"] = repere(DIRECTION_DE_LA_LAME, repos.direction["RightHand"], lame, doigts)

    pivot = Quaternion((0, 0, 1), math.radians(p["pivot"]))
    pieds = rotation(p["pieds"])
    for cote, cheville, signe in (("Left", "pg", 1), ("Right", "pd", -1)):
        cuisse, jambe, pied = cote + "UpLeg", cote + "Leg", cote + "Foot"
        u, f, n = deux_os(tete_de(cuisse), pivot @ Vector(p[cheville]), repos.longueur(cuisse, jambe),
                          repos.longueur(jambe, pied), bassin @ Vector((0.15 * signe, -1, 0)))
        u0 = repos.direction[cuisse]
        n0 = axe_de_pliure(u0, POLE_DU_GENOU)
        q[cuisse] = repere(u0, n0, u, n)
        q[jambe] = repere(u0, n0, f, n)
        q[pied] = pieds
        q[cote + "ToeBase"] = pieds
    return q, p["dz"]


def lerp(a, b, x):
    if isinstance(a, tuple):
        return tuple(u + (v - u) * x for u, v in zip(a, b))
    return a + (b - a) * x


def melange(a, b, x):
    return {cle: lerp(a[cle], b[cle], x) for cle in a}


def pose(depart, **changes):
    nouvelle = dict(depart)
    nouvelle.update(changes)
    return nouvelle


def par_cles(cles, t):
    """La pose à `t` entre des poses clés (instant, pose, allure de l'arrivée) : « doux » ralentit aux deux bouts, « lin »
    garde la même vitesse, pour qu'un coup ne s'arrête pas à mi-course."""
    if t <= cles[0][0]:
        return cles[0][1]
    for (t0, p0, _), (t1, p1, allure) in zip(cles, cles[1:]):
        if t <= t1:
            x = (t - t0) / (t1 - t0)
            if allure == "doux":
                x = x * x * (3 - 2 * x)
            return melange(p0, p1, x)
    return cles[-1][1]


def repos_a(phase):
    """Debout, détendu, la lame basse devant soi ; il respire, le bras gauche balance un peu."""
    s = math.sin(2 * math.pi * phase)
    return {
        "dz": -0.025 - 0.012 * s,
        "bassin": (2.0, 0.0, -8.0),
        "torse": (5.0 + 4.0 * s, 0.0, 6.0),
        "tete": (-3.0 - 3.0 * s, 0.0, 3.0),
        "md": (-0.27, -0.13 + 0.02 * s, 0.99 + 0.02 * s),
        "lame": (-0.1, -0.95, -0.25 + 0.05 * s),
        "cd": (-0.4, 0.6, -0.7),
        "mg": (0.23, -0.04 + 0.05 * s, 0.98 + 0.015 * s),
        "cg": (0.4, 0.6, -0.7),
        "pg": (0.13, -0.05, 0.09),
        "pd": (-0.14, 0.07, 0.09),
        "pieds": (0.0, 0.0, -8.0),
        "pivot": 0.0,
    }


GARDE = repos_a(0.0)


def course_a(phase):
    """Penché en avant, les pieds se relaient sous lui, le bras gauche balance contre la jambe gauche, la lame tenue en
    arrière."""
    s = 2 * math.pi * phase

    def cheville(decalage, x):
        ph = 2 * math.pi * (phase + decalage)
        return (x, -0.32 * math.cos(ph), 0.09 + 0.3 * max(0.0, -math.sin(ph)))

    return {
        "dz": -0.08 + 0.03 * math.cos(2 * s),
        "bassin": (14.0, 0.0, 7.0 * math.sin(s)),
        "torse": (6.0, 0.0, -14.0 * math.sin(s)),
        "tete": (-10.0, 0.0, 7.0 * math.sin(s)),
        "md": (-0.27, 0.12 - 0.1 * math.cos(s), 1.06),
        "lame": (-0.15, 0.85, -0.45),
        "cd": (-0.3, 0.7, -0.6),
        "mg": (0.21, 0.22 * math.cos(s), 1.13 - 0.07 * math.cos(s)),
        "cg": (0.3, 0.7, -0.6),
        "pg": cheville(0.0, 0.11),
        "pd": cheville(0.5, -0.11),
        "pieds": (0.0, 0.0, 7.0 * math.sin(s)),
        "pivot": 0.0,
    }


def cles_attaque(duree, debut, fin):
    """L'entaille de droite à gauche : armé à droite pendant l'élan, la lame est déjà devant lui, à sa droite, au début
    du coup, balaie devant lui, passe à gauche à la fin du coup, puis il revient en garde."""
    arme = pose(GARDE, dz=-0.07, bassin=(6.0, 0.0, -22.0), torse=(6.0, 0.0, -35.0), tete=(0.0, 0.0, 45.0),
                md=(-0.5, -0.05, 1.42), lame=(-0.89, -0.45, 0.3), cd=(-0.3, 0.4, -0.85), mg=(0.28, -0.3, 1.22),
                pg=(0.17, -0.2, 0.09), pd=(-0.16, 0.17, 0.09), pieds=(0.0, 0.0, -22.0))
    # Au début du coup, la lame pointe à une quarantaine de degrés à droite du regard : dans la part de disque du coup.
    entame = pose(arme, dz=-0.075, bassin=(7.0, 0.0, -12.0), torse=(7.0, 0.0, -18.0), tete=(0.0, 0.0, 25.0),
                  md=(-0.42, -0.35, 1.36), lame=(-0.14, -0.99, 0.05), cd=(-0.45, 0.3, -0.8), pieds=(0.0, 0.0, -16.0))
    milieu = pose(entame, dz=-0.08, bassin=(8.0, 0.0, 0.0), torse=(8.0, 0.0, 0.0), tete=(0.0, 0.0, 0.0),
                  md=(-0.15, -0.5, 1.3), lame=(0.29, -0.96, -0.05), cd=(-0.6, 0.2, -0.75), mg=(0.3, 0.1, 1.15),
                  pieds=(0.0, 0.0, -11.0))
    passe = pose(milieu, dz=-0.09, bassin=(10.0, 0.0, 22.0), torse=(8.0, 0.0, 38.0), tete=(0.0, 0.0, -45.0),
                 md=(0.15, -0.33, 1.25), lame=(0.9, -0.2, -0.1), cd=(-0.2, 0.0, -1.0), mg=(0.32, 0.25, 1.1))
    suivi = pose(passe, bassin=(9.0, 0.0, 18.0), torse=(8.0, 0.0, 30.0), tete=(0.0, 0.0, -38.0), md=(0.12, -0.33, 1.2),
                 lame=(0.85, -0.1, -0.25))
    return [(0.0, GARDE, "doux"), (debut * 0.6, arme, "doux"), (debut, entame, "lin"), ((debut + fin) / 2, milieu, "lin"),
            (fin, passe, "lin"), (fin + 0.09, suivi, "doux"), (duree, GARDE, "doux")]


def cles_revers(duree, debut, fin):
    """Le revers, de gauche à droite : la main droite passe devant lui et s'arme à sa gauche pendant l'élan ; au début du
    coup, la lame est déjà devant lui, à sa gauche, puis elle balaie vers sa droite, et il revient en garde."""
    arme = pose(GARDE, dz=-0.07, bassin=(6.0, 0.0, 22.0), torse=(6.0, 0.0, 32.0), tete=(0.0, 0.0, -42.0),
                md=(0.22, -0.28, 1.38), lame=(0.88, -0.42, 0.3), cd=(-0.5, 0.2, -0.8), mg=(0.3, 0.15, 1.05),
                pg=(0.16, 0.17, 0.09), pd=(-0.17, -0.2, 0.09), pieds=(0.0, 0.0, 22.0))
    # Au début du coup, la lame pointe à une quarantaine de degrés à gauche du regard : dans la part de disque du coup.
    entame = pose(arme, dz=-0.075, bassin=(7.0, 0.0, 12.0), torse=(7.0, 0.0, 18.0), tete=(0.0, 0.0, -25.0),
                  md=(0.25, -0.38, 1.34), lame=(0.14, -0.99, 0.05), cd=(-0.6, 0.0, -0.8), pieds=(0.0, 0.0, 16.0))
    milieu = pose(entame, dz=-0.08, bassin=(8.0, 0.0, 0.0), torse=(8.0, 0.0, 0.0), tete=(0.0, 0.0, 0.0),
                  md=(0.02, -0.5, 1.3), lame=(-0.29, -0.96, -0.05), cd=(-0.6, 0.2, -0.75), mg=(0.32, 0.2, 1.08),
                  pieds=(0.0, 0.0, 8.0))
    passe = pose(milieu, dz=-0.09, bassin=(10.0, 0.0, -22.0), torse=(8.0, 0.0, -36.0), tete=(0.0, 0.0, 45.0),
                 md=(-0.38, -0.3, 1.25), lame=(-0.9, -0.22, -0.1), cd=(-0.3, 0.4, -0.85), mg=(0.3, 0.1, 1.12))
    suivi = pose(passe, bassin=(9.0, 0.0, -18.0), torse=(8.0, 0.0, -30.0), tete=(0.0, 0.0, 38.0),
                 md=(-0.36, -0.26, 1.2), lame=(-0.85, -0.1, -0.25))
    return [(0.0, GARDE, "doux"), (debut * 0.6, arme, "doux"), (debut, entame, "lin"), ((debut + fin) / 2, milieu, "lin"),
            (fin, passe, "lin"), (fin + 0.08, suivi, "doux"), (duree, GARDE, "doux")]


def cles_coup_lourd(duree, debut, fin):
    """Le coup lourd, d'une main : pendant l'élan, la lame se lève derrière sa tête, le bras gauche tendu devant lui ; au
    début du coup, elle a basculé devant lui, encore haute et inclinée vers l'avant ; il l'abat jusqu'à ses genoux à la
    fin du coup, plié sur sa jambe avant, puis revient en garde."""
    leve = pose(GARDE, dz=0.0, bassin=(-6.0, 0.0, -10.0), torse=(-14.0, 0.0, -15.0), tete=(-8.0, 0.0, 10.0),
                md=(-0.15, 0.1, 1.85), lame=(-0.1, 0.7, 0.7), cd=(-0.9, 0.1, 0.4), mg=(0.42, -0.2, 1.3),
                cg=(0.8, 0.3, -0.5), pg=(0.15, -0.22, 0.09), pd=(-0.15, 0.18, 0.09), pieds=(0.0, 0.0, -10.0))
    # Au début du coup, la lame a basculé devant lui, inclinée vers l'avant : elle se lit au sol, dans la part de disque.
    bascule = pose(leve, dz=-0.03, bassin=(2.0, 0.0, -6.0), torse=(0.0, 0.0, -6.0), tete=(-5.0, 0.0, 4.0),
                   md=(-0.18, -0.25, 1.8), lame=(-0.15, -0.75, 0.64), cd=(-0.9, 0.3, 0.0))
    abat = pose(bascule, dz=-0.12, bassin=(12.0, 0.0, -3.0), torse=(14.0, 0.0, -3.0), tete=(-8.0, 0.0, 2.0),
                md=(-0.15, -0.5, 1.45), lame=(-0.1, -0.98, 0.15), cd=(-0.8, 0.4, -0.3), mg=(0.45, 0.0, 1.15))
    frappe = pose(abat, dz=-0.26, bassin=(18.0, 0.0, 0.0), torse=(12.0, 0.0, 0.0), tete=(-12.0, 0.0, 0.0),
                  md=(-0.14, -0.48, 1.05), lame=(-0.05, -0.97, 0.1), cd=(-0.6, 0.5, -0.4), mg=(0.45, 0.1, 1.0),
                  pg=(0.17, -0.38, 0.09), pd=(-0.17, 0.32, 0.09), pieds=(0.0, 0.0, 0.0))
    tenue = pose(frappe, dz=-0.24, bassin=(16.0, 0.0, 0.0), md=(-0.14, -0.45, 1.08), lame=(-0.05, -0.97, 0.14))
    return [(0.0, GARDE, "doux"), (debut * 0.7, leve, "doux"), (debut, bascule, "lin"), ((debut + fin) / 2, abat, "lin"),
            (fin, frappe, "lin"), (fin + 0.12, tenue, "doux"), (duree, GARDE, "doux")]


def cles_fente(duree, debut, fin):
    """La fente du coup de dash : il sort du dash ramassé, bas, la lame tenue près de la hanche droite ; au début du coup,
    la lame pointe déjà droit devant lui ; il se fend sur sa jambe avant, le bras tendu, la lame droit devant, puis se
    redresse en garde."""
    ramasse = pose(GARDE, dz=-0.26, bassin=(30.0, 0.0, -6.0), torse=(10.0, 0.0, -10.0), tete=(-30.0, 0.0, 8.0),
                   md=(-0.3, 0.05, 1.08), lame=(-0.25, -0.8, 0.25), cd=(-0.4, 0.7, -0.6), mg=(0.3, 0.15, 1.05),
                   pg=(0.15, -0.3, 0.09), pd=(-0.14, 0.4, 0.2), pieds=(0.0, 0.0, -6.0))
    # Au début du coup, la lame pointe droit devant lui, un peu à droite du regard : dans la part de disque du coup.
    entame = pose(ramasse, dz=-0.27, bassin=(24.0, 0.0, -4.0), torse=(4.0, 0.0, -6.0), tete=(-24.0, 0.0, 5.0),
                  md=(-0.24, -0.25, 1.2), lame=(-0.12, -0.88, 0.45), cd=(-0.5, 0.6, -0.6))
    fendu = pose(entame, dz=-0.34, bassin=(24.0, 0.0, 0.0), torse=(6.0, 0.0, 0.0), tete=(-26.0, 0.0, 0.0),
                 md=(-0.14, -0.6, 1.4), lame=(-0.02, -0.86, 0.5), cd=(-0.6, 0.4, -0.6), mg=(0.35, 0.3, 1.1),
                 pg=(0.15, -0.55, 0.09), pd=(-0.15, 0.5, 0.15))
    tenu = pose(fendu, dz=-0.32, md=(-0.15, -0.55, 1.38), lame=(-0.04, -0.87, 0.47))
    return [(0.0, ramasse, "doux"), (debut, entame, "lin"), (fin, fendu, "lin"), (fin + 0.08, tenu, "doux"),
            (duree, GARDE, "doux")]


def cles_speciale(duree, debut, fin):
    """Le tour : il s'arme loin à droite, accroupi, pendant l'élan ; au début du coup, la lame tendue est déjà devant lui,
    à sa droite, et il tourne d'un tour entier sur lui-même, le bras et la lame tendus, pendant le coup ; il se pose et
    revient en garde. Ses pieds pivotent avec lui."""
    depart = -40.0
    elan = pose(GARDE, dz=-0.15, bassin=(10.0, 0.0, depart), torse=(10.0, 0.0, -40.0), tete=(0.0, 0.0, 50.0),
                md=(-0.55, 0.15, 1.3), lame=(-0.5, 0.85, 0.1), cd=(-0.3, 0.5, -0.8), mg=(0.2, -0.25, 1.2),
                pg=(0.22, -0.18, 0.09), pd=(-0.22, 0.18, 0.09), pieds=(0.0, 0.0, depart), pivot=0.0)
    # Au début du coup, la lame pointe à une soixantaine de degrés à droite du regard : dans la part de disque du coup.
    lance = pose(elan, dz=-0.14, bassin=(9.0, 0.0, -5.0), torse=(8.0, 0.0, -25.0), tete=(0.0, 0.0, 25.0),
                 md=(-0.6, -0.12, 1.34), lame=(-0.5, -0.87, 0.05), pieds=(0.0, 0.0, -5.0), pivot=-5.0 - depart)
    tour = pose(lance, dz=-0.12, bassin=(8.0, 0.0, 145.0), torse=(6.0, 0.0, -10.0), tete=(0.0, 0.0, 0.0),
                md=(-0.62, -0.05, 1.38), lame=(-0.6, -0.8, 0.05), mg=(0.35, 0.1, 1.25), pieds=(0.0, 0.0, 145.0),
                pivot=145.0 - depart)
    acheve = pose(tour, dz=-0.13, bassin=(8.0, 0.0, 325.0), torse=(6.0, 0.0, 15.0), md=(-0.58, -0.2, 1.35),
                  lame=(-0.3, -0.95, 0.0), pieds=(0.0, 0.0, 325.0), pivot=325.0 - depart)
    pose_ = pose(acheve, dz=-0.1, bassin=(6.0, 0.0, 355.0), torse=(6.0, 0.0, 8.0), md=(-0.4, -0.3, 1.25),
                 lame=(-0.2, -0.9, 0.3), pieds=(0.0, 0.0, 355.0), pivot=360.0)
    retour = pose(GARDE, bassin=(GARDE["bassin"][0], 0.0, GARDE["bassin"][2] + 360.0),
                  pieds=(0.0, 0.0, GARDE["pieds"][2] + 360.0), pivot=360.0)
    return [(0.0, GARDE, "doux"), (debut * 0.7, elan, "doux"), (debut, lance, "lin"), ((debut + fin) / 2, tour, "lin"),
            (fin, acheve, "lin"), (fin + 0.13, pose_, "doux"), (duree, retour, "doux")]


def a_deux_mains(poignet, lame):
    """Le poignet gauche sous le droit, sur la fusée, du côté du pommeau."""
    n = Vector(lame).normalized()
    return tuple(Vector(poignet) - n * 0.09 + Vector((0.02, 0, 0)))


def cles_ultime(duree, debut, fin):
    """Dressé pendant l'élan, la lame levée à deux mains au-dessus de la tête ; au début du coup, elle a basculé devant
    lui, et il l'abat jusqu'au sol à la fin du coup, plié sur sa jambe avant, puis revient en garde."""
    def deux_mains(base_, md, lame, **changes):
        return pose(base_, md=md, lame=lame, mg=a_deux_mains(md, lame), **changes)

    dresse = deux_mains(GARDE, (-0.06, -0.05, 1.9), (0.0, 0.6, 0.8), dz=0.02, bassin=(-4.0, 0.0, 0.0),
                        torse=(-12.0, 0.0, 0.0), tete=(-10.0, 0.0, 0.0), cd=(-1.0, 0.0, 0.3), cg=(1.0, 0.0, 0.3),
                        pg=(0.14, -0.1, 0.09), pd=(-0.14, 0.1, 0.09), pieds=(0.0, 0.0, 0.0))
    # Au début du coup, la lame dressée a basculé devant lui : sa pointe est devant le corps.
    bascule = deux_mains(dresse, (-0.06, -0.22, 1.9), (0.0, -0.5, 0.87), dz=-0.01, bassin=(0.0, 0.0, 0.0),
                         torse=(-2.0, 0.0, 0.0), tete=(-5.0, 0.0, 0.0), cd=(-0.9, 0.2, 0.0), cg=(0.9, 0.2, 0.0))
    abat = deux_mains(bascule, (-0.05, -0.45, 1.6), (0.0, -0.75, 0.66), dz=-0.08, bassin=(8.0, 0.0, 0.0),
                      torse=(12.0, 0.0, 0.0), tete=(5.0, 0.0, 0.0), cd=(-0.8, 0.3, -0.4), cg=(0.8, 0.3, -0.4))
    frappe = deux_mains(abat, (-0.07, -0.36, 1.1), (0.0, -1.0, -0.05), dz=-0.28, bassin=(22.0, 0.0, 0.0),
                        torse=(22.0, 0.0, 0.0), tete=(-15.0, 0.0, 0.0), cd=(-0.6, 0.6, -0.2), cg=(0.6, 0.6, -0.2),
                        pg=(0.2, -0.32, 0.09), pd=(-0.2, 0.28, 0.09))
    tenue = deux_mains(frappe, (-0.07, -0.36, 1.14), (0.0, -1.0, 0.05), dz=-0.26, bassin=(19.0, 0.0, 0.0))
    return [(0.0, GARDE, "doux"), (debut * 0.6, dresse, "doux"), (debut, bascule, "lin"), ((debut + fin) / 2, abat, "lin"),
            (fin, frappe, "lin"), (fin + 0.13, tenue, "doux"), (duree, GARDE, "doux")]


def cles_dash(duree):
    """Couché vers l'avant, bas, la jambe arrière tendue, les bras et la lame rejetés en arrière."""
    elan = pose(GARDE, dz=-0.28, bassin=(38.0, 0.0, 0.0), torse=(12.0, 0.0, 0.0), tete=(-35.0, 0.0, 0.0),
                md=(-0.27, 0.3, 1.0), lame=(-0.1, 0.65, -0.75), mg=(0.27, 0.3, 1.02), pg=(0.16, -0.42, 0.09),
                pd=(-0.13, 0.55, 0.3), pieds=(0.0, 0.0, 0.0))
    file_ = pose(elan, dz=-0.3, bassin=(40.0, 0.0, 0.0), pd=(-0.13, 0.6, 0.28))
    # Il commence à se redresser ; la lame reste derrière lui, au-dessus du sol.
    redresse = pose(melange(file_, GARDE, 0.4), lame=(-0.12, 0.75, -0.5))
    return [(0.0, GARDE, "doux"), (0.04, elan, "doux"), (0.13, file_, "lin"), (duree, redresse, "doux")]


def cles_parade(duree, debut, fin):
    """La lame en travers devant le visage, le plat soutenu par la main gauche, levée au début de la garde et tenue
    jusqu'à son relâchement, puis il revient en garde."""
    levee = pose(GARDE, dz=-0.1, bassin=(6.0, 0.0, -10.0), torse=(4.0, 0.0, 8.0), tete=(0.0, 0.0, 2.0),
                 md=(-0.2, -0.36, 1.5), lame=(1.0, 0.05, 0.12), cd=(-0.7, 0.3, -0.6), mg=(0.17, -0.4, 1.5),
                 cg=(0.7, 0.3, -0.6), pg=(0.17, -0.18, 0.09), pd=(-0.17, 0.2, 0.09), pieds=(0.0, 0.0, -10.0))
    tenue = pose(levee, dz=-0.09, md=(-0.2, -0.34, 1.47), mg=(0.17, -0.38, 1.47))
    return [(0.0, GARDE, "doux"), (debut, levee, "doux"), (fin, tenue, "lin"), (duree, GARDE, "doux")]


def cles_coup_recu(duree):
    """Le buste renversé en arrière, la tête rejetée, les bras ouverts ; il commence à se reprendre."""
    renverse = pose(GARDE, dz=-0.07, bassin=(-18.0, 0.0, 6.0), torse=(-28.0, 0.0, 8.0), tete=(-18.0, 0.0, 0.0),
                    md=(-0.42, 0.12, 1.22), lame=(-0.3, 0.2, 0.93), mg=(0.44, 0.12, 1.28), pg=(0.15, -0.12, 0.09),
                    pd=(-0.15, 0.22, 0.09), pieds=(0.0, 0.0, 6.0))
    return [(0.0, GARDE, "doux"), (0.06, renverse, "doux"), (duree, melange(renverse, GARDE, 0.35), "doux")]


def cles_chute(duree):
    """Les genoux cèdent, il bascule en arrière et finit couché sur le dos, la lame à plat à côté de lui ; sa dernière
    pose se tient."""
    cede = pose(GARDE, dz=-0.28, bassin=(-22.0, 0.0, 0.0), torse=(-10.0, 0.0, 0.0), tete=(10.0, 0.0, 0.0),
                md=(-0.4, -0.1, 1.25), lame=(-0.3, -0.6, 0.75), mg=(0.4, -0.1, 1.25), pg=(0.15, -0.2, 0.09),
                pd=(-0.15, -0.05, 0.09), pieds=(0.0, 0.0, 0.0))
    bascule = pose(cede, dz=-0.62, bassin=(-65.0, 0.0, 0.0), tete=(15.0, 0.0, 0.0), md=(-0.5, 0.0, 1.4),
                   lame=(-0.4, 0.0, 0.9), mg=(0.5, 0.0, 1.4), pg=(0.15, -0.5, 0.15), pd=(-0.15, -0.4, 0.2),
                   pieds=(-40.0, 0.0, 0.0))
    couche = pose(bascule, dz=-0.82, bassin=(-90.0, 0.0, 0.0), torse=(0.0, 0.0, 0.0), tete=(5.0, 0.0, 10.0),
                  md=(-0.55, 0.06, 1.3), lame=(-0.35, 0.0, -0.94), mg=(0.55, 0.06, 1.32), pg=(0.17, -0.8, 0.08),
                  pd=(-0.2, -0.72, 0.1), pieds=(-90.0, 0.0, 0.0))
    pose_ = pose(couche, dz=-0.84, bassin=(-88.0, 0.0, 0.0), tete=(0.0, 0.0, 12.0))
    return [(0.0, GARDE, "doux"), (0.1, cede, "doux"), (0.25, bascule, "doux"), (0.33, couche, "doux"),
            (duree - 0.04, pose_, "doux"), (duree, pose_, "doux")]


def images_de(duree):
    return round(duree * IMAGES_PAR_SECONDE)


def pose_du_geste(nom):
    """La fonction qui donne la pose du geste `nom` à un instant, en secondes de l'animation."""
    _, voulue, boucle, _, repere_ = next(g for g in GESTES if g[0] == nom)
    duree = images_de(voulue) / IMAGES_PAR_SECONDE
    if nom == "repos":
        return lambda t: repos_a((t % duree) / duree)
    if nom == "course":
        return lambda t: course_a((t % duree) / duree)
    if nom == "attaque":
        cles = cles_attaque(duree, repere_[1], repere_[2])
    elif nom == "speciale":
        cles = cles_speciale(duree, repere_[1], repere_[2])
    elif nom == "ultime":
        cles = cles_ultime(duree, repere_[1], repere_[2])
    elif nom == "dash":
        cles = cles_dash(duree)
    elif nom == "parade":
        cles = cles_parade(duree, repere_[1], repere_[2])
    elif nom == "coup-recu":
        cles = cles_coup_recu(duree)
    elif nom == "chute":
        cles = cles_chute(duree)
    elif nom == "attaque-2":
        cles = cles_revers(duree, repere_[1], repere_[2])
    elif nom == "attaque-3":
        cles = cles_coup_lourd(duree, repere_[1], repere_[2])
    elif nom == "coup-de-dash":
        cles = cles_fente(duree, repere_[1], repere_[2])
    else:
        raise ValueError("geste inconnu : " + nom)
    return lambda t: par_cles(cles, t)


def appliquer(squelette, repos, q, dz, precedentes=None):
    """Pose le squelette : chaque os reçoit sa rotation relative à son parent, dans son propre repère. `precedentes`
    garde le signe des quaternions d'une image à l'autre."""
    for nom in repos.ordre:
        parent = repos.parent[nom]
        relative = (q[parent].inverted() @ q[nom]) if parent else q[nom]
        b = repos.orientation[nom]
        locale = b.inverted() @ relative @ b
        if precedentes is not None:
            if nom in precedentes and precedentes[nom].dot(locale) < 0:
                locale.negate()
            precedentes[nom] = locale.copy()
        pb = squelette.pose.bones[nom]
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = locale
        if nom == "Hips":
            pb.location = b.inverted() @ Vector((0, 0, dz))


def fabriquer_le_geste(squelette, repos, nom):
    _, voulue, _, _, _ = next(g for g in GESTES if g[0] == nom)
    images = images_de(voulue)
    a_l_instant = pose_du_geste(nom)
    action = bpy.data.actions.new(nom)
    squelette.animation_data_create()
    squelette.animation_data.action = action
    bpy.context.scene.frame_end = images
    bpy.context.view_layer.objects.active = squelette
    bpy.ops.object.mode_set(mode="POSE")
    precedentes = {}
    for image in range(images + 1):
        q, dz = poser(repos, a_l_instant(image / IMAGES_PAR_SECONDE))
        appliquer(squelette, repos, q, dz, precedentes)
        for pb in squelette.pose.bones:
            pb.keyframe_insert("rotation_quaternion", frame=image)
        squelette.pose.bones["Hips"].keyframe_insert("location", frame=image)
    bpy.ops.object.mode_set(mode="OBJECT")
    return action


def retirer_le_geste(squelette):
    squelette.animation_data.action = None
    for pb in squelette.pose.bones:
        pb.rotation_quaternion = Quaternion()
        pb.location = Vector()


# ----- les fichiers -----

def nombre(x):
    return ("%.2f" % x).replace(".", ",")


def texte_du_calage():
    lignes = [
        "# Le calage des gestes : une ligne « geste : valeur » par geste ; « # » ouvre un commentaire.",
        "# « boucle » ou « une fois » ; puis, séparés par « ; », « cycle <m> m » (les mètres parcourus en un cycle),",
        "# « coup <début> <fin> » ou « garde <levée> <relâchée> », en secondes de l'animation.",
    ]
    for nom, _, boucle, cycle, repere_ in GESTES:
        parties = ["boucle" if boucle else "une fois"]
        if cycle is not None:
            parties.append("cycle " + ("%g" % cycle).replace(".", ",") + " m")
        if repere_ is not None:
            parties.append(repere_[0] + " " + nombre(repere_[1]) + " " + nombre(repere_[2]))
        lignes.append(nom + " : " + " ; ".join(parties))
    return "\n".join(lignes) + "\n"


def texte_de_la_provenance():
    return "\n".join([
        "# D'où vient ce modèle, et sous quels droits. Un dossier de modèle sans ce fichier est refusé.",
        "outil : Blender " + bpy.app.version_string + ", par le script recette.py de ce dossier "
        "(blender -b --factory-startup --python recette.py)",
        "formule : aucune ; Blender est un logiciel libre (GPL), et ce qu'il fabrique appartient au projet",
        "date : " + DATE,
    ]) + "\n"


def ecrire(chemin, texte):
    with open(chemin, "w", encoding="utf-8", newline="\n") as fichier:
        fichier.write(texte)


def figer_la_date_de_l_export():
    """L'en-tête FBX porte l'heure de l'export : il porte ici la date de la provenance."""
    from io_scene_fbx import export_fbx_bin

    fixe = datetime.datetime.strptime(DATE, "%Y-%m-%d")

    class Fixe(datetime.datetime):
        @classmethod
        def now(cls, tz=None):
            return fixe

    class Module:
        datetime = Fixe

    export_fbx_bin.datetime = Module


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


def relancer_avec_un_hachage_fixe():
    """Relance la recette dans un Blender dont Python ne brouille pas son hachage ; rend le code de sortie de l'enfant."""
    env = {cle: valeur for cle, valeur in os.environ.items() if not cle.startswith("PYTHON")}
    env["PYTHONHASHSEED"] = "0"
    commande = [bpy.app.binary_path, "-b", "--factory-startup", "--python-use-system-env", "--python",
                str(Path(__file__).resolve()), "--", str(dossier_de_sortie())]
    return subprocess.run(commande, env=env).returncode


def construire():
    """La scène entière : le squelette, le corps et le repos du squelette."""
    vider_la_scene()
    squelette = fabriquer_le_squelette()
    corps = fabriquer_le_corps(squelette)
    return squelette, corps, Repos(squelette)


def main():
    if sys.flags.hash_randomization:
        code = relancer_avec_un_hachage_fixe()
        if code != 0:
            print("HEROS-ESSAI : la recette a échoué (code " + str(code) + ")")
        sys.exit(code)

    sortie = dossier_de_sortie()
    sortie.mkdir(parents=True, exist_ok=True)
    figer_la_date_de_l_export()
    squelette, corps, repos = construire()

    chemin = sortie / (NOM + ".fbx")
    exporter(chemin, [squelette, corps], avec_animation=False)
    print("HEROS-ESSAI : écrit " + str(chemin))
    for nom, _, _, _, _ in GESTES:
        fabriquer_le_geste(squelette, repos, nom)
        chemin = sortie / (NOM + "@" + nom + ".fbx")
        exporter(chemin, [squelette], avec_animation=True)
        retirer_le_geste(squelette)
        print("HEROS-ESSAI : écrit " + str(chemin))
    for fichier, texte in (("calage.txt", texte_du_calage()), ("provenance.txt", texte_de_la_provenance())):
        ecrire(sortie / fichier, texte)
        print("HEROS-ESSAI : écrit " + str(sortie / fichier))


if __name__ == "__main__":
    main()
