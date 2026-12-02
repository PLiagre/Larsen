"""Générateur procédural Blender 5.2 LTS — Ennemi tireur (vigie à canon électro-runique).

Construit la silhouette élancée et longiligne du tireur de Larsen (`ennemi:tireur`) :
- orientation debout face `-Y` dans Blender (`+Z` dans Unity après export FBX) ;
- hauteur exacte `2,60 m` (de `Z = 0,000 m` sous les sabots à `Z = 2,600 m` au cimier),
  corps étroit (`~0,68 m` de large pour `rayonDuCorps = 0,30 m`) ;
- long canon électro-runique droit pointé vers l'avant (`-Y` jusqu'à `-1,48 m`, à hauteur
  de poitrine `Z = 1,66 m`, sans chevaucher le sol) avec rails d'acier, quatre bobines
  condensatrices froides et bouche en diapason évoquant un ampli/émetteur de guerre ;
- 5 matériaux Principled BSDF autonomes (acier ardoise, fer bleu-nuit, rouille terne très
  désaturée à saturation < 0,30, acier clair brossé, optique/bobines cyan-glacier),
  tous strictement hors de la famille de la couleur du danger (`CouleurDuDangerTests` et
  `outils/assets/reglages.toml`) ;
- budget maîtrisé autour de ~5 100 triangles (dans la cible 3 500–6 000, sous le plafond 8 000).
"""

from __future__ import annotations

import math
import bpy
import bmesh
from mathutils import Euler, Matrix, Vector


# Indices fixes de matériaux pendant la construction bmesh.
MAT_ACIER = 0
MAT_FER = 1
MAT_ROUILLE = 2
MAT_CLAIR = 3
MAT_CYAN = 4


def creer_materiaux() -> list[bpy.types.Material]:
    """Crée les 5 matériaux PBR autonomes (Principled BSDF + Workbench) hors couleur danger."""
    definitions = [
        # Acier ardoise sombre usé (teinte ~214°, proche d'Ennemi.mat)
        ("Tireur_AcierArdoise", (0.24, 0.30, 0.38), (0.24, 0.30, 0.38), 0.55, 0.52, (0.0, 0.0, 0.0), 0.0),
        # Fer bleu-nuit foncé pour l'armature, les articulations et les boîtiers d'ampli
        ("Tireur_FerBleuNuit", (0.11, 0.14, 0.20), (0.11, 0.14, 0.20), 0.62, 0.58, (0.0, 0.0, 0.0), 0.0),
        # Rouille terne très désaturée façon Repere.mat (S = 0,266 < 0,35, jamais danger)
        ("Tireur_RouilleTerne", (0.32, 0.265, 0.235), (0.32, 0.265, 0.235), 0.38, 0.72, (0.0, 0.0, 0.0), 0.0),
        # Acier clair froid pour rails du canon, cimier, rivets et lames de diapason
        ("Tireur_AcierClair", (0.46, 0.53, 0.60), (0.46, 0.53, 0.60), 0.72, 0.34, (0.0, 0.0, 0.0), 0.0),
        # Optique et bobines condensatrices bleu cyan-glacier (teinte ~197°, opposée au danger)
        ("Tireur_OptiqueCyan", (0.32, 0.78, 0.96), (0.40, 0.88, 1.00), 0.10, 0.20, (0.28, 0.78, 0.98), 1.35),
    ]
    materiaux: list[bpy.types.Material] = []
    for nom, base, wb, metal, rug, em_col, em_force in definitions:
        mat = bpy.data.materials.new(name=nom)
        mat.use_nodes = True
        nt = mat.node_tree
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
            sortie = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None)
            if sortie is None:
                sortie = nt.nodes.new("ShaderNodeOutputMaterial")
            nt.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

        bsdf.inputs["Base Color"].default_value = (base[0], base[1], base[2], 1.0)
        bsdf.inputs["Metallic"].default_value = metal
        bsdf.inputs["Roughness"].default_value = rug

        entree_em = bsdf.inputs.get("Emission Color") or bsdf.inputs.get("Emission")
        if entree_em is not None:
            entree_em.default_value = (em_col[0], em_col[1], em_col[2], 1.0)
        entree_force = bsdf.inputs.get("Emission Strength")
        if entree_force is not None:
            entree_force.default_value = em_force

        # Couleur d'aperçu Workbench pour que la planche PNG reflète fidèlement la palette.
        mat.diffuse_color = (wb[0], wb[1], wb[2], 1.0)
        mat.metallic = metal
        mat.roughness = rug
        materiaux.append(mat)
    return materiaux


# ------------------------------------------- primitives géométriques pures bmesh
def _mat4(
    pos: tuple[float, float, float] | Vector = (0.0, 0.0, 0.0),
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    scale: tuple[float, float, float] = (1.0, 1.0, 1.0),
) -> Matrix:
    t = Matrix.Translation(Vector(pos))
    r = Euler(
        (math.radians(rot_deg[0]), math.radians(rot_deg[1]), math.radians(rot_deg[2])),
        "XYZ",
    ).to_matrix().to_4x4()
    s = Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    return t @ r @ s


def _align_z(direction: Vector) -> Matrix:
    if direction.length < 1e-6:
        return Matrix.Identity(4)
    d = direction.normalized()
    z_axis = Vector((0.0, 0.0, 1.0))
    if d.dot(z_axis) < -0.9999:
        return Matrix.Rotation(math.pi, 4, "X")
    return z_axis.rotation_difference(d).to_matrix().to_4x4()


def _add_face(bm: bmesh.types.BMesh, verts: list[bmesh.types.BMVert], mat_idx: int, smooth: bool) -> None:
    propres: list[bmesh.types.BMVert] = []
    for v in verts:
        if not propres or propres[-1] is not v:
            propres.append(v)
    if len(propres) > 1 and propres[0] is propres[-1]:
        propres.pop()
    if len(propres) < 3:
        return
    try:
        face = bm.faces.new(propres)
    except ValueError:
        return
    face.material_index = mat_idx
    face.smooth = smooth


def add_box(
    bm: bmesh.types.BMesh,
    center: tuple[float, float, float] | Vector,
    size: tuple[float, float, float],
    mat_idx: int,
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    smooth: bool = False,
) -> None:
    hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
    xf = _mat4(center, rot_deg)
    coins = [
        bm.verts.new(xf @ Vector((sx * hx, sy * hy, sz * hz)))
        for sz in (-1.0, 1.0)
        for sy in (-1.0, 1.0)
        for sx in (-1.0, 1.0)
    ]
    faces = [
        [coins[0], coins[2], coins[3], coins[1]],
        [coins[4], coins[5], coins[7], coins[6]],
        [coins[0], coins[1], coins[5], coins[4]],
        [coins[2], coins[6], coins[7], coins[3]],
        [coins[0], coins[4], coins[6], coins[2]],
        [coins[1], coins[3], coins[7], coins[5]],
    ]
    for f in faces:
        _add_face(bm, f, mat_idx, smooth)


def add_beveled_box(
    bm: bmesh.types.BMesh,
    center: tuple[float, float, float] | Vector,
    size: tuple[float, float, float],
    bevel: float,
    mat_idx: int,
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    smooth: bool = False,
) -> None:
    """Boîte chanfreinée fermée (24 sommets, 26 faces, 44 triangles)."""
    hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
    b = min(bevel, hx * 0.4, hy * 0.4, hz * 0.4)
    if b <= 1e-5:
        add_box(bm, center, size, mat_idx, rot_deg=rot_deg, smooth=smooth)
        return

    ix, iy, iz = hx - b, hy - b, hz - b
    xf = _mat4(center, rot_deg)
    v: dict[tuple[int, int, int, int], bmesh.types.BMVert] = {}
    for cx in (-1, 1):
        for cy in (-1, 1):
            for cz in (-1, 1):
                v[(cx, cy, cz, 0)] = bm.verts.new(xf @ Vector((cx * hx, cy * iy, cz * iz)))
                v[(cx, cy, cz, 1)] = bm.verts.new(xf @ Vector((cx * ix, cy * hy, cz * iz)))
                v[(cx, cy, cz, 2)] = bm.verts.new(xf @ Vector((cx * ix, cy * iy, cz * hz)))

    for cx in (-1, 1):
        _add_face(bm, [v[(cx, -1, -1, 0)], v[(cx, 1, -1, 0)], v[(cx, 1, 1, 0)], v[(cx, -1, 1, 0)]], mat_idx, smooth)
    for cy in (-1, 1):
        _add_face(bm, [v[(-1, cy, -1, 1)], v[(1, cy, -1, 1)], v[(1, cy, 1, 1)], v[(-1, cy, 1, 1)]], mat_idx, smooth)
    for cz in (-1, 1):
        _add_face(bm, [v[(-1, -1, cz, 2)], v[(1, -1, cz, 2)], v[(1, 1, cz, 2)], v[(-1, 1, cz, 2)]], mat_idx, smooth)

    for cy in (-1, 1):
        for cz in (-1, 1):
            _add_face(bm, [v[(-1, cy, cz, 1)], v[(1, cy, cz, 1)], v[(1, cy, cz, 2)], v[(-1, cy, cz, 2)]], mat_idx, smooth)
    for cx in (-1, 1):
        for cz in (-1, 1):
            _add_face(bm, [v[(cx, -1, cz, 0)], v[(cx, 1, cz, 0)], v[(cx, 1, cz, 2)], v[(cx, -1, cz, 2)]], mat_idx, smooth)
    for cx in (-1, 1):
        for cy in (-1, 1):
            _add_face(bm, [v[(cx, cy, -1, 0)], v[(cx, cy, 1, 0)], v[(cx, cy, 1, 1)], v[(cx, cy, -1, 1)]], mat_idx, smooth)

    for cx in (-1, 1):
        for cy in (-1, 1):
            for cz in (-1, 1):
                _add_face(bm, [v[(cx, cy, cz, 0)], v[(cx, cy, cz, 1)], v[(cx, cy, cz, 2)]], mat_idx, smooth)


def add_lathe(
    bm: bmesh.types.BMesh,
    profile_rz: list[tuple[float, float]],
    segments: int,
    center: tuple[float, float, float] | Vector,
    mat_idx: int,
    scale_xy: tuple[float, float] = (1.0, 1.0),
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    axis_dir: Vector | None = None,
    cap_bottom: bool = True,
    cap_top: bool = True,
    smooth_sides: bool = True,
    phase_deg: float = 0.0,
) -> None:
    """Volume de révolution fermé autour de Z local (ou `axis_dir`), avec gestion propre des pôles."""
    if len(profile_rz) < 2 or segments < 3:
        return
    if axis_dir is not None:
        xf = Matrix.Translation(Vector(center)) @ _align_z(axis_dir)
    else:
        xf = _mat4(center, rot_deg)

    sx, sy = scale_xy
    phase = math.radians(phase_deg)
    anneaux: list[list[bmesh.types.BMVert] | bmesh.types.BMVert] = []

    for r, z in profile_rz:
        if r <= 1e-5:
            anneaux.append(bm.verts.new(xf @ Vector((0.0, 0.0, z))))
        else:
            ring: list[bmesh.types.BMVert] = []
            for i in range(segments):
                ang = phase + (2.0 * math.pi * i) / segments
                ring.append(bm.verts.new(xf @ Vector((r * sx * math.cos(ang), r * sy * math.sin(ang), z))))
            anneaux.append(ring)

    for k in range(len(anneaux) - 1):
        a = anneaux[k]
        b = anneaux[k + 1]
        if isinstance(a, list) and isinstance(b, list):
            for i in range(segments):
                j = (i + 1) % segments
                _add_face(bm, [a[i], a[j], b[j], b[i]], mat_idx, smooth_sides)
        elif not isinstance(a, list) and isinstance(b, list):
            for i in range(segments):
                j = (i + 1) % segments
                _add_face(bm, [a, b[j], b[i]], mat_idx, smooth_sides)
        elif isinstance(a, list) and not isinstance(b, list):
            for i in range(segments):
                j = (i + 1) % segments
                _add_face(bm, [a[i], a[j], b], mat_idx, smooth_sides)

    if cap_bottom and isinstance(anneaux[0], list):
        _add_face(bm, list(reversed(anneaux[0])), mat_idx, False)
    if cap_top and isinstance(anneaux[-1], list):
        _add_face(bm, list(anneaux[-1]), mat_idx, False)


def add_annular_ring(
    bm: bmesh.types.BMesh,
    r_inner: float,
    r_outer: float,
    z0: float,
    z1: float,
    segments: int,
    center: tuple[float, float, float] | Vector,
    mat_idx: int,
    axis_dir: Vector | None = None,
    smooth_sides: bool = False,
) -> None:
    """Anneau creux fermé (manifold garanti) entre `r_inner` et `r_outer`, de `z0` à `z1`."""
    if segments < 3 or r_outer <= r_inner:
        return
    xf = Matrix.Translation(Vector(center)) @ _align_z(axis_dir) if axis_dir is not None else Matrix.Translation(Vector(center))
    in_b: list[bmesh.types.BMVert] = []
    out_b: list[bmesh.types.BMVert] = []
    in_t: list[bmesh.types.BMVert] = []
    out_t: list[bmesh.types.BMVert] = []
    for i in range(segments):
        ang = (2.0 * math.pi * i) / segments
        ca, sa = math.cos(ang), math.sin(ang)
        in_b.append(bm.verts.new(xf @ Vector((r_inner * ca, r_inner * sa, z0))))
        out_b.append(bm.verts.new(xf @ Vector((r_outer * ca, r_outer * sa, z0))))
        in_t.append(bm.verts.new(xf @ Vector((r_inner * ca, r_inner * sa, z1))))
        out_t.append(bm.verts.new(xf @ Vector((r_outer * ca, r_outer * sa, z1))))
    for i in range(segments):
        j = (i + 1) % segments
        _add_face(bm, [out_b[i], out_b[j], out_t[j], out_t[i]], mat_idx, smooth_sides)
        _add_face(bm, [in_b[j], in_b[i], in_t[i], in_t[j]], mat_idx, smooth_sides)
        _add_face(bm, [out_t[i], out_t[j], in_t[j], in_t[i]], mat_idx, False)
        _add_face(bm, [in_b[i], in_b[j], out_b[j], out_b[i]], mat_idx, False)


def add_sphere(
    bm: bmesh.types.BMesh,
    center: tuple[float, float, float] | Vector,
    radius: float,
    u_segs: int,
    v_segs: int,
    mat_idx: int,
    scale_xyz: tuple[float, float, float] = (1.0, 1.0, 1.0),
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    smooth: bool = True,
) -> None:
    profil: list[tuple[float, float]] = []
    for k in range(v_segs + 1):
        theta = -0.5 * math.pi + math.pi * (k / v_segs)
        r = 0.0 if (k == 0 or k == v_segs) else radius * math.cos(theta)
        z = radius * scale_xyz[2] * math.sin(theta)
        profil.append((r, z))
    add_lathe(
        bm,
        profil,
        u_segs,
        center,
        mat_idx,
        scale_xy=(scale_xyz[0], scale_xyz[1]),
        rot_deg=rot_deg,
        cap_bottom=False,
        cap_top=False,
        smooth_sides=smooth,
    )


def add_limb(
    bm: bmesh.types.BMesh,
    p0: tuple[float, float, float] | Vector,
    p1: tuple[float, float, float] | Vector,
    r0: float,
    r1: float,
    segments: int,
    mat_idx: int,
    scale_xy: tuple[float, float] = (1.0, 1.0),
    smooth: bool = True,
) -> None:
    """Segment de membre ou tige tronconique fermé reliant `p0` à `p1`."""
    v0, v1 = Vector(p0), Vector(p1)
    vec = v1 - v0
    longueur = vec.length
    if longueur < 1e-5:
        return
    profil = [
        (r0, -longueur * 0.5),
        (r1, longueur * 0.5),
    ]
    add_lathe(
        bm,
        profil,
        segments,
        (v0 + v1) * 0.5,
        mat_idx,
        scale_xy=scale_xy,
        axis_dir=vec,
        cap_bottom=True,
        cap_top=True,
        smooth_sides=smooth,
    )


def add_curved_plate(
    bm: bmesh.types.BMesh,
    center_xy: tuple[float, float],
    r_bot: float,
    r_top: float,
    z_bot: float,
    z_top: float,
    thickness: float,
    ang_center_deg: float,
    ang_half_bot_deg: float,
    ang_half_top_deg: float,
    segs_ang: int,
    mat_idx: int,
    notch_depth: float = 0.0,
    smooth: bool = False,
) -> None:
    """Tôle blindée courbée à épaisseur réelle (0° = +Y arrière, ±90° = ±X côtés)."""
    cx, cy = center_xy
    n = max(1, segs_ang)
    bot_in: list[bmesh.types.BMVert] = []
    bot_out: list[bmesh.types.BMVert] = []
    top_in: list[bmesh.types.BMVert] = []
    top_out: list[bmesh.types.BMVert] = []

    for i in range(n + 1):
        t = i / n
        u = 2.0 * t - 1.0
        ang_b = math.radians(ang_center_deg + u * ang_half_bot_deg)
        ang_t = math.radians(ang_center_deg + u * ang_half_top_deg)
        zb = z_bot - notch_depth * max(0.0, 1.0 - abs(u))

        bot_in.append(bm.verts.new((cx + r_bot * math.sin(ang_b), cy + r_bot * math.cos(ang_b), zb)))
        bot_out.append(bm.verts.new((cx + (r_bot + thickness) * math.sin(ang_b), cy + (r_bot + thickness) * math.cos(ang_b), zb)))
        top_in.append(bm.verts.new((cx + r_top * math.sin(ang_t), cy + r_top * math.cos(ang_t), z_top)))
        top_out.append(bm.verts.new((cx + (r_top + thickness) * math.sin(ang_t), cy + (r_top + thickness) * math.cos(ang_t), z_top)))

    for i in range(n):
        _add_face(bm, [bot_out[i], bot_out[i + 1], top_out[i + 1], top_out[i]], mat_idx, smooth)
        _add_face(bm, [bot_in[i + 1], bot_in[i], top_in[i], top_in[i + 1]], mat_idx, smooth)
        _add_face(bm, [top_out[i], top_out[i + 1], top_in[i + 1], top_in[i]], mat_idx, False)
        _add_face(bm, [bot_in[i], bot_in[i + 1], bot_out[i + 1], bot_out[i]], mat_idx, False)

    _add_face(bm, [bot_in[0], bot_out[0], top_out[0], top_in[0]], mat_idx, False)
    _add_face(bm, [bot_out[n], bot_in[n], top_in[n], top_out[n]], mat_idx, False)


def add_extruded_poly(
    bm: bmesh.types.BMesh,
    pts_2d: list[tuple[float, float]],
    thickness: float,
    mat_idx: int,
    plane: str = "YZ",
    origin: tuple[float, float, float] | Vector = (0.0, 0.0, 0.0),
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    smooth: bool = False,
) -> None:
    """Polygone plan extrudé de `thickness` dans le plan YZ, XZ ou XY."""
    if len(pts_2d) < 3:
        return
    ht = thickness * 0.5
    xf = _mat4(origin, rot_deg)
    front: list[bmesh.types.BMVert] = []
    back: list[bmesh.types.BMVert] = []

    for a, b in pts_2d:
        if plane == "YZ":
            p_f, p_b = Vector((ht, a, b)), Vector((-ht, a, b))
        elif plane == "XZ":
            p_f, p_b = Vector((a, ht, b)), Vector((a, -ht, b))
        else:
            p_f, p_b = Vector((a, b, ht)), Vector((a, b, -ht))
        front.append(bm.verts.new(xf @ p_f))
        back.append(bm.verts.new(xf @ p_b))

    k = len(pts_2d)
    for i in range(k):
        j = (i + 1) % k
        _add_face(bm, [front[i], front[j], back[j], back[i]], mat_idx, smooth)
    _add_face(bm, front, mat_idx, False)
    _add_face(bm, list(reversed(back)), mat_idx, False)


def add_tube(
    bm: bmesh.types.BMesh,
    points: list[tuple[float, float, float] | Vector],
    radius: float,
    segments: int,
    mat_idx: int,
    cap_ends: bool = True,
    smooth: bool = True,
) -> None:
    """Câble ou conduit tubulaire balayé par transport parallèle sans torsion."""
    pts = [Vector(p) for p in points]
    if len(pts) < 2 or segments < 3:
        return

    tangentes: list[Vector] = []
    for i in range(len(pts)):
        if i == 0:
            t = pts[1] - pts[0]
        elif i == len(pts) - 1:
            t = pts[-1] - pts[-2]
        else:
            t = pts[i + 1] - pts[i - 1]
        tangentes.append(t.normalized() if t.length > 1e-6 else Vector((0.0, 0.0, 1.0)))

    t0 = tangentes[0]
    ref = Vector((0.0, 0.0, 1.0)) if abs(t0.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    normale = (ref - t0 * ref.dot(t0)).normalized()
    anneaux: list[list[bmesh.types.BMVert]] = []

    for i, pt in enumerate(pts):
        t = tangentes[i]
        if i > 0:
            normale = tangentes[i - 1].rotation_difference(t) @ normale
            normale = (normale - t * normale.dot(t)).normalized()
        binormale = t.cross(normale).normalized()
        ring: list[bmesh.types.BMVert] = []
        for s in range(segments):
            ang = (2.0 * math.pi * s) / segments
            offset = (normale * math.cos(ang) + binormale * math.sin(ang)) * radius
            ring.append(bm.verts.new(pt + offset))
        anneaux.append(ring)

    for k in range(len(anneaux) - 1):
        a, b = anneaux[k], anneaux[k + 1]
        for s in range(segments):
            sn = (s + 1) % segments
            _add_face(bm, [a[s], a[sn], b[sn], b[s]], mat_idx, smooth)

    if cap_ends:
        _add_face(bm, list(reversed(anneaux[0])), mat_idx, False)
        _add_face(bm, list(anneaux[-1]), mat_idx, False)


def add_rivet(
    bm: bmesh.types.BMesh,
    pos: tuple[float, float, float] | Vector,
    normal: tuple[float, float, float] | Vector,
    radius: float,
    height: float,
    mat_idx: int,
) -> None:
    """Rivet forgé saillant (4 pans tronconiques fermés, 12 triangles) orienté selon `normal`."""
    profil = [
        (radius, 0.0),
        (radius * 0.65, height),
    ]
    add_lathe(
        bm,
        profil,
        4,
        pos,
        mat_idx,
        axis_dir=Vector(normal),
        cap_bottom=True,
        cap_top=True,
        smooth_sides=False,
        phase_deg=45.0,
    )


def finaliser_objet(nom: str, bm: bmesh.types.BMesh, tous_materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Recalcule les normales, compacte les slots matériaux réellement utilisés et crée l'objet."""
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    utilises = sorted({f.material_index for f in bm.faces})
    remap = {ancien: nouveau for nouveau, ancien in enumerate(utilises)}
    for f in bm.faces:
        f.material_index = remap[f.material_index]

    maillage = bpy.data.meshes.new(nom)
    bm.to_mesh(maillage)
    bm.free()
    for idx in utilises:
        maillage.materials.append(tous_materiaux[idx])
    maillage.update()

    objet = bpy.data.objects.new(nom, maillage)
    bpy.context.scene.collection.objects.link(objet)
    return objet


# ------------------------------------------- 1. Corps, jambes, basques et bras
def construire_corps(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    bm = bmesh.new()

    # Posture de tir stable mais étroite (emprise au sol ~0,48 m pour rayonDuCorps = 0,30 m)
    jambes = [
        # (signe_x, x_pied, y_pied, x_genou, y_genou, x_hanche, y_hanche)
        (1.0, 0.145, -0.06, 0.140, -0.05, 0.120, -0.01),   # jambe gauche (+X), avancée
        (-1.0, -0.150, 0.07, -0.145, 0.03, -0.120, 0.01),  # jambe droite (-X), en appui
    ]

    for sx, xp, yp, xg, yg, xh, yh in jambes:
        # Sabot lourd posé à plat sur Z = 0,000 m
        add_box(bm, (xp, yp - 0.01, 0.022), (0.135, 0.255, 0.044), MAT_FER)
        add_beveled_box(bm, (xp, yp - 0.045, 0.088), (0.125, 0.175, 0.098), 0.022, MAT_ACIER, rot_deg=(10.0, 0.0, 0.0))
        # Éperon arrière d'ancrage au sol (Z = 0,000 m)
        add_box(bm, (xp, yp + 0.115, 0.048), (0.090, 0.075, 0.096), MAT_ROUILLE)
        # Collet de cheville
        add_lathe(bm, [(0.058, 0.0), (0.054, 0.085)], 8, (xp, yp + 0.01, 0.105), MAT_FER, smooth_sides=False)

        # Grève / tibia blindé élancé (Z = 0,16 -> 0,62)
        add_limb(bm, (xp, yp + 0.01, 0.16), (xg, yg, 0.62), 0.056, 0.070, 8, MAT_ACIER, scale_xy=(0.92, 1.08))
        # Arête verticale avant du tibia (accroche de lumière en 3/4)
        add_box(
            bm,
            ((xp + xg) * 0.5, (yp + yg) * 0.5 - 0.068, 0.39),
            (0.028, 0.032, 0.38),
            MAT_CLAIR,
            rot_deg=(math.degrees(math.atan2(yp - yg, 0.46)), 0.0, 0.0),
        )
        # Vérin stabilisateur arrière de mollet
        add_limb(bm, (xp, yp + 0.085, 0.12), (xg, yg + 0.080, 0.56), 0.018, 0.018, 6, MAT_CLAIR)
        # Genouillère anguleuse en rouille terne + rivet forgé
        add_beveled_box(bm, (xg, yg - 0.058, 0.635), (0.105, 0.085, 0.135), 0.020, MAT_ROUILLE, rot_deg=(-8.0, 0.0, 0.0))
        add_rivet(bm, (xg, yg - 0.100, 0.640), (0.0, -1.0, 0.0), 0.014, 0.012, MAT_CLAIR)

        # Cuisse blindée (Z = 0,62 -> 1,03)
        add_limb(bm, (xg, yg, 0.62), (xh, yh, 1.03), 0.066, 0.078, 8, MAT_FER, scale_xy=(0.94, 1.06))
        # Plaque latérale de cuisse
        add_box(bm, ((xg + xh) * 0.5 + sx * 0.062, (yg + yh) * 0.5, 0.83), (0.034, 0.115, 0.28), MAT_ACIER)

    # Bassin blindé (Z = 0,97 -> 1,15)
    add_lathe(
        bm,
        [(0.145, 0.0), (0.205, 0.12), (0.185, 0.18)],
        10,
        (0.0, 0.0, 0.97),
        MAT_FER,
        scale_xy=(1.08, 0.88),
        smooth_sides=False,
    )

    # Ceinturon lourd de vigie (Z = 1,09 -> 1,21)
    add_lathe(
        bm,
        [(0.195, 0.0), (0.228, 0.02), (0.228, 0.10), (0.195, 0.12)],
        10,
        (0.0, 0.0, 1.09),
        MAT_ROUILLE,
        scale_xy=(1.06, 0.90),
        smooth_sides=False,
    )
    # Boucle nordique frontale
    add_beveled_box(bm, (0.0, -0.212, 1.15), (0.115, 0.048, 0.105), 0.012, MAT_CLAIR)
    # Deux boîtiers condensateurs de ceinture (flancs ±X)
    for sx in (-1.0, 1.0):
        add_box(bm, (sx * 0.245, -0.02, 1.13), (0.060, 0.125, 0.135), MAT_FER)
        add_box(bm, (sx * 0.275, -0.02, 1.13), (0.012, 0.075, 0.028), MAT_CYAN)

    # Basques blindées étroites (renforcent la lecture du fût haut et mince)
    for sx in (-1.0, 1.0):
        add_curved_plate(
            bm,
            (0.0, 0.0),
            r_bot=0.225,
            r_top=0.200,
            z_bot=0.56,
            z_top=1.10,
            thickness=0.018,
            ang_center_deg=sx * 138.0,
            ang_half_bot_deg=20.0,
            ang_half_top_deg=17.0,
            segs_ang=2,
            mat_idx=MAT_ACIER,
            notch_depth=0.07,
        )
        add_curved_plate(
            bm,
            (0.0, 0.0),
            r_bot=0.242,
            r_top=0.236,
            z_bot=0.59,
            z_top=0.71,
            thickness=0.012,
            ang_center_deg=sx * 138.0,
            ang_half_bot_deg=19.0,
            ang_half_top_deg=18.0,
            segs_ang=2,
            mat_idx=MAT_ROUILLE,
            notch_depth=0.04,
        )

    # Torse-fût étroit et haut en acier ardoise (Z = 1,16 -> 1,92)
    profil_torse = [
        (0.180, 0.00),
        (0.202, 0.16),
        (0.235, 0.42),
        (0.258, 0.62),
        (0.220, 0.72),
        (0.165, 0.76),
    ]
    add_lathe(
        bm,
        profil_torse,
        12,
        (0.0, 0.0, 1.16),
        MAT_ACIER,
        scale_xy=(1.04, 0.86),
        smooth_sides=True,
    )

    # Trois cerclages thoraciques blindés
    for z_bande, r_bande, mat_bande in [
        (1.31, 0.224, MAT_FER),
        (1.49, 0.244, MAT_FER),
        (1.75, 0.258, MAT_ACIER),
    ]:
        add_lathe(
            bm,
            [(r_bande - 0.012, 0.0), (r_bande, 0.012), (r_bande, 0.052), (r_bande - 0.012, 0.064)],
            10,
            (0.0, 0.0, z_bande),
            mat_bande,
            scale_xy=(1.05, 0.88),
            smooth_sides=False,
        )

    # Plastron sternal avec fentes de charge froides cyan-glacier
    add_beveled_box(bm, (0.0, -0.215, 1.56), (0.175, 0.065, 0.48), 0.014, MAT_FER)
    for sx in (-1.0, 1.0):
        add_box(bm, (sx * 0.048, -0.248, 1.66), (0.022, 0.014, 0.16), MAT_CYAN)
        add_box(bm, (sx * 0.078, -0.242, 1.56), (0.018, 0.020, 0.36), MAT_CLAIR)

    # Col mécanique / servo-cou (Z = 1,88 -> 2,04)
    add_lathe(bm, [(0.120, 0.0), (0.106, 0.16)], 8, (0.0, -0.01, 1.88), MAT_FER, smooth_sides=True)

    # Bras articulés en posture de maintien du canon électro-runique
    epaule_d = Vector((-0.265, 0.01, 1.77))
    coude_d = Vector((-0.285, -0.14, 1.50))
    main_d = Vector((-0.105, -0.37, 1.51))

    epaule_g = Vector((0.265, 0.01, 1.77))
    coude_g = Vector((0.245, -0.25, 1.51))
    main_g = Vector((0.055, -0.58, 1.53))

    for sx, ep, cd, mn in [(-1.0, epaule_d, coude_d, main_d), (1.0, epaule_g, coude_g, main_g)]:
        add_sphere(bm, ep, 0.068, 6, 4, MAT_FER)
        add_limb(bm, ep, cd, 0.052, 0.044, 8, MAT_ACIER)
        add_sphere(bm, cd, 0.048, 6, 4, MAT_FER)
        add_beveled_box(bm, cd + Vector((sx * 0.030, 0.025, -0.015)), (0.055, 0.075, 0.085), 0.012, MAT_ROUILLE)
        add_limb(bm, cd, mn, 0.045, 0.040, 8, MAT_FER)
        add_beveled_box(bm, mn, (0.088, 0.105, 0.082), 0.014, MAT_ACIER)
        add_box(bm, mn + Vector((0.0, -0.02, 0.036)), (0.072, 0.062, 0.026), MAT_CLAIR)

    return finaliser_objet("Vigie_Corps", bm, materiaux)


# ------------------------------------------- 2. Tête sphérique casque-optique
def construire_tete_optique(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    bm = bmesh.new()
    centre = Vector((0.0, -0.02, 2.27))

    # Dôme sphérique principal (silhouette ronde emblématique du tireur)
    add_sphere(bm, centre, 0.265, 16, 8, MAT_ACIER, smooth=True)

    # Mâchoire / carénage inférieur sombre du casque
    add_lathe(
        bm,
        [(0.145, 0.0), (0.235, 0.10), (0.220, 0.19)],
        10,
        (0.0, -0.02, 1.98),
        MAT_FER,
        scale_xy=(1.0, 1.04),
        smooth_sides=True,
    )

    # Bandeau équatorial riveté en rouille terne
    add_lathe(
        bm,
        [(0.266, 0.0), (0.278, 0.012), (0.278, 0.058), (0.266, 0.070)],
        14,
        (0.0, -0.02, 2.275),
        MAT_ROUILLE,
        smooth_sides=False,
    )
    for ang_deg in (-135.0, -90.0, -45.0, 45.0, 90.0, 135.0):
        rad = math.radians(ang_deg)
        nx, ny = math.sin(rad), math.cos(rad)
        add_rivet(
            bm,
            (nx * 0.278, -0.02 + ny * 0.278, 2.310),
            (nx, ny, 0.0),
            0.015,
            0.012,
            MAT_CLAIR,
        )

    # Cimier scandinave (culmine exactement à Z = 2,600 m = hauteur_cible_m)
    cimier_pts = [
        (-0.245, 2.355),
        (-0.185, 2.525),
        (-0.040, 2.600),
        (0.115, 2.580),
        (0.220, 2.470),
        (0.245, 2.340),
        (0.150, 2.320),
        (-0.140, 2.320),
    ]
    add_extruded_poly(bm, cimier_pts, 0.044, MAT_CLAIR, plane="YZ", origin=(0.0, 0.0, 0.0))
    cimier_base = [
        (-0.235, 2.345),
        (-0.175, 2.500),
        (-0.035, 2.565),
        (0.110, 2.548),
        (0.215, 2.450),
        (0.230, 2.340),
    ]
    add_extruded_poly(bm, cimier_base, 0.062, MAT_ROUILLE, plane="YZ", origin=(0.0, 0.0, 0.0))

    # Visière-sourcil scandinave inclinée au-dessus du bloc optique frontal
    add_beveled_box(bm, (0.0, -0.305, 2.355), (0.255, 0.135, 0.046), 0.012, MAT_CLAIR, rot_deg=(12.0, 0.0, 0.0))
    # Garde nasale verticale sous la lentille (ancrée dans la mâchoire)
    add_box(bm, (0.0, -0.270, 2.095), (0.046, 0.075, 0.130), MAT_CLAIR, rot_deg=(-14.0, 0.0, 0.0))

    # Bloc optique cyclopéen central face -Y (fond en retrait à Y = -0,340 pour dégager toute la lentille)
    add_lathe(
        bm,
        [(0.112, 0.00), (0.118, 0.02), (0.114, 0.105), (0.104, 0.115)],
        12,
        (0.0, -0.225, 2.240),
        MAT_FER,
        axis_dir=Vector((0.0, -1.0, 0.0)),
        cap_bottom=True,
        cap_top=True,
        smooth_sides=True,
    )
    # Bague frontale creuse fermée (manifold) en acier clair autour de la lentille
    add_annular_ring(
        bm,
        r_inner=0.086,
        r_outer=0.112,
        z0=0.0,
        z1=0.038,
        segments=12,
        center=(0.0, -0.330, 2.240),
        mat_idx=MAT_CLAIR,
        axis_dir=Vector((0.0, -1.0, 0.0)),
        smooth_sides=False,
    )
    # Lentille froide cyan-glacier bombée, entièrement dégagée devant le fond du fût optique
    add_sphere(
        bm,
        (0.0, -0.344, 2.240),
        0.090,
        12,
        5,
        MAT_CYAN,
        scale_xyz=(1.0, 0.44, 1.0),
        smooth=True,
    )

    # Télémètre optique secondaire sur l'arcade gauche (+X)
    add_lathe(
        bm,
        [(0.040, 0.0), (0.038, 0.068)],
        8,
        (0.148, -0.220, 2.330),
        MAT_FER,
        axis_dir=Vector((0.18, -1.0, 0.0)),
        smooth_sides=True,
    )
    add_sphere(bm, (0.160, -0.288, 2.330), 0.030, 6, 4, MAT_CYAN, smooth=True)

    # Transducteurs acoustiques latéraux (oreillettes) + ailettes télémétriques
    for sx in (-1.0, 1.0):
        add_lathe(
            bm,
            [(0.096, 0.0), (0.092, 0.055), (0.068, 0.068)],
            8,
            (sx * 0.245, -0.02, 2.240),
            MAT_ROUILLE,
            axis_dir=Vector((sx, 0.0, 0.0)),
            smooth_sides=False,
        )
        add_lathe(
            bm,
            [(0.056, 0.0), (0.040, 0.026)],
            6,
            (sx * 0.308, -0.02, 2.240),
            MAT_FER,
            axis_dir=Vector((sx, 0.0, 0.0)),
            smooth_sides=False,
        )
        add_sphere(bm, (sx * 0.332, -0.02, 2.240), 0.020, 6, 3, MAT_CYAN)

        ailette_pts = [
            (-0.02, 2.24),
            (0.05, 2.30),
            (0.22, 2.50),
            (0.24, 2.43),
            (0.08, 2.21),
        ]
        add_extruded_poly(bm, ailette_pts, 0.020, MAT_CLAIR, plane="YZ", origin=(sx * 0.285, 0.0, 0.0))

    return finaliser_objet("Vigie_TeteOptique", bm, materiaux)


# ------------------------------------------- 3. Collerette, épaulières et cape courte
def construire_collerette_et_cape(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    bm = bmesh.new()

    # Collerette haute de 5 tôles rivetées en rouille terne (ouverte devant pour l'optique)
    plaques_col = [
        (0.0, 0.205, 0.270, 1.82, 2.08, 24.0),
        (44.0, 0.214, 0.278, 1.81, 2.06, 23.0),
        (-44.0, 0.214, 0.278, 1.81, 2.06, 23.0),
        (88.0, 0.222, 0.286, 1.80, 2.02, 22.0),
        (-88.0, 0.222, 0.286, 1.80, 2.02, 22.0),
    ]
    for ang, rb, rh, zb, zh, da in plaques_col:
        add_curved_plate(
            bm,
            (0.0, 0.0),
            r_bot=rb,
            r_top=rh,
            z_bot=zb,
            z_top=zh,
            thickness=0.018,
            ang_center_deg=ang,
            ang_half_bot_deg=da,
            ang_half_top_deg=da + 3.0,
            segs_ang=3,
            mat_idx=MAT_ROUILLE,
        )
        for dec in (-da * 0.55, da * 0.55):
            rad = math.radians(ang + dec)
            nx, ny = math.sin(rad), math.cos(rad)
            r_riv = rh + 0.016
            add_rivet(bm, (nx * r_riv, ny * r_riv, zh - 0.042), (nx, ny, 0.15), 0.013, 0.012, MAT_CLAIR)

    # Épaulières étroites à deux écailles rivetées (largeur totale <= 0,68 m)
    for sx in (-1.0, 1.0):
        add_beveled_box(
            bm,
            (sx * 0.285, 0.005, 1.845),
            (0.115, 0.225, 0.056),
            0.012,
            MAT_ROUILLE,
            rot_deg=(0.0, sx * 24.0, 0.0),
        )
        add_rivet(bm, (sx * 0.320, -0.055, 1.865), (sx * 0.4, 0.0, 0.9), 0.013, 0.012, MAT_CLAIR)
        add_rivet(bm, (sx * 0.320, 0.065, 1.865), (sx * 0.4, 0.0, 0.9), 0.013, 0.012, MAT_CLAIR)

        add_beveled_box(
            bm,
            (sx * 0.305, 0.005, 1.745),
            (0.082, 0.200, 0.075),
            0.010,
            MAT_ACIER,
            rot_deg=(0.0, sx * 34.0, 0.0),
        )

    # Manteau court articulé en tôles rivetées :
    # 1) Deux pans latéraux d'épaule encadrant l'ampli dorsal sans le masquer
    for sx in (-1.0, 1.0):
        add_curved_plate(
            bm,
            (0.0, 0.0),
            r_bot=0.335,
            r_top=0.255,
            z_bot=1.36,
            z_top=1.84,
            thickness=0.018,
            ang_center_deg=sx * 66.0,
            ang_half_bot_deg=26.0,
            ang_half_top_deg=22.0,
            segs_ang=3,
            mat_idx=MAT_ROUILLE,
            notch_depth=0.04,
        )
        add_curved_plate(
            bm,
            (0.0, 0.0),
            r_bot=0.348,
            r_top=0.315,
            z_bot=1.44,
            z_top=1.58,
            thickness=0.012,
            ang_center_deg=sx * 66.0,
            ang_half_bot_deg=25.0,
            ang_half_top_deg=24.0,
            segs_ang=3,
            mat_idx=MAT_ACIER,
        )
        rad = math.radians(sx * 66.0)
        nx, ny = math.sin(rad), math.cos(rad)
        add_rivet(bm, (nx * 0.360, ny * 0.360, 1.51), (nx, ny, 0.0), 0.014, 0.012, MAT_CLAIR)

    # 2) Jupe-cape dorsale courte en deux tôles étagées sous l'ampli
    add_curved_plate(
        bm,
        (0.0, 0.0),
        r_bot=0.415,
        r_top=0.295,
        z_bot=1.18,
        z_top=1.46,
        thickness=0.018,
        ang_center_deg=0.0,
        ang_half_bot_deg=44.0,
        ang_half_top_deg=40.0,
        segs_ang=4,
        mat_idx=MAT_ACIER,
        notch_depth=0.04,
    )
    add_curved_plate(
        bm,
        (0.0, 0.0),
        r_bot=0.520,
        r_top=0.405,
        z_bot=0.92,
        z_top=1.24,
        thickness=0.020,
        ang_center_deg=0.0,
        ang_half_bot_deg=42.0,
        ang_half_top_deg=43.0,
        segs_ang=4,
        mat_idx=MAT_ROUILLE,
        notch_depth=0.10,
    )
    for ang in (-30.0, 0.0, 30.0):
        rad = math.radians(ang)
        nx, ny = math.sin(rad), math.cos(rad)
        add_rivet(bm, (nx * 0.455, ny * 0.455, 1.18), (nx, ny, 0.15), 0.015, 0.012, MAT_CLAIR)

    return finaliser_objet("Vigie_ColleretteCape", bm, materiaux)


# ------------------------------------------- 4. Ampli-émetteur dorsal et câbles
def construire_ampli_dorsal(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    bm = bmesh.new()

    # Étrier d'ancrage dans le dos du torse
    add_box(bm, (0.0, 0.22, 1.64), (0.24, 0.14, 0.42), MAT_FER)

    # Boîtier principal d'ampli-émetteur de guerre
    add_beveled_box(bm, (0.0, 0.34, 1.64), (0.30, 0.21, 0.52), 0.024, MAT_FER)
    # Cadre arrière en rouille terne + 4 ailettes de radiateur
    add_box(bm, (0.0, 0.445, 1.64), (0.24, 0.036, 0.42), MAT_ROUILLE)
    for z_louvre in (1.50, 1.59, 1.68, 1.77):
        add_box(bm, (0.0, 0.466, z_louvre), (0.18, 0.030, 0.022), MAT_ACIER, rot_deg=(-18.0, 0.0, 0.0))

    # Deux tubes condensateurs cryogéniques verticaux (émission froide cyan-glacier)
    for sx in (-1.0, 1.0):
        tx, ty = sx * 0.118, 0.435
        add_lathe(bm, [(0.042, 0.0), (0.042, 0.42)], 8, (tx, ty, 1.43), MAT_CYAN, smooth_sides=True)
        for z_cap in (1.40, 1.84):
            add_lathe(bm, [(0.050, 0.0), (0.048, 0.068)], 8, (tx, ty, z_cap), MAT_FER, smooth_sides=False)
        add_box(bm, (tx + sx * 0.045, ty + 0.035, 1.64), (0.016, 0.018, 0.46), MAT_CLAIR)

    # Antennes-diapason nordiques inclinées vers l'arrière (plafonnées à Z = 2,46 m < 2,60 m)
    for sx in (-1.0, 1.0):
        p_base = Vector((sx * 0.115, 0.40, 1.89))
        p_coude = Vector((sx * 0.145, 0.49, 2.18))
        p_pointe = Vector((sx * 0.160, 0.56, 2.46))
        add_limb(bm, p_base, p_coude, 0.022, 0.016, 6, MAT_CLAIR, smooth=False)
        add_limb(bm, p_coude, p_pointe, 0.016, 0.007, 6, MAT_CLAIR, smooth=False)
        add_sphere(bm, Vector((sx * 0.156, 0.54, 2.38)), 0.020, 6, 3, MAT_CYAN)

    # Deux câbles d'alimentation courbés sortant sous les pans du manteau vers la culasse du canon
    for sx in (-1.0, 1.0):
        chemin = [
            (sx * 0.145, 0.34, 1.41),
            (sx * 0.250, 0.18, 1.30),
            (sx * 0.265, -0.02, 1.34),
            (sx * 0.220, -0.18, 1.45),
            (sx * 0.115, -0.27, 1.58),
        ]
        add_tube(bm, chemin, 0.020, 6, MAT_FER, cap_ends=True, smooth=True)
        add_box(bm, (sx * 0.265, -0.02, 1.34), (0.052, 0.052, 0.052), MAT_CLAIR)
        add_box(bm, (sx * 0.220, -0.18, 1.45), (0.050, 0.050, 0.050), MAT_CLAIR)

    return finaliser_objet("Vigie_AmpliDorsal", bm, materiaux)


# ------------------------------------------- 5. Long canon électro-runique droit
def construire_canon_electro_runique(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    bm = bmesh.new()
    z_axe = 1.66

    # Berceau de recul ancré dans la poitrine (Y = -0,08 -> -0,22)
    add_box(bm, (0.0, -0.16, z_axe - 0.01), (0.20, 0.18, 0.20), MAT_FER)

    # Culasse lourde façon ampli/émetteur détourné (Y = -0,18 -> -0,52)
    add_beveled_box(bm, (0.0, -0.35, z_axe), (0.22, 0.34, 0.24), 0.022, MAT_FER)

    # Joues latérales rivetées en rouille terne + ouïes de refroidissement
    for sx in (-1.0, 1.0):
        add_box(bm, (sx * 0.118, -0.35, z_axe), (0.032, 0.28, 0.19), MAT_ROUILLE)
        add_rivet(bm, (sx * 0.134, -0.25, z_axe + 0.055), (sx, 0.0, 0.0), 0.013, 0.010, MAT_CLAIR)
        add_rivet(bm, (sx * 0.134, -0.45, z_axe + 0.055), (sx, 0.0, 0.0), 0.013, 0.010, MAT_CLAIR)
        for dy in (-0.30, -0.35, -0.40):
            add_box(bm, (sx * 0.135, dy, z_axe - 0.025), (0.014, 0.024, 0.085), MAT_ACIER)

    # Pontet / rail de visée supérieur sur la culasse
    add_beveled_box(bm, (0.0, -0.37, z_axe + 0.145), (0.085, 0.34, 0.046), 0.010, MAT_CLAIR)

    # Poignée arrière (tenue par le gantelet droit) et garde-main avant (tenu par le gauche)
    add_box(bm, (-0.085, -0.37, z_axe - 0.145), (0.055, 0.095, 0.110), MAT_FER, rot_deg=(12.0, 0.0, 0.0))
    add_box(bm, (0.025, -0.58, z_axe - 0.115), (0.095, 0.180, 0.055), MAT_FER)

    # Deux grands rails accélérateurs parallèles en acier clair (Y = -0,48 -> -1,40)
    add_beveled_box(bm, (0.0, -0.94, z_axe + 0.078), (0.064, 0.92, 0.050), 0.010, MAT_CLAIR)
    add_beveled_box(bm, (0.0, -0.94, z_axe - 0.078), (0.064, 0.92, 0.050), 0.010, MAT_CLAIR)

    # Deux rails guides latéraux en acier ardoise
    for sx in (-1.0, 1.0):
        add_box(bm, (sx * 0.066, -0.90, z_axe), (0.020, 0.82, 0.032), MAT_ACIER)

    # Conduit d'énergie central cyan-glacier entre les rails
    add_lathe(
        bm,
        [(0.024, 0.0), (0.022, 0.86)],
        8,
        (0.0, -0.49, z_axe),
        MAT_CYAN,
        axis_dir=Vector((0.0, -1.0, 0.0)),
        smooth_sides=True,
    )

    # Quatre bobines condensatrices froides + ailettes runiques (fuselées vers la bouche)
    bobines = [
        (-0.60, 0.112, MAT_ACIER),
        (-0.81, 0.103, MAT_ROUILLE),
        (-1.02, 0.094, MAT_ACIER),
        (-1.22, 0.086, MAT_ROUILLE),
    ]
    for y_bob, r_bob, mat_carter in bobines:
        # Carter octogonal chanfreiné fermé enserrant les rails
        add_lathe(
            bm,
            [
                (r_bob - 0.012, -0.048),
                (r_bob, -0.034),
                (r_bob, 0.034),
                (r_bob - 0.012, 0.048),
            ],
            8,
            (0.0, y_bob, z_axe),
            mat_carter,
            axis_dir=Vector((0.0, -1.0, 0.0)),
            cap_bottom=True,
            cap_top=True,
            smooth_sides=False,
            phase_deg=22.5,
        )
        # Bague condensatrice lumineuse cyan-glacier (volume fermé manifold garanti)
        add_lathe(
            bm,
            [
                (r_bob - 0.004, -0.022),
                (r_bob + 0.012, -0.012),
                (r_bob + 0.012, 0.012),
                (r_bob - 0.004, 0.022),
            ],
            8,
            (0.0, y_bob, z_axe),
            MAT_CYAN,
            axis_dir=Vector((0.0, -1.0, 0.0)),
            cap_bottom=True,
            cap_top=True,
            smooth_sides=True,
            phase_deg=22.5,
        )
        # Ailettes de refroidissement nordiques haute et basse
        h_fin = r_bob * 0.62
        for sz in (-1.0, 1.0):
            fin_pts = [
                (y_bob + 0.042, z_axe + sz * (r_bob - 0.005)),
                (y_bob + 0.018, z_axe + sz * (r_bob + h_fin)),
                (y_bob - 0.032, z_axe + sz * (r_bob + h_fin * 0.72)),
                (y_bob - 0.044, z_axe + sz * (r_bob - 0.005)),
            ]
            add_extruded_poly(bm, fin_pts, 0.020, MAT_CLAIR, plane="YZ")

    # Bouche d'émission en diapason (pointe à Y = -1,48 m, longueur totale canon ~1,56 m)
    add_lathe(
        bm,
        [(0.074, 0.0), (0.082, 0.016), (0.076, 0.068), (0.066, 0.080)],
        8,
        (0.0, -1.28, z_axe),
        MAT_FER,
        axis_dir=Vector((0.0, -1.0, 0.0)),
        smooth_sides=False,
        phase_deg=22.5,
    )
    for sz in (-1.0, 1.0):
        lame_pts = [
            (-1.31, z_axe + sz * 0.046),
            (-1.31, z_axe + sz * 0.112),
            (-1.43, z_axe + sz * 0.098),
            (-1.48, z_axe + sz * 0.056),
            (-1.44, z_axe + sz * 0.042),
        ]
        add_extruded_poly(bm, lame_pts, 0.036, MAT_CLAIR, plane="YZ")
    for sx in (-1.0, 1.0):
        stab_pts = [
            (sx * 0.058, -1.29),
            (sx * 0.108, -1.32),
            (sx * 0.092, -1.40),
            (sx * 0.056, -1.38),
        ]
        add_extruded_poly(bm, stab_pts, 0.022, MAT_ACIER, plane="XY", origin=(0.0, 0.0, z_axe))

    # Noyau de focalisation froid entre les branches du diapason
    add_sphere(bm, (0.0, -1.40, z_axe), 0.028, 8, 4, MAT_CYAN, scale_xyz=(0.9, 1.4, 0.9), smooth=True)

    return finaliser_objet("Vigie_CanonElectroRunique", bm, materiaux)


def construire_vigie() -> None:
    materiaux = creer_materiaux()
    construire_corps(materiaux)
    construire_tete_optique(materiaux)
    construire_collerette_et_cape(materiaux)
    construire_ampli_dorsal(materiaux)
    construire_canon_electro_runique(materiaux)


if __name__ == "__main__":
    construire_vigie()
