"""Génération procédurale Blender 5.2 LTS du pilier d'arène `decor-pilier-ampli`.

Monolithe vertical massif de bord d'arène mêlant architecture nordique brute
et tour de sonorisation en ruine :
- socle trapézoïdal en basalte sombre et poutrelles d'acier ardoise riveté ;
- deux caissons d'amplificateurs blindés empilés à haut-parleurs encastrés,
  grilles losangées et renforts anguleux ;
- tambour de guerre nordique cerclé de fer sur le flanc droit, relié par des
  câbles givrés à colliers oxydés ;
- totem métallique sommital à fente lumineuse bleu glacier très douce (V ≤ 0,65)
  conçue pour pulser sur le tempo.

Conventions :
- 1 unité Blender = 1 mètre ;
- hauteur cible 3,40 m, emprise compacte ~1,29 m × 1,08 m, pivot au sol Z = 0 ;
- face avant orientée -Y ;
- aucun matériau dans la plage HSV du danger ennemi (H ∈ [345°, 47°] avec
  S ≥ 0,45 et V ≥ 0,25), patine rouille strictement à S ≤ 0,35 et V ≤ 0,22 ;
- budget strictement inférieur à 4 000 triangles (cible ~3 130 triangles).
"""

from __future__ import annotations

import math

import bmesh
import bpy
from mathutils import Euler, Vector


# Palette sombre conforme à docs/VISION.md et à CouleurDuDangerTests :
# aucune couleur vive rouge/orangée ; la rouille reste sous S ≤ 0,35 et V ≤ 0,22
# et l'émission froide reste douce (V ≤ 0,65).
PALETTE = {
    "Mat_BasalteSombre": {
        "base": (0.13, 0.15, 0.19),
        "metallic": 0.0,
        "roughness": 0.88,
    },
    "Mat_AcierArdoise": {
        "base": (0.22, 0.26, 0.31),
        "metallic": 0.78,
        "roughness": 0.45,
    },
    "Mat_FerPatineRouille": {
        "base": (0.215, 0.165, 0.145),
        "metallic": 0.48,
        "roughness": 0.76,
    },
    "Mat_VertDeGrisFroid": {
        "base": (0.22, 0.35, 0.33),
        "metallic": 0.62,
        "roughness": 0.52,
    },
    "Mat_CaviteSombre": {
        "base": (0.07, 0.08, 0.10),
        "metallic": 0.15,
        "roughness": 0.86,
    },
    "Mat_BoisTambour": {
        "base": (0.17, 0.16, 0.14),
        "metallic": 0.0,
        "roughness": 0.84,
    },
    "Mat_PeauTambour": {
        "base": (0.42, 0.415, 0.35),
        "metallic": 0.0,
        "roughness": 0.80,
    },
    "Mat_CableGivre": {
        "base": (0.35, 0.44, 0.50),
        "metallic": 0.20,
        "roughness": 0.65,
    },
    "Mat_TotemGlacier": {
        "base": (0.32, 0.54, 0.64),
        "metallic": 0.0,
        "roughness": 0.25,
        "emission": (0.28, 0.50, 0.62),
        "emission_strength": 0.85,
    },
}


def creer_materiaux() -> tuple[list[bpy.types.Material], dict[str, int]]:
    """Crée les matériaux Principled BSDF (et propriétés Workbench cohérentes)."""
    liste: list[bpy.types.Material] = []
    indices: dict[str, int] = {}
    for idx, (nom, spec) in enumerate(PALETTE.items()):
        mat = bpy.data.materials.new(name=nom)
        if not mat.use_nodes:
            mat.use_nodes = True

        base = spec["base"]
        metallic = float(spec.get("metallic", 0.0))
        roughness = float(spec.get("roughness", 0.7))
        emission = spec.get("emission")
        emission_strength = float(spec.get("emission_strength", 0.0))

        # Propriétés Viewport Display utilisées par le rendu aperçu BLENDER_WORKBENCH.
        mat.diffuse_color = (base[0], base[1], base[2], 1.0)
        mat.metallic = metallic
        mat.roughness = roughness

        nodes = mat.node_tree.nodes
        bsdf = next((n for n in nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            bsdf = nodes.new(type="ShaderNodeBsdfPrincipled")
            sortie = next((n for n in nodes if n.type == "OUTPUT_MATERIAL"), None)
            if sortie is None:
                sortie = nodes.new(type="ShaderNodeOutputMaterial")
            mat.node_tree.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

        bsdf.inputs["Base Color"].default_value = (base[0], base[1], base[2], 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness

        if emission is not None and emission_strength > 0.0:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (
                    emission[0], emission[1], emission[2], 1.0
                )
            elif "Emission" in bsdf.inputs:
                bsdf.inputs["Emission"].default_value = (
                    emission[0], emission[1], emission[2], 1.0
                )
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
        elif "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0

        liste.append(mat)
        indices[nom] = idx
    return liste, indices


def _poser_face(
    bm: bmesh.types.BMesh,
    sommets: list[bmesh.types.BMVert],
    mat_idx: int,
    *,
    lisse: bool = False,
) -> bmesh.types.BMFace:
    face = bm.faces.new(sommets)
    face.material_index = mat_idx
    face.smooth = lisse
    return face


def _base_orthonormee(axe: Vector) -> tuple[Vector, Vector, Vector]:
    """Renvoie un repère orthonormé direct (u, v, w) avec w aligné sur `axe`."""
    w = axe.normalized()
    ref = Vector((0.0, 0.0, 1.0)) if abs(w.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    u = ref.cross(w).normalized()
    v = w.cross(u).normalized()
    return u, v, w


def ajouter_boite(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    taille: tuple[float, float, float],
    mat_idx: int,
    *,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    lisse: bool = False,
) -> None:
    """Ajoute un parallélépipède fermé orienté vers l'extérieur."""
    hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
    locaux = [
        Vector((-hx, -hy, -hz)),
        Vector((+hx, -hy, -hz)),
        Vector((+hx, +hy, -hz)),
        Vector((-hx, +hy, -hz)),
        Vector((-hx, -hy, +hz)),
        Vector((+hx, -hy, +hz)),
        Vector((+hx, +hy, +hz)),
        Vector((-hx, +hy, +hz)),
    ]
    mat_rot = Euler(rot_euler, "XYZ").to_matrix()
    orig = Vector(centre)
    v = [bm.verts.new(orig + mat_rot @ p) for p in locaux]

    faces = (
        (v[0], v[3], v[2], v[1]),
        (v[4], v[5], v[6], v[7]),
        (v[0], v[1], v[5], v[4]),
        (v[2], v[3], v[7], v[6]),
        (v[3], v[0], v[4], v[7]),
        (v[1], v[2], v[6], v[5]),
    )
    for f in faces:
        _poser_face(bm, list(f), mat_idx, lisse=lisse)


def _contour_rectangle(
    xmin: float, xmax: float, ymin: float, ymax: float, chanfrein: float
) -> list[tuple[float, float]]:
    if chanfrein <= 1e-5:
        return [(xmin, ymin), (xmax, ymin), (xmax, ymax), (xmin, ymax)]
    c = min(chanfrein, (xmax - xmin) * 0.45, (ymax - ymin) * 0.45)
    return [
        (xmin + c, ymin),
        (xmax - c, ymin),
        (xmax, ymin + c),
        (xmax, ymax - c),
        (xmax - c, ymax),
        (xmin + c, ymax),
        (xmin, ymax - c),
        (xmin, ymin + c),
    ]


def ajouter_tronc_prisme(
    bm: bmesh.types.BMesh,
    z0: float,
    z1: float,
    boite0: tuple[float, float, float, float],
    boite1: tuple[float, float, float, float],
    mat_idx: int,
    *,
    chanfrein0: float = 0.0,
    chanfrein1: float = 0.0,
    lisse: bool = False,
) -> None:
    """Ajoute un prisme trapézoïdal (rectangulaire ou octogonal chanfreiné) fermé."""
    c0 = _contour_rectangle(*boite0, chanfrein0)
    c1 = _contour_rectangle(*boite1, chanfrein1)
    n = len(c0)
    bas = [bm.verts.new((x, y, z0)) for x, y in c0]
    haut = [bm.verts.new((x, y, z1)) for x, y in c1]

    _poser_face(bm, list(reversed(bas)), mat_idx, lisse=lisse)
    _poser_face(bm, list(haut), mat_idx, lisse=lisse)
    for i in range(n):
        j = (i + 1) % n
        _poser_face(bm, [bas[i], bas[j], haut[j], haut[i]], mat_idx, lisse=lisse)


def ajouter_poutre_entre(
    bm: bmesh.types.BMesh,
    p0: Vector,
    p1: Vector,
    epaisseur_u: float,
    epaisseur_v: float,
    mat_idx: int,
    *,
    ref_v: Vector | None = None,
) -> None:
    """Ajoute une barre prismatique fermée reliant deux points 3D."""
    delta = p1 - p0
    if delta.length < 1e-5:
        return
    axe = delta.normalized()
    if ref_v is not None and abs(axe.dot(ref_v.normalized())) < 0.95:
        u = ref_v.cross(axe).normalized()
        v = axe.cross(u).normalized()
    else:
        u, v, _ = _base_orthonormee(axe)
    hu = epaisseur_u * 0.5
    hv = epaisseur_v * 0.5

    b = [
        bm.verts.new(p0 - hu * u - hv * v),
        bm.verts.new(p0 + hu * u - hv * v),
        bm.verts.new(p0 + hu * u + hv * v),
        bm.verts.new(p0 - hu * u + hv * v),
    ]
    t = [
        bm.verts.new(p1 - hu * u - hv * v),
        bm.verts.new(p1 + hu * u - hv * v),
        bm.verts.new(p1 + hu * u + hv * v),
        bm.verts.new(p1 - hu * u + hv * v),
    ]
    _poser_face(bm, [b[0], b[3], b[2], b[1]], mat_idx)
    _poser_face(bm, [t[0], t[1], t[2], t[3]], mat_idx)
    for i in range(4):
        j = (i + 1) % 4
        _poser_face(bm, [b[i], b[j], t[j], t[i]], mat_idx)


def ajouter_pyramide_rivet(
    bm: bmesh.types.BMesh,
    centre: Vector,
    normale: Vector,
    demi_largeur: float,
    hauteur: float,
    mat_idx: int,
) -> None:
    """Ajoute une tête de rivet forgée à facettes (pyramide carrée fermée)."""
    u, v, w = _base_orthonormee(normale)
    r = demi_largeur
    p0 = bm.verts.new(centre - r * u - r * v)
    p1 = bm.verts.new(centre + r * u - r * v)
    p2 = bm.verts.new(centre + r * u + r * v)
    p3 = bm.verts.new(centre - r * u + r * v)
    sommet = bm.verts.new(centre + hauteur * w)

    _poser_face(bm, [p0, p3, p2, p1], mat_idx)
    _poser_face(bm, [p0, p1, sommet], mat_idx)
    _poser_face(bm, [p1, p2, sommet], mat_idx)
    _poser_face(bm, [p2, p3, sommet], mat_idx)
    _poser_face(bm, [p3, p0, sommet], mat_idx)


def ajouter_cylindre_oriente(
    bm: bmesh.types.BMesh,
    centre: Vector,
    axe: Vector,
    rayon: float,
    longueur: float,
    mat_idx: int,
    *,
    segments: int = 6,
    lisse: bool = False,
) -> None:
    """Ajoute un cylindre fermé centré sur `centre`, orienté selon `axe`."""
    u, v, w = _base_orthonormee(axe)
    hl = longueur * 0.5
    p_bas = centre - hl * w
    p_haut = centre + hl * w
    bas = []
    haut = []
    for s in range(segments):
        ang = 2.0 * math.pi * s / segments
        radial = (math.cos(ang) * u + math.sin(ang) * v) * rayon
        bas.append(bm.verts.new(p_bas + radial))
        haut.append(bm.verts.new(p_haut + radial))

    _poser_face(bm, list(reversed(bas)), mat_idx, lisse=False)
    _poser_face(bm, list(haut), mat_idx, lisse=False)
    for s in range(segments):
        sn = (s + 1) % segments
        _poser_face(bm, [bas[s], bas[sn], haut[sn], haut[s]], mat_idx, lisse=lisse)


def ajouter_anneau_fer(
    bm: bmesh.types.BMesh,
    centre: Vector,
    u: Vector,
    v: Vector,
    w: Vector,
    w0: float,
    w1: float,
    r_int: float,
    r_ext: float,
    mat_idx: int,
    *,
    segments: int = 12,
) -> None:
    """Ajoute un cerclage métallique creux fermé (section rectangulaire)."""
    anneaux: list[list[bmesh.types.BMVert]] = []
    profil = ((r_int, w0), (r_ext, w0), (r_ext, w1), (r_int, w1))
    for r, z_loc in profil:
        couronne = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            pt = centre + (math.cos(ang) * u + math.sin(ang) * v) * r + z_loc * w
            couronne.append(bm.verts.new(pt))
        anneaux.append(couronne)

    for k in range(4):
        kn = (k + 1) % 4
        # Facettes extérieures lisses sur le pourtour cylindrique uniquement.
        est_flanc_cyl = k in (1, 3)
        for s in range(segments):
            sn = (s + 1) % segments
            _poser_face(
                bm,
                [anneaux[k][s], anneaux[k][sn], anneaux[kn][sn], anneaux[kn][s]],
                mat_idx,
                lisse=est_flanc_cyl,
            )


def ajouter_haut_parleur(
    bm: bmesh.types.BMesh,
    centre: Vector,
    normale: Vector,
    rayon_ext: float,
    profondeur_cone: float,
    mat_cone: int,
    mat_centre: int,
    *,
    segments: int = 10,
) -> None:
    """Ajoute un haut-parleur sculpté étanche (suspension, cône et dôme central)."""
    u, v, w = _base_orthonormee(normale)
    w_arriere = -profondeur_cone - 0.014
    profil = (
        (rayon_ext, w_arriere),
        (rayon_ext, 0.0),
        (rayon_ext * 0.91, 0.022),
        (rayon_ext * 0.78, 0.002),
        (rayon_ext * 0.30, -profondeur_cone),
        (rayon_ext * 0.24, -profondeur_cone + 0.032),
    )
    anneaux: list[list[bmesh.types.BMVert]] = []
    for r, z_loc in profil:
        couronne = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            pt = centre + (math.cos(ang) * u + math.sin(ang) * v) * r + z_loc * w
            couronne.append(bm.verts.new(pt))
        anneaux.append(couronne)

    apex = bm.verts.new(centre + (-profondeur_cone + 0.044) * w)
    _poser_face(bm, list(reversed(anneaux[0])), mat_cone, lisse=False)

    for k in range(len(profil) - 1):
        mat_bande = mat_centre if k == len(profil) - 2 else mat_cone
        lisse_bande = k >= 1
        for s in range(segments):
            sn = (s + 1) % segments
            _poser_face(
                bm,
                [anneaux[k][s], anneaux[k][sn], anneaux[k + 1][sn], anneaux[k + 1][s]],
                mat_bande,
                lisse=lisse_bande,
            )

    dernier = anneaux[-1]
    for s in range(segments):
        sn = (s + 1) % segments
        _poser_face(bm, [dernier[s], dernier[sn], apex], mat_centre, lisse=True)


def ajouter_grille_losange(
    bm: bmesh.types.BMesh,
    cx: float,
    y_avant: float,
    z_min: float,
    z_max: float,
    largeur: float,
    mat_grille: int,
    mat_cadre: int,
    *,
    decalages: tuple[float, ...] = (-0.24, 0.0, 0.24),
    epaisseur_barre: float = 0.018,
    profondeur_barre: float = 0.018,
) -> None:
    """Construit une grille losangée 3D découpée proprement dans son cadre avant (-Y)."""
    hw = largeur * 0.5
    cz = (z_min + z_max) * 0.5
    hh = (z_max - z_min) * 0.5
    ref_y = Vector((0.0, 1.0, 0.0))

    # Diagonales +45° (v - u = c) et -45° (v + u = c), légèrement décalées en Y
    # pour éviter toute coplanarité aux croisements.
    for c in decalages:
        t0 = max(-hw, -hh - c)
        t1 = min(hw, hh - c)
        if t1 - t0 > 0.04:
            p0 = Vector((cx + t0, y_avant - 0.004, cz + t0 + c))
            p1 = Vector((cx + t1, y_avant - 0.004, cz + t1 + c))
            ajouter_poutre_entre(bm, p0, p1, epaisseur_barre, profondeur_barre, mat_grille, ref_v=ref_y)

        s0 = max(-hw, c - hh)
        s1 = min(hw, c + hh)
        if s1 - s0 > 0.04:
            q0 = Vector((cx + s0, y_avant + 0.004, cz + c - s0))
            q1 = Vector((cx + s1, y_avant + 0.004, cz + c - s1))
            ajouter_poutre_entre(bm, q0, q1, epaisseur_barre, profondeur_barre, mat_grille, ref_v=ref_y)

    # Cadre de maintien biseauté autour de la grille.
    ep_cadre = 0.026
    prof_cadre = 0.032
    ajouter_boite(bm, (cx, y_avant, z_max + ep_cadre * 0.35), (largeur + ep_cadre * 1.4, prof_cadre, ep_cadre), mat_cadre)
    ajouter_boite(bm, (cx, y_avant, z_min - ep_cadre * 0.35), (largeur + ep_cadre * 1.4, prof_cadre, ep_cadre), mat_cadre)
    ajouter_boite(bm, (cx - hw - ep_cadre * 0.35, y_avant, cz), (ep_cadre, prof_cadre, z_max - z_min), mat_cadre)
    ajouter_boite(bm, (cx + hw + ep_cadre * 0.35, y_avant, cz), (ep_cadre, prof_cadre, z_max - z_min), mat_cadre)


def _echantillonner_bezier(
    p0: Vector, p1: Vector, p2: Vector, p3: Vector, segments: int
) -> list[Vector]:
    pts: list[Vector] = []
    for i in range(segments + 1):
        t = i / segments
        u = 1.0 - t
        pt = (
            (u ** 3) * p0
            + 3.0 * (u ** 2) * t * p1
            + 3.0 * u * (t ** 2) * p2
            + (t ** 3) * p3
        )
        pts.append(pt)
    return pts


def ajouter_cable_givre(
    bm: bmesh.types.BMesh,
    p0: Vector,
    p1: Vector,
    p2: Vector,
    p3: Vector,
    rayon: float,
    mat_cable: int,
    mat_collier: int,
    *,
    segments_courbe: int = 8,
    segments_cercle: int = 6,
) -> None:
    """Balaye un câble givré fermé le long d'une courbe de Bézier avec colliers d'embout."""
    pts = _echantillonner_bezier(p0, p1, p2, p3, segments_courbe)
    t_init = (pts[1] - pts[0]).normalized()
    u, v, _ = _base_orthonormee(t_init)

    anneaux: list[list[bmesh.types.BMVert]] = []
    for idx, pt in enumerate(pts):
        if idx == 0:
            tk = (pts[1] - pts[0]).normalized()
        elif idx == len(pts) - 1:
            tk = (pts[-1] - pts[-2]).normalized()
        else:
            tk = (pts[idx + 1] - pts[idx - 1]).normalized()

        u_proj = u - tk * u.dot(tk)
        if u_proj.length > 1e-5:
            u = u_proj.normalized()
        else:
            u, _, _ = _base_orthonormee(tk)
        v = tk.cross(u).normalized()

        couronne = []
        for s in range(segments_cercle):
            ang = 2.0 * math.pi * s / segments_cercle
            som = pt + (math.cos(ang) * u + math.sin(ang) * v) * rayon
            couronne.append(bm.verts.new(som))
        anneaux.append(couronne)

    _poser_face(bm, list(reversed(anneaux[0])), mat_cable, lisse=False)
    _poser_face(bm, list(anneaux[-1]), mat_cable, lisse=False)
    for idx in range(len(anneaux) - 1):
        for s in range(segments_cercle):
            sn = (s + 1) % segments_cercle
            _poser_face(
                bm,
                [anneaux[idx][s], anneaux[idx][sn], anneaux[idx + 1][sn], anneaux[idx + 1][s]],
                mat_cable,
                lisse=True,
            )

    # Colliers métalliques oxydés aux deux raccords.
    t_debut = (pts[1] - pts[0]).normalized()
    t_fin = (pts[-1] - pts[-2]).normalized()
    ajouter_cylindre_oriente(bm, pts[0] + t_debut * 0.025, t_debut, rayon * 1.55, 0.055, mat_collier, segments=6)
    ajouter_cylindre_oriente(bm, pts[-1] - t_fin * 0.025, t_fin, rayon * 1.55, 0.055, mat_collier, segments=6)


def ajouter_poutrelle_i(
    bm: bmesh.types.BMesh,
    cx: float,
    cy: float,
    z0: float,
    z1: float,
    largeur_aile_x: float,
    profondeur_y: float,
    mat_idx: int,
) -> None:
    """Ajoute une poutrelle métallique verticale en I (âme + deux semelles avant/arrière)."""
    hauteur = z1 - z0
    cz = (z0 + z1) * 0.5
    ep_semelle = 0.026
    ep_ame = 0.032
    # Semelle avant (-Y) et semelle arrière (+Y).
    ajouter_boite(bm, (cx, cy - profondeur_y * 0.5 + ep_semelle * 0.5, cz), (largeur_aile_x, ep_semelle, hauteur), mat_idx)
    ajouter_boite(bm, (cx, cy + profondeur_y * 0.5 - ep_semelle * 0.5, cz), (largeur_aile_x, ep_semelle, hauteur), mat_idx)
    # Âme centrale.
    ajouter_boite(bm, (cx, cy, cz), (ep_ame, profondeur_y - ep_semelle * 1.8, hauteur), mat_idx)


def construire_socle_et_ossature(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Tier 1 : socle trapézoïdal en basalte sombre et poutrelles d'acier riveté."""
    m_basalte = mats["Mat_BasalteSombre"]
    m_acier = mats["Mat_AcierArdoise"]
    m_rouille = mats["Mat_FerPatineRouille"]
    m_vdg = mats["Mat_VertDeGrisFroid"]

    # Grand socle trapézoïdal principal en basalte (emprise compacte ~1,26 × 1,08 m, Z = 0).
    ajouter_tronc_prisme(
        bm,
        0.00,
        0.34,
        (-0.62, +0.64, -0.54, +0.54),
        (-0.56, +0.58, -0.46, +0.46),
        m_basalte,
        chanfrein0=0.14,
        chanfrein1=0.11,
    )
    # Assise supérieure en gradin pour la tour d'amplificateurs.
    ajouter_tronc_prisme(
        bm,
        0.34,
        0.46,
        (-0.55, +0.20, -0.40, +0.40),
        (-0.52, +0.18, -0.36, +0.36),
        m_basalte,
        chanfrein0=0.07,
        chanfrein1=0.06,
    )
    # Bastion droit en basalte portant le berceau du tambour nordique.
    ajouter_tronc_prisme(
        bm,
        0.34,
        0.56,
        (+0.18, +0.58, -0.34, +0.24),
        (+0.22, +0.54, -0.28, +0.18),
        m_basalte,
        chanfrein0=0.06,
        chanfrein1=0.05,
    )

    # Quatre contreforts trapézoïdaux posés à plat sur Z = 0 aux angles du socle.
    for sx, sy in ((-1.0, -1.0), (+1.0, -1.0), (-1.0, +1.0), (+1.0, +1.0)):
        rad = Vector((sx, sy, 0.0)).normalized()
        tang = Vector((-rad.y, rad.x, 0.0))
        ancre = Vector((0.01 + sx * 0.50, sy * 0.42, 0.0))
        bas_pts = [
            ancre - 0.08 * rad - 0.065 * tang,
            ancre + 0.10 * rad - 0.065 * tang,
            ancre + 0.10 * rad + 0.065 * tang,
            ancre - 0.08 * rad + 0.065 * tang,
        ]
        haut_pts = [
            ancre - 0.08 * rad - 0.048 * tang + Vector((0.0, 0.0, 0.30)),
            ancre + 0.01 * rad - 0.048 * tang + Vector((0.0, 0.0, 0.30)),
            ancre + 0.01 * rad + 0.048 * tang + Vector((0.0, 0.0, 0.30)),
            ancre - 0.08 * rad + 0.048 * tang + Vector((0.0, 0.0, 0.30)),
        ]
        vb = [bm.verts.new(p) for p in bas_pts]
        vh = [bm.verts.new(p) for p in haut_pts]
        _poser_face(bm, [vb[0], vb[3], vb[2], vb[1]], m_basalte)
        _poser_face(bm, [vh[0], vh[1], vh[2], vh[3]], m_basalte)
        for i in range(4):
            j = (i + 1) % 4
            _poser_face(bm, [vb[i], vb[j], vh[j], vh[i]], m_basalte)

    # Plaque frontale gravée sur le socle + bandeau oxydé vert-de-gris.
    ajouter_boite(bm, (-0.22, -0.49, 0.18), (0.48, 0.06, 0.22), m_rouille)
    ajouter_boite(bm, (-0.22, -0.525, 0.18), (0.36, 0.025, 0.06), m_vdg)

    # Trois poutrelles d'acier ardoise structurant la tour d'amplis (gauche, droite, épine dorsale).
    ajouter_poutrelle_i(bm, -0.555, +0.01, 0.16, 2.58, 0.095, 0.46, m_acier)
    ajouter_poutrelle_i(bm, +0.115, +0.01, 0.16, 2.58, 0.095, 0.44, m_acier)
    ajouter_poutrelle_i(bm, -0.22, +0.34, 0.20, 2.66, 0.16, 0.12, m_acier)

    # Goussets inclinés d'ancrage des poutrelles dans le basalte.
    ajouter_boite(bm, (-0.56, -0.25, 0.38), (0.11, 0.18, 0.24), m_rouille, rot_euler=(0.35, 0.0, 0.0))
    ajouter_boite(bm, (+0.12, -0.24, 0.38), (0.11, 0.18, 0.24), m_rouille, rot_euler=(0.35, 0.0, 0.0))
    ajouter_boite(bm, (-0.56, +0.26, 0.38), (0.11, 0.18, 0.24), m_rouille, rot_euler=(-0.35, 0.0, 0.0))
    ajouter_boite(bm, (+0.12, +0.26, 0.38), (0.11, 0.18, 0.24), m_rouille, rot_euler=(-0.35, 0.0, 0.0))

    # Plaques horizontales de liaison avant/arrière à la base et entre étages.
    ajouter_boite(bm, (-0.22, -0.32, 0.46), (0.74, 0.05, 0.08), m_acier)
    ajouter_boite(bm, (-0.22, +0.32, 0.46), (0.74, 0.05, 0.08), m_acier)
    ajouter_boite(bm, (-0.22, -0.29, 1.45), (0.72, 0.05, 0.07), m_acier)

    # Rivets forgés saillants sur la face avant des poutrelles et plaques.
    norm_avant = Vector((0.0, -1.0, 0.0))
    for z_riv in (0.62, 1.00, 1.38, 1.72, 2.10, 2.46):
        ajouter_pyramide_rivet(bm, Vector((-0.555, -0.22, z_riv)), norm_avant, 0.016, 0.018, m_rouille)
        ajouter_pyramide_rivet(bm, Vector((+0.115, -0.21, z_riv)), norm_avant, 0.016, 0.018, m_rouille)
    for x_riv in (-0.42, -0.22, -0.02):
        ajouter_pyramide_rivet(bm, Vector((x_riv, -0.345, 0.46)), norm_avant, 0.015, 0.016, m_rouille)
        ajouter_pyramide_rivet(bm, Vector((x_riv, -0.315, 1.45)), norm_avant, 0.015, 0.016, m_rouille)


def construire_caisson_ampli(
    bm: bmesh.types.BMesh,
    *,
    cx: float,
    cy: float,
    z0: float,
    z1: float,
    largeur: float,
    profondeur: float,
    mats: dict[str, int],
    avec_bandeau_reglages: bool,
) -> None:
    """Construit un caisson d'amplificateur blindé à cavité encastrée, cône et grille losangée."""
    m_acier = mats["Mat_AcierArdoise"]
    m_rouille = mats["Mat_FerPatineRouille"]
    m_vdg = mats["Mat_VertDeGrisFroid"]
    m_cavite = mats["Mat_CaviteSombre"]

    hauteur = z1 - z0
    cz = (z0 + z1) * 0.5
    y_avant = cy - profondeur * 0.5
    y_arriere = cy + profondeur * 0.5
    prof_cav = 0.095
    ep_bord = 0.065

    # Bloc arrière massif du caisson (en fer patiné rouille).
    prof_bloc = profondeur - prof_cav
    y_bloc = y_arriere - prof_bloc * 0.5
    ajouter_boite(bm, (cx, y_bloc, cz), (largeur, prof_bloc, hauteur), m_rouille)

    # Fond sombre de la cavité acoustique devant le bloc arrière.
    largeur_baie = largeur - ep_bord * 2.0
    z_baie_bas = z0 + ep_bord
    z_baie_haut = z1 - (0.20 if avec_bandeau_reglages else ep_bord)
    hauteur_baie = z_baie_haut - z_baie_bas
    cz_baie = (z_baie_bas + z_baie_haut) * 0.5
    ajouter_boite(
        bm,
        (cx, y_avant + prof_cav - 0.012, cz_baie),
        (largeur_baie + 0.01, 0.024, hauteur_baie + 0.01),
        m_cavite,
    )

    # Quatre parois avant blindées encadrant la cavité acoustique.
    y_cadre = y_avant + prof_cav * 0.5
    ajouter_boite(bm, (cx - largeur * 0.5 + ep_bord * 0.5, y_cadre, cz), (ep_bord, prof_cav, hauteur), m_rouille)
    ajouter_boite(bm, (cx + largeur * 0.5 - ep_bord * 0.5, y_cadre, cz), (ep_bord, prof_cav, hauteur), m_rouille)
    ajouter_boite(bm, (cx, y_cadre, z0 + ep_bord * 0.5), (largeur_baie, prof_cav, ep_bord), m_rouille)

    ep_linteau = z1 - z_baie_haut
    ajouter_boite(bm, (cx, y_cadre, z_baie_haut + ep_linteau * 0.5), (largeur_baie, prof_cav, ep_linteau), m_rouille)

    # Bandeau supérieur de réglages industriels (caisson supérieur) : boutons et visière blindée.
    if avec_bandeau_reglages:
        z_pan = z_baie_haut + ep_linteau * 0.45
        ajouter_boite(bm, (cx, y_avant - 0.008, z_pan), (largeur_baie - 0.04, 0.028, 0.095), m_cavite)
        norm_avant = Vector((0.0, -1.0, 0.0))
        for dx_btn in (-0.12, 0.0, +0.12):
            ajouter_cylindre_oriente(
                bm,
                Vector((cx + dx_btn, y_avant - 0.032, z_pan)),
                norm_avant,
                0.024,
                0.032,
                m_vdg,
                segments=6,
            )
        # Visière blindée inclinée au sommet du caisson supérieur.
        ajouter_boite(
            bm,
            (cx, y_avant - 0.026, z1 + 0.012),
            (largeur + 0.06, 0.14, 0.055),
            m_acier,
            rot_euler=(0.18, 0.0, 0.0),
        )
    else:
        # Casquette blindée d'angle sur le caisson inférieur.
        ajouter_boite(bm, (cx, y_avant - 0.018, z1 - 0.015), (largeur + 0.05, 0.09, 0.05), m_acier)

    # Renforts anguleux d'acier ardoise sur les 4 arêtes verticales et nervures latérales/arrière.
    for sx in (-1.0, +1.0):
        x_coin = cx + sx * (largeur * 0.5 + 0.008)
        ajouter_boite(bm, (x_coin, y_avant + 0.025, cz), (0.048, 0.09, hauteur + 0.02), m_acier)
        ajouter_boite(bm, (x_coin, y_arriere - 0.025, cz), (0.048, 0.09, hauteur + 0.02), m_acier)
        # Bandeau latéral oxydé vert-de-gris.
        ajouter_boite(bm, (cx + sx * (largeur * 0.5 + 0.016), cy, cz), (0.028, profondeur * 0.58, 0.085), m_vdg)

    # Ailettes de refroidissement industrielles à l'arrière (+Y) pour habiller toutes les vues.
    for dz_fin in (-0.22, 0.0, +0.22):
        ajouter_boite(bm, (cx, y_arriere + 0.024, cz + dz_fin), (largeur * 0.72, 0.048, 0.055), m_acier)

    # Haut-parleur encastré dans la baie acoustique.
    rayon_hp = min(largeur_baie, hauteur_baie) * 0.44
    ajouter_haut_parleur(
        bm,
        Vector((cx, y_avant + prof_cav - 0.020, cz_baie)),
        Vector((0.0, -1.0, 0.0)),
        rayon_hp,
        0.055,
        m_cavite,
        m_acier,
        segments=10,
    )

    # Grille losangée 3D en vert-de-gris froid et cadre acier.
    decalages = (-0.23, 0.0, +0.23) if not avec_bandeau_reglages else (-0.19, 0.0, +0.19)
    ajouter_grille_losange(
        bm,
        cx,
        y_avant + 0.012,
        z_baie_bas + 0.016,
        z_baie_haut - 0.016,
        largeur_baie - 0.032,
        m_vdg,
        m_acier,
        decalages=decalages,
    )


def construire_poignees_gauches(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Ajoute deux arceaux de manutention en acier boulonnés sur le flanc gauche (-X) de la poutrelle."""
    m_acier = mats["Mat_AcierArdoise"]
    for z_poignee in (1.76, 2.04):
        ajouter_boite(bm, (-0.590, -0.02, z_poignee + 0.075), (0.055, 0.036, 0.030), m_acier)
        ajouter_boite(bm, (-0.590, -0.02, z_poignee - 0.075), (0.055, 0.036, 0.030), m_acier)
        ajouter_boite(bm, (-0.618, -0.02, z_poignee), (0.026, 0.036, 0.180), m_acier)


def construire_tambour_nordique(bm: bmesh.types.BMesh, mats: dict[str, int]) -> Vector:
    """Flanc droit (+X) : tambour de guerre nordique à fût bombé, cerclages de fer, laçage et berceau.

    Retourne le point de sortie du capteur acoustique pour raccorder le câble givré sans jeu.
    """
    m_acier = mats["Mat_AcierArdoise"]
    m_rouille = mats["Mat_FerPatineRouille"]
    m_vdg = mats["Mat_VertDeGrisFroid"]
    m_bois = mats["Mat_BoisTambour"]
    m_peau = mats["Mat_PeauTambour"]

    centre = Vector((+0.42, -0.10, 0.96))
    # Peau avant tournée vers l'avant-droit-haut pour une lecture immédiate en 3/4 et isométrique.
    axe_avant = Vector((+0.45, -0.84, +0.30)).normalized()
    u, v, w = _base_orthonormee(axe_avant)

    rayon = 0.195
    longueur = 0.30
    hl = longueur * 0.5
    segments = 12

    # 1. Fût en douves de bois sombre légèrement bombé (4 anneaux axiaux).
    stations = (
        (-hl, rayon * 0.93),
        (-hl * 0.35, rayon * 1.02),
        (+hl * 0.35, rayon * 1.02),
        (+hl, rayon * 0.93),
    )
    anneaux_fut: list[list[bmesh.types.BMVert]] = []
    for z_loc, r_loc in stations:
        couronne = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            pt = centre + (math.cos(ang) * u + math.sin(ang) * v) * r_loc + z_loc * w
            couronne.append(bm.verts.new(pt))
        anneaux_fut.append(couronne)

    for k in range(len(stations) - 1):
        for s in range(segments):
            sn = (s + 1) % segments
            _poser_face(
                bm,
                [anneaux_fut[k][s], anneaux_fut[k][sn], anneaux_fut[k + 1][sn], anneaux_fut[k + 1][s]],
                m_bois,
                lisse=True,
            )

    # 2. Peaux tendues avant (+w) et arrière (-w), légèrement en creux dans le rebord.
    for signe, anneau_bord in ((-1.0, anneaux_fut[0]), (+1.0, anneaux_fut[-1])):
        w_peau = signe * (hl - 0.012)
        couronne_int = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            pt = centre + (math.cos(ang) * u + math.sin(ang) * v) * (rayon * 0.87) + w_peau * w
            couronne_int.append(bm.verts.new(pt))

        if signe > 0.0:
            _poser_face(bm, list(couronne_int), m_peau, lisse=False)
            for s in range(segments):
                sn = (s + 1) % segments
                _poser_face(
                    bm,
                    [anneau_bord[s], anneau_bord[sn], couronne_int[sn], couronne_int[s]],
                    m_peau,
                    lisse=False,
                )
        else:
            _poser_face(bm, list(reversed(couronne_int)), m_peau, lisse=False)
            for s in range(segments):
                sn = (s + 1) % segments
                _poser_face(
                    bm,
                    [couronne_int[s], couronne_int[sn], anneau_bord[sn], anneau_bord[s]],
                    m_peau,
                    lisse=False,
                )

    # 3. Trois cerclages forgés (avant, arrière et bande médiane).
    ajouter_anneau_fer(bm, centre, u, v, w, +hl - 0.048, +hl + 0.014, rayon * 0.88, rayon * 1.06, m_acier, segments=segments)
    ajouter_anneau_fer(bm, centre, u, v, w, -hl - 0.014, -hl + 0.048, rayon * 0.88, rayon * 1.06, m_acier, segments=segments)
    ajouter_anneau_fer(bm, centre, u, v, w, -0.026, +0.026, rayon * 1.00, rayon * 1.07, m_rouille, segments=segments)

    # 4. Rivets forgés sur le cerclage avant et la bande médiane.
    for k in range(6):
        ang = 2.0 * math.pi * k / 6.0
        dir_rad = math.cos(ang) * u + math.sin(ang) * v
        ajouter_pyramide_rivet(
            bm,
            centre + dir_rad * (rayon * 1.06) + (+hl - 0.018) * w,
            dir_rad,
            0.014,
            0.016,
            m_rouille,
        )
        ang_mid = ang + math.pi / 6.0
        dir_mid = math.cos(ang_mid) * u + math.sin(ang_mid) * v
        ajouter_pyramide_rivet(
            bm,
            centre + dir_mid * (rayon * 1.07),
            dir_mid,
            0.013,
            0.015,
            m_acier,
        )

    # 5. Laçage de tension en zigzag (6 chevrons en V autour du fût).
    r_corde = rayon * 1.08
    w_av = +hl - 0.032
    w_ar = -hl + 0.032
    for k in range(6):
        a0 = 2.0 * math.pi * k / 6.0
        a_mid = 2.0 * math.pi * (k + 0.5) / 6.0
        a1 = 2.0 * math.pi * (k + 1.0) / 6.0
        p_av0 = centre + (math.cos(a0) * u + math.sin(a0) * v) * r_corde + w_av * w
        p_ar = centre + (math.cos(a_mid) * u + math.sin(a_mid) * v) * r_corde + w_ar * w
        p_av1 = centre + (math.cos(a1) * u + math.sin(a1) * v) * r_corde + w_av * w
        ajouter_poutre_entre(bm, p_av0, p_ar, 0.014, 0.014, m_peau)
        ajouter_poutre_entre(bm, p_ar, p_av1, 0.014, 0.014, m_peau)

    # 6. Berceau forgé ancré sur le bastion en basalte et boulonné à la poutrelle droite.
    pivot_berceau = Vector((+0.40, -0.10, 0.63))
    ajouter_boite(bm, (+0.40, -0.10, 0.62), (0.14, 0.16, 0.18), m_acier)
    pt_bras_g = centre + (-0.707 * u - 0.707 * v) * (rayon * 1.02)
    pt_bras_d = centre + (+0.707 * u - 0.707 * v) * (rayon * 1.02)
    ajouter_poutre_entre(bm, pivot_berceau, pt_bras_g, 0.052, 0.052, m_rouille)
    ajouter_poutre_entre(bm, pivot_berceau, pt_bras_d, 0.052, 0.052, m_rouille)
    # Entretoises reliant solidement le flanc gauche du fût à la poutrelle droite (X = +0.115).
    pt_ancrage_haut = centre - u * (rayon * 1.03) + 0.03 * v
    pt_ancrage_bas = centre + (-0.90 * u - 0.43 * v) * (rayon * 1.03)
    ajouter_poutre_entre(bm, Vector((+0.115, -0.15, 0.84)), pt_ancrage_bas, 0.046, 0.046, m_acier)
    ajouter_poutre_entre(bm, Vector((+0.115, -0.15, 1.00)), pt_ancrage_haut, 0.046, 0.046, m_acier)

    # Capteur acoustique oxydé pincé exactement sur le rebord avant-gauche-haut du cerclage.
    dir_capteur = (-0.75 * u + 0.66 * v).normalized()
    pt_capteur = centre + dir_capteur * (rayon * 1.04) + (+hl - 0.025) * w
    ajouter_poutre_entre(
        bm,
        pt_capteur - dir_capteur * 0.035,
        pt_capteur + dir_capteur * 0.055,
        0.072,
        0.072,
        m_vdg,
    )
    ajouter_poutre_entre(
        bm,
        pt_capteur - 0.035 * w,
        pt_capteur + 0.035 * w,
        0.048,
        0.048,
        m_acier,
    )
    return pt_capteur + dir_capteur * 0.045 - 0.02 * v


def construire_totem_sommital(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Tier 4-5 : totem métallique nordique couronnant le pilier (Z = 2,38 → 3,40 m) et fente bleu glacier."""
    m_basalte = mats["Mat_BasalteSombre"]
    m_acier = mats["Mat_AcierArdoise"]
    m_rouille = mats["Mat_FerPatineRouille"]
    m_vdg = mats["Mat_VertDeGrisFroid"]
    m_glacier = mats["Mat_TotemGlacier"]

    cx = -0.22
    cy = +0.02

    # Socle intermédiaire en gradins reliant le caisson supérieur au totem.
    ajouter_tronc_prisme(
        bm,
        2.38,
        2.56,
        (cx - 0.26, cx + 0.26, cy - 0.24, cy + 0.24),
        (cx - 0.20, cx + 0.20, cy - 0.19, cy + 0.19),
        m_basalte,
        chanfrein0=0.06,
        chanfrein1=0.05,
    )
    # Ceinture d'acier riveté + petits repères lumineux horizontaux sur le col.
    ajouter_boite(bm, (cx, cy, 2.55), (0.44, 0.40, 0.055), m_acier)
    ajouter_boite(bm, (cx, cy - 0.205, 2.55), (0.14, 0.025, 0.026), m_glacier)
    ajouter_boite(bm, (cx - 0.225, cy, 2.55), (0.025, 0.12, 0.026), m_glacier)
    ajouter_boite(bm, (cx + 0.225, cy, 2.55), (0.025, 0.12, 0.026), m_glacier)

    # Deux lames monolithiques jumelles encadrant la fente lumineuse centrale (X = cx ± 0,048).
    for sx in (-1.0, +1.0):
        x_int0 = cx + sx * 0.048
        x_ext0 = cx + sx * 0.175
        x_int1 = cx + sx * 0.044
        x_ext1 = cx + sx * 0.145
        x_int2 = cx + sx * 0.036
        x_ext2 = cx + sx * 0.095
        x_pic0 = cx + sx * 0.046
        x_pic1 = cx + sx * 0.066

        b0 = (min(x_int0, x_ext0), max(x_int0, x_ext0), cy - 0.17, cy + 0.17)
        b1 = (min(x_int1, x_ext1), max(x_int1, x_ext1), cy - 0.15, cy + 0.15)
        b2 = (min(x_int2, x_ext2), max(x_int2, x_ext2), cy - 0.11, cy + 0.11)
        b_pic = (min(x_pic0, x_pic1), max(x_pic0, x_pic1), cy - 0.05, cy + 0.05)

        ajouter_tronc_prisme(bm, 2.57, 2.90, b0, b1, m_acier)
        ajouter_tronc_prisme(bm, 2.90, 3.24, b1, b2, m_acier)
        ajouter_tronc_prisme(bm, 3.24, 3.40, b2, b_pic, m_acier)

        # Nervure extérieure en fer patiné rouille.
        ajouter_boite(
            bm,
            (cx + sx * 0.165, cy, 2.86),
            (0.042, 0.18, 0.56),
            m_rouille,
            rot_euler=(0.0, -sx * 0.08, 0.0),
        )

        # Deux paires d'ailettes acoustiques latérales inclinées vers le haut (silhouette nordique).
        ajouter_boite(
            bm,
            (cx + sx * 0.23, cy, 2.82),
            (0.18, 0.085, 0.065),
            m_acier,
            rot_euler=(0.0, -sx * 0.42, 0.0),
        )
        ajouter_boite(
            bm,
            (cx + sx * 0.19, cy, 3.08),
            (0.16, 0.070, 0.055),
            m_vdg,
            rot_euler=(0.0, -sx * 0.48, 0.0),
        )

        # Plaques géométriques anguleuses en vert-de-gris sur les faces avant des lames.
        ajouter_boite(
            bm,
            (cx + sx * 0.102, cy - 0.162, 2.78),
            (0.075, 0.028, 0.16),
            m_vdg,
            rot_euler=(0.0, -sx * 0.12, 0.0),
        )
        ajouter_boite(
            bm,
            (cx + sx * 0.082, cy - 0.138, 3.06),
            (0.060, 0.026, 0.14),
            m_vdg,
            rot_euler=(0.0, -sx * 0.10, 0.0),
        )

    # Étrésillon arrière et pont supérieur reliant les deux lames sans boucher la fente avant.
    ajouter_boite(bm, (cx, cy + 0.155, 2.90), (0.18, 0.045, 0.58), m_rouille)
    ajouter_boite(bm, (cx, cy, 3.24), (0.12, 0.14, 0.045), m_acier)

    # Barre cristalline centrale lumineuse bleu glacier très douce (conçue pour pulser sur le tempo).
    # Visible de face (-Y), de dos (+Y) et en 3/4 grâce à son profil losangé biseauté.
    stations_fente = (
        (2.58, 0.020, 0.060),
        (2.65, 0.036, 0.135),
        (3.14, 0.036, 0.125),
        (3.22, 0.018, 0.055),
    )
    anneaux_fente: list[list[bmesh.types.BMVert]] = []
    for z_loc, rx, ry in stations_fente:
        couronne = [
            bm.verts.new((cx, cy - ry, z_loc)),
            bm.verts.new((cx + rx, cy - ry * 0.45, z_loc)),
            bm.verts.new((cx + rx, cy + ry * 0.45, z_loc)),
            bm.verts.new((cx, cy + ry, z_loc)),
            bm.verts.new((cx - rx, cy + ry * 0.45, z_loc)),
            bm.verts.new((cx - rx, cy - ry * 0.45, z_loc)),
        ]
        anneaux_fente.append(couronne)

    _poser_face(bm, list(reversed(anneaux_fente[0])), m_glacier)
    _poser_face(bm, list(anneaux_fente[-1]), m_glacier)
    for k in range(len(anneaux_fente) - 1):
        for s in range(6):
            sn = (s + 1) % 6
            _poser_face(
                bm,
                [
                    anneaux_fente[k][s],
                    anneaux_fente[k][sn],
                    anneaux_fente[k + 1][sn],
                    anneaux_fente[k + 1][s],
                ],
                m_glacier,
            )


def construire_cables_givres(
    bm: bmesh.types.BMesh, mats: dict[str, int], prise_tambour: Vector
) -> None:
    """Construit quatre câbles givrés reliant tambour, amplificateurs, socle et totem."""
    m_cable = mats["Mat_CableGivre"]
    m_vdg = mats["Mat_VertDeGrisFroid"]

    # Câble 1 : capteur du tambour nordique → prise avant-droite du caisson inférieur.
    ajouter_cable_givre(
        bm,
        prise_tambour,
        Vector((prise_tambour.x - 0.06, prise_tambour.y - 0.14, prise_tambour.z - 0.22)),
        Vector((+0.15, -0.37, 0.78)),
        Vector((+0.08, -0.26, 0.90)),
        0.022,
        m_cable,
        m_vdg,
    )
    # Câble 2 : boucle de raccordement entre caisson inférieur et caisson supérieur (flanc droit).
    ajouter_cable_givre(
        bm,
        Vector((+0.08, -0.24, 1.30)),
        Vector((+0.24, -0.33, 1.35)),
        Vector((+0.24, -0.31, 1.60)),
        Vector((+0.05, -0.22, 1.68)),
        0.024,
        m_cable,
        m_vdg,
    )
    # Câble 3 : conduit montant du caisson supérieur vers le totem sommital (flanc gauche).
    ajouter_cable_givre(
        bm,
        Vector((-0.49, -0.14, 2.16)),
        Vector((-0.61, -0.20, 2.34)),
        Vector((-0.58, -0.14, 2.60)),
        Vector((-0.38, -0.02, 2.70)),
        0.022,
        m_cable,
        m_vdg,
    )
    # Câble 4 : câble d'alimentation ancré sur le socle basalte gauche → caisson inférieur.
    ajouter_cable_givre(
        bm,
        Vector((-0.52, -0.36, 0.34)),
        Vector((-0.63, -0.35, 0.60)),
        Vector((-0.63, -0.28, 0.94)),
        Vector((-0.52, -0.22, 1.12)),
        0.022,
        m_cable,
        m_vdg,
    )


def construire() -> bpy.types.Object:
    """Construit le maillage complet `PilierAmpli` dans la scène Blender active."""
    materiaux, mats = creer_materiaux()
    bm = bmesh.new()

    construire_socle_et_ossature(bm, mats)

    # Tier 2 : caisson d'amplificateur inférieur blindé (Z = 0,46 → 1,42 m).
    construire_caisson_ampli(
        bm,
        cx=-0.22,
        cy=+0.01,
        z0=0.46,
        z1=1.42,
        largeur=0.60,
        profondeur=0.60,
        mats=mats,
        avec_bandeau_reglages=False,
    )

    # Col d'amortissement entre les deux caissons (Z = 1,42 → 1,48 m).
    ajouter_tronc_prisme(
        bm,
        1.42,
        1.48,
        (-0.48, +0.04, -0.26, +0.28),
        (-0.46, +0.02, -0.24, +0.26),
        mats["Mat_BasalteSombre"],
        chanfrein0=0.04,
        chanfrein1=0.04,
    )

    # Tier 3 : caisson d'amplificateur supérieur blindé avec bandeau de réglages (Z = 1,48 → 2,38 m).
    construire_caisson_ampli(
        bm,
        cx=-0.22,
        cy=+0.02,
        z0=1.48,
        z1=2.38,
        largeur=0.54,
        profondeur=0.54,
        mats=mats,
        avec_bandeau_reglages=True,
    )

    construire_poignees_gauches(bm, mats)
    prise_tambour = construire_tambour_nordique(bm, mats)
    construire_totem_sommital(bm, mats)
    construire_cables_givres(bm, mats, prise_tambour)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    maillage = bpy.data.meshes.new("PilierAmpliMesh")
    bm.to_mesh(maillage)
    bm.free()

    for mat in materiaux:
        maillage.materials.append(mat)
    maillage.update()

    objet = bpy.data.objects.new("PilierAmpli", maillage)
    bpy.context.scene.collection.objects.link(objet)
    return objet


if __name__ == "__main__":
    construire()
