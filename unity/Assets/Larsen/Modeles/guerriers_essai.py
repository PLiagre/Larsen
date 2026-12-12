"""Ce que partagent les recettes des guerriers morts d'essai (`<nom>-essai/recette.py`) : leur squelette, leurs volumes,
leurs poses, leurs gestes et leurs fichiers, fabriqués par Blender sans rien dessiner à la main.

Ce module vit à côté des dossiers des personnages, pas dedans : le contrôle des modèles ne prend pour un personnage
que les dossiers de `Modeles/`.

Chaque guerrier a le squelette humanoïde en T du témoin (noms d'os de Mixamo), mis à sa taille : sa hauteur, puis sa
largeur et son épaisseur relatives. Son corps est fait des volumes du témoin, amincis ou épaissis, chacun pesé à un seul
os, et de son arme, pesée à la main qui la tient. Deux matières, un os pâle et froid pour le corps et un fer sombre pour
l'arme ; aucune n'est verte, la couleur du danger. La recette d'un guerrier écrit, dans son dossier :
  - `<nom>.fbx` : le corps et son squelette, sans animation ;
  - `<nom>@<geste>.fbx` : le squelette seul et un geste cuit, à 60 images par seconde, pour chacun des gestes du
    personnage : les sept d'un ennemi, ou le jeu que le personnage déclare (une veilleuse n'a que son repos) ;
  - `calage.txt` : une ligne par geste, s'il boucle, et, si le personnage a ces gestes, les mètres d'un cycle de marche
    et l'instant du coup de l'annonce ;
  - `provenance.txt` : l'outil, la formule et la date.
Chaque geste se joue sur place : le bassin ne bouge que sur la verticale. Une boucle finit sur sa première pose.

Une pose se décrit comme celle du héros d'essai : le bassin (sa hauteur et son orientation), le torse et la tête, la
place des poignets (dans le repère du torse), la direction de l'arme de chaque main qui en tient une, et la place des
chevilles. Les places sont écrites aux mesures du témoin, et mises à la taille du guerrier.

Les durées viennent des réglages livrés du jeu, lus dans leurs fichiers : l'annonce dure `tempsDAnnonce` temps de son
type (`Ennemis/`), au tempo du morceau du lieu (`Musique/ReglagesDuTemps.asset`) ; l'étourdi boucle sur la période de son
vacillement (`Corps/Resources/ReglagesDesCorps.asset`) ; un cycle de marche dure deux temps et parcourt ce que la
vitesse d'approche du type fait en ce temps ; le coup d'un tir part `avanceDuDepart` temps avant la frappe. Les autres
durées sont des chiffres de départ, dans `DUREES_DE_DEPART`. Un personnage qui n'est pas un ennemi (la veilleuse de la
halte) déclare ses gestes, ceux qui bouclent et ses durées dans `Guerrier`, au lieu de lire un type d'ennemi ; sa
matière « d'arme » peut être celle d'un vêtement.

Rejouée, une recette réécrit les mêmes octets : elle se relance avec un hachage fixe, et l'en-tête de chaque fichier FBX
porte la date de la provenance.
"""

import datetime
import math
import os
import re
import subprocess
import sys
from pathlib import Path

import bpy
from mathutils import Euler, Matrix, Quaternion, Vector

IMAGES_PAR_SECONDE = 60
ICI = Path(__file__).resolve().parent
LARSEN = ICI.parent

# Les gestes d'un ennemi, dans l'ordre de la règle, et ceux qui bouclent.
GESTES = ["repos", "marche", "annonce", "coup-recu", "projection", "chute", "etourdi"]
EN_BOUCLE = {"repos", "marche", "etourdi"}

# Les durées qu'aucun réglage du jeu ne donne encore, en secondes : des chiffres de départ, à revoir manette en main.
DUREES_DE_DEPART = {"repos": 2.0, "coup-recu": 0.3, "projection": 1.2, "chute": 1.0}
# Un cycle de marche dure ce nombre de temps du morceau : deux pas.
TEMPS_D_UN_CYCLE_DE_MARCHE = 2

# La hauteur du témoin, du bas de ses pieds au sommet de sa tête, en mètres.
HAUTEUR_DU_TEMOIN = 1.815

# Les os du témoin : nom, parent, tête, queue, en mètres, le personnage debout face à -Y, sa gauche en +X.
OS = [
    ("Hips", None, (0, 0, 0.95), (0, 0, 1.05)),
    ("Spine", "Hips", (0, 0, 1.05), (0, 0, 1.2)),
    ("Spine1", "Spine", (0, 0, 1.2), (0, 0, 1.33)),
    ("Spine2", "Spine1", (0, 0, 1.33), (0, 0, 1.46)),
    ("Neck", "Spine2", (0, 0, 1.5), (0, 0, 1.6)),
    ("Head", "Neck", (0, 0, 1.6), (0, 0, 1.82)),
]
for _cote, _signe in (("Left", 1), ("Right", -1)):
    OS += [
        (_cote + "Shoulder", "Spine2", (_signe * 0.04, 0, 1.44), (_signe * 0.17, 0, 1.44)),
        (_cote + "Arm", _cote + "Shoulder", (_signe * 0.17, 0, 1.44), (_signe * 0.44, 0, 1.44)),
        (_cote + "ForeArm", _cote + "Arm", (_signe * 0.44, 0, 1.44), (_signe * 0.69, 0, 1.44)),
        (_cote + "Hand", _cote + "ForeArm", (_signe * 0.69, 0, 1.44), (_signe * 0.8, 0, 1.44)),
        (_cote + "UpLeg", "Hips", (_signe * 0.1, 0, 0.93), (_signe * 0.1, 0, 0.51)),
        (_cote + "Leg", _cote + "UpLeg", (_signe * 0.1, 0, 0.51), (_signe * 0.1, 0, 0.09)),
        (_cote + "Foot", _cote + "Leg", (_signe * 0.1, 0, 0.09), (_signe * 0.1, -0.12, 0.03)),
        (_cote + "ToeBase", _cote + "Foot", (_signe * 0.1, -0.12, 0.03), (_signe * 0.1, -0.2, 0.03)),
    ]

# Les volumes du témoin : la forme, l'os qui la porte, son milieu, ses demi-dimensions (x, y, z).
VOLUMES = [
    ("sphere", "Hips", (0, 0, 0.98), (0.17, 0.12, 0.12)),
    ("sphere", "Spine", (0, 0, 1.13), (0.15, 0.1, 0.12)),
    ("sphere", "Spine1", (0, 0, 1.27), (0.17, 0.11, 0.12)),
    ("sphere", "Spine2", (0, 0, 1.39), (0.2, 0.12, 0.11)),
    ("cylindre", "Neck", (0, 0, 1.55), (0.05, 0.05, 0.06)),
    ("sphere", "Head", (0, -0.01, 1.7), (0.1, 0.11, 0.12)),
]
for _cote, _signe in (("Left", 1), ("Right", -1)):
    VOLUMES += [
        ("sphere", _cote + "Shoulder", (_signe * 0.16, 0, 1.44), (0.07, 0.07, 0.07)),
        ("cylindre_x", _cote + "Arm", (_signe * 0.305, 0, 1.44), (0.135, 0.05, 0.05)),
        ("sphere", _cote + "ForeArm", (_signe * 0.44, 0, 1.44), (0.05, 0.05, 0.05)),
        ("cylindre_x", _cote + "ForeArm", (_signe * 0.565, 0, 1.44), (0.125, 0.042, 0.042)),
        ("sphere", _cote + "Hand", (_signe * 0.75, 0, 1.44), (0.06, 0.035, 0.05)),
        ("cylindre", _cote + "UpLeg", (_signe * 0.1, 0, 0.72), (0.075, 0.075, 0.21)),
        ("sphere", _cote + "Leg", (_signe * 0.1, 0, 0.51), (0.065, 0.065, 0.065)),
        ("cylindre", _cote + "Leg", (_signe * 0.1, 0, 0.3), (0.058, 0.058, 0.21)),
        ("sphere", _cote + "Foot", (_signe * 0.1, -0.07, 0.05), (0.055, 0.12, 0.045)),
    ]

# La pole des coudes et des genoux au repos : le coude part vers l'arrière, le genou vers l'avant.
POLE_DU_COUDE = Vector((0, 1, 0))
POLE_DU_GENOU = Vector((0, -1, 0))


class Guerrier:
    """Ce qu'une recette dit de son guerrier.

    nom : le nom du dossier ; type : son type au catalogue des ennemis ; reglages : le fichier de ses réglages
    (`Ennemis/<fichier>`) ; date : celle de la provenance ; hauteur : en mètres, du bas des pieds au sommet de la tête ;
    largeur, epaisseur : relatives à sa hauteur, 1 pour les proportions du témoin ; minceur : l'épaisseur de ses
    membres et de son torse, relative à celle du témoin ; ton_du_corps, ton_de_l_arme : en linéaire ; pieces : les
    morceaux de ses armes, (forme, os, milieu, demi-dimensions), aux mesures du témoin, la main droite au repos en
    (-0,75 ; 0 ; 1,44) et la gauche en (0,75 ; 0 ; 1,44) ; axe_droit, axe_gauche : la direction au repos de l'arme de
    chaque main (aux mesures du témoin), ou None si la main n'oriente rien ; gestes : la fonction qui rend, pour un
    geste, ses poses clés `(instant, pose, allure)` ou une fonction de la phase, d'après ses durées.

    Un personnage peut déclarer son propre jeu de gestes, par trois champs facultatifs :
    noms_des_gestes : la liste de ses gestes, dans l'ordre du calage (défaut : `GESTES`, les sept d'un ennemi) ;
    gestes_qui_bouclent : ceux de cette liste qui bouclent (défaut : `EN_BOUCLE`) ;
    durees_des_gestes : la fonction qui rend, d'après le personnage, `(durees, cycle, coup)` : les durées de ses gestes en
    secondes (arrondies à l'image), les mètres d'un cycle de marche et l'instant du coup de l'annonce, `cycle` et `coup`
    valant None pour un personnage sans marche ni annonce (défaut : `durees_du_type`, qui lit les réglages de son type).
    Le calage ne dit un cycle que pour une marche et un coup que pour une annonce qui sont dans son jeu. Un personnage
    sans ennemi n'a ni `type` ni `reglages`.
    """

    def __init__(self, **champs):
        self.__dict__.update(champs)
        self.noms_des_gestes = champs.get("noms_des_gestes", GESTES)
        self.gestes_qui_bouclent = champs.get("gestes_qui_bouclent", EN_BOUCLE)
        self.durees_des_gestes = champs.get("durees_des_gestes", durees_du_type)
        sz = self.hauteur / HAUTEUR_DU_TEMOIN
        self.echelle = Vector((sz * self.largeur, sz * self.epaisseur, sz))


# ----- les réglages du jeu -----

def lire_champ(chemin, champ, apres=None):
    """La valeur du champ `champ` d'un fichier de réglages d'Unity ; avec `apres`, la première après cette ligne."""
    texte = Path(chemin).read_text(encoding="utf-8")
    if apres is not None:
        debut = texte.find(apres)
        if debut < 0:
            raise ValueError(str(chemin) + " ne dit pas « " + apres + " »")
        texte = texte[debut:]
    m = re.search(r"^\s*" + re.escape(champ) + r":\s*(\S+)\s*$", texte, re.MULTILINE)
    if m is None:
        raise ValueError(str(chemin) + " ne dit pas « " + champ + " »")
    return float(m.group(1))


def durees_du_type(guerrier):
    """Les durées des sept gestes, en secondes avant l'arrondi à l'image, les mètres d'un cycle de marche et l'instant du
    coup de l'annonce, d'après les réglages livrés du jeu."""
    reglages = LARSEN / "Ennemis" / guerrier.reglages
    tempo = lire_champ(LARSEN / "Musique" / "ReglagesDuTemps.asset", "tempo")
    un_temps = 60.0 / tempo
    annonce = lire_champ(reglages, "tempsDAnnonce") * un_temps
    avance = lire_champ(reglages, "avanceDuDepart") * un_temps
    vacillement = lire_champ(LARSEN / "Corps" / "Resources" / "ReglagesDesCorps.asset", "tempsDuVacillement",
                             apres="- type: " + guerrier.type + "\n") * un_temps
    marche = TEMPS_D_UN_CYCLE_DE_MARCHE * un_temps
    cycle = lire_champ(reglages, "vitesseDApproche") * marche
    durees = dict(DUREES_DE_DEPART, annonce=annonce, marche=marche, etourdi=vacillement)
    durees = {nom: images_de(d) / IMAGES_PAR_SECONDE for nom, d in durees.items()}
    coup = round((durees["annonce"] - avance) * 100) / 100
    return durees, round(cycle, 2), coup


def images_de(duree):
    return round(duree * IMAGES_PAR_SECONDE)


# ----- la scène, le squelette, le corps -----

def vider_la_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = IMAGES_PAR_SECONDE
    scene.render.fps_base = 1.0
    scene.frame_start = 0
    scene.frame_set(0)


def a_l_echelle(guerrier, point):
    e = guerrier.echelle
    return Vector((point[0] * e.x, point[1] * e.y, point[2] * e.z))


def fabriquer_le_squelette(guerrier):
    donnees = bpy.data.armatures.new(guerrier.nom)
    squelette = bpy.data.objects.new(guerrier.nom, donnees)
    bpy.context.scene.collection.objects.link(squelette)
    bpy.context.view_layer.objects.active = squelette
    bpy.ops.object.mode_set(mode="EDIT")
    for nom, parent, tete, queue in OS:
        os_ = donnees.edit_bones.new(nom)
        os_.head = a_l_echelle(guerrier, tete)
        os_.tail = a_l_echelle(guerrier, queue)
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


def aminci(forme, demi, minceur):
    """Les demi-dimensions d'un volume du corps dont l'épaisseur suit `minceur` : sa longueur ne change pas."""
    x, y, z = demi
    if forme == "cylindre_x":
        return (x, y * minceur, z * minceur)
    if forme == "cylindre_y":
        return (x * minceur, y, z * minceur)
    if forme == "cylindre":
        return (x * minceur, y * minceur, z)
    return (x * minceur, y * minceur, z)


def matiere(nom, ton):
    m = bpy.data.materials.new(nom)
    m.diffuse_color = ton
    fond = m.node_tree.nodes.get("Principled BSDF") if m.node_tree is not None else None
    if fond is not None:
        fond.inputs["Base Color"].default_value = ton
    return m


def fabriquer_le_corps(guerrier, squelette):
    matieres = {"Os": matiere(guerrier.matiere_du_corps, guerrier.ton_du_corps),
                "Arme": matiere(guerrier.matiere_de_l_arme, guerrier.ton_de_l_arme)}
    e = guerrier.echelle

    def place(milieu, demi):
        return a_l_echelle(guerrier, milieu), (demi[0] * e.x, demi[1] * e.y, demi[2] * e.z)

    morceaux = []
    for forme, os_, milieu, demi in VOLUMES:
        m, d = place(milieu, aminci(forme, demi, guerrier.minceur))
        morceaux.append((fabriquer_un_volume(forme, m, d), os_, "Os"))
    for forme, os_, milieu, demi in guerrier.pieces:
        m, d = place(milieu, demi)
        morceaux.append((fabriquer_un_volume(forme, m, d), os_, "Arme"))

    # Un seul maillage, les morceaux dans l'ordre de la liste, chacun pesé à son os ; tout est lissé.
    noms_des_matieres = list(matieres)
    sommets, faces, matiere_des_faces, os_des_sommets = [], [], [], []
    for (ses_sommets, ses_faces), os_, nom_de_matiere in morceaux:
        debut = len(sommets)
        sommets += ses_sommets
        os_des_sommets += [os_] * len(ses_sommets)
        faces += [tuple(debut + i for i in face) for face in ses_faces]
        matiere_des_faces += [noms_des_matieres.index(nom_de_matiere)] * len(ses_faces)

    maillage = bpy.data.meshes.new(guerrier.nom + "_corps")
    maillage.from_pydata(sommets, [], faces)
    for nom_de_matiere in noms_des_matieres:
        maillage.materials.append(matieres[nom_de_matiere])
    maillage.polygons.foreach_set("material_index", matiere_des_faces)
    maillage.polygons.foreach_set("use_smooth", [True] * len(faces))
    maillage.update()
    corps = bpy.data.objects.new(guerrier.nom + "_corps", maillage)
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


def poser(guerrier, repos, p):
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

    dz = p["dz"] * guerrier.echelle.z
    position = {"Hips": repos.tete["Hips"] + Vector((0, 0, dz))}

    def tete_de(os_):
        if os_ not in position:
            parent = repos.parent[os_]
            position[os_] = tete_de(parent) + q[parent] @ (repos.tete[os_] - repos.tete[parent])
        return position[os_]

    def du_torse(point):
        return tete_de("Spine2") + torse @ (a_l_echelle(guerrier, point) - repos.tete["Spine2"])

    for cote, main, coude, arme, axe in (("Right", "md", "cd", "armeD", guerrier.axe_droit),
                                         ("Left", "mg", "cg", "armeG", guerrier.axe_gauche)):
        bras, avant, poing = cote + "Arm", cote + "ForeArm", cote + "Hand"
        u, f, n = deux_os(tete_de(bras), du_torse(p[main]), repos.longueur(bras, avant), repos.longueur(avant, poing),
                          torse @ Vector(p[coude]))
        u0 = repos.direction[bras]
        n0 = axe_de_pliure(u0, POLE_DU_COUDE)
        q[bras] = repere(u0, n0, u, n)
        q[avant] = repere(u0, n0, f, n)
        q[poing] = q[avant]
        if axe is not None and p.get(arme) is not None:
            # La main oriente son arme : l'arme suit exactement sa direction, le poignet plie juste ce qu'il faut.
            voulue = (torse @ Vector(p[arme])).normalized()
            dirige = q[avant] @ repos.direction[avant]
            doigts = dirige - voulue * dirige.dot(voulue)
            if doigts.length < 1e-4:
                doigts = voulue.orthogonal()
            q[poing] = repere(Vector(axe).normalized(), repos.direction[poing], voulue, doigts)

    pivot = Quaternion((0, 0, 1), math.radians(p["pivot"]))
    pieds = rotation(p["pieds"])
    for cote, cheville, signe in (("Left", "pg", 1), ("Right", "pd", -1)):
        cuisse, jambe, pied = cote + "UpLeg", cote + "Leg", cote + "Foot"
        u, f, n = deux_os(tete_de(cuisse), pivot @ a_l_echelle(guerrier, p[cheville]), repos.longueur(cuisse, jambe),
                          repos.longueur(jambe, pied), bassin @ Vector((0.15 * signe, -1, 0)))
        u0 = repos.direction[cuisse]
        n0 = axe_de_pliure(u0, POLE_DU_GENOU)
        q[cuisse] = repere(u0, n0, u, n)
        q[jambe] = repere(u0, n0, f, n)
        q[pied] = pieds
        q[cote + "ToeBase"] = pieds
    return q, dz


def lerp(a, b, x):
    if a is None or b is None:
        return a if x < 0.5 else b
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


# ----- les gestes communs, d'après la garde d'un guerrier -----

def respirer(garde, phase, ampleur=1.0):
    """Le repos : il respire sur sa garde ; le torse se soulève, la tête suit, les mains montent avec le souffle. Le
    souffle est assez ample pour qu'un os tourne d'une image à la suivante plus que ce qu'Unity compte pour rien entre
    deux rotations (environ 0,16°) : sans quoi le repos se lirait immobile."""
    s = math.sin(2 * math.pi * phase)
    c = math.cos(2 * math.pi * phase)

    def souffle(main, signe):
        x, y, z = garde[main]
        return (x + signe * 0.02 * ampleur * c, y - 0.04 * ampleur * s, z + 0.05 * ampleur * s)

    return pose(garde, dz=garde["dz"] - 0.025 * ampleur * s,
                torse=(garde["torse"][0] + 6.0 * ampleur * s, garde["torse"][1], garde["torse"][2] + 3.0 * ampleur * c),
                tete=(garde["tete"][0] - 4.0 * ampleur * s, garde["tete"][1], garde["tete"][2] - 3.0 * ampleur * c),
                md=souffle("md", -1), mg=souffle("mg", 1))


def marcher(garde, phase, pas=0.26, lever=0.14):
    """La marche : les pieds se relaient sous lui, le bassin se balance, la main qui ne tient rien balance un peu."""
    s = 2 * math.pi * phase

    def cheville(decalage, depart):
        ph = 2 * math.pi * (phase + decalage)
        return (depart[0], depart[1] * 0.3 - pas * math.cos(ph), 0.09 + lever * max(0.0, -math.sin(ph)))

    return pose(garde,
                dz=garde["dz"] - 0.03 + 0.02 * math.cos(2 * s),
                bassin=(garde["bassin"][0] + 3.0, garde["bassin"][1], garde["bassin"][2] + 6.0 * math.sin(s)),
                torse=(garde["torse"][0], garde["torse"][1], garde["torse"][2] - 8.0 * math.sin(s)),
                mg=(garde["mg"][0], garde["mg"][1] + 0.06 * math.cos(s), garde["mg"][2]),
                md=(garde["md"][0], garde["md"][1] - 0.04 * math.cos(s), garde["md"][2]),
                pg=cheville(0.0, garde["pg"]), pd=cheville(0.5, garde["pd"]),
                pieds=(0.0, 0.0, garde["pieds"][2] + 6.0 * math.sin(s)))


def vaciller(hebete, phase):
    """L'étourdi : hébété, l'arme basse, il vacille d'un côté puis de l'autre."""
    s = math.sin(2 * math.pi * phase)
    return pose(hebete, bassin=(hebete["bassin"][0], hebete["bassin"][1] + 6.0 * s, hebete["bassin"][2]),
                torse=(hebete["torse"][0], hebete["torse"][1] - 9.0 * s, hebete["torse"][2]),
                tete=(hebete["tete"][0], hebete["tete"][1] + 12.0 * s, hebete["tete"][2]))


def couche(garde):
    """Couché sur le dos, les jambes tendues devant lui, les bras ouverts au sol."""
    return pose(garde, dz=-0.8, bassin=(-90.0, 0.0, 0.0), torse=(0.0, 0.0, 0.0), tete=(8.0, 0.0, 10.0),
                md=(-0.55, 0.06, 1.3), mg=(0.55, 0.06, 1.32), cd=(-0.4, 0.0, 0.8), cg=(0.4, 0.0, 0.8),
                pg=(0.17, -0.8, 0.08), pd=(-0.2, -0.72, 0.1), pieds=(-90.0, 0.0, 0.0), pivot=0.0)


def cles_coup_recu(garde, duree):
    """Le buste renversé en arrière, la tête rejetée ; il commence à se reprendre."""
    renverse = pose(garde, dz=garde["dz"] - 0.05, bassin=(garde["bassin"][0] - 14.0, 0.0, garde["bassin"][2] + 6.0),
                    torse=(garde["torse"][0] - 22.0, 0.0, garde["torse"][2] + 8.0), tete=(garde["tete"][0] - 16.0, 0.0, 0.0))
    return [(0.0, garde, "doux"), (0.08, renverse, "doux"), (duree, melange(renverse, garde, 0.5), "doux")]


def cles_projection(garde, duree):
    """Projeté : il décolle renversé, vole les membres ouverts, retombe sur le dos, puis se relève en garde."""
    envol = pose(garde, dz=0.3, bassin=(-35.0, 0.0, 0.0), torse=(-15.0, 0.0, 0.0), tete=(-20.0, 0.0, 0.0),
                 md=(-0.6, 0.1, 1.6), mg=(0.6, 0.1, 1.62), cd=(-0.5, 0.3, 0.6), cg=(0.5, 0.3, 0.6),
                 pg=(0.15, -0.35, 0.4), pd=(-0.15, -0.25, 0.45), pieds=(-30.0, 0.0, 0.0), pivot=0.0)
    vol = pose(envol, dz=0.2, bassin=(-70.0, 0.0, 0.0), pg=(0.17, -0.6, 0.45), pd=(-0.17, -0.5, 0.5), pieds=(-60.0, 0.0, 0.0))
    au_sol = couche(garde)
    accroupi = pose(garde, dz=-0.42, bassin=(25.0, 0.0, 0.0), torse=(15.0, 0.0, 0.0), tete=(-25.0, 0.0, 0.0),
                    pg=(0.2, -0.25, 0.09), pd=(-0.2, 0.15, 0.09), pieds=(0.0, 0.0, 0.0))
    d = duree
    return [(0.0, garde, "doux"), (0.1 * d, envol, "doux"), (0.28 * d, vol, "lin"), (0.42 * d, au_sol, "doux"),
            (0.6 * d, au_sol, "doux"), (0.8 * d, accroupi, "doux"), (d, garde, "doux")]


def cles_chute(garde, duree):
    """Les genoux cèdent, il bascule en arrière et finit couché sur le dos ; sa dernière pose se tient."""
    cede = pose(garde, dz=-0.28, bassin=(-20.0, 0.0, 0.0), torse=(-10.0, 0.0, 0.0), tete=(10.0, 0.0, 0.0),
                pg=(0.15, -0.2, 0.09), pd=(-0.15, -0.05, 0.09), pieds=(0.0, 0.0, 0.0), pivot=0.0)
    bascule = pose(cede, dz=-0.62, bassin=(-62.0, 0.0, 0.0), tete=(15.0, 0.0, 0.0), md=(-0.5, 0.0, 1.4),
                   mg=(0.5, 0.0, 1.4), pg=(0.15, -0.5, 0.15), pd=(-0.15, -0.4, 0.2), pieds=(-40.0, 0.0, 0.0))
    fin = couche(garde)
    d = duree
    return [(0.0, garde, "doux"), (0.25 * d, cede, "doux"), (0.6 * d, bascule, "doux"), (0.85 * d, fin, "doux"),
            (d, fin, "doux")]


def cles_frappe(garde, levee, frappe, duree, coup, tenue=0.12):
    """L'annonce d'un coup : il lève son arme et la tient levée, puis l'abat d'un trait, et elle touche devant lui à
    l'instant `coup`. `tenue` est le temps de l'abattre."""
    return [(0.0, garde, "doux"), ((coup - tenue) * 0.7, levee, "doux"),
            (coup - tenue, pose(levee, dz=levee["dz"] - 0.01), "doux"), (coup, frappe, "lin"),
            (duree, frappe, "doux")]


def a_l_instant(guerrier, nom, durees, coup):
    """La fonction qui donne la pose du geste `nom` à un instant, en secondes de l'animation."""
    duree = durees[nom]
    forme = guerrier.gestes(nom, duree, coup)
    if callable(forme):
        return lambda t: forme((t % duree) / duree)
    return lambda t: par_cles(forme, t)


# ----- les gestes cuits -----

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


def fabriquer_le_geste(guerrier, squelette, repos, nom, durees, coup):
    images = images_de(durees[nom])
    pose_a = a_l_instant(guerrier, nom, durees, coup)
    action = bpy.data.actions.new(nom)
    squelette.animation_data_create()
    squelette.animation_data.action = action
    bpy.context.scene.frame_end = images
    bpy.context.view_layer.objects.active = squelette
    bpy.ops.object.mode_set(mode="POSE")
    precedentes = {}
    for image in range(images + 1):
        q, dz = poser(guerrier, repos, pose_a(image / IMAGES_PAR_SECONDE))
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

def nombre(x, format_="%.2f"):
    return (format_ % x).replace(".", ",")


def texte_du_calage(guerrier, cycle, coup):
    """Le calage des gestes du personnage : « boucle » ou « une fois », le cycle de sa marche et le coup de son annonce
    s'il a ces gestes. L'en-tête ne parle du cycle et du coup que s'il y en a un à dire."""
    gestes = guerrier.noms_des_gestes
    cycle_dit = "« cycle <m> m » (les mètres parcourus en un cycle)"
    coup_dit = "« coup <instant> » (l'instant où l'arme touche, ou celui où le tir part), en secondes de l'animation."
    lignes = ["# Le calage des gestes : une ligne « geste : valeur » par geste ; « # » ouvre un commentaire."]
    if "marche" in gestes and "annonce" in gestes:
        lignes += ["# « boucle » ou « une fois » ; puis, séparés par « ; », " + cycle_dit, "# ou " + coup_dit]
    elif "marche" in gestes:
        lignes.append("# « boucle » ou « une fois » ; puis « cycle <m> m » (les mètres parcourus en un cycle).")
    elif "annonce" in gestes:
        lignes.append("# « boucle » ou « une fois » ; puis " + coup_dit)
    else:
        lignes.append("# « boucle » ou « une fois ».")
    for nom in gestes:
        parties = ["boucle" if nom in guerrier.gestes_qui_bouclent else "une fois"]
        if nom == "marche":
            parties.append("cycle " + nombre(cycle, "%g") + " m")
        if nom == "annonce":
            parties.append("coup " + nombre(coup))
        lignes.append(nom + " : " + " ; ".join(parties))
    return "\n".join(lignes) + "\n"


def texte_de_la_provenance(guerrier):
    return "\n".join([
        "# D'où vient ce modèle, et sous quels droits. Un dossier de modèle sans ce fichier est refusé.",
        "outil : Blender " + bpy.app.version_string + ", par le script recette.py de ce dossier et le module "
        "guerriers_essai.py qui est à côté (blender -b --factory-startup --python recette.py)",
        "formule : aucune ; Blender est un logiciel libre (GPL), et ce qu'il fabrique appartient au projet",
        "date : " + guerrier.date,
    ]) + "\n"


def ecrire(chemin, texte):
    with open(chemin, "w", encoding="utf-8", newline="\n") as fichier:
        fichier.write(texte)


def figer_la_date_de_l_export(date):
    """L'en-tête FBX porte l'heure de l'export : il porte ici la date de la provenance."""
    from io_scene_fbx import export_fbx_bin

    fixe = datetime.datetime.strptime(date, "%Y-%m-%d")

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


def dossier_de_sortie(recette):
    if "--" in sys.argv:
        apres = sys.argv[sys.argv.index("--") + 1:]
        if apres:
            return Path(apres[0]).resolve()
    return Path(recette).resolve().parent


def relancer_avec_un_hachage_fixe(recette):
    """Relance la recette dans un Blender dont Python ne brouille pas son hachage ; rend le code de sortie de l'enfant."""
    env = {cle: valeur for cle, valeur in os.environ.items() if not cle.startswith("PYTHON")}
    env["PYTHONHASHSEED"] = "0"
    env["PYTHONDONTWRITEBYTECODE"] = "1"
    commande = [bpy.app.binary_path, "-b", "--factory-startup", "--python-use-system-env", "--python",
                str(Path(recette).resolve()), "--", str(dossier_de_sortie(recette))]
    return subprocess.run(commande, env=env).returncode


def construire(guerrier):
    """La scène entière : le squelette, le corps et le repos du squelette."""
    vider_la_scene()
    squelette = fabriquer_le_squelette(guerrier)
    corps = fabriquer_le_corps(guerrier, squelette)
    return squelette, corps, Repos(squelette)


def fabriquer(guerrier, recette):
    """Écrit les fichiers du personnage : son corps, ses gestes, son calage et sa provenance."""
    marque = guerrier.nom.upper()
    if sys.flags.hash_randomization:
        code = relancer_avec_un_hachage_fixe(recette)
        if code != 0:
            print(marque + " : la recette a échoué (code " + str(code) + ")")
        sys.exit(code)

    sortie = dossier_de_sortie(recette)
    sortie.mkdir(parents=True, exist_ok=True)
    figer_la_date_de_l_export(guerrier.date)
    durees, cycle, coup = guerrier.durees_des_gestes(guerrier)
    squelette, corps, repos = construire(guerrier)

    chemin = sortie / (guerrier.nom + ".fbx")
    exporter(chemin, [squelette, corps], avec_animation=False)
    print(marque + " : écrit " + str(chemin))
    for nom in guerrier.noms_des_gestes:
        fabriquer_le_geste(guerrier, squelette, repos, nom, durees, coup)
        chemin = sortie / (guerrier.nom + "@" + nom + ".fbx")
        exporter(chemin, [squelette], avec_animation=True)
        retirer_le_geste(squelette)
        print(marque + " : écrit " + str(chemin))
    for fichier, texte in (("calage.txt", texte_du_calage(guerrier, cycle, coup)), ("provenance.txt", texte_de_la_provenance(guerrier))):
        ecrire(sortie / fichier, texte)
        print(marque + " : écrit " + str(sortie / fichier))
