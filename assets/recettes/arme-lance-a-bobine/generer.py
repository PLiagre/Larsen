"""Générateur procédural Blender 5.2 LTS de l'arme rare « Lance à bobine ».

Construit une arme d'hast viking électro stylisée (pivot au sol centré à Z = 0,
hauteur totale 1,15 m, encombrement ~0,35 × 0,23 × 1,15 m, face avant orientée -Y),
compatible avec `outils/assets/blender_pipeline.py` et l'import URP Lit Unity 6.

Contraintes respectées :
- budget maillage largement sous 3 500 triangles (classe `arme`) ;
- géométries fermées (manifold) et épaisseurs non nulles (> 1 mm) pour survivre
  proprement au nettoyage `remove_doubles(0.0001)` et au recalcul des normales ;
- aucun matériau Principled BSDF ni émissif dans la plage HSV du danger ennemi
  (patine métallique désaturée S = 0,324 < 0,38 et V = 0,34 < 0,36, teinte 32,7° ;
  cuir sombre S = 0,20, V = 0,15 ; émissifs strictement bleu électrique 212,6°).
"""

from __future__ import annotations

import math
import bpy
import bmesh
from mathutils import Euler, Matrix, Vector


# --------------------------------------------------------------- matériaux PBR
def creer_materiau(
    nom: str,
    couleur: tuple[float, float, float],
    *,
    metallique: float = 0.0,
    rugosite: float = 0.5,
    emission: tuple[float, float, float] | None = None,
    force_emission: float = 0.0,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF autonome et règle aussi son affichage
    Workbench afin que l'aperçu 3/4 reflète fidèlement la palette."""
    mat = bpy.data.materials.new(name=nom)
    if not mat.use_nodes:
        mat.use_nodes = True
    arbre = mat.node_tree
    bsdf = next((n for n in arbre.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        arbre.nodes.clear()
        bsdf = arbre.nodes.new(type="ShaderNodeBsdfPrincipled")
        sortie = arbre.nodes.new(type="ShaderNodeOutputMaterial")
        arbre.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

    rgba = (float(couleur[0]), float(couleur[1]), float(couleur[2]), 1.0)
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Metallic"].default_value = float(metallique)
    bsdf.inputs["Roughness"].default_value = float(rugosite)

    if emission is not None and force_emission > 0.0:
        em_rgba = (float(emission[0]), float(emission[1]), float(emission[2]), 1.0)
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = em_rgba
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = float(force_emission)
    else:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (0.0, 0.0, 0.0, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0

    mat.diffuse_color = rgba
    mat.metallic = float(metallique)
    mat.roughness = float(rugosite)
    return mat


def preparer_palette() -> dict[str, bpy.types.Material]:
    """Construit la palette froide nordique / industrielle + accents rares bleus."""
    bleu_rare = (0.30, 0.62, 1.00)
    return {
        "acier": creer_materiau(
            "LanceBobine_AcierFroid",
            (0.34, 0.40, 0.47),
            metallique=0.86,
            rugosite=0.34,
        ),
        "tranchant": creer_materiau(
            "LanceBobine_TranchantClair",
            (0.58, 0.65, 0.74),
            metallique=0.94,
            rugosite=0.20,
        ),
        "fer": creer_materiau(
            "LanceBobine_FerSombre",
            (0.13, 0.16, 0.20),
            metallique=0.78,
            rugosite=0.50,
        ),
        "cuir": creer_materiau(
            "LanceBobine_CuirLaniere",
            (0.15, 0.13, 0.12),
            metallique=0.04,
            rugosite=0.82,
        ),
        "bobine": creer_materiau(
            "LanceBobine_BobinePatinee",
            (0.34, 0.29, 0.23),
            metallique=0.88,
            rugosite=0.36,
        ),
        "isolant": creer_materiau(
            "LanceBobine_IsolantArdoise",
            (0.17, 0.22, 0.29),
            metallique=0.12,
            rugosite=0.42,
        ),
        "lueur": creer_materiau(
            "LanceBobine_LueurElectrique",
            bleu_rare,
            metallique=0.10,
            rugosite=0.15,
            emission=bleu_rare,
            force_emission=2.4,
        ),
    }


# ----------------------------------------------------------- primitives bmesh
def creer_objet_bmesh(
    nom: str,
    bm: bmesh.types.BMesh,
    materiaux: list[bpy.types.Material],
) -> bpy.types.Object:
    """Finalise un BMesh en objet Blender lié à la scène avec ses matériaux."""
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(nom)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    obj = bpy.data.objects.new(nom, mesh)
    for mat in materiaux:
        obj.data.materials.append(mat)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def _face_sure(
    bm: bmesh.types.BMesh,
    sommets: list[bmesh.types.BMVert],
    *,
    mat_idx: int = 0,
    smooth: bool = False,
) -> bmesh.types.BMFace | None:
    try:
        face = bm.faces.new(sommets)
    except ValueError:
        return None
    face.material_index = mat_idx
    face.smooth = smooth
    return face


def ajouter_loft(
    bm: bmesh.types.BMesh,
    anneaux: list[list[tuple[float, float, float]]],
    *,
    fermer_bas: bool = True,
    fermer_haut: bool = True,
    sommet_haut: tuple[float, float, float] | None = None,
    mat_idx: int = 0,
    mats_par_cote: list[int] | None = None,
    smooth: bool = False,
    smooth_caps: bool = False,
) -> None:
    """Relie une pile d'anneaux de même longueur en volume fermé propre."""
    if len(anneaux) < 2:
        return
    n = len(anneaux[0])
    anneaux_v = [[bm.verts.new(p) for p in anneau] for anneau in anneaux]

    for k in range(len(anneaux_v) - 1):
        r0 = anneaux_v[k]
        r1 = anneaux_v[k + 1]
        for i in range(n):
            j = (i + 1) % n
            m = mats_par_cote[i] if mats_par_cote is not None else mat_idx
            _face_sure(bm, [r0[i], r0[j], r1[j], r1[i]], mat_idx=m, smooth=smooth)

    if fermer_bas:
        _face_sure(bm, list(reversed(anneaux_v[0])), mat_idx=mat_idx, smooth=smooth_caps)

    if sommet_haut is not None:
        v_apex = bm.verts.new(sommet_haut)
        r_fin = anneaux_v[-1]
        for i in range(n):
            j = (i + 1) % n
            m = mats_par_cote[i] if mats_par_cote is not None else mat_idx
            _face_sure(bm, [r_fin[i], r_fin[j], v_apex], mat_idx=m, smooth=smooth)
    elif fermer_haut:
        _face_sure(bm, list(anneaux_v[-1]), mat_idx=mat_idx, smooth=smooth_caps)


def ajouter_prisme_polygonal(
    bm: bmesh.types.BMesh,
    profil: list[tuple[float, float, float]],
    *,
    n_cotes: int = 8,
    phase_rad: float = math.pi / 8.0,
    centre: tuple[float, float] = (0.0, 0.0),
    pente_x: float = 0.0,
    pente_y: float = 0.0,
    mat_idx: int = 0,
    smooth: bool = False,
) -> None:
    """Construit un prisme profilé le long de Z à partir de tuples (z, rx, ry)."""
    cx, cy = centre
    anneaux: list[list[tuple[float, float, float]]] = []
    for z, rx, ry in profil:
        anneau = []
        for i in range(n_cotes):
            ang = phase_rad + (2.0 * math.pi * i) / n_cotes
            dx = rx * math.cos(ang)
            dy = ry * math.sin(ang)
            anneau.append((cx + dx, cy + dy, z + dx * pente_x + dy * pente_y))
        anneaux.append(anneau)
    ajouter_loft(bm, anneaux, mat_idx=mat_idx, smooth=smooth, smooth_caps=False)


def ajouter_boite(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    demi_tailles: tuple[float, float, float],
    *,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    taper_haut: tuple[float, float] = (1.0, 1.0),
    mat_idx: int = 0,
    smooth: bool = False,
) -> None:
    """Ajoute un bloc orienté (éventuellement effilé vers son sommet local +Z)."""
    hx, hy, hz = demi_tailles
    tx, ty = taper_haut
    mat_xform = Matrix.Translation(Vector(centre)) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()

    bas = [
        (-hx, -hy, -hz),
        (+hx, -hy, -hz),
        (+hx, +hy, -hz),
        (-hx, +hy, -hz),
    ]
    haut = [
        (-hx * tx, -hy * ty, +hz),
        (+hx * tx, -hy * ty, +hz),
        (+hx * tx, +hy * ty, +hz),
        (-hx * tx, +hy * ty, +hz),
    ]
    anneaux = [
        [tuple(mat_xform @ Vector(p)) for p in bas],
        [tuple(mat_xform @ Vector(p)) for p in haut],
    ]
    ajouter_loft(bm, anneaux, mat_idx=mat_idx, smooth=smooth)


def ajouter_boite_biseautee(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    demi_tailles: tuple[float, float, float],
    *,
    chanfrein: float = 0.005,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    mat_idx: int = 0,
) -> None:
    """Bloc industriel chanfreiné sur ses arêtes hautes et basses (silhouette nette)."""
    hx, hy, hz = demi_tailles
    c = min(chanfrein, hx * 0.35, hy * 0.35, hz * 0.35)
    mat_xform = Matrix.Translation(Vector(centre)) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()

    coupes = [
        (-hz, hx - c, hy - c),
        (-hz + c, hx, hy),
        (+hz - c, hx, hy),
        (+hz, hx - c, hy - c),
    ]
    anneaux = []
    for z, rx, ry in coupes:
        pts = [(-rx, -ry, z), (+rx, -ry, z), (+rx, +ry, z), (-rx, +ry, z)]
        anneaux.append([tuple(mat_xform @ Vector(p)) for p in pts])
    ajouter_loft(bm, anneaux, mat_idx=mat_idx, smooth=False)


def ajouter_barre_entre(
    bm: bmesh.types.BMesh,
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    demi_largeur: float,
    demi_epaisseur: float,
    *,
    mat_idx: int = 0,
) -> None:
    """Relie deux points 3D par une barre rectangulaire proprement orientée."""
    v0, v1 = Vector(p0), Vector(p1)
    axe = v1 - v0
    longueur = axe.length
    if longueur < 1e-5:
        return
    z_dir = axe / longueur
    ref = Vector((0.0, 1.0, 0.0)) if abs(z_dir.y) < 0.9 else Vector((1.0, 0.0, 0.0))
    x_dir = ref.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()

    coins = [
        (-demi_largeur, -demi_epaisseur),
        (+demi_largeur, -demi_epaisseur),
        (+demi_largeur, +demi_epaisseur),
        (-demi_largeur, +demi_epaisseur),
    ]
    anneaux = [
        [tuple(v0 + x_dir * u + y_dir * v) for u, v in coins],
        [tuple(v1 + x_dir * u + y_dir * v) for u, v in coins],
    ]
    ajouter_loft(bm, anneaux, mat_idx=mat_idx, smooth=False)


def ajouter_gravure_lame(
    bm: bmesh.types.BMesh,
    p0_xz: tuple[float, float],
    dy0: float,
    p1_xz: tuple[float, float],
    dy1: float,
    demi_largeur: float,
    *,
    mat_idx: int = 0,
) -> None:
    """Incruste une gravure runique effilée suivant l'épaisseur biseautée de la lame."""
    x0, z0 = p0_xz
    x1, z1 = p1_xz
    dx, dz = x1 - x0, z1 - z0
    longueur = math.hypot(dx, dz)
    if longueur < 1e-5:
        return
    # Normale dans le plan XZ perpendiculaire à la gravure.
    nx, nz = -dz / longueur, dx / longueur
    anneaux = [
        [
            (x0 - nx * demi_largeur, -dy0, z0 - nz * demi_largeur),
            (x0 + nx * demi_largeur, -dy0, z0 + nz * demi_largeur),
            (x0 + nx * demi_largeur, +dy0, z0 + nz * demi_largeur),
            (x0 - nx * demi_largeur, +dy0, z0 - nz * demi_largeur),
        ],
        [
            (x1 - nx * demi_largeur, -dy1, z1 - nz * demi_largeur),
            (x1 + nx * demi_largeur, -dy1, z1 + nz * demi_largeur),
            (x1 + nx * demi_largeur, +dy1, z1 + nz * demi_largeur),
            (x1 - nx * demi_largeur, +dy1, z1 - nz * demi_largeur),
        ],
    ]
    ajouter_loft(bm, anneaux, mat_idx=mat_idx, smooth=False)


def ajouter_helice(
    bm: bmesh.types.BMesh,
    centre_xy: tuple[float, float],
    z_debut: float,
    z_fin: float,
    rayon_majeur: float,
    rayon_fil: float,
    *,
    tours: float = 4.25,
    seg_par_tour: int = 8,
    n_radial: int = 5,
    phase_debut: float = 0.0,
    sens: float = 1.0,
    mat_idx: int = 0,
    smooth: bool = True,
) -> None:
    """Construit une bobine hélicoïdale continue et fermée sans torsion de repère."""
    cx, cy = centre_xy
    nb_pas = max(8, int(round(tours * seg_par_tour)))
    angle_total = 2.0 * math.pi * tours * sens
    dz_total = z_fin - z_debut
    pas_par_rad = dz_total / abs(angle_total)

    anneaux: list[list[tuple[float, float, float]]] = []
    for k in range(nb_pas + 1):
        u = k / nb_pas
        theta = phase_debut + angle_total * u
        ct, st = math.cos(theta), math.sin(theta)
        centre = Vector((cx + rayon_majeur * ct, cy + rayon_majeur * st, z_debut + dz_total * u))

        normale = Vector((ct, st, 0.0))
        tangente = Vector((-rayon_majeur * st * sens, rayon_majeur * ct * sens, pas_par_rad)).normalized()
        binormale = tangente.cross(normale).normalized()

        anneau = []
        for j in range(n_radial):
            phi = (2.0 * math.pi * j) / n_radial
            offset = normale * (rayon_fil * math.cos(phi)) + binormale * (rayon_fil * math.sin(phi))
            anneau.append(tuple(centre + offset))
        anneaux.append(anneau)

    ajouter_loft(bm, anneaux, mat_idx=mat_idx, smooth=smooth, smooth_caps=False)


def ajouter_tore_octogonal(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    rayon_majeur: float,
    rayon_mineur: float,
    *,
    n_majeur: int = 8,
    n_mineur: int = 4,
    phase_rad: float = math.pi / 8.0,
    mat_idx: int = 0,
    smooth: bool = False,
) -> None:
    """Construit un anneau torique fermé (pour les bagues d'induction lumineuses)."""
    cx, cy, cz = centre
    anneaux_v: list[list[bmesh.types.BMVert]] = []
    for i in range(n_majeur):
        theta = phase_rad + (2.0 * math.pi * i) / n_majeur
        ct, st = math.cos(theta), math.sin(theta)
        anneau_v = []
        for j in range(n_mineur):
            phi = (math.pi / 4.0) + (2.0 * math.pi * j) / n_mineur
            r = rayon_majeur + rayon_mineur * math.cos(phi)
            z = cz + rayon_mineur * math.sin(phi)
            anneau_v.append(bm.verts.new((cx + r * ct, cy + r * st, z)))
        anneaux_v.append(anneau_v)

    for i in range(n_majeur):
        r0 = anneaux_v[i]
        r1 = anneaux_v[(i + 1) % n_majeur]
        for j in range(n_mineur):
            jn = (j + 1) % n_mineur
            _face_sure(bm, [r0[j], r1[j], r1[jn], r0[jn]], mat_idx=mat_idx, smooth=smooth)


# ---------------------------------------------------- composants de la lance
def construire_sabot_ancrage(pal: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Petit sabot d'ancrage nordique sobre posé à plat sur Z = 0,000 m."""
    bm = bmesh.new()
    # 0 = fer sombre, 1 = acier froid

    # Socle octogonal biseauté posé au sol (Z = 0).
    ajouter_prisme_polygonal(
        bm,
        [
            (0.000, 0.088, 0.088),
            (0.011, 0.088, 0.088),
            (0.024, 0.070, 0.070),
        ],
        n_cotes=8,
        mat_idx=0,
    )

    # Quatre griffes d'ancrage basses à 45°, 135°, 225°, 315° pour la stabilité au sol.
    for idx in range(4):
        ang = math.radians(45.0 + 90.0 * idx)
        ca, sa = math.cos(ang), math.sin(ang)
        r_in, r_mid, r_out = 0.056, 0.112, 0.132
        largeur_in, largeur_out = 0.019, 0.011
        perp_x, perp_y = -sa, ca

        # Profil longitudinal de la griffe en 3 coupes transversales fermées.
        coupes = [
            (r_in, largeur_in, 0.028),
            (r_mid, largeur_out * 1.15, 0.018),
            (r_out, largeur_out * 0.75, 0.009),
        ]
        anneaux = []
        for r_pos, demi_l, haut_z in coupes:
            px, py = r_pos * ca, r_pos * sa
            anneaux.append([
                (px - perp_x * demi_l, py - perp_y * demi_l, 0.000),
                (px + perp_x * demi_l, py + perp_y * demi_l, 0.000),
                (px + perp_x * (demi_l * 0.78), py + perp_y * (demi_l * 0.78), haut_z),
                (px - perp_x * (demi_l * 0.78), py - perp_y * (demi_l * 0.78), haut_z),
            ])
        ajouter_loft(bm, anneaux, mat_idx=0)

    # Douille de serrage centrale du sabot.
    ajouter_prisme_polygonal(
        bm,
        [
            (0.018, 0.044, 0.044),
            (0.046, 0.040, 0.040),
            (0.064, 0.034, 0.034),
            (0.070, 0.029, 0.029),
        ],
        n_cotes=8,
        mat_idx=0,
    )

    # Bague de serrage usinée en acier froid autour de la douille basse.
    ajouter_prisme_polygonal(
        bm,
        [
            (0.044, 0.041, 0.041),
            (0.048, 0.045, 0.045),
            (0.058, 0.045, 0.045),
            (0.062, 0.039, 0.039),
        ],
        n_cotes=8,
        mat_idx=1,
    )

    # Talon octogonal de la hampe engagé dans le sabot.
    ajouter_prisme_polygonal(
        bm,
        [
            (0.056, 0.026, 0.026),
            (0.076, 0.031, 0.031),
            (0.098, 0.031, 0.031),
            (0.108, 0.025, 0.025),
        ],
        n_cotes=8,
        mat_idx=1,
    )

    return creer_objet_bmesh("SabotAncrage", bm, [pal["fer"], pal["acier"]])


def construire_hampe_octogonale(pal: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Hampe octogonale en acier froid, bagues industrielles et rails d'alimentation."""
    bm = bmesh.new()
    # 0 = acier froid, 1 = fer sombre, 2 = lueur électrique

    # Corps octogonal principal de la hampe (chevauche le talon et l'étrier inférieur).
    ajouter_prisme_polygonal(
        bm,
        [
            (0.088, 0.0235, 0.0235),
            (0.175, 0.0225, 0.0225),
            (0.445, 0.0225, 0.0225),
            (0.565, 0.0245, 0.0245),
            (0.635, 0.0290, 0.0290),
        ],
        n_cotes=8,
        mat_idx=0,
    )

    # Trois colliers de renfort octogonaux biseautés le long de la hampe.
    for z_bas, z_haut, r_ext in (
        (0.152, 0.178, 0.0305),
        (0.444, 0.470, 0.0310),
        (0.548, 0.576, 0.0330),
    ):
        ajouter_prisme_polygonal(
            bm,
            [
                (z_bas, r_ext - 0.004, r_ext - 0.004),
                (z_bas + 0.005, r_ext, r_ext),
                (z_haut - 0.005, r_ext, r_ext),
                (z_haut, r_ext - 0.004, r_ext - 0.004),
            ],
            n_cotes=8,
            mat_idx=1,
        )

    # Rails d'alimentation avant (-Y) et arrière (+Y) remontant vers les inducteurs.
    for signe_y in (-1.0, 1.0):
        ajouter_boite(
            bm,
            (0.0, signe_y * 0.0255, 0.540),
            (0.0075, 0.0048, 0.072),
            mat_idx=1,
        )
        ajouter_boite(
            bm,
            (0.0, signe_y * 0.0292, 0.540),
            (0.0032, 0.0022, 0.066),
            mat_idx=2,
        )

    return creer_objet_bmesh("HampeOctogonale", bm, [pal["acier"], pal["fer"], pal["lueur"]])


def construire_laniere_gainage(pal: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Gainage de lanières sombres inclinées et biseautées autour de la hampe."""
    bm = bmesh.new()
    # 0 = cuir lanière

    # Six bandes de cuir épaisses inclinées (lisibles à distance en caméra 3/4).
    z_depart = 0.194
    pas = 0.041
    for i in range(6):
        zc = z_depart + i * pas
        pente = 0.16 if (i % 2 == 0) else -0.14
        ajouter_prisme_polygonal(
            bm,
            [
                (zc - 0.017, 0.0245, 0.0245),
                (zc - 0.012, 0.0292, 0.0292),
                (zc + 0.012, 0.0292, 0.0292),
                (zc + 0.017, 0.0245, 0.0245),
            ],
            n_cotes=8,
            pente_x=pente,
            pente_y=0.05,
            mat_idx=0,
        )

    # Deux bagues d'arrêt en cuir aux extrémités du gainage.
    for zc in (0.179, 0.440):
        ajouter_prisme_polygonal(
            bm,
            [
                (zc - 0.006, 0.0275, 0.0275),
                (zc + 0.006, 0.0275, 0.0275),
            ],
            n_cotes=8,
            mat_idx=0,
        )

    return creer_objet_bmesh("LaniereGainage", bm, [pal["cuir"]])


def construire_douille_condensateur(pal: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Étriers industriels, douille crantée, cage du condensateur runique et arceaux."""
    bm = bmesh.new()
    # 0 = fer sombre, 1 = acier froid, 2 = isolant ardoise

    # Étrier inférieur portant les deux bobines et le condensateur (Z = 0,608..0,648).
    ajouter_boite_biseautee(bm, (0.0, 0.0, 0.628), (0.150, 0.042, 0.020), chanfrein=0.006, mat_idx=0)
    ajouter_prisme_polygonal(
        bm,
        [
            (0.598, 0.036, 0.036),
            (0.614, 0.046, 0.046),
            (0.646, 0.048, 0.048),
        ],
        n_cotes=8,
        mat_idx=0,
    )

    # Étrier supérieur reliant le sommet des bobines à la douille de lame (Z = 0,752..0,790).
    ajouter_boite_biseautee(bm, (0.0, 0.0, 0.771), (0.152, 0.042, 0.019), chanfrein=0.006, mat_idx=0)

    # Douille de lame octogonale étagée en acier froid (Z = 0,776..0,834).
    ajouter_prisme_polygonal(
        bm,
        [
            (0.774, 0.052, 0.046),
            (0.798, 0.044, 0.036),
            (0.818, 0.038, 0.030),
            (0.834, 0.032, 0.025),
        ],
        n_cotes=8,
        mat_idx=1,
    )

    # Cage blindée ajourée du condensateur runique central (X = ±0,048, Y = ±0,056, Z = 0,644..0,756).
    ajouter_boite(bm, (0.0, 0.0, 0.652), (0.048, 0.056, 0.009), mat_idx=0)
    ajouter_boite(bm, (0.0, 0.0, 0.748), (0.048, 0.056, 0.009), mat_idx=0)
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            ajouter_boite(
                bm,
                (sx * 0.040, sy * 0.047, 0.700),
                (0.0095, 0.0095, 0.054),
                mat_idx=0,
            )

    # Bagues de cerclage en acier froid encadrant le condensateur central.
    for zc in (0.664, 0.736):
        ajouter_boite(bm, (0.0, 0.0, zc), (0.051, 0.059, 0.0055), mat_idx=1)

    # Noyau diélectrique central en ardoise sombre à l'intérieur de la cage.
    ajouter_prisme_polygonal(
        bm,
        [
            (0.656, 0.036, 0.044),
            (0.744, 0.036, 0.044),
        ],
        n_cotes=8,
        mat_idx=2,
    )

    # Arceaux latéraux de protection des bobines (portent la largeur totale à ~0,348 m).
    for sx in (-1.0, 1.0):
        ajouter_boite(bm, (sx * 0.165, 0.0, 0.700), (0.009, 0.020, 0.068), mat_idx=0)
        ajouter_boite(bm, (sx * 0.154, 0.0, 0.766), (0.017, 0.022, 0.010), mat_idx=0)
        ajouter_boite(bm, (sx * 0.154, 0.0, 0.634), (0.017, 0.022, 0.010), mat_idx=0)
        # Nervure verticale en acier froid sur l'extérieur de chaque arceau.
        ajouter_boite(bm, (sx * 0.171, 0.0, 0.700), (0.0035, 0.009, 0.052), mat_idx=1)

    # Barres conductrices diagonales reliant le haut de chaque bobine à la base de la lame,
    # plus bornes d'émission octogonales surmontant l'étrier supérieur au droit des bobines.
    for sx in (-1.0, 1.0):
        ajouter_prisme_polygonal(
            bm,
            [
                (0.788, 0.022, 0.022),
                (0.806, 0.018, 0.018),
                (0.814, 0.012, 0.012),
            ],
            n_cotes=8,
            centre=(sx * 0.104, 0.0),
            mat_idx=0,
        )
        ajouter_barre_entre(
            bm,
            (sx * 0.104, 0.0, 0.785),
            (sx * 0.034, 0.0, 0.838),
            demi_largeur=0.0085,
            demi_epaisseur=0.0120,
            mat_idx=1,
        )

    return creer_objet_bmesh("DouilleCondensateur", bm, [pal["fer"], pal["acier"], pal["isolant"]])


def construire_bobines_inductrices(pal: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Deux bobines inductrices cylindriques à spires hélicoïdales métalliques patinées."""
    bm = bmesh.new()
    # 0 = bobine patinée, 1 = isolant ardoise

    for idx, sx in enumerate((-1.0, 1.0)):
        cx = sx * 0.104

        # Noyau céramique interne traversant les deux étriers.
        ajouter_prisme_polygonal(
            bm,
            [
                (0.638, 0.025, 0.025),
                (0.762, 0.025, 0.025),
            ],
            n_cotes=10,
            centre=(cx, 0.0),
            mat_idx=1,
            smooth=False,
        )

        # Flasques isolants bas et haut à chanfrein octogonal.
        for z_bas, z_haut in ((0.646, 0.659), (0.741, 0.754)):
            ajouter_prisme_polygonal(
                bm,
                [
                    (z_bas, 0.039, 0.039),
                    (z_bas + 0.003, 0.044, 0.044),
                    (z_haut - 0.003, 0.044, 0.044),
                    (z_haut, 0.039, 0.039),
                ],
                n_cotes=8,
                centre=(cx, 0.0),
                mat_idx=1,
            )

        # Spire hélicoïdale continue patinée (4,25 tours épais très lisibles en 3/4).
        ajouter_helice(
            bm,
            centre_xy=(cx, 0.0),
            z_debut=0.661,
            z_fin=0.739,
            rayon_majeur=0.0365,
            rayon_fil=0.0074,
            tours=4.25,
            seg_par_tour=8,
            n_radial=5,
            phase_debut=math.pi * idx,
            sens=1.0 if sx > 0 else -1.0,
            mat_idx=0,
            smooth=True,
        )

    return creer_objet_bmesh("BobinesInductrices", bm, [pal["bobine"], pal["isolant"]])


def construire_fer_de_lance(pal: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Fer de lance asymétrique cranté aux arêtes biseautées (hauteur 0,79..1,15 m)."""
    bm = bmesh.new()
    # 0 = acier froid (corps central), 1 = tranchant clair (biseaux aiguisés), 2 = fer sombre

    # Coupes (z, x_gauche, x_droite, x_centre, y_arete_centrale, y_epaule_biseau).
    # Bord gauche (-X) : triple crantage agressif ; bord droit (+X) : large aileron + cran profond.
    coupes_lame = [
        (0.790, -0.028, +0.028, 0.000, 0.022, 0.015),
        (0.822, -0.044, +0.052, 0.000, 0.021, 0.014),
        (0.848, -0.080, +0.082, 0.002, 0.020, 0.013),
        (0.868, -0.042, +0.094, 0.002, 0.019, 0.012),
        (0.888, -0.045, +0.056, 0.002, 0.018, 0.011),
        (0.912, -0.058, +0.074, 0.002, 0.017, 0.011),
        (0.938, -0.072, +0.068, 0.002, 0.016, 0.010),
        (0.962, -0.038, +0.058, 0.003, 0.015, 0.009),
        (0.995, -0.046, +0.048, 0.003, 0.013, 0.008),
        (1.024, -0.050, +0.038, 0.003, 0.011, 0.007),
        (1.044, -0.030, +0.032, 0.003, 0.010, 0.006),
        (1.105, -0.016, +0.018, 0.004, 0.006, 0.004),
    ]

    ep_bord = 0.0014
    anneaux: list[list[tuple[float, float, float]]] = []
    for z, xl, xr, xm, yr, ys in coupes_lame:
        xsl = xm + (xl - xm) * 0.44
        xsr = xm + (xr - xm) * 0.44
        anneaux.append([
            (xr, -ep_bord, z),   # 0 : fil droit avant
            (xr, +ep_bord, z),   # 1 : fil droit arrière
            (xsr, +ys, z),       # 2 : épaule droite arrière
            (xm, +yr, z),        # 3 : arête centrale arrière
            (xsl, +ys, z),       # 4 : épaule gauche arrière
            (xl, +ep_bord, z),   # 5 : fil gauche arrière
            (xl, -ep_bord, z),   # 6 : fil gauche avant
            (xsl, -ys, z),       # 7 : épaule gauche avant
            (xm, -yr, z),        # 8 : arête centrale avant
            (xsr, -ys, z),       # 9 : épaule droite avant
        ])

    # Les biseaux externes (0, 1, 4, 5, 6, 9) prennent l'acier clair aiguisé ; le cœur reste acier froid.
    mats_par_cote = [1, 1, 0, 0, 1, 1, 1, 0, 0, 1]
    ajouter_loft(
        bm,
        anneaux,
        fermer_bas=True,
        fermer_haut=False,
        sommet_haut=(0.004, 0.0, 1.150),
        mat_idx=0,
        mats_par_cote=mats_par_cote,
        smooth=False,
    )

    # Deux joues de maintien en fer sombre pinçant la base du fer au sortir de la douille.
    for sy in (-1.0, 1.0):
        ajouter_boite(
            bm,
            (0.0, sy * 0.023, 0.818),
            (0.020, 0.0045, 0.022),
            taper_haut=(0.65, 0.70),
            mat_idx=2,
        )

    return creer_objet_bmesh("FerDeLance", bm, [pal["acier"], pal["tranchant"], pal["fer"]])


def construire_lueur_electrique(pal: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Accents lumineux bleu électrique froid : condensateur runique, fentes d'induction et gravures."""
    bm = bmesh.new()
    # 0 = lueur électrique (RGB 0,30 / 0,62 / 1,00)

    # 1. Rune lumineuse du condensateur central, ancrée dans le noyau ardoise (faces -Y et +Y).
    for sy in (-1.0, 1.0):
        y_face = sy * 0.0425
        # Barre verticale centrale du condensateur.
        ajouter_boite(bm, (0.0, y_face, 0.700), (0.0065, 0.0045, 0.036), mat_idx=0)
        # Deux bras runiques diagonaux opposés (motif électro-nordique original).
        ajouter_barre_entre(
            bm,
            (-0.024, y_face, 0.718),
            (0.000, y_face, 0.703),
            demi_largeur=0.0045,
            demi_epaisseur=0.0045,
            mat_idx=0,
        )
        ajouter_barre_entre(
            bm,
            (0.000, y_face, 0.697),
            (+0.024, y_face, 0.682),
            demi_largeur=0.0045,
            demi_epaisseur=0.0045,
            mat_idx=0,
        )

    # 2. Fentes d'induction lumineuses visibles entre les spires de chaque bobine.
    for sx in (-1.0, 1.0):
        cx = sx * 0.104
        for ang_deg in (45.0, 135.0, 225.0, 315.0):
            ang = math.radians(ang_deg)
            fx = cx + 0.0275 * math.cos(ang)
            fy = 0.0275 * math.sin(ang)
            ajouter_boite(
                bm,
                (fx, fy, 0.700),
                (0.0038, 0.0038, 0.041),
                rot_euler=(0.0, 0.0, ang),
                mat_idx=0,
            )

        # Bague lumineuse de décharge au sommet de chaque bobine inductrice.
        ajouter_tore_octogonal(
            bm,
            (cx, 0.0, 0.793),
            rayon_majeur=0.029,
            rayon_mineur=0.0045,
            n_majeur=8,
            n_mineur=4,
            mat_idx=0,
        )

        # Fente conductrice bleu électrique le long des barres diagonales vers la lame.
        for sy in (-1.0, 1.0):
            ajouter_barre_entre(
                bm,
                (sx * 0.100, sy * 0.0115, 0.788),
                (sx * 0.038, sy * 0.0115, 0.835),
                demi_largeur=0.0028,
                demi_epaisseur=0.0022,
                mat_idx=0,
            )

    # 3. Gorge d'induction centrale traversant l'arête de la lame (légèrement saillante sur -Y et +Y).
    gorge_coupes = [
        (0.836, 0.000, 0.0055, 0.0218),
        (0.920, 0.002, 0.0048, 0.0185),
        (1.010, 0.003, 0.0036, 0.0138),
        (1.078, 0.004, 0.0018, 0.0092),
    ]
    anneaux_gorge = []
    for z, xm, dx, dy in gorge_coupes:
        anneaux_gorge.append([
            (xm - dx, -dy, z),
            (xm + dx, -dy, z),
            (xm + dx, +dy, z),
            (xm - dx, +dy, z),
        ])
    ajouter_loft(bm, anneaux_gorge, mat_idx=0)

    # 4. Gravures runiques diagonales asymétriques suivant la pente biseautée de la lame.
    gravures = [
        ((0.002, 0.858), 0.0212, (+0.044, 0.870), 0.0138),
        ((0.002, 0.916), 0.0185, (-0.036, 0.936), 0.0114),
        ((0.003, 0.974), 0.0160, (+0.027, 0.992), 0.0096),
        ((0.003, 1.006), 0.0139, (-0.024, 1.022), 0.0086),
    ]
    for p0_xz, dy0, p1_xz, dy1 in gravures:
        ajouter_gravure_lame(
            bm,
            p0_xz,
            dy0,
            p1_xz,
            dy1,
            demi_largeur=0.0028,
            mat_idx=0,
        )

    # 5. Trois plots d'arc électrique nichés au creux des crans de la lame.
    for cx, cz, dy_plot in (
        (-0.040, 0.868, 0.0042),
        (+0.054, 0.888, 0.0042),
        (-0.036, 0.962, 0.0038),
    ):
        ajouter_boite(
            bm,
            (cx, 0.0, cz),
            (0.0045, dy_plot, 0.0045),
            rot_euler=(0.0, math.radians(45.0), 0.0),
            mat_idx=0,
        )

    return creer_objet_bmesh("LueurElectrique", bm, [pal["lueur"]])


def configurer_apercu_workbench() -> None:
    """Règle le rendu Workbench pour afficher clairement les matières et arêtes."""
    scene = bpy.context.scene
    display = getattr(scene, "display", None)
    shading = getattr(display, "shading", None) if display is not None else None
    if shading is None:
        return
    for attr, valeur in (
        ("light", "STUDIO"),
        ("color_type", "MATERIAL"),
        ("show_cavity", True),
        ("cavity_type", "BOTH"),
        ("cavity_ridge_factor", 1.15),
        ("cavity_valley_factor", 1.15),
    ):
        if hasattr(shading, attr):
            try:
                setattr(shading, attr, valeur)
            except (TypeError, ValueError):
                pass


def construire_lance_a_bobine() -> None:
    """Assemble l'ensemble de l'arme « Lance à bobine » dans la scène active."""
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)

    pal = preparer_palette()
    construire_sabot_ancrage(pal)
    construire_hampe_octogonale(pal)
    construire_laniere_gainage(pal)
    construire_douille_condensateur(pal)
    construire_bobines_inductrices(pal)
    construire_fer_de_lance(pal)
    construire_lueur_electrique(pal)
    configurer_apercu_workbench()


if __name__ == "__main__":
    construire_lance_a_bobine()
