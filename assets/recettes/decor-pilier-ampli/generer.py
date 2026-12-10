"""Génération procédurale Blender 5.2 LTS de la pierre dressée de tertre (`decor-pilier-ampli`).

Monolithe vertical de dark fantasy nordique pour le champ de tertres des Refusés
(sans futur ni aucune machine) :
- socle trapézoïdal en basalte sombre calé par quatre contreforts biseautés et des
  pierres de cairn enneigées ;
- fût massif en pierre taillée gris-bleu à biseaux francs, entaillé d'un gradin
  coiffé de neige et relevé d'arêtes givrées ;
- trois cerclages et agrafes de fer forgé froid à rivets d'acier givré ;
- runes géométriques nordiques inventées gravées en bleu glacier retenu (V ≤ 0,65)
  sur les faces avant (-Y), arrière (+Y) et latérale (-X) ;
- sommet de menhir fendu à double pointe biseautée coiffée de neige, enserrant une
  fine veine runique bleu glacier ;
- tambour de guerre nordique (douves de bois sombre, peau tendue, laçage en zigzag
  et cerclages de fer forgé) suspendu et sanglé sur le flanc droit (+X) par des
  sangles de cuir sombre à boucles d'acier, sans aucun câble.

Conventions :
- 1 unité Blender = 1 mètre ;
- hauteur exacte 3,40 m, emprise compacte ~1,18 m × 1,00 m (adaptée à la boîte
  1,2 × 4,0 × 1,2 m de `ReglagesDuDecor.asset`), pivot au sol Z = 0, face avant -Y ;
- palette froide de champ de tertres strictement sans aucun vert (teintes froides
  dans [200° ; 230°]) ni rouge ou orangé vif (`CouleurDuDangerTests`) ;
- budget strictement inférieur à 4 000 triangles (cible ~2 300 triangles), sans
  collider, caméra ni lumière.
"""

from __future__ import annotations

import math

import bmesh
import bpy
from mathutils import Euler, Vector


# Palette froide de champ de tertres, alignée sur `decor-porte-arene` et `docs/VISION.md` :
# - aucun vert (teintes bleues/froides strictement dans [200° ; 230°]) ;
# - aucun rouge/orangé vif (hors H ∈ [345° ; 47°] avec S ≥ 0,45 et V ≥ 0,25) ;
# - valeurs lisibles sur fond sombre Workbench comme en rendu URP à contours.
PALETTE = {
    "Mat_BasalteSocle": {
        "base": (0.19, 0.23, 0.29),
        "workbench": (0.25, 0.30, 0.38),
        "metallic": 0.04,
        "roughness": 0.88,
    },
    "Mat_PierreTertre": {
        "base": (0.31, 0.37, 0.45),
        "workbench": (0.38, 0.45, 0.54),
        "metallic": 0.04,
        "roughness": 0.84,
    },
    "Mat_PierreGivree": {
        "base": (0.48, 0.56, 0.65),
        "workbench": (0.56, 0.64, 0.74),
        "metallic": 0.04,
        "roughness": 0.72,
    },
    "Mat_NeigeGivre": {
        "base": (0.72, 0.80, 0.88),
        "workbench": (0.78, 0.85, 0.92),
        "metallic": 0.02,
        "roughness": 0.68,
    },
    "Mat_FerForgeFroid": {
        "base": (0.27, 0.33, 0.42),
        "workbench": (0.33, 0.40, 0.50),
        "metallic": 0.64,
        "roughness": 0.40,
    },
    "Mat_AcierGivre": {
        "base": (0.47, 0.55, 0.65),
        "workbench": (0.56, 0.64, 0.74),
        "metallic": 0.78,
        "roughness": 0.28,
    },
    "Mat_RunesGlacier": {
        "base": (0.34, 0.54, 0.65),
        "workbench": (0.46, 0.72, 0.88),
        "metallic": 0.05,
        "roughness": 0.26,
        "emission": (0.28, 0.48, 0.62),
        "emission_strength": 0.85,
    },
    "Mat_BoisTertre": {
        "base": (0.21, 0.195, 0.175),
        "workbench": (0.28, 0.255, 0.225),
        "metallic": 0.00,
        "roughness": 0.85,
    },
    "Mat_PeauTambour": {
        "base": (0.49, 0.48, 0.41),
        "workbench": (0.56, 0.55, 0.47),
        "metallic": 0.00,
        "roughness": 0.78,
    },
    "Mat_CuirSombre": {
        "base": (0.19, 0.21, 0.25),
        "workbench": (0.25, 0.28, 0.33),
        "metallic": 0.00,
        "roughness": 0.74,
    },
}

# Axe vertical principal du monolithe (décalé de -0,15 m en X pour loger le tambour
# sur le flanc droit dans une emprise compacte < 1,20 m).
CX_FUT = -0.15
CY_FUT = 0.00

# Profil du fût en pierre dressée : (z, demi_largeur_x, demi_profondeur_y, chanfrein).
STATIONS_FUT = (
    (0.52, 0.340, 0.280, 0.085),
    (1.25, 0.320, 0.260, 0.080),
    (1.95, 0.290, 0.230, 0.075),
    (2.62, 0.250, 0.200, 0.068),
)


def _interpoler_fut(z: float) -> tuple[float, float, float]:
    """Renvoie (demi_largeur_x, demi_profondeur_y, chanfrein) du fût à l'altitude `z`."""
    if z <= STATIONS_FUT[0][0]:
        return STATIONS_FUT[0][1], STATIONS_FUT[0][2], STATIONS_FUT[0][3]
    for k in range(len(STATIONS_FUT) - 1):
        z0, rx0, ry0, c0 = STATIONS_FUT[k]
        z1, rx1, ry1, c1 = STATIONS_FUT[k + 1]
        if z <= z1:
            t = (z - z0) / (z1 - z0)
            return (
                rx0 + (rx1 - rx0) * t,
                ry0 + (ry1 - ry0) * t,
                c0 + (c1 - c0) * t,
            )
    return STATIONS_FUT[-1][1], STATIONS_FUT[-1][2], STATIONS_FUT[-1][3]


def creer_materiaux() -> tuple[list[bpy.types.Material], dict[str, int]]:
    """Crée les matériaux Principled BSDF autonomes et leurs teintes Workbench."""
    liste: list[bpy.types.Material] = []
    indices: dict[str, int] = {}
    for idx, (nom, spec) in enumerate(PALETTE.items()):
        mat = bpy.data.materials.new(name=nom)
        if not mat.use_nodes:
            mat.use_nodes = True

        base = spec["base"]
        wb = spec.get("workbench", base)
        metallic = float(spec.get("metallic", 0.0))
        roughness = float(spec.get("roughness", 0.7))
        emission = spec.get("emission")
        emission_strength = float(spec.get("emission_strength", 0.0))

        mat.diffuse_color = (wb[0], wb[1], wb[2], 1.0)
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

        em_socket = (
            bsdf.inputs["Emission Color"]
            if "Emission Color" in bsdf.inputs
            else (bsdf.inputs["Emission"] if "Emission" in bsdf.inputs else None)
        )
        if emission is not None and emission_strength > 0.0:
            if em_socket is not None:
                em_socket.default_value = (emission[0], emission[1], emission[2], 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
        else:
            if em_socket is not None:
                em_socket.default_value = (0.0, 0.0, 0.0, 1.0)
            if "Emission Strength" in bsdf.inputs:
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

    for f in (
        (v[0], v[3], v[2], v[1]),
        (v[4], v[5], v[6], v[7]),
        (v[0], v[1], v[5], v[4]),
        (v[2], v[3], v[7], v[6]),
        (v[3], v[0], v[4], v[7]),
        (v[1], v[2], v[6], v[5]),
    ):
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
    mat_sommet: int | None = None,
    lisse: bool = False,
) -> None:
    """Ajoute un prisme trapézoïdal fermé (rectangulaire ou octogonal chanfreiné)."""
    c0 = _contour_rectangle(*boite0, chanfrein0)
    c1 = _contour_rectangle(*boite1, chanfrein1)
    n = len(c0)
    bas = [bm.verts.new((x, y, z0)) for x, y in c0]
    haut = [bm.verts.new((x, y, z1)) for x, y in c1]

    _poser_face(bm, list(reversed(bas)), mat_idx, lisse=lisse)
    _poser_face(bm, list(haut), mat_sommet if mat_sommet is not None else mat_idx, lisse=lisse)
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
    """Ajoute un rivet forgé à facettes (pyramide carrée fermée)."""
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
    segments: int = 8,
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
        est_flanc_cyl = k in (1, 3)
        for s in range(segments):
            sn = (s + 1) % segments
            _poser_face(
                bm,
                [anneaux[k][s], anneaux[k][sn], anneaux[kn][sn], anneaux[kn][s]],
                mat_idx,
                lisse=est_flanc_cyl,
            )


def construire_socle_tertre(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Tier 1 : socle trapézoïdal en basalte, contreforts taillés, pierres de cairn et neige."""
    m_basalte = mats["Mat_BasalteSocle"]
    m_pierre = mats["Mat_PierreTertre"]
    m_givre = mats["Mat_PierreGivree"]
    m_neige = mats["Mat_NeigeGivre"]

    # Grand socle trapézoïdal en basalte sombre posé exactement sur Z = 0.
    ajouter_tronc_prisme(
        bm,
        0.00,
        0.34,
        (-0.57, +0.55, -0.49, +0.49),
        (-0.50, +0.48, -0.41, +0.41),
        m_basalte,
        chanfrein0=0.15,
        chanfrein1=0.12,
        mat_sommet=m_pierre,
    )
    # Assise supérieure en gradin de pierre de tertre sous le fût.
    ajouter_tronc_prisme(
        bm,
        0.34,
        0.48,
        (CX_FUT - 0.41, CX_FUT + 0.41, -0.36, +0.36),
        (CX_FUT - 0.37, CX_FUT + 0.37, -0.32, +0.32),
        m_pierre,
        chanfrein0=0.10,
        chanfrein1=0.09,
        mat_sommet=m_givre,
    )
    # Biseau givré d'épaulement faisant transition avec la base du fût.
    ajouter_tronc_prisme(
        bm,
        0.48,
        0.55,
        (CX_FUT - 0.37, CX_FUT + 0.37, -0.32, +0.32),
        (CX_FUT - 0.34, CX_FUT + 0.34, -0.28, +0.28),
        m_givre,
        chanfrein0=0.09,
        chanfrein1=0.085,
        mat_sommet=m_neige,
    )

    # Quatre contreforts taillés posés à plat sur Z = 0 aux angles du socle.
    for sx, sy in ((-1.0, -1.0), (+1.0, -1.0), (-1.0, +1.0), (+1.0, +1.0)):
        rad = Vector((sx, sy, 0.0)).normalized()
        tang = Vector((-rad.y, rad.x, 0.0))
        ancre = Vector((-0.01 + sx * 0.45, sy * 0.38, 0.0))
        bas_pts = [
            ancre - 0.08 * rad - 0.075 * tang,
            ancre + 0.11 * rad - 0.075 * tang,
            ancre + 0.11 * rad + 0.075 * tang,
            ancre - 0.08 * rad + 0.075 * tang,
        ]
        haut_pts = [
            ancre - 0.08 * rad - 0.055 * tang + Vector((0.0, 0.0, 0.28)),
            ancre + 0.02 * rad - 0.055 * tang + Vector((0.0, 0.0, 0.28)),
            ancre + 0.02 * rad + 0.055 * tang + Vector((0.0, 0.0, 0.28)),
            ancre - 0.08 * rad + 0.055 * tang + Vector((0.0, 0.0, 0.28)),
        ]
        coiffe_pts = [
            ancre - 0.08 * rad - 0.042 * tang + Vector((0.0, 0.0, 0.33)),
            ancre - 0.02 * rad - 0.042 * tang + Vector((0.0, 0.0, 0.33)),
            ancre - 0.02 * rad + 0.042 * tang + Vector((0.0, 0.0, 0.33)),
            ancre - 0.08 * rad + 0.042 * tang + Vector((0.0, 0.0, 0.33)),
        ]
        vb = [bm.verts.new(p) for p in bas_pts]
        vh = [bm.verts.new(p) for p in haut_pts]
        vc = [bm.verts.new(p) for p in coiffe_pts]
        _poser_face(bm, [vb[0], vb[3], vb[2], vb[1]], m_pierre)
        _poser_face(bm, [vc[0], vc[1], vc[2], vc[3]], m_neige)
        for i in range(4):
            j = (i + 1) % 4
            _poser_face(bm, [vb[i], vb[j], vh[j], vh[i]], m_pierre)
            _poser_face(bm, [vh[i], vh[j], vc[j], vc[i]], m_givre)

    # Pierres de cairn taillées et givrées calées autour du socle (ancrage de tertre).
    ajouter_tronc_prisme(
        bm,
        0.34,
        0.54,
        (+0.22, +0.47, -0.26, +0.16),
        (+0.26, +0.42, -0.20, +0.10),
        m_pierre,
        chanfrein0=0.05,
        chanfrein1=0.04,
        mat_sommet=m_neige,
    )
    ajouter_tronc_prisme(
        bm,
        0.00,
        0.24,
        (-0.56, -0.32, -0.46, -0.24),
        (-0.52, -0.36, -0.41, -0.27),
        m_pierre,
        chanfrein0=0.05,
        chanfrein1=0.04,
        mat_sommet=m_neige,
    )
    ajouter_tronc_prisme(
        bm,
        0.00,
        0.22,
        (+0.30, +0.54, +0.18, +0.44),
        (+0.34, +0.49, +0.22, +0.38),
        m_pierre,
        chanfrein0=0.05,
        chanfrein1=0.04,
        mat_sommet=m_givre,
    )

    # Congères de neige compactée sur les épaulements avant et droit du socle.
    ajouter_tronc_prisme(
        bm,
        0.34,
        0.41,
        (-0.46, +0.12, -0.40, -0.30),
        (-0.41, +0.06, -0.37, -0.32),
        m_neige,
        chanfrein0=0.03,
        chanfrein1=0.02,
    )
    ajouter_tronc_prisme(
        bm,
        0.34,
        0.42,
        (+0.24, +0.46, -0.38, -0.24),
        (+0.28, +0.42, -0.34, -0.26),
        m_neige,
        chanfrein0=0.03,
        chanfrein1=0.02,
    )


def construire_fut_monolithe(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Tier 2 : fût en pierre taillée gris-bleu à biseaux francs, gradin enneigé et arêtes givrées."""
    m_basalte = mats["Mat_BasalteSocle"]
    m_pierre = mats["Mat_PierreTertre"]
    m_givre = mats["Mat_PierreGivree"]
    m_neige = mats["Mat_NeigeGivre"]

    # Corps principal du monolithe (3 tronçons octogonaux chanfreinés empilés sans couture).
    anneaux: list[list[bmesh.types.BMVert]] = []
    for z, rx, ry, ch in STATIONS_FUT:
        contour = _contour_rectangle(CX_FUT - rx, CX_FUT + rx, CY_FUT - ry, CY_FUT + ry, ch)
        anneaux.append([bm.verts.new((x, y, z)) for x, y in contour])

    _poser_face(bm, list(reversed(anneaux[0])), m_pierre)
    _poser_face(bm, list(anneaux[-1]), m_givre)
    for k in range(len(anneaux) - 1):
        for i in range(8):
            j = (i + 1) % 8
            # Les quatre pans chanfreinés (indices impairs) prennent la pierre givrée
            # pour découper nettement les arêtes du monolithe en vue de trois quarts.
            mat_pan = m_givre if (i % 2 == 1) else m_pierre
            _poser_face(bm, [anneaux[k][i], anneaux[k][j], anneaux[k + 1][j], anneaux[k + 1][i]], mat_pan)

    # Tables runiques parallèles à la pente du fût (fond sombre gravé) sur les faces avant (-Y) et arrière (+Y).
    for signe_y in (-1.0, +1.0):
        for z_bas, z_haut in ((0.90, 1.54), (1.80, 2.40)):
            rx0, ry0, _ = _interpoler_fut(z_bas)
            rx1, ry1, _ = _interpoler_fut(z_haut)
            if signe_y < 0.0:
                b0 = (CX_FUT - rx0 * 0.58, CX_FUT + rx0 * 0.58, CY_FUT - ry0 - 0.007, CY_FUT - ry0 + 0.015)
                b1 = (CX_FUT - rx1 * 0.58, CX_FUT + rx1 * 0.58, CY_FUT - ry1 - 0.007, CY_FUT - ry1 + 0.015)
            else:
                b0 = (CX_FUT - rx0 * 0.58, CX_FUT + rx0 * 0.58, CY_FUT + ry0 - 0.015, CY_FUT + ry0 + 0.007)
                b1 = (CX_FUT - rx1 * 0.58, CX_FUT + rx1 * 0.58, CY_FUT + ry1 - 0.015, CY_FUT + ry1 + 0.007)
            ajouter_tronc_prisme(bm, z_bas, z_haut, b0, b1, m_basalte)

    # Quatre pilastres biseautés encadrant les panneaux runiques avant et arrière.
    for signe_y in (-1.0, +1.0):
        for signe_x in (-1.0, +1.0):
            rx0, ry0, _ = _interpoler_fut(0.84)
            rx1, ry1, _ = _interpoler_fut(2.48)
            p0 = Vector((CX_FUT + signe_x * (rx0 * 0.66), CY_FUT + signe_y * (ry0 + 0.008), 0.84))
            p1 = Vector((CX_FUT + signe_x * (rx1 * 0.66), CY_FUT + signe_y * (ry1 + 0.008), 2.48))
            ajouter_poutre_entre(bm, p0, p1, 0.048, 0.032, m_givre, ref_v=Vector((0.0, 1.0, 0.0)))

    # Gradin rocheux sculpté sur le flanc gauche (-X) avec corniche coiffée de neige.
    ajouter_tronc_prisme(
        bm,
        1.18,
        1.64,
        (CX_FUT - 0.42, CX_FUT - 0.28, -0.20, +0.20),
        (CX_FUT - 0.39, CX_FUT - 0.26, -0.17, +0.17),
        m_pierre,
        chanfrein0=0.04,
        chanfrein1=0.035,
        mat_sommet=m_givre,
    )
    ajouter_tronc_prisme(
        bm,
        1.64,
        1.72,
        (CX_FUT - 0.39, CX_FUT - 0.27, -0.16, +0.16),
        (CX_FUT - 0.35, CX_FUT - 0.28, -0.12, +0.12),
        m_neige,
        chanfrein0=0.03,
        chanfrein1=0.025,
    )

    # Épaulement taillé bas sur le flanc gauche pour rompre la verticalité rectiligne.
    ajouter_tronc_prisme(
        bm,
        0.52,
        0.82,
        (CX_FUT - 0.40, CX_FUT - 0.30, -0.16, +0.18),
        (CX_FUT - 0.36, CX_FUT - 0.29, -0.13, +0.14),
        m_pierre,
        chanfrein0=0.035,
        chanfrein1=0.03,
        mat_sommet=m_neige,
    )


def construire_ferronnerie(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Tier 3 : cerclages et agrafes en fer forgé froid à rivets d'acier givré."""
    m_fer = mats["Mat_FerForgeFroid"]
    m_acier = mats["Mat_AcierGivre"]

    # Trois frettes en fer forgé cerclant le monolithe (bas, milieu, col sommital).
    for z0, z1 in ((0.70, 0.84), (1.60, 1.74), (2.46, 2.62)):
        rx0, ry0, ch0 = _interpoler_fut(z0)
        rx1, ry1, ch1 = _interpoler_fut(z1)
        marge = 0.026
        ajouter_tronc_prisme(
            bm,
            z0,
            z1,
            (CX_FUT - rx0 - marge, CX_FUT + rx0 + marge, CY_FUT - ry0 - marge, CY_FUT + ry0 + marge),
            (CX_FUT - rx1 - marge, CX_FUT + rx1 + marge, CY_FUT - ry1 - marge, CY_FUT + ry1 + marge),
            m_fer,
            chanfrein0=ch0 + 0.01,
            chanfrein1=ch1 + 0.01,
        )
        # Listel supérieur biseauté en acier givré sur chaque frette.
        ajouter_tronc_prisme(
            bm,
            z1 - 0.024,
            z1 + 0.004,
            (CX_FUT - rx1 - marge - 0.008, CX_FUT + rx1 + marge + 0.008, CY_FUT - ry1 - marge - 0.008, CY_FUT + ry1 + marge + 0.008),
            (CX_FUT - rx1 - marge + 0.006, CX_FUT + rx1 + marge - 0.006, CY_FUT - ry1 - marge + 0.006, CY_FUT + ry1 + marge - 0.006),
            m_acier,
            chanfrein0=ch1 + 0.012,
            chanfrein1=ch1 + 0.008,
        )

        # Rivets forgés saillants sur les faces avant (-Y) et arrière (+Y) de chaque frette.
        z_mid = (z0 + z1) * 0.5
        rxm, rym, _ = _interpoler_fut(z_mid)
        for signe_y in (-1.0, +1.0):
            norm = Vector((0.0, signe_y, 0.0))
            for frac_x in (-0.45, 0.0, +0.45):
                pt = Vector((CX_FUT + frac_x * rxm, CY_FUT + signe_y * (rym + marge), z_mid))
                ajouter_pyramide_rivet(bm, pt, norm, 0.017, 0.019, m_acier)

    # Quatre agrafes verticales forgées serrant le col sommital sur les angles chanfreinés.
    for sx, sy in ((-1.0, -1.0), (+1.0, -1.0), (-1.0, +1.0), (+1.0, +1.0)):
        rx_b, ry_b, ch_b = _interpoler_fut(2.26)
        rx_h, ry_h, ch_h = _interpoler_fut(2.62)
        p0 = Vector((CX_FUT + sx * (rx_b - ch_b * 0.45 + 0.018), CY_FUT + sy * (ry_b - ch_b * 0.45 + 0.018), 2.26))
        p1 = Vector((CX_FUT + sx * (rx_h - ch_h * 0.45 + 0.022), CY_FUT + sy * (ry_h - ch_h * 0.45 + 0.022), 2.74))
        ajouter_poutre_entre(bm, p0, p1, 0.052, 0.032, m_fer)
        norm_diag = Vector((sx, sy, 0.0)).normalized()
        ajouter_pyramide_rivet(bm, p0 + Vector((0.0, 0.0, 0.05)) + norm_diag * 0.014, norm_diag, 0.015, 0.016, m_acier)


def _ajouter_rune_face_y(
    bm: bmesh.types.BMesh,
    segments_xz: list[tuple[tuple[float, float], tuple[float, float]]],
    signe_y: float,
    mat_idx: int,
    *,
    epaisseur: float = 0.024,
) -> None:
    """Grave une suite de traits runiques géométriques en relief léger sur la face avant (-Y) ou arrière (+Y)."""
    ref_y = Vector((0.0, 1.0, 0.0))
    for (x0, z0), (x1, z1) in segments_xz:
        _, ry0, _ = _interpoler_fut(z0)
        _, ry1, _ = _interpoler_fut(z1)
        p0 = Vector((CX_FUT + x0, CY_FUT + signe_y * (ry0 + 0.010), z0))
        p1 = Vector((CX_FUT + x1, CY_FUT + signe_y * (ry1 + 0.010), z1))
        ajouter_poutre_entre(bm, p0, p1, epaisseur, 0.022, mat_idx, ref_v=ref_y)


def construire_runes_glacier(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Tier 4 : runes nordiques géométriques inventées gravées en bleu glacier retenu."""
    m_rune = mats["Mat_RunesGlacier"]

    # Glyphe runique inférieur (sceau de tertre inventé, Z = 0,96 → 1,48 m).
    rune_basse = [
        ((0.00, 0.96), (0.00, 1.48)),
        ((0.00, 1.46), (+0.11, 1.33)),
        ((+0.11, 1.33), (0.00, 1.20)),
        ((0.00, 1.46), (-0.11, 1.33)),
        ((-0.10, 1.13), (+0.10, 1.04)),
        ((-0.10, 1.13), (-0.10, 0.98)),
    ]
    # Glyphe runique supérieur (sceau de veille inventé, Z = 1,86 → 2,34 m).
    rune_haute = [
        ((-0.09, 1.86), (-0.06, 2.32)),
        ((+0.09, 1.86), (+0.06, 2.32)),
        ((-0.075, 2.10), (0.00, 2.22)),
        ((0.00, 2.22), (+0.075, 2.10)),
        ((+0.075, 2.10), (0.00, 1.97)),
        ((0.00, 1.97), (-0.075, 2.10)),
        ((0.00, 2.22), (0.00, 2.36)),
    ]

    # Gravure sur la face avant (-Y) et sur la face arrière (+Y).
    _ajouter_rune_face_y(bm, rune_basse, -1.0, m_rune, epaisseur=0.025)
    _ajouter_rune_face_y(bm, rune_haute, -1.0, m_rune, epaisseur=0.025)
    _ajouter_rune_face_y(bm, rune_basse, +1.0, m_rune, epaisseur=0.023)
    _ajouter_rune_face_y(bm, rune_haute, +1.0, m_rune, epaisseur=0.023)

    # Marque runique latérale discrète sur le flanc gauche (-X, au-dessus du gradin enneigé).
    ref_x = Vector((1.0, 0.0, 0.0))
    rune_flanc = [
        ((0.00, 1.88), (0.00, 2.30)),
        ((0.00, 2.28), (-0.07, 2.14)),
        ((-0.07, 2.14), (+0.07, 2.02)),
        ((+0.07, 2.02), (0.00, 1.90)),
    ]
    for (y0, z0), (y1, z1) in rune_flanc:
        rx0, _, _ = _interpoler_fut(z0)
        rx1, _, _ = _interpoler_fut(z1)
        p0 = Vector((CX_FUT - rx0 - 0.008, CY_FUT + y0, z0))
        p1 = Vector((CX_FUT - rx1 - 0.008, CY_FUT + y1, z1))
        ajouter_poutre_entre(bm, p0, p1, 0.022, 0.020, m_rune, ref_v=ref_x)


def construire_sommet_menhir(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Tier 5 : sommet de menhir fendu à double pointe biseautée enneigée (Z = 2,62 → 3,40 m)."""
    m_basalte = mats["Mat_BasalteSocle"]
    m_pierre = mats["Mat_PierreTertre"]
    m_givre = mats["Mat_PierreGivree"]
    m_neige = mats["Mat_NeigeGivre"]
    m_fer = mats["Mat_FerForgeFroid"]
    m_acier = mats["Mat_AcierGivre"]
    m_rune = mats["Mat_RunesGlacier"]

    # Base commune du couronnement (Z = 2,62 → 2,78 m).
    ajouter_tronc_prisme(
        bm,
        2.62,
        2.78,
        (CX_FUT - 0.24, CX_FUT + 0.24, CY_FUT - 0.19, CY_FUT + 0.19),
        (CX_FUT - 0.22, CX_FUT + 0.22, CY_FUT - 0.17, CY_FUT + 0.17),
        m_pierre,
        chanfrein0=0.06,
        chanfrein1=0.055,
        mat_sommet=m_basalte,
    )

    # Pointe principale gauche-centre culminant exactement à Z = 3,40 m.
    ajouter_tronc_prisme(
        bm,
        2.76,
        3.08,
        (CX_FUT - 0.22, CX_FUT - 0.035, CY_FUT - 0.165, CY_FUT + 0.165),
        (CX_FUT - 0.17, CX_FUT - 0.030, CY_FUT - 0.130, CY_FUT + 0.130),
        m_pierre,
        mat_sommet=m_givre,
    )
    ajouter_tronc_prisme(
        bm,
        3.08,
        3.40,
        (CX_FUT - 0.17, CX_FUT - 0.030, CY_FUT - 0.130, CY_FUT + 0.130),
        (CX_FUT - 0.105, CX_FUT - 0.050, CY_FUT - 0.045, CY_FUT + 0.045),
        m_givre,
        mat_sommet=m_neige,
    )

    # Pointe secondaire droite plus courte (silhouette de pierre fendue par le gel, Z = 2,76 → 3,22 m).
    ajouter_tronc_prisme(
        bm,
        2.76,
        3.02,
        (CX_FUT + 0.035, CX_FUT + 0.22, CY_FUT - 0.160, CY_FUT + 0.160),
        (CX_FUT + 0.030, CX_FUT + 0.16, CY_FUT - 0.115, CY_FUT + 0.115),
        m_pierre,
        mat_sommet=m_givre,
    )
    ajouter_tronc_prisme(
        bm,
        3.02,
        3.22,
        (CX_FUT + 0.030, CX_FUT + 0.16, CY_FUT - 0.115, CY_FUT + 0.115),
        (CX_FUT + 0.048, CX_FUT + 0.100, CY_FUT - 0.045, CY_FUT + 0.045),
        m_givre,
        mat_sommet=m_neige,
    )

    # Coiffes de neige sculptées sur les arêtes inclinées extérieures des deux pointes.
    ajouter_boite(
        bm,
        (CX_FUT - 0.145, CY_FUT, 3.20),
        (0.055, 0.14, 0.26),
        m_neige,
        rot_euler=(0.0, 0.24, 0.0),
    )
    ajouter_boite(
        bm,
        (CX_FUT + 0.132, CY_FUT, 3.09),
        (0.050, 0.13, 0.20),
        m_neige,
        rot_euler=(0.0, -0.30, 0.0),
    )
    ajouter_tronc_prisme(
        bm,
        2.62,
        2.68,
        (CX_FUT - 0.27, CX_FUT - 0.21, CY_FUT - 0.14, CY_FUT + 0.14),
        (CX_FUT - 0.25, CX_FUT - 0.22, CY_FUT - 0.10, CY_FUT + 0.10),
        m_neige,
        chanfrein0=0.02,
        chanfrein1=0.015,
    )

    # Bridage en fer forgé maintenant les deux pointes au bas de la faille (Z = 2,74 → 2,84 m).
    ajouter_boite(bm, (CX_FUT, CY_FUT - 0.165, 2.79), (0.34, 0.036, 0.068), m_fer)
    ajouter_boite(bm, (CX_FUT, CY_FUT + 0.165, 2.79), (0.34, 0.036, 0.068), m_fer)
    for signe_y in (-1.0, +1.0):
        norm = Vector((0.0, signe_y, 0.0))
        for dx in (-0.11, +0.11):
            ajouter_pyramide_rivet(
                bm,
                Vector((CX_FUT + dx, CY_FUT + signe_y * 0.183, 2.79)),
                norm,
                0.014,
                0.016,
                m_acier,
            )

    # Fine veine runique bleu glacier logée dans la faille sommitale (lisible sans éblouir).
    stations_veine = (
        (2.74, 0.014, 0.055),
        (2.81, 0.026, 0.110),
        (3.06, 0.024, 0.095),
        (3.15, 0.012, 0.045),
    )
    anneaux_veine: list[list[bmesh.types.BMVert]] = []
    for z_loc, rx, ry in stations_veine:
        couronne = [
            bm.verts.new((CX_FUT, CY_FUT - ry, z_loc)),
            bm.verts.new((CX_FUT + rx, CY_FUT - ry * 0.45, z_loc)),
            bm.verts.new((CX_FUT + rx, CY_FUT + ry * 0.45, z_loc)),
            bm.verts.new((CX_FUT, CY_FUT + ry, z_loc)),
            bm.verts.new((CX_FUT - rx, CY_FUT + ry * 0.45, z_loc)),
            bm.verts.new((CX_FUT - rx, CY_FUT - ry * 0.45, z_loc)),
        ]
        anneaux_veine.append(couronne)

    _poser_face(bm, list(reversed(anneaux_veine[0])), m_rune)
    _poser_face(bm, list(anneaux_veine[-1]), m_rune)
    for k in range(len(anneaux_veine) - 1):
        for s in range(6):
            sn = (s + 1) % 6
            _poser_face(
                bm,
                [
                    anneaux_veine[k][s],
                    anneaux_veine[k][sn],
                    anneaux_veine[k + 1][sn],
                    anneaux_veine[k + 1][s],
                ],
                m_rune,
            )


def construire_tambour_et_sangles(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Flanc droit (+X) : tambour de guerre nordique suspendu par sangles de cuir et mailloche."""
    m_fer = mats["Mat_FerForgeFroid"]
    m_acier = mats["Mat_AcierGivre"]
    m_bois = mats["Mat_BoisTertre"]
    m_peau = mats["Mat_PeauTambour"]
    m_cuir = mats["Mat_CuirSombre"]

    centre = Vector((+0.39, -0.09, 1.12))
    # Peau avant orientée vers l'avant-droit-haut pour une lecture immédiate en 3/4.
    axe_avant = Vector((+0.45, -0.84, +0.28)).normalized()
    u, v, w = _base_orthonormee(axe_avant)

    rayon = 0.165
    longueur = 0.24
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
        w_peau = signe * (hl - 0.010)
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

    # 3. Trois cerclages en fer forgé froid (avant, arrière et bande médiane).
    ajouter_anneau_fer(bm, centre, u, v, w, +hl - 0.042, +hl + 0.012, rayon * 0.88, rayon * 1.06, m_fer, segments=segments)
    ajouter_anneau_fer(bm, centre, u, v, w, -hl - 0.012, -hl + 0.042, rayon * 0.88, rayon * 1.06, m_fer, segments=segments)
    ajouter_anneau_fer(bm, centre, u, v, w, -0.022, +0.022, rayon * 1.00, rayon * 1.07, m_fer, segments=segments)

    # 4. Rivets forgés en acier givré sur le cerclage avant et la bande médiane.
    for k in range(6):
        ang = 2.0 * math.pi * k / 6.0
        dir_rad = math.cos(ang) * u + math.sin(ang) * v
        ajouter_pyramide_rivet(
            bm,
            centre + dir_rad * (rayon * 1.06) + (+hl - 0.016) * w,
            dir_rad,
            0.012,
            0.014,
            m_acier,
        )
        ang_mid = ang + math.pi / 6.0
        dir_mid = math.cos(ang_mid) * u + math.sin(ang_mid) * v
        ajouter_pyramide_rivet(
            bm,
            centre + dir_mid * (rayon * 1.07),
            dir_mid,
            0.011,
            0.013,
            m_acier,
        )

    # 5. Laçage de tension en cuir/peau en zigzag (6 chevrons en V autour du fût).
    r_corde = rayon * 1.08
    w_av = +hl - 0.028
    w_ar = -hl + 0.028
    for k in range(6):
        a0 = 2.0 * math.pi * k / 6.0
        a_mid = 2.0 * math.pi * (k + 0.5) / 6.0
        a1 = 2.0 * math.pi * (k + 1.0) / 6.0
        p_av0 = centre + (math.cos(a0) * u + math.sin(a0) * v) * r_corde + w_av * w
        p_ar = centre + (math.cos(a_mid) * u + math.sin(a_mid) * v) * r_corde + w_ar * w
        p_av1 = centre + (math.cos(a1) * u + math.sin(a1) * v) * r_corde + w_av * w
        ajouter_poutre_entre(bm, p_av0, p_ar, 0.013, 0.013, m_peau)
        ajouter_poutre_entre(bm, p_ar, p_av1, 0.013, 0.013, m_peau)

    # 6. Potence forgée plantée dans la frette médiane du monolithe (Z = 1,66 m) et anneau de suspension.
    rx_pot, _, _ = _interpoler_fut(1.66)
    x_frette = CX_FUT + rx_pot + 0.01
    p_pot_base = Vector((x_frette, -0.09, 1.66))
    p_pot_bout = Vector((+0.42, -0.09, 1.66))
    ajouter_poutre_entre(bm, p_pot_base, p_pot_bout, 0.048, 0.048, m_fer)
    ajouter_poutre_entre(bm, Vector((x_frette, -0.09, 1.46)), Vector((+0.34, -0.09, 1.64)), 0.036, 0.036, m_fer)

    # Anneau forgé pendant sous la potence.
    centre_anneau = Vector((+0.39, -0.09, 1.60))
    u_an, v_an, w_an = _base_orthonormee(Vector((0.0, 1.0, 0.0)))
    ajouter_anneau_fer(bm, centre_anneau, u_an, v_an, w_an, -0.016, +0.016, 0.026, 0.046, m_acier, segments=8)

    # 7. Deux sangles de cuir sombre tendues en V entre l'anneau forgé et les attaches du tambour.
    pt_anneau_bas = Vector((+0.39, -0.09, 1.565))
    ang_g = math.radians(122.0)
    ang_d = math.radians(58.0)
    pt_tamb_g = centre + (math.cos(ang_g) * u + math.sin(ang_g) * v) * (rayon * 1.06)
    pt_tamb_d = centre + (math.cos(ang_d) * u + math.sin(ang_d) * v) * (rayon * 1.06)

    ajouter_poutre_entre(bm, pt_anneau_bas, pt_tamb_g, 0.034, 0.018, m_cuir)
    ajouter_poutre_entre(bm, pt_anneau_bas, pt_tamb_d, 0.034, 0.018, m_cuir)

    # Boucles d'acier givré sur les deux sangles de suspension.
    milieu_g = pt_anneau_bas.lerp(pt_tamb_g, 0.55)
    milieu_d = pt_anneau_bas.lerp(pt_tamb_d, 0.55)
    ajouter_boite(bm, (milieu_g.x, milieu_g.y, milieu_g.z), (0.046, 0.034, 0.040), m_acier)
    ajouter_boite(bm, (milieu_d.x, milieu_d.y, milieu_d.z), (0.046, 0.034, 0.040), m_acier)

    # 8. Deux sangles de cuir sombre sanglant le fût du tambour contre la pierre et la frette basse.
    rx_mid, _, _ = _interpoler_fut(1.12)
    rx_bas, _, _ = _interpoler_fut(0.78)
    pt_fut_g = centre - u * (rayon * 1.06)
    pt_fut_bas = centre + (-0.75 * u - 0.66 * v) * (rayon * 1.06)
    ajouter_poutre_entre(bm, Vector((CX_FUT + rx_mid + 0.01, -0.17, 1.14)), pt_fut_g, 0.034, 0.018, m_cuir)
    ajouter_poutre_entre(bm, Vector((CX_FUT + rx_bas + 0.02, -0.14, 0.78)), pt_fut_bas, 0.034, 0.018, m_cuir)

    # Mailloche de tambour (manche en bois sombre et tête gainée de peau) glissée sous la sangle avant.
    p_mail_bas = Vector((+0.19, -0.18, 0.86))
    p_mail_haut = Vector((+0.23, -0.20, 1.26))
    axe_mail = (p_mail_haut - p_mail_bas).normalized()
    ajouter_cylindre_oriente(bm, p_mail_bas.lerp(p_mail_haut, 0.5), axe_mail, 0.014, (p_mail_haut - p_mail_bas).length, m_bois, segments=6)
    ajouter_cylindre_oriente(bm, p_mail_haut, axe_mail, 0.034, 0.068, m_peau, segments=8, lisse=True)
    # Passant de cuir retenant le manche contre la sangle.
    ajouter_boite(bm, (+0.21, -0.19, 1.12), (0.044, 0.038, 0.032), m_cuir)


def construire() -> bpy.types.Object:
    """Construit le maillage complet `PierreDresseeTertre` dans la scène Blender active."""
    materiaux, mats = creer_materiaux()
    bm = bmesh.new()

    construire_socle_tertre(bm, mats)
    construire_fut_monolithe(bm, mats)
    construire_ferronnerie(bm, mats)
    construire_runes_glacier(bm, mats)
    construire_sommet_menhir(bm, mats)
    construire_tambour_et_sangles(bm, mats)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    maillage = bpy.data.meshes.new("PierreDresseeTertreMesh")
    bm.to_mesh(maillage)
    bm.free()

    for mat in materiaux:
        maillage.materials.append(mat)
    maillage.update()

    objet = bpy.data.objects.new("PierreDresseeTertre", maillage)
    bpy.context.scene.collection.objects.link(objet)
    return objet


if __name__ == "__main__":
    construire()
