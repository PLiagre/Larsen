"""Génération procédurale Blender 5.2 LTS du talisman légendaire « Œil du haut-parleur ».

Relique acoustique viking-cyberpunk construite entièrement par bmesh en une seule
géométrie multi-matériaux étanche (sous le budget strict de 3 000 triangles) :
- socle octogonal lourd riveté, bobine d'induction vert-de-gris et trois câbles tressés ;
- trois griffes d'acier sombre maintenant le résonateur incliné à 36° vers -Y ;
- double anneau runique octogonal en fer forgé ardoise et vert-de-gris avec huit glyphes ;
- membrane conique nervurée et noyau « œil » en verre givré violet-bleu légendaire (#9E7AFF)
  à iris bleu glacier.

Contrainte de lisibilité : toutes les couleurs (base et émission, en linéaire comme en sRGB)
restent strictement hors de la plage HSV réservée au danger ennemi.
"""

from __future__ import annotations

import math
import bpy
import bmesh
from mathutils import Matrix, Vector


# Repère local du résonateur incliné de 36° vers le haut et l'avant (-Y) pour lecture 3/4.
INCLINAISON_RAD = math.radians(36.0)
CENTRE_RELIQUE = Vector((0.0, -0.010, 0.368))
EX = Vector((1.0, 0.0, 0.0))
EY = Vector((0.0, math.sin(INCLINAISON_RAD), math.cos(INCLINAISON_RAD)))
EZ = Vector((0.0, -math.cos(INCLINAISON_RAD), math.sin(INCLINAISON_RAD)))

# Indices de matériaux dans l'objet unique OeilDuHautParleur.
MAT_FER = 0
MAT_ACIER = 1
MAT_VERTDEGRIS = 2
MAT_BRUN = 3
MAT_MEMBRANE = 4
MAT_OEIL = 5
MAT_RUNES = 6


def vers_monde(point: Vector | tuple[float, float, float]) -> Vector:
    """Transforme un point du repère local du haut-parleur vers le repère monde (mètres)."""
    return CENTRE_RELIQUE + EX * point[0] + EY * point[1] + EZ * point[2]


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
    mat = bpy.data.materials.new(name=nom)
    if not mat.use_nodes:
        mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        nt.nodes.clear()
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        sortie = nt.nodes.new("ShaderNodeOutputMaterial")
        nt.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

    bsdf.inputs["Base Color"].default_value = (base_rgb[0], base_rgb[1], base_rgb[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness

    cle_em = "Emission Color" if "Emission Color" in bsdf.inputs else (
        "Emission" if "Emission" in bsdf.inputs else None
    )
    if emission_rgb is not None and emission_strength > 0.0:
        if cle_em is not None:
            bsdf.inputs[cle_em].default_value = (emission_rgb[0], emission_rgb[1], emission_rgb[2], 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    else:
        if cle_em is not None:
            bsdf.inputs[cle_em].default_value = (0.0, 0.0, 0.0, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0

    # Couleur viewport utilisée par le rendu aperçu Workbench.
    vc = vp_rgb if vp_rgb is not None else base_rgb
    mat.diffuse_color = (vc[0], vc[1], vc[2], 1.0)
    mat.metallic = metallic
    mat.roughness = roughness
    return mat


def creer_palette() -> list[bpy.types.Material]:
    """Palette froide nordique/cyberpunk sans aucune couleur dans la famille du danger."""
    return [
        # 0 : Fer forgé ardoise (anneaux octogonaux, socle, ailettes arrière) — H ≈ 216°.
        creer_materiau(
            "OeilHP_FerForgeArdoise",
            (0.095, 0.115, 0.145),
            metallic=0.85,
            roughness=0.52,
            vp_rgb=(0.18, 0.22, 0.27),
        ),
        # 1 : Acier sombre forgé (griffes, pot magnétique, serrage) — H ≈ 216°.
        creer_materiau(
            "OeilHP_AcierSombre",
            (0.055, 0.068, 0.088),
            metallic=0.90,
            roughness=0.38,
            vp_rgb=(0.11, 0.13, 0.17),
        ),
        # 2 : Vert-de-gris patiné (gorge runique, spires de bobine) — H ≈ 170°.
        creer_materiau(
            "OeilHP_VertDeGris",
            (0.115, 0.235, 0.215),
            metallic=0.45,
            roughness=0.62,
            vp_rgb=(0.20, 0.38, 0.35),
        ),
        # 3 : Brun terne oxydé très désaturé (S ≤ 0,28 et V ≤ 0,16 en linéaire, S ≤ 0,14 en sRGB).
        creer_materiau(
            "OeilHP_BrunOxyde",
            (0.155, 0.128, 0.112),
            metallic=0.30,
            roughness=0.78,
            vp_rgb=(0.27, 0.22, 0.19),
        ),
        # 4 : Membrane acoustique graphite sombre — H ≈ 220°.
        creer_materiau(
            "OeilHP_MembraneAcoustique",
            (0.072, 0.084, 0.108),
            metallic=0.12,
            roughness=0.72,
            vp_rgb=(0.13, 0.15, 0.19),
        ),
        # 5 : Noyau œil en verre givré violet-bleu légendaire (#9E7AFF) — H ≈ 250°.
        creer_materiau(
            "OeilHP_OeilVerreLegendaire",
            (0.42, 0.33, 0.96),
            metallic=0.05,
            roughness=0.20,
            vp_rgb=(0.62, 0.48, 1.00),
            emission_rgb=(0.48, 0.36, 1.00),
            emission_strength=2.2,
        ),
        # 6 : Glyphes runiques, iris et anneau énergétique bleu glacier — H ≈ 200°.
        creer_materiau(
            "OeilHP_RunesGlacier",
            (0.24, 0.72, 0.96),
            metallic=0.10,
            roughness=0.22,
            vp_rgb=(0.52, 0.88, 1.00),
            emission_rgb=(0.26, 0.76, 1.00),
            emission_strength=1.9,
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
        mb = mat_cap_bas if mat_cap_bas is not None else (
            mat_idx[0] if isinstance(mat_idx, (list, tuple)) else mat_idx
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
        mt = mat_cap_haut if mat_cap_haut is not None else (
            mat_idx[-1] if isinstance(mat_idx, (list, tuple)) else mat_idx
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
    """Ajoute un bloc biseauté/tronqué fermé à 6 quads (12 triangles)."""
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
    """Ajoute une nervure fermée à section triangulaire (8 triangles)."""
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
    """Calcule des repères (tangente, normale, binormale) sans basculement le long d'une courbe."""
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
    smooth: bool = True,
) -> None:
    """Extrude un tube ou une griffe étanche le long d'une polyligne 3D."""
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


def ajouter_cable_tresse(
    bm: bmesh.types.BMesh,
    p0: Vector,
    p1: Vector,
    p2: Vector,
    p3: Vector,
    *,
    segments: int = 8,
    tours: float = 1.0,
    rayon_helice: float = 0.0085,
    rayon_brin: float = 0.0085,
    mat_a: int = MAT_BRUN,
    mat_b: int = MAT_ACIER,
) -> None:
    """Construit un câble tressé à deux brins hélicoïdaux et ses deux colliers de raccord."""
    axe = bezier_cubique(p0, p1, p2, p3, segments)
    reperes = repere_transport_parallele(axe)

    brin_a: list[Vector] = []
    brin_b: list[Vector] = []
    for i, (pt, (_, n, b)) in enumerate(zip(axe, reperes)):
        u = i / segments
        theta = tours * 2.0 * math.pi * u
        # Les deux brins se resserrent légèrement dans les colliers d'entrée/sortie.
        ecart = rayon_helice * (0.45 + 0.55 * math.sin(math.pi * u))
        decal = (n * math.cos(theta) + b * math.sin(theta)) * ecart
        brin_a.append(pt + decal)
        brin_b.append(pt - decal)

    rayons = [rayon_brin] * len(axe)
    ajouter_tube_profile(bm, brin_a, rayons, mat_a, cotes=4, smooth=True)
    ajouter_tube_profile(bm, brin_b, rayons, mat_b, cotes=4, smooth=True)

    # Deux presse-étoupes forgés carrés aux extrémités du câble.
    for pt, (t, n, b) in ((axe[0], reperes[0]), (axe[-1], reperes[-1])):
        rot = Matrix((n, b, t)).transposed()
        ajouter_boite(bm, pt, (0.032, 0.032, 0.022), MAT_ACIER, rot=rot, effilement_haut=(0.86, 0.86))


def construire_socle_et_bobine(bm: bmesh.types.BMesh) -> None:
    """Construit le socle octogonal lourd riveté, la bobine vert-de-gris et le berceau."""
    phase_oct = math.pi / 8.0

    # Plinthe octogonale lourde posée exactement sur Z = 0.
    profil_plinthe = [
        (0.196, 0.000),
        (0.196, 0.028),
        (0.180, 0.044),
        (0.156, 0.056),
        (0.144, 0.070),
    ]
    ajouter_revolution(
        bm,
        profil_plinthe,
        segments=8,
        mat_idx=[MAT_FER, MAT_ACIER, MAT_FER, MAT_FER],
        phase=phase_oct,
        smooth=False,
        mat_cap_bas=MAT_ACIER,
        mat_cap_haut=MAT_FER,
    )

    # Quatre patins d'ancrage massifs et leurs rivets carrés oxydés.
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        rot_z = Matrix.Rotation(ang, 3, "Z")
        centre_patin = Vector((0.178 * math.cos(ang), 0.178 * math.sin(ang), 0.022))
        ajouter_boite(
            bm,
            centre_patin,
            (0.074, 0.056, 0.044),
            MAT_ACIER,
            rot=rot_z,
            effilement_haut=(0.82, 0.78),
        )
        centre_rivet = Vector((0.194 * math.cos(ang), 0.194 * math.sin(ang), 0.048))
        ajouter_boite(
            bm,
            centre_rivet,
            (0.018, 0.018, 0.012),
            MAT_BRUN,
            rot=rot_z,
            effilement_haut=(0.80, 0.80),
        )

    # Flasques octogonaux inférieur et supérieur de la bobine.
    ajouter_revolution(
        bm,
        [(0.128, 0.068), (0.128, 0.080), (0.114, 0.086)],
        segments=8,
        mat_idx=MAT_ACIER,
        phase=phase_oct,
        smooth=False,
    )
    ajouter_revolution(
        bm,
        [(0.112, 0.142), (0.124, 0.148), (0.124, 0.160)],
        segments=8,
        mat_idx=MAT_ACIER,
        phase=phase_oct,
        smooth=False,
    )

    # Bobine acoustique centrale : deux enroulements vert-de-gris et une gorge bleu glacier.
    profil_bobine = [
        (0.092, 0.082),
        (0.108, 0.092),
        (0.106, 0.106),
        (0.094, 0.111),
        (0.094, 0.119),
        (0.106, 0.124),
        (0.108, 0.138),
        (0.092, 0.146),
    ]
    mats_bobine = [
        MAT_BRUN,
        MAT_VERTDEGRIS,
        MAT_BRUN,
        MAT_RUNES,
        MAT_BRUN,
        MAT_VERTDEGRIS,
        MAT_BRUN,
    ]
    ajouter_revolution(
        bm,
        profil_bobine,
        segments=10,
        mat_idx=mats_bobine,
        smooth=True,
        mat_cap_bas=MAT_ACIER,
        mat_cap_haut=MAT_ACIER,
    )

    # Col de berceau reliant le haut de la bobine au dessous du pot magnétique incliné.
    ajouter_revolution(
        bm,
        [(0.082, 0.156), (0.068, 0.205), (0.060, 0.242)],
        segments=8,
        mat_idx=MAT_FER,
        phase=phase_oct,
        smooth=False,
    )


def construire_cables_tresses(bm: bmesh.types.BMesh) -> None:
    """Ajoute trois câbles tressés reliant le socle au pot acoustique arrière."""
    # Câbles latéraux gauche et droit bien lisibles de 3/4.
    for sx in (-1.0, 1.0):
        p0 = Vector((sx * 0.144, 0.015, 0.052))
        p1 = Vector((sx * 0.218, -0.005, 0.100))
        p2 = Vector((sx * 0.184, 0.078, 0.218))
        p3 = vers_monde((sx * 0.090, -0.014, -0.090))
        ajouter_cable_tresse(bm, p0, p1, p2, p3, mat_a=MAT_BRUN, mat_b=MAT_ACIER)

    # Câble frontal tressé bouclant devant la bobine vers le berceau.
    ajouter_cable_tresse(
        bm,
        Vector((0.0, -0.148, 0.048)),
        Vector((0.0, -0.194, 0.096)),
        Vector((0.0, -0.132, 0.162)),
        Vector((0.0, -0.042, 0.218)),
        mat_a=MAT_BRUN,
        mat_b=MAT_VERTDEGRIS,
    )


def construire_trois_griffes(bm: bmesh.types.BMesh) -> None:
    """Sculpte trois griffes d'acier sombre à arête dorsale maintenant l'anneau incliné."""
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
        MAT_ACIER,
        profil_nb=profil_griffe,
        normale_initiale=Vector((0.0, 1.0, 0.0)),
        prolongement_pointe=0.014,
        smooth=False,
    )
    # Gousset forgé et axe oxydé au coude de la griffe dorsale.
    ajouter_boite(bm, pts_dos[2] + Vector((0.0, 0.008, 0.0)), (0.044, 0.050, 0.056), MAT_FER)
    ajouter_boite(bm, pts_dos[2], (0.062, 0.016, 0.016), MAT_BRUN)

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
            MAT_ACIER,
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
            MAT_FER,
            rot=rot_coude,
        )
        ajouter_boite(
            bm,
            pts_lat[2],
            (0.016, 0.058, 0.016),
            MAT_BRUN,
            rot=rot_coude,
        )


def construire_double_anneau_runique(bm: bmesh.types.BMesh) -> None:
    """Construit le double anneau octogonal en fer forgé, sa gorge vert-de-gris et ses runes."""
    phase_oct = math.pi / 8.0

    # Anneau octogonal externe massif biseauté (section fermée CCW dans le plan (r, z)).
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
        mat_idx=[MAT_FER, MAT_FER, MAT_FER, MAT_ACIER, MAT_FER, MAT_ACIER],
        phase=phase_oct,
        transform=vers_monde,
        fermer_profil=True,
        smooth=False,
    )

    # Gorge intermédiaire oxydée vert-de-gris reliant les deux anneaux octogonaux.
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
        mat_idx=MAT_VERTDEGRIS,
        phase=phase_oct,
        transform=vers_monde,
        fermer_profil=True,
        smooth=False,
    )

    # Anneau octogonal interne rehaussé qui sertit la membrane du haut-parleur.
    profil_int_6 = [
        (0.178, -0.044),
        (0.180, 0.022),
        (0.170, 0.036),
        (0.152, 0.036),
        (0.146, 0.018),
        (0.148, -0.044),
    ]
    ajouter_revolution(
        bm,
        profil_int_6,
        segments=8,
        mat_idx=[MAT_FER, MAT_FER, MAT_FER, MAT_VERTDEGRIS, MAT_ACIER, MAT_ACIER],
        phase=phase_oct,
        transform=vers_monde,
        fermer_profil=True,
        smooth=False,
    )

    # Huit ponts de serrage forgés aux angles de l'octogone (silhouette crénelée marquée).
    for k in range(8):
        ang = phase_oct + k * (math.pi / 4.0)
        rot_z = Matrix.Rotation(ang, 3, "Z")
        centre_pont = Vector((0.214 * math.cos(ang), 0.214 * math.sin(ang), 0.002))
        ajouter_boite(
            bm,
            centre_pont,
            (0.088, 0.028, 0.082),
            MAT_ACIER,
            rot=rot_z,
            effilement_haut=(0.88, 0.78),
            transform=vers_monde,
        )

    # Huit glyphes runiques acoustiques originaux en relief lumineux bleu glacier sur la face avant.
    apotheme_milieu = 0.227 * math.cos(math.pi / 8.0)
    z_rune = 0.0345
    motifs_runes = (
        # Cardinaux gauche/droite : diapason runique à trois barres.
        ((-0.010, 0.000, 0.006, 0.026, 0.0), (0.006, 0.011, 0.005, 0.022, 0.55), (0.006, -0.011, 0.005, 0.022, -0.55)),
        # Diagonales hautes : chevron d'onde à deux barres.
        ((0.000, -0.009, 0.0055, 0.026, 0.45), (0.000, 0.009, 0.0055, 0.026, -0.45)),
        # Sommet/bas : pic acoustique à trois barres.
        ((0.000, 0.000, 0.006, 0.024, 0.0), (-0.008, -0.012, 0.005, 0.022, -0.55), (-0.008, 0.012, 0.005, 0.022, 0.55)),
        # Diagonales basses : rune fourchue à deux barres.
        ((-0.004, 0.000, 0.0055, 0.028, 0.0), (0.005, 0.008, 0.0055, 0.022, 0.65)),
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

    # Couronne viking jumelée au sommet encadrant la griffe dorsale, plus deux oreilles latérales.
    for sx in (-1.0, 1.0):
        rot_corne = Matrix.Rotation(sx * math.radians(-16.0), 3, "Z")
        ajouter_boite(
            bm,
            Vector((sx * 0.058, 0.250, 0.004)),
            (0.024, 0.048, 0.036),
            MAT_FER,
            rot=rot_corne,
            effilement_haut=(0.65, 0.65),
            transform=vers_monde,
        )
        # Languettes acoustiques latérales brisant la silhouette octogonale.
        ajouter_boite(
            bm,
            Vector((sx * 0.252, 0.0, -0.004)),
            (0.042, 0.032, 0.040),
            MAT_VERTDEGRIS,
            effilement_haut=(0.70, 0.72),
            transform=vers_monde,
        )
    # Plaque de crête centrale en vert-de-gris sous la couronne.
    ajouter_boite(
        bm,
        Vector((0.0, 0.244, -0.018)),
        (0.082, 0.026, 0.024),
        MAT_VERTDEGRIS,
        effilement_haut=(0.85, 0.85),
        transform=vers_monde,
    )


def construire_membrane_conique(bm: bmesh.types.BMesh) -> None:
    """Construit la membrane conique nervurée étanche, sa suspension et ses huit nervures."""
    # Coque conique fermée (section CCW) : bourrelet de suspension brun oxydé, cône nervuré
    # graphite sombre et paroi arrière étanche évitant tout trou sous culling Unity.
    profil_cone = [
        (0.150, 0.014),
        (0.142, 0.024),
        (0.132, 0.012),
        (0.108, -0.013),
        (0.088, -0.031),
        (0.056, -0.058),
        (0.058, -0.072),
        (0.150, -0.012),
    ]
    mats_cone = [
        MAT_BRUN,
        MAT_BRUN,
        MAT_MEMBRANE,
        MAT_MEMBRANE,
        MAT_MEMBRANE,
        MAT_ACIER,
        MAT_ACIER,
        MAT_ACIER,
    ]
    ajouter_revolution(
        bm,
        profil_cone,
        segments=12,
        mat_idx=mats_cone,
        transform=vers_monde,
        fermer_profil=True,
        smooth=True,
    )

    # Huit nervures radiales d'acier courant sur le cône jusqu'au bord du bourrelet de suspension.
    phase_oct = math.pi / 8.0
    for k in range(8):
        ang = phase_oct + k * (math.pi / 4.0)
        ca, sa = math.cos(ang), math.sin(ang)
        p_deb = Vector((0.062 * ca, 0.062 * sa, -0.055))
        p_fin = Vector((0.134 * ca, 0.134 * sa, 0.011))
        ajouter_nervure_tri(
            bm,
            p_deb,
            p_fin,
            Vector((0.0, 0.0, 1.0)),
            demi_largeur=0.0055,
            hauteur=0.009,
            mat_idx=MAT_ACIER,
            transform=vers_monde,
        )


def construire_noyau_oeil(bm: bmesh.types.BMesh) -> None:
    """Construit l'œil central en verre givré violet-bleu (#9E7AFF), son iris et ses griffes."""
    # Sertissure mécanique de l'œil au fond du cône.
    profil_sertissure = [
        (0.068, -0.058),
        (0.068, -0.022),
        (0.054, -0.012),
        (0.050, -0.056),
    ]
    ajouter_revolution(
        bm,
        profil_sertissure,
        segments=12,
        mat_idx=[MAT_ACIER, MAT_VERTDEGRIS, MAT_ACIER, MAT_ACIER],
        transform=vers_monde,
        fermer_profil=True,
        smooth=False,
    )

    # Dôme de l'œil en verre givré émettant la lueur froide violet-bleu légendaire.
    profil_dome = [
        (0.054, -0.048),
        (0.050, -0.016),
        (0.036, 0.006),
        (0.018, 0.018),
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
        z_cap_bas=-0.052,
        z_cap_haut=0.023,
    )

    # Anneau d'iris bleu glacier ceignant l'épaulement du verre givré.
    profil_iris = [
        (0.042, -0.004),
        (0.038, 0.010),
        (0.032, 0.002),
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

    # Pupille runique verticale lumineuse et deux paupières d'acier sombre.
    ajouter_bipyramide(
        bm,
        Vector((0.0, 0.0, 0.021)),
        (0.009, 0.024, 0.010),
        MAT_RUNES,
        smooth=False,
        transform=vers_monde,
    )
    for sx in (-1.0, 1.0):
        rot_paup = Matrix.Rotation(sx * math.radians(12.0), 3, "Y")
        ajouter_boite(
            bm,
            Vector((sx * 0.016, 0.0, 0.018)),
            (0.006, 0.032, 0.009),
            MAT_ACIER,
            rot=rot_paup,
            effilement_haut=(0.65, 0.72),
            transform=vers_monde,
        )

    # Quatre petites griffes d'iris en acier sombre mordant la bordure du verre givré.
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        rot_gr = Matrix.Rotation(ang, 3, "Z") @ Matrix.Rotation(math.radians(32.0), 3, "Y")
        centre_gr = Vector((0.052 * math.cos(ang), 0.052 * math.sin(ang), -0.008))
        ajouter_boite(
            bm,
            centre_gr,
            (0.024, 0.012, 0.014),
            MAT_ACIER,
            rot=rot_gr,
            effilement_haut=(0.55, 0.65),
            transform=vers_monde,
        )


def construire_pot_magnetique_arriere(bm: bmesh.types.BMesh) -> None:
    """Construit le pot magnétique octogonal arrière et ses quatre ailettes de refroidissement."""
    phase_oct = math.pi / 8.0
    profil_pot = [
        (0.094, -0.148),
        (0.112, -0.132),
        (0.112, -0.104),
        (0.134, -0.088),
        (0.142, -0.044),
    ]
    ajouter_revolution(
        bm,
        profil_pot,
        segments=8,
        mat_idx=[MAT_ACIER, MAT_VERTDEGRIS, MAT_ACIER, MAT_ACIER],
        phase=phase_oct,
        transform=vers_monde,
        smooth=False,
        z_cap_bas=-0.156,
        mat_cap_bas=MAT_FER,
        mat_cap_haut=MAT_ACIER,
    )

    # Quatre ailettes de dissipation forgées autour du pot magnétique.
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        rot_z = Matrix.Rotation(ang, 3, "Z")
        centre_ail = Vector((0.128 * math.cos(ang), 0.128 * math.sin(ang), -0.092))
        ajouter_boite(
            bm,
            centre_ail,
            (0.036, 0.016, 0.072),
            MAT_FER,
            rot=rot_z,
            effilement_haut=(0.78, 0.85),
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
    """Assemble la relique complète dans un unique maillage multi-matériaux prêt pour le pipeline."""
    bm = bmesh.new()

    construire_socle_et_bobine(bm)
    construire_cables_tresses(bm)
    construire_trois_griffes(bm)
    construire_double_anneau_runique(bm)
    construire_membrane_conique(bm)
    construire_noyau_oeil(bm)
    construire_pot_magnetique_arriere(bm)

    # Nettoyage minimal sans fusionner les îlots voisins et orientation sortante des normales.
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    maillage = bpy.data.meshes.new("OeilDuHautParleurMesh")
    bm.to_mesh(maillage)
    bm.free()
    maillage.update()

    objet = bpy.data.objects.new("OeilDuHautParleur", maillage)
    bpy.context.scene.collection.objects.link(objet)

    for mat in creer_palette():
        objet.data.materials.append(mat)

    configurer_apercu_workbench()
    return objet


if __name__ == "__main__":
    generer()
