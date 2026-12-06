"""Générateur Blender 5.2 LTS du talisman rare de dark fantasy nordique (`amulette-a-diode`).

Talisman rare de dark fantasy nordique (« Les Refusés », champ de tertres, sans futur ni
aucune machine) construit en maillage stylisé étanche à facettes franches (~1 580 triangles,
budget classe `objet` ≤ 3 000 triangles), orienté face avant `-Y` en Blender (export Unity
`-Z` forward / `Y` up), pivot strictement posé au sol `Z = 0`, dimensions ~0,55 × 0,55 × 0,60 m :
- socle-présentoir octogonal à gradins en fer forgé sombre boulonné, à contreforts diagonaux ;
- berceau forgé incliné à 38° vers la caméra et médaillon hexagonal chanfreiné à couronne de
  six runes géométriques nordiques inventées et cinq crampons d'angle en acier froid ;
- anneau de suspension forgé facetté et courte lanière sombre repliée en arc sur le socle ;
- cristal runique facetté bleu glacier rare (RGB 0,30 / 0,62 / 1,00) serti par deux griffes
  d'acier givré clair, couronne de dix rayons forgés en acier froid et trois pierres
  triangulaires bleu glacier dans des logements d'acier givré clair.

Palette PBR Principled BSDF froide de champ de tertres (toutes teintes HSV entre 200° et 230°
en linéaire comme en sRGB), strictement sans aucun vert (réservé au danger spectral) ni rouge
ou orangé vif.
"""

from __future__ import annotations

import colorsys
import math
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector

# ------------------------------------------------------------------ Paramètres métriques
HAUTEUR_CIBLE_M = 0.60
INCLINAISON_DEG = 38.0
INCLINAISON_RAD = math.radians(INCLINAISON_DEG)
SIN_INC = math.sin(INCLINAISON_RAD)
COS_INC = math.cos(INCLINAISON_RAD)

# Centre du médaillon en coordonnées monde (soigneusement calé pour Z_max = 0,600 m).
CENTRE_MEDAILLON = Vector((0.0, -0.020, 0.336))

# Indices des matériaux dans les emplacements de l'objet unique.
MAT_FER_FORGE = 0
MAT_ACIER_FROID = 1
MAT_ACIER_GIVRE_CLAIR = 2
MAT_CRISTAL_RARE = 3
MAT_LANIERE = 4


# ------------------------------------------------------------------ Repères et maths
def med_vers_monde(u: float, v: float, w: float) -> Vector:
    """Transforme un point local du médaillon (u droite, v haut, w face avant) vers le monde."""
    return Vector((
        CENTRE_MEDAILLON.x + u,
        CENTRE_MEDAILLON.y + v * SIN_INC - w * COS_INC,
        CENTRE_MEDAILLON.z + v * COS_INC + w * SIN_INC,
    ))


def dir_med_vers_monde(du: float, dv: float, dw: float) -> Vector:
    """Transforme un vecteur directionnel du repère médaillon vers le monde."""
    return Vector((
        du,
        dv * SIN_INC - dw * COS_INC,
        dv * COS_INC + dw * SIN_INC,
    ))


def rayon_hex_pointe_haut(angle_rad: float, rayon_sommet: float) -> float:
    """Distance radiale exacte jusqu'au bord d'un hexagone pointe en haut (sommets à 30° + 60°·k)."""
    secteur = math.radians(60.0)
    demi = math.radians(30.0)
    phi = ((angle_rad + demi) % secteur) - demi
    return rayon_sommet * math.cos(demi) / math.cos(phi)


# ------------------------------------------------------------------ Matériaux PBR
def _lineaire_vers_srgb(composante: float) -> float:
    c = min(max(float(composante), 0.0), 1.0)
    if c <= 0.0031308:
        return 12.92 * c
    return 1.055 * (c ** (1.0 / 2.4)) - 0.055


def _verifier_couleur_palette(nom: str, rgb_lin: tuple[float, float, float]) -> None:
    """Refuse toute teinte dans le vert [60°, 190°] ou le rouge/orangé vif (linéaire et sRGB)."""
    for espace, rgb in (
        ("linéaire", rgb_lin),
        ("sRGB", tuple(_lineaire_vers_srgb(c) for c in rgb_lin)),
    ):
        r, g, b = (min(max(float(c), 0.0), 1.0) for c in rgb)
        h, s, v = colorsys.rgb_to_hsv(r, g, b)
        teinte = h * 360.0
        if 60.0 <= teinte <= 190.0 and s >= 0.05 and v >= 0.05:
            raise ValueError(
                f"matériau `{nom}` ({espace}) empiète sur le vert spectral : "
                f"H={teinte:.1f}°, S={s:.3f}, V={v:.3f}"
            )
        if (teinte >= 345.0 or teinte <= 47.0) and s >= 0.45 and v >= 0.25:
            raise ValueError(
                f"matériau `{nom}` ({espace}) empiète sur le rouge/orangé vif : "
                f"H={teinte:.1f}°, S={s:.3f}, V={v:.3f}"
            )


def creer_materiau_pbr(
    nom: str,
    base_rgb: tuple[float, float, float],
    metallic: float,
    roughness: float,
    *,
    emission_rgb: tuple[float, float, float] | None = None,
    emission_strength: float = 0.0,
    apercu_rgb: tuple[float, float, float] | None = None,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF autonome sans texture externe, avec teinte
    Viewport Display alignée pour le rendu aperçu Blender Workbench."""
    _verifier_couleur_palette(nom, base_rgb)
    if emission_rgb is not None and emission_strength > 0.0:
        _verifier_couleur_palette(f"{nom} (émission)", emission_rgb)
    if apercu_rgb is not None:
        _verifier_couleur_palette(f"{nom} (aperçu)", apercu_rgb)

    mat = bpy.data.materials.new(name=nom)
    if hasattr(mat, "use_nodes") and not mat.use_nodes:
        mat.use_nodes = True

    noeuds = mat.node_tree.nodes
    bsdf = next((n for n in noeuds if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        bsdf = noeuds.new(type="ShaderNodeBsdfPrincipled")

    bsdf.inputs["Base Color"].default_value = (base_rgb[0], base_rgb[1], base_rgb[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness

    cle_emission = "Emission Color" if "Emission Color" in bsdf.inputs else "Emission"
    if cle_emission in bsdf.inputs:
        if emission_rgb is not None and emission_strength > 0.0:
            bsdf.inputs[cle_emission].default_value = (
                emission_rgb[0],
                emission_rgb[1],
                emission_rgb[2],
                1.0,
            )
        else:
            bsdf.inputs[cle_emission].default_value = (0.0, 0.0, 0.0, 1.0)
    if "Emission Strength" in bsdf.inputs:
        bsdf.inputs["Emission Strength"].default_value = emission_strength if emission_rgb else 0.0

    # Propriétés Viewport Display utilisées par BLENDER_WORKBENCH pour l'aperçu PNG 3/4.
    vis = apercu_rgb if apercu_rgb is not None else base_rgb
    mat.diffuse_color = (vis[0], vis[1], vis[2], 1.0)
    mat.metallic = metallic
    mat.roughness = roughness
    return mat


def creer_palette() -> list[bpy.types.Material]:
    """Palette froide de champ de tertres (teintes bleues 205°–220°, sans aucun vert ni rouge/orangé)."""
    return [
        # 0 : Fer forgé nordique bleu-anthracite (H ≈ 217°).
        creer_materiau_pbr(
            "Amulette_FerForgeSombre",
            base_rgb=(0.075, 0.098, 0.135),
            metallic=0.85,
            roughness=0.45,
            apercu_rgb=(0.095, 0.125, 0.172),
        ),
        # 1 : Acier froid patiné gris-bleu (H ≈ 212°).
        creer_materiau_pbr(
            "Amulette_AcierFroid",
            base_rgb=(0.24, 0.31, 0.39),
            metallic=0.88,
            roughness=0.32,
            apercu_rgb=(0.33, 0.42, 0.52),
        ),
        # 2 : Acier givré clair à teinte bleue alignée sur l'Œil légendaire (H ≈ 214,5°).
        creer_materiau_pbr(
            "Amulette_AcierGivreClair",
            base_rgb=(0.500, 0.568, 0.660),
            metallic=0.82,
            roughness=0.27,
            apercu_rgb=(0.600, 0.672, 0.765),
        ),
        # 3 : Cristal runique bleu glacier rare aligné sur ReglagesDuButin (0.30, 0.62, 1.00 ; H ≈ 212,6°).
        creer_materiau_pbr(
            "Amulette_CristalDiodeRare",
            base_rgb=(0.30, 0.62, 1.00),
            metallic=0.08,
            roughness=0.14,
            emission_rgb=(0.24, 0.64, 1.00),
            emission_strength=1.45,
            apercu_rgb=(0.26, 0.68, 1.00),
        ),
        # 4 : Lanière sombre gris-ardoise mat (H ≈ 220°).
        creer_materiau_pbr(
            "Amulette_LaniereSombre",
            base_rgb=(0.065, 0.075, 0.095),
            metallic=0.04,
            roughness=0.78,
            apercu_rgb=(0.052, 0.062, 0.082),
        ),
    ]


# ------------------------------------------------------------------ Primitives BMesh étanches
def _ajouter_face(bm: bmesh.types.BMesh, sommets: list[bmesh.types.BMVert], mat_idx: int) -> None:
    face = bm.faces.new(sommets)
    face.material_index = mat_idx
    face.smooth = False


def ajouter_tube_anneaux(
    bm: bmesh.types.BMesh,
    anneaux_pts: list[list[Vector]],
    mat_idx: int,
    *,
    fermer_debut: bool = True,
    fermer_fin: bool = True,
    boucler: bool = False,
) -> None:
    """Relie une suite d'anneaux fermés de même cardinalité en un volume manifold étanche."""
    anneaux_v = [[bm.verts.new(p) for p in anneau] for anneau in anneaux_pts]
    n_anneaux = len(anneaux_v)
    n_cotes = len(anneaux_v[0])
    nb_liens = n_anneaux if boucler else n_anneaux - 1

    for idx in range(nb_liens):
        a0 = anneaux_v[idx]
        a1 = anneaux_v[(idx + 1) % n_anneaux]
        for i in range(n_cotes):
            j = (i + 1) % n_cotes
            _ajouter_face(bm, [a0[i], a0[j], a1[j], a1[i]], mat_idx)

    if not boucler and fermer_debut:
        _ajouter_face(bm, list(reversed(anneaux_v[0])), mat_idx)
    if not boucler and fermer_fin:
        _ajouter_face(bm, list(anneaux_v[-1]), mat_idx)


def ajouter_prisme_profil(
    bm: bmesh.types.BMesh,
    profil_rz: list[tuple[float, float]],
    n_cotes: int,
    angle_depart_rad: float,
    transform_fn,
    mat_idx: int,
    *,
    fermer_debut: bool = True,
    fermer_fin: bool = True,
    boucler: bool = False,
) -> None:
    """Construit un solide de révolution facetté (n_cotes) à partir d'un profil (rayon, cote)."""
    anneaux: list[list[Vector]] = []
    pas = 2.0 * math.pi / n_cotes
    for rayon, cote in profil_rz:
        anneau = []
        for k in range(n_cotes):
            a = angle_depart_rad + k * pas
            anneau.append(transform_fn(rayon * math.cos(a), rayon * math.sin(a), cote))
        anneaux.append(anneau)
    ajouter_tube_anneaux(
        bm,
        anneaux,
        mat_idx,
        fermer_debut=fermer_debut,
        fermer_fin=fermer_fin,
        boucler=boucler,
    )


def ajouter_boite_orientee(
    bm: bmesh.types.BMesh,
    centre: Vector,
    axe_x: Vector,
    axe_y: Vector,
    axe_z: Vector,
    lx: float,
    ly: float,
    lz: float,
    mat_idx: int,
) -> None:
    """Crée un pavé droit étanche (12 triangles) dans un repère orthonormé donné."""
    hx, hy, hz = lx * 0.5, ly * 0.5, lz * 0.5
    ux, uy, uz = axe_x.normalized(), axe_y.normalized(), axe_z.normalized()
    anneaux = []
    for sz in (-hz, hz):
        anneaux.append([
            centre - ux * hx - uy * hy + uz * sz,
            centre + ux * hx - uy * hy + uz * sz,
            centre + ux * hx + uy * hy + uz * sz,
            centre - ux * hx + uy * hy + uz * sz,
        ])
    ajouter_tube_anneaux(bm, anneaux, mat_idx, fermer_debut=True, fermer_fin=True)


def ajouter_ruban_chemin(
    bm: bmesh.types.BMesh,
    etapes: list[tuple[Vector, Vector]],
    largeur: float,
    epaisseur: float,
    mat_idx: int,
) -> None:
    """Extrude une section rectangulaire étanche le long d'une suite de (point, normale_guide)."""
    n_pts = len(etapes)
    hl = largeur * 0.5
    he = epaisseur * 0.5
    anneaux: list[list[Vector]] = []

    for i, (pt, norm_guide) in enumerate(etapes):
        if i == 0:
            tang = (etapes[1][0] - pt).normalized()
        elif i == n_pts - 1:
            tang = (pt - etapes[i - 1][0]).normalized()
        else:
            t_in = (pt - etapes[i - 1][0]).normalized()
            t_out = (etapes[i + 1][0] - pt).normalized()
            somme = t_in + t_out
            tang = somme.normalized() if somme.length > 1e-4 else t_out

        proj = norm_guide - tang * norm_guide.dot(tang)
        if proj.length < 1e-4:
            secours = Vector((1.0, 0.0, 0.0)) if abs(tang.x) < 0.8 else Vector((0.0, 1.0, 0.0))
            proj = secours - tang * secours.dot(tang)
        norm = proj.normalized()
        cote = norm.cross(tang).normalized()

        anneaux.append([
            pt - cote * hl - norm * he,
            pt + cote * hl - norm * he,
            pt + cote * hl + norm * he,
            pt - cote * hl + norm * he,
        ])

    ajouter_tube_anneaux(bm, anneaux, mat_idx, fermer_debut=True, fermer_fin=True)


def ajouter_polygone_extrude(
    bm: bmesh.types.BMesh,
    profil_2d: list[tuple[float, float]],
    epaisseur: float,
    transform_fn,
    mat_idx: int,
) -> None:
    """Extrude un polygone 2D convexe/simple sur [-epaisseur/2, +epaisseur/2] en un prisme étanche."""
    he = epaisseur * 0.5
    anneaux = [
        [transform_fn(px, py, -he) for (px, py) in profil_2d],
        [transform_fn(px, py, +he) for (px, py) in profil_2d],
    ]
    ajouter_tube_anneaux(bm, anneaux, mat_idx, fermer_debut=True, fermer_fin=True)


# ------------------------------------------------------------------ Construction des sous-ensembles
def construire_socle(bm: bmesh.types.BMesh) -> None:
    """Socle-présentoir octogonal en fer forgé sombre boulonné, couronne acier et 4 contreforts."""
    ident = lambda x, y, z: Vector((x, y, z))
    angle_oct = math.pi / 8.0

    # Base octogonale en fer forgé sombre posée strictement à Z = 0,000 m (largeur 0,545 m).
    ajouter_prisme_profil(
        bm,
        profil_rz=[
            (0.295, 0.000),
            (0.285, 0.042),
            (0.258, 0.068),
            (0.242, 0.072),
        ],
        n_cotes=8,
        angle_depart_rad=angle_oct,
        transform_fn=ident,
        mat_idx=MAT_FER_FORGE,
    )

    # Gradin supérieur en acier froid patiné créant un filet lumineux au sol.
    ajouter_prisme_profil(
        bm,
        profil_rz=[
            (0.214, 0.064),
            (0.206, 0.084),
            (0.194, 0.098),
        ],
        n_cotes=8,
        angle_depart_rad=angle_oct,
        transform_fn=ident,
        mat_idx=MAT_ACIER_FROID,
    )

    # Platine centrale sombre d'ancrage du berceau.
    ajouter_prisme_profil(
        bm,
        profil_rz=[
            (0.162, 0.092),
            (0.152, 0.102),
        ],
        n_cotes=8,
        angle_depart_rad=angle_oct,
        transform_fn=ident,
        mat_idx=MAT_FER_FORGE,
    )

    # 8 boulons hexagonaux en acier froid répartis aux sommets de la collerette octogonale.
    for k in range(8):
        a = angle_oct + k * (math.pi / 4.0)
        bx = 0.234 * math.cos(a)
        by = 0.234 * math.sin(a)
        ajouter_prisme_profil(
            bm,
            profil_rz=[
                (0.017, 0.064),
                (0.017, 0.085),
            ],
            n_cotes=6,
            angle_depart_rad=a,
            transform_fn=lambda x, y, z, cx=bx, cy=by: Vector((cx + x, cy + y, z)),
            mat_idx=MAT_ACIER_FROID,
        )

    # 4 contreforts forgés diagonaux agrippant les flancs à 45°, 135°, 225°, 315°.
    profil_contrefort = [
        (0.194, 0.004),
        (0.280, 0.004),
        (0.278, 0.046),
        (0.218, 0.084),
        (0.194, 0.084),
    ]
    for deg in (45.0, 135.0, 225.0, 315.0):
        a = math.radians(deg)
        ca, sa = math.cos(a), math.sin(a)
        ajouter_polygone_extrude(
            bm,
            profil_contrefort,
            epaisseur=0.034,
            transform_fn=lambda r, z, t, c=ca, s=sa: Vector((r * c - t * s, r * s + t * c, z)),
            mat_idx=MAT_FER_FORGE,
        )


def construire_berceau(bm: bmesh.types.BMesh) -> None:
    """Berceau forgé incliné à 38° soutenant le médaillon vers la caméra sans aucun flottement."""
    for signe in (-1.0, 1.0):
        # Montant arrière latéral ancré dans le socle jusqu'au dos du médaillon.
        ajouter_ruban_chemin(
            bm,
            etapes=[
                (Vector((signe * 0.122, 0.062, 0.088)), Vector((1.0, 0.0, 0.0))),
                (Vector((signe * 0.120, 0.074, 0.215)), Vector((1.0, 0.0, 0.0))),
                (med_vers_monde(signe * 0.106, 0.032, -0.036), Vector((1.0, 0.0, 0.0))),
            ],
            largeur=0.028,
            epaisseur=0.024,
            mat_idx=MAT_FER_FORGE,
        )

        # Bras avant recourbé en griffe retenant le biseau inférieur du médaillon.
        ajouter_ruban_chemin(
            bm,
            etapes=[
                (Vector((signe * 0.118, -0.058, 0.088)), Vector((1.0, 0.0, 0.0))),
                (Vector((signe * 0.117, -0.092, 0.148)), Vector((1.0, 0.0, 0.0))),
                (med_vers_monde(signe * 0.116, -0.160, -0.014), Vector((1.0, 0.0, 0.0))),
                (med_vers_monde(signe * 0.116, -0.140, 0.032), Vector((1.0, 0.0, 0.0))),
            ],
            largeur=0.024,
            epaisseur=0.022,
            mat_idx=MAT_FER_FORGE,
        )

        # Boulon-axe en acier froid au coude du berceau.
        x_a = signe * 0.102
        x_b = signe * 0.142
        ajouter_prisme_profil(
            bm,
            profil_rz=[
                (0.014, min(x_a, x_b)),
                (0.014, max(x_a, x_b)),
            ],
            n_cotes=6,
            angle_depart_rad=0.0,
            transform_fn=lambda a, b, x_pos: Vector((x_pos, 0.074 + a, 0.215 + b)),
            mat_idx=MAT_ACIER_FROID,
        )

    # Épine dorsale centrale arrière assurant l'assise triangulée du berceau.
    ajouter_ruban_chemin(
        bm,
        etapes=[
            (Vector((0.0, 0.156, 0.086)), Vector((1.0, 0.0, 0.0))),
            (Vector((0.0, 0.082, 0.215)), Vector((1.0, 0.0, 0.0))),
            (med_vers_monde(0.0, 0.015, -0.048), Vector((1.0, 0.0, 0.0))),
        ],
        largeur=0.030,
        epaisseur=0.028,
        mat_idx=MAT_FER_FORGE,
    )

    # Traverse horizontale solidarisant les deux montants et l'épine dorsale.
    ajouter_boite_orientee(
        bm,
        centre=Vector((0.0, 0.076, 0.215)),
        axe_x=Vector((1.0, 0.0, 0.0)),
        axe_y=Vector((0.0, 1.0, 0.0)),
        axe_z=Vector((0.0, 0.0, 1.0)),
        lx=0.244,
        ly=0.026,
        lz=0.024,
        mat_idx=MAT_FER_FORGE,
    )


def construire_medaillon_et_runes(bm: bmesh.types.BMesh) -> None:
    """Médaillon hexagonal épais et chanfreiné, lunette acier, 5 crampons, bosse arrière et 6 runes."""
    angle_hex = math.radians(30.0)

    # Corps principal hexagonal en fer forgé sombre avec chambre centrale creusée.
    ajouter_prisme_profil(
        bm,
        profil_rz=[
            (0.175, -0.044),
            (0.215, -0.024),
            (0.215, 0.014),
            (0.194, 0.034),
            (0.138, 0.034),
            (0.120, 0.018),
            (0.114, -0.014),
        ],
        n_cotes=6,
        angle_depart_rad=angle_hex,
        transform_fn=med_vers_monde,
        mat_idx=MAT_FER_FORGE,
    )

    # Lunette intérieure biseautée en acier froid encadrant la chambre du cristal central.
    section_lunette = [
        (0.144, 0.026),
        (0.140, 0.041),
        (0.127, 0.041),
        (0.122, 0.024),
    ]
    anneaux_lunette: list[list[Vector]] = []
    for k in range(6):
        a = angle_hex + k * math.radians(60.0)
        ca, sa = math.cos(a), math.sin(a)
        anneaux_lunette.append([med_vers_monde(r * ca, r * sa, w) for (r, w) in section_lunette])
    ajouter_tube_anneaux(bm, anneaux_lunette, MAT_ACIER_FROID, boucler=True)

    # Bosse dorsale forgée en acier froid pour une finition propre sous tous les angles.
    ajouter_prisme_profil(
        bm,
        profil_rz=[
            (0.146, -0.039),
            (0.136, -0.052),
            (0.112, -0.062),
        ],
        n_cotes=6,
        angle_depart_rad=angle_hex,
        transform_fn=med_vers_monde,
        mat_idx=MAT_ACIER_FROID,
    )

    # 5 crampons d'angle en acier froid aux sommets hors bélière (30°, 150°, 210°, 270°, 330°).
    axe_w_monde = dir_med_vers_monde(0.0, 0.0, 1.0)
    for deg in (30.0, 150.0, 210.0, 270.0, 330.0):
        a = math.radians(deg)
        axe_r = dir_med_vers_monde(math.cos(a), math.sin(a), 0.0)
        axe_t = dir_med_vers_monde(-math.sin(a), math.cos(a), 0.0)
        centre_crampon = med_vers_monde(0.212 * math.cos(a), 0.212 * math.sin(a), -0.002)
        ajouter_boite_orientee(
            bm,
            centre=centre_crampon,
            axe_x=axe_r,
            axe_y=axe_t,
            axe_z=axe_w_monde,
            lx=0.024,
            ly=0.036,
            lz=0.056,
            mat_idx=MAT_ACIER_FROID,
        )

    # Couronne runique géométrique nordique inventée en relief (6 glyphes symétriques en acier froid).
    glyphes_par_cote: list[tuple[float, list[tuple[tuple[float, float], tuple[float, float]]]]] = [
        # Droite (0°) : glyphe d'élan angulaire
        (0.0, [((-0.026, -0.009), (0.026, -0.009)), ((-0.014, 0.010), (0.022, -0.003))]),
        # Haut-droite (60°) : chevron nordique montant
        (60.0, [((-0.024, -0.008), (0.024, 0.008)), ((0.000, -0.011), (0.024, 0.008))]),
        # Haut-gauche (120°) : chevron nordique miroir
        (120.0, [((-0.024, 0.008), (0.024, -0.008)), ((-0.024, 0.008), (0.000, -0.011))]),
        # Gauche (180°) : glyphe d'élan miroir
        (180.0, [((-0.026, -0.009), (0.026, -0.009)), ((-0.022, -0.003), (0.014, 0.010))]),
        # Bas-gauche (240°) : barres runiques décalées
        (240.0, [((-0.026, -0.009), (0.010, 0.009)), ((-0.008, -0.009), (0.026, 0.009))]),
        # Bas-droite (300°) : barres runiques décalées miroir
        (300.0, [((-0.026, 0.009), (0.008, -0.009)), ((-0.010, 0.009), (0.026, -0.009))]),
    ]
    r_couronne = 0.1465
    w_milieu_rune = 0.0365
    epaisseur_w_rune = 0.014  # de w = +0,0295 (ancré) à +0,0435 (+9,5 mm en relief)
    largeur_trait = 0.009

    for deg_cote, traits in glyphes_par_cote:
        a = math.radians(deg_cote)
        ca, sa = math.cos(a), math.sin(a)
        for (t0, r0), (t1, r1) in traits:
            u0 = (r_couronne + r0) * ca - t0 * sa
            v0 = (r_couronne + r0) * sa + t0 * ca
            u1 = (r_couronne + r1) * ca - t1 * sa
            v1 = (r_couronne + r1) * sa + t1 * ca
            du, dv = u1 - u0, v1 - v0
            longueur = math.hypot(du, dv) + largeur_trait * 0.45
            axe_l = dir_med_vers_monde(du, dv, 0.0)
            axe_t = dir_med_vers_monde(-dv, du, 0.0)
            centre_trait = med_vers_monde((u0 + u1) * 0.5, (v0 + v1) * 0.5, w_milieu_rune)
            ajouter_boite_orientee(
                bm,
                centre=centre_trait,
                axe_x=axe_l,
                axe_y=axe_t,
                axe_z=axe_w_monde,
                lx=longueur,
                ly=largeur_trait,
                lz=epaisseur_w_rune,
                mat_idx=MAT_ACIER_FROID,
            )


def construire_cristal_et_rayons(bm: bmesh.types.BMesh) -> None:
    """Cristal runique facetté central, deux griffes d'acier givré clair, dix rayons forgés et trois pierres triangulaires."""
    axe_u = dir_med_vers_monde(1.0, 0.0, 0.0)
    axe_v = dir_med_vers_monde(0.0, 1.0, 0.0)
    axe_w = dir_med_vers_monde(0.0, 0.0, 1.0)
    w_centre_cristal = 0.028

    # 1. Cristal runique facetté central bleu glacier rare (8 facettes, crête médiane).
    ajouter_prisme_profil(
        bm,
        profil_rz=[
            (0.022, -0.082),
            (0.038, -0.064),
            (0.039, -0.016),
            (0.045, 0.000),
            (0.039, 0.016),
            (0.038, 0.064),
            (0.022, 0.082),
        ],
        n_cotes=8,
        angle_depart_rad=math.pi / 8.0,
        transform_fn=lambda x_r, z_r, v_pos: med_vers_monde(x_r, v_pos, w_centre_cristal + z_r),
        mat_idx=MAT_CRISTAL_RARE,
    )

    # 2. Deux griffes serties en acier givré clair tenant le cristal en haut et en bas.
    for signe in (-1.0, 1.0):
        # Culot hexagonal sertissant l'extrémité du cristal.
        v_a = signe * 0.066
        v_b = signe * 0.094
        ajouter_prisme_profil(
            bm,
            profil_rz=[
                (0.036, min(v_a, v_b)),
                (0.036, max(v_a, v_b)),
            ],
            n_cotes=6,
            angle_depart_rad=0.0,
            transform_fn=lambda x_r, z_r, v_pos: med_vers_monde(x_r, v_pos, w_centre_cristal + z_r),
            mat_idx=MAT_ACIER_GIVRE_CLAIR,
        )

        # Pont d'ancrage reliant le culot à la paroi interne du médaillon.
        ajouter_boite_orientee(
            bm,
            centre=med_vers_monde(0.0, signe * 0.107, 0.016),
            axe_x=axe_u,
            axe_y=axe_v,
            axe_z=axe_w,
            lx=0.044,
            ly=0.038,
            lz=0.064,
            mat_idx=MAT_ACIER_GIVRE_CLAIR,
        )

        # Deux griffes latérales enserrant le cristal.
        for cote_u in (-1.0, 1.0):
            ajouter_boite_orientee(
                bm,
                centre=med_vers_monde(cote_u * 0.038, signe * 0.061, 0.031),
                axe_x=axe_u,
                axe_y=axe_v,
                axe_z=axe_w,
                lx=0.012,
                ly=0.056,
                lz=0.024,
                mat_idx=MAT_ACIER_GIVRE_CLAIR,
            )

    # 3. Couronne de 10 rayons forgés en acier froid (2 éventails symétriques de 5 rayons).
    angles_rayons = (-50.0, -25.0, 0.0, 25.0, 50.0, 130.0, 155.0, 180.0, 205.0, 230.0)
    r_int = 0.052
    for deg in angles_rayons:
        a = math.radians(deg)
        ca, sa = math.cos(a), math.sin(a)
        r_ext = rayon_hex_pointe_haut(a, 0.126)
        longueur = r_ext - r_int
        r_mid = (r_int + r_ext) * 0.5
        axe_r = dir_med_vers_monde(ca, sa, 0.0)
        axe_t = dir_med_vers_monde(-sa, ca, 0.0)
        ajouter_boite_orientee(
            bm,
            centre=med_vers_monde(r_mid * ca, r_mid * sa, 0.004),
            axe_x=axe_r,
            axe_y=axe_t,
            axe_z=axe_w,
            lx=longueur,
            ly=0.0085,
            lz=0.044,
            mat_idx=MAT_ACIER_FROID,
        )

    # 4. Trois pierres triangulaires bleu glacier (sommets 30°, 150°, 270°, pointes dirigées vers le cœur).
    r_pierre = 0.169
    for deg in (30.0, 150.0, 270.0):
        a = math.radians(deg)
        cu = r_pierre * math.cos(a)
        cv = r_pierre * math.sin(a)
        angle_pointe = a + math.pi

        # Logement triangulaire en acier givré clair.
        ajouter_prisme_profil(
            bm,
            profil_rz=[
                (0.023, 0.029),
                (0.023, 0.040),
                (0.019, 0.046),
            ],
            n_cotes=3,
            angle_depart_rad=angle_pointe,
            transform_fn=lambda du, dv, w_pos, ox=cu, oy=cv: med_vers_monde(ox + du, oy + dv, w_pos),
            mat_idx=MAT_ACIER_GIVRE_CLAIR,
        )

        # Pierre triangulaire facettée bleu glacier rare saillante.
        ajouter_prisme_profil(
            bm,
            profil_rz=[
                (0.0155, 0.041),
                (0.0140, 0.050),
                (0.0055, 0.057),
            ],
            n_cotes=3,
            angle_depart_rad=angle_pointe,
            transform_fn=lambda du, dv, w_pos, ox=cu, oy=cv: med_vers_monde(ox + du, oy + dv, w_pos),
            mat_idx=MAT_CRISTAL_RARE,
        )


def construire_anneau_et_laniere(bm: bmesh.types.BMesh) -> None:
    """Chape forgée, axe d'acier givré clair, anneau de suspension facetté et lanière sombre repliée."""
    axe_u = dir_med_vers_monde(1.0, 0.0, 0.0)
    axe_v = dir_med_vers_monde(0.0, 1.0, 0.0)
    axe_w = dir_med_vers_monde(0.0, 0.0, 1.0)

    # Chape de suspension en fer forgé sombre enserrant le sommet supérieur du médaillon.
    profil_chape = [
        (-0.036, 0.186),
        (0.036, 0.186),
        (0.027, 0.242),
        (-0.027, 0.242),
    ]
    ajouter_polygone_extrude(
        bm,
        profil_chape,
        epaisseur=0.068,
        transform_fn=lambda u, v, w: med_vers_monde(u, v, -0.004 + w),
        mat_idx=MAT_FER_FORGE,
    )

    # Axe transversal en acier givré clair verrouillant la chape.
    ajouter_prisme_profil(
        bm,
        profil_rz=[
            (0.011, -0.044),
            (0.011, 0.044),
        ],
        n_cotes=6,
        angle_depart_rad=0.0,
        transform_fn=lambda dv, dw, u_pos: med_vers_monde(u_pos, 0.224 + dv, -0.004 + dw),
        mat_idx=MAT_ACIER_GIVRE_CLAIR,
    )

    # Anneau de suspension forgé facetté (10 segments × section losange chanfreinée).
    r_majeur = 0.045
    r_sec_r = 0.011
    r_sec_w = 0.011
    v_anneau = 0.274
    w_anneau = -0.004
    anneaux_tore: list[list[Vector]] = []
    for k in range(10):
        a = k * (2.0 * math.pi / 10.0)
        ca, sa = math.cos(a), math.sin(a)
        anneaux_tore.append([
            med_vers_monde((r_majeur + r_sec_r) * ca, v_anneau + (r_majeur + r_sec_r) * sa, w_anneau),
            med_vers_monde(r_majeur * ca, v_anneau + r_majeur * sa, w_anneau + r_sec_w),
            med_vers_monde((r_majeur - r_sec_r) * ca, v_anneau + (r_majeur - r_sec_r) * sa, w_anneau),
            med_vers_monde(r_majeur * ca, v_anneau + r_majeur * sa, w_anneau - r_sec_w),
        ])
    ajouter_tube_anneaux(bm, anneaux_tore, MAT_ACIER_FROID, boucler=True)

    # Bague de serrage en acier froid liant la lanière à l'anneau.
    ajouter_boite_orientee(
        bm,
        centre=med_vers_monde(0.0, 0.304, -0.012),
        axe_x=axe_u,
        axe_y=axe_v,
        axe_z=axe_w,
        lx=0.050,
        ly=0.020,
        lz=0.024,
        mat_idx=MAT_ACIER_FROID,
    )

    # Brin droit de la lanière sombre : passe dans l'anneau puis se replie à plat devant à droite du socle.
    etapes_droite = [
        (med_vers_monde(0.022, 0.294, -0.012), Vector((0.45, -0.30, 0.84))),
        (Vector((0.095, 0.175, 0.510)), Vector((0.45, -0.30, 0.84))),
        (Vector((0.166, 0.150, 0.405)), Vector((0.75, -0.45, 0.48))),
        (Vector((0.194, 0.095, 0.275)), Vector((0.45, -0.85, 0.25))),
        (Vector((0.184, 0.032, 0.155)), Vector((0.15, -0.88, 0.45))),
        (Vector((0.166, -0.010, 0.103)), Vector((0.05, -0.55, 0.83))),
        (Vector((0.156, -0.078, 0.103)), Vector((0.0, 0.0, 1.0))),
        (Vector((0.108, -0.130, 0.103)), Vector((0.0, 0.0, 1.0))),
        (Vector((0.038, -0.156, 0.103)), Vector((0.0, 0.0, 1.0))),
    ]
    ajouter_ruban_chemin(bm, etapes_droite, largeur=0.032, epaisseur=0.012, mat_idx=MAT_LANIERE)

    # Brin gauche de la lanière sombre : équilibre la silhouette à plat sur le flanc gauche du socle.
    etapes_gauche = [
        (med_vers_monde(-0.022, 0.294, -0.012), Vector((-0.45, -0.30, 0.84))),
        (Vector((-0.095, 0.175, 0.510)), Vector((-0.45, -0.30, 0.84))),
        (Vector((-0.166, 0.145, 0.395)), Vector((-0.75, -0.45, 0.48))),
        (Vector((-0.192, 0.088, 0.260)), Vector((-0.45, -0.85, 0.25))),
        (Vector((-0.178, 0.028, 0.145)), Vector((-0.15, -0.88, 0.45))),
        (Vector((-0.162, -0.024, 0.103)), Vector((-0.05, -0.55, 0.83))),
        (Vector((-0.132, -0.098, 0.103)), Vector((0.0, 0.0, 1.0))),
    ]
    ajouter_ruban_chemin(bm, etapes_gauche, largeur=0.032, epaisseur=0.012, mat_idx=MAT_LANIERE)

    # Embouts métalliques en acier froid sertissant les extrémités des deux brins.
    dir_fin_droite = (etapes_droite[-1][0] - etapes_droite[-2][0]).normalized()
    ajouter_boite_orientee(
        bm,
        centre=etapes_droite[-1][0] + dir_fin_droite * 0.008,
        axe_x=dir_fin_droite,
        axe_y=Vector((0.0, 0.0, 1.0)).cross(dir_fin_droite),
        axe_z=Vector((0.0, 0.0, 1.0)),
        lx=0.024,
        ly=0.036,
        lz=0.016,
        mat_idx=MAT_ACIER_FROID,
    )

    dir_fin_gauche = (etapes_gauche[-1][0] - etapes_gauche[-2][0]).normalized()
    ajouter_boite_orientee(
        bm,
        centre=etapes_gauche[-1][0] + dir_fin_gauche * 0.008,
        axe_x=dir_fin_gauche,
        axe_y=Vector((0.0, 0.0, 1.0)).cross(dir_fin_gauche),
        axe_z=Vector((0.0, 0.0, 1.0)),
        lx=0.024,
        ly=0.036,
        lz=0.016,
        mat_idx=MAT_ACIER_FROID,
    )


def nettoyer_materiaux_obsoletes() -> None:
    """Retire les anciens fichiers de matière orpheline dans le dossier de sortie de cet asset."""
    chemin_script = Path(__file__).resolve()
    if len(chemin_script.parents) < 4:
        return
    dossier_mat = (
        chemin_script.parents[3]
        / "unity"
        / "Assets"
        / "Larsen"
        / "Assets"
        / "3d"
        / "amulette-a-diode"
        / "Materiaux"
    )
    if not dossier_mat.is_dir():
        return
    for nom in ("Amulette_PatineVertDeGris.mat", "Amulette_PatineVertDeGris.mat.meta"):
        cible = dossier_mat / nom
        if cible.is_file():
            cible.unlink()


def configurer_apercu_workbench(scene: bpy.types.Scene) -> None:
    """Améliore la lisibilité de l'aperçu Workbench (couleurs matières, cavités et ombres)."""
    display = getattr(scene, "display", None)
    shading = getattr(display, "shading", None) if display is not None else None
    if shading is not None:
        if hasattr(shading, "color_type"):
            shading.color_type = "MATERIAL"
        if hasattr(shading, "show_cavity"):
            shading.show_cavity = True
        if hasattr(shading, "cavity_type"):
            shading.cavity_type = "BOTH"
        if hasattr(shading, "cavity_ridge_factor"):
            shading.cavity_ridge_factor = 1.15
        if hasattr(shading, "cavity_valley_factor"):
            shading.cavity_valley_factor = 1.15
        if hasattr(shading, "show_shadows"):
            shading.show_shadows = True


def construire_amulette() -> bpy.types.Object:
    """Assemble le maillage complet « AmuletteADiode » dans la scène active."""
    nettoyer_materiaux_obsoletes()

    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    bm = bmesh.new()
    construire_socle(bm)
    construire_berceau(bm)
    construire_medaillon_et_runes(bm)
    construire_cristal_et_rayons(bm)
    construire_anneau_et_laniere(bm)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new("AmuletteADiode_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    objet = bpy.data.objects.new("AmuletteADiode", mesh)
    scene.collection.objects.link(objet)

    for mat in creer_palette():
        mesh.materials.append(mat)

    configurer_apercu_workbench(scene)
    return objet


if __name__ == "__main__":
    construire_amulette()
