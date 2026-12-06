"""Génération procédurale Blender 5.2 LTS de la lance de guerre nordique rare.

Exécuté sans écran par `outils/assets/blender_pipeline.py` :
- Univers dark fantasy nordique (« Les Refusés », champ de tertres, sans futur
  ni aucune machine) : lance de guerre entièrement forgée (fer long asymétrique
  cranté en acier givré à biseaux francs, douille octogonale forgée à ailettes
  latérales et écusson runique, ligature serrée en spires de fil de fer forgé
  sur manchon de cuir sous la douille, hampe octogonale en frêne sombre gainée
  de lanières de cuir anthracite et cerclée de fer, petit sabot d'ancrage sobre
  en fer forgé posé sur Z = 0).
- Échelle métrique exacte (1 unité = 1 m) : hauteur 1,15 m (Z ∈ [0 ; 1,15]),
  envergure aux ailettes 0,296 m (X ∈ [-0,148 ; +0,148]), profondeur ~0,21 m.
- Pivot au sol centré à Z = 0, face principale orientée -Y.
- Maillage fermé stylisé (~2 600 triangles, budget classe `arme` ≤ 3 500),
  sans collider ni caméra ni lumière.
- Matériaux Principled BSDF autonomes (convertis en URP Lit par `IntegrationStudio`) :
  acier givré, fer forgé froid, fer noirci, frêne sombre, cuir anthracite et runes
  bleu glacier retenu (RGB 0,30 / 0,62 / 1,00, H = 212,6°) — strictement sans vert
  ni rouge ou orangé vif.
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
    """Palette froide de champ de tertres : aucun vert, aucun rouge ni orangé vif."""
    bleu_rare = (0.300, 0.620, 1.000)
    defs = [
        # Acier givré froid : biseaux tranchants du fer et des ailettes, rivets, chanfreins (H ~ 214°).
        (
            "acier",
            creer_materiau(
                "Mat_Lance_AcierGivre",
                base_rgb=(0.460, 0.530, 0.620),
                metallic=0.80,
                roughness=0.26,
                workbench_rgb=(0.550, 0.620, 0.710),
            ),
        ),
        # Fer forgé froid : corps du fer, douille à ailettes, bagues, attelles et joues (H ~ 216°, S < 0,30).
        (
            "fer",
            creer_materiau(
                "Mat_Lance_FerForge",
                base_rgb=(0.215, 0.248, 0.298),
                metallic=0.70,
                roughness=0.45,
                workbench_rgb=(0.260, 0.300, 0.360),
            ),
        ),
        # Fer noirci au feu : sabot d'ancrage sobre et ligature en fil de fer forgé (H ~ 218°).
        (
            "fer_sombre",
            creer_materiau(
                "Mat_Lance_FerSombre",
                base_rgb=(0.125, 0.145, 0.180),
                metallic=0.66,
                roughness=0.52,
                workbench_rgb=(0.165, 0.190, 0.235),
            ),
        ),
        # Frêne sombre vieilli de la hampe : neutre très désaturé (S linéaire 0,11, S sRGB 0,05).
        (
            "bois",
            creer_materiau(
                "Mat_Lance_BoisDeFrene",
                base_rgb=(0.175, 0.165, 0.155),
                metallic=0.00,
                roughness=0.84,
                workbench_rgb=(0.240, 0.220, 0.200),
            ),
        ),
        # Cuir anthracite froid des lanières de prise et du manchon sous la ligature (H ~ 220°).
        (
            "cuir",
            creer_materiau(
                "Mat_Lance_CuirAnthracite",
                base_rgb=(0.095, 0.105, 0.125),
                metallic=0.04,
                roughness=0.82,
                workbench_rgb=(0.130, 0.145, 0.170),
            ),
        ),
        # Runes nordiques gravées en bleu glacier retenu (RGB 0,30 / 0,62 / 1,00, H = 212,6°).
        (
            "glacier",
            creer_materiau(
                "Mat_Lance_RunesGlacier",
                base_rgb=bleu_rare,
                metallic=0.10,
                roughness=0.24,
                emission_rgb=bleu_rare,
                emission_strength=1.15,
                workbench_rgb=(0.360, 0.680, 1.000),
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
    centre_xz: tuple[float, float],
) -> list[Vector]:
    """Produit un anneau octogonal dans le plan XZ à pans francs."""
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
    mats_par_cote: list[int] | None = None,
    mat_cap_bas: int | None = None,
    mat_cap_haut: int | None = None,
    sommet_haut: Vector | None = None,
    smooth_cotes: bool = False,
) -> None:
    """Relie des anneaux successifs en solide fermé étanche (avec chapeau ou pointe sommitale)."""
    src = bmesh.new()
    n = len(anneaux[0])
    couches = [[src.verts.new(p) for p in ring] for ring in anneaux]

    for i in range(len(couches) - 1):
        mat_b = mat_par_bande[i] if mat_par_bande is not None else mat_defaut
        r0, r1 = couches[i], couches[i + 1]
        for k in range(n):
            kn = (k + 1) % n
            m = mats_par_cote[k] if mats_par_cote is not None else mat_b
            f = src.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = m
            f.smooth = smooth_cotes

    f_bas = src.faces.new(list(reversed(couches[0])))
    f_bas.material_index = mat_cap_bas if mat_cap_bas is not None else mat_defaut
    f_bas.smooth = False

    if sommet_haut is not None:
        v_apex = src.verts.new(sommet_haut)
        r_fin = couches[-1]
        for k in range(n):
            kn = (k + 1) % n
            m = mats_par_cote[k] if mats_par_cote is not None else mat_defaut
            f = src.faces.new((r_fin[k], r_fin[kn], v_apex))
            f.material_index = m
            f.smooth = smooth_cotes
    else:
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
    """Construit une marque runique en losange facetté extrudée entre y0 et y1."""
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


def ajouter_ligature_helice(
    dest: bmesh.types.BMesh,
    z_debut: float,
    z_fin: float,
    rayon_majeur: float,
    rayon_fil: float,
    mat_idx: int,
    *,
    tours: float = 5.0,
    seg_par_tour: int = 8,
    n_radial: int = 5,
) -> None:
    """Enroule un fil de fer forgé en spires serrées et fermées autour de la hampe."""
    nb_pas = max(8, int(round(tours * seg_par_tour)))
    angle_total = 2.0 * math.pi * tours
    dz_total = z_fin - z_debut
    pas_par_rad = dz_total / angle_total

    anneaux: list[list[Vector]] = []
    for k in range(nb_pas + 1):
        u = k / nb_pas
        theta = angle_total * u
        ct, st = math.cos(theta), math.sin(theta)
        centre = Vector((rayon_majeur * ct, rayon_majeur * st, z_debut + dz_total * u))
        normale = Vector((ct, st, 0.0))
        tangente = Vector((-rayon_majeur * st, rayon_majeur * ct, pas_par_rad)).normalized()
        binormale = tangente.cross(normale).normalized()

        anneau: list[Vector] = []
        for j in range(n_radial):
            phi = (2.0 * math.pi * j) / n_radial
            offset = normale * (rayon_fil * math.cos(phi)) + binormale * (rayon_fil * math.sin(phi))
            anneau.append(centre + offset)
        anneaux.append(anneau)

    ajouter_loft_ferme(dest, anneaux, mat_idx, smooth_cotes=True)


def ajouter_lame_sculptee(
    dest: bmesh.types.BMesh,
    stations: list[tuple[float, float, float, float, float, float, float, float, float]],
    mat_corps: int,
    mat_tranchant: int,
) -> None:
    """Construit une ailette ou lame fermée à double biseau franc à partir de stations (in, sh, ed)."""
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
            ((a[0], a[1], b[1], b[0]), mat_corps),
            ((a[1], a[2], b[2], b[1]), mat_tranchant),
            ((a[2], a[3], b[3], b[2]), mat_tranchant),
            ((a[3], a[4], b[4], b[3]), mat_tranchant),
            ((a[4], a[5], b[5], b[4]), mat_corps),
            ((a[5], a[0], b[0], b[5]), mat_corps),
        )
        for quad, m in bandes:
            f = src.faces.new(quad)
            f.material_index = m
            f.smooth = False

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


# --------------------------------------------------- zones anatomiques de la lance
def construire_sabot_ancrage(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Petit sabot d'ancrage sobre en fer forgé, posé exactement à plat sur Z = 0,000 m."""
    # 1. Socle octogonal biseauté posé au sol (Z = 0).
    profil_socle = [
        (0.000, 0.080, 0.080),
        (0.011, 0.080, 0.080),
        (0.024, 0.064, 0.064),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_socle],
        idx["fer_sombre"],
        mat_par_bande=[idx["fer_sombre"], idx["fer"]],
        mat_cap_bas=idx["fer_sombre"],
        mat_cap_haut=idx["fer"],
    )

    # 2. Quatre patins d'ancrage forgés à 45°, 135°, 225°, 315° avec rivet d'acier givré.
    for k in range(4):
        ang = math.radians(45.0 + 90.0 * k)
        ca, sa = math.cos(ang), math.sin(ang)
        perp_x, perp_y = -sa, ca
        coupes = [
            (0.052, 0.018, 0.026),
            (0.106, 0.013, 0.017),
            (0.132, 0.009, 0.009),
        ]
        anneaux_patin = []
        for r_pos, demi_l, haut_z in coupes:
            px, py = r_pos * ca, r_pos * sa
            anneaux_patin.append(
                [
                    Vector((px - perp_x * demi_l, py - perp_y * demi_l, 0.000)),
                    Vector((px + perp_x * demi_l, py + perp_y * demi_l, 0.000)),
                    Vector((px + perp_x * (demi_l * 0.78), py + perp_y * (demi_l * 0.78), haut_z)),
                    Vector((px - perp_x * (demi_l * 0.78), py - perp_y * (demi_l * 0.78), haut_z)),
                ]
            )
        ajouter_loft_ferme(bm, anneaux_patin, idx["fer_sombre"])

        # Rivet forgé fixant chaque patin.
        ajouter_boite(
            bm,
            (ca * 0.096, sa * 0.096, 0.019),
            (0.008, 0.008, 0.007),
            idx["acier"],
            rot_euler=(0.0, 0.0, ang),
        )

    # 3. Douille basse du sabot recevant le talon ferré de la hampe.
    profil_col = [
        (0.018, 0.042, 0.042),
        (0.044, 0.038, 0.038),
        (0.062, 0.032, 0.032),
        (0.068, 0.027, 0.027),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_col],
        idx["fer_sombre"],
        mat_par_bande=[idx["fer_sombre"], idx["fer"], idx["fer"]],
    )

    # Bague de serrage chanfreinée en fer forgé et rivets cardinaux.
    profil_bague = [
        (0.040, 0.039, 0.039),
        (0.044, 0.043, 0.043),
        (0.054, 0.043, 0.043),
        (0.058, 0.037, 0.037),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_bague],
        idx["fer"],
        mat_par_bande=[idx["acier"], idx["fer"], idx["acier"]],
    )
    for ang_deg in (0.0, 90.0, 180.0, 270.0):
        ang = math.radians(ang_deg)
        ajouter_boite(
            bm,
            (math.cos(ang) * 0.043, math.sin(ang) * 0.043, 0.049),
            (0.007, 0.007, 0.008),
            idx["acier"],
            rot_euler=(0.0, 0.0, ang),
        )

    # 4. Talon ferré octogonal de la hampe emboîté dans le sabot.
    profil_talon = [
        (0.056, 0.024, 0.024),
        (0.078, 0.030, 0.030),
        (0.102, 0.030, 0.030),
        (0.114, 0.024, 0.024),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_talon],
        idx["fer"],
        mat_par_bande=[idx["fer"], idx["fer"], idx["acier"]],
    )


def construire_hampe_et_ligature(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Hampe octogonale en frêne sombre, lanières de cuir anthracite, attelles et ligature serrée."""
    # 1. Âme octogonale en frêne sombre vieilli (engagée du talon jusqu'à la douille).
    profil_bois = [
        (0.104, 0.022, 0.022),
        (0.220, 0.022, 0.022),
        (0.450, 0.023, 0.023),
        (0.540, 0.025, 0.025),
        (0.625, 0.028, 0.028),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_bois],
        idx["bois"],
    )

    # 2. Gainage de prise en six lanières de cuir anthracite enroulées en biais alterné.
    prises = [
        (0.194, 0.0275, +0.13),
        (0.238, 0.0275, -0.13),
        (0.282, 0.0278, +0.13),
        (0.326, 0.0280, -0.13),
        (0.370, 0.0282, +0.13),
        (0.414, 0.0284, -0.13),
    ]
    for zc, r, inclinaison in prises:
        h = 0.017
        anneaux = [
            anneau_polygone_xy(zc - h, r, r, 8, rot_y=inclinaison),
            anneau_polygone_xy(zc + h, r, r, 8, rot_y=inclinaison),
        ]
        ajouter_loft_ferme(bm, anneaux, idx["cuir"])

    # Deux bagues de fer forgé sertissant les extrémités de la prise en cuir.
    for z_b, r_b in ((0.164, 0.030), (0.444, 0.031)):
        anneaux_b = [
            anneau_polygone_xy(z_b - 0.009, r_b, r_b, 8),
            anneau_polygone_xy(z_b + 0.009, r_b, r_b, 8),
        ]
        ajouter_loft_ferme(bm, anneaux_b, idx["fer"])
        for sy in (-1.0, 1.0):
            ajouter_boite(bm, (0.0, sy * (r_b + 0.001), z_b), (0.008, 0.006, 0.008), idx["acier"])

    # 3. Deux attelles de renfort en fer forgé rivetées sur les faces -Y et +Y sous la douille.
    for sy in (-1.0, 1.0):
        stations_att = [
            (0.452, 0.0085, 0.020, 0.029),
            (0.535, 0.0095, 0.023, 0.032),
            (0.618, 0.0110, 0.027, 0.038),
        ]
        anneaux_att = []
        for z_a, hx_a, y_int, y_ext in stations_att:
            anneaux_att.append(
                [
                    Vector((-hx_a, sy * y_int, z_a)),
                    Vector((+hx_a, sy * y_int, z_a)),
                    Vector((+hx_a * 0.85, sy * y_ext, z_a)),
                    Vector((-hx_a * 0.85, sy * y_ext, z_a)),
                ]
            )
        ajouter_loft_ferme(bm, anneaux_att, idx["fer"])

        # Deux rivets forgés par attelle (sous la ligature).
        for z_r, y_r in ((0.468, 0.0305), (0.492, 0.0315)):
            ajouter_boite(bm, (0.0, sy * y_r, z_r), (0.008, 0.006, 0.008), idx["acier"])

    # 4. Ligature serrée de fil de fer forgé sur manchon de cuir anthracite sous la douille.
    ajouter_loft_ferme(
        bm,
        [
            anneau_polygone_xy(0.514, 0.0290, 0.0290, 8),
            anneau_polygone_xy(0.594, 0.0295, 0.0295, 8),
        ],
        idx["cuir"],
    )
    ajouter_ligature_helice(
        bm,
        z_debut=0.520,
        z_fin=0.588,
        rayon_majeur=0.0320,
        rayon_fil=0.0046,
        mat_idx=idx["fer_sombre"],
        tours=5.0,
        seg_par_tour=8,
        n_radial=5,
    )

    # Deux bagues de fer forgé à chanfreins d'acier givré bloquant la ligature en bas et en haut.
    for z_bas, z_haut, r_ext in ((0.498, 0.518, 0.0365), (0.588, 0.608, 0.0385)):
        profil_serrage = [
            (z_bas, r_ext - 0.004, r_ext - 0.004),
            (z_bas + 0.004, r_ext, r_ext),
            (z_haut - 0.004, r_ext, r_ext),
            (z_haut, r_ext - 0.004, r_ext - 0.004),
        ]
        ajouter_loft_ferme(
            bm,
            [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_serrage],
            idx["fer"],
            mat_par_bande=[idx["acier"], idx["fer"], idx["acier"]],
        )


def construire_douille_a_ailettes(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Douille octogonale forgée à ailettes latérales biseautées, cerclée de fer et gravée de runes."""
    # 1. Corps massif octogonal de la douille forgée (Z = 0,602 à Z = 0,762).
    profil_douille = [
        (0.602, 0.036, 0.033),
        (0.640, 0.048, 0.041),
        (0.684, 0.051, 0.043),
        (0.728, 0.044, 0.036),
        (0.762, 0.034, 0.026),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_douille],
        idx["fer"],
        mat_par_bande=[idx["acier"], idx["fer"], idx["fer"], idx["acier"]],
    )

    # 2. Deux bagues forgées cerclant la base et le col de la douille, avec rivets en acier givré.
    for z_br, rx_br, ry_br in ((0.626, 0.048, 0.041), (0.734, 0.045, 0.037)):
        anneaux_br = [
            anneau_polygone_xy(z_br - 0.009, rx_br, ry_br, 8),
            anneau_polygone_xy(z_br + 0.009, rx_br, ry_br, 8),
        ]
        ajouter_loft_ferme(bm, anneaux_br, idx["fer"])
        for sx in (-1.0, 1.0):
            for sy in (-1.0, 1.0):
                ajouter_boite(
                    bm,
                    (sx * (rx_br * 0.56), sy * (ry_br + 0.002), z_br),
                    (0.0085, 0.0065, 0.0085),
                    idx["acier"],
                )

    # 3. Deux ailettes de garde nordiques forgées, symétriques en ±X (envergure totale 0,296 m).
    # Chaque ailette s'élance vers le haut en biseau franc d'acier givré avec cran inférieur.
    stations_ailette_base = [
        # (x_in, z_in, ep_in,   x_sh, z_sh, ep_sh,   x_ed, z_ed, ep_ed)
        (0.036, 0.718, 0.015, 0.106, 0.728, 0.009, 0.148, 0.736, 0.0025),
        (0.038, 0.700, 0.018, 0.104, 0.706, 0.011, 0.136, 0.708, 0.0025),
        (0.040, 0.678, 0.019, 0.088, 0.680, 0.011, 0.114, 0.678, 0.0025),
        (0.040, 0.656, 0.017, 0.072, 0.652, 0.010, 0.098, 0.646, 0.0025),
        (0.036, 0.634, 0.014, 0.056, 0.632, 0.008, 0.072, 0.628, 0.0025),
    ]
    for sx in (-1.0, 1.0):
        stations = [
            (sx * x_in, z_in, ep_in, sx * x_sh, z_sh, ep_sh, sx * x_ed, z_ed, ep_ed)
            for x_in, z_in, ep_in, x_sh, z_sh, ep_sh, x_ed, z_ed, ep_ed in stations_ailette_base
        ]
        ajouter_lame_sculptee(bm, stations, idx["fer"], idx["acier"])

    # 4. Écusson runique forgé sur les deux faces (-Y et +Y) de la douille, gravé en bleu glacier.
    centre_xz = (0.0, 0.680)
    for sy in (-1.0, 1.0):
        anneaux_ecusson = [
            anneau_octogone_xz(sy * 0.037, 0.033, 0.044, centre_xz),
            anneau_octogone_xz(sy * 0.046, 0.029, 0.039, centre_xz),
            anneau_octogone_xz(sy * 0.049, 0.023, 0.032, centre_xz),
        ]
        ajouter_loft_ferme(
            bm,
            anneaux_ecusson,
            idx["fer"],
            mat_par_bande=[idx["fer"], idx["acier"]],
            mat_cap_haut=idx["fer"],
        )

        # Rune nordique géométrique inventée gravée en relief (bleu glacier retenu).
        y_in = sy * 0.046
        y_out = sy * 0.0525
        for p0, p1 in (
            ((0.000, 0.652), (0.000, 0.708)),   # hampe runique verticale
            ((-0.016, 0.696), (0.000, 0.682)),  # chevron haut gauche
            ((+0.016, 0.696), (0.000, 0.682)),  # chevron haut droit
            ((-0.016, 0.664), (0.000, 0.678)),  # chevron bas gauche
            ((+0.016, 0.664), (0.000, 0.678)),  # chevron bas droit
        ):
            ajouter_trait_plan_xz(bm, p0, p1, 0.0052, y_in, y_out, idx["glacier"])
        ajouter_losange_xz(bm, centre_xz, 0.0085, 0.0115, sy * 0.046, sy * 0.0535, idx["glacier"])


# ------------------------------------------- fer de lance asymétrique et runes
def epaisseur_fer(
    x: float,
    z: float,
    coupes: list[tuple[float, float, float, float, float, float]],
    ep_bord: float,
) -> float:
    """Interpole la demi-épaisseur Y exacte de la surface du fer au point (x, z)."""
    if z <= coupes[0][0]:
        _, xl, xr, xm, yr, ys = coupes[0]
    elif z >= coupes[-1][0]:
        _, xl, xr, xm, yr, ys = coupes[-1]
    else:
        xl = xr = xm = yr = ys = 0.0
        for i in range(len(coupes) - 1):
            z0 = coupes[i][0]
            z1 = coupes[i + 1][0]
            if z0 <= z <= z1 or i == len(coupes) - 2:
                denom = (z1 - z0) if abs(z1 - z0) > 1e-6 else 1.0
                u = min(max((z - z0) / denom, 0.0), 1.0)
                a, b = coupes[i], coupes[i + 1]
                xl = a[1] + (b[1] - a[1]) * u
                xr = a[2] + (b[2] - a[2]) * u
                xm = a[3] + (b[3] - a[3]) * u
                yr = a[4] + (b[4] - a[4]) * u
                ys = a[5] + (b[5] - a[5]) * u
                break

    xsl = xm + (xl - xm) * 0.44
    xsr = xm + (xr - xm) * 0.44
    if x >= xm:
        if x <= xsr:
            t = (x - xm) / max(xsr - xm, 1e-6)
            return yr + (ys - yr) * t
        t = min(max((x - xsr) / max(xr - xsr, 1e-6), 0.0), 1.0)
        return ys + (ep_bord - ys) * t
    if x >= xsl:
        t = (xm - x) / max(xm - xsl, 1e-6)
        return yr + (ys - yr) * t
    t = min(max((xsl - x) / max(xsl - xl, 1e-6), 0.0), 1.0)
    return ys + (ep_bord - ys) * t


def ajouter_trait_sur_fer(
    dest: bmesh.types.BMesh,
    p0: tuple[float, float],
    p1: tuple[float, float],
    largeur: float,
    coupes: list[tuple[float, float, float, float, float, float]],
    ep_bord: float,
    mat_idx: int,
    *,
    saillie: float = 0.0024,
    ancrage: float = 0.0040,
) -> None:
    """Grave un trait runique géométrique en relief sur les deux faces (-Y et +Y) du fer."""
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
    eps = [epaisseur_fer(cx, cz, coupes, ep_bord) for cx, cz in coins_xz]
    for sy in (-1.0, 1.0):
        anneau_int = [Vector((cx, sy * max(0.0012, e - ancrage), cz)) for (cx, cz), e in zip(coins_xz, eps)]
        anneau_ext = [Vector((cx, sy * (e + saillie), cz)) for (cx, cz), e in zip(coins_xz, eps)]
        ajouter_loft_ferme(dest, [anneau_int, anneau_ext], mat_idx)


def ajouter_losange_sur_fer(
    dest: bmesh.types.BMesh,
    centre: tuple[float, float],
    rx: float,
    rz: float,
    coupes: list[tuple[float, float, float, float, float, float]],
    ep_bord: float,
    mat_idx: int,
    *,
    saillie: float = 0.0028,
    ancrage: float = 0.0040,
) -> None:
    """Grave un losange runique plié selon l'arête centrale sur les deux faces (-Y et +Y) du fer."""
    cx, cz = centre
    coins_xz = [
        (cx, cz - rz),
        (cx + rx, cz),
        (cx, cz + rz),
        (cx - rx, cz),
    ]
    eps = [epaisseur_fer(x, z, coupes, ep_bord) for x, z in coins_xz]
    for sy in (-1.0, 1.0):
        src = bmesh.new()
        r_int = [src.verts.new((x, sy * max(0.0012, e - ancrage), z)) for (x, z), e in zip(coins_xz, eps)]
        r_ext = [src.verts.new((x, sy * (e + saillie), z)) for (x, z), e in zip(coins_xz, eps)]
        for k in range(4):
            kn = (k + 1) % 4
            f = src.faces.new((r_int[k], r_int[kn], r_ext[kn], r_ext[k]))
            f.material_index = mat_idx
            f.smooth = False
        # Diagonale imposée sur l'arête verticale (sommets 0 et 2) pour épouser la double pente.
        for tri in (
            (r_ext[0], r_ext[1], r_ext[2]),
            (r_ext[0], r_ext[2], r_ext[3]),
            (r_int[0], r_int[2], r_int[1]),
            (r_int[0], r_int[3], r_int[2]),
        ):
            f = src.faces.new(tri)
            f.material_index = mat_idx
            f.smooth = False
        fusionner_solide(dest, src)


def construire_fer_et_runes(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Fer de lance long, asymétrique et cranté en acier givré à biseaux francs + runes gravées."""
    # Coupes (z, x_gauche, x_droite, x_centre, y_arete_centrale, y_epaule_biseau).
    # Bord droit (+X) : puissant aileron barbu + cran de guerre profond puis long tranchant.
    # Bord gauche (-X) : triple crantage nordique nerveux.
    coupes_lame = [
        (0.720, -0.028, +0.028, 0.000, 0.024, 0.016),
        (0.760, -0.044, +0.052, 0.000, 0.023, 0.015),
        (0.788, -0.080, +0.086, 0.002, 0.022, 0.014),
        (0.812, -0.040, +0.098, 0.002, 0.021, 0.013),
        (0.836, -0.044, +0.054, 0.002, 0.020, 0.012),
        (0.866, -0.058, +0.078, 0.002, 0.019, 0.012),
        (0.896, -0.074, +0.072, 0.002, 0.018, 0.011),
        (0.924, -0.038, +0.062, 0.002, 0.016, 0.010),
        (0.962, -0.046, +0.052, 0.003, 0.014, 0.009),
        (0.994, -0.054, +0.042, 0.003, 0.012, 0.008),
        (1.020, -0.028, +0.034, 0.003, 0.011, 0.007),
        (1.066, -0.020, +0.022, 0.003, 0.008, 0.005),
        (1.104, -0.012, +0.014, 0.003, 0.005, 0.0035),
    ]

    ep_bord = 0.0018
    anneaux: list[list[Vector]] = []
    for z, xl, xr, xm, yr, ys in coupes_lame:
        xsl = xm + (xl - xm) * 0.44
        xsr = xm + (xr - xm) * 0.44
        anneaux.append(
            [
                Vector((xr, -ep_bord, z)),   # 0 : fil droit avant
                Vector((xr, +ep_bord, z)),   # 1 : fil droit arrière
                Vector((xsr, +ys, z)),       # 2 : épaule droite arrière
                Vector((xm, +yr, z)),        # 3 : arête centrale arrière
                Vector((xsl, +ys, z)),       # 4 : épaule gauche arrière
                Vector((xl, +ep_bord, z)),   # 5 : fil gauche arrière
                Vector((xl, -ep_bord, z)),   # 6 : fil gauche avant
                Vector((xsl, -ys, z)),       # 7 : épaule gauche avant
                Vector((xm, -yr, z)),        # 8 : arête centrale avant
                Vector((xsr, -ys, z)),       # 9 : épaule droite avant
            ]
        )

    # Larges biseaux tranchants en acier givré clair ; cœur central en fer forgé froid.
    mats_par_cote = [
        idx["acier"],
        idx["acier"],
        idx["fer"],
        idx["fer"],
        idx["acier"],
        idx["acier"],
        idx["acier"],
        idx["fer"],
        idx["fer"],
        idx["acier"],
    ]
    ajouter_loft_ferme(
        bm,
        anneaux,
        idx["fer"],
        mats_par_cote=mats_par_cote,
        mat_cap_bas=idx["fer"],
        sommet_haut=Vector((0.003, 0.0, 1.150)),
        smooth_cotes=False,
    )

    # Deux joues de renfort forgées pinçant le talon du fer au sortir de la douille, avec rivets.
    for sy in (-1.0, 1.0):
        ajouter_boite(
            bm,
            (0.0, sy * 0.025, 0.756),
            (0.036, 0.008, 0.044),
            idx["fer"],
            echelle_haut=(0.62, 0.72),
        )
        ajouter_boite(
            bm,
            (0.0, sy * 0.0295, 0.752),
            (0.0085, 0.006, 0.0085),
            idx["acier"],
        )

    # Gorge runique centrale effilée gravée sur l'arête du fer en bleu glacier retenu.
    gorge_coupes = [
        (0.788, 0.002, 0.0052, 0.0238),
        (0.878, 0.002, 0.0046, 0.0204),
        (0.975, 0.003, 0.0036, 0.0152),
        (1.064, 0.003, 0.0018, 0.0096),
    ]
    anneaux_gorge = [
        [
            Vector((xm - dx, -dy, z)),
            Vector((xm + dx, -dy, z)),
            Vector((xm + dx, +dy, z)),
            Vector((xm - dx, +dy, z)),
        ]
        for z, xm, dx, dy in gorge_coupes
    ]
    ajouter_loft_ferme(bm, anneaux_gorge, idx["glacier"])

    # Runes nordiques géométriques inventées gravées sur les deux faces du fer.
    traits_fer = [
        ((0.002, 0.806), (+0.042, 0.818), 0.0060),  # branche basse vers l'aileron droit
        ((0.002, 0.858), (+0.032, 0.876), 0.0056),  # chevron droit au-dessus du cran
        ((0.002, 0.876), (-0.036, 0.896), 0.0056),  # branche médiane vers la dent gauche #2
        ((0.003, 0.942), (+0.026, 0.962), 0.0052),  # chevron haut droit
        ((0.003, 0.976), (-0.024, 0.996), 0.0050),  # branche haute vers la dent gauche #3
        ((0.002, 0.838), (-0.018, 0.838), 0.0052),  # demi-traverse runique gauche
        ((0.002, 0.838), (+0.022, 0.838), 0.0052),  # demi-traverse runique droite
    ]
    for p0, p1, larg in traits_fer:
        ajouter_trait_sur_fer(bm, p0, p1, larg, coupes_lame, ep_bord, idx["glacier"])

    # Deux losanges runiques centrés sur l'arête du fer.
    ajouter_losange_sur_fer(bm, (0.002, 0.838), 0.0115, 0.0155, coupes_lame, ep_bord, idx["glacier"])
    ajouter_losange_sur_fer(bm, (0.003, 0.952), 0.0085, 0.0120, coupes_lame, ep_bord, idx["glacier"])


def configurer_apercu_workbench() -> None:
    """Règle l'ombrage Workbench pour faire ressortir acier givré, fer forgé, frêne, cuir et runes."""
    shading = getattr(getattr(bpy.context.scene, "display", None), "shading", None)
    if shading is None:
        return
    reglages = (
        ("light", "STUDIO"),
        ("color_type", "MATERIAL"),
        ("show_cavity", True),
        ("cavity_type", "BOTH"),
        ("cavity_ridge_factor", 0.80),
        ("cavity_valley_factor", 0.95),
        ("show_shadows", True),
    )
    for attr, valeur in reglages:
        try:
            setattr(shading, attr, valeur)
        except (AttributeError, TypeError, ValueError):
            pass


# ----------------------------------------------------------- assemblage principal
def construire_lance() -> bpy.types.Object:
    """Assemble la lance de guerre nordique forgée dans un maillage étanche prêt pour Unity 6."""
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)

    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    mats, idx = creer_palette()
    bm = bmesh.new()

    construire_sabot_ancrage(bm, idx)
    construire_hampe_et_ligature(bm, idx)
    construire_douille_a_ailettes(bm, idx)
    construire_fer_et_runes(bm, idx)

    mesh = bpy.data.meshes.new("LanceDeGuerreNordique_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    for mat in mats:
        mesh.materials.append(mat)
    mesh.update()

    obj = bpy.data.objects.new("LanceDeGuerreNordique", mesh)
    scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    configurer_apercu_workbench()
    return obj


if __name__ == "__main__":
    construire_lance()
