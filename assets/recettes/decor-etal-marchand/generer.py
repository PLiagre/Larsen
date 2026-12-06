"""Générateur procédural Blender 5.2 LTS pour l'étal de halte de champ de tertres.

Construit un banc bas de dark fantasy nordique (sans futur ni aucune machine) pour
la halte de la veilleuse de feu, calé sur `ReglagesDeLaRun.asset` et
`ReglagesDuButin.asset` :
- emprise exacte : 7,30 m en X ([-3,65 ; +3,65]), 1,30 m en Y ([-0,65 ; +0,65]),
  hauteur totale 0,20 m en Z ([0,00 ; 0,20] <= 0,22 m), plateau principal de 0,10 m ;
- structure en madriers de bois sombre très désaturé et dalles de pierre de tertre
  gris-bleu posés sur quatre longrines en basalte au sol (pivot centré à Z = 0,00 m) ;
- équerres d'angle, ferrures transversales et renforts d'extrémités en fer forgé
  froid rivetés d'acier givré ;
- façade avant (-Y) inclinée à cinq panneaux de pierre de tertre gravés de runes
  géométriques nordiques inventées en bleu glacier retenu ;
- trois socles en pierre taillée cerclés de fer forgé et gravés de runes bleu glacier
  retenu (teinte entre 200° et 230°, V <= 0,65), alignés exactement à
  X = -3,00 m, 0,00 m, +3,00 m et Y = 0,00 m, sans anneau ni ligne lumineuse entre eux ;
- palette froide de champ de tertres strictement sans vert ni rouge ou orangé vif,
  budget inférieur à 4 000 triangles, matériaux Principled BSDF autonomes.
"""

from __future__ import annotations

import math

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

# Dimensions maîtresses (mètres, 1 unité Blender = 1 mètre Unity).
DEMI_LARGEUR_X = 3.65
DEMI_PROFONDEUR_Y = 0.65
EPAISSEUR_PLATEAU = 0.10
HAUTEUR_TOTALE = 0.20

# Positions exactes des trois emplacements d'objets (`ecartEntreLesObjetsDeLEtal = 3,0 m`).
CENTRES_SOCLES_X = (-3.0, 0.0, 3.0)

# Géométrie de la frise avant inclinée (-Y) portant les panneaux runiques gravés.
FRISE_Y_BAS = -0.632
FRISE_Z_BAS = 0.032
FRISE_Y_HAUT = -0.495
FRISE_Z_HAUT = EPAISSEUR_PLATEAU
FRISE_DY = FRISE_Y_HAUT - FRISE_Y_BAS
FRISE_DZ = FRISE_Z_HAUT - FRISE_Z_BAS
FRISE_LONGUEUR = math.hypot(FRISE_DY, FRISE_DZ)
FRISE_ANGLE_X = math.atan2(FRISE_DZ, FRISE_DY)
FRISE_MID_Y = 0.5 * (FRISE_Y_BAS + FRISE_Y_HAUT)
FRISE_MID_Z = 0.5 * (FRISE_Z_BAS + FRISE_Z_HAUT)
FRISE_TANGENTE = Vector((0.0, FRISE_DY / FRISE_LONGUEUR, FRISE_DZ / FRISE_LONGUEUR))
FRISE_NORMALE = Vector((0.0, -FRISE_DZ / FRISE_LONGUEUR, FRISE_DY / FRISE_LONGUEUR))

# Indices des matériaux dans `EtalMarchand`.
MAT_BASALTE = 0
MAT_PIERRE_TERTRE = 1
MAT_PIERRE_GIVREE = 2
MAT_BOIS_TERTRE = 3
MAT_FER_FORGE = 4
MAT_ACIER_GIVRE = 5
MAT_RUNES_GLACIER = 6


def creer_materiau(
    nom: str,
    base_rgb: tuple[float, float, float],
    *,
    workbench_rgb: tuple[float, float, float] | None = None,
    metallic: float = 0.0,
    roughness: float = 0.8,
    emission_rgb: tuple[float, float, float] | None = None,
    emission_strength: float = 0.0,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF autonome compatible Blender 5.2 LTS et URP Lit."""
    mat = bpy.data.materials.new(name=nom)
    if not mat.use_nodes:
        mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        bsdf = nt.nodes.new(type="ShaderNodeBsdfPrincipled")
        out = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None)
        if out is None:
            out = nt.nodes.new(type="ShaderNodeOutputMaterial")
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    bsdf.inputs["Base Color"].default_value = (*base_rgb, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness

    if emission_rgb is not None and emission_strength > 0.0:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (*emission_rgb, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    else:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (0.0, 0.0, 0.0, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0

    # Synchronise la teinte d'affichage Workbench pour des aperçus 3/4 fidèles.
    wb = workbench_rgb if workbench_rgb is not None else base_rgb
    mat.diffuse_color = (*wb, 1.0)
    mat.metallic = metallic
    mat.roughness = roughness
    return mat


def creer_palette() -> list[bpy.types.Material]:
    """Construit la palette froide de champ de tertres, sans vert ni rouge/orangé vif."""
    return [
        # Basalte sombre des longrines au sol, joints et creux de gravure (H = 213°).
        creer_materiau(
            "Etal_BasalteSocle",
            (0.15, 0.19, 0.24),
            workbench_rgb=(0.20, 0.25, 0.32),
            metallic=0.04,
            roughness=0.90,
        ),
        # Pierre de tertre gris-bleu taillée : dalles, socles et panneaux gravés (H = 214°).
        creer_materiau(
            "Etal_PierreTertre",
            (0.30, 0.36, 0.44),
            workbench_rgb=(0.37, 0.44, 0.53),
            metallic=0.04,
            roughness=0.85,
        ),
        # Biseaux et arêtes de pierre givrée captant la lumière en vue 3/4 (H = 212°).
        creer_materiau(
            "Etal_PierreGivree",
            (0.47, 0.55, 0.64),
            workbench_rgb=(0.55, 0.63, 0.73),
            metallic=0.04,
            roughness=0.72,
        ),
        # Madriers de bois sombre très désaturé (S = 0,15 < 0,35 et V = 0,20 < 0,25).
        creer_materiau(
            "Etal_BoisSombreTertre",
            (0.20, 0.185, 0.17),
            workbench_rgb=(0.26, 0.235, 0.21),
            metallic=0.00,
            roughness=0.86,
        ),
        # Fer forgé froid sombre : équerres d'angle, cerclages, agrafes et ferrures (H = 217°).
        creer_materiau(
            "Etal_FerForgeFroid",
            (0.22, 0.27, 0.35),
            workbench_rgb=(0.27, 0.33, 0.42),
            metallic=0.72,
            roughness=0.42,
        ),
        # Acier givré martelé : têtes de rivets carrés et clous forgés (H = 213°).
        creer_materiau(
            "Etal_AcierGivre",
            (0.46, 0.54, 0.64),
            workbench_rgb=(0.55, 0.63, 0.74),
            metallic=0.80,
            roughness=0.28,
        ),
        # Runes gravées bleu glacier retenu : teinte 204° (dans [200° ; 230°]) et V = 0,64 <= 0,65.
        creer_materiau(
            "Etal_RunesGlacier",
            (0.31, 0.51, 0.64),
            workbench_rgb=(0.38, 0.56, 0.65),
            metallic=0.06,
            roughness=0.30,
            emission_rgb=(0.25, 0.44, 0.58),
            emission_strength=0.65,
        ),
    ]


def _creer_face(bm: bmesh.types.BMesh, sommets: list[bmesh.types.BMVert], mat_idx: int) -> None:
    face = bm.faces.new(sommets)
    face.material_index = mat_idx
    face.smooth = False


def _aire_signee_2d(points: list[tuple[float, float]]) -> float:
    n = len(points)
    return 0.5 * sum(
        points[i][0] * points[(i + 1) % n][1] - points[(i + 1) % n][0] * points[i][1]
        for i in range(n)
    )


def ajouter_boite(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    x0: float,
    x1: float,
    y0: float,
    y1: float,
    z0: float,
    z1: float,
) -> None:
    """Ajoute un pavé fermé aligné sur les axes avec normales sortantes."""
    v000 = bm.verts.new((x0, y0, z0))
    v100 = bm.verts.new((x1, y0, z0))
    v110 = bm.verts.new((x1, y1, z0))
    v010 = bm.verts.new((x0, y1, z0))
    v001 = bm.verts.new((x0, y0, z1))
    v101 = bm.verts.new((x1, y0, z1))
    v111 = bm.verts.new((x1, y1, z1))
    v011 = bm.verts.new((x0, y1, z1))

    _creer_face(bm, [v000, v010, v110, v100], mat_idx)
    _creer_face(bm, [v001, v101, v111, v011], mat_idx)
    _creer_face(bm, [v000, v100, v101, v001], mat_idx)
    _creer_face(bm, [v110, v010, v011, v111], mat_idx)
    _creer_face(bm, [v010, v000, v001, v011], mat_idx)
    _creer_face(bm, [v100, v110, v111, v101], mat_idx)


def ajouter_boite_matrice(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    mat: Matrix,
    taille: tuple[float, float, float],
) -> None:
    """Ajoute un pavé fermé transformé par une matrice 4x4 rigide."""
    hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
    coins = [
        Vector((-hx, -hy, -hz)),
        Vector((hx, -hy, -hz)),
        Vector((hx, hy, -hz)),
        Vector((-hx, hy, -hz)),
        Vector((-hx, -hy, hz)),
        Vector((hx, -hy, hz)),
        Vector((hx, hy, hz)),
        Vector((-hx, hy, hz)),
    ]
    v = [bm.verts.new(mat @ c) for c in coins]
    _creer_face(bm, [v[0], v[3], v[2], v[1]], mat_idx)
    _creer_face(bm, [v[4], v[5], v[6], v[7]], mat_idx)
    _creer_face(bm, [v[0], v[1], v[5], v[4]], mat_idx)
    _creer_face(bm, [v[2], v[3], v[7], v[6]], mat_idx)
    _creer_face(bm, [v[3], v[0], v[4], v[7]], mat_idx)
    _creer_face(bm, [v[1], v[2], v[6], v[5]], mat_idx)


def ajouter_boite_orientee(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    centre: Vector,
    taille: tuple[float, float, float],
    rot_xyz: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> None:
    """Ajoute un pavé fermé orienté par rotation XYZ autour de son centre."""
    mat = Matrix.Translation(centre) @ Euler(rot_xyz, "XYZ").to_matrix().to_4x4()
    ajouter_boite_matrice(bm, mat_idx, mat, taille)


def ajouter_prisme_yz(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    profil_yz: list[tuple[float, float]],
    x0: float,
    x1: float,
) -> None:
    """Extrude un profil convexe (Y, Z) le long de X avec normales sortantes."""
    pts = list(profil_yz)
    if _aire_signee_2d(pts) < 0.0:
        pts.reverse()

    gauche = [bm.verts.new((x0, y, z)) for y, z in pts]
    droite = [bm.verts.new((x1, y, z)) for y, z in pts]
    n = len(pts)
    for i in range(n):
        j = (i + 1) % n
        _creer_face(bm, [gauche[i], gauche[j], droite[j], droite[i]], mat_idx)
    _creer_face(bm, list(reversed(gauche)), mat_idx)
    _creer_face(bm, droite, mat_idx)


def ajouter_dalle_chanfreinee_xy(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    cx: float,
    cy: float,
    sx: float,
    sy: float,
    z0: float,
    z1: float,
    *,
    chanfrein: float = 0.06,
    retrait_haut: float = 0.018,
) -> None:
    """Construit une dalle octogonale biseautée en pierre taillée entre z0 et z1."""
    def _anneau(hx: float, hy: float, b: float, z: float) -> list[bmesh.types.BMVert]:
        pts = [
            (cx - hx + b, cy - hy),
            (cx + hx - b, cy - hy),
            (cx + hx, cy - hy + b),
            (cx + hx, cy + hy - b),
            (cx + hx - b, cy + hy),
            (cx - hx + b, cy + hy),
            (cx - hx, cy + hy - b),
            (cx - hx, cy - hy + b),
        ]
        return [bm.verts.new((x, y, z)) for x, y in pts]

    hx0, hy0 = sx * 0.5, sy * 0.5
    hx1, hy1 = max(0.02, hx0 - retrait_haut), max(0.02, hy0 - retrait_haut)
    bas = _anneau(hx0, hy0, chanfrein, z0)
    haut = _anneau(hx1, hy1, max(0.015, chanfrein - retrait_haut * 0.5), z1)
    for i in range(8):
        j = (i + 1) % 8
        _creer_face(bm, [bas[i], bas[j], haut[j], haut[i]], mat_idx)
    _creer_face(bm, list(reversed(bas)), mat_idx)
    _creer_face(bm, haut, mat_idx)


def ajouter_rivet_forge(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    cx: float,
    cy: float,
    z_base: float,
    *,
    demi_base: float = 0.020,
    demi_haut: float = 0.012,
    hauteur: float = 0.010,
) -> None:
    """Ajoute un rivet forgé à tête carrée chanfreinée, lisible en vue 3/4."""
    z_haut = z_base + hauteur
    b0 = bm.verts.new((cx - demi_base, cy - demi_base, z_base))
    b1 = bm.verts.new((cx + demi_base, cy - demi_base, z_base))
    b2 = bm.verts.new((cx + demi_base, cy + demi_base, z_base))
    b3 = bm.verts.new((cx - demi_base, cy + demi_base, z_base))
    h0 = bm.verts.new((cx - demi_haut, cy - demi_haut, z_haut))
    h1 = bm.verts.new((cx + demi_haut, cy - demi_haut, z_haut))
    h2 = bm.verts.new((cx + demi_haut, cy + demi_haut, z_haut))
    h3 = bm.verts.new((cx - demi_haut, cy + demi_haut, z_haut))

    _creer_face(bm, [b0, b3, b2, b1], mat_idx)
    _creer_face(bm, [h0, h1, h2, h3], mat_idx)
    _creer_face(bm, [b0, b1, h1, h0], mat_idx)
    _creer_face(bm, [b1, b2, h2, h1], mat_idx)
    _creer_face(bm, [b2, b3, h3, h2], mat_idx)
    _creer_face(bm, [b3, b0, h0, h3], mat_idx)


def ajouter_anneau_circulaire(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    cx: float,
    cy: float,
    z0: float,
    z1: float,
    r_ext_bas: float,
    r_ext_haut: float,
    r_int_bas: float,
    r_int_haut: float,
    *,
    segments: int = 12,
) -> None:
    """Ajoute une couronne circulaire fermée et chanfreinée centrée en (cx, cy)."""
    ext_bas: list[bmesh.types.BMVert] = []
    ext_haut: list[bmesh.types.BMVert] = []
    int_haut: list[bmesh.types.BMVert] = []
    int_bas: list[bmesh.types.BMVert] = []

    for i in range(segments):
        a = (2.0 * math.pi * i) / segments
        ca, sa = math.cos(a), math.sin(a)
        ext_bas.append(bm.verts.new((cx + r_ext_bas * ca, cy + r_ext_bas * sa, z0)))
        ext_haut.append(bm.verts.new((cx + r_ext_haut * ca, cy + r_ext_haut * sa, z1)))
        int_haut.append(bm.verts.new((cx + r_int_haut * ca, cy + r_int_haut * sa, z1)))
        int_bas.append(bm.verts.new((cx + r_int_bas * ca, cy + r_int_bas * sa, z0)))

    for i in range(segments):
        j = (i + 1) % segments
        _creer_face(bm, [ext_bas[i], ext_bas[j], ext_haut[j], ext_haut[i]], mat_idx)
        _creer_face(bm, [ext_haut[i], ext_haut[j], int_haut[j], int_haut[i]], mat_idx)
        _creer_face(bm, [int_haut[i], int_haut[j], int_bas[j], int_bas[i]], mat_idx)
        _creer_face(bm, [int_bas[i], int_bas[j], ext_bas[j], ext_bas[i]], mat_idx)


def ajouter_cylindre(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    cx: float,
    cy: float,
    z0: float,
    z1: float,
    r_bas: float,
    r_haut: float,
    *,
    segments: int = 12,
) -> None:
    """Ajoute un tambour polygonal fermé vertical le long de Z."""
    bas: list[bmesh.types.BMVert] = []
    haut: list[bmesh.types.BMVert] = []
    for i in range(segments):
        a = (2.0 * math.pi * i) / segments
        ca, sa = math.cos(a), math.sin(a)
        bas.append(bm.verts.new((cx + r_bas * ca, cy + r_bas * sa, z0)))
        haut.append(bm.verts.new((cx + r_haut * ca, cy + r_haut * sa, z1)))

    for i in range(segments):
        j = (i + 1) % segments
        _creer_face(bm, [bas[i], bas[j], haut[j], haut[i]], mat_idx)
    _creer_face(bm, list(reversed(bas)), mat_idx)
    _creer_face(bm, haut, mat_idx)


def point_sur_frise(x: float, u_pente: float, h_normal: float) -> Vector:
    """Convertit des coordonnées locales (x, le long de la pente, hors plan) sur la face avant -Y."""
    base = Vector((x, FRISE_MID_Y, FRISE_MID_Z))
    return base + FRISE_TANGENTE * u_pente + FRISE_NORMALE * h_normal


def ajouter_trait_frise(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    x_a: float,
    u_a: float,
    x_b: float,
    u_b: float,
    h_centre: float,
    *,
    largeur: float = 0.016,
    epaisseur: float = 0.008,
) -> None:
    """Grave un trait rectiligne en relief dans le plan incliné de la frise avant (-Y)."""
    xm = 0.5 * (x_a + x_b)
    um = 0.5 * (u_a + u_b)
    longueur = math.hypot(x_b - x_a, u_b - u_a)
    if longueur < 1e-4:
        return
    theta = math.atan2(u_b - u_a, x_b - x_a)
    mat = (
        Matrix.Translation(point_sur_frise(xm, um, h_centre))
        @ Euler((FRISE_ANGLE_X, 0.0, 0.0), "XYZ").to_matrix().to_4x4()
        @ Matrix.Rotation(theta, 4, "Z")
    )
    ajouter_boite_matrice(bm, mat_idx, mat, (longueur, largeur, epaisseur))


def ajouter_rune_frise(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    cx: float,
    u_centre: float,
    h_centre: float,
    variante: int,
) -> None:
    """Grave une rune géométrique nordique inventée à trois traits sur la frise avant."""
    v = variante % 3
    if v == 0:
        # Hampe verticale flanquée de deux rameaux obliques asymétriques.
        traits = (
            ((0.0, -0.042), (0.0, 0.042)),
            ((0.0, 0.004), (0.038, 0.036)),
            ((0.0, -0.010), (-0.036, 0.022)),
        )
    elif v == 1:
        # Double montant incliné relié par un linteau oblique (motif de porte de tertre).
        traits = (
            ((-0.026, -0.040), (-0.014, 0.040)),
            ((0.026, -0.040), (0.014, 0.040)),
            ((-0.032, 0.012), (0.032, 0.026)),
        )
    else:
        # Hampe dressée croisée de deux éperons opposés (motif de givre).
        traits = (
            ((0.0, -0.042), (0.0, 0.042)),
            ((0.0, -0.030), (0.038, 0.002)),
            ((0.0, 0.032), (-0.036, 0.000)),
        )
    for (xa, ua), (xb, ub) in traits:
        ajouter_trait_frise(
            bm, mat_idx,
            cx + xa, u_centre + ua,
            cx + xb, u_centre + ub,
            h_centre,
            largeur=0.016,
            epaisseur=0.008,
        )


def construire_longrines_et_plateau(bm: bmesh.types.BMesh) -> None:
    """Pose les quatre longrines en basalte (Z = 0), les madriers sombres, les dalles et les ferrures."""
    # Quatre longrines en basalte taillé garantissant un appui franc au sol (Z_min = 0,000 m).
    profil_longrine = [
        (-0.625, 0.000),
        (0.625, 0.000),
        (0.595, 0.032),
        (-0.595, 0.032),
    ]
    for cx, demi_l in ((-3.32, 0.14), (-1.50, 0.12), (1.50, 0.12), (3.32, 0.14)):
        ajouter_prisme_yz(bm, MAT_BASALTE, profil_longrine, cx - demi_l, cx + demi_l)

    # Soubassement rentré en basalte fermant l'ombre sous le banc.
    ajouter_boite(bm, MAT_BASALTE, -3.46, 3.46, -0.55, 0.55, 0.008, 0.028)

    # Lit sombre continu sous les joints des madriers de bois.
    ajouter_boite(bm, MAT_BASALTE, -3.50, 3.50, -0.52, 0.53, 0.022, 0.088)

    # Quatre madriers longitudinaux en bois sombre très désaturé à arêtes chanfreinées (épaisseur 0,10 m).
    madriers_y = (
        (-0.500, -0.265),
        (-0.252, -0.008),
        (0.008, 0.252),
        (0.265, 0.525),
    )
    for y0, y1 in madriers_y:
        profil_madrier = [
            (y0, 0.024),
            (y1, 0.024),
            (y1, 0.090),
            (y1 - 0.012, EPAISSEUR_PLATEAU),
            (y0 + 0.012, EPAISSEUR_PLATEAU),
            (y0, 0.090),
        ]
        ajouter_prisme_yz(bm, MAT_BOIS_TERTRE, profil_madrier, -3.52, 3.52)

    # Deux dalles de pierre de tertre gris-bleu encastrées sur le plateau entre les socles (X = ±1,50 m).
    for cx in (-1.50, 1.50):
        ajouter_dalle_chanfreinee_xy(
            bm, MAT_PIERRE_TERTRE, cx, 0.01,
            sx=1.48, sy=0.72, z0=0.098, z1=0.114,
            chanfrein=0.065, retrait_haut=0.020,
        )
        ajouter_dalle_chanfreinee_xy(
            bm, MAT_PIERRE_GIVREE, cx, 0.01,
            sx=1.22, sy=0.52, z0=0.112, z1=0.119,
            chanfrein=0.050, retrait_haut=0.014,
        )

    # Quatre ferrures transversales en fer forgé froid maintenant les madriers, rivetées d'acier givré.
    for cx in (-2.41, -0.59, 0.59, 2.41):
        ajouter_boite(bm, MAT_FER_FORGE, cx - 0.055, cx + 0.055, -0.515, 0.545, 0.096, 0.114)
        for ry in (-0.38, 0.00, 0.38):
            ajouter_rivet_forge(
                bm, MAT_ACIER_GIVRE, cx, ry, 0.113,
                demi_base=0.020, demi_haut=0.012, hauteur=0.010,
            )


def construire_bornes_et_equerres_extremites(bm: bmesh.types.BMesh) -> None:
    """Pose les bornes en pierre taillée, les équerres rivetées (X = ±3,65 m) et les rebords hauts (Z = 0,20 m)."""
    profil_borne = [
        (-0.625, 0.012),
        (0.600, 0.012),
        (0.630, 0.032),
        (0.630, 0.132),
        (0.540, 0.144),
        (-0.480, 0.144),
        (-0.625, 0.044),
    ]
    profil_rebord_pierre = [
        (-0.430, 0.140),
        (0.455, 0.140),
        (0.405, 0.184),
        (-0.380, 0.184),
    ]
    profil_cap_givre = [
        (-0.395, 0.180),
        (0.418, 0.180),
        (0.380, 0.191),
        (-0.355, 0.191),
    ]
    profil_equerre_avant = [
        (-0.642, 0.012),
        (-0.435, 0.012),
        (-0.435, 0.136),
        (-0.482, 0.136),
        (-0.642, 0.052),
    ]
    profil_equerre_arriere = [
        (0.435, 0.014),
        (0.642, 0.014),
        (0.642, 0.136),
        (0.545, 0.148),
        (0.435, 0.148),
    ]

    for signe in (-1.0, 1.0):
        # Borne de bout en pierre de tertre gris-bleu taillée.
        x0, x1 = sorted((signe * 3.475, signe * 3.628))
        ajouter_prisme_yz(bm, MAT_PIERRE_TERTRE, profil_borne, x0, x1)

        # Rebord haut en pierre taillée coiffé d'un biseau givré.
        rx0, rx1 = sorted((signe * 3.490, signe * 3.612))
        ajouter_prisme_yz(bm, MAT_PIERRE_TERTRE, profil_rebord_pierre, rx0, rx1)
        cx0, cx1 = sorted((signe * 3.500, signe * 3.602))
        ajouter_prisme_yz(bm, MAT_PIERRE_GIVREE, profil_cap_givre, cx0, cx1)

        # Trois frettes en fer forgé froid cerclant le rebord haut, rivetées jusqu'à Z_max = 0,200 m.
        fx0, fx1 = sorted((signe * 3.484, signe * 3.618))
        for ry in (-0.30, 0.00, 0.30):
            ajouter_boite(bm, MAT_FER_FORGE, fx0, fx1, ry - 0.032, ry + 0.032, 0.140, 0.194)
            ajouter_rivet_forge(
                bm, MAT_ACIER_GIVRE, signe * 3.551, ry, 0.190,
                demi_base=0.022, demi_haut=0.013, hauteur=HAUTEUR_TOTALE - 0.190,
            )

        # Équerres d'angle en fer forgé froid enveloppant les coins avant et arrière.
        gx0, gx1 = sorted((signe * 3.385, signe * 3.642))
        ajouter_prisme_yz(bm, MAT_FER_FORGE, profil_equerre_avant, gx0, gx1)
        ajouter_prisme_yz(bm, MAT_FER_FORGE, profil_equerre_arriere, gx0, gx1)

        # Ferrure d'extrémité en fer forgé froid calant exactement X = ±3,650 m (sans poignée).
        ex0, ex1 = sorted((signe * 3.624, signe * DEMI_LARGEUR_X))
        ajouter_boite(bm, MAT_FER_FORGE, ex0, ex1, -0.395, 0.395, 0.032, 0.136)

        # Trois rivets forgés sur les équerres d'angle.
        rx_angle = signe * 3.435
        ajouter_rivet_forge(bm, MAT_ACIER_GIVRE, rx_angle, -0.460, 0.135, demi_base=0.018, demi_haut=0.011, hauteur=0.010)
        ajouter_rivet_forge(bm, MAT_ACIER_GIVRE, rx_angle, 0.465, 0.147, demi_base=0.018, demi_haut=0.011, hauteur=0.010)
        ajouter_rivet_forge(bm, MAT_ACIER_GIVRE, rx_angle, 0.525, 0.147, demi_base=0.018, demi_haut=0.011, hauteur=0.010)


def construire_frise_runique_avant(bm: bmesh.types.BMesh) -> None:
    """Construit la marche avant (-Y = -0,65 m) et les cinq panneaux de pierre gravés de runes inventées."""
    # Marche inférieure continue en pierre de tertre calant exactement Y_min = -0,650 m.
    profil_marche = [
        (-DEMI_PROFONDEUR_Y, 0.014),
        (-0.585, 0.014),
        (-0.585, 0.036),
        (-0.635, 0.036),
        (-DEMI_PROFONDEUR_Y, 0.026),
    ]
    ajouter_prisme_yz(bm, MAT_PIERRE_TERTRE, profil_marche, -3.475, 3.475)

    # Tablier incliné continu en bois sombre portant la frise avant (-Y).
    profil_tablier = [
        (-0.632, 0.024),
        (-0.485, 0.024),
        (-0.485, EPAISSEUR_PLATEAU),
        (FRISE_Y_HAUT, FRISE_Z_HAUT),
        (FRISE_Y_BAS, FRISE_Z_BAS),
    ]
    ajouter_prisme_yz(bm, MAT_BOIS_TERTRE, profil_tablier, -3.475, 3.475)

    rot_frise = (FRISE_ANGLE_X, 0.0, 0.0)

    # 1. Trois panneaux de pierre gravés alignés devant les trois socles (-3,0 ; 0,0 ; +3,0).
    panneaux_socles = ((-2.99, 0.80, 0), (0.00, 0.90, 1), (2.99, 0.80, 2))
    for cx, largeur, variante in panneaux_socles:
        # Fond creusé en basalte sombre (face avant à h = +0,006 m).
        ajouter_boite_orientee(
            bm, MAT_BASALTE, point_sur_frise(cx, 0.0, 0.002),
            (largeur - 0.036, 0.118, 0.008), rot_frise,
        )
        # Encadrement taillé en pierre de tertre (haut, bas, gauche, droite).
        ajouter_boite_orientee(
            bm, MAT_PIERRE_TERTRE, point_sur_frise(cx, 0.060, 0.009),
            (largeur, 0.020, 0.018), rot_frise,
        )
        ajouter_boite_orientee(
            bm, MAT_PIERRE_TERTRE, point_sur_frise(cx, -0.060, 0.009),
            (largeur, 0.020, 0.018), rot_frise,
        )
        for sx in (-1.0, 1.0):
            ajouter_boite_orientee(
                bm, MAT_PIERRE_TERTRE, point_sur_frise(cx + sx * (largeur * 0.5 - 0.014), 0.0, 0.009),
                (0.028, 0.112, 0.018), rot_frise,
            )
            # Deux agrafes verticales en fer forgé froid bridant le panneau de pierre.
            ajouter_boite_orientee(
                bm, MAT_FER_FORGE, point_sur_frise(cx + sx * (largeur * 0.34), 0.0, 0.011),
                (0.024, 0.136, 0.018), rot_frise,
            )
            # Deux colonnettes gravées en pierre givrée encadrant la rune centrale.
            ajouter_boite_orientee(
                bm, MAT_PIERRE_GIVREE, point_sur_frise(cx + sx * 0.145, 0.0, 0.009),
                (0.018, 0.076, 0.008), rot_frise,
            )
        # Rune géométrique inventée gravée au centre en bleu glacier retenu.
        ajouter_rune_frise(bm, MAT_RUNES_GLACIER, cx, 0.0, 0.009, variante)

    # 2. Deux longs panneaux de pierre gravés dans les baies intermédiaires (X = ±1,50 m).
    for idx_baie, signe in enumerate((-1.0, 1.0)):
        cx = signe * 1.50
        largeur = 1.48

        ajouter_boite_orientee(
            bm, MAT_BASALTE, point_sur_frise(cx, 0.0, 0.002),
            (largeur - 0.040, 0.120, 0.008), rot_frise,
        )
        ajouter_boite_orientee(
            bm, MAT_PIERRE_TERTRE, point_sur_frise(cx, 0.061, 0.009),
            (largeur, 0.020, 0.018), rot_frise,
        )
        ajouter_boite_orientee(
            bm, MAT_PIERRE_TERTRE, point_sur_frise(cx, -0.061, 0.009),
            (largeur, 0.020, 0.018), rot_frise,
        )
        for sx in (-1.0, 1.0):
            ajouter_boite_orientee(
                bm, MAT_PIERRE_TERTRE, point_sur_frise(cx + sx * (largeur * 0.5 - 0.014), 0.0, 0.009),
                (0.028, 0.114, 0.018), rot_frise,
            )
        # Bande médiane en fer forgé froid séparant les deux runes gravées du panneau.
        ajouter_boite_orientee(
            bm, MAT_FER_FORGE, point_sur_frise(cx, 0.0, 0.011),
            (0.032, 0.138, 0.018), rot_frise,
        )
        # Deux runes gravées bien espacées dans la pierre sombre.
        ajouter_rune_frise(bm, MAT_RUNES_GLACIER, cx - 0.36, 0.0, 0.009, idx_baie)
        ajouter_rune_frise(bm, MAT_RUNES_GLACIER, cx + 0.36, 0.0, 0.009, idx_baie + 2)


def construire_socles_pierre(bm: bmesh.types.BMesh) -> None:
    """Construit trois socles en pierre taillée cerclés de fer forgé à X = -3,0 m, 0,0 m, +3,0 m."""
    for cx in CENTRES_SOCLES_X:
        # Tambour taillé en pierre de tertre gris-bleu (diamètre 0,87 m, 12 pans francs).
        ajouter_cylindre(
            bm, MAT_PIERRE_TERTRE, cx, 0.0,
            z0=0.098, z1=0.144,
            r_bas=0.436, r_haut=0.402,
            segments=12,
        )
        # Frette circulaire en fer forgé froid cerclant le pourtour du tambour de pierre.
        ajouter_anneau_circulaire(
            bm, MAT_FER_FORGE, cx, 0.0,
            z0=0.104, z1=0.130,
            r_ext_bas=0.448, r_ext_haut=0.436,
            r_int_bas=0.410, r_int_haut=0.406,
            segments=12,
        )
        # Rebord supérieur taillé en pierre givrée (sans aucun anneau lumineux).
        ajouter_anneau_circulaire(
            bm, MAT_PIERRE_GIVREE, cx, 0.0,
            z0=0.140, z1=0.148,
            r_ext_bas=0.402, r_ext_haut=0.394,
            r_int_bas=0.285, r_int_haut=0.292,
            segments=12,
        )
        # Assise octogonale rentrée en basalte sombre et médaillon central en pierre de tertre.
        ajouter_cylindre(
            bm, MAT_BASALTE, cx, 0.0,
            z0=0.136, z1=0.143,
            r_bas=0.295, r_haut=0.292,
            segments=8,
        )
        ajouter_cylindre(
            bm, MAT_PIERRE_TERTRE, cx, 0.0,
            z0=0.142, z1=0.152,
            r_bas=0.140, r_haut=0.115,
            segments=8,
        )
        ajouter_rivet_forge(
            bm, MAT_FER_FORGE, cx, 0.0, 0.150,
            demi_base=0.044, demi_haut=0.026, hauteur=0.008,
        )

        # Quatre agrafes en fer forgé froid à 45°, 135°, 225° et 315° avec rivets d'acier givré.
        for k in range(4):
            angle = math.radians(45.0 + 90.0 * k)
            ca, sa = math.cos(angle), math.sin(angle)
            centre_a = Vector((cx + 0.406 * ca, 0.406 * sa, 0.130))
            ajouter_boite_orientee(bm, MAT_FER_FORGE, centre_a, (0.112, 0.060, 0.052), (0.0, 0.0, angle))
            ajouter_rivet_forge(
                bm, MAT_ACIER_GIVRE, cx + 0.392 * ca, 0.392 * sa, 0.155,
                demi_base=0.018, demi_haut=0.011, hauteur=0.010,
            )

        # Quatre runes géométriques inventées gravées en bleu glacier retenu aux points cardinaux.
        for k in range(4):
            angle = math.radians(90.0 * k)
            dir_rad = Vector((math.cos(angle), math.sin(angle), 0.0))
            dir_tan = Vector((-math.sin(angle), math.cos(angle), 0.0))
            ancre = Vector((cx, 0.0, 0.1475)) + dir_rad * 0.250
            # Chevrons gravés sur les quatre axes cardinaux.
            for cote in (-1.0, 1.0):
                pos_b = ancre + dir_tan * (cote * 0.028)
                rot_b = angle + cote * math.radians(32.0)
                ajouter_boite_orientee(
                    bm, MAT_RUNES_GLACIER, pos_b,
                    (0.105, 0.018, 0.011), (0.0, 0.0, rot_b),
                )
            # Hampe radiale supplémentaire sur les axes avant/arrière (-Y / +Y).
            if k in (1, 3):
                pos_h = Vector((cx, 0.0, 0.1475)) + dir_rad * 0.265
                ajouter_boite_orientee(
                    bm, MAT_RUNES_GLACIER, pos_h,
                    (0.145, 0.016, 0.011), (0.0, 0.0, angle),
                )


def construire_bordure_arriere(bm: bmesh.types.BMesh) -> None:
    """Pose la bordure arrière en pierre de tertre (+Y = +0,65 m) et ses six crampons forgés."""
    # Bordure arrière en pierre de tertre calant exactement Y_max = +0,650 m (symétrie avec -0,650 m).
    profil_bordure = [
        (0.525, 0.016),
        (0.640, 0.016),
        (DEMI_PROFONDEUR_Y, 0.032),
        (DEMI_PROFONDEUR_Y, 0.116),
        (0.625, 0.134),
        (0.525, 0.134),
    ]
    ajouter_prisme_yz(bm, MAT_PIERRE_TERTRE, profil_bordure, -3.475, 3.475)

    # Arête supérieure en pierre givrée longeant la bordure arrière.
    profil_liseret = [
        (0.538, 0.132),
        (0.620, 0.132),
        (0.606, 0.140),
        (0.550, 0.140),
    ]
    ajouter_prisme_yz(bm, MAT_PIERRE_GIVREE, profil_liseret, -3.465, 3.465)

    # Six crampons en fer forgé froid liant la bordure de pierre aux madriers arrière.
    for cx in CENTRES_SOCLES_X:
        for dx in (-0.24, 0.24):
            ajouter_boite(bm, MAT_FER_FORGE, cx + dx - 0.026, cx + dx + 0.026, 0.480, 0.646, 0.098, 0.146)
            ajouter_rivet_forge(
                bm, MAT_ACIER_GIVRE, cx + dx, 0.565, 0.145,
                demi_base=0.018, demi_haut=0.011, hauteur=0.010,
            )


def configurer_apercu_workbench(scene: bpy.types.Scene) -> None:
    """Active un éclairage studio Workbench lisible (cavités, ombres et spéculaires) si disponible."""
    try:
        shading = scene.display.shading
        shading.light = "STUDIO"
        shading.color_type = "MATERIAL"
        shading.show_cavity = True
        shading.show_shadows = True
        shading.show_specular_highlight = True
    except AttributeError:
        pass


def construire() -> bpy.types.Object:
    """Assemble le maillage complet de l'étal de halte dans la scène Blender active."""
    scene = bpy.context.scene
    materiaux = creer_palette()

    bm = bmesh.new()
    construire_longrines_et_plateau(bm)
    construire_bornes_et_equerres_extremites(bm)
    construire_frise_runique_avant(bm)
    construire_socles_pierre(bm)
    construire_bordure_arriere(bm)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new("EtalMarchandMesh")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    obj = bpy.data.objects.new("EtalMarchand", mesh)
    scene.collection.objects.link(obj)
    for mat in materiaux:
        obj.data.materials.append(mat)

    configurer_apercu_workbench(scene)
    return obj


if __name__ == "__main__":
    construire()
