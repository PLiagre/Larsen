"""Générateur procédural Blender 5.2 LTS de la porte d'arène de Larsen.

Construit un portail monumental en 3D stylisée simple (largeur 3,00 m, hauteur
3,20 m, profondeur 0,84 m, face avant -Y, pivot centré posé au sol Z = 0) :
- deux pylônes massifs en acier nordique chanfreiné sur socles à contreforts ;
- deux caissons acoustiques double baffle grillagés avec membranes coniques ;
- quatre conduits torsadés en hélice reliant les socles au linteau ;
- un linteau runique biseauté à crête monumentale gravé de cinq runes bleu glacier ;
- deux vantaux blindés lourds séparés à chevrons forgés en relief et serrure runique.

Toutes les matières sont des Principled BSDF autonomes (converties en URP Lit par
`IntegrationStudio`) strictement hors de la plage HSV réservée au danger ennemi.
"""

from __future__ import annotations

import math

import bmesh
import bpy
from mathutils import Vector

# Dimensions exactes en mètres (conformes au passage nord de 3,0 m et hauteur 3,2 m).
LARGEUR_TOTALE = 3.00
HAUTEUR_TOTALE = 3.20
PROFONDEUR_TOTALE = 0.84

# Palette sombre et froide : aucune teinte rouge/orangé saturée (garde couleur danger).
PALETTE = (
    # (nom, base_rgb, metallic, roughness, emission_rgb, emission_strength)
    ("AcierArdoise", (0.20, 0.25, 0.33), 0.72, 0.44, (0.0, 0.0, 0.0), 0.0),
    ("AcierForgeClair", (0.33, 0.41, 0.51), 0.82, 0.32, (0.0, 0.0, 0.0), 0.0),
    ("GrilleAnthracite", (0.09, 0.10, 0.12), 0.18, 0.82, (0.0, 0.0, 0.0), 0.0),
    ("FerVieilliPatine", (0.18, 0.155, 0.14), 0.45, 0.72, (0.0, 0.0, 0.0), 0.0),
    ("CablageTorsade", (0.13, 0.16, 0.20), 0.35, 0.55, (0.0, 0.0, 0.0), 0.0),
    ("RunesBleuGlacier", (0.42, 0.78, 0.98), 0.10, 0.25, (0.45, 0.82, 1.0), 1.15),
)

MAT_ACIER = 0
MAT_CLAIR = 1
MAT_GRILLE = 2
MAT_PATINE = 3
MAT_CABLE = 4
MAT_RUNE = 5


def creer_materiaux() -> list[bpy.types.Material]:
    """Crée les matières Principled BSDF autonomes et leur rendu Workbench."""
    materiaux: list[bpy.types.Material] = []
    for nom, base_rgb, metallic, roughness, em_rgb, em_force in PALETTE:
        mat = bpy.data.materials.new(name=nom)
        if not mat.use_nodes:
            mat.use_nodes = True
        mat.diffuse_color = (base_rgb[0], base_rgb[1], base_rgb[2], 1.0)
        mat.metallic = metallic
        mat.roughness = roughness

        arbre = mat.node_tree
        bsdf = next((n for n in arbre.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            arbre.nodes.clear()
            bsdf = arbre.nodes.new("ShaderNodeBsdfPrincipled")
            sortie = arbre.nodes.new("ShaderNodeOutputMaterial")
            arbre.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

        bsdf.inputs["Base Color"].default_value = (base_rgb[0], base_rgb[1], base_rgb[2], 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (em_rgb[0], em_rgb[1], em_rgb[2], 1.0)
        elif "Emission" in bsdf.inputs:
            bsdf.inputs["Emission"].default_value = (em_rgb[0], em_rgb[1], em_rgb[2], 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = em_force
        materiaux.append(mat)
    return materiaux


def _ajouter_face(bm: bmesh.types.BMesh, verts, mat_idx: int, smooth: bool) -> None:
    face = bm.faces.new(verts)
    face.material_index = mat_idx
    face.smooth = smooth


def rect_chanfreine_2d(cx: float, cy: float, sx: float, sy: float, chanfrein: float) -> list[tuple[float, float]]:
    """Retourne les 8 sommets (sens antihoraire) d'un rectangle chanfreiné centré."""
    hx, hy = sx * 0.5, sy * 0.5
    b = min(chanfrein, hx * 0.45, hy * 0.45)
    return [
        (cx - hx + b, cy - hy),
        (cx + hx - b, cy - hy),
        (cx + hx, cy - hy + b),
        (cx + hx, cy + hy - b),
        (cx + hx - b, cy + hy),
        (cx - hx + b, cy + hy),
        (cx - hx, cy + hy - b),
        (cx - hx, cy - hy + b),
    ]


def ajouter_boite(
    bm: bmesh.types.BMesh,
    cx: float,
    cy: float,
    cz: float,
    sx: float,
    sy: float,
    sz: float,
    mat_idx: int,
    smooth: bool = False,
) -> None:
    """Ajoute un pavé fermé et manifold centré en (cx, cy, cz)."""
    x0, x1 = cx - sx * 0.5, cx + sx * 0.5
    y0, y1 = cy - sy * 0.5, cy + sy * 0.5
    z0, z1 = cz - sz * 0.5, cz + sz * 0.5
    v = [
        bm.verts.new((x0, y0, z0)),
        bm.verts.new((x1, y0, z0)),
        bm.verts.new((x1, y1, z0)),
        bm.verts.new((x0, y1, z0)),
        bm.verts.new((x0, y0, z1)),
        bm.verts.new((x1, y0, z1)),
        bm.verts.new((x1, y1, z1)),
        bm.verts.new((x0, y1, z1)),
    ]
    faces = (
        (v[0], v[3], v[2], v[1]),
        (v[4], v[5], v[6], v[7]),
        (v[0], v[1], v[5], v[4]),
        (v[2], v[3], v[7], v[6]),
        (v[3], v[0], v[4], v[7]),
        (v[1], v[2], v[6], v[5]),
    )
    for f in faces:
        _ajouter_face(bm, f, mat_idx, smooth)


def ajouter_prisme_z(
    bm: bmesh.types.BMesh,
    pts_xy: list[tuple[float, float]],
    z0: float,
    z1: float,
    mat_idx: int,
    smooth: bool = False,
) -> None:
    """Extrude un polygone 2D antihoraire en XY de z0 vers z1 (z1 > z0)."""
    bas = [bm.verts.new((x, y, z0)) for x, y in pts_xy]
    haut = [bm.verts.new((x, y, z1)) for x, y in pts_xy]
    _ajouter_face(bm, list(reversed(bas)), mat_idx, smooth)
    _ajouter_face(bm, haut, mat_idx, smooth)
    n = len(pts_xy)
    for i in range(n):
        j = (i + 1) % n
        _ajouter_face(bm, (bas[i], bas[j], haut[j], haut[i]), mat_idx, smooth)


def ajouter_prisme_y(
    bm: bmesh.types.BMesh,
    pts_xz: list[tuple[float, float]],
    y0: float,
    y1: float,
    mat_idx: int,
    smooth: bool = False,
) -> None:
    """Extrude un polygone 2D antihoraire en XZ de y0 (avant) vers y1 (arrière)."""
    avant = [bm.verts.new((x, y0, z)) for x, z in pts_xz]
    arriere = [bm.verts.new((x, y1, z)) for x, z in pts_xz]
    _ajouter_face(bm, avant, mat_idx, smooth)
    _ajouter_face(bm, list(reversed(arriere)), mat_idx, smooth)
    n = len(pts_xz)
    for i in range(n):
        j = (i + 1) % n
        _ajouter_face(bm, (avant[i], arriere[i], arriere[j], avant[j]), mat_idx, smooth)


def ajouter_prisme_x(
    bm: bmesh.types.BMesh,
    pts_yz: list[tuple[float, float]],
    x0: float,
    x1: float,
    mat_idx: int,
    smooth: bool = False,
) -> None:
    """Extrude un polygone 2D antihoraire en YZ de x0 vers x1 (x1 > x0)."""
    gauche = [bm.verts.new((x0, y, z)) for y, z in pts_yz]
    droite = [bm.verts.new((x1, y, z)) for y, z in pts_yz]
    _ajouter_face(bm, list(reversed(gauche)), mat_idx, smooth)
    _ajouter_face(bm, droite, mat_idx, smooth)
    n = len(pts_yz)
    for i in range(n):
        j = (i + 1) % n
        _ajouter_face(bm, (gauche[i], gauche[j], droite[j], droite[i]), mat_idx, smooth)


def ajouter_loft(
    bm: bmesh.types.BMesh,
    anneaux: list[list[tuple[float, float, float]]],
    mat_idx: int,
    smooth: bool = False,
) -> None:
    """Relie une suite d'anneaux 3D de même cardinalité en un volume fermé."""
    groupes = [[bm.verts.new(p) for p in anneau] for anneau in anneaux]
    _ajouter_face(bm, list(reversed(groupes[0])), mat_idx, smooth)
    _ajouter_face(bm, groupes[-1], mat_idx, smooth)
    n = len(groupes[0])
    for k in range(len(groupes) - 1):
        a = groupes[k]
        b = groupes[k + 1]
        for i in range(n):
            j = (i + 1) % n
            _ajouter_face(bm, (a[i], a[j], b[j], b[i]), mat_idx, smooth)


def ajouter_cylindre_z(
    bm: bmesh.types.BMesh,
    cx: float,
    cy: float,
    z0: float,
    z1: float,
    rayon: float,
    segments: int,
    mat_idx: int,
    smooth: bool = True,
) -> None:
    """Ajoute un cylindre vertical fermé orienté selon Z."""
    pts = [
        (
            cx + rayon * math.cos(2.0 * math.pi * i / segments),
            cy + rayon * math.sin(2.0 * math.pi * i / segments),
        )
        for i in range(segments)
    ]
    ajouter_prisme_z(bm, pts, z0, z1, mat_idx, smooth=smooth)


def ajouter_barre_xz(
    bm: bmesh.types.BMesh,
    p0: tuple[float, float],
    p1: tuple[float, float],
    epaisseur: float,
    y0: float,
    y1: float,
    mat_idx: int,
    smooth: bool = False,
) -> None:
    """Ajoute une barre inclinée solide en XZ (chevrons et runes) extrudée en Y."""
    dx = p1[0] - p0[0]
    dz = p1[1] - p0[1]
    longueur = math.hypot(dx, dz)
    if longueur < 1e-5:
        return
    nx = -dz / longueur * (epaisseur * 0.5)
    nz = dx / longueur * (epaisseur * 0.5)
    pts = [
        (p0[0] - nx, p0[1] - nz),
        (p1[0] - nx, p1[1] - nz),
        (p1[0] + nx, p1[1] + nz),
        (p0[0] + nx, p0[1] + nz),
    ]
    ajouter_prisme_y(bm, pts, y0, y1, mat_idx, smooth=smooth)


def ajouter_membrane_baffle(
    bm: bmesh.types.BMesh,
    cx: float,
    cz: float,
    y_avant: float,
    y_fond: float,
    r_ext: float,
    r_int: float,
    segments: int,
    mat_cone: int,
    mat_dome: int,
) -> None:
    """Construit un haut-parleur conique creux solide orienté vers -Y avec dôme central."""
    # Repère droit pour axe -Y : ni = +X, bi = +Z.
    def _cercle(y: float, r: float) -> list[tuple[float, float, float]]:
        return [
            (
                cx + r * math.cos(2.0 * math.pi * i / segments),
                y,
                cz + r * math.sin(2.0 * math.pi * i / segments),
            )
            for i in range(segments)
        ]

    y_gorge = y_fond - 0.008
    anneaux_cone = [
        _cercle(y_fond, r_ext),
        _cercle(y_avant, r_ext),
        _cercle(y_avant, r_ext * 0.85),
        _cercle(y_gorge, r_int),
    ]
    ajouter_loft(bm, anneaux_cone, mat_cone, smooth=True)

    # Dôme central métallique (attrape le reflet derrière la grille).
    segs_dome = 8
    def _cercle_dome(y: float, r: float) -> list[tuple[float, float, float]]:
        return [
            (
                cx + r * math.cos(2.0 * math.pi * i / segs_dome),
                y,
                cz + r * math.sin(2.0 * math.pi * i / segs_dome),
            )
            for i in range(segs_dome)
        ]

    ajouter_loft(
        bm,
        [
            _cercle_dome(y_gorge + 0.004, r_int * 0.92),
            _cercle_dome(y_gorge - 0.022, r_int * 0.48),
        ],
        mat_dome,
        smooth=True,
    )


def _echantillonner_courbe(points: list[Vector], total: int) -> list[Vector]:
    """Rééchantillonne une polyligne lissée (Catmull-Rom) en `total` points réguliers."""
    if len(points) < 2 or total <= 2:
        return list(points)
    segs = len(points) - 1
    sortie: list[Vector] = []
    for k in range(total):
        u = k / (total - 1) * segs
        idx = min(int(math.floor(u)), segs - 1)
        t = u - idx
        p0 = points[max(0, idx - 1)]
        p1 = points[idx]
        p2 = points[min(segs, idx + 1)]
        p3 = points[min(segs, idx + 2)]
        t2 = t * t
        t3 = t2 * t
        pos = 0.5 * (
            (2.0 * p1)
            + (-p0 + p2) * t
            + (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t2
            + (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * t3
        )
        sortie.append(pos)
    return sortie


def _repere_transport_parallele(pts: list[Vector]) -> list[tuple[Vector, Vector, Vector]]:
    """Calcule des repères orthonormés (T, N, B) continus sans torsion parasite."""
    reperes: list[tuple[Vector, Vector, Vector]] = []
    n_prev: Vector | None = None
    for i, _ in enumerate(pts):
        if i == 0:
            t = (pts[1] - pts[0]).normalized()
        elif i == len(pts) - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = (pts[i + 1] - pts[i - 1]).normalized()

        if n_prev is None:
            ref = Vector((0.0, 1.0, 0.0)) if abs(t.y) < 0.9 else Vector((1.0, 0.0, 0.0))
            n = t.cross(ref).normalized()
        else:
            n = n_prev - t * n_prev.dot(t)
            if n.length < 1e-6:
                ref = Vector((0.0, 1.0, 0.0)) if abs(t.y) < 0.9 else Vector((1.0, 0.0, 0.0))
                n = t.cross(ref).normalized()
            else:
                n.normalize()
        b = t.cross(n).normalized()
        reperes.append((t, n, b))
        n_prev = n
    return reperes


def ajouter_conduit_helice(
    bm: bmesh.types.BMesh,
    axe_pts: list[Vector],
    rayon_helice: float,
    rayon_tube: float,
    tours: float,
    phase: float,
    cotes: int,
    mat_idx: int,
) -> None:
    """Construit un brin de conduit torsadé en hélice autour d'une courbe centrale."""
    reperes_axe = _repere_transport_parallele(axe_pts)
    centre_brin: list[Vector] = []
    nb = len(axe_pts)
    for i, (p, (_, n, b)) in enumerate(zip(axe_pts, reperes_axe)):
        s = i / (nb - 1)
        # Atténuation douce de l'écart aux deux extrémités pour un ancrage propre.
        enveloppe = max(0.0, math.sin(math.pi * min(1.0, max(0.0, s)))) ** 0.35
        enveloppe = max(0.35, enveloppe)
        angle = phase + 2.0 * math.pi * tours * s
        decal = (math.cos(angle) * n + math.sin(angle) * b) * (rayon_helice * enveloppe)
        centre_brin.append(p + decal)

    reperes_brin = _repere_transport_parallele(centre_brin)
    anneaux: list[list[tuple[float, float, float]]] = []
    for p, (_, n, b) in zip(centre_brin, reperes_brin):
        anneau = []
        for k in range(cotes):
            a = 2.0 * math.pi * k / cotes
            sommet = p + (math.cos(a) * n + math.sin(a) * b) * rayon_tube
            anneau.append((sommet.x, sommet.y, sommet.z))
        anneaux.append(anneau)
    ajouter_loft(bm, anneaux, mat_idx, smooth=True)


def construire_cadre(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Construit le portail fixe : seuil, pylônes, baffles, conduits et linteau runique."""
    bm = bmesh.new()

    # 1. Seuil au sol (Z = 0.00 à 0.08) reliant les deux pylônes.
    ajouter_boite(bm, 0.0, 0.0, 0.025, 1.92, 0.60, 0.05, MAT_GRILLE)
    ajouter_loft(
        bm,
        [
            [(x, y, 0.05) for x, y in rect_chanfreine_2d(0.0, 0.0, 1.88, 0.48, 0.05)],
            [(x, y, 0.08) for x, y in rect_chanfreine_2d(0.0, 0.0, 1.84, 0.36, 0.04)],
        ],
        MAT_ACIER,
    )
    for x_anc in (-0.66, -0.22, 0.22, 0.66):
        ajouter_boite(bm, x_anc, -0.24, 0.058, 0.16, 0.08, 0.022, MAT_CLAIR)

    # 2. Deux pylônes massifs symétriques, caissons acoustiques et conduits torsadés.
    for signe in (-1.0, 1.0):
        px = signe * 1.20

        # Socle chanfreiné ancré à Z = 0, largeur totale exactement [-1.50, +1.50], profondeur [-0.42, +0.42].
        largeur_socle = LARGEUR_TOTALE * 0.20
        ajouter_prisme_z(bm, rect_chanfreine_2d(px, 0.0, largeur_socle, PROFONDEUR_TOTALE, 0.08), 0.00, 0.26, MAT_PATINE)
        ajouter_loft(
            bm,
            [
                [(x, y, 0.26) for x, y in rect_chanfreine_2d(px, 0.0, largeur_socle, PROFONDEUR_TOTALE, 0.08)],
                [(x, y, 0.44) for x, y in rect_chanfreine_2d(px, 0.0, 0.52, 0.68, 0.07)],
            ],
            MAT_ACIER,
        )
        # Griffes de blindage avant du socle.
        for dx_griffe in (-0.14, 0.14):
            ajouter_boite(bm, px + dx_griffe, -0.375, 0.135, 0.085, 0.08, 0.24, MAT_CLAIR)

        # Fût principal chanfreiné du pylône.
        ajouter_prisme_z(bm, rect_chanfreine_2d(px, 0.0, 0.50, 0.64, 0.07), 0.44, 2.36, MAT_ACIER)

        # Montant intérieur d'encadrement de la baie de porte (acier forgé froid).
        ajouter_boite(bm, signe * 0.945, 0.0, 1.38, 0.055, 0.60, 1.92, MAT_CLAIR)

        # Contrefort arrière oblique pour une silhouette massive sur les quatre faces.
        ajouter_prisme_x(
            bm,
            [(0.28, 0.40), (0.41, 0.40), (0.37, 1.85), (0.28, 2.30)],
            px - 0.14,
            px + 0.14,
            MAT_PATINE,
        )

        # Épaulement supérieur et coiffe blindée biseautée du pylône.
        ajouter_prisme_z(bm, rect_chanfreine_2d(px, 0.0, 0.58, 0.78, 0.08), 2.36, 2.54, MAT_CLAIR)
        ajouter_prisme_z(bm, rect_chanfreine_2d(px, 0.0, 0.52, 0.72, 0.08), 2.54, 2.86, MAT_ACIER)
        ajouter_loft(
            bm,
            [
                [(x, y, 2.86) for x, y in rect_chanfreine_2d(px, 0.0, 0.52, 0.72, 0.08)],
                [(x, y, 3.04) for x, y in rect_chanfreine_2d(px, 0.0, 0.34, 0.46, 0.06)],
            ],
            MAT_PATINE,
        )
        ajouter_prisme_z(bm, rect_chanfreine_2d(px, 0.0, 0.14, 0.36, 0.03), 3.03, 3.09, MAT_CLAIR)

        # --- Caisson acoustique double baffle grillagé sur la face avant (-Y) ---
        bx = signe * 1.15
        # Fond sombre de cavité acoustique.
        ajouter_boite(bm, bx, -0.315, 1.37, 0.32, 0.05, 1.54, MAT_GRILLE)
        # Cadre robuste du caisson en fer vieilli (en retrait de 13 mm sous les témoins lumineux).
        ajouter_boite(bm, bx - 0.16, -0.342, 1.37, 0.045, 0.105, 1.62, MAT_PATINE)
        ajouter_boite(bm, bx + 0.16, -0.342, 1.37, 0.045, 0.105, 1.62, MAT_PATINE)
        ajouter_boite(bm, bx, -0.342, 0.59, 0.365, 0.105, 0.065, MAT_PATINE)
        ajouter_boite(bm, bx, -0.342, 2.15, 0.365, 0.105, 0.065, MAT_PATINE)
        # Traverse métallique centrale séparant le woofer grave et le haut-parleur médium.
        ajouter_boite(bm, bx, -0.355, 1.43, 0.37, 0.12, 0.09, MAT_CLAIR)
        # Quatre équerres de renfort aux coins du caisson.
        for dx_c in (-0.15, 0.15):
            for z_c in (0.60, 2.14):
                ajouter_boite(bm, bx + dx_c, -0.355, z_c, 0.075, 0.125, 0.09, MAT_CLAIR)

        # Membranes coniques encastrées (grave en bas, médium en haut).
        ajouter_membrane_baffle(
            bm, bx, 1.00, y_avant=-0.362, y_fond=-0.315, r_ext=0.125, r_int=0.050,
            segments=10, mat_cone=MAT_CABLE, mat_dome=MAT_CLAIR,
        )
        ajouter_membrane_baffle(
            bm, bx, 1.79, y_avant=-0.362, y_fond=-0.318, r_ext=0.105, r_int=0.042,
            segments=8, mat_cone=MAT_CABLE, mat_dome=MAT_CLAIR,
        )

        # Lamelles horizontales de grille de protection et arêtes centrales.
        for z_lam in (0.76, 0.92, 1.08, 1.24):
            ajouter_boite(bm, bx, -0.392, z_lam, 0.29, 0.024, 0.028, MAT_ACIER)
        for z_lam in (1.63, 1.79, 1.95):
            ajouter_boite(bm, bx, -0.392, z_lam, 0.29, 0.024, 0.026, MAT_ACIER)
        ajouter_boite(bm, bx, -0.404, 1.00, 0.026, 0.024, 0.72, MAT_CLAIR)
        ajouter_boite(bm, bx, -0.404, 1.79, 0.026, 0.024, 0.58, MAT_CLAIR)

        # Témoins lumineux bleu glacier sur la tranche interne du caisson (touche cyberpunk sobre).
        x_temoin = signe * 0.985
        ajouter_boite(bm, x_temoin, -0.392, 1.00, 0.036, 0.032, 0.34, MAT_GRILLE)
        ajouter_boite(bm, x_temoin, -0.411, 1.00, 0.018, 0.016, 0.28, MAT_RUNE)
        ajouter_boite(bm, x_temoin, -0.392, 1.79, 0.036, 0.032, 0.26, MAT_GRILLE)
        ajouter_boite(bm, x_temoin, -0.411, 1.79, 0.018, 0.016, 0.20, MAT_RUNE)

        # --- Deux conduits torsadés en hélice le long du flanc avant-externe ---
        controle_conduit = [
            Vector((signe * 1.40, -0.25, 0.24)),
            Vector((signe * 1.41, -0.29, 0.56)),
            Vector((signe * 1.41, -0.30, 1.04)),
            Vector((signe * 1.41, -0.30, 1.52)),
            Vector((signe * 1.41, -0.30, 1.98)),
            Vector((signe * 1.40, -0.29, 2.30)),
            Vector((signe * 1.36, -0.28, 2.48)),
            Vector((signe * 1.24, -0.26, 2.58)),
        ]
        axe_lisse = _echantillonner_courbe(controle_conduit, total=14)
        ajouter_conduit_helice(
            bm, axe_lisse, rayon_helice=0.025, rayon_tube=0.022,
            tours=2.5, phase=0.0, cotes=6, mat_idx=MAT_CABLE,
        )
        ajouter_conduit_helice(
            bm, axe_lisse, rayon_helice=0.025, rayon_tube=0.022,
            tours=2.5, phase=math.pi, cotes=6, mat_idx=MAT_PATINE,
        )
        # Boîtier de jonction au socle et trois colliers de serrage en fer vieilli.
        ajouter_prisme_z(bm, rect_chanfreine_2d(signe * 1.41, -0.25, 0.14, 0.16, 0.03), 0.24, 0.42, MAT_PATINE)
        for z_collier in (0.78, 1.48, 2.12):
            ajouter_prisme_z(
                bm, rect_chanfreine_2d(signe * 1.41, -0.295, 0.12, 0.11, 0.025),
                z_collier - 0.032, z_collier + 0.032, MAT_PATINE,
            )

    # 3. Consoles d'angle sous le linteau (transfert de charge vers les pylônes).
    ajouter_prisme_y(bm, [(-0.96, 1.98), (-0.72, 2.26), (-0.96, 2.26)], -0.28, 0.28, MAT_PATINE)
    ajouter_prisme_y(bm, [(0.96, 1.98), (0.96, 2.26), (0.72, 2.26)], -0.28, 0.28, MAT_PATINE)

    # 4. Linteau runique biseauté et crête monumentale culminant exactement à Z = 3.20 m.
    profil_linteau_yz = [
        (-0.30, 2.24),
        (0.30, 2.24),
        (0.38, 2.36),
        (0.38, 2.74),
        (0.30, 2.86),
        (-0.30, 2.86),
        (-0.38, 2.74),
        (-0.38, 2.36),
    ]
    ajouter_prisme_x(bm, profil_linteau_yz, -1.48, 1.48, MAT_ACIER)

    # Crête trapézoïdale biseautée à deux étages (sommet exact à HAUTEUR_TOTALE = 3.20 m).
    ajouter_loft(
        bm,
        [
            [(x, y, 2.84) for x, y in rect_chanfreine_2d(0.0, 0.0, 1.74, 0.66, 0.10)],
            [(x, y, 3.06) for x, y in rect_chanfreine_2d(0.0, 0.0, 1.32, 0.50, 0.09)],
        ],
        MAT_ACIER,
    )
    ajouter_loft(
        bm,
        [
            [(x, y, 3.06) for x, y in rect_chanfreine_2d(0.0, 0.0, 1.08, 0.42, 0.08)],
            [(x, y, HAUTEUR_TOTALE) for x, y in rect_chanfreine_2d(0.0, 0.0, 0.72, 0.26, 0.06)],
        ],
        MAT_CLAIR,
    )

    # Encadrement acier forgé et gorge anthracite des runes sur le fronton avant (-Y).
    ajouter_boite(bm, 0.0, -0.380, 2.78, 2.22, 0.070, 0.070, MAT_CLAIR)
    ajouter_boite(bm, 0.0, -0.380, 2.31, 2.22, 0.070, 0.065, MAT_CLAIR)
    for signe in (-1.0, 1.0):
        ajouter_boite(bm, signe * 1.07, -0.385, 2.545, 0.09, 0.070, 0.55, MAT_CLAIR)
    ajouter_boite(bm, 0.0, -0.378, 2.545, 2.06, 0.032, 0.40, MAT_GRILLE)

    # Cinq runes nordiques-technologiques originales (symétrie acoustique, émission bleu glacier).
    y_rune_av, y_rune_ar = -0.416, -0.386
    ep_rune = 0.025

    # Rune centrale : diapason-losange de résonance.
    for p0, p1 in (
        ((0.00, 2.40), (0.00, 2.69)),
        ((-0.11, 2.545), (0.00, 2.66)),
        ((0.00, 2.66), (0.11, 2.545)),
        ((-0.11, 2.545), (0.00, 2.43)),
        ((0.00, 2.43), (0.11, 2.545)),
        ((-0.17, 2.545), (-0.11, 2.545)),
        ((0.11, 2.545), (0.17, 2.545)),
    ):
        ajouter_barre_xz(bm, p0, p1, ep_rune, y_rune_av, y_rune_ar, MAT_RUNE)

    # Paire intérieure (ondes angulaires rayonnantes) et paire extérieure (crochets de cadence).
    for signe in (-1.0, 1.0):
        cx_in = signe * 0.42
        for p0, p1 in (
            ((cx_in, 2.41), (cx_in, 2.68)),
            ((cx_in, 2.54), (cx_in + signe * 0.11, 2.67)),
            ((cx_in, 2.50), (cx_in + signe * 0.11, 2.41)),
            ((cx_in, 2.61), (cx_in - signe * 0.07, 2.55)),
        ):
            ajouter_barre_xz(bm, p0, p1, ep_rune, y_rune_av, y_rune_ar, MAT_RUNE)

        cx_ext = signe * 0.78
        for p0, p1 in (
            ((cx_ext, 2.42), (cx_ext, 2.67)),
            ((cx_ext, 2.66), (cx_ext - signe * 0.10, 2.58)),
            ((cx_ext, 2.43), (cx_ext - signe * 0.10, 2.51)),
        ):
            ajouter_barre_xz(bm, p0, p1, ep_rune, y_rune_av, y_rune_ar, MAT_RUNE)

    # Finition structurelle arrière (+Y) du linteau.
    ajouter_boite(bm, 0.0, 0.380, 2.55, 1.96, 0.04, 0.38, MAT_GRILLE)
    for x_nerv in (-0.55, 0.55):
        ajouter_boite(bm, x_nerv, 0.390, 2.55, 0.10, 0.05, 0.52, MAT_CLAIR)

    mesh = bpy.data.meshes.new("PorteArene_Cadre")
    bm.to_mesh(mesh)
    bm.free()
    for mat in materiaux:
        mesh.materials.append(mat)
    obj = bpy.data.objects.new("PorteArene_Cadre", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def construire_vantail(
    nom: str,
    signe: float,
    materiaux: list[bpy.types.Material],
    avec_battement_central: bool = False,
) -> bpy.types.Object:
    """Construit un vantail blindé lourd (gauche : signe = -1, droit : signe = +1)."""
    bm = bmesh.new()

    x_int = signe * 0.014
    x_ext = signe * 0.935
    cx = (x_int + x_ext) * 0.5
    largeur = abs(x_ext - x_int)

    # Panneau blindé principal (épaisseur 0.26 m, hauteur 2.17 m au-dessus du seuil).
    ajouter_boite(bm, cx, 0.0, 1.165, largeur, 0.26, 2.17, MAT_ACIER)

    # Encadrement périmétrique en fer vieilli sur la face avant (-Y).
    ajouter_boite(bm, cx, -0.138, 2.19, largeur, 0.055, 0.11, MAT_PATINE)
    ajouter_boite(bm, cx, -0.138, 0.16, largeur, 0.055, 0.16, MAT_PATINE)
    ajouter_boite(bm, signe * 0.875, -0.138, 1.165, 0.11, 0.055, 2.16, MAT_PATINE)
    ajouter_boite(bm, signe * 0.055, -0.138, 1.165, 0.075, 0.055, 2.16, MAT_PATINE)

    # Trois chevrons forgés en relief sur rainures sombres (forment trois V descendants).
    for z_int in (0.48, 1.02, 1.56):
        p_int = (signe * 0.12, z_int)
        p_ext = (signe * 0.80, z_int + 0.26)
        ajouter_barre_xz(bm, p_int, p_ext, 0.110, -0.155, -0.120, MAT_GRILLE)
        ajouter_barre_xz(bm, p_int, p_ext, 0.068, -0.188, -0.145, MAT_CLAIR)

    # Demi-bouclier de verrouillage central et demi-rune losange bleu glacier.
    if signe > 0.0:
        poly_serrure = [
            (0.016, 0.93),
            (0.160, 0.93),
            (0.240, 1.04),
            (0.240, 1.30),
            (0.160, 1.41),
            (0.016, 1.41),
        ]
    else:
        poly_serrure = [
            (-0.160, 0.93),
            (-0.016, 0.93),
            (-0.016, 1.41),
            (-0.160, 1.41),
            (-0.240, 1.30),
            (-0.240, 1.04),
        ]
    ajouter_prisme_y(bm, poly_serrure, -0.215, -0.120, MAT_PATINE)
    ajouter_boite(bm, signe * 0.098, -0.212, 1.17, 0.155, 0.032, 0.34, MAT_GRILLE)
    for p0, p1 in (
        ((signe * 0.030, 1.30), (signe * 0.135, 1.17)),
        ((signe * 0.030, 1.04), (signe * 0.135, 1.17)),
        ((signe * 0.035, 1.10), (signe * 0.035, 1.24)),
    ):
        ajouter_barre_xz(bm, p0, p1, 0.024, -0.246, -0.216, MAT_RUNE)

    # Trois gonds industriels massifs le long de l'arête externe du vantail.
    for z_gond in (0.42, 1.16, 1.90):
        ajouter_cylindre_z(
            bm, signe * 0.905, -0.165, z_gond - 0.09, z_gond + 0.09,
            rayon=0.044, segments=6, mat_idx=MAT_PATINE, smooth=True,
        )

    # Contreventement structurel sur la face arrière (+Y) du vantail.
    for z_trav in (0.62, 1.70):
        ajouter_boite(bm, cx, 0.145, z_trav, 0.84, 0.05, 0.12, MAT_PATINE)
    ajouter_barre_xz(
        bm, (signe * 0.12, 0.68), (signe * 0.82, 1.64),
        0.08, 0.125, 0.170, MAT_CLAIR,
    )

    # Battement d'étanchéité central pour éviter tout jour à travers la fente fermée.
    if avec_battement_central:
        ajouter_boite(bm, 0.0, 0.02, 1.165, 0.07, 0.12, 2.15, MAT_GRILLE)

    mesh = bpy.data.meshes.new(nom)
    bm.to_mesh(mesh)
    bm.free()
    for mat in materiaux:
        mesh.materials.append(mat)
    obj = bpy.data.objects.new(nom, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def configurer_apercu_workbench() -> None:
    """Règle l'ombrage Workbench pour faire ressortir matériaux, chanfreins et cavités."""
    shading = getattr(getattr(bpy.context.scene, "display", None), "shading", None)
    if shading is None:
        return
    reglages = (
        ("light", "STUDIO"),
        ("color_type", "MATERIAL"),
        ("show_cavity", True),
        ("cavity_type", "BOTH"),
        ("cavity_ridge_factor", 0.75),
        ("cavity_valley_factor", 0.90),
        ("show_shadows", True),
    )
    for attr, valeur in reglages:
        try:
            setattr(shading, attr, valeur)
        except (AttributeError, TypeError, ValueError):
            pass


def main() -> None:
    materiaux = creer_materiaux()
    construire_cadre(materiaux)
    construire_vantail("PorteArene_VantailGauche", -1.0, materiaux, avec_battement_central=False)
    construire_vantail("PorteArene_VantailDroit", 1.0, materiaux, avec_battement_central=True)
    configurer_apercu_workbench()


if __name__ == "__main__":
    main()
