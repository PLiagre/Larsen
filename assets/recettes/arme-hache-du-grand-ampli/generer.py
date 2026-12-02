"""Génération procédurale Blender 5.2 LTS de l'arme légendaire « Hache du grand ampli ».

Exécuté sans écran par `outils/assets/blender_pipeline.py` :
- Échelle métrique exacte (1 unité = 1 m) : hauteur 1,55 m (Z ∈ [0 ; 1,55]),
  largeur de tête 0,70 m (X ∈ [-0,35 ; +0,35]), épaisseur 0,26 m (Y ∈ [-0,13 ; +0,13]).
- Pommeau-connecteur jack industriel posé sur Z = 0, manche centré sur l'axe Z,
  face principale (haut-parleur blindé) orientée -Y, grand tranchant barbu vers +X.
- Maillage fermé stylisé (~2 750 triangles, budget classe `arme` ≤ 3 500 triangles),
  sans collider ni caméra ni lumière.
- Matériaux Principled BSDF autonomes (convertis en URP Lit par IntegrationStudio)
  strictement hors de la couleur du danger ennemi (teintes froides 198°–256°, fer
  anthracite désaturé S < 0,30, accents légendaires #9E7AFF et bleu glacier).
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
    """Construit la palette sombre nordique/cyberpunk sans aucune nuance rouge/orangée."""
    defs = [
        # Acier givré froid : tranchants biseautés, cœur du manche, bagues et broche jack (H ~ 216°).
        (
            "acier",
            creer_materiau(
                "Mat_HacheAmpli_AcierGivre",
                base_rgb=(0.165, 0.215, 0.295),
                metallic=0.85,
                roughness=0.30,
                workbench_rgb=(0.38, 0.46, 0.56),
            ),
        ),
        # Fer oxydé anthracite très désaturé (S linéaire 0,20, S sRGB 0,10, H ~ 220°).
        (
            "fer",
            creer_materiau(
                "Mat_HacheAmpli_FerOxyde",
                base_rgb=(0.048, 0.052, 0.060),
                metallic=0.72,
                roughness=0.56,
                workbench_rgb=(0.14, 0.15, 0.175),
            ),
        ),
        # Cuir sombre nordique et gaine tressée anthracite froid (S linéaire 0,22, S sRGB 0,12, H ~ 214°).
        (
            "cuir",
            creer_materiau(
                "Mat_HacheAmpli_CuirSombre",
                base_rgb=(0.024, 0.027, 0.031),
                metallic=0.05,
                roughness=0.82,
                workbench_rgb=(0.08, 0.09, 0.11),
            ),
        ),
        # Grille acoustique et chambre du haut-parleur graphite bleuté (H ~ 218°).
        (
            "grille",
            creer_materiau(
                "Mat_HacheAmpli_GrilleAcoustique",
                base_rgb=(0.026, 0.031, 0.040),
                metallic=0.65,
                roughness=0.45,
                workbench_rgb=(0.10, 0.12, 0.15),
            ),
        ),
        # Émissif violet-indigo légendaire #9E7AFF (écho direct à couleursDesRaretes[2], H ~ 251°).
        (
            "legendaire",
            creer_materiau(
                "Mat_HacheAmpli_EmissifLegendaire",
                base_rgb=(0.342, 0.196, 1.000),
                metallic=0.10,
                roughness=0.22,
                emission_rgb=(0.342, 0.196, 1.000),
                emission_strength=1.60,
                workbench_rgb=(0.62, 0.48, 1.00),
            ),
        ),
        # Émissif bleu glacier : liserés de gorge, bagues de cathodes et circuits runiques (H ~ 205°).
        (
            "glacier",
            creer_materiau(
                "Mat_HacheAmpli_EmissifGlacier",
                base_rgb=(0.120, 0.635, 1.000),
                metallic=0.15,
                roughness=0.25,
                emission_rgb=(0.120, 0.635, 1.000),
                emission_strength=1.35,
                workbench_rgb=(0.34, 0.80, 1.00),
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
        # Légère inclinaison optionnelle autour de Y pour les lanières obliques.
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


def ajouter_anneau_cadre_xz(
    dest: bmesh.types.BMesh,
    centre_xz: tuple[float, float],
    y_min: float,
    y_max: float,
    rx_in: float,
    rz_in: float,
    rx_out: float,
    rz_out: float,
    mat_idx: int,
    *,
    mat_face_ext: int | None = None,
    face_ext_y_min: bool = True,
) -> None:
    """Construit un cadre octogonal creux étanche (biseau d'enceinte, anneau lumineux, châssis)."""
    src = bmesh.new()
    v_if = [src.verts.new(p) for p in anneau_octogone_xz(y_min, rx_in, rz_in, centre_xz)]
    v_of = [src.verts.new(p) for p in anneau_octogone_xz(y_min, rx_out, rz_out, centre_xz)]
    v_ob = [src.verts.new(p) for p in anneau_octogone_xz(y_max, rx_out, rz_out, centre_xz)]
    v_ib = [src.verts.new(p) for p in anneau_octogone_xz(y_max, rx_in, rz_in, centre_xz)]

    mat_f = mat_face_ext if (mat_face_ext is not None and face_ext_y_min) else mat_idx
    mat_b = mat_face_ext if (mat_face_ext is not None and not face_ext_y_min) else mat_idx

    for k in range(8):
        kn = (k + 1) % 8
        for quad, m in (
            ((v_if[k], v_of[k], v_of[kn], v_if[kn]), mat_f),
            ((v_of[k], v_ob[k], v_ob[kn], v_of[kn]), mat_idx),
            ((v_ob[k], v_ib[k], v_ib[kn], v_ob[kn]), mat_b),
            ((v_ib[k], v_if[k], v_if[kn], v_ib[kn]), mat_idx),
        ):
            f = src.faces.new(quad)
            f.material_index = m
            f.smooth = False

    fusionner_solide(dest, src)


def ajouter_cone_creux_xz(
    dest: bmesh.types.BMesh,
    centre_xz: tuple[float, float],
    y_bouche: float,
    y_fond: float,
    rx_bouche: float,
    rz_bouche: float,
    rx_fond: float,
    rz_fond: float,
    rx_ext: float,
    rz_ext: float,
    mat_idx: int,
) -> None:
    """Construit une membrane conique creuse en retrait (solide fermé sans bouchon frontal)."""
    src = bmesh.new()
    y_milieu = 0.5 * (y_bouche + y_fond)
    rx_milieu = 0.5 * (rx_bouche + rx_fond)
    rz_milieu = 0.5 * (rz_bouche + rz_fond)

    v_fond = [src.verts.new(p) for p in anneau_octogone_xz(y_fond, rx_fond, rz_fond, centre_xz)]
    v_mil = [src.verts.new(p) for p in anneau_octogone_xz(y_milieu, rx_milieu, rz_milieu, centre_xz)]
    v_bouche = [src.verts.new(p) for p in anneau_octogone_xz(y_bouche, rx_bouche, rz_bouche, centre_xz)]
    v_bord = [src.verts.new(p) for p in anneau_octogone_xz(y_bouche, rx_ext, rz_ext, centre_xz)]
    v_dos = [src.verts.new(p) for p in anneau_octogone_xz(y_fond + 0.006, rx_ext, rz_ext, centre_xz)]

    for r0, r1 in ((v_fond, v_mil), (v_mil, v_bouche), (v_bouche, v_bord), (v_bord, v_dos)):
        for k in range(8):
            kn = (k + 1) % 8
            f = src.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_idx
            f.smooth = False

    f_fond = src.faces.new(list(reversed(v_fond)))
    f_fond.material_index = mat_idx
    f_fond.smooth = False

    f_dos = src.faces.new(v_dos)
    f_dos.material_index = mat_idx
    f_dos.smooth = False

    fusionner_solide(dest, src)


def ajouter_tube_courbe(
    dest: bmesh.types.BMesh,
    points: list[tuple[float, float, float]],
    rayon: float,
    segments: int,
    mat_idx: int,
    *,
    smooth: bool = True,
) -> None:
    """Extrude un tube fermé le long d'une polyligne 3D par transport parallèle sans torsion."""
    if len(points) < 2:
        return
    pts = [Vector(p) for p in points]
    tangentes: list[Vector] = []
    for i in range(len(pts)):
        if i == 0:
            t = pts[1] - pts[0]
        elif i == len(pts) - 1:
            t = pts[-1] - pts[-2]
        else:
            t = (pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized()
        if t.length < 1e-6:
            t = Vector((0.0, 0.0, 1.0))
        tangentes.append(t.normalized())

    ref = Vector((0.0, 1.0, 0.0)) if abs(tangentes[0].y) < 0.9 else Vector((1.0, 0.0, 0.0))
    norm = tangentes[0].cross(ref).normalized()
    binorm = tangentes[0].cross(norm).normalized()

    anneaux: list[list[Vector]] = []
    for i, p in enumerate(pts):
        if i > 0:
            rot = tangentes[i - 1].rotation_difference(tangentes[i])
            norm = (rot @ norm).normalized()
            norm = (norm - tangentes[i] * norm.dot(tangentes[i])).normalized()
            binorm = tangentes[i].cross(norm).normalized()
        anneau = []
        for s in range(segments):
            ang = (math.pi / segments) + 2.0 * math.pi * s / segments
            anneau.append(p + (norm * math.cos(ang) + binorm * math.sin(ang)) * rayon)
        anneaux.append(anneau)

    ajouter_loft_ferme(dest, anneaux, mat_idx, smooth_cotes=smooth)


# --------------------------------------------------- zones anatomiques de la hache
def construire_pommeau_jack(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Pommeau en connecteur jack industriel lourd posé exactement sur Z = 0,000."""
    # Profil vertical : pointe conique jack, gorge, bague émissive légendaire, corps octogonal, collerette.
    profil = [
        (0.000, 0.009, 0.009),
        (0.030, 0.023, 0.023),
        (0.044, 0.016, 0.016),
        (0.062, 0.022, 0.022),
        (0.072, 0.036, 0.034),
        (0.132, 0.050, 0.046),
        (0.146, 0.048, 0.044),
        (0.162, 0.044, 0.040),
        (0.205, 0.031, 0.027),
    ]
    anneaux = [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil]
    bandes = [
        idx["acier"],       # pointe conique jack
        idx["acier"],       # gorge d'accroche jack
        idx["legendaire"],  # bague isolante émissive violet-indigo
        idx["fer"],         # épaulement du corps de prise
        idx["fer"],         # corps octogonal massif
        idx["glacier"],     # liseré d'alimentation bleu glacier
        idx["fer"],         # bague serre-câble
        idx["fer"],         # transition vers le manche
    ]
    ajouter_loft_ferme(
        bm,
        anneaux,
        idx["fer"],
        mat_par_bande=bandes,
        mat_cap_bas=idx["acier"],
        mat_cap_haut=idx["fer"],
    )

    # Quatre ergots de verrouillage industriels en acier givré autour du corps du jack.
    for ang_deg in (0.0, 90.0, 180.0, 270.0):
        ang = math.radians(ang_deg)
        r = 0.048 if ang_deg in (0.0, 180.0) else 0.044
        ajouter_boite(
            bm,
            (math.cos(ang) * r, math.sin(ang) * r, 0.104),
            (0.014, 0.014, 0.054),
            idx["acier"],
            rot_euler=(0.0, 0.0, ang),
            echelle_haut=(0.85, 0.85),
        )

    # Deux passe-câbles latéraux d'où partent les câbles tressés.
    for sx in (-1.0, 1.0):
        ajouter_boite(
            bm,
            (sx * 0.041, -sx * 0.008, 0.175),
            (0.022, 0.022, 0.028),
            idx["fer"],
            rot_euler=(0.0, sx * math.radians(16.0), 0.0),
        )


def construire_manche_et_cables(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Long manche octogonal en acier givré, lanières sombres, bague centrale et câbles tressés."""
    # Âme octogonale en acier brossé (Z = 0,195 à Z = 1,015, ancrée dans le châssis d'ampli).
    profil_manche = [
        (0.195, 0.026, 0.022),
        (0.450, 0.028, 0.024),
        (0.680, 0.030, 0.025),
        (0.890, 0.033, 0.028),
        (1.015, 0.036, 0.030),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_manche],
        idx["acier"],
    )

    # Bague de séparation médiane entre les deux prises de main (avec liseré bleu glacier).
    profil_bague = [
        (0.545, 0.033, 0.028),
        (0.562, 0.042, 0.035),
        (0.580, 0.042, 0.035),
        (0.594, 0.043, 0.036),
        (0.618, 0.034, 0.029),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_bague],
        idx["fer"],
        mat_par_bande=[idx["fer"], idx["acier"], idx["glacier"], idx["fer"]],
    )

    # Lanières de cuir sombre nordique (4 bandes prise basse + 3 bandes prise haute, inclinées en alternance).
    prises = [
        (0.260, 0.033, 0.028, +0.12),
        (0.326, 0.034, 0.029, -0.12),
        (0.392, 0.035, 0.029, +0.12),
        (0.458, 0.035, 0.030, -0.12),
        (0.668, 0.036, 0.031, +0.12),
        (0.736, 0.037, 0.031, -0.12),
        (0.804, 0.038, 0.032, +0.12),
    ]
    for zc, rx, ry, inclinaison in prises:
        h = 0.026
        anneaux = [
            anneau_polygone_xy(zc - h, rx, ry, 8, rot_y=inclinaison),
            anneau_polygone_xy(zc + h, rx, ry, 8, rot_y=inclinaison),
        ]
        ajouter_loft_ferme(bm, anneaux, idx["cuir"])

    # Collerette blindée de gorge reliant le manche au châssis de l'amplificateur.
    profil_gorge = [
        (0.875, 0.036, 0.031),
        (0.915, 0.052, 0.044),
        (0.935, 0.055, 0.046),
        (0.985, 0.078, 0.056),
        (1.022, 0.086, 0.054),
    ]
    ajouter_loft_ferme(
        bm,
        [anneau_polygone_xy(z, rx, ry, 8) for z, rx, ry in profil_gorge],
        idx["fer"],
        mat_par_bande=[idx["fer"], idx["glacier"], idx["fer"], idx["acier"]],
    )

    # Deux câbles tressés renforcés remontant en douce hélice du pommeau jack vers l'ampli.
    chemin_droite = [
        (+0.038, -0.008, 0.178),
        (+0.045, -0.017, 0.315),
        (+0.042, +0.014, 0.455),
        (+0.045, +0.018, 0.585),
        (+0.046, -0.016, 0.735),
        (+0.054, -0.020, 0.885),
        (+0.070, -0.016, 1.025),
    ]
    chemin_gauche = [(-x, -y, z) for (x, y, z) in chemin_droite]
    ajouter_tube_courbe(bm, chemin_droite, rayon=0.0105, segments=6, mat_idx=idx["cuir"], smooth=True)
    ajouter_tube_courbe(bm, chemin_gauche, rayon=0.0105, segments=6, mat_idx=idx["cuir"], smooth=True)

    # Trois colliers métalliques serrant ensemble le manche et les câbles tressés.
    for z_col, rx_col, ry_col in (
        (0.360, 0.058, 0.038),
        (0.585, 0.060, 0.039),
        (0.840, 0.066, 0.041),
    ):
        anneaux = [
            anneau_polygone_xy(z_col - 0.011, rx_col, ry_col, 8),
            anneau_polygone_xy(z_col + 0.011, rx_col, ry_col, 8),
        ]
        ajouter_loft_ferme(bm, anneaux, idx["acier"])


def construire_coeur_ampli(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Cœur d'amplificateur blindé : haut-parleur (-Y), 3 lampes froides (+Y), ailettes de dissipation."""
    centre_xz = (0.0, 1.210)

    # 1. Noyau central massif en fer oxydé (Y ∈ [-0,052 ; +0,052]) qui ancre les deux lames.
    anneaux_noyau = [
        anneau_octogone_xz(-0.052, 0.145, 0.215, centre_xz),
        anneau_octogone_xz(+0.052, 0.145, 0.215, centre_xz),
    ]
    ajouter_loft_ferme(
        bm,
        anneaux_noyau,
        idx["fer"],
        mat_cap_bas=idx["grille"],
        mat_cap_haut=idx["grille"],
    )

    # 2. Carénages octogonaux creux formant les cavités avant (-Y) et arrière (+Y).
    ajouter_anneau_cadre_xz(
        bm, centre_xz, -0.112, -0.046, 0.104, 0.146, 0.146, 0.215, idx["fer"]
    )
    ajouter_anneau_cadre_xz(
        bm, centre_xz, +0.046, +0.110, 0.104, 0.146, 0.146, 0.215, idx["fer"]
    )

    # 3. Quatre renforts d'angle verticaux en acier givré sur les flancs du châssis.
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            ajouter_boite(
                bm,
                (sx * 0.136, sy * 0.088, 1.210),
                (0.022, 0.036, 0.175),
                idx["acier"],
            )

    # 4. Face avant (-Y) : haut-parleur blindé en retrait, membrane, anneau & dôme légendaires #9E7AFF.
    # Cadre biseauté acier givré.
    ajouter_anneau_cadre_xz(
        bm, centre_xz, -0.123, -0.106, 0.098, 0.132, 0.132, 0.184, idx["acier"]
    )
    # Membrane conique creuse du haut-parleur en retrait (Y = -0,102 vers fond Y = -0,054).
    ajouter_cone_creux_xz(
        bm,
        centre_xz,
        y_bouche=-0.102,
        y_fond=-0.054,
        rx_bouche=0.092,
        rz_bouche=0.120,
        rx_fond=0.038,
        rz_fond=0.048,
        rx_ext=0.106,
        rz_ext=0.142,
        mat_idx=idx["grille"],
    )

    # Anneau lumineux périphérique violet-indigo légendaire (#9E7AFF).
    ajouter_anneau_cadre_xz(
        bm, centre_xz, -0.113, -0.098, 0.085, 0.112, 0.101, 0.134, idx["legendaire"]
    )

    # Dôme acoustique central lumineux (#9E7AFF) coiffé d'une pointe nordique en acier givré.
    anneaux_dome = [
        anneau_octogone_xz(-0.115, 0.005, 0.006, centre_xz),
        anneau_octogone_xz(-0.094, 0.024, 0.030, centre_xz),
        anneau_octogone_xz(-0.078, 0.042, 0.052, centre_xz),
        anneau_octogone_xz(-0.050, 0.046, 0.056, centre_xz),
    ]
    ajouter_loft_ferme(
        bm,
        anneaux_dome,
        idx["legendaire"],
        mat_par_bande=[idx["acier"], idx["legendaire"], idx["legendaire"]],
        mat_cap_bas=idx["acier"],
    )

    # Grille acoustique blindée en avant du haut-parleur (bord extérieur à Y = -0,130 exact).
    for z_bar in (1.112, 1.174, 1.246, 1.308):
        ajouter_boite(bm, (0.0, -0.124, z_bar), (0.214, 0.012, 0.014), idx["fer"])
    for sx in (-1.0, 1.0):
        ajouter_boite(bm, (sx * 0.062, -0.121, 1.210), (0.012, 0.010, 0.228), idx["acier"])

    # 5. Face arrière (+Y) : baie à trois lampes froides sur platine de socles et sous arceaux.
    ajouter_anneau_cadre_xz(
        bm, centre_xz, +0.104, +0.119, 0.098, 0.132, 0.132, 0.184, idx["acier"]
    )
    # Platine de socles en acier givré ancrant les trois lampes froides au châssis.
    ajouter_boite(bm, (0.0, +0.078, 1.100), (0.172, 0.060, 0.036), idx["acier"])

    # Trois lampes froides verticales (grande lampe de puissance centrale + deux préamplis latéraux).
    lampes = [
        (0.000, 1.106, 1.318, 0.023),
        (-0.056, 1.112, 1.288, 0.018),
        (+0.056, 1.112, 1.288, 0.018),
    ]
    for lx, z_bas, z_haut, r in lampes:
        h = z_haut - z_bas
        anneaux_lampe = [
            anneau_polygone_xy(z_bas, r * 1.12, r * 1.12, 8, centre_xy=(lx, +0.084)),
            anneau_polygone_xy(z_bas + h * 0.16, r * 1.08, r * 1.08, 8, centre_xy=(lx, +0.084)),
            anneau_polygone_xy(z_bas + h * 0.26, r * 0.98, r * 0.98, 8, centre_xy=(lx, +0.084)),
            anneau_polygone_xy(z_haut - h * 0.14, r * 0.96, r * 0.96, 8, centre_xy=(lx, +0.084)),
            anneau_polygone_xy(z_haut, r * 0.48, r * 0.48, 8, centre_xy=(lx, +0.084)),
        ]
        ajouter_loft_ferme(
            bm,
            anneaux_lampe,
            idx["legendaire"],
            mat_par_bande=[idx["acier"], idx["glacier"], idx["legendaire"], idx["legendaire"]],
            mat_cap_bas=idx["acier"],
            mat_cap_haut=idx["legendaire"],
            smooth_cotes=True,
        )

    # Deux arceaux de protection blindés au-dessus des lampes (crête arrière à Y = +0,130 exact).
    for z_arc in (1.158, 1.262):
        arc_pts = [
            (-0.118, +0.104, z_arc),
            (-0.072, +0.1235, z_arc),
            (+0.072, +0.1235, z_arc),
            (+0.118, +0.104, z_arc),
        ]
        # Section carrée (4 pans à 45°) : 0,1235 + 0,0092 * cos(45°) = +0,1300 exact.
        ajouter_tube_courbe(bm, arc_pts, rayon=0.0092, segments=4, mat_idx=idx["fer"], smooth=False)

    # 6. Couronne d'ailettes de dissipateur thermique au sommet (pointe exacte à Z = 1,550).
    # Crête centrale en acier givré (Z = 1,410 à Z = 1,550).
    ajouter_boite(
        bm,
        (0.0, 0.0, 1.480),
        (0.026, 0.112, 0.140),
        idx["acier"],
        echelle_haut=(0.35, 0.36),
    )
    # Noyau condensateur lumineux logé entre les ailettes de la couronne.
    ajouter_boite(
        bm,
        (0.0, 0.0, 1.448),
        (0.068, 0.076, 0.068),
        idx["legendaire"],
        echelle_haut=(0.72, 0.72),
    )
    # Deux paires d'ailettes de dissipateur thermique en éventail.
    for sx in (-1.0, 1.0):
        ajouter_boite(
            bm,
            (sx * 0.040, 0.0, 1.464),
            (0.014, 0.118, 0.116),
            idx["fer"],
            rot_euler=(0.0, sx * math.radians(8.0), 0.0),
            echelle_haut=(0.65, 0.72),
        )
        ajouter_boite(
            bm,
            (sx * 0.070, 0.0, 1.434),
            (0.014, 0.106, 0.102),
            idx["fer"],
            rot_euler=(0.0, sx * math.radians(17.0), 0.0),
            echelle_haut=(0.65, 0.72),
        )
        # Liseré bleu glacier le long de l'épaulement thermique.
        ajouter_boite(
            bm,
            (sx * 0.054, 0.0, 1.445),
            (0.008, 0.092, 0.054),
            idx["glacier"],
            rot_euler=(0.0, sx * math.radians(12.0), 0.0),
        )
        # Ailettes de refroidissement d'épaule inférieure + verrou d'épaule supérieure.
        ajouter_boite(
            bm,
            (sx * 0.092, 0.0, 1.025),
            (0.016, 0.112, 0.076),
            idx["fer"],
            rot_euler=(0.0, -sx * math.radians(30.0), 0.0),
        )
        ajouter_boite(
            bm,
            (sx * 0.112, 0.0, 1.368),
            (0.022, 0.118, 0.044),
            idx["acier"],
            rot_euler=(0.0, sx * math.radians(32.0), 0.0),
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
            ((a[5], a[0], b[0], b[5]), mat_corps),      # talon ancré dans l'ampli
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
    """Pose un trait géométrique en relief sur les deux joues (-Y et +Y) en épousant la pente."""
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


def ajouter_liseret_gorge(
    dest: bmesh.types.BMesh,
    stations: list[tuple[float, float, float, float, float, float, float, float, float]],
    debut: int,
    fin: int,
    mat_idx: int,
    *,
    fraction_x: float = 0.80,
    largeur: float = 0.011,
) -> None:
    """Construit un rail émissif continu en relief longeant le biseau sur les deux faces de la lame."""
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
            y_out = sy * (ep + 0.005)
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
    """Double fer massif asymétrique, liserés bleu glacier, runes originales et bobine de résonance."""
    # Lame principale (+X) : grand tranchant barbu nordique (X max = +0,350, Z ∈ [0,865 ; 1,515]).
    lame_droite = [
        # (x_in, z_in, ep_in,   x_sh, z_sh, ep_sh,   x_ed, z_ed, ep_ed)
        (0.054, 1.410, 0.036, 0.252, 1.478, 0.018, 0.334, 1.515, 0.0035),
        (0.080, 1.370, 0.042, 0.268, 1.425, 0.021, 0.342, 1.452, 0.0035),
        (0.106, 1.325, 0.045, 0.278, 1.360, 0.022, 0.348, 1.376, 0.0035),
        (0.118, 1.272, 0.046, 0.282, 1.288, 0.023, 0.350, 1.298, 0.0035),
        (0.118, 1.210, 0.046, 0.282, 1.212, 0.023, 0.350, 1.212, 0.0035),
        (0.118, 1.148, 0.045, 0.278, 1.135, 0.022, 0.346, 1.125, 0.0035),
        (0.116, 1.095, 0.042, 0.268, 1.062, 0.021, 0.338, 1.045, 0.0035),
        (0.094, 1.055, 0.038, 0.256, 0.998, 0.019, 0.326, 0.972, 0.0035),
        (0.118, 1.015, 0.032, 0.244, 0.946, 0.017, 0.312, 0.916, 0.0035),
        (0.165, 0.972, 0.025, 0.242, 0.914, 0.014, 0.296, 0.880, 0.0035),
        (0.218, 0.940, 0.018, 0.250, 0.892, 0.011, 0.278, 0.865, 0.0035),
    ]
    ajouter_lame_sculptee(bm, lame_droite, idx["fer"], idx["acier"])
    ajouter_liseret_gorge(bm, lame_droite, 1, 8, idx["glacier"], fraction_x=0.82, largeur=0.011)

    # Contre-lame (-X) : lame crantée cyber-nordique avec échancrure acoustique centrale (X min = -0,350).
    lame_gauche = [
        (-0.054, 1.410, 0.036, -0.244, 1.460, 0.018, -0.330, 1.488, 0.0035),
        (-0.080, 1.370, 0.042, -0.270, 1.404, 0.021, -0.348, 1.415, 0.0035),
        (-0.106, 1.325, 0.045, -0.272, 1.344, 0.022, -0.344, 1.348, 0.0035),
        (-0.118, 1.284, 0.046, -0.254, 1.290, 0.022, -0.312, 1.292, 0.0035),
        (-0.118, 1.245, 0.046, -0.212, 1.245, 0.022, -0.256, 1.245, 0.0035),
        (-0.118, 1.198, 0.046, -0.212, 1.198, 0.022, -0.256, 1.198, 0.0035),
        (-0.116, 1.152, 0.045, -0.256, 1.148, 0.022, -0.322, 1.146, 0.0035),
        (-0.114, 1.105, 0.042, -0.278, 1.094, 0.021, -0.350, 1.084, 0.0035),
        (-0.094, 1.055, 0.038, -0.254, 1.036, 0.019, -0.324, 1.020, 0.0035),
        (-0.072, 1.015, 0.032, -0.216, 0.992, 0.016, -0.272, 0.978, 0.0035),
        (-0.106, 0.985, 0.026, -0.178, 0.964, 0.014, -0.214, 0.955, 0.0035),
    ]
    ajouter_lame_sculptee(bm, lame_gauche, idx["fer"], idx["acier"])
    ajouter_liseret_gorge(bm, lame_gauche, 1, 3, idx["glacier"], fraction_x=0.80, largeur=0.010)
    ajouter_liseret_gorge(bm, lame_gauche, 6, 9, idx["glacier"], fraction_x=0.80, largeur=0.010)

    # Bobine de résonance lumineuse (#9E7AFF) logée dans l'échancrure acoustique de la contre-lame (-X).
    anneaux_bobine = [
        anneau_polygone_xy(1.142, 0.016, 0.016, 8, centre_xy=(-0.276, 0.0)),
        anneau_polygone_xy(1.298, 0.016, 0.016, 8, centre_xy=(-0.276, 0.0)),
    ]
    ajouter_loft_ferme(bm, anneaux_bobine, idx["legendaire"], smooth_cotes=True)
    for z_sp in (1.186, 1.254):
        anneaux_spire = [
            anneau_polygone_xy(z_sp - 0.009, 0.025, 0.025, 8, centre_xy=(-0.276, 0.0)),
            anneau_polygone_xy(z_sp + 0.009, 0.025, 0.025, 8, centre_xy=(-0.276, 0.0)),
        ]
        ajouter_loft_ferme(bm, anneaux_spire, idx["acier"])

    # Runes nordiques originales (motif d'onde résonante) gravées en relief sur les joues de la lame droite (+X).
    traits_droite = [
        ((0.200, 1.078), (0.200, 1.345), 0.011, idx["legendaire"]),  # hampe runique verticale
        ((0.200, 1.242), (0.240, 1.306), 0.010, idx["legendaire"]),  # branche supérieure droite
        ((0.200, 1.292), (0.166, 1.236), 0.010, idx["legendaire"]),  # branche supérieure gauche
        ((0.200, 1.178), (0.240, 1.114), 0.010, idx["legendaire"]),  # branche inférieure droite
        ((0.200, 1.132), (0.166, 1.186), 0.010, idx["legendaire"]),  # branche inférieure gauche
        ((0.168, 1.352), (0.232, 1.352), 0.012, idx["acier"]),       # barrette de bobine haute
        ((0.168, 1.070), (0.232, 1.070), 0.012, idx["acier"]),       # barrette de bobine basse
    ]
    for p0, p1, larg, m in traits_droite:
        ajouter_trait_sur_joue(bm, p0, p1, larg, lame_droite, m)

    # Runes harmoniques originales gravées sur les joues de la contre-lame (-X), reliées à la bobine.
    traits_gauche = [
        ((-0.174, 1.118), (-0.174, 1.326), 0.010, idx["glacier"]),     # conducteur vertical harmonique
        ((-0.164, 1.278), (-0.226, 1.348), 0.010, idx["legendaire"]),  # branche runique haute
        ((-0.164, 1.164), (-0.226, 1.094), 0.010, idx["legendaire"]),  # branche runique basse
        ((-0.156, 1.222), (-0.205, 1.222), 0.014, idx["acier"]),       # pont inductif sur joue
    ]
    for p0, p1, larg, m in traits_gauche:
        ajouter_trait_sur_joue(bm, p0, p1, larg, lame_gauche, m)
    # Broche de liaison 3D traversant le fond de l'échancrure vers la bobine de résonance.
    ajouter_boite(bm, (-0.242, 0.0, 1.222), (0.064, 0.022, 0.022), idx["acier"])


# ----------------------------------------------------------- assemblage principal
def construire_hache() -> bpy.types.Object:
    """Assemble la Hache du grand ampli dans un maillage propre, étanche et prêt pour Unity 6."""
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    mats, idx = creer_palette()
    bm = bmesh.new()

    construire_pommeau_jack(bm, idx)
    construire_manche_et_cables(bm, idx)
    construire_coeur_ampli(bm, idx)
    construire_lames_et_runes(bm, idx)

    mesh = bpy.data.meshes.new("HacheDuGrandAmpli_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    for mat in mats:
        mesh.materials.append(mat)
    mesh.update()

    obj = bpy.data.objects.new("HacheDuGrandAmpli", mesh)
    scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    return obj


if __name__ == "__main__":
    construire_hache()
