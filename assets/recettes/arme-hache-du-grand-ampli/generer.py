"""Génération procédurale Blender 5.2 LTS de la grande hache de guerre nordique légendaire.

Exécuté sans écran par `outils/assets/blender_pipeline.py` :
- Univers dark fantasy nordique (« Les Refusés ») : hache à deux mains entièrement
  forgée (douille massive à biseaux francs, grand fer barbu asymétrique en +X,
  contre-lame ailée en -X, pointe sommitale forgée, manche en frêne sombre gainé de
  lanières de cuir, cerclé de bagues et d'attelles de fer, pommeau de fer forgé).
- Échelle métrique exacte (1 unité = 1 m) : hauteur 1,55 m (Z ∈ [0 ; 1,55]),
  largeur de tête 0,70 m (X ∈ [-0,325 ; +0,375]), épaisseur 0,20 m (Y ∈ [-0,098 ; +0,098]).
- Pommeau de fer forgé posé sur Z = 0, face principale orientée -Y.
- Maillage fermé stylisé (~2 400 triangles, budget classe `arme` ≤ 3 500 triangles),
  sans collider ni caméra ni lumière.
- Matériaux Principled BSDF autonomes (convertis en URP Lit par `IntegrationStudio`) :
  acier givré, fer forgé froid, frêne sombre, cuir sombre, runes bleu glacier et
  accent violet légendaire retenu — sans vert ni rouge/orangé vif.
"""

from __future__ import annotations

import math

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector


# ----------------------------------------------------------------- matériaux PBR
def creer_materiau(
    nom: str,
    base_rgb: tuple[float, float, float],
    metallic: float,
    roughness: float,
    *,
    emission_rgb: tuple[float, float, float] | None = None,
    emission_strength: float = 0.0,
    workbench_rgb: tuple[float, float, float] | None = None,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF autonome et règle sa teinte Workbench."""
    mat = bpy.data.materials.new(name=nom)
    if mat.node_tree is None:
        mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    bsdf = next((n for n in nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        nodes.clear()
        bsdf = nodes.new(type="ShaderNodeBsdfPrincipled")
        out = nodes.new(type="ShaderNodeOutputMaterial")
        links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    bsdf.inputs["Base Color"].default_value = (base_rgb[0], base_rgb[1], base_rgb[2], 1.0)
    bsdf.inputs["Metallic"].default_value = float(metallic)
    bsdf.inputs["Roughness"].default_value = float(roughness)

    if "Emission Color" in bsdf.inputs:
        em_socket = bsdf.inputs["Emission Color"]
    elif "Emission" in bsdf.inputs:
        em_socket = bsdf.inputs["Emission"]
    else:
        em_socket = None

    if emission_rgb is not None and emission_strength > 0.0:
        if em_socket is not None:
            em_socket.default_value = (emission_rgb[0], emission_rgb[1], emission_rgb[2], 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = float(emission_strength)
    else:
        if em_socket is not None:
            em_socket.default_value = (0.0, 0.0, 0.0, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0

    # Couleur utilisée par BLENDER_WORKBENCH lors du rendu aperçu 3/4.
    wb = workbench_rgb if workbench_rgb is not None else base_rgb
    mat.diffuse_color = (wb[0], wb[1], wb[2], 1.0)
    mat.metallic = float(metallic)
    mat.roughness = float(roughness)
    return mat


def creer_palette() -> tuple[list[bpy.types.Material], dict[str, int]]:
    """Palette froide de dark fantasy nordique : aucun vert, aucun rouge ni orangé vif."""
    defs = [
        # Acier givré froid : tranchants biseautés, pointe sommitale, rivets et arêtes (H ~ 214°).
        (
            "acier",
            creer_materiau(
                "Mat_Hache_AcierGivre",
                base_rgb=(0.460, 0.530, 0.620),
                metallic=0.78,
                roughness=0.28,
                workbench_rgb=(0.540, 0.610, 0.700),
            ),
        ),
        # Fer forgé froid : joues massives, douille biseautée, bagues, attelles et pommeau (H ~ 217°, S < 0,30).
        (
            "fer",
            creer_materiau(
                "Mat_Hache_FerForge",
                base_rgb=(0.220, 0.250, 0.300),
                metallic=0.68,
                roughness=0.46,
                workbench_rgb=(0.260, 0.300, 0.360),
            ),
        ),
        # Frêne sombre vieilli du manche : neutre très désaturé (S linéaire 0,11, S sRGB 0,05).
        (
            "bois",
            creer_materiau(
                "Mat_Hache_BoisDeFrene",
                base_rgb=(0.175, 0.165, 0.155),
                metallic=0.00,
                roughness=0.84,
                workbench_rgb=(0.240, 0.220, 0.200),
            ),
        ),
        # Cuir sombre nordique des lanières de prise (froid désaturé, H ~ 220°).
        (
            "cuir",
            creer_materiau(
                "Mat_Hache_CuirSombre",
                base_rgb=(0.095, 0.105, 0.125),
                metallic=0.04,
                roughness=0.82,
                workbench_rgb=(0.130, 0.145, 0.170),
            ),
        ),
        # Runes gravées et liserés de gorge en bleu glacier froid (H ~ 203°, hors vert et hors danger).
        (
            "glacier",
            creer_materiau(
                "Mat_Hache_RunesGlacier",
                base_rgb=(0.360, 0.740, 0.980),
                metallic=0.10,
                roughness=0.24,
                emission_rgb=(0.380, 0.780, 1.000),
                emission_strength=1.25,
                workbench_rgb=(0.420, 0.800, 1.000),
            ),
        ),
        # Accent violet légendaire retenu pour le sceau de douille et les pierres runiques (H ~ 252°).
        (
            "legendaire",
            creer_materiau(
                "Mat_Hache_AccentLegendaire",
                base_rgb=(0.342, 0.210, 0.880),
                metallic=0.12,
                roughness=0.24,
                emission_rgb=(0.342, 0.210, 0.880),
                emission_strength=1.15,
                workbench_rgb=(0.560, 0.420, 0.940),
            ),
        ),
    ]
    mats = [m for _, m in defs]
    indices = {cle: idx for idx, (cle, _) in enumerate(defs)}
    return mats, indices


# ----------------------------------------------------------- primitives bmesh pures
def fusionner_solide(dest: bmesh.types.BMesh, src: bmesh.types.BMesh) -> None:
    """Recalcule les normales vers l'extérieur d'un solide fermé puis le fusionne dans `dest`."""
    bmesh.ops.recalc_face_normals(src, faces=list(src.faces))
    src.verts.ensure_lookup_table()
    src.verts.index_update()
    carte = [dest.verts.new(v.co) for v in src.verts]
    for f in src.faces:
        nf = dest.faces.new([carte[v.index] for v in f.verts])
        nf.material_index = f.material_index
        nf.smooth = f.smooth
    src.free()


def anneau_polygone_xy(
    z: float,
    rx: float,
    ry: float,
    segments: int = 8,
    *,
    decalage_angle: float | None = None,
    centre_xy: tuple[float, float] = (0.0, 0.0),
    rot_y: float = 0.0,
) -> list[Vector]:
    """Produit un anneau polygonal horizontal (octogonal à pans plats par défaut)."""
    if decalage_angle is None:
        decalage_angle = math.pi / segments
    facteur = 1.0 / math.cos(math.pi / segments) if segments == 8 else 1.0
    cx, cy = centre_xy
    cos_r = math.cos(rot_y)
    sin_r = math.sin(rot_y)
    pts: list[Vector] = []
    for k in range(segments):
        ang = decalage_angle + 2.0 * math.pi * k / segments
        lx = rx * math.cos(ang) * facteur
        ly = ry * math.sin(ang) * facteur
        wx = cx + lx * cos_r
        wz = z - lx * sin_r
        pts.append(Vector((wx, cy + ly, wz)))
    return pts


def anneau_octogone_xz(
    y: float,
    rx: float,
    rz: float,
    centre_xz: tuple[float, float] = (0.0, 1.210),
) -> list[Vector]:
    """Produit un anneau octogonal dans le plan XZ à pans horizontaux/verticaux francs."""
    cx, cz = centre_xz
    facteur = 1.0 / math.cos(math.pi / 8.0)
    pts: list[Vector] = []
    for k in range(8):
        ang = (2 * k + 1) * math.pi / 8.0
        pts.append(Vector((cx + rx * math.cos(ang) * facteur, y, cz + rz * math.sin(ang) * facteur)))
    return pts


def ajouter_loft_ferme(
    dest: bmesh.types.BMesh,
    anneaux: list[list[Vector]],
    mat_defaut: int,
    *,
    mat_par_bande: list[int] | None = None,
    mat_cap_bas: int | None = None,
    mat_cap_haut: int | None = None,
    smooth_cotes: bool = False,
) -> None:
    """Relie des anneaux successifs en solide fermé étanche avec chapeaux plans."""
    src = bmesh.new()
    n = len(anneaux[0])
    couches = [[src.verts.new(p) for p in ring] for ring in anneaux]

    for i in range(len(couches) - 1):
        mat_b = mat_par_bande[i] if mat_par_bande is not None else mat_defaut
        r0, r1 = couches[i], couches[i + 1]
        for k in range(n):
            kn = (k + 1) % n
            f = src.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_b
            f.smooth = smooth_cotes

    f_bas = src.faces.new(list(reversed(couches[0])))
    f_bas.material_index = mat_cap_bas if mat_cap_bas is not None else mat_defaut
    f_bas.smooth = False

    f_haut = src.faces.new(couches[-1])
    f_haut.material_index = mat_cap_haut if mat_cap_haut is not None else mat_defaut
    f_haut.smooth = False

    fusionner_solide(dest, src)


def ajouter_boite(
    dest: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    taille: tuple[float, float, float],
    mat_idx: int,
    *,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    echelle_haut: tuple[float, float] = (1.0, 1.0),
) -> None:
    """Construit un prisme trapézoïdal ou parallélépipède fermé, orientable."""
    hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
    sx, sy = echelle_haut
    locaux = [
        Vector((-hx, -hy, -hz)),
        Vector((+hx, -hy, -hz)),
        Vector((+hx, +hy, -hz)),
        Vector((-hx, +hy, -hz)),
        Vector((-hx * sx, -hy * sy, +hz)),
        Vector((+hx * sx, -hy * sy, +hz)),
        Vector((+hx * sx, +hy * sy, +hz)),
        Vector((-hx * sx, +hy * sy, +hz)),
    ]
    mat_t = Matrix.Translation(Vector(centre)) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
    pts = [mat_t @ p for p in locaux]
    ajouter_loft_ferme(dest, [pts[:4], pts[4:]], mat_idx, smooth_cotes=False)


def ajouter_losange_xz(
    dest: bmesh.types.BMesh,
    centre_xz: tuple[float, float],
    rx: float,
    rz: float,
    y0: float,
    y1: float,
    mat_idx: int,
) -> None:
    """Construit une pierre ou marque runique en losange facetté extrudée entre y0 et y1."""
    cx, cz = centre_xz
    y_min, y_max = (y0, y1) if y0 < y1 else (y1, y0)
    r0 = [
        Vector((cx, y_min, cz - rz)),
        Vector((cx + rx, y_min, cz)),
        Vector((cx, y_min, cz + rz)),
        Vector((cx - rx, y_min, cz)),
    ]
    r1 = [
        Vector((cx, y_max, cz - rz)),
        Vector((cx + rx, y_max, cz)),
        Vector((cx, y_max, cz + rz)),
        Vector((cx - rx, y_max, cz)),
    ]
    ajouter_loft_ferme(dest, [r0, r1], mat_idx)


def ajouter_trait_plan_xz(
    dest: bmesh.types.BMesh,
    p0: tuple[float, float],
    p1: tuple[float, float],
    largeur: float,
    y0: float,
    y1: float,
    mat_idx: int,
) -> None:
    """Extrude un trait runique géométrique en relief dans le plan XZ entre y0 et y1."""
    dx = p1[0] - p0[0]
    dz = p1[1] - p0[1]
    longueur = math.hypot(dx, dz)
    if longueur < 1e-5:
        return
    px = (-dz / longueur) * (largeur * 0.5)
    pz = (dx / longueur) * (largeur * 0.5)
    y_min, y_max = (y0, y1) if y0 < y1 else (y1, y0)
    coins = [
        (p0[0] - px, p0[1] - pz),
        (p1[0] - px, p1[1] - pz),
        (p1[0] + px, p1[1] + pz),
        (p0[0] + px, p0[1] + pz),
    ]
    r0 = [Vector((cx, y_min, cz)) for cx, cz in coins]
    r1 = [Vector((cx, y_max, cz)) for cx, cz in coins]
    ajouter_loft_ferme(dest, [r0, r1], mat_idx)


# --------------------------------------------------- zones anatomiques de la hache
def construire_pommeau_forge(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Lourd pommeau nordique en fer forgé biseauté, posé exactement sur Z = 0,000."""
    # Profil vertical : pointe de talon forgée, corps octogonal biseauté, collerette rivetée.
    profil = [
        (0.000, 0.008, 0.008),
        (0.032, 0.030, 0.026),
        (0.068, 0.056, 0.044),
        (0.104, 0.052, 0.040),
        (0.132, 0.032, 0.027),
        (0.160, 0.040, 0.034),
        (0.185, 0.031, 0.026),
    ]
    anneaux = [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil]
    bandes = [
        idx["acier"],  # pointe biseautée du talon
        idx["fer"],    # panse inférieure forgée
        idx["acier"],  # chanfrein supérieur en acier givré
        idx["fer"],    # gorge du pommeau
        idx["fer"],    # bague de sertissage inférieure
        idx["acier"],  # collerette chanfreinée vers le manche
    ]
    ajouter_loft_ferme(
        bm,
        anneaux,
        idx["fer"],
        mat_par_bande=bandes,
        mat_cap_bas=idx["acier"],
        mat_cap_haut=idx["fer"],
    )

    # Deux ailettes latérales forgées donnant du poids à la silhouette du pommeau.
    for sx in (-1.0, 1.0):
        ajouter_boite(
            bm,
            (sx * 0.052, 0.0, 0.078),
            (0.020, 0.028, 0.052),
            idx["fer"],
            rot_euler=(0.0, -sx * math.radians(14.0), 0.0),
            echelle_haut=(0.70, 0.78),
        )

    # Pierre runique légendaire sertie sur les faces avant (-Y) et arrière (+Y) du pommeau.
    for sy in (-1.0, 1.0):
        y_base = sy * 0.038
        y_cadre = sy * 0.048
        y_pierre = sy * 0.052
        ajouter_losange_xz(bm, (0.0, 0.076), 0.022, 0.030, y_base, y_cadre, idx["acier"])
        ajouter_losange_xz(bm, (0.0, 0.076), 0.014, 0.020, y_cadre - sy * 0.002, y_pierre, idx["legendaire"])

    # Quatre rivets forgés fixant la collerette sur le manche en bois.
    for ang_deg in (45.0, 135.0, 225.0, 315.0):
        ang = math.radians(ang_deg)
        ajouter_boite(
            bm,
            (math.cos(ang) * 0.038, math.sin(ang) * 0.032, 0.148),
            (0.010, 0.010, 0.012),
            idx["acier"],
            rot_euler=(0.0, 0.0, ang),
        )


def construire_manche_forge(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Manche octogonal en frêne sombre gainé de lanières de cuir, cerclé de fer et d'attelles."""
    # 1. Âme octogonale en frêne sombre vieilli (Z = 0,175 à Z = 1,075, engagée dans la douille).
    profil_manche = [
        (0.175, 0.026, 0.022),
        (0.420, 0.028, 0.024),
        (0.660, 0.030, 0.025),
        (0.890, 0.033, 0.028),
        (1.075, 0.037, 0.030),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_manche],
        idx["bois"],
    )

    # 2. Lourd cerclage médian en fer forgé séparant les deux prises de main (avec rivets).
    profil_bague = [
        (0.540, 0.034, 0.029),
        (0.556, 0.043, 0.036),
        (0.580, 0.044, 0.037),
        (0.604, 0.043, 0.036),
        (0.620, 0.035, 0.030),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_bague],
        idx["fer"],
        mat_par_bande=[idx["acier"], idx["fer"], idx["fer"], idx["acier"]],
    )
    for ang_deg in (0.0, 90.0, 180.0, 270.0):
        ang = math.radians(ang_deg)
        ajouter_boite(
            bm,
            (math.cos(ang) * 0.044, math.sin(ang) * 0.037, 0.580),
            (0.011, 0.011, 0.014),
            idx["acier"],
            rot_euler=(0.0, 0.0, ang),
        )

    # 3. Quatre bagues de fer forgé enserrant les extrémités des deux gaines de cuir.
    for z_b, rx_b, ry_b in (
        (0.205, 0.035, 0.030),
        (0.525, 0.037, 0.032),
        (0.635, 0.038, 0.032),
        (0.888, 0.041, 0.035),
    ):
        anneaux_b = [
            anneau_polygone_xy(z_b - 0.011, rx_b, ry_b, 8),
            anneau_polygone_xy(z_b + 0.011, rx_b, ry_b, 8),
        ]
        ajouter_loft_ferme(bm, anneaux_b, idx["fer"])

    # 4. Lanières de cuir sombre enroulées en double prise (5 bandes basses + 4 bandes hautes).
    prises = [
        (0.248, 0.033, 0.028, +0.13),
        (0.306, 0.034, 0.029, -0.13),
        (0.364, 0.034, 0.029, +0.13),
        (0.422, 0.035, 0.030, -0.13),
        (0.480, 0.035, 0.030, +0.13),
        (0.674, 0.036, 0.031, -0.13),
        (0.732, 0.037, 0.031, +0.13),
        (0.790, 0.038, 0.032, -0.13),
        (0.848, 0.039, 0.033, +0.13),
    ]
    for zc, rx, ry, inclinaison in prises:
        h = 0.023
        anneaux = [
            anneau_polygone_xy(zc - h, rx, ry, 8, rot_y=inclinaison),
            anneau_polygone_xy(zc + h, rx, ry, 8, rot_y=inclinaison),
        ]
        ajouter_loft_ferme(bm, anneaux, idx["cuir"])

    # 5. Collerette forgée de gorge évasée vers la douille massive.
    profil_gorge = [
        (0.900, 0.039, 0.033),
        (0.935, 0.050, 0.042),
        (0.975, 0.064, 0.050),
        (1.015, 0.076, 0.056),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_gorge],
        idx["fer"],
        mat_par_bande=[idx["acier"], idx["fer"], idx["fer"]],
    )

    # 6. Deux longues attelles de renfort en fer forgé rivetées sur les faces -Y et +Y de la gorge.
    for sy in (-1.0, 1.0):
        # Profil en 3 sections épousant l'évasement du manche vers la douille.
        stations_attelle = [
            (0.780, 0.011, 0.028, 0.041),
            (0.905, 0.013, 0.033, 0.047),
            (1.028, 0.015, 0.046, 0.061),
        ]
        anneaux_att = []
        for z_a, hx_a, y_int, y_ext in stations_attelle:
            anneaux_att.append(
                [
                    Vector((-hx_a, sy * y_int, z_a)),
                    Vector((+hx_a, sy * y_int, z_a)),
                    Vector((+hx_a * 0.85, sy * y_ext, z_a)),
                    Vector((-hx_a * 0.85, sy * y_ext, z_a)),
                ]
            )
        ajouter_loft_ferme(bm, anneaux_att, idx["fer"])

        # Trois rivets forgés par attelle.
        for z_r, y_r in ((0.818, 0.044), (0.885, 0.048), (0.960, 0.056)):
            ajouter_boite(bm, (0.0, sy * y_r, z_r), (0.014, 0.010, 0.014), idx["acier"])


def construire_douille_forgee(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Douille massive forgée à biseaux francs, écusson runique et pointe sommitale (Z = 1,550)."""
    # 1. Corps massif de la douille forgée (X ∈ [-0,114 ; +0,114], Y ∈ [-0,078 ; +0,078], Z ∈ [0,995 ; 1,430]).
    profil_douille = [
        (0.995, 0.076, 0.056),
        (1.070, 0.104, 0.072),
        (1.210, 0.114, 0.078),
        (1.350, 0.104, 0.072),
        (1.430, 0.076, 0.058),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_douille],
        idx["fer"],
        mat_par_bande=[idx["acier"], idx["fer"], idx["fer"], idx["acier"]],
        mat_cap_haut=idx["fer"],
    )

    # 2. Quatre nervures d'angle verticales en acier givré sur les biseaux de la douille.
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            ajouter_boite(
                bm,
                (sx * 0.078, sy * 0.054, 1.210),
                (0.024, 0.024, 0.230),
                idx["acier"],
                rot_euler=(0.0, 0.0, sx * sy * math.radians(-34.0)),
                echelle_haut=(0.88, 0.88),
            )

    # 3. Deux brides forgées supérieure et inférieure enserrant les talons des deux lames, avec rivets.
    for z_br, rx_br, ry_br in ((1.052, 0.110, 0.076), (1.368, 0.110, 0.076)):
        anneaux_br = [
            anneau_polygone_xy(z_br - 0.018, rx_br, ry_br, 8),
            anneau_polygone_xy(z_br + 0.018, rx_br, ry_br, 8),
        ]
        ajouter_loft_ferme(bm, anneaux_br, idx["fer"])
        for sx in (-1.0, 1.0):
            for sy in (-1.0, 1.0):
                ajouter_boite(
                    bm,
                    (sx * 0.064, sy * 0.079, z_br),
                    (0.016, 0.012, 0.016),
                    idx["acier"],
                )

    # 4. Écusson runique forgé sur les deux faces de la douille (face principale -Y et face +Y).
    centre_xz = (0.0, 1.210)
    for sy in (-1.0, 1.0):
        anneaux_ecusson = [
            anneau_octogone_xz(sy * 0.066, 0.070, 0.110, centre_xz),
            anneau_octogone_xz(sy * 0.086, 0.064, 0.100, centre_xz),
            anneau_octogone_xz(sy * 0.092, 0.050, 0.080, centre_xz),
        ]
        ajouter_loft_ferme(
            bm,
            anneaux_ecusson,
            idx["fer"],
            mat_par_bande=[idx["fer"], idx["acier"]],
            mat_cap_haut=idx["fer"],
        )

        # Sceau runique gravé en relief (Y max = ±0,098) : chevrons bleu glacier et pierre violette retenue.
        y_in = sy * 0.089
        y_out = sy * 0.097
        for p0, p1 in (
            ((-0.036, 1.262), (0.000, 1.228)),
            ((+0.036, 1.262), (0.000, 1.228)),
            ((-0.036, 1.158), (0.000, 1.192)),
            ((+0.036, 1.158), (0.000, 1.192)),
        ):
            ajouter_trait_plan_xz(bm, p0, p1, 0.011, y_in, y_out, idx["glacier"])
        ajouter_losange_xz(bm, centre_xz, 0.020, 0.028, sy * 0.089, sy * 0.098, idx["legendaire"])

    # 5. Couronne forgée et pointe sommitale en losange d'acier givré (culminant à Z = 1,550 exact).
    profil_col_haut = [
        (1.422, 0.064, 0.048),
        (1.440, 0.050, 0.038),
        (1.450, 0.046, 0.035),
        (1.460, 0.036, 0.028),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_col_haut],
        idx["fer"],
        mat_par_bande=[idx["fer"], idx["glacier"], idx["acier"]],
    )
    # Pointe d'estoc forgée à quatre pans francs (arêtes alignées sur ±X et ±Y, sommet Z = 1,5500).
    profil_pointe = [
        (1.452, 0.030, 0.022),
        (1.496, 0.022, 0.016),
        (1.550, 0.004, 0.004),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 4, decalage_angle=0.0) for z, rx, ry in profil_pointe],
        idx["acier"],
    )
    # Deux courts éperons d'épaule forgés encadrant la pointe sommitale.
    for sx in (-1.0, 1.0):
        ajouter_boite(
            bm,
            (sx * 0.058, 0.0, 1.448),
            (0.020, 0.044, 0.068),
            idx["fer"],
            rot_euler=(0.0, sx * math.radians(20.0), 0.0),
            echelle_haut=(0.35, 0.48),
        )


# ------------------------------------------- lames asymétriques, gorges et runes
def ajouter_lame_sculptee(
    dest: bmesh.types.BMesh,
    stations: list[tuple[float, float, float, float, float, float, float, float, float]],
    mat_corps: int,
    mat_tranchant: int,
) -> None:
    """Construit une lame fermée à double biseau franc à partir de stations (in, sh, ed).

    Chaque station vaut `(x_in, z_in, ep_in, x_sh, z_sh, ep_sh, x_ed, z_ed, ep_ed)`.
    Le corps (joue forgée) prend `mat_corps` et le biseau tranchant prend `mat_tranchant`.
    """
    src = bmesh.new()
    couches = []
    for x_in, z_in, ep_in, x_sh, z_sh, ep_sh, x_ed, z_ed, ep_ed in stations:
        couches.append(
            (
                src.verts.new((x_in, -ep_in, z_in)),
                src.verts.new((x_sh, -ep_sh, z_sh)),
                src.verts.new((x_ed, -ep_ed, z_ed)),
                src.verts.new((x_ed, +ep_ed, z_ed)),
                src.verts.new((x_sh, +ep_sh, z_sh)),
                src.verts.new((x_in, +ep_in, z_in)),
            )
        )

    for k in range(len(couches) - 1):
        a = couches[k]
        b = couches[k + 1]
        bandes = (
            ((a[0], a[1], b[1], b[0]), mat_corps),      # joue avant (-Y)
            ((a[1], a[2], b[2], b[1]), mat_tranchant),  # biseau tranchant avant
            ((a[2], a[3], b[3], b[2]), mat_tranchant),  # fil du tranchant
            ((a[3], a[4], b[4], b[3]), mat_tranchant),  # biseau tranchant arrière
            ((a[4], a[5], b[5], b[4]), mat_corps),      # joue arrière (+Y)
            ((a[5], a[0], b[0], b[5]), mat_corps),      # talon ancré dans la douille
        )
        for quad, m in bandes:
            f = src.faces.new(quad)
            f.material_index = m
            f.smooth = False

    # Fermetures supérieure (k = 0) et inférieure (k = -1), scindées sur la ligne de biseau.
    haut = couches[0]
    for quad, m in (
        ((haut[0], haut[5], haut[4], haut[1]), mat_corps),
        ((haut[1], haut[4], haut[3], haut[2]), mat_tranchant),
    ):
        f = src.faces.new(quad)
        f.material_index = m
        f.smooth = False

    bas = couches[-1]
    for quad, m in (
        ((bas[0], bas[1], bas[4], bas[5]), mat_corps),
        ((bas[1], bas[2], bas[3], bas[4]), mat_tranchant),
    ):
        f = src.faces.new(quad)
        f.material_index = m
        f.smooth = False

    fusionner_solide(dest, src)


def epaisseur_joue(
    x: float,
    z: float,
    stations: list[tuple[float, float, float, float, float, float, float, float, float]],
) -> float:
    """Interpole la demi-épaisseur Y exacte de la joue de lame au point (x, z)."""
    n = len(stations)
    z_top = 0.5 * (stations[0][1] + stations[0][4])
    z_bot = 0.5 * (stations[-1][1] + stations[-1][4])
    if z >= z_top:
        st = stations[0]
        x_in, ep_in, x_sh, ep_sh = st[0], st[2], st[3], st[5]
    elif z <= z_bot:
        st = stations[-1]
        x_in, ep_in, x_sh, ep_sh = st[0], st[2], st[3], st[5]
    else:
        x_in = ep_in = x_sh = ep_sh = 0.0
        for i in range(n - 1):
            z0 = 0.5 * (stations[i][1] + stations[i][4])
            z1 = 0.5 * (stations[i + 1][1] + stations[i + 1][4])
            if z0 >= z >= z1 or i == n - 2:
                denom = (z0 - z1) if abs(z0 - z1) > 1e-6 else 1.0
                u = min(max((z0 - z) / denom, 0.0), 1.0)
                a, b = stations[i], stations[i + 1]
                x_in = a[0] + (b[0] - a[0]) * u
                ep_in = a[2] + (b[2] - a[2]) * u
                x_sh = a[3] + (b[3] - a[3]) * u
                ep_sh = a[5] + (b[5] - a[5]) * u
                break
    denom_x = (x_sh - x_in) if abs(x_sh - x_in) > 1e-6 else 1.0
    t = min(max((x - x_in) / denom_x, 0.0), 1.0)
    return ep_in + (ep_sh - ep_in) * t


def ajouter_trait_sur_joue(
    dest: bmesh.types.BMesh,
    p0: tuple[float, float],
    p1: tuple[float, float],
    largeur: float,
    stations: list[tuple[float, float, float, float, float, float, float, float, float]],
    mat_idx: int,
    *,
    saillie: float = 0.0055,
    ancrage: float = 0.0050,
) -> None:
    """Pose un trait runique en relief sur les deux joues (-Y et +Y) en épousant la pente."""
    dx = p1[0] - p0[0]
    dz = p1[1] - p0[1]
    longueur = math.hypot(dx, dz)
    if longueur < 1e-5:
        return
    px = (-dz / longueur) * (largeur * 0.5)
    pz = (dx / longueur) * (largeur * 0.5)

    coins_xz = [
        (p0[0] - px, p0[1] - pz),
        (p1[0] - px, p1[1] - pz),
        (p1[0] + px, p1[1] + pz),
        (p0[0] + px, p0[1] + pz),
    ]
    eps = [epaisseur_joue(cx, cz, stations) for cx, cz in coins_xz]

    for sy in (-1.0, 1.0):
        anneau_int = [Vector((cx, sy * max(0.002, e - ancrage), cz)) for (cx, cz), e in zip(coins_xz, eps)]
        anneau_ext = [Vector((cx, sy * (e + saillie), cz)) for (cx, cz), e in zip(coins_xz, eps)]
        ajouter_loft_ferme(dest, [anneau_int, anneau_ext], mat_idx)


def ajouter_losange_sur_joue(
    dest: bmesh.types.BMesh,
    centre: tuple[float, float],
    rx: float,
    rz: float,
    stations: list[tuple[float, float, float, float, float, float, float, float, float]],
    mat_idx: int,
    *,
    saillie: float = 0.0065,
    ancrage: float = 0.0050,
) -> None:
    """Pose un losange runique en relief sur les deux joues (-Y et +Y) en épousant la pente."""
    cx, cz = centre
    coins_xz = [
        (cx, cz - rz),
        (cx + rx, cz),
        (cx, cz + rz),
        (cx - rx, cz),
    ]
    eps = [epaisseur_joue(x, z, stations) for x, z in coins_xz]
    for sy in (-1.0, 1.0):
        anneau_int = [Vector((x, sy * max(0.002, e - ancrage), z)) for (x, z), e in zip(coins_xz, eps)]
        anneau_ext = [Vector((x, sy * (e + saillie), z)) for (x, z), e in zip(coins_xz, eps)]
        ajouter_loft_ferme(dest, [anneau_int, anneau_ext], mat_idx)


def ajouter_liseret_gorge(
    dest: bmesh.types.BMesh,
    stations: list[tuple[float, float, float, float, float, float, float, float, float]],
    debut: int,
    fin: int,
    mat_idx: int,
    *,
    fraction_x: float = 0.80,
    largeur: float = 0.010,
) -> None:
    """Construit un fin liseré de gorge gravé en relief longeant le biseau sur les deux faces."""
    points_centre: list[tuple[float, float, float]] = []
    for st in stations[debut : fin + 1]:
        x = st[0] + (st[3] - st[0]) * fraction_x
        z = st[1] + (st[4] - st[1]) * fraction_x
        ep = st[2] + (st[5] - st[2]) * fraction_x
        points_centre.append((x, z, ep))

    signe_x = 1.0 if points_centre[0][0] >= 0.0 else -1.0
    demi_l = largeur * 0.5
    for sy in (-1.0, 1.0):
        anneaux: list[list[Vector]] = []
        for x, z, ep in points_centre:
            y_in = sy * max(0.002, ep - 0.004)
            y_out = sy * (ep + 0.0045)
            anneaux.append(
                [
                    Vector((x - signe_x * demi_l, y_in, z)),
                    Vector((x + signe_x * demi_l, y_in, z)),
                    Vector((x + signe_x * demi_l, y_out, z)),
                    Vector((x - signe_x * demi_l, y_out, z)),
                ]
            )
        ajouter_loft_ferme(dest, anneaux, mat_idx)


def construire_lames_et_runes(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Double fer forgé asymétrique (grand fer barbu +X, contre-lame ailée -X) et runes inventées."""
    # Lame principale (+X) : grand fer barbu nordique (X max = +0,375, Z ∈ [0,865 ; 1,515]).
    lame_droite = [
        # (x_in, z_in, ep_in,   x_sh, z_sh, ep_sh,   x_ed, z_ed, ep_ed)
        (0.052, 1.405, 0.036, 0.268, 1.478, 0.018, 0.355, 1.515, 0.0035),
        (0.070, 1.365, 0.042, 0.285, 1.425, 0.021, 0.365, 1.452, 0.0035),
        (0.084, 1.320, 0.045, 0.295, 1.360, 0.022, 0.372, 1.376, 0.0035),
        (0.086, 1.270, 0.046, 0.300, 1.288, 0.023, 0.375, 1.298, 0.0035),
        (0.086, 1.210, 0.046, 0.300, 1.212, 0.023, 0.375, 1.212, 0.0035),
        (0.086, 1.148, 0.045, 0.295, 1.135, 0.022, 0.370, 1.125, 0.0035),
        (0.084, 1.095, 0.042, 0.285, 1.062, 0.021, 0.360, 1.045, 0.0035),
        (0.072, 1.055, 0.038, 0.272, 0.998, 0.019, 0.346, 0.972, 0.0035),
        (0.116, 1.015, 0.032, 0.258, 0.946, 0.017, 0.330, 0.916, 0.0035),
        (0.172, 0.972, 0.025, 0.256, 0.914, 0.014, 0.312, 0.880, 0.0035),
        (0.232, 0.940, 0.018, 0.264, 0.892, 0.011, 0.292, 0.865, 0.0035),
    ]
    ajouter_lame_sculptee(bm, lame_droite, idx["fer"], idx["acier"])
    ajouter_liseret_gorge(bm, lame_droite, 1, 8, idx["glacier"], fraction_x=0.84, largeur=0.010)

    # Contre-lame (-X) : lame nordique ailée plus courte et nerveuse (X min = -0,325, Z ∈ [1,005 ; 1,455]).
    lame_gauche = [
        (-0.055, 1.398, 0.035, -0.232, 1.430, 0.018, -0.305, 1.455, 0.0035),
        (-0.074, 1.352, 0.041, -0.244, 1.378, 0.020, -0.316, 1.392, 0.0035),
        (-0.084, 1.300, 0.044, -0.250, 1.318, 0.022, -0.322, 1.324, 0.0035),
        (-0.086, 1.242, 0.046, -0.254, 1.252, 0.022, -0.325, 1.254, 0.0035),
        (-0.086, 1.186, 0.046, -0.252, 1.190, 0.022, -0.323, 1.188, 0.0035),
        (-0.084, 1.132, 0.043, -0.246, 1.132, 0.021, -0.314, 1.124, 0.0035),
        (-0.074, 1.084, 0.039, -0.236, 1.078, 0.019, -0.298, 1.066, 0.0035),
        (-0.070, 1.044, 0.034, -0.220, 1.036, 0.016, -0.278, 1.022, 0.0035),
        (-0.095, 1.018, 0.026, -0.198, 1.012, 0.014, -0.246, 1.005, 0.0035),
    ]
    ajouter_lame_sculptee(bm, lame_gauche, idx["fer"], idx["acier"])
    ajouter_liseret_gorge(bm, lame_gauche, 1, 7, idx["glacier"], fraction_x=0.84, largeur=0.009)

    # Runes nordiques inventées gravées en relief sur les joues du grand fer barbu (+X).
    traits_droite = [
        ((0.198, 1.076), (0.198, 1.348), 0.011, idx["glacier"]),  # hampe runique verticale
        ((0.198, 1.244), (0.242, 1.308), 0.010, idx["glacier"]),  # branche supérieure droite
        ((0.198, 1.294), (0.158, 1.238), 0.010, idx["glacier"]),  # branche supérieure gauche
        ((0.198, 1.176), (0.242, 1.112), 0.010, idx["glacier"]),  # branche inférieure droite
        ((0.198, 1.130), (0.158, 1.184), 0.010, idx["glacier"]),  # branche inférieure gauche
        ((0.162, 1.356), (0.234, 1.356), 0.012, idx["acier"]),    # barre forgée haute
        ((0.162, 1.068), (0.234, 1.068), 0.012, idx["acier"]),    # barre forgée basse
    ]
    for p0, p1, larg, m in traits_droite:
        ajouter_trait_sur_joue(bm, p0, p1, larg, lame_droite, m)
    ajouter_losange_sur_joue(bm, (0.198, 1.210), 0.018, 0.026, lame_droite, idx["legendaire"])

    # Runes nordiques inventées gravées sur les joues de la contre-lame (-X).
    traits_gauche = [
        ((-0.172, 1.118), (-0.172, 1.328), 0.010, idx["glacier"]),  # hampe runique verticale
        ((-0.172, 1.258), (-0.212, 1.312), 0.010, idx["glacier"]),  # chevron supérieur externe
        ((-0.172, 1.188), (-0.212, 1.134), 0.010, idx["glacier"]),  # chevron inférieur externe
        ((-0.172, 1.224), (-0.136, 1.274), 0.010, idx["glacier"]),  # contrefort interne
    ]
    for p0, p1, larg, m in traits_gauche:
        ajouter_trait_sur_joue(bm, p0, p1, larg, lame_gauche, m)
    ajouter_losange_sur_joue(bm, (-0.172, 1.224), 0.015, 0.022, lame_gauche, idx["legendaire"])


def configurer_apercu_workbench() -> None:
    """Règle l'ombrage Workbench pour faire ressortir acier, fer forgé, cuir, biseaux et runes."""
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


# ----------------------------------------------------------- assemblage principal
def construire_hache() -> bpy.types.Object:
    """Assemble la hache de guerre nordique forgée dans un maillage étanche prêt pour Unity 6."""
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    mats, idx = creer_palette()
    bm = bmesh.new()

    construire_pommeau_forge(bm, idx)
    construire_manche_forge(bm, idx)
    construire_douille_forgee(bm, idx)
    construire_lames_et_runes(bm, idx)

    mesh = bpy.data.meshes.new("HacheGuerreNordique_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    for mat in mats:
        mesh.materials.append(mat)
    mesh.update()

    obj = bpy.data.objects.new("HacheGuerreNordique", mesh)
    scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    configurer_apercu_workbench()
    return obj


if __name__ == "__main__":
    construire_hache()
