"""Générateur procédural Blender 5.2 LTS de la porte de tertre de l'arène.

Construit une barrière de tertre basse et large en dark fantasy nordique
(largeur 3,00 m, hauteur 1,00 m, profondeur 0,48 m, face ornée +Y, côté salle,
pivot centré posé au sol Z = 0) pour remplir intégralement un passage de
3,0 × 1,0 × 0,5 m :
- un seuil taillé en pierre froide biseautée ;
- deux montants trapus en pierre dressée gris-bleu froid coiffés de biseaux
  givrés et cerclés de fer forgé (rivets côté salle +Y) ;
- une lourde traverse en pierre à clef centrale gravée sur ses deux faces (+Y
  côté salle et -Y côté arrière) de trois runes inventées en bleu glacier
  retenu, avec marque sommitale lisible en vue de trois quarts ;
- deux vantaux lourds en bois sombre très désaturé à planches verticales
  chanfreinées, ferrés côté salle (+Y) de pentures, gonds et écusson de serrure
  au sceau fendu en fer froid, et contreventés côté arrière (-Y).

Toutes les matières sont des Principled BSDF autonomes (converties en URP Lit par
`IntegrationStudio`) sans vert (réservé au danger spectral) ni rouge ou orangé vif.
"""

from __future__ import annotations

import math

import bmesh
import bpy

# Proportions exactes de la boîte de porte en arène (3,0 × 1,0 × 0,5 m, marge profondeur 2 cm).
LARGEUR_TOTALE = 3.00
HAUTEUR_TOTALE = 1.00
PROFONDEUR_TOTALE = 0.48

# Palette froide de champ de tertres : aucun vert ni rouge/orangé saturé (garde danger).
PALETTE = (
    # (nom, base_rgb, metallic, roughness, emission_rgb, emission_strength)
    ("PierreTertre", (0.30, 0.35, 0.42), 0.04, 0.86, (0.0, 0.0, 0.0), 0.0),
    ("PierreGivree", (0.47, 0.54, 0.62), 0.04, 0.74, (0.0, 0.0, 0.0), 0.0),
    ("PierreOmbre", (0.13, 0.16, 0.21), 0.04, 0.90, (0.0, 0.0, 0.0), 0.0),
    ("BoisSombreTertre", (0.19, 0.165, 0.145), 0.00, 0.86, (0.0, 0.0, 0.0), 0.0),
    ("FerFroidForge", (0.34, 0.41, 0.51), 0.55, 0.38, (0.0, 0.0, 0.0), 0.0),
    ("RunesBleuGlacier", (0.42, 0.78, 0.98), 0.08, 0.24, (0.45, 0.82, 1.0), 1.20),
)

MAT_PIERRE = 0
MAT_PIERRE_GIVREE = 1
MAT_PIERRE_OMBRE = 2
MAT_BOIS = 3
MAT_FER = 4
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
    smooth: bool = False,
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
    """Ajoute une barre solide inclinée en XZ (runes frontales et contreventement) extrudée en Y."""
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


def ajouter_barre_xy(
    bm: bmesh.types.BMesh,
    p0: tuple[float, float],
    p1: tuple[float, float],
    epaisseur: float,
    z0: float,
    z1: float,
    mat_idx: int,
    smooth: bool = False,
) -> None:
    """Ajoute une barre solide en XY (marque runique sommitale) extrudée en Z."""
    dx = p1[0] - p0[0]
    dy = p1[1] - p0[1]
    longueur = math.hypot(dx, dy)
    if longueur < 1e-5:
        return
    nx = -dy / longueur * (epaisseur * 0.5)
    ny = dx / longueur * (epaisseur * 0.5)
    pts = [
        (p0[0] - nx, p0[1] - ny),
        (p1[0] - nx, p1[1] - ny),
        (p1[0] + nx, p1[1] + ny),
        (p0[0] + nx, p0[1] + ny),
    ]
    ajouter_prisme_z(bm, pts, z0, z1, mat_idx, smooth=smooth)


def construire_cadre(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Construit le cadre fixe : seuil, deux montants en pierre dressée et traverse runique."""
    bm = bmesh.new()

    # 1. Seuil en pierre taillée (Z = 0.00 à 0.08 m) ancré entre les deux montants.
    ajouter_boite(bm, 0.0, 0.0, 0.025, 2.04, 0.44, 0.05, MAT_PIERRE)
    ajouter_loft(
        bm,
        [
            [(x, y, 0.05) for x, y in rect_chanfreine_2d(0.0, 0.0, 1.98, 0.40, 0.04)],
            [(x, y, 0.08) for x, y in rect_chanfreine_2d(0.0, 0.0, 1.92, 0.30, 0.03)],
        ],
        MAT_PIERRE_GIVREE,
    )

    # 2. Deux montants trapus en pierre dressée occupant exactement X in [-1.50, +1.50].
    largeur_montant = 0.54
    px_abs = LARGEUR_TOTALE * 0.5 - largeur_montant * 0.5  # 1.23 m -> bord externe exact à 1.50 m.
    for signe in (-1.0, 1.0):
        px = signe * px_abs

        # Socle massif posé au sol (Z = 0.00) aux cotes exactes de largeur et profondeur.
        ajouter_prisme_z(
            bm,
            rect_chanfreine_2d(px, 0.0, largeur_montant, PROFONDEUR_TOTALE, 0.06),
            0.00,
            0.14,
            MAT_PIERRE,
        )
        ajouter_loft(
            bm,
            [
                [(x, y, 0.14) for x, y in rect_chanfreine_2d(px, 0.0, largeur_montant, PROFONDEUR_TOTALE, 0.06)],
                [(x, y, 0.24) for x, y in rect_chanfreine_2d(px, 0.0, 0.48, 0.40, 0.06)],
            ],
            MAT_PIERRE_GIVREE,
        )

        # Piédroit intérieur vertical (|X| in [0.935, 1.015]) assurant un contact étanche avec le vantail.
        ajouter_boite(bm, signe * 0.975, 0.0, 0.41, 0.080, 0.370, 0.70, MAT_PIERRE)

        # Fût trapu en pierre dressée légèrement fuselé vers le sommet.
        ajouter_loft(
            bm,
            [
                [(x, y, 0.24) for x, y in rect_chanfreine_2d(px, 0.0, 0.48, 0.40, 0.06)],
                [(x, y, 0.76) for x, y in rect_chanfreine_2d(px, 0.0, 0.44, 0.38, 0.06)],
            ],
            MAT_PIERRE,
        )

        # Épaulement extérieur montant jusqu'à la hauteur du mur d'enceinte (0,60 m) pour fermer le joint.
        ajouter_loft(
            bm,
            [
                [(x, y, 0.14) for x, y in rect_chanfreine_2d(signe * 1.41, 0.0, 0.18, 0.40, 0.03)],
                [(x, y, 0.62) for x, y in rect_chanfreine_2d(signe * 1.40, 0.0, 0.16, 0.34, 0.03)],
            ],
            MAT_PIERRE,
        )

        # Deux cerclages en fer froid forgé (relief 22 mm devant le fût) liant la pierre et les gonds.
        ajouter_prisme_z(
            bm,
            rect_chanfreine_2d(px, 0.0, 0.50, 0.444, 0.055),
            0.25,
            0.32,
            MAT_FER,
        )
        ajouter_prisme_z(
            bm,
            rect_chanfreine_2d(px, 0.0, 0.48, 0.436, 0.055),
            0.55,
            0.62,
            MAT_FER,
        )
        # Gros rivets forgés sur la face ornée (+Y, côté salle) des deux cerclages.
        for z_rivet in (0.285, 0.585):
            for dx_r in (-0.11, 0.11):
                ajouter_boite(bm, px + dx_r, 0.226, z_rivet, 0.044, 0.026, 0.042, MAT_FER)

        # Tailloir et coiffe taillée en pierre givrée culminant exactement à HAUTEUR_TOTALE (1,00 m).
        ajouter_prisme_z(
            bm,
            rect_chanfreine_2d(px, 0.0, 0.52, 0.46, 0.06),
            0.76,
            0.85,
            MAT_PIERRE,
        )
        ajouter_loft(
            bm,
            [
                [(x, y, 0.85) for x, y in rect_chanfreine_2d(px, 0.0, 0.50, 0.44, 0.07)],
                [(x, y, HAUTEUR_TOTALE) for x, y in rect_chanfreine_2d(px, 0.0, 0.30, 0.26, 0.05)],
            ],
            MAT_PIERRE_GIVREE,
        )

    # 3. Corbeaux de pierre sous la traverse (ancrés dans le piédroit, dégagés devant/derrière les vantaux).
    for y_corb in (-0.179, 0.179):
        y0, y1 = y_corb - 0.029, y_corb + 0.029
        ajouter_prisme_y(bm, [(-1.02, 0.655), (-0.80, 0.740), (-1.02, 0.740)], y0, y1, MAT_PIERRE)
        ajouter_prisme_y(bm, [(1.02, 0.655), (1.02, 0.740), (0.80, 0.740)], y0, y1, MAT_PIERRE)

    # 4. Lourde traverse en pierre (Z = 0.72 à 0.935 m) reliant solidement les deux montants.
    profil_traverse_yz = [
        (-0.175, 0.720),
        (0.175, 0.720),
        (0.200, 0.755),
        (0.200, 0.890),
        (-0.200, 0.890),
        (-0.200, 0.755),
    ]
    ajouter_prisme_x(bm, profil_traverse_yz, -1.06, 1.06, MAT_PIERRE)

    # Arête sommitale givrée sur la traverse pour marquer la ligne haute en vue de trois quarts.
    ajouter_loft(
        bm,
        [
            [(x, y, 0.890) for x, y in rect_chanfreine_2d(0.0, 0.0, 2.02, 0.40, 0.04)],
            [(x, y, 0.935) for x, y in rect_chanfreine_2d(0.0, 0.0, 1.94, 0.28, 0.03)],
        ],
        MAT_PIERRE_GIVREE,
    )

    # Deux brides en fer froid forgé serrant les extrémités de la traverse sur les montants.
    for signe in (-1.0, 1.0):
        ajouter_boite(bm, signe * 0.88, 0.0, 0.830, 0.110, 0.460, 0.230, MAT_FER)

    # Clef centrale en pierre taillée posée au-dessus du bandeau runique (Z = 0.902 à 0.968 m).
    ajouter_boite(bm, 0.0, 0.0, 0.921, 0.56, 0.432, 0.038, MAT_PIERRE)
    ajouter_loft(
        bm,
        [
            [(x, y, 0.940) for x, y in rect_chanfreine_2d(0.0, 0.0, 0.54, 0.42, 0.05)],
            [(x, y, 0.968) for x, y in rect_chanfreine_2d(0.0, 0.0, 0.44, 0.32, 0.04)],
        ],
        MAT_PIERRE_GIVREE,
    )

    # Marque runique sommitale sur la clef (lisible depuis la caméra plongeante à trois quarts).
    ajouter_boite(bm, 0.0, 0.02, 0.970, 0.34, 0.16, 0.020, MAT_PIERRE_OMBRE)
    for p0, p1 in (
        ((-0.120, 0.065), (0.000, -0.025)),
        ((0.000, -0.025), (0.120, 0.065)),
        ((-0.055, 0.068), (0.055, 0.068)),
    ):
        ajouter_barre_xy(bm, p0, p1, 0.028, 0.976, 0.996, MAT_RUNE)

    # 5. Bandeau runique creusé sur les deux faces de la traverse (+Y côté salle et -Y côté arrière).
    ep_rune = 0.026
    for face_y in (1.0, -1.0):
        ajouter_boite(bm, 0.0, face_y * 0.211, 0.889, 1.64, 0.030, 0.030, MAT_PIERRE_GIVREE)
        ajouter_boite(bm, 0.0, face_y * 0.211, 0.741, 1.64, 0.030, 0.030, MAT_PIERRE_GIVREE)
        ajouter_boite(bm, 0.0, face_y * 0.202, 0.814, 1.56, 0.020, 0.124, MAT_PIERRE_OMBRE)

        # Trois grandes runes gravées originales (relief 26 mm devant le fond sombre, épaisseur 26 mm).
        y_rune_0, y_rune_1 = (0.208, 0.238) if face_y > 0.0 else (-0.238, -0.208)

        # Rune centrale : sceau fendu du tertre (cornes convergentes et losange ouvert).
        for p0, p1 in (
            ((-0.125, 0.862), (-0.035, 0.816)),
            ((0.125, 0.862), (0.035, 0.816)),
            ((-0.035, 0.816), (-0.110, 0.768)),
            ((0.035, 0.816), (0.110, 0.768)),
            ((-0.048, 0.842), (0.000, 0.866)),
            ((0.000, 0.866), (0.048, 0.842)),
            ((0.000, 0.766), (0.000, 0.806)),
        ):
            ajouter_barre_xz(bm, p0, p1, ep_rune, y_rune_0, y_rune_1, MAT_RUNE)

        # Deux runes latérales symétriques : crochets angulaires tournés vers la clef centrale.
        for signe in (-1.0, 1.0):
            for p0, p1 in (
                ((signe * 0.565, 0.768), (signe * 0.515, 0.858)),
                ((signe * 0.515, 0.858), (signe * 0.405, 0.840)),
                ((signe * 0.405, 0.840), (signe * 0.450, 0.788)),
                ((signe * 0.560, 0.770), (signe * 0.400, 0.770)),
            ):
                ajouter_barre_xz(bm, p0, p1, ep_rune, y_rune_0, y_rune_1, MAT_RUNE)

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
    """Construit un vantail lourd en bois sombre ferré de fer froid (gauche : -1, droit : +1)."""
    bm = bmesh.new()

    x_int = signe * 0.018
    x_ext = signe * 0.965
    cx = (x_int + x_ext) * 0.5
    largeur = abs(x_ext - x_int)
    z_bas, z_haut = 0.075, 0.735
    hauteur_vantail = z_haut - z_bas
    cz_vantail = (z_bas + z_haut) * 0.5

    # 1. Âme sombre en retrait (Y in [-0.100, +0.100]) créant les joints d'ombre entre les planches.
    ajouter_boite(bm, cx, 0.0, cz_vantail, largeur, 0.200, hauteur_vantail, MAT_PIERRE_OMBRE)

    # 2. Quatre grosses planches verticales chanfreinées en bois sombre très désaturé (relief 32 mm).
    for x_pl in (0.136, 0.372, 0.608, 0.844):
        ajouter_prisme_z(
            bm,
            rect_chanfreine_2d(signe * x_pl, 0.0, 0.220, 0.264, 0.022),
            z_bas,
            z_haut,
            MAT_BOIS,
        )

    # 3. Bordures verticales en fer froid forgé sur les chants externe et interne du vantail.
    ajouter_boite(bm, signe * 0.935, 0.0, cz_vantail, 0.060, 0.296, hauteur_vantail - 0.01, MAT_FER)
    ajouter_boite(bm, signe * 0.048, 0.0, cz_vantail, 0.060, 0.296, hauteur_vantail - 0.01, MAT_FER)

    # 4. Deux grosses pentures horizontales en fer froid forgé à pointe biseautée (face ornée +Y, côté salle).
    hz = 0.048
    for z_s in (0.210, 0.580):
        if signe > 0.0:
            poly_ferrure = [
                (0.085, z_s),
                (0.190, z_s - hz),
                (0.960, z_s - hz),
                (0.960, z_s + hz),
                (0.190, z_s + hz),
            ]
        else:
            poly_ferrure = [
                (-0.960, z_s - hz),
                (-0.190, z_s - hz),
                (-0.085, z_s),
                (-0.190, z_s + hz),
                (-0.960, z_s + hz),
            ]
        ajouter_prisme_y(bm, poly_ferrure, 0.120, 0.168, MAT_FER)

        # Trois gros rivets forgés par penture (relief 21 mm devant la penture côté +Y).
        for x_riv in (0.29, 0.55, 0.80):
            ajouter_boite(bm, signe * x_riv, 0.178, z_s, 0.044, 0.022, 0.044, MAT_FER)

        # Gros gond hexagonal massif sur le chant externe reliant le vantail au montant de pierre.
        ajouter_cylindre_z(
            bm,
            signe * 0.940,
            0.172,
            z_s - 0.065,
            z_s + 0.065,
            rayon=0.044,
            segments=6,
            mat_idx=MAT_FER,
            smooth=False,
        )

    # 5. Demi-écusson central en fer froid forgé et demi-rune fendue bleu glacier (face ornée +Y, côté salle).
    if signe > 0.0:
        poly_serrure = [
            (0.018, 0.268),
            (0.155, 0.268),
            (0.225, 0.340),
            (0.225, 0.450),
            (0.155, 0.522),
            (0.018, 0.522),
        ]
    else:
        poly_serrure = [
            (-0.155, 0.268),
            (-0.018, 0.268),
            (-0.018, 0.522),
            (-0.155, 0.522),
            (-0.225, 0.450),
            (-0.225, 0.340),
        ]
    ajouter_prisme_y(bm, poly_serrure, 0.120, 0.194, MAT_FER)
    ajouter_boite(bm, signe * 0.105, 0.194, 0.395, 0.145, 0.028, 0.196, MAT_PIERRE_OMBRE)

    # Sceau runique gravé fendu (relief 24 mm devant le fond sombre, reste dans Y <= +0.240).
    for p0, p1 in (
        ((signe * 0.036, 0.468), (signe * 0.146, 0.395)),
        ((signe * 0.036, 0.322), (signe * 0.146, 0.395)),
        ((signe * 0.046, 0.358), (signe * 0.046, 0.432)),
    ):
        ajouter_barre_xz(bm, p0, p1, 0.028, 0.204, 0.232, MAT_RUNE)

    # 6. Ferrures et écharpe de renfort sur la face arrière (-Y) du vantail.
    for z_ar in (0.210, 0.580):
        ajouter_boite(bm, cx, -0.146, z_ar, 0.86, 0.044, 0.092, MAT_FER)
    ajouter_barre_xz(
        bm,
        (signe * 0.14, 0.23),
        (signe * 0.84, 0.56),
        0.072,
        -0.154,
        -0.120,
        MAT_FER,
    )

    # Battement d'étanchéité central masquant toute fente entre les deux vantaux fermés.
    if avec_battement_central:
        ajouter_boite(bm, 0.0, -0.02, cz_vantail, 0.08, 0.15, hauteur_vantail - 0.01, MAT_PIERRE_OMBRE)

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
