"""Générateur procédural Blender 5.2 LTS pour l'étal du marchand de la halte.

Construit un banc bas d'amplificateurs de récupération et de fer nordique forgé
calé sur `ReglagesDeLaRun.asset` et `ReglagesDuButin.asset` :
- emprise exacte : 7,30 m en X ([-3,65 ; +3,65]), 1,30 m en Y ([-0,65 ; +0,65]),
  hauteur totale 0,20 m en Z ([0,00 ; 0,20] <= 0,22 m), plateau principal de 0,10 m ;
- trois socles acoustiques circulaires alignés à X = -3,00 m, 0,00 m, +3,00 m et Y = 0,00 m ;
- face avant tournée vers -Y (grilles de baffles et caissons double haut-parleur inclinés) ;
- pivot au sol centré à Z = 0,00 m, budget strictement inférieur à 4 000 triangles ;
- matériaux Principled BSDF autonomes (acier froid bleuté, fer forgé, patine rouille
  désaturée S < 0,35 et V < 0,25, émissif cyan glacier) hors plage HSV danger.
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

# Géométrie de la tranche avant inclinée (-Y) pour les baffles encastrés.
FACADE_Y_BAS = -0.635
FACADE_Z_BAS = 0.026
FACADE_Y_HAUT = -0.475
FACADE_Z_HAUT = EPAISSEUR_PLATEAU
FACADE_DY = FACADE_Y_HAUT - FACADE_Y_BAS
FACADE_DZ = FACADE_Z_HAUT - FACADE_Z_BAS
FACADE_LONGUEUR = math.hypot(FACADE_DY, FACADE_DZ)
FACADE_ANGLE_X = math.atan2(FACADE_DZ, FACADE_DY)
FACADE_MID_Y = 0.5 * (FACADE_Y_BAS + FACADE_Y_HAUT)
FACADE_MID_Z = 0.5 * (FACADE_Z_BAS + FACADE_Z_HAUT)
FACADE_TANGENTE = Vector((0.0, FACADE_DY / FACADE_LONGUEUR, FACADE_DZ / FACADE_LONGUEUR))
FACADE_NORMALE = Vector((0.0, -FACADE_DZ / FACADE_LONGUEUR, FACADE_DY / FACADE_LONGUEUR))

# Indices des matériaux dans `EtalMarchand`.
MAT_ACIER_PLATEAU = 0
MAT_FER_FORGE = 1
MAT_PATINE_ROUILLE = 2
MAT_GRILLE_AMPLI = 3
MAT_ACIER_CLAIR = 4
MAT_RUNE_CYAN = 5


def creer_materiau(
    nom: str,
    base_rgb: tuple[float, float, float],
    *,
    metallic: float = 0.5,
    roughness: float = 0.5,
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
        couleur_apercu = emission_rgb
    else:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (0.0, 0.0, 0.0, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0
        couleur_apercu = base_rgb

    # Synchronise la couleur d'affichage Workbench pour les aperçus 3/4.
    mat.diffuse_color = (*couleur_apercu, 1.0)
    mat.metallic = metallic
    mat.roughness = roughness
    return mat


def creer_palette() -> list[bpy.types.Material]:
    """Construit la palette sombre nordique / cyberpunk, garantie hors plage danger."""
    return [
        # Acier sombre bleuté du plateau, en écho à ReglagesDeLaRun.couleurDuPlateau.
        creer_materiau(
            "Etal_AcierSombrePlateau",
            (0.14, 0.20, 0.28),
            metallic=0.65,
            roughness=0.46,
        ),
        # Fer nordique forgé sombre : châssis, patins, couronnes et renforts.
        creer_materiau(
            "Etal_FerForgeSombre",
            (0.075, 0.095, 0.125),
            metallic=0.80,
            roughness=0.58,
        ),
        # Patine rouille très désaturée (S = 0,286 < 0,35 et V = 0,21 < 0,25).
        creer_materiau(
            "Etal_PatineRouille",
            (0.21, 0.17, 0.15),
            metallic=0.45,
            roughness=0.78,
        ),
        # Cavités acoustiques sombres, membranes et gaines blindées.
        creer_materiau(
            "Etal_GrilleAmpli",
            (0.045, 0.055, 0.070),
            metallic=0.30,
            roughness=0.85,
        ),
        # Acier brossé froid : rivets, nervures runiques, ailettes, grilles et boutons.
        creer_materiau(
            "Etal_AcierNordiqueClair",
            (0.34, 0.43, 0.52),
            metallic=0.85,
            roughness=0.34,
        ),
        # Liseré émissif bleu glacier / cyan froid (teinte ~192°, opposé au danger).
        creer_materiau(
            "Etal_RuneCyanEmissif",
            (0.18, 0.78, 0.94),
            metallic=0.10,
            roughness=0.22,
            emission_rgb=(0.24, 0.86, 1.00),
            emission_strength=1.8,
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


def ajouter_boite_orientee(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    centre: Vector,
    taille: tuple[float, float, float],
    rot_xyz: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> None:
    """Ajoute un pavé fermé orienté par rotation XYZ autour de son centre."""
    hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
    mat = Matrix.Translation(centre) @ Euler(rot_xyz, "XYZ").to_matrix().to_4x4()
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


def ajouter_prisme_yz(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    profil_yz: list[tuple[float, float]],
    x0: float,
    x1: float,
    *,
    chanfrein_x: float = 0.0,
    echelle_bout: float = 1.0,
) -> None:
    """Extrude un profil convexe (Y, Z) le long de X, avec chanfrein optionnel aux bouts."""
    pts = list(profil_yz)
    if _aire_signee_2d(pts) < 0.0:
        pts.reverse()
    cy = sum(p[0] for p in pts) / len(pts)
    cz = sum(p[1] for p in pts) / len(pts)

    if chanfrein_x > 0.0 and echelle_bout < 1.0 and (x1 - x0) > 2.0 * chanfrein_x:
        stations = [
            (x0, echelle_bout),
            (x0 + chanfrein_x, 1.0),
            (x1 - chanfrein_x, 1.0),
            (x1, echelle_bout),
        ]
    else:
        stations = [(x0, 1.0), (x1, 1.0)]

    anneaux: list[list[bmesh.types.BMVert]] = []
    for x, ech in stations:
        anneau = [
            bm.verts.new((x, cy + (y - cy) * ech, cz + (z - cz) * ech))
            for y, z in pts
        ]
        anneaux.append(anneau)

    n = len(pts)
    for k in range(len(anneaux) - 1):
        a, b = anneaux[k], anneaux[k + 1]
        for i in range(n):
            j = (i + 1) % n
            _creer_face(bm, [a[i], a[j], b[j], b[i]], mat_idx)

    _creer_face(bm, list(reversed(anneaux[0])), mat_idx)
    _creer_face(bm, list(anneaux[-1]), mat_idx)


def ajouter_rivet_forge(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    cx: float,
    cy: float,
    z_base: float,
    *,
    demi_base: float = 0.022,
    demi_haut: float = 0.013,
    hauteur: float = 0.012,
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
    segments: int = 16,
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
    """Ajoute un cylindre ou cône tronqué fermé vertical le long de Z."""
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


def ajouter_tube_x(
    bm: bmesh.types.BMesh,
    mat_idx: int,
    x0: float,
    x1: float,
    cy: float,
    cz: float,
    rayon: float,
    *,
    segments: int = 6,
) -> None:
    """Ajoute un conduit blindé polygonal fermé orienté le long de X."""
    profil = [
        (cy + rayon * math.cos(2.0 * math.pi * i / segments),
         cz + rayon * math.sin(2.0 * math.pi * i / segments))
        for i in range(segments)
    ]
    ajouter_prisme_yz(bm, mat_idx, profil, x0, x1)


def point_sur_facade(x: float, u_pente: float, h_normal: float) -> Vector:
    """Convertit des coordonnées locales (x, le long de la pente, hors plan) sur la face avant -Y."""
    base = Vector((x, FACADE_MID_Y, FACADE_MID_Z))
    return base + FACADE_TANGENTE * u_pente + FACADE_NORMALE * h_normal


def ajouter_haut_parleur_facade(
    bm: bmesh.types.BMesh,
    x_centre: float,
    u_centre: float,
    h_base: float,
    *,
    rayon: float = 0.060,
    segments: int = 8,
) -> None:
    """Construit un haut-parleur de récupération fermé (couronne, cône et dôme) sur la face -Y."""
    origine = point_sur_facade(x_centre, u_centre, h_base)
    mat = Matrix.Translation(origine) @ Euler((FACADE_ANGLE_X, 0.0, 0.0), "XYZ").to_matrix().to_4x4()

    # Profil de révolution (rayon, hauteur locale +Z vers l'extérieur de la façade).
    etages = [
        (rayon, -0.003),
        (rayon, 0.011),
        (rayon * 0.80, 0.013),
        (rayon * 0.34, 0.002),
        (rayon * 0.28, 0.010),
    ]
    anneaux: list[list[bmesh.types.BMVert]] = []
    for r_etage, h_etage in etages:
        anneau = []
        for i in range(segments):
            a = (2.0 * math.pi * i) / segments
            p = Vector((r_etage * math.cos(a), r_etage * math.sin(a), h_etage))
            anneau.append(bm.verts.new(mat @ p))
        anneaux.append(anneau)

    sommet_dome = bm.verts.new(mat @ Vector((0.0, 0.0, 0.014)))

    mats_bandes = [
        MAT_FER_FORGE,
        MAT_ACIER_CLAIR,
        MAT_GRILLE_AMPLI,
        MAT_ACIER_PLATEAU,
    ]
    for idx_bande, mat_bande in enumerate(mats_bandes):
        a, b = anneaux[idx_bande], anneaux[idx_bande + 1]
        for i in range(segments):
            j = (i + 1) % segments
            _creer_face(bm, [a[i], a[j], b[j], b[i]], mat_bande)

    # Dôme central métallique et fermeture arrière du solide.
    dernier = anneaux[-1]
    for i in range(segments):
        j = (i + 1) % segments
        _creer_face(bm, [dernier[i], dernier[j], sommet_dome], MAT_ACIER_CLAIR)
    _creer_face(bm, list(reversed(anneaux[0])), MAT_GRILLE_AMPLI)


def construire_chassis_et_plateau(bm: bmesh.types.BMesh) -> None:
    """Pose les quatre patins au sol (Z = 0), le soubassement et le plateau chanfreiné de 0,10 m."""
    # Quatre patins en fer forgé garantissant un appui franc au sol (Z_min = 0,000 m).
    profil_patin = [
        (-0.590, 0.000),
        (0.590, 0.000),
        (0.620, 0.024),
        (-0.620, 0.024),
    ]
    for cx, demi_l in ((-3.36, 0.13), (-1.50, 0.11), (1.50, 0.11), (3.36, 0.13)):
        ajouter_prisme_yz(bm, MAT_FER_FORGE, profil_patin, cx - demi_l, cx + demi_l)

    # Soubassement rentré qui ferme visuellement le dessous du banc.
    ajouter_boite(bm, MAT_GRILLE_AMPLI, -3.46, 3.46, -0.54, 0.54, 0.006, 0.022)

    # Plateau principal chanfreiné en acier sombre bleuté (épaisseur 0,10 m).
    profil_plateau = [
        (-0.635, 0.016),
        (0.575, 0.016),
        (0.620, 0.032),
        (0.620, 0.084),
        (0.545, EPAISSEUR_PLATEAU),
        (-0.475, EPAISSEUR_PLATEAU),
        (-0.635, 0.026),
    ]
    ajouter_prisme_yz(
        bm,
        MAT_ACIER_PLATEAU,
        profil_plateau,
        -3.52,
        3.52,
        chanfrein_x=0.025,
        echelle_bout=0.95,
    )

    # Quatre nervures transversales séparant les trois baies de socles et les deux caissons d'amplis.
    for cx in (-2.41, -0.59, 0.59, 2.41):
        ajouter_boite(bm, MAT_FER_FORGE, cx - 0.055, cx + 0.055, -0.475, 0.555, 0.095, 0.112)
        ajouter_boite(bm, MAT_ACIER_CLAIR, cx - 0.018, cx + 0.018, -0.465, -0.055, 0.111, 0.118)
        ajouter_boite(bm, MAT_ACIER_CLAIR, cx - 0.018, cx + 0.018, 0.055, 0.535, 0.111, 0.118)
        ajouter_rivet_forge(bm, MAT_ACIER_CLAIR, cx, 0.45, 0.117, demi_base=0.020, demi_haut=0.012, hauteur=0.010)


def construire_equerres_extremites(bm: bmesh.types.BMesh) -> None:
    """Pose les équerres rivetées patinées aux extrémités X = ±3,65 m et les butées hautes Z = 0,20 m."""
    profil_flanc = [
        (-0.636, 0.012),
        (0.600, 0.012),
        (0.640, 0.030),
        (0.640, 0.132),
        (0.545, 0.142),
        (-0.465, 0.142),
        (-0.636, 0.044),
    ]
    profil_butee = [
        (-0.440, 0.138),
        (0.470, 0.138),
        (0.415, 0.189),
        (-0.385, 0.189),
    ]
    profil_equerre_avant = [
        (-0.644, 0.012),
        (-0.430, 0.012),
        (-0.430, 0.132),
        (-0.472, 0.132),
        (-0.644, 0.052),
    ]
    profil_equerre_arriere = [
        (0.435, 0.014),
        (0.644, 0.014),
        (0.644, 0.136),
        (0.545, 0.148),
        (0.435, 0.148),
    ]

    for signe in (-1.0, 1.0):
        # Sabot d'extrémité en patine rouille sombre (face extérieure à ±3,625 m).
        x0, x1 = (signe * 3.625, signe * 3.475) if signe < 0 else (signe * 3.475, signe * 3.625)
        ajouter_prisme_yz(bm, MAT_PATINE_ROUILLE, profil_flanc, x0, x1)

        # Butée supérieure chanfreinée en fer forgé (sommet à Z = 0,189 m, rivets jusqu'à Z = 0,200 m).
        bx0, bx1 = (signe * 3.610, signe * 3.490) if signe < 0 else (signe * 3.490, signe * 3.610)
        ajouter_prisme_yz(bm, MAT_FER_FORGE, profil_butee, bx0, bx1)

        # Équerres d'angle chanfreinées avant et arrière débordant proprement du flanc.
        gx0, gx1 = (signe * 3.635, signe * 3.385) if signe < 0 else (signe * 3.385, signe * 3.635)
        ajouter_prisme_yz(bm, MAT_PATINE_ROUILLE, profil_equerre_avant, gx0, gx1)
        ajouter_prisme_yz(bm, MAT_PATINE_ROUILLE, profil_equerre_arriere, gx0, gx1)

        # Poignée de transport forgée débordant à l'extérieur, calant exactement X = ±3,650 m.
        hx_att0, hx_att1 = (signe * 3.646, signe * 3.615) if signe < 0 else (signe * 3.615, signe * 3.646)
        hx_bar0, hx_bar1 = (signe * DEMI_LARGEUR_X, signe * 3.628) if signe < 0 else (signe * 3.628, signe * DEMI_LARGEUR_X)
        ajouter_boite(bm, MAT_FER_FORGE, hx_att0, hx_att1, -0.250, -0.195, 0.052, 0.096)
        ajouter_boite(bm, MAT_FER_FORGE, hx_att0, hx_att1, 0.195, 0.250, 0.052, 0.096)
        ajouter_boite(bm, MAT_ACIER_CLAIR, hx_bar0, hx_bar1, -0.220, 0.220, 0.062, 0.086)

        # Six gros rivets carrés forgés saillants : trois au sommet (Z_max = 0,200 m) et trois sur les équerres.
        rx_bord = signe * 3.550
        for ry in (-0.31, 0.00, 0.31):
            ajouter_rivet_forge(bm, MAT_ACIER_CLAIR, rx_bord, ry, 0.188,
                                demi_base=0.022, demi_haut=0.013, hauteur=HAUTEUR_TOTALE - 0.188)
        rx_angle = signe * 3.435
        ajouter_rivet_forge(bm, MAT_ACIER_CLAIR, rx_angle, -0.452, 0.131,
                            demi_base=0.018, demi_haut=0.011, hauteur=0.011)
        ajouter_rivet_forge(bm, MAT_ACIER_CLAIR, rx_angle, 0.465, 0.147,
                            demi_base=0.018, demi_haut=0.011, hauteur=0.011)
        ajouter_rivet_forge(bm, MAT_ACIER_CLAIR, rx_angle, 0.525, 0.147,
                            demi_base=0.018, demi_haut=0.011, hauteur=0.011)


def construire_facade_amplis(bm: bmesh.types.BMesh) -> None:
    """Construit le pare-chocs avant (-Y = -0,65 m), trois grilles de baffles et deux caissons double HP."""
    # Pare-chocs inférieur continu calant exactement Y_min = -0,650 m.
    ajouter_boite(bm, MAT_FER_FORGE, -3.475, 3.475, -DEMI_PROFONDEUR_Y, -0.620, 0.014, 0.032)

    rot_facade = (FACADE_ANGLE_X, 0.0, 0.0)

    # 1. Trois grilles de baffles encastrées directement devant les trois socles (-3,0 ; 0,0 ; +3,0).
    baies_socles = ((-2.99, 0.80), (0.00, 0.90), (2.99, 0.80))
    for cx, largeur in baies_socles:
        # Fond sombre acoustique de la cavité (face avant à h = +0,004 m).
        ajouter_boite_orientee(
            bm, MAT_GRILLE_AMPLI, point_sur_facade(cx, 0.0, 0.000),
            (largeur - 0.03, 0.132, 0.008), rot_facade,
        )
        # Cadre en fer forgé (haut, bas, gauche, droite, face avant à h = +0,018 m).
        ajouter_boite_orientee(
            bm, MAT_FER_FORGE, point_sur_facade(cx, 0.068, 0.009),
            (largeur, 0.018, 0.018), rot_facade,
        )
        ajouter_boite_orientee(
            bm, MAT_FER_FORGE, point_sur_facade(cx, -0.068, 0.009),
            (largeur, 0.018, 0.018), rot_facade,
        )
        for sx in (-1.0, 1.0):
            ajouter_boite_orientee(
                bm, MAT_FER_FORGE, point_sur_facade(cx + sx * (largeur * 0.5 - 0.012), 0.0, 0.009),
                (0.024, 0.124, 0.018), rot_facade,
            )
        # Deux lames de grille métalliques horizontales inclinées.
        for u_lame in (-0.022, 0.022):
            ajouter_boite_orientee(
                bm, MAT_ACIER_CLAIR, point_sur_facade(cx, u_lame, 0.011),
                (largeur - 0.044, 0.015, 0.008), rot_facade,
            )
        # Deux barres de garde verticales patinées protégeant le baffle.
        for sx in (-1.0, 1.0):
            ajouter_boite_orientee(
                bm, MAT_PATINE_ROUILLE, point_sur_facade(cx + sx * (largeur * 0.24), 0.0, 0.017),
                (0.022, 0.138, 0.006), rot_facade,
            )
        # Fin témoin lumineux cyan froid sur la lèvre supérieure du baffle.
        ajouter_boite_orientee(
            bm, MAT_RUNE_CYAN, point_sur_facade(cx, 0.056, 0.019),
            (largeur * 0.42, 0.008, 0.006), rot_facade,
        )

    # 2. Deux caissons d'amplificateurs double haut-parleur dans les baies intermédiaires (X = ±1,50 m).
    for signe in (-1.0, 1.0):
        cx = signe * 1.50
        largeur = 1.56

        # Cavité acoustique sombre (face avant à h = +0,004 m) et encadrement patiné rouille.
        ajouter_boite_orientee(
            bm, MAT_GRILLE_AMPLI, point_sur_facade(cx, 0.0, 0.000),
            (largeur - 0.04, 0.136, 0.008), rot_facade,
        )
        ajouter_boite_orientee(
            bm, MAT_PATINE_ROUILLE, point_sur_facade(cx, 0.070, 0.009),
            (largeur, 0.020, 0.018), rot_facade,
        )
        ajouter_boite_orientee(
            bm, MAT_PATINE_ROUILLE, point_sur_facade(cx, -0.070, 0.009),
            (largeur, 0.020, 0.018), rot_facade,
        )
        for sx in (-1.0, 1.0):
            ajouter_boite_orientee(
                bm, MAT_PATINE_ROUILLE, point_sur_facade(cx + sx * (largeur * 0.5 - 0.014), 0.0, 0.009),
                (0.028, 0.126, 0.018), rot_facade,
            )

        # Paire de haut-parleurs 3D encastrés (cônes + dômes métalliques, devant la cavité).
        for dx_hp in (-0.36, 0.36):
            ajouter_haut_parleur_facade(bm, cx + dx_hp, 0.0, 0.004, rayon=0.056, segments=8)

        # Deux barres horizontales de grille en acier clair devant les membranes.
        for u_grille in (-0.026, 0.026):
            ajouter_boite_orientee(
                bm, MAT_ACIER_CLAIR, point_sur_facade(cx, u_grille, 0.022),
                (largeur - 0.052, 0.010, 0.005), rot_facade,
            )

        # Bandeau préampli de récupération sur le rebord supérieur du plateau (potentiomètres + VU cyan).
        ajouter_boite(bm, MAT_GRILLE_AMPLI, cx - 0.62, cx + 0.62, -0.445, -0.315, 0.098, 0.118)
        for i_pot in range(3):
            px = cx + signe * (0.44 - i_pot * 0.17)
            ajouter_cylindre(bm, MAT_ACIER_CLAIR, px, -0.380, 0.117, 0.144, 0.036, 0.031, segments=6)

        vu_int = cx - signe * 0.08
        vu_ext = cx - signe * 0.52
        vx0, vx1 = (min(vu_int, vu_ext), max(vu_int, vu_ext))
        ajouter_boite(bm, MAT_RUNE_CYAN, vx0, vx1, -0.402, -0.358, 0.116, 0.126)


def construire_socles_runiques(bm: bmesh.types.BMesh) -> None:
    """Construit les trois socles acoustiques surélevés centrés à X = -3,0 m, 0,0 m, +3,0 m."""
    for cx in CENTRES_SOCLES_X:
        # Couronne extérieure chanfreinée en fer nordique forgé (diamètre 0,88 m).
        ajouter_anneau_circulaire(
            bm, MAT_FER_FORGE, cx, 0.0,
            z0=0.098, z1=0.132,
            r_ext_bas=0.440, r_ext_haut=0.404,
            r_int_bas=0.366, r_int_haut=0.366,
            segments=16,
        )
        # Fin liseré circulaire émissif bleu glacier / cyan froid.
        ajouter_anneau_circulaire(
            bm, MAT_RUNE_CYAN, cx, 0.0,
            z0=0.126, z1=0.144,
            r_ext_bas=0.369, r_ext_haut=0.364,
            r_int_bas=0.322, r_int_haut=0.326,
            segments=16,
        )
        # Plateau acoustique intérieur en acier sombre bleuté.
        ajouter_cylindre(
            bm, MAT_ACIER_PLATEAU, cx, 0.0,
            z0=0.098, z1=0.136,
            r_bas=0.328, r_haut=0.320,
            segments=12,
        )
        # Disque central acoustique sombre et noyau métallique brossé.
        ajouter_cylindre(
            bm, MAT_GRILLE_AMPLI, cx, 0.0,
            z0=0.134, z1=0.142,
            r_bas=0.145, r_haut=0.135,
            segments=8,
        )
        ajouter_cylindre(
            bm, MAT_ACIER_CLAIR, cx, 0.0,
            z0=0.140, z1=0.154,
            r_bas=0.068, r_haut=0.048,
            segments=8,
        )

        # Quatre griffes radiales forgées à 45°, 135°, 225° et 315° verrouillant la couronne.
        for k in range(4):
            angle = math.radians(45.0 + 90.0 * k)
            r_griffe = 0.388
            centre_g = Vector((cx + r_griffe * math.cos(angle), r_griffe * math.sin(angle), 0.144))
            ajouter_boite_orientee(bm, MAT_ACIER_CLAIR, centre_g, (0.124, 0.064, 0.032), (0.0, 0.0, angle))

        # Quatre motifs runiques géométriques originaux (chevrons acoustiques) aux points cardinaux.
        for k in range(4):
            angle = math.radians(90.0 * k)
            dir_rad = Vector((math.cos(angle), math.sin(angle), 0.0))
            dir_tan = Vector((-math.sin(angle), math.cos(angle), 0.0))
            ancre = Vector((cx, 0.0, 0.143)) + dir_rad * 0.232
            for cote in (-1.0, 1.0):
                pos_branche = ancre + dir_tan * (cote * 0.026)
                rot_branche = angle + cote * math.radians(32.0)
                ajouter_boite_orientee(
                    bm, MAT_ACIER_CLAIR, pos_branche,
                    (0.098, 0.020, 0.014), (0.0, 0.0, rot_branche),
                )


def construire_bus_et_dorsale_arriere(bm: bmesh.types.BMesh) -> None:
    """Relie les trois socles par un bus cyan et des câbles blindés, puis pose la dorsale arrière (+Y = +0,65 m)."""
    # Bus signal cyan et câbles blindés venant s'ancrer dans la couronne extérieure (r ∈ [0,366 ; 0,440]) de chaque socle.
    for signe in (-1.0, 1.0):
        # Bus central à Y = 0,00 m (ancrage à r = 0,40 m).
        bx0, bx1 = sorted((signe * 2.60, signe * 0.40))
        ajouter_boite(bm, MAT_FER_FORGE, bx0, bx1, -0.044, 0.044, 0.098, 0.114)
        ajouter_boite(bm, MAT_RUNE_CYAN, bx0, bx1, -0.018, 0.018, 0.112, 0.120)

        # Câble blindé intérieur à Y = 0,205 m (ancrage à dx = 0,35 m -> r = 0,406 m).
        c1_x0, c1_x1 = sorted((signe * 2.65, signe * 0.35))
        ajouter_tube_x(bm, MAT_GRILLE_AMPLI, c1_x0, c1_x1, 0.205, 0.120, 0.023, segments=6)

        # Câble blindé arrière à Y = 0,335 m (ancrage à dx = 0,24 m -> r = 0,412 m).
        c2_x0, c2_x1 = sorted((signe * 2.76, signe * 0.24))
        ajouter_tube_x(bm, MAT_GRILLE_AMPLI, c2_x0, c2_x1, 0.335, 0.120, 0.023, segments=6)

        xm = signe * 1.50
        for dx in (-0.36, 0.36):
            ajouter_boite(bm, MAT_PATINE_ROUILLE, xm + dx - 0.036, xm + dx + 0.036, 0.148, 0.392, 0.100, 0.146)

    # Dorsale arrière en fer forgé calant exactement Y_max = +0,650 m (symétrie parfaite avec -0,650 m).
    profil_dorsale = [
        (0.555, 0.018),
        (0.640, 0.018),
        (DEMI_PROFONDEUR_Y, 0.034),
        (DEMI_PROFONDEUR_Y, 0.116),
        (0.625, 0.134),
        (0.555, 0.134),
    ]
    ajouter_prisme_yz(bm, MAT_FER_FORGE, profil_dorsale, -3.475, 3.475)

    # Trois groupes de trois ailettes de refroidissement d'amplificateur à l'arrière des socles.
    for cx in CENTRES_SOCLES_X:
        for dx in (-0.22, 0.0, 0.22):
            ajouter_boite(bm, MAT_ACIER_CLAIR, cx + dx - 0.020, cx + dx + 0.020, 0.578, 0.646, 0.036, 0.148)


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
    """Assemble le maillage complet de l'étal du marchand dans la scène Blender active."""
    scene = bpy.context.scene
    materiaux = creer_palette()

    bm = bmesh.new()
    construire_chassis_et_plateau(bm)
    construire_equerres_extremites(bm)
    construire_facade_amplis(bm)
    construire_socles_runiques(bm)
    construire_bus_et_dorsale_arriere(bm)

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
