"""Générateur Blender 5.2 LTS (`bpy`) du héros de Larsen — guerrier éternel viking électro.

Construit un maillage 3D stylisé, anguleux, 100 % original et étanche (`Heros_Guerrier`)
lisible en caméra isométrique trois quarts (21 m, FOV 30°) :
- posture martiale ancrée, pieds posés à plat sur Z = 0, face avant vers -Y ;
- hauteur totale 2,0 m (crête du casque à Z = 2,00 m), largeur ~1,10 m ;
- casque fermé nordique sans cornes à crête sagittale et visière fendue bleu glacier ;
- épaulières asymétriques à plaques rivées (gauche +X massive, droite -X agile) ;
- tabard avant et manteau court arrière fendus en bas avec ourlets acier clair ;
- harnais dorsal portant deux bobines/résonateurs acoustiques d'ampli ancien en cage
  de fer oxydé, reliés au torse par des tubulures rigides.

Tous les matériaux PBR Principled BSDF restent strictement hors de la plage HSV
réservée au danger ennemi (reglages.toml et CouleurDuDangerTests Unity).
Le nettoyage final, le dépliage UV, les LODs, l'export FBX Unity 6 et l'aperçu PNG
sont assurés par `outils/assets/blender_pipeline.py`.
"""

from __future__ import annotations

import math
import bpy
import bmesh
from mathutils import Euler, Matrix, Vector

# Indices de matériaux sur le maillage unique `Heros_Guerrier`.
MAT_ACIER_NORDIQUE = 0
MAT_ACIER_SOMBRE = 1
MAT_FER_OXYDE = 2
MAT_TISSU_NORDIQUE = 3
MAT_VEINE_GLACIER = 4


# --------------------------------------------------------------- matériaux PBR
def creer_materiau(
    nom: str,
    couleur_rgb: tuple[float, float, float],
    metallic: float,
    roughness: float,
    emission_rgb: tuple[float, float, float] | None = None,
    emission_force: float = 0.0,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF compatible Blender 5.2 LTS et Workbench."""
    mat = bpy.data.materials.new(name=nom)
    if not mat.use_nodes:
        mat.use_nodes = True

    # Couleur viewport synchronisée pour que l'aperçu Workbench reflète la palette réelle.
    mat.diffuse_color = (couleur_rgb[0], couleur_rgb[1], couleur_rgb[2], 1.0)
    mat.metallic = metallic
    mat.roughness = roughness

    arbre = mat.node_tree
    bsdf = next((n for n in arbre.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        bsdf = arbre.nodes.new(type="ShaderNodeBsdfPrincipled")
        sortie = next((n for n in arbre.nodes if n.type == "OUTPUT_MATERIAL"), None)
        if sortie is None:
            sortie = arbre.nodes.new(type="ShaderNodeOutputMaterial")
        arbre.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

    bsdf.inputs["Base Color"].default_value = (
        couleur_rgb[0], couleur_rgb[1], couleur_rgb[2], 1.0
    )
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission_rgb is not None and emission_force > 0.0:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (
                emission_rgb[0], emission_rgb[1], emission_rgb[2], 1.0
            )
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_force
    return mat


def construire_materiaux() -> list[bpy.types.Material]:
    """Palette DA froide nordique / fer oxydé éteint / veines bleu glacier.

    Chaque composante RGB est vérifiée hors plage danger ennemi (reglages.toml :
    [345°, 25°], S >= 0,55, V >= 0,45 ; Unity CouleurDuDangerTests : ±29° autour
    de Danger.mat avec S >= 0,45 et V >= 0,25 ; fer oxydé S = 0,176 <= 0,25).
    """
    return [
        creer_materiau(
            "Heros_AcierNordique",
            (0.52, 0.64, 0.74),
            metallic=0.75,
            roughness=0.38,
        ),
        creer_materiau(
            "Heros_AcierSombre",
            (0.24, 0.29, 0.35),
            metallic=0.80,
            roughness=0.45,
        ),
        creer_materiau(
            "Heros_FerOxyde",
            (0.34, 0.30, 0.28),
            metallic=0.55,
            roughness=0.68,
        ),
        creer_materiau(
            "Heros_TissuNordique",
            (0.14, 0.18, 0.24),
            metallic=0.05,
            roughness=0.78,
        ),
        creer_materiau(
            "Heros_VeineGlacier",
            (0.45, 0.85, 1.00),
            metallic=0.10,
            roughness=0.20,
            emission_rgb=(0.45, 0.85, 1.00),
            emission_force=1.6,
        ),
    ]


# --------------------------------------------------- primitives bmesh étanches
def _ajouter_face(bm: bmesh.types.BMesh, sommets: list, mat_idx: int, lisse: bool = False):
    """Crée une face sans lever d'exception sur sommets redondants."""
    if len(sommets) < 3:
        return None
    propres = []
    for s in sommets:
        if not propres or propres[-1] is not s:
            propres.append(s)
    if len(propres) > 1 and propres[0] is propres[-1]:
        propres.pop()
    if len(propres) < 3:
        return None
    try:
        face = bm.faces.new(propres)
    except ValueError:
        return None
    face.material_index = mat_idx
    face.smooth = lisse
    return face


def _fermer_anneau(
    bm: bmesh.types.BMesh,
    anneau: list,
    mat_idx: int,
    inverser: bool,
    lisse: bool,
    faces: list,
) -> None:
    """Ferme un anneau convexe sans n-gone (quad si N == 4, éventail de tris sinon)."""
    n = len(anneau)
    if n < 3:
        return
    if n == 4:
        ordre = [anneau[3], anneau[2], anneau[1], anneau[0]] if inverser else list(anneau)
        f = _ajouter_face(bm, ordre, mat_idx, lisse=lisse)
        if f is not None:
            faces.append(f)
        return
    for i in range(1, n - 1):
        tri = [anneau[0], anneau[i + 1], anneau[i]] if inverser else [anneau[0], anneau[i], anneau[i + 1]]
        f = _ajouter_face(bm, tri, mat_idx, lisse=lisse)
        if f is not None:
            faces.append(f)


def ajouter_loft(
    bm: bmesh.types.BMesh,
    anneaux_pts: list[list[Vector]],
    mat_idx: int,
    lisse: bool = False,
    fermer_debut: bool = True,
    fermer_fin: bool = True,
) -> None:
    """Relie une suite d'anneaux de même cardinal en un volume fermé et orienté."""
    if len(anneaux_pts) < 2:
        return
    n = len(anneaux_pts[0])
    if n < 3:
        return

    anneaux = [[bm.verts.new(p) for p in ring] for ring in anneaux_pts]
    faces = []
    for r in range(len(anneaux) - 1):
        a0 = anneaux[r]
        a1 = anneaux[r + 1]
        for i in range(n):
            j = (i + 1) % n
            f = _ajouter_face(bm, [a0[i], a0[j], a1[j], a1[i]], mat_idx, lisse=lisse)
            if f is not None:
                faces.append(f)

    if fermer_debut:
        _fermer_anneau(bm, anneaux[0], mat_idx, inverser=True, lisse=False, faces=faces)
    if fermer_fin:
        _fermer_anneau(bm, anneaux[-1], mat_idx, inverser=False, lisse=False, faces=faces)

    if faces:
        bmesh.ops.recalc_face_normals(bm, faces=faces)


def anneau_superellipse(
    centre: Vector,
    rx: float,
    ry: float,
    n: int,
    axe_x: Vector | None = None,
    axe_y: Vector | None = None,
    puissance: float = 2.0,
    phase: float = 0.0,
    aplat_avant: float = 1.0,
    aplat_arriere: float = 1.0,
) -> list[Vector]:
    """Génère un anneau superelliptique (ovale à p=2, armure chanfreinée à p=3..4)."""
    ux = axe_x if axe_x is not None else Vector((1.0, 0.0, 0.0))
    uy = axe_y if axe_y is not None else Vector((0.0, 1.0, 0.0))
    exp = 2.0 / max(puissance, 0.5)
    pts = []
    for i in range(n):
        ang = phase + (2.0 * math.pi * i) / n
        c = math.cos(ang)
        s = math.sin(ang)
        u = math.copysign(abs(c) ** exp, c) * rx
        v = math.copysign(abs(s) ** exp, s) * ry
        # -Y est la face avant du personnage dans Blender.
        if v < 0.0:
            v *= aplat_avant
        else:
            v *= aplat_arriere
        pts.append(centre + ux * u + uy * v)
    return pts


def ajouter_prisme(
    bm: bmesh.types.BMesh,
    centre: Vector,
    demi_tailles: tuple[float, float, float],
    mat_idx: int,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    effilement_haut: tuple[float, float] = (1.0, 1.0),
    lisse: bool = False,
) -> None:
    """Crée un hexaèdre fermé (12 triangles), éventuellement effilé en haut."""
    hx, hy, hz = demi_tailles
    ex, ey = effilement_haut
    rot = Euler(rot_euler, "XYZ").to_matrix()

    bas = [
        Vector((hx, -hy, -hz)),
        Vector((hx, hy, -hz)),
        Vector((-hx, hy, -hz)),
        Vector((-hx, -hy, -hz)),
    ]
    haut = [
        Vector((hx * ex, -hy * ey, hz)),
        Vector((hx * ex, hy * ey, hz)),
        Vector((-hx * ex, hy * ey, hz)),
        Vector((-hx * ex, -hy * ey, hz)),
    ]
    anneaux = [
        [centre + rot @ p for p in bas],
        [centre + rot @ p for p in haut],
    ]
    ajouter_loft(bm, anneaux, mat_idx, lisse=lisse, fermer_debut=True, fermer_fin=True)


def ajouter_boite_chanfreinee(
    bm: bmesh.types.BMesh,
    centre: Vector,
    demi_tailles: tuple[float, float, float],
    mat_idx: int,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    chanfrein: float = 0.012,
    effilement_haut: tuple[float, float] = (1.0, 1.0),
    lisse: bool = False,
) -> None:
    """Crée un bloc blindé chanfreiné sur toutes les arêtes (60 triangles)."""
    hx, hy, hz = demi_tailles
    ex, ey = effilement_haut
    c = min(chanfrein, hx * 0.42, hy * 0.42, hz * 0.42)
    rot = Euler(rot_euler, "XYZ").to_matrix()

    def _octo(sx: float, sy: float, ch: float, z: float) -> list[Vector]:
        sx = max(sx, 0.003)
        sy = max(sy, 0.003)
        ch = min(max(ch, 0.001), sx * 0.44, sy * 0.44)
        local = [
            Vector((sx - ch, -sy, z)),
            Vector((sx, -sy + ch, z)),
            Vector((sx, sy - ch, z)),
            Vector((sx - ch, sy, z)),
            Vector((-sx + ch, sy, z)),
            Vector((-sx, sy - ch, z)),
            Vector((-sx, -sy + ch, z)),
            Vector((-sx + ch, -sy, z)),
        ]
        return [centre + rot @ p for p in local]

    anneaux = [
        _octo(hx - c, hy - c, c * 0.55, -hz),
        _octo(hx, hy, c, -hz + c),
        _octo(hx * ex, hy * ey, c, hz - c),
        _octo(hx * ex - c, hy * ey - c, c * 0.55, hz),
    ]
    ajouter_loft(bm, anneaux, mat_idx, lisse=lisse, fermer_debut=True, fermer_fin=True)


def ajouter_panneau_courbe(
    bm: bmesh.types.BMesh,
    grille: list[list[Vector]],
    epaisseur: float,
    mat_idx: int,
    lisse: bool = False,
) -> None:
    """Extrude une grille de points 3D en plaque d'armure ou pan de tissu épais et fermé."""
    m = len(grille)
    if m < 2:
        return
    k = len(grille[0])
    if k < 2:
        return

    # Normale de référence prise au centre pour garantir une orientation cohérente.
    mc, kc = m // 2, k // 2
    du_ref = grille[min(mc + 1, m - 1)][kc] - grille[max(mc - 1, 0)][kc]
    dv_ref = grille[mc][min(kc + 1, k - 1)] - grille[mc][max(kc - 1, 0)]
    n_ref = du_ref.cross(dv_ref)
    if n_ref.length < 1e-6:
        n_ref = Vector((0.0, -1.0, 0.0))
    else:
        n_ref.normalize()

    demi = epaisseur * 0.5
    avant = []
    arriere = []
    for i in range(m):
        ligne_av = []
        ligne_ar = []
        for j in range(k):
            du = grille[min(i + 1, m - 1)][j] - grille[max(i - 1, 0)][j]
            dv = grille[i][min(j + 1, k - 1)] - grille[i][max(j - 1, 0)]
            n = du.cross(dv)
            if n.length < 1e-6:
                n = n_ref.copy()
            else:
                n.normalize()
                if n.dot(n_ref) < 0.0:
                    n = -n
            p = grille[i][j]
            ligne_av.append(bm.verts.new(p + n * demi))
            ligne_ar.append(bm.verts.new(p - n * demi))
        avant.append(ligne_av)
        arriere.append(ligne_ar)

    faces = []
    for i in range(m - 1):
        for j in range(k - 1):
            f1 = _ajouter_face(
                bm, [avant[i][j], avant[i + 1][j], avant[i + 1][j + 1], avant[i][j + 1]],
                mat_idx, lisse=lisse,
            )
            f2 = _ajouter_face(
                bm, [arriere[i][j], arriere[i][j + 1], arriere[i + 1][j + 1], arriere[i + 1][j]],
                mat_idx, lisse=lisse,
            )
            if f1 is not None:
                faces.append(f1)
            if f2 is not None:
                faces.append(f2)

    # Fermeture étanche des quatre bordures de la plaque.
    for j in range(k - 1):
        f_haut = _ajouter_face(
            bm, [avant[0][j], avant[0][j + 1], arriere[0][j + 1], arriere[0][j]],
            mat_idx, lisse=False,
        )
        f_bas = _ajouter_face(
            bm, [avant[m - 1][j + 1], avant[m - 1][j], arriere[m - 1][j], arriere[m - 1][j + 1]],
            mat_idx, lisse=False,
        )
        if f_haut is not None:
            faces.append(f_haut)
        if f_bas is not None:
            faces.append(f_bas)

    for i in range(m - 1):
        f_g = _ajouter_face(
            bm, [avant[i + 1][0], avant[i][0], arriere[i][0], arriere[i + 1][0]],
            mat_idx, lisse=False,
        )
        f_d = _ajouter_face(
            bm, [avant[i][k - 1], avant[i + 1][k - 1], arriere[i + 1][k - 1], arriere[i][k - 1]],
            mat_idx, lisse=False,
        )
        if f_g is not None:
            faces.append(f_g)
        if f_d is not None:
            faces.append(f_d)

    if faces:
        bmesh.ops.recalc_face_normals(bm, faces=faces)


def ajouter_tube_courbe(
    bm: bmesh.types.BMesh,
    points: list[Vector],
    rayon: float,
    mat_idx: int,
    n_cotes: int = 8,
    lisse: bool = True,
    rayons: list[float] | None = None,
    phase: float = 0.0,
) -> None:
    """Balaie une section polygonale le long d'une polyligne 3D sans torsion."""
    pts: list[Vector] = []
    for p in points:
        v = Vector(p)
        if not pts or (v - pts[-1]).length > 1e-5:
            pts.append(v)
    if len(pts) < 2:
        return

    t_prev = (pts[1] - pts[0]).normalized()
    ref = Vector((0.0, 0.0, 1.0)) if abs(t_prev.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    u = t_prev.cross(ref).normalized()
    v = t_prev.cross(u).normalized()

    anneaux = []
    dernier = len(pts) - 1
    for idx, p in enumerate(pts):
        if idx == 0:
            t_cur = (pts[1] - pts[0]).normalized()
        elif idx == dernier:
            t_cur = (pts[-1] - pts[-2]).normalized()
        else:
            d1 = (pts[idx] - pts[idx - 1]).normalized()
            d2 = (pts[idx + 1] - pts[idx]).normalized()
            somme = d1 + d2
            t_cur = somme.normalized() if somme.length > 1e-5 else d1

        q = t_prev.rotation_difference(t_cur)
        u = (q @ u).normalized()
        v = t_cur.cross(u).normalized()
        t_prev = t_cur

        r_cur = rayons[idx] if (rayons is not None and idx < len(rayons)) else rayon
        ring = []
        for s in range(n_cotes):
            ang = phase + (2.0 * math.pi * s) / n_cotes
            ring.append(p + (u * math.cos(ang) + v * math.sin(ang)) * r_cur)
        anneaux.append(ring)

    ajouter_loft(bm, anneaux, mat_idx, lisse=lisse, fermer_debut=True, fermer_fin=True)


def ajouter_tour_revolution(
    bm: bmesh.types.BMesh,
    origine: Vector,
    axe: Vector,
    profil: list[tuple[float, float]],
    mat_idx: int,
    n_cotes: int = 10,
    lisse: bool = True,
    phase: float = 0.0,
) -> None:
    """Construit un volume de révolution fermé le long de `axe` depuis `origine`."""
    t = axe.normalized()
    ref = Vector((0.0, 0.0, 1.0)) if abs(t.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    u = t.cross(ref).normalized()
    v = t.cross(u).normalized()

    anneaux = []
    for dist, r in profil:
        r_safe = max(r, 0.0015)
        c = origine + t * dist
        ring = []
        for s in range(n_cotes):
            ang = phase + (2.0 * math.pi * s) / n_cotes
            ring.append(c + (u * math.cos(ang) + v * math.sin(ang)) * r_safe)
        anneaux.append(ring)

    ajouter_loft(bm, anneaux, mat_idx, lisse=lisse, fermer_debut=True, fermer_fin=True)


def ajouter_rivet(
    bm: bmesh.types.BMesh,
    position: Vector,
    normale: Vector,
    mat_idx: int = MAT_FER_OXYDE,
    rayon: float = 0.013,
    hauteur: float = 0.010,
) -> None:
    """Pose un boulon/rivet hexagonal ancré dans la plaque d'armure."""
    n = normale.normalized()
    base = position - n * 0.003
    ajouter_tour_revolution(
        bm,
        base,
        n,
        [(0.0, rayon), (hauteur, rayon * 0.62)],
        mat_idx,
        n_cotes=6,
        lisse=False,
    )


def _grille_arc_cylindre(
    centres_z: list[Vector],
    rayons_x: list[float],
    rayons_y: list[float],
    angle_debut: float,
    angle_fin: float,
    n_cols: int,
    saillie_centrale: float = 0.0,
) -> list[list[Vector]]:
    """Construit une grille courbée autour de l'axe Z (angle = -pi/2 correspond à -Y avant)."""
    grille = []
    for idx, c in enumerate(centres_z):
        rx = rayons_x[idx]
        ry = rayons_y[idx]
        ligne = []
        for col in range(n_cols):
            t = col / (n_cols - 1)
            ang = angle_debut + (angle_fin - angle_debut) * t
            # Arête nordique centrale optionnelle au milieu de la plaque.
            pic = 1.0 - abs(2.0 * t - 1.0)
            bonus = saillie_centrale * (pic ** 1.6)
            x = c.x + math.cos(ang) * (rx + bonus * 0.35)
            y = c.y + math.sin(ang) * (ry + bonus)
            ligne.append(Vector((x, y, c.z)))
        grille.append(ligne)
    return grille


# ---------------------------------------------- construction du guerrier héros
def construire_jambes_et_bottes(bm: bmesh.types.BMesh) -> None:
    """Posture martiale ancrée : bottes lourdes à Z = 0, grèves, genouillères et cuissards."""
    # Jambe gauche (+X) légèrement avancée en garde ; jambe droite (-X) calée en appui.
    jambes = [
        {
            "cote": 1.0,
            "pied": Vector((0.185, -0.045, 0.0)),
            "yaw": math.radians(10.0),
            "cheville": Vector((0.180, -0.015, 0.140)),
            "genou": Vector((0.190, -0.055, 0.540)),
            "hanche": Vector((0.135, -0.005, 0.935)),
        },
        {
            "cote": -1.0,
            "pied": Vector((-0.195, 0.050, 0.0)),
            "yaw": math.radians(-14.0),
            "cheville": Vector((-0.188, 0.065, 0.140)),
            "genou": Vector((-0.188, 0.010, 0.540)),
            "hanche": Vector((-0.135, 0.005, 0.935)),
        },
    ]

    for j in jambes:
        cote = j["cote"]
        pied = j["pied"]
        yaw = j["yaw"]
        cheville = j["cheville"]
        genou = j["genou"]
        hanche = j["hanche"]

        rot_z = Matrix.Rotation(yaw, 3, "Z")
        ux = rot_z @ Vector((1.0, 0.0, 0.0))
        uy = rot_z @ Vector((0.0, 1.0, 0.0))

        # 1. Semelle lourde strictement posée sur Z = 0,000.
        centre_semelle = pied + uy * (-0.032)
        anneaux_semelle = [
            anneau_superellipse(
                centre_semelle + Vector((0.0, 0.0, 0.000)), 0.072, 0.145, 8,
                axe_x=ux, axe_y=uy, puissance=3.2, phase=math.pi / 8, aplat_avant=1.08, aplat_arriere=0.88,
            ),
            anneau_superellipse(
                centre_semelle + Vector((0.0, 0.0, 0.038)), 0.076, 0.150, 8,
                axe_x=ux, axe_y=uy, puissance=3.2, phase=math.pi / 8, aplat_avant=1.08, aplat_arriere=0.88,
            ),
            anneau_superellipse(
                centre_semelle + Vector((0.0, 0.0, 0.048)), 0.068, 0.138, 8,
                axe_x=ux, axe_y=uy, puissance=3.0, phase=math.pi / 8, aplat_avant=1.04, aplat_arriere=0.86,
            ),
        ]
        ajouter_loft(bm, anneaux_semelle, MAT_ACIER_SOMBRE, lisse=False)

        # 2. Sabaton blindé à facettes (coque de pied en acier nordique).
        anneaux_sabaton = [
            anneau_superellipse(
                centre_semelle + Vector((0.0, 0.0, 0.040)), 0.068, 0.136, 8,
                axe_x=ux, axe_y=uy, puissance=2.8, phase=0.0, aplat_avant=1.08, aplat_arriere=0.82,
            ),
            anneau_superellipse(
                centre_semelle + uy * 0.012 + Vector((0.0, 0.0, 0.088)), 0.066, 0.118, 8,
                axe_x=ux, axe_y=uy, puissance=2.6, phase=0.0, aplat_avant=1.06, aplat_arriere=0.84,
            ),
            anneau_superellipse(
                cheville + Vector((0.0, 0.0, -0.010)), 0.066, 0.082, 8,
                axe_x=ux, axe_y=uy, puissance=2.5, phase=0.0, aplat_avant=1.05, aplat_arriere=0.92,
            ),
            anneau_superellipse(
                cheville + Vector((0.0, 0.0, 0.030)), 0.070, 0.080, 8,
                axe_x=ux, axe_y=uy, puissance=2.4, phase=0.0,
            ),
        ]
        ajouter_loft(bm, anneaux_sabaton, MAT_ACIER_NORDIQUE, lisse=False)

        # Bride de cheville et éperon de talon en fer oxydé.
        ajouter_boite_chanfreinee(
            bm,
            cheville + uy * 0.068 + Vector((0.0, 0.0, -0.055)),
            (0.052, 0.032, 0.042),
            MAT_FER_OXYDE,
            rot_euler=(0.0, 0.0, yaw),
            chanfrein=0.008,
        )

        # 3. Jambe inférieure (tissu/cuir sous-armure).
        anneaux_tibia = []
        for t, r in ((0.0, 0.064), (0.35, 0.076), (0.72, 0.084), (1.0, 0.078)):
            p = cheville.lerp(genou, t)
            anneaux_tibia.append(anneau_superellipse(p, r, r * 1.04, 8, axe_x=ux, axe_y=uy, puissance=2.2))
        ajouter_loft(bm, anneaux_tibia, MAT_TISSU_NORDIQUE, lisse=True)

        # 4. Grève blindée avant (plaque courbée avec arête centrale nordique).
        centres_greve = [
            cheville.lerp(genou, 0.08),
            cheville.lerp(genou, 0.42),
            cheville.lerp(genou, 0.78),
            cheville.lerp(genou, 0.96),
        ]
        # Angle de la face avant orienté par `yaw` (-pi/2 + yaw).
        ang_av = -math.pi * 0.5 + yaw
        grille_greve = _grille_arc_cylindre(
            centres_greve,
            [0.080, 0.094, 0.100, 0.092],
            [0.084, 0.096, 0.102, 0.094],
            ang_av - math.radians(88.0),
            ang_av + math.radians(88.0),
            n_cols=4,
            saillie_centrale=0.024,
        )
        ajouter_panneau_courbe(bm, grille_greve, 0.018, MAT_ACIER_NORDIQUE, lisse=False)

        # Plaque arrière du mollet en acier sombre + sangle oxydée.
        grille_mollet = _grille_arc_cylindre(
            [cheville.lerp(genou, 0.18), cheville.lerp(genou, 0.52), cheville.lerp(genou, 0.84)],
            [0.076, 0.092, 0.084],
            [0.078, 0.094, 0.086],
            ang_av + math.radians(125.0),
            ang_av + math.radians(235.0),
            n_cols=3,
            saillie_centrale=0.010,
        )
        ajouter_panneau_courbe(bm, grille_mollet, 0.014, MAT_ACIER_SOMBRE, lisse=False)

        for t_sangle in (0.28, 0.68):
            ps = cheville.lerp(genou, t_sangle)
            r_s = 0.084 if t_sangle < 0.5 else 0.092
            ajouter_loft(
                bm,
                [
                    anneau_superellipse(ps + Vector((0.0, 0.0, -0.014)), r_s, r_s, 8, axe_x=ux, axe_y=uy, puissance=2.4),
                    anneau_superellipse(ps + Vector((0.0, 0.0, 0.014)), r_s, r_s, 8, axe_x=ux, axe_y=uy, puissance=2.4),
                ],
                MAT_FER_OXYDE,
                lisse=False,
            )

        # 5. Genouillère anguleuse à ailettes + rivet latéral.
        grille_genou = _grille_arc_cylindre(
            [
                genou + Vector((0.0, 0.0, -0.068)),
                genou + Vector((0.0, -0.008, 0.000)),
                genou + Vector((0.0, 0.0, 0.074)),
            ],
            [0.092, 0.106, 0.095],
            [0.096, 0.114, 0.098],
            ang_av - math.radians(72.0),
            ang_av + math.radians(72.0),
            n_cols=4,
            saillie_centrale=0.032,
        )
        ajouter_panneau_courbe(bm, grille_genou, 0.022, MAT_ACIER_NORDIQUE, lisse=False)
        ajouter_rivet(
            bm,
            genou + ux * (cote * 0.098) + uy * (-0.020),
            (ux * cote - uy * 0.25).normalized(),
            MAT_FER_OXYDE,
            rayon=0.014,
            hauteur=0.012,
        )

        # 6. Cuisse musclée (tissu/cuir) + plaque cuissard blindée avant/externe.
        anneaux_cuisse = []
        for t, rx, ry in ((0.0, 0.086, 0.088), (0.38, 0.108, 0.110), (0.76, 0.122, 0.122), (1.0, 0.128, 0.124)):
            p = genou.lerp(hanche, t)
            anneaux_cuisse.append(anneau_superellipse(p, rx, ry, 8, puissance=2.2))
        ajouter_loft(bm, anneaux_cuisse, MAT_TISSU_NORDIQUE, lisse=True)

        ang_cuisse_centre = ang_av + cote * math.radians(26.0)
        grille_cuisse = _grille_arc_cylindre(
            [genou.lerp(hanche, 0.18), genou.lerp(hanche, 0.54), genou.lerp(hanche, 0.88)],
            [0.104, 0.124, 0.130],
            [0.106, 0.124, 0.130],
            ang_cuisse_centre - math.radians(66.0),
            ang_cuisse_centre + math.radians(66.0),
            n_cols=4,
            saillie_centrale=0.022,
        )
        ajouter_panneau_courbe(bm, grille_cuisse, 0.020, MAT_ACIER_NORDIQUE, lisse=False)


def construire_bassin_ceinture_et_tabards(bm: bmesh.types.BMesh) -> None:
    """Bassin blindé, ceinture à boucle nordique, tassettes, tabard avant et manteau court fendus."""
    # 1. Bassin blindé reliant les deux hanches sans vide.
    anneaux_bassin = [
        anneau_superellipse(Vector((0.0, 0.002, 0.805)), 0.145, 0.125, 10, puissance=2.8),
        anneau_superellipse(Vector((0.0, 0.002, 0.885)), 0.215, 0.160, 10, puissance=3.0),
        anneau_superellipse(Vector((0.0, 0.002, 0.960)), 0.228, 0.172, 10, puissance=3.0),
        anneau_superellipse(Vector((0.0, 0.002, 1.020)), 0.215, 0.165, 10, puissance=3.0),
    ]
    ajouter_loft(bm, anneaux_bassin, MAT_ACIER_SOMBRE, lisse=False)

    # 2. Ceinture de guerre large en cuir bleu nuit + segments blindés + boucle.
    anneaux_ceinture = [
        anneau_superellipse(Vector((0.0, 0.002, 0.915)), 0.242, 0.188, 12, puissance=3.2),
        anneau_superellipse(Vector((0.0, 0.002, 0.975)), 0.248, 0.194, 12, puissance=3.2),
        anneau_superellipse(Vector((0.0, 0.002, 1.032)), 0.238, 0.186, 12, puissance=3.2),
    ]
    ajouter_loft(bm, anneaux_ceinture, MAT_TISSU_NORDIQUE, lisse=False)

    # Boucle centrale massive (fer oxydé + cœur acier + fine encoche bleu glacier).
    ajouter_boite_chanfreinee(
        bm, Vector((0.0, -0.200, 0.972)), (0.072, 0.026, 0.062),
        MAT_FER_OXYDE, chanfrein=0.010, effilement_haut=(0.94, 0.95),
    )
    ajouter_prisme(
        bm, Vector((0.0, -0.218, 0.972)), (0.044, 0.014, 0.038),
        MAT_ACIER_NORDIQUE, effilement_haut=(0.90, 0.95),
    )
    ajouter_prisme(
        bm, Vector((0.0, -0.228, 0.972)), (0.011, 0.008, 0.028),
        MAT_VEINE_GLACIER,
    )

    # Plaques d'armure de ceinture sur les flancs et l'arrière.
    for ang_deg in (-145.0, -90.0, -35.0, 35.0, 90.0, 145.0):
        rad = math.radians(ang_deg)
        # Position sur le pourtour de la ceinture (y = +cos pour l'arrière, x = sin).
        px = math.sin(rad) * 0.245
        py = math.cos(rad) * 0.190
        ajouter_prisme(
            bm,
            Vector((px, py, 0.972)),
            (0.036, 0.018, 0.048),
            MAT_ACIER_SOMBRE if abs(ang_deg) < 100.0 else MAT_FER_OXYDE,
            rot_euler=(0.0, 0.0, -rad),
        )

    # 3. Tassettes latérales de hanche (évasent la silhouette basse).
    for cote in (1.0, -1.0):
        ang_lat = 0.0 if cote > 0 else math.pi
        grille_tassette = _grille_arc_cylindre(
            [Vector((0.0, 0.005, 0.935)), Vector((0.0, 0.005, 0.815)), Vector((0.0, 0.005, 0.695))],
            [0.248, 0.278, 0.292],
            [0.190, 0.206, 0.212],
            ang_lat - math.radians(34.0),
            ang_lat + math.radians(34.0),
            n_cols=3,
            saillie_centrale=0.018,
        )
        ajouter_panneau_courbe(bm, grille_tassette, 0.020, MAT_ACIER_NORDIQUE, lisse=False)

        # Liseré inférieur sombre de tasette + 2 rivets.
        grille_bord_t = _grille_arc_cylindre(
            [Vector((0.0, 0.005, 0.720)), Vector((0.0, 0.005, 0.672))],
            [0.292, 0.298],
            [0.212, 0.216],
            ang_lat - math.radians(32.0),
            ang_lat + math.radians(32.0),
            n_cols=3,
            saillie_centrale=0.016,
        )
        ajouter_panneau_courbe(bm, grille_bord_t, 0.024, MAT_ACIER_SOMBRE, lisse=False)
        ajouter_rivet(
            bm,
            Vector((cote * 0.268, -0.055, 0.890)),
            Vector((cote, -0.25, 0.0)),
            MAT_FER_OXYDE,
        )
        ajouter_rivet(
            bm,
            Vector((cote * 0.268, 0.065, 0.890)),
            Vector((cote, 0.25, 0.0)),
            MAT_FER_OXYDE,
        )

    # 4. Tabard avant court fendu en deux pans avec ourlets acier clair + veine glacier.
    for cote in (1.0, -1.0):
        # Fente centrale qui s'ouvre nettement vers le bas (Z = 0,92 -> 0,43), dégagée des genoux.
        niveaux_av = [
            # (z, x_int, x_ext, y_centre, bombe)
            (0.925, 0.008, 0.132, -0.205, -0.010),
            (0.760, 0.012, 0.146, -0.230, -0.014),
            (0.590, 0.028, 0.158, -0.254, -0.014),
            (0.455, 0.046, 0.168, -0.272, -0.012),
        ]
        grille_tabard = []
        for z, xi, xe, yc, bombe in niveaux_av:
            xm = (xi + xe) * 0.5
            ligne = [
                Vector((cote * xi, yc, z)),
                Vector((cote * xm, yc + bombe, z)),
                Vector((cote * xe, yc + 0.022, z + 0.025 if z < 0.50 else z)),
            ]
            if cote < 0:
                ligne.reverse()
            grille_tabard.append(ligne)
        ajouter_panneau_courbe(bm, grille_tabard, 0.018, MAT_TISSU_NORDIQUE, lisse=False)

        # Ourlet inférieur acier clair brillant pour détacher la silhouette du sol sombre.
        grille_ourlet_av = []
        for z, xi, xe, yc, dz_ext in (
            (0.478, 0.042, 0.166, -0.268, 0.022),
            (0.422, 0.050, 0.172, -0.278, 0.026),
        ):
            xm = (xi + xe) * 0.5
            ligne = [
                Vector((cote * xi, yc, z)),
                Vector((cote * xm, yc - 0.013, z + dz_ext * 0.35)),
                Vector((cote * xe, yc + 0.022, z + dz_ext)),
            ]
            if cote < 0:
                ligne.reverse()
            grille_ourlet_av.append(ligne)
        ajouter_panneau_courbe(bm, grille_ourlet_av, 0.024, MAT_ACIER_NORDIQUE, lisse=False)

        # Fine ligne bleu glacier au-dessus de l'ourlet acier.
        grille_veine_av = []
        for z, xi, xe, yc in ((0.496, 0.040, 0.162, -0.270), (0.480, 0.042, 0.164, -0.273)):
            xm = (xi + xe) * 0.5
            ligne = [
                Vector((cote * xi, yc, z)),
                Vector((cote * xm, yc - 0.014, z + 0.008)),
                Vector((cote * xe, yc + 0.020, z + 0.020)),
            ]
            if cote < 0:
                ligne.reverse()
            grille_veine_av.append(ligne)
        ajouter_panneau_courbe(bm, grille_veine_av, 0.022, MAT_VEINE_GLACIER, lisse=False)

    # 5. Manteau court arrière fendu en deux pans évasés (détache la silhouette de dos et 3/4).
    for cote in (1.0, -1.0):
        niveaux_ar = [
            # (z, x_int, x_ext, y_int, y_ext)
            (1.010, 0.012, 0.215, 0.188, 0.155),
            (0.840, 0.018, 0.255, 0.235, 0.190),
            (0.660, 0.036, 0.295, 0.295, 0.245),
            (0.490, 0.062, 0.335, 0.365, 0.310),
        ]
        grille_manteau = []
        for z, xi, xe, yi, ye in niveaux_ar:
            x1 = xi + (xe - xi) * 0.36
            x2 = xi + (xe - xi) * 0.72
            y1 = yi + (ye - yi) * 0.25 + 0.016
            y2 = yi + (ye - yi) * 0.65 + 0.010
            ligne = [
                Vector((cote * xi, yi, z)),
                Vector((cote * x1, y1, z)),
                Vector((cote * x2, y2, z + (0.012 if z < 0.55 else 0.0))),
                Vector((cote * xe, ye, z + (0.032 if z < 0.55 else 0.0))),
            ]
            if cote < 0:
                ligne.reverse()
            grille_manteau.append(ligne)
        ajouter_panneau_courbe(bm, grille_manteau, 0.022, MAT_TISSU_NORDIQUE, lisse=False)

        # Ourlet inférieur renforcé en acier clair nordique.
        grille_ourlet_ar = []
        for z, xi, xe, yi, ye in (
            (0.515, 0.056, 0.330, 0.354, 0.300),
            (0.455, 0.068, 0.348, 0.382, 0.326),
        ):
            x1 = xi + (xe - xi) * 0.36
            x2 = xi + (xe - xi) * 0.72
            y1 = yi + (ye - yi) * 0.25 + 0.016
            y2 = yi + (ye - yi) * 0.65 + 0.010
            ligne = [
                Vector((cote * xi, yi, z)),
                Vector((cote * x1, y1, z + 0.008)),
                Vector((cote * x2, y2, z + 0.020)),
                Vector((cote * xe, ye, z + 0.036)),
            ]
            if cote < 0:
                ligne.reverse()
            grille_ourlet_ar.append(ligne)
        ajouter_panneau_courbe(bm, grille_ourlet_ar, 0.028, MAT_ACIER_NORDIQUE, lisse=False)

        # Rivets de lestage sur le bord du manteau.
        ajouter_rivet(
            bm, Vector((cote * 0.145, 0.376, 0.490)), Vector((cote * 0.2, 0.95, 0.15)), MAT_FER_OXYDE
        )
        ajouter_rivet(
            bm, Vector((cote * 0.285, 0.342, 0.512)), Vector((cote * 0.45, 0.85, 0.15)), MAT_FER_OXYDE
        )


def construire_torse_cuirasse_et_gorgerin(bm: bmesh.types.BMesh) -> None:
    """Abdomen segmenté, cuirasse anguleuse massive, cœur résonateur sternal et gorgerin."""
    # 1. Abdomen et cœur de torse en acier sombre (silhouette en V puissante).
    anneaux_torse = [
        anneau_superellipse(Vector((0.0, 0.002, 1.005)), 0.212, 0.162, 10, puissance=3.0),
        anneau_superellipse(Vector((0.0, 0.000, 1.110)), 0.232, 0.174, 10, puissance=3.0),
        anneau_superellipse(Vector((0.0, -0.005, 1.225)), 0.268, 0.194, 10, puissance=3.2, aplat_avant=1.06),
        anneau_superellipse(Vector((0.0, -0.008, 1.385)), 0.312, 0.208, 10, puissance=3.4, aplat_avant=1.08),
        anneau_superellipse(Vector((0.0, 0.000, 1.505)), 0.298, 0.192, 10, puissance=3.2),
        anneau_superellipse(Vector((0.0, 0.004, 1.568)), 0.228, 0.162, 10, puissance=2.8),
    ]
    ajouter_loft(bm, anneaux_torse, MAT_ACIER_SOMBRE, lisse=False)

    # Bandes abdominales horizontales en acier nordique (3 lames superposées).
    for z_lame, rx_l, ry_l in ((1.068, 0.230, 0.178), (1.132, 0.246, 0.188), (1.196, 0.264, 0.198)):
        grille_lame = _grille_arc_cylindre(
            [Vector((0.0, -0.004, z_lame - 0.024)), Vector((0.0, -0.004, z_lame + 0.024))],
            [rx_l, rx_l + 0.008],
            [ry_l, ry_l + 0.008],
            math.radians(-140.0),
            math.radians(-40.0),
            n_cols=4,
            saillie_centrale=0.018,
        )
        ajouter_panneau_courbe(bm, grille_lame, 0.016, MAT_ACIER_NORDIQUE, lisse=False)

    # 2. Plaques pectorales asymétriquement accentuées (cuirasse nordique à facettes).
    for cote in (1.0, -1.0):
        # Plaque pectorale gauche/droite encadrant le cœur sternal.
        ang_debut = math.radians(-82.0) if cote > 0 else math.radians(-158.0)
        ang_fin = math.radians(-22.0) if cote > 0 else math.radians(-98.0)
        grille_pec = _grille_arc_cylindre(
            [
                Vector((0.0, -0.008, 1.245)),
                Vector((0.0, -0.012, 1.385)),
                Vector((0.0, -0.004, 1.515)),
            ],
            [0.278, 0.326, 0.296],
            [0.205, 0.226, 0.204],
            ang_debut,
            ang_fin,
            n_cols=4,
            saillie_centrale=0.022,
        )
        ajouter_panneau_courbe(bm, grille_pec, 0.026, MAT_ACIER_NORDIQUE, lisse=False)

        # Rivets d'angle supérieurs de cuirasse.
        ajouter_rivet(
            bm,
            Vector((cote * 0.215, -0.175, 1.475)),
            Vector((cote * 0.45, -0.85, 0.20)),
            MAT_FER_OXYDE,
            rayon=0.013,
        )
        ajouter_rivet(
            bm,
            Vector((cote * 0.235, -0.155, 1.315)),
            Vector((cote * 0.55, -0.80, -0.10)),
            MAT_FER_OXYDE,
            rayon=0.013,
        )

    # 3. Plaque dorsale blindée recevant le harnais acoustique.
    grille_dos = _grille_arc_cylindre(
        [Vector((0.0, 0.004, 1.160)), Vector((0.0, 0.006, 1.360)), Vector((0.0, 0.006, 1.525))],
        [0.258, 0.312, 0.276],
        [0.186, 0.212, 0.194],
        math.radians(32.0),
        math.radians(148.0),
        n_cols=4,
        saillie_centrale=0.016,
    )
    ajouter_panneau_courbe(bm, grille_dos, 0.024, MAT_ACIER_NORDIQUE, lisse=False)

    # 4. Cœur résonateur sternal (grille acoustique sombre + noyau bleu glacier).
    ajouter_boite_chanfreinee(
        bm,
        Vector((0.0, -0.232, 1.380)),
        (0.068, 0.024, 0.095),
        MAT_ACIER_SOMBRE,
        rot_euler=(math.radians(-6.0), 0.0, 0.0),
        chanfrein=0.012,
        effilement_haut=(1.12, 0.96),
    )
    ajouter_prisme(
        bm,
        Vector((0.0, -0.250, 1.380)),
        (0.036, 0.010, 0.072),
        MAT_VEINE_GLACIER,
        rot_euler=(math.radians(-6.0), 0.0, 0.0),
        effilement_haut=(1.15, 1.0),
    )
    # Deux barreaux de protection en fer oxydé devant le cœur sternal.
    for z_bar in (1.352, 1.408):
        ajouter_prisme(
            bm,
            Vector((0.0, -0.258, z_bar)),
            (0.056, 0.009, 0.011),
            MAT_FER_OXYDE,
            rot_euler=(math.radians(-6.0), 0.0, 0.0),
        )

    # 5. Sangles diagonales de harnais dorsal passant sur les clavicules.
    for cote in (1.0, -1.0):
        pts_sangle = [
            Vector((cote * 0.135, 0.210, 1.480)),
            Vector((cote * 0.155, 0.110, 1.585)),
            Vector((cote * 0.155, -0.060, 1.585)),
            Vector((cote * 0.140, -0.195, 1.500)),
            Vector((cote * 0.165, -0.218, 1.335)),
            Vector((cote * 0.215, -0.150, 1.185)),
        ]
        ajouter_tube_courbe(bm, pts_sangle, 0.020, MAT_TISSU_NORDIQUE, n_cotes=6, lisse=False)
        # Agrafe métallique claviculaire en fer oxydé.
        ajouter_prisme(
            bm,
            Vector((cote * 0.146, -0.198, 1.495)),
            (0.028, 0.022, 0.026),
            MAT_FER_OXYDE,
            rot_euler=(math.radians(28.0), 0.0, cote * math.radians(-12.0)),
        )

    # 6. Gorgerin massif protégeant la base du cou + manchon cervical fermé.
    anneaux_gorgerin = [
        anneau_superellipse(Vector((0.0, -0.008, 1.525)), 0.188, 0.168, 12, puissance=2.8, aplat_avant=1.10),
        anneau_superellipse(Vector((0.0, -0.010, 1.585)), 0.172, 0.158, 12, puissance=2.6, aplat_avant=1.12),
        anneau_superellipse(Vector((0.0, -0.010, 1.638)), 0.145, 0.142, 12, puissance=2.4, aplat_avant=1.08),
    ]
    ajouter_loft(bm, anneaux_gorgerin, MAT_ACIER_NORDIQUE, lisse=False)

    # Rebord supérieur sombre du gorgerin + 3 rivets frontaux.
    anneaux_bord_g = [
        anneau_superellipse(Vector((0.0, -0.010, 1.622)), 0.150, 0.146, 12, puissance=2.4, aplat_avant=1.08),
        anneau_superellipse(Vector((0.0, -0.010, 1.648)), 0.138, 0.136, 12, puissance=2.4, aplat_avant=1.06),
    ]
    ajouter_loft(bm, anneaux_bord_g, MAT_ACIER_SOMBRE, lisse=False)

    for ang_r in (-50.0, 0.0, 50.0):
        rad = math.radians(ang_r)
        p_r = Vector((math.sin(rad) * 0.168, -0.010 - math.cos(rad) * 0.174, 1.582))
        ajouter_rivet(bm, p_r, Vector((math.sin(rad), -math.cos(rad), 0.18)), MAT_FER_OXYDE, rayon=0.011, hauteur=0.009)

    # Cou blindé étanche reliant le torse à l'intérieur du casque.
    anneaux_cou = [
        anneau_superellipse(Vector((0.0, -0.010, 1.560)), 0.092, 0.095, 10, puissance=2.0),
        anneau_superellipse(Vector((0.0, -0.012, 1.650)), 0.082, 0.086, 10, puissance=2.0),
        anneau_superellipse(Vector((0.0, -0.015, 1.720)), 0.080, 0.084, 10, puissance=2.0),
    ]
    ajouter_loft(bm, anneaux_cou, MAT_TISSU_NORDIQUE, lisse=True)


def construire_casque_nordique(bm: bmesh.types.BMesh) -> None:
    """Casque fermé nordique sans cornes : dôme facetté, crête sagittale à Z = 2,00 m et visière bleu glacier."""
    centre_tete = Vector((0.0, -0.018, 1.810))

    # 1. Calotte interne fermée sombre (garantit l'absence de tout jour derrière la visière).
    anneaux_interne = [
        anneau_superellipse(centre_tete + Vector((0.0, 0.005, -0.140)), 0.096, 0.112, 12, puissance=2.2),
        anneau_superellipse(centre_tete + Vector((0.0, 0.000, -0.060)), 0.114, 0.128, 12, puissance=2.2),
        anneau_superellipse(centre_tete + Vector((0.0, 0.000, 0.015)), 0.118, 0.132, 12, puissance=2.2),
        anneau_superellipse(centre_tete + Vector((0.0, 0.005, 0.095)), 0.102, 0.114, 12, puissance=2.2),
        anneau_superellipse(centre_tete + Vector((0.0, 0.008, 0.145)), 0.055, 0.066, 12, puissance=2.2),
    ]
    ajouter_loft(bm, anneaux_interne, MAT_ACIER_SOMBRE, lisse=True)

    # 2. Dôme externe nordique à facettes (sans cornes, sourcil saillant vers -Y).
    # phase = 0.0 place une arête nette au centre du front et de la nuque.
    anneaux_dome = [
        anneau_superellipse(
            centre_tete + Vector((0.0, 0.004, 0.012)), 0.132, 0.148, 14,
            puissance=2.4, phase=0.0, aplat_avant=1.14, aplat_arriere=1.04,
        ),
        anneau_superellipse(
            centre_tete + Vector((0.0, 0.004, 0.055)), 0.134, 0.146, 14,
            puissance=2.3, phase=0.0, aplat_avant=1.08, aplat_arriere=1.02,
        ),
        anneau_superellipse(
            centre_tete + Vector((0.0, 0.006, 0.105)), 0.118, 0.130, 14,
            puissance=2.2, phase=0.0, aplat_avant=1.03,
        ),
        anneau_superellipse(
            centre_tete + Vector((0.0, 0.008, 0.148)), 0.082, 0.094, 14,
            puissance=2.2, phase=0.0,
        ),
        anneau_superellipse(
            centre_tete + Vector((0.0, 0.010, 0.168)), 0.036, 0.048, 14,
            puissance=2.2, phase=0.0,
        ),
    ]
    ajouter_loft(bm, anneaux_dome, MAT_ACIER_NORDIQUE, lisse=False)

    # Bandeau frontal riveté + garde-nuque plongeant.
    grille_nuque = _grille_arc_cylindre(
        [
            centre_tete + Vector((0.0, 0.006, 0.030)),
            centre_tete + Vector((0.0, 0.012, -0.055)),
            centre_tete + Vector((0.0, 0.020, -0.128)),
        ],
        [0.134, 0.136, 0.140],
        [0.146, 0.150, 0.154],
        math.radians(28.0),
        math.radians(152.0),
        n_cols=4,
        saillie_centrale=0.012,
    )
    ajouter_panneau_courbe(bm, grille_nuque, 0.018, MAT_ACIER_NORDIQUE, lisse=False)

    # 3. Crête sagittale nordique acérée — point culminant exact à Z = 2,000 m.
    # Construite comme un loft 4 côtés le long de l'arc front -> sommet -> nuque.
    profil_crete = [
        # (y_rel, z_bas, z_haut, demi_ep_bas, demi_ep_haut)
        (-0.158, 1.825, 1.862, 0.018, 0.008),
        (-0.138, 1.880, 1.936, 0.022, 0.009),
        (-0.075, 1.938, 1.988, 0.024, 0.009),
        (0.002, 1.958, 2.000, 0.024, 0.008),
        (0.085, 1.932, 1.982, 0.022, 0.008),
        (0.140, 1.865, 1.915, 0.018, 0.007),
        (0.148, 1.785, 1.820, 0.015, 0.006),
    ]
    anneaux_crete = []
    for yr, zb, zh, eb, eh in profil_crete:
        y = centre_tete.y + yr
        anneaux_crete.append([
            Vector((eb, y, zb)),
            Vector((eh, y, zh)),
            Vector((-eh, y, zh)),
            Vector((-eb, y, zb)),
        ])
    ajouter_loft(bm, anneaux_crete, MAT_ACIER_NORDIQUE, lisse=False)

    # 4. Visière fendue lumineuse bleu glacier + barre nasale nordique.
    grille_visiere = _grille_arc_cylindre(
        [
            centre_tete + Vector((0.0, 0.000, 0.004)),
            centre_tete + Vector((0.0, 0.000, -0.026)),
        ],
        [0.129, 0.128],
        [0.144, 0.142],
        math.radians(-144.0),
        math.radians(-36.0),
        n_cols=6,
        saillie_centrale=0.008,
    )
    ajouter_panneau_courbe(bm, grille_visiere, 0.012, MAT_VEINE_GLACIER, lisse=True)

    # Barre nasale en acier nordique fendant la visière au centre (identité nordique).
    ajouter_prisme(
        bm,
        centre_tete + Vector((0.0, -0.150, -0.010)),
        (0.012, 0.016, 0.036),
        MAT_ACIER_NORDIQUE,
        rot_euler=(math.radians(-10.0), 0.0, 0.0),
        effilement_haut=(1.25, 1.0),
    )

    # 5. Protège-joues et mentonnière / bavière fermée à facettes.
    for cote in (1.0, -1.0):
        ang_d = math.radians(-82.0) if cote > 0 else math.radians(-168.0)
        ang_f = math.radians(-12.0) if cote > 0 else math.radians(-98.0)
        grille_joue = _grille_arc_cylindre(
            [
                centre_tete + Vector((0.0, 0.002, -0.028)),
                centre_tete + Vector((0.0, 0.000, -0.088)),
                centre_tete + Vector((0.0, -0.004, -0.142)),
            ],
            [0.132, 0.124, 0.106],
            [0.144, 0.140, 0.126],
            ang_d,
            ang_f,
            n_cols=3,
            saillie_centrale=0.012,
        )
        ajouter_panneau_courbe(bm, grille_joue, 0.018, MAT_ACIER_NORDIQUE, lisse=False)

    # Mentonnière blindée anguleuse (ferme totalement le bas du visage).
    ajouter_boite_chanfreinee(
        bm,
        centre_tete + Vector((0.0, -0.124, -0.092)),
        (0.068, 0.042, 0.056),
        MAT_ACIER_SOMBRE,
        rot_euler=(math.radians(14.0), 0.0, 0.0),
        chanfrein=0.012,
        effilement_haut=(1.18, 1.05),
    )
    # Plaque de bouche/respirateur facettée acier clair sur le menton.
    ajouter_prisme(
        bm,
        centre_tete + Vector((0.0, -0.156, -0.090)),
        (0.034, 0.016, 0.042),
        MAT_ACIER_NORDIQUE,
        rot_euler=(math.radians(14.0), 0.0, 0.0),
        effilement_haut=(1.20, 0.90),
    )

    # 6. Boîtiers acoustiques temporaux (oreillettes blindées en fer oxydé + point glacier).
    for cote in (1.0, -1.0):
        pos_oreille = centre_tete + Vector((cote * 0.126, 0.006, -0.008))
        axe_o = Vector((cote, 0.0, 0.0))
        ajouter_tour_revolution(
            bm,
            pos_oreille,
            axe_o,
            [(0.000, 0.042), (0.014, 0.044), (0.024, 0.032)],
            MAT_FER_OXYDE,
            n_cotes=8,
            lisse=False,
        )
        ajouter_tour_revolution(
            bm,
            pos_oreille + axe_o * 0.022,
            axe_o,
            [(0.000, 0.014), (0.008, 0.011)],
            MAT_VEINE_GLACIER,
            n_cotes=6,
            lisse=False,
        )


def construire_epaulieres_asymetriques(bm: bmesh.types.BMesh) -> None:
    """Épaulières asymétriques à plaques rivées : gauche (+X) massive, droite (-X) agile."""
    # --- ÉPAULIÈRE GAUCHE (+X) : MASSIVE, À DEUX RANGS, GARDE-COU ET RAINURE GLACIER ---
    centre_g = Vector((0.325, 0.005, 1.465))

    # Plaque principale supérieure bombée et anguleuse.
    grille_g1 = []
    # i parcourt de l'intérieur haut (près du cou) vers l'extérieur bas (+X).
    profil_g1 = [
        # (dx, dz, demi_y, courbe_y)
        (-0.070, 0.185, 0.145, 0.012),
        (0.045, 0.180, 0.185, 0.026),
        (0.165, 0.115, 0.195, 0.030),
        (0.240, 0.005, 0.175, 0.022),
    ]
    for dx, dz, dy_max, cy in profil_g1:
        ligne = []
        for col in range(4):
            t = (col / 3.0) * 2.0 - 1.0  # -1 avant (-Y) à +1 arrière (+Y)
            y = centre_g.y + t * dy_max
            # Courbure enveloppante autour du deltoïde.
            z_curve = dz - (t * t) * 0.042
            x_curve = dx + (1.0 - t * t) * cy
            ligne.append(Vector((centre_g.x + x_curve, y, centre_g.z + z_curve)))
        grille_g1.append(ligne)
    ajouter_panneau_courbe(bm, grille_g1, 0.030, MAT_ACIER_NORDIQUE, lisse=False)

    # Rebord blindé sombre encadrant la crête inférieure externe de la grosse épaulière.
    grille_g_bord = []
    for dx, dz, dy_max in ((0.205, 0.062, 0.188), (0.252, -0.012, 0.178)):
        ligne = []
        for col in range(4):
            t = (col / 3.0) * 2.0 - 1.0
            ligne.append(Vector((
                centre_g.x + dx + (1.0 - t * t) * 0.020,
                centre_g.y + t * dy_max,
                centre_g.z + dz - (t * t) * 0.038,
            )))
        grille_g_bord.append(ligne)
    ajouter_panneau_courbe(bm, grille_g_bord, 0.038, MAT_ACIER_SOMBRE, lisse=False)

    # Garde-cou vertical blindé sur le bord interne de l'épaulière gauche (dégage la tubulure).
    grille_gardecou = []
    for dx, dz, dy_max in ((-0.056, 0.165, 0.135), (-0.068, 0.258, 0.115)):
        ligne = []
        for col in range(3):
            t = (col / 2.0) * 2.0 - 1.0
            ligne.append(Vector((
                centre_g.x + dx - (1.0 - t * t) * 0.012,
                centre_g.y + t * dy_max,
                centre_g.z + dz - (t * t) * 0.022,
            )))
        grille_gardecou.append(ligne)
    ajouter_panneau_courbe(bm, grille_gardecou, 0.026, MAT_ACIER_SOMBRE, lisse=False)

    # Seconde lame inférieure articulée sous le dôme gauche.
    grille_g2 = []
    for dx, dz, dy_max in ((0.145, 0.010, 0.150), (0.195, -0.062, 0.142), (0.215, -0.128, 0.125)):
        ligne = []
        for col in range(4):
            t = (col / 3.0) * 2.0 - 1.0
            ligne.append(Vector((
                centre_g.x + dx + (1.0 - t * t) * 0.022,
                centre_g.y + t * dy_max,
                centre_g.z + dz - (t * t) * 0.028,
            )))
        grille_g2.append(ligne)
    ajouter_panneau_courbe(bm, grille_g2, 0.022, MAT_ACIER_NORDIQUE, lisse=False)

    # Fine rainure lumineuse bleu glacier sur l'arête supérieure de l'épaulière gauche.
    grille_g_veine = []
    for dx, dz in ((0.032, 0.196), (0.062, 0.184)):
        ligne = []
        for col in range(4):
            t = (col / 3.0) * 2.0 - 1.0
            ligne.append(Vector((
                centre_g.x + dx + (1.0 - t * t) * 0.024,
                centre_g.y + t * 0.148,
                centre_g.z + dz - (t * t) * 0.038,
            )))
        grille_g_veine.append(ligne)
    ajouter_panneau_courbe(bm, grille_g_veine, 0.016, MAT_VEINE_GLACIER, lisse=False)

    # 6 rivets hexagonaux en fer oxydé ancrés sur les plaques de l'épaulière gauche.
    rivets_g = [
        (Vector((0.382, -0.140, 1.622)), Vector((0.35, -0.60, 0.72))),
        (Vector((0.382, 0.150, 1.622)), Vector((0.35, 0.60, 0.72))),
        (Vector((0.532, -0.118, 1.522)), Vector((0.78, -0.45, 0.42))),
        (Vector((0.556, 0.005, 1.540)), Vector((0.85, 0.00, 0.52))),
        (Vector((0.532, 0.128, 1.522)), Vector((0.78, 0.45, 0.42))),
        (Vector((0.548, 0.005, 1.402)), Vector((0.95, 0.00, -0.20))),
    ]
    for pos, norm in rivets_g:
        ajouter_rivet(bm, pos, norm, MAT_FER_OXYDE, rayon=0.015, hauteur=0.012)

    # --- ÉPAULIÈRE DROITE (-X) : PLUS COMPACTE ET AGILE (BRAS D'ARME) ---
    centre_d = Vector((-0.315, 0.008, 1.455))

    # Calotte supérieure profilée vers l'arrière.
    grille_d1 = []
    profil_d1 = [
        (0.065, 0.150, 0.120, 0.010),
        (-0.040, 0.158, 0.148, 0.022),
        (-0.145, 0.095, 0.152, 0.022),
        (-0.185, 0.005, 0.138, 0.016),
    ]
    for dx, dz, dy_max, cy in profil_d1:
        ligne = []
        for col in range(4):
            t = (col / 3.0) * 2.0 - 1.0
            ligne.append(Vector((
                centre_d.x + dx - (1.0 - t * t) * cy,
                centre_d.y + t * dy_max,
                centre_d.z + dz - (t * t) * 0.032,
            )))
        grille_d1.append(ligne)
    ajouter_panneau_courbe(bm, grille_d1, 0.024, MAT_ACIER_NORDIQUE, lisse=False)

    # Lame inférieure sombre de mobilité.
    grille_d2 = []
    for dx, dz, dy_max in ((-0.125, 0.012, 0.128), (-0.172, -0.065, 0.118)):
        ligne = []
        for col in range(3):
            t = (col / 2.0) * 2.0 - 1.0
            ligne.append(Vector((
                centre_d.x + dx - (1.0 - t * t) * 0.018,
                centre_d.y + t * dy_max,
                centre_d.z + dz - (t * t) * 0.024,
            )))
        grille_d2.append(ligne)
    ajouter_panneau_courbe(bm, grille_d2, 0.020, MAT_ACIER_SOMBRE, lisse=False)

    # Bandeau de renfort oxydé et 3 rivets sur l'épaulière droite.
    grille_d_bande = []
    for dx, dz in ((-0.025, 0.168), (-0.068, 0.152)):
        ligne = []
        for col in range(3):
            t = (col / 2.0) * 2.0 - 1.0
            ligne.append(Vector((
                centre_d.x + dx - (1.0 - t * t) * 0.022,
                centre_d.y + t * 0.138,
                centre_d.z + dz - (t * t) * 0.030,
            )))
        grille_d_bande.append(ligne)
    ajouter_panneau_courbe(bm, grille_d_bande, 0.018, MAT_FER_OXYDE, lisse=False)

    for pos, norm in (
        (Vector((-0.468, -0.090, 1.538)), Vector((-0.72, -0.48, 0.48))),
        (Vector((-0.485, 0.008, 1.552)), Vector((-0.85, 0.00, 0.52))),
        (Vector((-0.468, 0.106, 1.538)), Vector((-0.72, 0.48, 0.48))),
    ):
        ajouter_rivet(bm, pos, norm, MAT_FER_OXYDE, rayon=0.013, hauteur=0.011)


def construire_bras_et_gantelets(bm: bmesh.types.BMesh) -> None:
    """Bras musclés en posture de combat prête, coudières, avant-bras blindés et gantelets fermés."""
    bras_liste = [
        {
            "cote": 1.0,  # Bras gauche (+X) : garde légèrement relevée
            "epaule": Vector((0.315, 0.005, 1.455)),
            "coude": Vector((0.415, 0.042, 1.185)),
            "poignet": Vector((0.388, -0.145, 0.955)),
            "poing": Vector((0.368, -0.215, 0.892)),
        },
        {
            "cote": -1.0,  # Bras droit (-X) : posture d'arme prête, légèrement plus ouverte
            "epaule": Vector((-0.308, 0.010, 1.448)),
            "coude": Vector((-0.420, 0.062, 1.168)),
            "poignet": Vector((-0.425, -0.105, 0.922)),
            "poing": Vector((-0.415, -0.180, 0.858)),
        },
    ]

    for b in bras_liste:
        cote = b["cote"]
        epaule = b["epaule"]
        coude = b["coude"]
        poignet = b["poignet"]
        poing = b["poing"]

        # 1. Haut du bras (manche gambison bleu nuit + plaque biceps sombre).
        ajouter_tube_courbe(
            bm,
            [epaule, epaule.lerp(coude, 0.48), coude],
            0.082,
            MAT_TISSU_NORDIQUE,
            n_cotes=8,
            lisse=True,
            rayons=[0.088, 0.082, 0.072],
        )

        # Plaque blindée externe du biceps.
        dir_haut = (coude - epaule).normalized()
        rot_bicep = dir_haut.to_track_quat("-Z", "Y").to_euler()
        ajouter_prisme(
            bm,
            epaule.lerp(coude, 0.52) + Vector((cote * 0.056, 0.005, 0.0)),
            (0.036, 0.064, 0.088),
            MAT_ACIER_SOMBRE,
            rot_euler=(rot_bicep.x, rot_bicep.y, rot_bicep.z),
            effilement_haut=(0.86, 0.90),
        )

        # 2. Coudière anguleuse en acier nordique + rivet externe.
        dir_coude = ((coude - epaule).normalized() + (coude - poignet).normalized()).normalized()
        ajouter_boite_chanfreinee(
            bm,
            coude + dir_coude * 0.030,
            (0.056, 0.062, 0.064),
            MAT_ACIER_NORDIQUE,
            rot_euler=(math.radians(24.0), cote * math.radians(-12.0), 0.0),
            chanfrein=0.012,
        )
        ajouter_rivet(
            bm,
            coude + Vector((cote * 0.072, 0.025, 0.0)),
            Vector((cote, 0.35, 0.0)),
            MAT_FER_OXYDE,
            rayon=0.012,
        )

        # 3. Avant-bras / Brassard blindé nordique (effilé vers le poignet avec arête externe).
        dir_avb = (poignet - coude).normalized()
        pts_avb = [
            coude + dir_avb * 0.015,
            coude.lerp(poignet, 0.35),
            coude.lerp(poignet, 0.72),
            poignet,
        ]
        ajouter_tube_courbe(
            bm,
            pts_avb,
            0.076,
            MAT_ACIER_NORDIQUE,
            n_cotes=8,
            lisse=False,
            rayons=[0.078, 0.084, 0.074, 0.064],
            phase=math.pi / 8,
        )

        # Manchette de poignet en fer oxydé.
        ajouter_tour_revolution(
            bm,
            poignet - dir_avb * 0.032,
            dir_avb,
            [(0.0, 0.072), (0.034, 0.068)],
            MAT_FER_OXYDE,
            n_cotes=8,
            lisse=False,
        )

        # Crête blindée externe + fine veine lumineuse bleu glacier le long de l'avant-bras.
        axe_ext = Vector((cote, 0.0, 0.15)).normalized()
        p_veine_1 = coude.lerp(poignet, 0.22) + axe_ext * 0.080
        p_veine_2 = coude.lerp(poignet, 0.78) + axe_ext * 0.070
        ajouter_tube_courbe(
            bm, [p_veine_1, p_veine_2], 0.010, MAT_VEINE_GLACIER, n_cotes=4, lisse=False
        )

        # 4. Gantelet lourd fermé (poing prêt au combat).
        dir_main = (poing - poignet).normalized()
        rot_main = dir_main.to_track_quat("-Z", "Y").to_euler()
        # Corps blindé du dos de la main / paume.
        ajouter_boite_chanfreinee(
            bm,
            poing,
            (0.052, 0.058, 0.056),
            MAT_ACIER_SOMBRE,
            rot_euler=(rot_main.x, rot_main.y, rot_main.z),
            chanfrein=0.010,
        )
        # Plaque dorsale + protège-phalanges en acier nordique.
        ajouter_prisme(
            bm,
            poing + Vector((cote * 0.032, -0.016, 0.010)),
            (0.026, 0.052, 0.048),
            MAT_ACIER_NORDIQUE,
            rot_euler=(rot_main.x, rot_main.y, rot_main.z),
            effilement_haut=(0.85, 0.92),
        )
        # Bloc de doigts repliés + pouce blindé.
        ajouter_prisme(
            bm,
            poing + dir_main * 0.048 + Vector((-cote * 0.012, 0.0, 0.0)),
            (0.042, 0.048, 0.034),
            MAT_ACIER_SOMBRE,
            rot_euler=(rot_main.x, rot_main.y, rot_main.z),
        )
        ajouter_prisme(
            bm,
            poing + Vector((-cote * 0.042, -0.024, 0.008)),
            (0.022, 0.026, 0.036),
            MAT_ACIER_NORDIQUE,
            rot_euler=(rot_main.x, rot_main.y, rot_main.z),
        )


def construire_harnais_dorsal_acoustique(bm: bmesh.types.BMesh) -> None:
    """Harnais dorsal signature : châssis d'ampli, 2 bobines/résonateurs en cage et tubulures rigides."""
    # 1. Châssis central d'amplificateur ancien fixé sur la colonne dorsale.
    ajouter_boite_chanfreinee(
        bm,
        Vector((0.0, 0.258, 1.325)),
        (0.145, 0.088, 0.205),
        MAT_ACIER_SOMBRE,
        rot_euler=(math.radians(6.0), 0.0, 0.0),
        chanfrein=0.016,
        effilement_haut=(1.12, 0.94),
    )

    # 4 cornières de blindage en fer oxydé + 4 boulons aux coins du châssis.
    for cx in (-1.0, 1.0):
        ajouter_prisme(
            bm,
            Vector((cx * 0.142, 0.305, 1.325)),
            (0.022, 0.042, 0.190),
            MAT_FER_OXYDE,
            rot_euler=(math.radians(6.0), 0.0, 0.0),
            effilement_haut=(1.05, 1.0),
        )
        for cz in (1.175, 1.475):
            ajouter_rivet(
                bm,
                Vector((cx * 0.132, 0.348, cz)),
                Vector((cx * 0.22, 0.96, 0.10)),
                MAT_FER_OXYDE,
                rayon=0.013,
            )

    # Ailettes de refroidissement horizontales d'ampli ancien sur la face arrière.
    for z_ailette in (1.205, 1.265, 1.325, 1.385, 1.445):
        y_a = 0.346 + (z_ailette - 1.325) * 0.10
        ajouter_prisme(
            bm,
            Vector((0.0, y_a, z_ailette)),
            (0.108, 0.016, 0.012),
            MAT_ACIER_NORDIQUE,
            rot_euler=(math.radians(6.0), 0.0, 0.0),
        )

    # Barre lumineuse verticale bleu glacier intégrée au centre du châssis dorsal.
    ajouter_prisme(
        bm,
        Vector((0.0, 0.352, 1.325)),
        (0.018, 0.012, 0.145),
        MAT_VEINE_GLACIER,
        rot_euler=(math.radians(6.0), 0.0, 0.0),
    )

    # 2. Deux bobines / résonateurs acoustiques inclinés en V derrière les épaules.
    # Point culminant autour de Z = 1,88 m (encadre fièrement la crête du casque à 2,00 m).
    for cote in (1.0, -1.0):
        base = Vector((cote * 0.198, 0.258, 1.355))
        axe = Vector((cote * 0.295, 0.135, 0.946)).normalized()
        ref = Vector((0.0, 0.0, 1.0)) if abs(axe.z) < 0.9 else Vector((1.0, 0.0, 0.0))
        u_cyl = axe.cross(ref).normalized()
        v_cyl = axe.cross(u_cyl).normalized()

        # Bras de support reliant le châssis central à l'embase de la bobine.
        ajouter_tube_courbe(
            bm,
            [Vector((cote * 0.115, 0.258, 1.410)), base + axe * 0.045],
            0.032,
            MAT_ACIER_SOMBRE,
            n_cotes=6,
            lisse=False,
        )

        # Embase blindée inférieure de la bobine.
        ajouter_tour_revolution(
            bm,
            base,
            axe,
            [(0.000, 0.064), (0.045, 0.082), (0.072, 0.076)],
            MAT_ACIER_SOMBRE,
            n_cotes=10,
            lisse=False,
        )

        # Noyau acoustique lumineux interne (bleu glacier maîtrisé).
        ajouter_tour_revolution(
            bm,
            base,
            axe,
            [(0.068, 0.056), (0.415, 0.054)],
            MAT_VEINE_GLACIER,
            n_cotes=10,
            lisse=True,
        )

        # Quatre ailettes / spires empilées d'ampli ancien (alternance acier clair et fer oxydé).
        spires = [
            (0.095, 0.132, 0.086, MAT_ACIER_NORDIQUE),
            (0.180, 0.214, 0.088, MAT_FER_OXYDE),
            (0.264, 0.298, 0.088, MAT_ACIER_NORDIQUE),
            (0.348, 0.382, 0.086, MAT_FER_OXYDE),
        ]
        for h0, h1, rad_s, mat_s in spires:
            ajouter_tour_revolution(
                bm, base, axe, [(h0, rad_s), (h1, rad_s)], mat_s, n_cotes=10, lisse=False
            )

        # Pavillon / couronne acoustique évasée au sommet de chaque résonateur.
        ajouter_tour_revolution(
            bm,
            base,
            axe,
            [(0.405, 0.074), (0.455, 0.096), (0.505, 0.098), (0.518, 0.080)],
            MAT_ACIER_NORDIQUE,
            n_cotes=10,
            lisse=False,
        )
        # Buse acoustique sombre au sommet du pavillon.
        ajouter_tour_revolution(
            bm,
            base,
            axe,
            [(0.495, 0.064), (0.522, 0.056)],
            MAT_ACIER_SOMBRE,
            n_cotes=10,
            lisse=False,
        )

        # Trois barreaux de cage protectrice (style lampe d'ampli ancien) en fer oxydé.
        for idx_bar in range(3):
            ang = math.radians(idx_bar * 120.0 + (20.0 if cote > 0 else 40.0))
            decal = (u_cyl * math.cos(ang) + v_cyl * math.sin(ang)) * 0.092
            pts_bar = [
                base + axe * 0.042 + decal * 0.85,
                base + axe * 0.075 + decal,
                base + axe * 0.425 + decal,
                base + axe * 0.458 + decal * 0.88,
            ]
            ajouter_tube_courbe(bm, pts_bar, 0.011, MAT_FER_OXYDE, n_cotes=4, lisse=False)

        # 3. Tubulures rigides supérieures (archent entre gorgerin et garde-cou vers le torse).
        p_sortie_haut = base + axe * 0.285 + Vector((-cote * 0.045, -0.025, 0.0))
        pts_tube_haut = [
            p_sortie_haut,
            Vector((cote * 0.220, 0.235, 1.662)),
            Vector((cote * 0.192, 0.125, 1.682)),
            Vector((cote * 0.180, -0.015, 1.640)),
            Vector((cote * 0.172, -0.135, 1.562)),
            Vector((cote * 0.168, -0.185, 1.495)),
        ]
        ajouter_tube_courbe(bm, pts_tube_haut, 0.020, MAT_FER_OXYDE, n_cotes=8, lisse=True)

        # Colliers de serrage en acier sombre sur la tubulure supérieure + prise pectorale.
        for idx_col in (1, 3):
            c_dir = (pts_tube_haut[idx_col + 1] - pts_tube_haut[idx_col - 1]).normalized()
            ajouter_tour_revolution(
                bm,
                pts_tube_haut[idx_col] - c_dir * 0.016,
                c_dir,
                [(0.0, 0.028), (0.032, 0.028)],
                MAT_ACIER_SOMBRE,
                n_cotes=8,
                lisse=False,
            )
        dir_prise = (pts_tube_haut[-1] - pts_tube_haut[-2]).normalized()
        ajouter_tour_revolution(
            bm,
            pts_tube_haut[-1] - dir_prise * 0.022,
            dir_prise,
            [(0.0, 0.032), (0.032, 0.036)],
            MAT_ACIER_SOMBRE,
            n_cotes=8,
            lisse=False,
        )

        # 4. Tubulures rigides inférieures (retour de chaque bobine vers le bas du châssis dorsal).
        pts_tube_bas = [
            base + axe * 0.020,
            Vector((cote * 0.212, 0.292, 1.245)),
            Vector((cote * 0.195, 0.300, 1.185)),
            Vector((cote * 0.125, 0.285, 1.180)),
        ]
        ajouter_tube_courbe(bm, pts_tube_bas, 0.018, MAT_FER_OXYDE, n_cotes=8, lisse=True)
        ajouter_tour_revolution(
            bm,
            Vector((cote * 0.212, 0.292, 1.260)),
            Vector((0.0, 0.0, -1.0)),
            [(0.0, 0.026), (0.028, 0.026)],
            MAT_ACIER_SOMBRE,
            n_cotes=8,
            lisse=False,
        )

    # 5. Collecteur transversal rigide reliant directement les deux bobines au-dessus du châssis.
    pts_pont = [
        Vector((-0.255, 0.282, 1.545)),
        Vector((-0.120, 0.322, 1.528)),
        Vector((0.000, 0.332, 1.522)),
        Vector((0.120, 0.322, 1.528)),
        Vector((0.255, 0.282, 1.545)),
    ]
    ajouter_tube_courbe(bm, pts_pont, 0.021, MAT_ACIER_SOMBRE, n_cotes=8, lisse=True)

    # Tambour régulateur central en fer oxydé sur le collecteur transversal.
    ajouter_tour_revolution(
        bm,
        Vector((-0.038, 0.332, 1.522)),
        Vector((1.0, 0.0, 0.0)),
        [(0.0, 0.036), (0.076, 0.036)],
        MAT_FER_OXYDE,
        n_cotes=8,
        lisse=False,
    )


def construire_heros() -> bpy.types.Object:
    """Assemble le maillage unique `Heros_Guerrier` et lui assigne ses 5 matériaux PBR."""
    bm = bmesh.new()

    construire_jambes_et_bottes(bm)
    construire_bassin_ceinture_et_tabards(bm)
    construire_torse_cuirasse_et_gorgerin(bm)
    construire_casque_nordique(bm)
    construire_epaulieres_asymetriques(bm)
    construire_bras_et_gantelets(bm)
    construire_harnais_dorsal_acoustique(bm)

    mesh = bpy.data.meshes.new("Heros_Guerrier_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    for mat in construire_materiaux():
        mesh.materials.append(mat)

    objet = bpy.data.objects.new("Heros_Guerrier", mesh)
    bpy.context.scene.collection.objects.link(objet)

    # Active un léger contraste d'arêtes en Workbench pour lisibilité de l'aperçu PNG.
    try:
        shading = bpy.context.scene.display.shading
        shading.color_type = "MATERIAL"
        shading.show_cavity = True
        shading.cavity_type = "BOTH"
        shading.cavity_ridge_factor = 0.55
        shading.cavity_valley_factor = 0.55
    except AttributeError:
        pass

    return objet


if __name__ == "__main__":
    construire_heros()
