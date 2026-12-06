"""Génération procédurale Blender 5.2 LTS du talisman légendaire nordique (« Œil »).

Relique funéraire de dark fantasy nordique (« Les Refusés », champ de tertres — sans
aucun élément futuriste ni machine) construite entièrement par bmesh en un unique
maillage multi-matériaux étanche sous le budget strict de 3 000 triangles (~2 382 tris) :
- socle dressé en pierre de tertre taillée posé sur Z = 0, cerclé de deux frettes de fer
  forgé, ancré par quatre patins rivetés et prolongé par un berceau dorsal forgé ;
- deux lanières de cuir anthracite à boucles d'acier givré et une chaînette pendante
  à cinq maillons de fer forgé entrelacés ;
- trois griffes forgées à arête dorsale maintenant le double anneau incliné à 36° vers -Y ;
- double anneau runique octogonal en fer forgé froid et acier givré gravé de huit runes
  nordiques géométriques inventées en bleu glacier ;
- coupe octogonale forgée à huit nervures rayonnantes et dos d'umbo nordique portant
  un noyau « œil » en verre givré violet légendaire (#9E7AFF) à iris bleu glacier.

Contrainte de lisibilité : toutes les couleurs (base, émission et aperçu Workbench,
en espace linéaire comme en sRGB) restent strictement hors du rouge/orangé vif et du
vert spectral réservés au danger ennemi.
"""

from __future__ import annotations

import colorsys
import math

import bmesh
import bpy
from mathutils import Matrix, Vector


# Repère local de la relique inclinée de 36° vers le haut et l'avant (-Y) pour lecture 3/4.
INCLINAISON_RAD = math.radians(36.0)
CENTRE_RELIQUE = Vector((0.0, -0.010, 0.368))
EX = Vector((1.0, 0.0, 0.0))
EY = Vector((0.0, math.sin(INCLINAISON_RAD), math.cos(INCLINAISON_RAD)))
EZ = Vector((0.0, -math.cos(INCLINAISON_RAD), math.sin(INCLINAISON_RAD)))

# Indices de matériaux dans l'objet unique OeilDuTalisman.
MAT_ACIER_CLAIR = 0
MAT_FER = 1
MAT_PIERRE = 2
MAT_CUIR = 3
MAT_OEIL = 4
MAT_RUNES = 5


def vers_monde(point: Vector | tuple[float, float, float]) -> Vector:
    """Transforme un point du repère local de la relique vers le repère monde (mètres)."""
    return CENTRE_RELIQUE + EX * point[0] + EY * point[1] + EZ * point[2]


def _lineaire_vers_srgb(composante: float) -> float:
    c = min(max(float(composante), 0.0), 1.0)
    if c <= 0.0031308:
        return 12.92 * c
    return 1.055 * (c ** (1.0 / 2.4)) - 0.055


def _verifier_couleur_palette(nom: str, rgb_lin: tuple[float, float, float]) -> None:
    """Refuse toute teinte dans le rouge/orangé vif ou le vert spectral (linéaire et sRGB)."""
    for espace, rgb in (
        ("linéaire", rgb_lin),
        ("sRGB", tuple(_lineaire_vers_srgb(c) for c in rgb_lin)),
    ):
        r, g, b = (min(max(float(c), 0.0), 1.0) for c in rgb)
        h, s, v = colorsys.rgb_to_hsv(r, g, b)
        teinte = h * 360.0
        dans_rouge_orange = teinte >= 345.0 or teinte <= 47.0
        dans_vert = 70.0 <= teinte <= 190.0
        if dans_rouge_orange and s >= 0.45 and v >= 0.25:
            raise ValueError(
                f"matériau `{nom}` ({espace}) empiète sur le danger rouge/orangé : "
                f"H={teinte:.1f}°, S={s:.3f}, V={v:.3f}"
            )
        if dans_vert and s >= 0.20 and v >= 0.15:
            raise ValueError(
                f"matériau `{nom}` ({espace}) empiète sur le danger vert spectral : "
                f"H={teinte:.1f}°, S={s:.3f}, V={v:.3f}"
            )


def creer_materiau(
    nom: str,
    base_rgb: tuple[float, float, float],
    *,
    metallic: float,
    roughness: float,
    vp_rgb: tuple[float, float, float] | None = None,
    emission_rgb: tuple[float, float, float] | None = None,
    emission_strength: float = 0.0,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF convertible en URP/Lit et lisible en Workbench."""
    _verifier_couleur_palette(nom, base_rgb)
    if emission_rgb is not None and emission_strength > 0.0:
        _verifier_couleur_palette(f"{nom} (émission)", emission_rgb)
    if vp_rgb is not None:
        _verifier_couleur_palette(f"{nom} (workbench)", vp_rgb)

    mat = bpy.data.materials.new(name=nom)
    if mat.node_tree is None:
        try:
            mat.use_nodes = True
        except Exception:
            pass

    nt = mat.node_tree
    if nt is not None:
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            nt.nodes.clear()
            bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
            sortie = nt.nodes.new("ShaderNodeOutputMaterial")
            nt.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

        bsdf.inputs["Base Color"].default_value = (base_rgb[0], base_rgb[1], base_rgb[2], 1.0)
        bsdf.inputs["Metallic"].default_value = float(metallic)
        bsdf.inputs["Roughness"].default_value = float(roughness)

        cle_em = (
            "Emission Color"
            if "Emission Color" in bsdf.inputs
            else ("Emission" if "Emission" in bsdf.inputs else None)
        )
        if emission_rgb is not None and emission_strength > 0.0:
            if cle_em is not None:
                bsdf.inputs[cle_em].default_value = (
                    emission_rgb[0],
                    emission_rgb[1],
                    emission_rgb[2],
                    1.0,
                )
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = float(emission_strength)
        else:
            if cle_em is not None:
                bsdf.inputs[cle_em].default_value = (0.0, 0.0, 0.0, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = 0.0

    # Couleur viewport utilisée par le rendu aperçu Workbench.
    vc = vp_rgb if vp_rgb is not None else base_rgb
    mat.diffuse_color = (vc[0], vc[1], vc[2], 1.0)
    mat.metallic = float(metallic)
    mat.roughness = float(roughness)
    return mat


def creer_palette() -> list[bpy.types.Material]:
    """Palette froide du champ de tertres : acier givré, fer froid, pierre, cuir, glacier et violet."""
    return [
        # 0 : Acier givré clair (nervures rayonnantes, biseaux, ponts, boucles, griffes d'iris) — H ≈ 214°, S ≈ 0,24.
        creer_materiau(
            "Mat_Talisman_AcierGivreClair",
            (0.500, 0.568, 0.660),
            metallic=0.82,
            roughness=0.27,
            vp_rgb=(0.600, 0.672, 0.765),
        ),
        # 1 : Fer forgé froid (anneaux octogonaux, griffes, frettes, chaînette, dos bombé) — H ≈ 217°, S ≈ 0,29.
        creer_materiau(
            "Mat_Talisman_FerForgeFroid",
            (0.215, 0.250, 0.305),
            metallic=0.70,
            roughness=0.46,
            vp_rgb=(0.275, 0.315, 0.380),
        ),
        # 2 : Pierre de tertre sombre taillée (socle monolithique, gorge runique, fond de coupe) — H ≈ 217°, S ≈ 0,27.
        creer_materiau(
            "Mat_Talisman_PierreTertre",
            (0.140, 0.160, 0.192),
            metallic=0.05,
            roughness=0.88,
            vp_rgb=(0.200, 0.228, 0.272),
        ),
        # 3 : Cuir anthracite froid (lanières latérales sanglées et paupières d'iris) — H ≈ 219°, S ≈ 0,28.
        creer_materiau(
            "Mat_Talisman_CuirAnthracite",
            (0.088, 0.100, 0.122),
            metallic=0.04,
            roughness=0.82,
            vp_rgb=(0.125, 0.142, 0.172),
        ),
        # 4 : Noyau œil en pierre/verre givré violet légendaire (#9E7AFF) retenu — H ≈ 251°.
        creer_materiau(
            "Mat_Talisman_OeilLegendaire",
            (0.360, 0.235, 0.900),
            metallic=0.08,
            roughness=0.20,
            vp_rgb=(0.580, 0.450, 0.980),
            emission_rgb=(0.380, 0.245, 0.940),
            emission_strength=1.45,
        ),
        # 5 : Runes nordiques inventées, anneau d'iris et pupille en bleu glacier froid — H ≈ 203°.
        creer_materiau(
            "Mat_Talisman_RunesGlacier",
            (0.360, 0.740, 0.980),
            metallic=0.10,
            roughness=0.24,
            vp_rgb=(0.440, 0.820, 1.000),
            emission_rgb=(0.380, 0.780, 1.000),
            emission_strength=1.35,
        ),
    ]


def ajouter_face(bm: bmesh.types.BMesh, verts, mat_idx: int, smooth: bool) -> None:
    face = bm.faces.new(verts)
    face.material_index = mat_idx
    face.smooth = smooth


def ajouter_revolution(
    bm: bmesh.types.BMesh,
    profil_rz: list[tuple[float, float]],
    segments: int,
    mat_idx: int | list[int],
    *,
    smooth: bool | list[bool] = False,
    phase: float = 0.0,
    transform=None,
    fermer_profil: bool = False,
    cap_bas: bool = True,
    cap_haut: bool = True,
    z_cap_bas: float | None = None,
    z_cap_haut: float | None = None,
    mat_cap_bas: int | None = None,
    mat_cap_haut: int | None = None,
) -> None:
    """Construit un solide de révolution étanche autour de l'axe Z local."""
    anneaux = []
    for r, z in profil_rz:
        anneau = []
        for j in range(segments):
            ang = phase + (2.0 * math.pi * j) / segments
            pt = Vector((r * math.cos(ang), r * math.sin(ang), z))
            if transform is not None:
                pt = transform(pt)
            anneau.append(bm.verts.new(pt))
        anneaux.append(anneau)

    n_bandes = len(profil_rz) if fermer_profil else len(profil_rz) - 1
    for i in range(n_bandes):
        a0 = anneaux[i]
        a1 = anneaux[(i + 1) % len(profil_rz)]
        m = mat_idx[i] if isinstance(mat_idx, (list, tuple)) else mat_idx
        s = smooth[i] if isinstance(smooth, (list, tuple)) else smooth
        for j in range(segments):
            jn = (j + 1) % segments
            ajouter_face(bm, (a0[j], a0[jn], a1[jn], a1[j]), m, s)

    if not fermer_profil and cap_bas:
        zb = profil_rz[0][1] if z_cap_bas is None else z_cap_bas
        pt = Vector((0.0, 0.0, zb))
        if transform is not None:
            pt = transform(pt)
        vc = bm.verts.new(pt)
        mb = (
            mat_cap_bas
            if mat_cap_bas is not None
            else (mat_idx[0] if isinstance(mat_idx, (list, tuple)) else mat_idx)
        )
        sb = smooth[0] if isinstance(smooth, (list, tuple)) else smooth
        for j in range(segments):
            jn = (j + 1) % segments
            ajouter_face(bm, (vc, anneaux[0][jn], anneaux[0][j]), mb, sb)

    if not fermer_profil and cap_haut:
        zt = profil_rz[-1][1] if z_cap_haut is None else z_cap_haut
        pt = Vector((0.0, 0.0, zt))
        if transform is not None:
            pt = transform(pt)
        vc = bm.verts.new(pt)
        mt = (
            mat_cap_haut
            if mat_cap_haut is not None
            else (mat_idx[-1] if isinstance(mat_idx, (list, tuple)) else mat_idx)
        )
        st = smooth[-1] if isinstance(smooth, (list, tuple)) else smooth
        for j in range(segments):
            jn = (j + 1) % segments
            ajouter_face(bm, (vc, anneaux[-1][j], anneaux[-1][jn]), mt, st)


def ajouter_boite(
    bm: bmesh.types.BMesh,
    centre: Vector | tuple[float, float, float],
    taille_xyz: tuple[float, float, float],
    mat_idx: int,
    *,
    rot: Matrix | None = None,
    effilement_haut: tuple[float, float] = (1.0, 1.0),
    smooth: bool = False,
    transform=None,
) -> None:
    """Ajoute un bloc biseauté fermé à 6 quads (12 triangles)."""
    hx, hy, hz = taille_xyz[0] * 0.5, taille_xyz[1] * 0.5, taille_xyz[2] * 0.5
    tx, ty = effilement_haut
    coins_loc = (
        (-hx, -hy, -hz),
        (hx, -hy, -hz),
        (hx, hy, -hz),
        (-hx, hy, -hz),
        (-hx * tx, -hy * ty, hz),
        (hx * tx, -hy * ty, hz),
        (hx * tx, hy * ty, hz),
        (-hx * tx, hy * ty, hz),
    )
    c_vec = Vector(centre)
    verts = []
    for cl in coins_loc:
        v = Vector(cl)
        if rot is not None:
            v = rot @ v
        v = c_vec + v
        if transform is not None:
            v = transform(v)
        verts.append(bm.verts.new(v))

    faces_idx = (
        (0, 3, 2, 1),
        (4, 5, 6, 7),
        (0, 1, 5, 4),
        (2, 3, 7, 6),
        (3, 0, 4, 7),
        (1, 2, 6, 5),
    )
    for fi in faces_idx:
        ajouter_face(bm, (verts[fi[0]], verts[fi[1]], verts[fi[2]], verts[fi[3]]), mat_idx, smooth)


def ajouter_nervure_tri(
    bm: bmesh.types.BMesh,
    p_debut: Vector,
    p_fin: Vector,
    dir_haut: Vector,
    demi_largeur: float,
    hauteur: float,
    mat_idx: int,
    *,
    smooth: bool = False,
    transform=None,
) -> None:
    """Ajoute une nervure forgée fermée à section triangulaire (8 triangles)."""
    axe = (p_fin - p_debut).normalized()
    haut = (dir_haut - axe * dir_haut.dot(axe)).normalized()
    cote = axe.cross(haut).normalized()

    pts = (
        p_debut - cote * demi_largeur,
        p_debut + cote * demi_largeur,
        p_debut + haut * hauteur,
        p_fin - cote * demi_largeur,
        p_fin + cote * demi_largeur,
        p_fin + haut * hauteur,
    )
    verts = [bm.verts.new(transform(p) if transform is not None else p) for p in pts]
    s_l, s_r, s_t, e_l, e_r, e_t = verts
    ajouter_face(bm, (s_l, e_l, e_t, s_t), mat_idx, smooth)
    ajouter_face(bm, (e_r, s_r, s_t, e_t), mat_idx, smooth)
    ajouter_face(bm, (s_r, e_r, e_l, s_l), mat_idx, smooth)
    ajouter_face(bm, (s_l, s_t, s_r), mat_idx, smooth)
    ajouter_face(bm, (e_r, e_t, e_l), mat_idx, smooth)


def ajouter_bipyramide(
    bm: bmesh.types.BMesh,
    centre: Vector | tuple[float, float, float],
    rayons_xyz: tuple[float, float, float],
    mat_idx: int,
    *,
    smooth: bool = False,
    transform=None,
) -> None:
    """Ajoute un losange facetté étanche à 8 triangles (pupille runique)."""
    c = Vector(centre)
    rx, ry, rz = rayons_xyz
    pts = (
        c + Vector((rx, 0.0, 0.0)),
        c + Vector((-rx, 0.0, 0.0)),
        c + Vector((0.0, ry, 0.0)),
        c + Vector((0.0, -ry, 0.0)),
        c + Vector((0.0, 0.0, rz)),
        c + Vector((0.0, 0.0, -rz)),
    )
    vxp, vxm, vyp, vym, vzp, vzm = [
        bm.verts.new(transform(p) if transform is not None else p) for p in pts
    ]
    for tri in (
        (vzp, vxp, vyp),
        (vzp, vyp, vxm),
        (vzp, vxm, vym),
        (vzp, vym, vxp),
        (vzm, vyp, vxp),
        (vzm, vxm, vyp),
        (vzm, vym, vxm),
        (vzm, vxp, vym),
    ):
        ajouter_face(bm, tri, mat_idx, smooth)


def repere_transport_parallele(
    points: list[Vector],
    normale_initiale: Vector | None = None,
) -> list[tuple[Vector, Vector, Vector]]:
    """Calcule des repères (tangente, normale, binormale) sans torsion le long d'une courbe."""
    n_pts = len(points)
    tangentes: list[Vector] = []
    for i in range(n_pts):
        if i == 0:
            t = points[1] - points[0]
        elif i == n_pts - 1:
            t = points[-1] - points[-2]
        else:
            t = points[i + 1] - points[i - 1]
        tangentes.append(t.normalized() if t.length > 1e-8 else Vector((0.0, 0.0, 1.0)))

    t0 = tangentes[0]
    if normale_initiale is not None:
        n = normale_initiale - t0 * normale_initiale.dot(t0)
        if n.length > 1e-8:
            n = n.normalized()
        else:
            normale_initiale = None
    if normale_initiale is None:
        ref = Vector((1.0, 0.0, 0.0)) if abs(t0.x) < 0.8 else Vector((0.0, 1.0, 0.0))
        n = t0.cross(ref).normalized()
    b = t0.cross(n).normalized()

    reperes = [(t0, n, b)]
    for i in range(1, n_pts):
        t_prec = tangentes[i - 1]
        t_cour = tangentes[i]
        rot = t_prec.rotation_difference(t_cour)
        n = rot @ n
        n = n - t_cour * n.dot(t_cour)
        if n.length > 1e-8:
            n = n.normalized()
        else:
            ref = Vector((1.0, 0.0, 0.0)) if abs(t_cour.x) < 0.8 else Vector((0.0, 1.0, 0.0))
            n = t_cour.cross(ref).normalized()
        b = t_cour.cross(n).normalized()
        reperes.append((t_cour, n, b))
    return reperes


def ajouter_tube_profile(
    bm: bmesh.types.BMesh,
    points: list[Vector],
    rayons: list[float],
    mat_idx: int,
    *,
    cotes: int = 4,
    profil_nb: list[tuple[float, float]] | None = None,
    normale_initiale: Vector | None = None,
    prolongement_pointe: float = 0.0,
    smooth: bool = False,
) -> list[tuple[Vector, Vector, Vector]]:
    """Extrude une griffe, une lanière ou une tige étanche le long d'une polyligne 3D."""
    reperes = repere_transport_parallele(points, normale_initiale=normale_initiale)
    if profil_nb is None:
        profil_nb = [
            (math.cos(2.0 * math.pi * j / cotes), math.sin(2.0 * math.pi * j / cotes))
            for j in range(cotes)
        ]
    nb = len(profil_nb)

    anneaux = []
    for pt, r, (_, n, b) in zip(points, rayons, reperes):
        anneau = []
        for un, ub in profil_nb:
            anneau.append(bm.verts.new(pt + (n * un + b * ub) * r))
        anneaux.append(anneau)

    for k in range(len(points) - 1):
        a0, a1 = anneaux[k], anneaux[k + 1]
        for j in range(nb):
            jn = (j + 1) % nb
            ajouter_face(bm, (a0[j], a0[jn], a1[jn], a1[j]), mat_idx, smooth)

    v_debut = bm.verts.new(points[0])
    for j in range(nb):
        jn = (j + 1) % nb
        ajouter_face(bm, (v_debut, anneaux[0][jn], anneaux[0][j]), mat_idx, smooth)

    t_fin = reperes[-1][0]
    v_fin = bm.verts.new(points[-1] + t_fin * prolongement_pointe)
    for j in range(nb):
        jn = (j + 1) % nb
        ajouter_face(bm, (v_fin, anneaux[-1][j], anneaux[-1][jn]), mat_idx, smooth)
    return reperes


def bezier_cubique(
    p0: Vector, p1: Vector, p2: Vector, p3: Vector, segments: int
) -> list[Vector]:
    """Échantillonne une courbe de Bézier cubique en `segments + 1` points."""
    pts = []
    for i in range(segments + 1):
        u = i / segments
        w = 1.0 - u
        pts.append(
            p0 * (w * w * w)
            + p1 * (3.0 * w * w * u)
            + p2 * (3.0 * w * u * u)
            + p3 * (u * u * u)
        )
    return pts


def ajouter_maillon_chaine(
    bm: bmesh.types.BMesh,
    centre: Vector,
    axe_u: Vector,
    axe_v: Vector,
    *,
    rayon_long: float = 0.028,
    rayon_court: float = 0.017,
    rayon_fil: float = 0.006,
    mat_idx: int = MAT_FER,
    segments_boucle: int = 6,
) -> None:
    """Construit un maillon de chaîne forgé étanche (tore polygonal allongé, 48 triangles)."""
    u = axe_u.normalized()
    v = (axe_v - u * axe_v.dot(u)).normalized()
    w = u.cross(v).normalized()

    anneaux = []
    for k in range(segments_boucle):
        ang = (2.0 * math.pi * k) / segments_boucle
        ca, sa = math.cos(ang), math.sin(ang)
        p_boucle = centre + u * (rayon_long * ca) + v * (rayon_court * sa)
        rad = (u * (ca / rayon_long) + v * (sa / rayon_court)).normalized()
        anneau = []
        for j in range(4):
            phi = (math.pi * 0.5) * j
            pt = p_boucle + (rad * math.cos(phi) + w * math.sin(phi)) * rayon_fil
            anneau.append(bm.verts.new(pt))
        anneaux.append(anneau)

    for k in range(segments_boucle):
        a0 = anneaux[k]
        a1 = anneaux[(k + 1) % segments_boucle]
        for j in range(4):
            jn = (j + 1) % 4
            ajouter_face(bm, (a0[j], a0[jn], a1[jn], a1[j]), mat_idx, False)


def construire_socle_pierre_forgee(bm: bmesh.types.BMesh) -> None:
    """Construit le socle dressé en pierre de tertre taillée, ses frettes et son berceau forgé."""
    phase_oct = math.pi / 8.0

    # Monolithe octogonal taillé en pierre de tertre posé exactement sur Z = 0,
    # avec épaulement net dégageant la frette basse et gorge runique bleu glacier au centre.
    profil_pierre = [
        (0.194, 0.000),
        (0.188, 0.036),
        (0.146, 0.062),
        (0.112, 0.066),
        (0.104, 0.106),
        (0.098, 0.110),
        (0.098, 0.122),
        (0.104, 0.126),
        (0.102, 0.166),
        (0.088, 0.172),
    ]
    mats_pierre = [
        MAT_PIERRE,
        MAT_PIERRE,
        MAT_PIERRE,
        MAT_PIERRE,
        MAT_PIERRE,
        MAT_RUNES,
        MAT_PIERRE,
        MAT_PIERRE,
        MAT_PIERRE,
    ]
    ajouter_revolution(
        bm,
        profil_pierre,
        segments=8,
        mat_idx=mats_pierre,
        phase=phase_oct,
        smooth=False,
        mat_cap_bas=MAT_PIERRE,
        mat_cap_haut=MAT_FER,
    )

    # Deux frettes octogonales massives en fer forgé froid cerclant le fût de pierre.
    for z_bas, z_haut, r_in, r_out in (
        (0.072, 0.092, 0.102, 0.128),
        (0.138, 0.158, 0.098, 0.124),
    ):
        profil_frette = [
            (r_out, z_bas),
            (r_out, z_haut),
            (r_in, z_haut + 0.004),
            (r_in, z_bas - 0.004),
        ]
        ajouter_revolution(
            bm,
            profil_frette,
            segments=8,
            mat_idx=[MAT_FER, MAT_ACIER_CLAIR, MAT_FER, MAT_FER],
            phase=phase_oct,
            fermer_profil=True,
            smooth=False,
        )

    # Quatre patins d'ancrage en fer forgé rivetés d'acier clair maintenant la pierre au sol.
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        rot_z = Matrix.Rotation(ang, 3, "Z")
        centre_patin = Vector((0.176 * math.cos(ang), 0.176 * math.sin(ang), 0.023))
        ajouter_boite(
            bm,
            centre_patin,
            (0.076, 0.056, 0.046),
            MAT_FER,
            rot=rot_z,
            effilement_haut=(0.82, 0.78),
        )
        centre_rivet = Vector((0.194 * math.cos(ang), 0.194 * math.sin(ang), 0.050))
        ajouter_boite(
            bm,
            centre_rivet,
            (0.018, 0.018, 0.012),
            MAT_ACIER_CLAIR,
            rot=rot_z,
            effilement_haut=(0.78, 0.78),
        )

    # Berceau dorsal forgé reliant solidement le haut du fût de pierre au dos bombé de la coupe.
    pts_berceau = [
        Vector((0.0, 0.000, 0.160)),
        Vector((0.0, -0.004, 0.196)),
        Vector((0.0, -0.010, 0.228)),
        vers_monde((0.0, -0.082, -0.058)),
    ]
    rayons_berceau = [0.068, 0.056, 0.048, 0.044]
    ajouter_tube_profile(
        bm,
        pts_berceau,
        rayons_berceau,
        MAT_FER,
        cotes=6,
        normale_initiale=Vector((1.0, 0.0, 0.0)),
        smooth=False,
    )


def construire_lanieres_et_chainette(bm: bmesh.types.BMesh) -> None:
    """Ajoute deux lanières de cuir anthracite à boucles d'acier et une chaînette de fer forgé."""
    profil_laniere = [
        (0.36, 1.00),
        (-0.36, 1.00),
        (-0.36, -1.00),
        (0.36, -1.00),
    ]

    # Deux lanières de cuir sombre sanglant le socle de pierre aux flancs arrière de l'anneau.
    for sx in (-1.0, 1.0):
        p0 = Vector((sx * 0.130, 0.022, 0.064))
        p1 = Vector((sx * 0.172, 0.024, 0.140))
        p2 = Vector((sx * 0.194, 0.018, 0.230))
        p3 = vers_monde((sx * 0.205, -0.035, -0.036))
        axe = bezier_cubique(p0, p1, p2, p3, segments=6)
        rayons = [0.015] * len(axe)
        reperes = ajouter_tube_profile(
            bm,
            axe,
            rayons,
            MAT_CUIR,
            profil_nb=profil_laniere,
            normale_initiale=Vector((sx, 0.0, 0.0)),
            smooth=False,
        )

        # Boucle forgée ouverte en acier givré clair à mi-course de la lanière.
        pt_b, (t_b, n_b, b_b) = axe[3], reperes[3]
        rot_b = Matrix((n_b, b_b, t_b)).transposed()
        ajouter_boite(bm, pt_b + t_b * 0.016, (0.016, 0.040, 0.008), MAT_ACIER_CLAIR, rot=rot_b)
        ajouter_boite(bm, pt_b - t_b * 0.016, (0.016, 0.040, 0.008), MAT_ACIER_CLAIR, rot=rot_b)
        ajouter_boite(bm, pt_b + n_b * 0.007, (0.007, 0.010, 0.038), MAT_ACIER_CLAIR, rot=rot_b)

        # Deux cavaliers forgés d'attache aux extrémités de la sangle.
        for pt_e, (t_e, n_e, b_e) in ((axe[0], reperes[0]), (axe[-1], reperes[-1])):
            rot_e = Matrix((n_e, b_e, t_e)).transposed()
            ajouter_boite(bm, pt_e, (0.020, 0.038, 0.022), MAT_FER, rot=rot_e)

    # Chaînette pendante en cinq maillons de fer forgé sous le bord avant de l'anneau.
    piton_g = vers_monde((-0.105, -0.210, -0.008))
    piton_d = vers_monde((0.105, -0.210, -0.008))
    for piton in (piton_g, piton_d):
        ajouter_boite(bm, piton, (0.018, 0.024, 0.024), MAT_ACIER_CLAIR, effilement_haut=(0.82, 0.82))

    ctrl_g = Vector((-0.056, -0.146, 0.142))
    ctrl_d = Vector((0.056, -0.146, 0.142))
    echantillons = bezier_cubique(piton_g, ctrl_g, ctrl_d, piton_d, segments=12)
    indices_maillons = (2, 4, 6, 8, 10)
    for idx_m, idx_pt in enumerate(indices_maillons):
        centre_m = echantillons[idx_pt]
        tang = (echantillons[idx_pt + 1] - echantillons[idx_pt - 1]).normalized()
        # Maillons alternés à 90° pour s'entrelacer régulièrement le long de la courbe.
        if idx_m % 2 == 0:
            axe_v = Vector((0.0, 0.30, 1.0))
            mat_m = MAT_ACIER_CLAIR if idx_m == 2 else MAT_FER
        else:
            axe_v = Vector((0.0, -1.0, 0.30))
            mat_m = MAT_FER
        ajouter_maillon_chaine(
            bm,
            centre_m,
            tang,
            axe_v,
            rayon_long=0.027,
            rayon_court=0.016,
            rayon_fil=0.0055,
            mat_idx=mat_m,
        )


def construire_trois_griffes(bm: bmesh.types.BMesh) -> None:
    """Sculpte trois griffes forgées à arête dorsale maintenant le double anneau incliné."""
    # Section forgée à 5 sommets : arête dorsale vive vers +N et face interne plate vers -N.
    profil_griffe = [
        (1.25, 0.00),
        (0.35, 0.95),
        (-0.70, 0.72),
        (-0.70, -0.72),
        (0.35, -0.95),
    ]

    # Griffe dorsale arrière venant crocher le sommet de l'anneau octogonal sans masquer la rune haute.
    pts_dos = [
        Vector((0.0, 0.115, 0.068)),
        Vector((0.0, 0.195, 0.145)),
        Vector((0.0, 0.228, 0.270)),
        Vector((0.0, 0.214, 0.415)),
        Vector((0.0, 0.178, 0.556)),
        Vector((0.0, 0.128, 0.592)),
        vers_monde((0.0, 0.238, 0.036)),
    ]
    rayons_dos = [0.028, 0.026, 0.027, 0.023, 0.020, 0.016, 0.009]
    ajouter_tube_profile(
        bm,
        pts_dos,
        rayons_dos,
        MAT_FER,
        profil_nb=profil_griffe,
        normale_initiale=Vector((0.0, 1.0, 0.0)),
        prolongement_pointe=0.014,
        smooth=False,
    )
    # Gousset en acier givré clair et axe forgé au coude de la griffe dorsale.
    ajouter_boite(
        bm,
        pts_dos[2] + Vector((0.0, 0.008, 0.0)),
        (0.044, 0.050, 0.056),
        MAT_ACIER_CLAIR,
    )
    ajouter_boite(bm, pts_dos[2], (0.062, 0.016, 0.016), MAT_CUIR)

    # Deux griffes latérales avant mordant les flancs bas de l'anneau octogonal.
    for sx in (-1.0, 1.0):
        pts_lat = [
            Vector((sx * 0.095, -0.055, 0.068)),
            Vector((sx * 0.175, -0.085, 0.112)),
            Vector((sx * 0.238, -0.080, 0.186)),
            Vector((sx * 0.242, -0.070, 0.258)),
            Vector((sx * 0.222, -0.082, 0.300)),
            Vector((sx * 0.195, -0.102, 0.314)),
            Vector((sx * 0.178, -0.106, 0.310)),
        ]
        rayons_lat = [0.025, 0.023, 0.024, 0.020, 0.017, 0.013, 0.008]
        ajouter_tube_profile(
            bm,
            pts_lat,
            rayons_lat,
            MAT_FER,
            profil_nb=profil_griffe,
            normale_initiale=Vector((sx, -0.35, 0.0)),
            prolongement_pointe=0.016,
            smooth=False,
        )
        rot_coude = Matrix.Rotation(sx * math.radians(-18.0), 3, "Z")
        ajouter_boite(
            bm,
            pts_lat[2] + Vector((sx * 0.006, 0.0, 0.0)),
            (0.046, 0.042, 0.052),
            MAT_ACIER_CLAIR,
            rot=rot_coude,
        )
        ajouter_boite(
            bm,
            pts_lat[2],
            (0.016, 0.058, 0.016),
            MAT_CUIR,
            rot=rot_coude,
        )


def construire_double_anneau_runique(bm: bmesh.types.BMesh) -> None:
    """Construit le double anneau octogonal en fer forgé, sa gorge sombre et ses huit runes."""
    phase_oct = math.pi / 8.0

    # Anneau octogonal externe massif biseauté en fer forgé et chanfreins en acier givré clair.
    profil_ext = [
        (0.246, -0.050),
        (0.254, 0.016),
        (0.245, 0.032),
        (0.208, 0.032),
        (0.202, 0.014),
        (0.204, -0.050),
    ]
    ajouter_revolution(
        bm,
        profil_ext,
        segments=8,
        mat_idx=[MAT_FER, MAT_ACIER_CLAIR, MAT_FER, MAT_ACIER_CLAIR, MAT_FER, MAT_FER],
        phase=phase_oct,
        transform=vers_monde,
        fermer_profil=True,
        smooth=False,
    )

    # Gorge intermédiaire sombre en pierre de tertre reliant les deux anneaux octogonaux.
    profil_gorge = [
        (0.208, -0.032),
        (0.208, 0.010),
        (0.174, 0.010),
        (0.174, -0.032),
    ]
    ajouter_revolution(
        bm,
        profil_gorge,
        segments=8,
        mat_idx=MAT_PIERRE,
        phase=phase_oct,
        transform=vers_monde,
        fermer_profil=True,
        smooth=False,
    )

    # Anneau octogonal interne rehaussé en acier givré clair encadrant la coupe forgée.
    profil_int = [
        (0.178, -0.042),
        (0.180, 0.022),
        (0.170, 0.036),
        (0.152, 0.036),
        (0.146, 0.018),
        (0.148, -0.042),
    ]
    ajouter_revolution(
        bm,
        profil_int,
        segments=8,
        mat_idx=[MAT_FER, MAT_ACIER_CLAIR, MAT_ACIER_CLAIR, MAT_ACIER_CLAIR, MAT_FER, MAT_FER],
        phase=phase_oct,
        transform=vers_monde,
        fermer_profil=True,
        smooth=False,
    )

    # Huit ponts de serrage forgés en acier givré clair aux angles de l'octogone.
    for k in range(8):
        ang = phase_oct + k * (math.pi / 4.0)
        rot_z = Matrix.Rotation(ang, 3, "Z")
        centre_pont = Vector((0.214 * math.cos(ang), 0.214 * math.sin(ang), 0.002))
        ajouter_boite(
            bm,
            centre_pont,
            (0.088, 0.028, 0.082),
            MAT_ACIER_CLAIR,
            rot=rot_z,
            effilement_haut=(0.88, 0.78),
            transform=vers_monde,
        )

    # Huit runes nordiques géométriques inventées en relief bleu glacier sur la face avant.
    apotheme_milieu = 0.227 * math.cos(math.pi / 8.0)
    z_rune = 0.0345
    motifs_runes = (
        # Cardinaux gauche/droite : glyphe fourchu à trois traits.
        (
            (-0.010, 0.000, 0.006, 0.026, 0.0),
            (0.006, 0.011, 0.005, 0.022, 0.55),
            (0.006, -0.011, 0.005, 0.022, -0.55),
        ),
        # Diagonales hautes : chevron nordique à deux traits.
        (
            (0.000, -0.009, 0.0055, 0.026, 0.45),
            (0.000, 0.009, 0.0055, 0.026, -0.45),
        ),
        # Sommet/bas : pointe runique à trois traits.
        (
            (0.000, 0.000, 0.006, 0.024, 0.0),
            (-0.008, -0.012, 0.005, 0.022, -0.55),
            (-0.008, 0.012, 0.005, 0.022, 0.55),
        ),
        # Diagonales basses : rune brisée à deux traits.
        (
            (-0.004, 0.000, 0.0055, 0.028, 0.0),
            (0.005, 0.008, 0.0055, 0.022, 0.65),
        ),
    )
    for k in range(8):
        phi = k * (math.pi / 4.0)
        motif = motifs_runes[k % 4]
        u_rad = Vector((math.cos(phi), math.sin(phi), 0.0))
        u_tan = Vector((-math.sin(phi), math.cos(phi), 0.0))
        c_face = u_rad * apotheme_milieu + Vector((0.0, 0.0, z_rune))
        for d_rad, d_tan, larg, longu, incl in motif:
            centre_barre = c_face + u_rad * d_rad + u_tan * d_tan
            rot_barre = Matrix.Rotation(phi + incl, 3, "Z")
            ajouter_boite(
                bm,
                centre_barre,
                (larg, longu, 0.009),
                MAT_RUNES,
                rot=rot_barre,
                effilement_haut=(0.80, 0.85),
                transform=vers_monde,
            )

    # Couronne nordique jumelée au sommet encadrant la griffe dorsale, et ergots latéraux forgés.
    for sx in (-1.0, 1.0):
        rot_corne = Matrix.Rotation(sx * math.radians(-16.0), 3, "Z")
        ajouter_boite(
            bm,
            Vector((sx * 0.058, 0.250, 0.004)),
            (0.024, 0.048, 0.036),
            MAT_ACIER_CLAIR,
            rot=rot_corne,
            effilement_haut=(0.65, 0.65),
            transform=vers_monde,
        )
        ajouter_boite(
            bm,
            Vector((sx * 0.252, 0.0, -0.004)),
            (0.042, 0.032, 0.040),
            MAT_ACIER_CLAIR,
            effilement_haut=(0.70, 0.72),
            transform=vers_monde,
        )
    # Plaque de crête centrale forgée sous la couronne.
    ajouter_boite(
        bm,
        Vector((0.0, 0.244, -0.018)),
        (0.082, 0.026, 0.024),
        MAT_FER,
        effilement_haut=(0.85, 0.85),
        transform=vers_monde,
    )


def construire_coupe_forgee(bm: bmesh.types.BMesh) -> None:
    """Construit la coupe octogonale forgée à nervures rayonnantes et son dos d'umbo nordique."""
    phase_oct = math.pi / 8.0

    # Disque-coupe octogonal facetté fermé à l'arrière en bossette bombée d'umbo nordique.
    profil_coupe = [
        (0.044, -0.090),
        (0.098, -0.072),
        (0.148, -0.036),
        (0.150, 0.014),
        (0.130, 0.004),
        (0.104, -0.008),
        (0.064, -0.024),
    ]
    mats_coupe = [
        MAT_ACIER_CLAIR,
        MAT_FER,
        MAT_FER,
        MAT_FER,
        MAT_ACIER_CLAIR,
        MAT_PIERRE,
    ]
    ajouter_revolution(
        bm,
        profil_coupe,
        segments=8,
        mat_idx=mats_coupe,
        phase=phase_oct,
        transform=vers_monde,
        smooth=False,
        z_cap_bas=-0.098,
        z_cap_haut=-0.028,
        mat_cap_bas=MAT_ACIER_CLAIR,
        mat_cap_haut=MAT_PIERRE,
    )

    # Huit nervures forgées rayonnantes en acier givré clair de l'œil aux angles de l'anneau.
    for k in range(8):
        ang = phase_oct + k * (math.pi / 4.0)
        ca, sa = math.cos(ang), math.sin(ang)
        p_deb = Vector((0.068 * ca, 0.068 * sa, -0.022))
        p_fin = Vector((0.146 * ca, 0.146 * sa, 0.012))
        ajouter_nervure_tri(
            bm,
            p_deb,
            p_fin,
            Vector((0.0, 0.0, 1.0)),
            demi_largeur=0.0075,
            hauteur=0.012,
            mat_idx=MAT_ACIER_CLAIR,
            transform=vers_monde,
        )

    # Quatre nervures dorsales en croix renforçant la bossette arrière façon bouclier nordique.
    for k in range(4):
        ang = k * (math.pi * 0.5)
        ca, sa = math.cos(ang), math.sin(ang)
        p_deb = Vector((0.040 * ca, 0.040 * sa, -0.094))
        p_fin = Vector((0.125 * ca, 0.125 * sa, -0.058))
        ajouter_nervure_tri(
            bm,
            p_deb,
            p_fin,
            Vector((0.0, 0.0, -1.0)),
            demi_largeur=0.008,
            hauteur=0.013,
            mat_idx=MAT_ACIER_CLAIR,
            transform=vers_monde,
        )


def construire_noyau_oeil(bm: bmesh.types.BMesh) -> None:
    """Construit l'œil central en pierre/verre givré violet légendaire (#9E7AFF) et son iris."""
    phase_oct = math.pi / 8.0

    # Sertissure octogonale forgée portant le cabochon au centre de la coupe.
    profil_sertissure = [
        (0.080, -0.026),
        (0.078, 0.004),
        (0.064, 0.012),
        (0.058, -0.024),
    ]
    ajouter_revolution(
        bm,
        profil_sertissure,
        segments=8,
        mat_idx=[MAT_FER, MAT_ACIER_CLAIR, MAT_ACIER_CLAIR, MAT_FER],
        phase=phase_oct,
        transform=vers_monde,
        fermer_profil=True,
        smooth=False,
    )

    # Dôme saillant de l'œil en pierre/verre givré violet légendaire retenu.
    profil_dome = [
        (0.063, -0.018),
        (0.058, 0.006),
        (0.042, 0.026),
        (0.021, 0.038),
    ]
    ajouter_revolution(
        bm,
        profil_dome,
        segments=12,
        mat_idx=MAT_OEIL,
        transform=vers_monde,
        smooth=True,
        cap_bas=True,
        cap_haut=True,
        z_cap_bas=-0.024,
        z_cap_haut=0.043,
    )

    # Anneau d'iris bleu glacier ceignant l'épaulement de l'œil givré.
    profil_iris = [
        (0.049, 0.016),
        (0.044, 0.030),
        (0.037, 0.022),
    ]
    ajouter_revolution(
        bm,
        profil_iris,
        segments=12,
        mat_idx=MAT_RUNES,
        transform=vers_monde,
        fermer_profil=True,
        smooth=True,
    )

    # Pupille runique verticale lumineuse et deux paupières forgées sombres.
    ajouter_bipyramide(
        bm,
        Vector((0.0, 0.0, 0.041)),
        (0.011, 0.028, 0.011),
        MAT_RUNES,
        smooth=False,
        transform=vers_monde,
    )
    for sx in (-1.0, 1.0):
        rot_paup = Matrix.Rotation(sx * math.radians(12.0), 3, "Y")
        ajouter_boite(
            bm,
            Vector((sx * 0.018, 0.0, 0.038)),
            (0.006, 0.034, 0.010),
            MAT_CUIR,
            rot=rot_paup,
            effilement_haut=(0.65, 0.72),
            transform=vers_monde,
        )

    # Quatre griffes d'iris en acier givré clair sertissant le bord du cabochon.
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        rot_gr = Matrix.Rotation(ang, 3, "Z") @ Matrix.Rotation(math.radians(32.0), 3, "Y")
        centre_gr = Vector((0.062 * math.cos(ang), 0.062 * math.sin(ang), 0.014))
        ajouter_boite(
            bm,
            centre_gr,
            (0.028, 0.013, 0.015),
            MAT_ACIER_CLAIR,
            rot=rot_gr,
            effilement_haut=(0.55, 0.65),
            transform=vers_monde,
        )


def configurer_apercu_workbench() -> None:
    """Règle le rendu aperçu Workbench sur les matériaux avec cavité et fond ardoise sombre."""
    scene = bpy.context.scene
    try:
        scene.display.shading.light = "STUDIO"
        scene.display.shading.color_type = "MATERIAL"
        scene.display.shading.show_cavity = True
        scene.display.shading.cavity_type = "BOTH"
    except AttributeError:
        pass
    try:
        if scene.world is None:
            scene.world = bpy.data.worlds.new("MondeApercu")
        scene.world.color = (0.045, 0.055, 0.075)
    except AttributeError:
        pass


def generer() -> bpy.types.Object:
    """Assemble le talisman complet dans un unique maillage multi-matériaux prêt pour le pipeline."""
    bm = bmesh.new()

    construire_socle_pierre_forgee(bm)
    construire_lanieres_et_chainette(bm)
    construire_trois_griffes(bm)
    construire_double_anneau_runique(bm)
    construire_coupe_forgee(bm)
    construire_noyau_oeil(bm)

    # Nettoyage minimal sans fusionner les îlots voisins et orientation sortante des normales.
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    maillage = bpy.data.meshes.new("OeilDuTalismanMesh")
    bm.to_mesh(maillage)
    bm.free()
    maillage.update()

    objet = bpy.data.objects.new("OeilDuTalisman", maillage)
    bpy.context.scene.collection.objects.link(objet)

    for mat in creer_palette():
        objet.data.materials.append(mat)

    configurer_apercu_workbench()
    return objet


if __name__ == "__main__":
    generer()
