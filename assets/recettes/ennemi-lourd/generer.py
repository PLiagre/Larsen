"""Générateur procédural Blender 5.2 LTS du modèle 3D de l'ennemi lourd de Larsen.

Colosse broyeur cyber-nordique massif, bas et très large (identité 100 % originale) :
- Dimensions natives alignées sur `ReglagesDuLourd.asset` :
  hauteur 1,80 m (Z ∈ [0,00 ; 1,80]), envergure ~2,36 m (X ∈ [-1,18 ; +1,18]),
  profondeur ~1,76 m (Y ∈ [-0,90 ; +0,86]), cohérent avec `rayonDuCorps = 0,9 m`.
- Orientation : debout face `-Y` dans Blender (`+Z` dans Unity), pivot aux pieds `Z = 0`.
- Budget cible : ~5 800 à 6 400 triangles (strictement sous le plafond de 8 000 triangles).
- Matériaux Principled BSDF autonomes (convertis en URP Lit par `IntegrationStudio`),
  strictement hors plage couleur du danger (`CouleurDuDangerTests`, toute rouille à S < 0,35).
"""

from __future__ import annotations

import math
import bpy
import bmesh
from mathutils import Euler, Matrix, Vector

# Indices de matériaux dans l'objet final `EnnemiLourd`.
MAT_FONTE = 0       # Fonte sombre / ardoise bleu-gris (proche d'Ennemi.mat)
MAT_ACIER = 1       # Acier froid brossé (vérins, rivets, têtes de marteaux, bords)
MAT_ROUILLE = 2     # Rouille terne fortement désaturée (façon Repere.mat, S < 0,35)
MAT_SANGLE = 3      # Sangles sombres, tuyaux, soufflets et articulations mates
MAT_GRILLE = 4      # Grilles acoustiques et radiateurs sombres
MAT_CYAN = 5        # Faibles accents lumineux froids bleu acier / turquoise


def _creer_materiau(
    nom: str,
    couleur_rgb: tuple[float, float, float],
    metallic: float,
    roughness: float,
    *,
    emission_rgb: tuple[float, float, float] | None = None,
    emission_strength: float = 0.0,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF autonome et règle aussi ses couleurs Workbench."""
    mat = bpy.data.materials.new(name=nom)
    if hasattr(mat, "use_nodes"):
        mat.use_nodes = True

    rgba = (couleur_rgb[0], couleur_rgb[1], couleur_rgb[2], 1.0)
    mat.diffuse_color = rgba
    mat.metallic = metallic
    mat.roughness = roughness

    if mat.node_tree is not None:
        bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            bsdf = mat.node_tree.nodes.new("ShaderNodeBsdfPrincipled")
            sortie = next((n for n in mat.node_tree.nodes if n.type == "OUTPUT_MATERIAL"), None)
            if sortie is None:
                sortie = mat.node_tree.nodes.new("ShaderNodeOutputMaterial")
            mat.node_tree.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness

        if emission_rgb is not None and emission_strength > 0.0:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (
                    emission_rgb[0], emission_rgb[1], emission_rgb[2], 1.0
                )
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
        else:
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = 0.0

    return mat


def _construire_materiaux() -> list[bpy.types.Material]:
    """Construit la palette froide cyber-nordique, garantie hors couleur du danger."""
    return [
        # Teinte ~219°, S=0.39, V=0.36 : fonte ardoise froide lisible sur le sol sombre.
        _creer_materiau("Lourd_FonteArdoise", (0.22, 0.27, 0.36), metallic=0.35, roughness=0.58),
        # Teinte ~212°, S=0.23, V=0.57 : acier froid brossé pour arêtes, vérins et marteaux.
        _creer_materiau("Lourd_AcierFroid", (0.44, 0.50, 0.57), metallic=0.55, roughness=0.38),
        # Teinte ~20°, S=0.292 (< 0.35), V=0.36 : rouille terne désaturée hors plage danger.
        _creer_materiau("Lourd_RouilleTerne", (0.36, 0.29, 0.255), metallic=0.20, roughness=0.78),
        # Teinte ~216°, S=0.31, V=0.16 : sangles, tuyaux pneumatiques et joints sombres.
        _creer_materiau("Lourd_SangleSombre", (0.11, 0.13, 0.16), metallic=0.10, roughness=0.85),
        # Teinte ~214°, S=0.29, V=0.24 : grilles d'enceintes et ailettes acoustiques.
        _creer_materiau("Lourd_GrilleAmpli", (0.17, 0.20, 0.24), metallic=0.45, roughness=0.52),
        # Teinte ~196° (bleu acier / turquoise froid) : bobines dorsales, jauges et visière.
        _creer_materiau(
            "Lourd_BobineCyan",
            (0.24, 0.56, 0.68),
            metallic=0.15,
            roughness=0.28,
            emission_rgb=(0.18, 0.52, 0.65),
            emission_strength=0.85,
        ),
    ]


# ------------------------------------------- primitives BMesh manifold propres

def _matrice_locale(
    centre: tuple[float, float, float],
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> Matrix:
    rot = Euler(tuple(math.radians(a) for a in rot_deg), "XYZ").to_matrix().to_4x4()
    return Matrix.Translation(Vector(centre)) @ rot


def _fusionner(
    dst: bmesh.types.BMesh,
    src: bmesh.types.BMesh,
    mat_idx: int | None,
    *,
    matrice_parent: Matrix | None = None,
) -> None:
    """Recalcule les normales du solide local, applique la matrice parente et fusionne dans `dst`."""
    if matrice_parent is not None:
        bmesh.ops.transform(src, matrix=matrice_parent, verts=list(src.verts))
    bmesh.ops.recalc_face_normals(src, faces=list(src.faces))
    src.verts.ensure_lookup_table()
    src.verts.index_update()
    nouveaux = [dst.verts.new(v.co) for v in src.verts]
    for face in src.faces:
        try:
            nf = dst.faces.new([nouveaux[v.index] for v in face.verts])
        except ValueError:
            continue
        nf.material_index = face.material_index if mat_idx is None else mat_idx
        nf.smooth = face.smooth
    src.free()


def ajouter_boite(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    taille: tuple[float, float, float],
    *,
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    biseau: float = 0.0,
    mat_idx: int = MAT_FONTE,
    matrice_parent: Matrix | None = None,
) -> None:
    part = bmesh.new()
    bmesh.ops.create_cube(part, size=1.0, calc_uvs=False)
    bmesh.ops.scale(part, vec=Vector(taille), verts=list(part.verts))
    if biseau > 0.0:
        b = min(biseau, min(taille) * 0.35)
        if b > 1e-4:
            bmesh.ops.bevel(
                part,
                geom=list(part.edges),
                offset=b,
                offset_type="OFFSET",
                segments=1,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
    bmesh.ops.transform(part, matrix=_matrice_locale(centre, rot_deg), verts=list(part.verts))
    for f in part.faces:
        f.smooth = False
    _fusionner(bm, part, mat_idx, matrice_parent=matrice_parent)


def ajouter_prisme_trapeze(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    bas_xy: tuple[float, float],
    haut_xy: tuple[float, float],
    hauteur: float,
    *,
    decalage_haut_xy: tuple[float, float] = (0.0, 0.0),
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    biseau: float = 0.0,
    mat_idx: int = MAT_FONTE,
    matrice_parent: Matrix | None = None,
) -> None:
    bx, by = bas_xy[0] * 0.5, bas_xy[1] * 0.5
    tx, ty = haut_xy[0] * 0.5, haut_xy[1] * 0.5
    dx, dy = decalage_haut_xy
    hz = hauteur * 0.5

    part = bmesh.new()
    v0 = part.verts.new((-bx, -by, -hz))
    v1 = part.verts.new((+bx, -by, -hz))
    v2 = part.verts.new((+bx, +by, -hz))
    v3 = part.verts.new((-bx, +by, -hz))
    v4 = part.verts.new((-tx + dx, -ty + dy, +hz))
    v5 = part.verts.new((+tx + dx, -ty + dy, +hz))
    v6 = part.verts.new((+tx + dx, +ty + dy, +hz))
    v7 = part.verts.new((-tx + dx, +ty + dy, +hz))

    part.faces.new((v0, v3, v2, v1))
    part.faces.new((v4, v5, v6, v7))
    part.faces.new((v0, v1, v5, v4))
    part.faces.new((v1, v2, v6, v5))
    part.faces.new((v2, v3, v7, v6))
    part.faces.new((v3, v0, v4, v7))
    bmesh.ops.recalc_face_normals(part, faces=list(part.faces))

    if biseau > 0.0:
        min_dim = min(bas_xy[0], bas_xy[1], haut_xy[0], haut_xy[1], hauteur)
        b = min(biseau, min_dim * 0.35)
        if b > 1e-4:
            bmesh.ops.bevel(
                part,
                geom=list(part.edges),
                offset=b,
                offset_type="OFFSET",
                segments=1,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )

    bmesh.ops.transform(part, matrix=_matrice_locale(centre, rot_deg), verts=list(part.verts))
    for f in part.faces:
        f.smooth = False
    _fusionner(bm, part, mat_idx, matrice_parent=matrice_parent)


def _points_octogone(
    rx: float,
    ry: float,
    chanfrein: float,
    z: float,
    dx: float = 0.0,
    dy: float = 0.0,
) -> list[tuple[float, float, float]]:
    cx = rx * (1.0 - chanfrein)
    cy = ry * (1.0 - chanfrein)
    return [
        (-cx + dx, -ry + dy, z),
        (+cx + dx, -ry + dy, z),
        (+rx + dx, -cy + dy, z),
        (+rx + dx, +cy + dy, z),
        (+cx + dx, +ry + dy, z),
        (-cx + dx, +ry + dy, z),
        (-rx + dx, +cy + dy, z),
        (-rx + dx, -cy + dy, z),
    ]


def ajouter_octogone(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    bas_xy: tuple[float, float],
    haut_xy: tuple[float, float],
    hauteur: float,
    *,
    chanfrein: float = 0.24,
    decalage_haut_xy: tuple[float, float] = (0.0, 0.0),
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    biseau_bords: float = 0.0,
    mat_idx: int = MAT_FONTE,
    matrice_parent: Matrix | None = None,
) -> None:
    hz = hauteur * 0.5
    dx, dy = decalage_haut_xy
    pts_bas = _points_octogone(bas_xy[0] * 0.5, bas_xy[1] * 0.5, chanfrein, -hz)
    pts_haut = _points_octogone(haut_xy[0] * 0.5, haut_xy[1] * 0.5, chanfrein, +hz, dx, dy)

    part = bmesh.new()
    vb = [part.verts.new(p) for p in pts_bas]
    vh = [part.verts.new(p) for p in pts_haut]
    part.faces.new(list(reversed(vb)))
    part.faces.new(vh)
    for i in range(8):
        j = (i + 1) % 8
        part.faces.new((vb[i], vb[j], vh[j], vh[i]))
    bmesh.ops.recalc_face_normals(part, faces=list(part.faces))

    if biseau_bords > 0.0:
        min_dim = min(bas_xy[0], bas_xy[1], haut_xy[0], haut_xy[1], hauteur)
        b = min(biseau_bords, min_dim * 0.28)
        bords_horiz = [e for e in part.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4]
        if b > 1e-4 and bords_horiz:
            bmesh.ops.bevel(
                part,
                geom=bords_horiz,
                offset=b,
                offset_type="OFFSET",
                segments=1,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )

    bmesh.ops.transform(part, matrix=_matrice_locale(centre, rot_deg), verts=list(part.verts))
    for f in part.faces:
        f.smooth = False
    _fusionner(bm, part, mat_idx, matrice_parent=matrice_parent)


def _construire_anneau_cercle(part: bmesh.types.BMesh, rayon: float, z: float, segments: int) -> list:
    verts = []
    for i in range(segments):
        angle = 2.0 * math.pi * i / segments
        verts.append(part.verts.new((rayon * math.cos(angle), rayon * math.sin(angle), z)))
    return verts


def ajouter_cylindre(
    bm: bmesh.types.BMesh,
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    r0: float,
    r1: float,
    *,
    segments: int = 10,
    mat_idx: int = MAT_ACIER,
    lisse_flancs: bool = True,
    chanfrein_bouts: float = 0.0,
    matrice_parent: Matrix | None = None,
) -> None:
    v0 = Vector(p0)
    v1 = Vector(p1)
    axe = v1 - v0
    longueur = axe.length
    if longueur < 1e-5:
        return

    part = bmesh.new()
    c = chanfrein_bouts
    if c > 1e-4 and c < min(r0, r1) * 0.45 and c < longueur * 0.35:
        anneaux = [
            _construire_anneau_cercle(part, r0 - c, 0.0, segments),
            _construire_anneau_cercle(part, r0, c, segments),
            _construire_anneau_cercle(part, r1, longueur - c, segments),
            _construire_anneau_cercle(part, r1 - c, longueur, segments),
        ]
    else:
        anneaux = [
            _construire_anneau_cercle(part, r0, 0.0, segments),
            _construire_anneau_cercle(part, r1, longueur, segments),
        ]

    f_bas = part.faces.new(list(reversed(anneaux[0])))
    f_bas.smooth = False
    f_haut = part.faces.new(anneaux[-1])
    f_haut.smooth = False

    for k in range(len(anneaux) - 1):
        a0, a1 = anneaux[k], anneaux[k + 1]
        for i in range(segments):
            j = (i + 1) % segments
            fq = part.faces.new((a0[i], a0[j], a1[j], a1[i]))
            fq.smooth = lisse_flancs

    rot = Vector((0.0, 0.0, 1.0)).rotation_difference(axe.normalized()).to_matrix().to_4x4()
    bmesh.ops.transform(part, matrix=Matrix.Translation(v0) @ rot, verts=list(part.verts))
    _fusionner(bm, part, mat_idx, matrice_parent=matrice_parent)


def ajouter_corne_creuse(
    bm: bmesh.types.BMesh,
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    r0_ext: float,
    r1_ext: float,
    epaisseur: float,
    *,
    segments: int = 12,
    mat_ext: int = MAT_ACIER,
    mat_int: int = MAT_GRILLE,
    matrice_parent: Matrix | None = None,
) -> None:
    """Tuyère acoustique évasée à paroi épaisse 100 % manifold (jamais de faces simples)."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    axe = v1 - v0
    longueur = axe.length
    if longueur < 1e-5:
        return

    r_int0 = max(0.015, r0_ext - epaisseur)
    r_int1 = max(0.025, r1_ext - epaisseur)

    part = bmesh.new()
    profil = [
        (r0_ext, 0.0),
        (r0_ext * 1.05, longueur * 0.58),
        (r1_ext, longueur * 0.94),
        (r1_ext - epaisseur * 0.45, longueur),
        (r_int1, longueur * 0.93),
        (r_int0, longueur * 0.34),
    ]
    anneaux = [_construire_anneau_cercle(part, r, z, segments) for r, z in profil]

    f_bas = part.faces.new(list(reversed(anneaux[0])))
    f_bas.smooth = False
    f_bas.material_index = mat_ext

    f_fond = part.faces.new(anneaux[-1])
    f_fond.smooth = False
    f_fond.material_index = mat_int

    for k in range(len(anneaux) - 1):
        a0, a1 = anneaux[k], anneaux[k + 1]
        est_interieur = k >= 3
        est_lisse = k in (0, 1, 4)
        mat_bande = mat_int if est_interieur else mat_ext
        for i in range(segments):
            j = (i + 1) % segments
            fq = part.faces.new((a0[i], a0[j], a1[j], a1[i]))
            fq.smooth = est_lisse
            fq.material_index = mat_bande

    rot = Vector((0.0, 0.0, 1.0)).rotation_difference(axe.normalized()).to_matrix().to_4x4()
    bmesh.ops.transform(part, matrix=Matrix.Translation(v0) @ rot, verts=list(part.verts))
    _fusionner(bm, part, None, matrice_parent=matrice_parent)


def ajouter_sphere(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    rayons_xyz: tuple[float, float, float],
    *,
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    u_segs: int = 8,
    v_segs: int = 5,
    mat_idx: int = MAT_SANGLE,
    lisse: bool = True,
    matrice_parent: Matrix | None = None,
) -> None:
    part = bmesh.new()
    bmesh.ops.create_uvsphere(part, u_segments=u_segs, v_segments=v_segs, radius=1.0, calc_uvs=False)
    bmesh.ops.scale(part, vec=Vector(rayons_xyz), verts=list(part.verts))
    bmesh.ops.transform(part, matrix=_matrice_locale(centre, rot_deg), verts=list(part.verts))
    for f in part.faces:
        f.smooth = lisse
    _fusionner(bm, part, mat_idx, matrice_parent=matrice_parent)


def ajouter_tuyau(
    bm: bmesh.types.BMesh,
    points: list[tuple[float, float, float]],
    rayon: float,
    *,
    segments: int = 8,
    mat_idx: int = MAT_SANGLE,
) -> None:
    """Conduit pneumatique souple balayé par transport parallèle sans torsion."""
    pts = [Vector(p) for p in points]
    if len(pts) < 2:
        return

    tangentes: list[Vector] = []
    for i, p in enumerate(pts):
        if i == 0:
            t = (pts[1] - p).normalized()
        elif i == len(pts) - 1:
            t = (p - pts[-2]).normalized()
        else:
            t_in = (p - pts[i - 1]).normalized()
            t_out = (pts[i + 1] - p).normalized()
            somme = t_in + t_out
            t = somme.normalized() if somme.length > 1e-5 else t_out
        tangentes.append(t)

    ref = Vector((0.0, 0.0, 1.0)) if abs(tangentes[0].z) < 0.9 else Vector((1.0, 0.0, 0.0))
    normale = (ref - ref.dot(tangentes[0]) * tangentes[0]).normalized()
    binormale = tangentes[0].cross(normale).normalized()

    part = bmesh.new()
    anneaux: list[list] = []
    for i, (p, t) in enumerate(zip(pts, tangentes)):
        if i > 0:
            q = tangentes[i - 1].rotation_difference(t)
            normale = q @ normale
            normale = (normale - normale.dot(t) * t).normalized()
            binormale = t.cross(normale).normalized()
        anneau = []
        for s_idx in range(segments):
            ang = 2.0 * math.pi * s_idx / segments
            offset = rayon * (math.cos(ang) * normale + math.sin(ang) * binormale)
            anneau.append(part.verts.new(p + offset))
        anneaux.append(anneau)

    f0 = part.faces.new(list(reversed(anneaux[0])))
    f0.smooth = False
    f1 = part.faces.new(anneaux[-1])
    f1.smooth = False
    for k in range(len(anneaux) - 1):
        a0, a1 = anneaux[k], anneaux[k + 1]
        for i in range(segments):
            j = (i + 1) % segments
            fq = part.faces.new((a0[i], a0[j], a1[j], a1[i]))
            fq.smooth = True

    _fusionner(bm, part, mat_idx)


def ajouter_rivets_ligne(
    bm: bmesh.types.BMesh,
    p_debut: tuple[float, float, float],
    p_fin: tuple[float, float, float],
    compte: int,
    normale: tuple[float, float, float],
    *,
    rayon: float = 0.022,
    hauteur: float = 0.018,
    mat_idx: int = MAT_ACIER,
    matrice_parent: Matrix | None = None,
) -> None:
    """Pose une rangée de rivets hexagonaux nets sur une plaque de blindage."""
    v0, v1 = Vector(p_debut), Vector(p_fin)
    n = Vector(normale).normalized()
    for i in range(compte):
        t = i / max(1, compte - 1) if compte > 1 else 0.5
        base = v0.lerp(v1, t) - n * 0.005
        sommet = base + n * (hauteur + 0.005)
        ajouter_cylindre(
            bm,
            tuple(base),
            tuple(sommet),
            rayon,
            rayon * 0.80,
            segments=6,
            mat_idx=mat_idx,
            lisse_flancs=False,
            matrice_parent=matrice_parent,
        )


# ------------------------------------------- sous-ensembles anatomiques du colosse

def _construire_jambes(bm: bmesh.types.BMesh) -> None:
    """Bottes de fonte ancrées au sol (Z = 0), jambières massives et genouillères."""
    for s in (-1.0, 1.0):
        # Repère du pied posé à Z = 0, pointe ouverte de ±12° vers l'extérieur.
        m_pied = _matrice_locale((s * 0.46, -0.02, 0.0), (0.0, 0.0, s * 12.0))

        # Semelle principale en fonte lourde (face inférieure exactement à Z = 0,00).
        ajouter_prisme_trapeze(
            bm, (0.0, 0.0, 0.055), (0.38, 0.54), (0.33, 0.44), 0.11,
            biseau=0.014, mat_idx=MAT_FONTE, matrice_parent=m_pied,
        )
        # Double éperon frontal de blocage au sol (acier froid).
        for decal_x in (-0.11, 0.11):
            ajouter_prisme_trapeze(
                bm, (decal_x, -0.27, 0.048), (0.12, 0.16), (0.09, 0.09), 0.096,
                decalage_haut_xy=(0.0, 0.03), biseau=0.010, mat_idx=MAT_ACIER, matrice_parent=m_pied,
            )
        # Éperon stabilisateur arrière de talon.
        ajouter_prisme_trapeze(
            bm, (0.0, 0.26, 0.046), (0.24, 0.15), (0.18, 0.09), 0.092,
            decalage_haut_xy=(0.0, -0.02), biseau=0.010, mat_idx=MAT_ACIER, matrice_parent=m_pied,
        )
        # Cou-de-pied blindé rouillé incliné vers la jambière.
        ajouter_prisme_trapeze(
            bm, (0.0, -0.09, 0.145), (0.31, 0.30), (0.24, 0.19), 0.10,
            decalage_haut_xy=(0.0, 0.04), biseau=0.012, mat_idx=MAT_ROUILLE, matrice_parent=m_pied,
        )
        # Vérins latéraux d'amortissement de cheville.
        for cote_v in (-1.0, 1.0):
            ajouter_cylindre(
                bm, (cote_v * 0.16, 0.02, 0.09), (cote_v * 0.15, 0.03, 0.31),
                0.028, 0.026, segments=8, mat_idx=MAT_ACIER, matrice_parent=m_pied,
            )

        # Fût interne mécanique de la jambe.
        ajouter_cylindre(
            bm, (s * 0.46, -0.01, 0.10), (s * 0.44, 0.0, 0.56),
            0.13, 0.135, segments=8, mat_idx=MAT_SANGLE,
        )
        # Jambière massive octogonale en fonte.
        ajouter_octogone(
            bm, (s * 0.45, -0.02, 0.33), (0.36, 0.38), (0.32, 0.34), 0.37,
            chanfrein=0.25, biseau_bords=0.018, mat_idx=MAT_FONTE,
        )
        # Plaque latérale externe de mollet (rouille terne) + rivets.
        ajouter_boite(
            bm, (s * 0.62, -0.01, 0.33), (0.06, 0.25, 0.28),
            rot_deg=(0.0, -s * 6.0, s * 8.0), biseau=0.008, mat_idx=MAT_ROUILLE,
        )
        ajouter_rivets_ligne(
            bm, (s * 0.65, -0.08, 0.40), (s * 0.65, 0.06, 0.40),
            2, (s, 0.0, 0.0), rayon=0.019, hauteur=0.015, mat_idx=MAT_ACIER,
        )

        # Genouillère en proue blindée (acier + cœur rouillé).
        ajouter_prisme_trapeze(
            bm, (s * 0.45, -0.22, 0.49), (0.26, 0.12), (0.20, 0.10), 0.21,
            rot_deg=(-12.0, 0.0, s * 10.0), biseau=0.014, mat_idx=MAT_ACIER,
        )
        ajouter_boite(
            bm, (s * 0.45, -0.26, 0.49), (0.16, 0.06, 0.12),
            rot_deg=(-12.0, 0.0, s * 10.0), biseau=0.0, mat_idx=MAT_ROUILLE,
        )

        # Cuisse courte et trapue inclinée vers le bassin.
        ajouter_octogone(
            bm, (s * 0.39, 0.01, 0.64), (0.33, 0.33), (0.36, 0.35), 0.29,
            decalage_haut_xy=(-s * 0.05, 0.01), chanfrein=0.26, mat_idx=MAT_FONTE,
        )
        # Sangle de cuisse et blindage latéral externe.
        ajouter_boite(
            bm, (s * 0.41, 0.01, 0.61), (0.37, 0.36, 0.075),
            rot_deg=(0.0, 0.0, s * 6.0), biseau=0.0, mat_idx=MAT_SANGLE,
        )
        ajouter_boite(
            bm, (s * 0.56, 0.0, 0.65), (0.07, 0.25, 0.21),
            rot_deg=(0.0, s * 8.0, 0.0), biseau=0.009, mat_idx=MAT_ROUILLE,
        )
        # Articulation de hanche.
        ajouter_sphere(
            bm, (s * 0.34, 0.02, 0.74), (0.16, 0.16, 0.14),
            u_segs=8, v_segs=4, mat_idx=MAT_SANGLE,
        )


def _construire_bassin(bm: bmesh.types.BMesh) -> None:
    """Bassin blindé, ceinture industrielle à boucle d'acier et tassettes latérales."""
    ajouter_octogone(
        bm, (0.0, 0.01, 0.73), (0.76, 0.56), (0.88, 0.66), 0.26,
        chanfrein=0.25, biseau_bords=0.015, mat_idx=MAT_SANGLE,
    )
    # Ceinture lourde en fer rouillé.
    ajouter_octogone(
        bm, (0.0, 0.0, 0.82), (0.98, 0.74), (1.00, 0.75), 0.13,
        chanfrein=0.24, biseau_bords=0.012, mat_idx=MAT_ROUILLE,
    )
    # Boucle frontale massive en acier forgé.
    ajouter_boite(
        bm, (0.0, -0.39, 0.82), (0.30, 0.10, 0.16),
        biseau=0.014, mat_idx=MAT_ACIER,
    )
    ajouter_rivets_ligne(
        bm, (-0.10, -0.44, 0.82), (0.10, -0.44, 0.82),
        2, (0.0, -1.0, 0.0), rayon=0.020, hauteur=0.016, mat_idx=MAT_FONTE,
    )
    # Proue de protection ventrale.
    ajouter_prisme_trapeze(
        bm, (0.0, -0.35, 0.62), (0.28, 0.11), (0.38, 0.14), 0.26,
        rot_deg=(10.0, 0.0, 0.0), biseau=0.014, mat_idx=MAT_FONTE,
    )
    ajouter_boite(
        bm, (0.0, -0.40, 0.62), (0.10, 0.06, 0.22),
        rot_deg=(10.0, 0.0, 0.0), biseau=0.0, mat_idx=MAT_ACIER,
    )
    # Tassettes de hanches évasées vers le bas.
    for s in (-1.0, 1.0):
        ajouter_prisme_trapeze(
            bm, (s * 0.53, -0.02, 0.68), (0.10, 0.42), (0.08, 0.34), 0.26,
            rot_deg=(0.0, -s * 18.0, 0.0), biseau=0.012, mat_idx=MAT_FONTE,
        )
        ajouter_boite(
            bm, (s * 0.57, -0.02, 0.67), (0.04, 0.28, 0.16),
            rot_deg=(0.0, -s * 18.0, 0.0), biseau=0.0, mat_idx=MAT_ROUILLE,
        )


def _construire_torse(bm: bmesh.types.BMesh) -> None:
    """Bloc-cuirasse massif en fonte rivetée, grille d'enceinte frontale et gorgerin."""
    # Caisson abdominal et poitrine basse.
    ajouter_octogone(
        bm, (0.0, -0.02, 1.02), (0.94, 0.72), (1.28, 0.90), 0.38,
        decalage_haut_xy=(0.0, -0.04), chanfrein=0.25, biseau_bords=0.020, mat_idx=MAT_FONTE,
    )
    # Bloc pectoral supérieur massif, très large et trapu.
    ajouter_octogone(
        bm, (0.0, -0.06, 1.38), (1.34, 0.92), (1.16, 0.78), 0.38,
        decalage_haut_xy=(0.0, -0.02), chanfrein=0.24, biseau_bords=0.024, mat_idx=MAT_FONTE,
    )

    # Proue pectorale supérieure inclinée (cadre au-dessus de la grille frontale).
    ajouter_prisme_trapeze(
        bm, (0.0, -0.50, 1.38), (0.86, 0.20), (0.68, 0.15), 0.20,
        decalage_haut_xy=(0.0, 0.04), biseau=0.018, mat_idx=MAT_FONTE,
    )
    ajouter_boite(
        bm, (0.0, -0.56, 1.41), (0.58, 0.05, 0.06),
        biseau=0.0, mat_idx=MAT_ACIER,
    )

    # Plaques pectorales latérales rouillées + rivets.
    for s in (-1.0, 1.0):
        ajouter_prisme_trapeze(
            bm, (s * 0.46, -0.45, 1.14), (0.28, 0.12), (0.34, 0.12), 0.38,
            rot_deg=(0.0, 0.0, s * 22.0), biseau=0.014, mat_idx=MAT_ROUILLE,
        )
        ajouter_rivets_ligne(
            bm, (s * 0.44, -0.51, 1.00), (s * 0.50, -0.48, 1.26),
            3, (s * 0.37, -0.93, 0.0), rayon=0.019, hauteur=0.016, mat_idx=MAT_ACIER,
        )

    # Grille d'enceinte / ampli intégrée au centre du torse.
    ajouter_boite(bm, (0.0, -0.52, 1.11), (0.54, 0.06, 0.045), biseau=0.0, mat_idx=MAT_ACIER)
    ajouter_boite(bm, (0.0, -0.52, 0.94), (0.54, 0.06, 0.045), biseau=0.0, mat_idx=MAT_ACIER)
    for s in (-1.0, 1.0):
        ajouter_boite(bm, (s * 0.25, -0.52, 1.025), (0.05, 0.06, 0.21), biseau=0.0, mat_idx=MAT_ACIER)
    # Fond acoustique sombre + membrane de haut-parleur.
    ajouter_boite(bm, (0.0, -0.49, 1.025), (0.46, 0.06, 0.16), biseau=0.0, mat_idx=MAT_GRILLE)
    ajouter_cylindre(
        bm, (0.0, -0.48, 1.025), (0.0, -0.535, 1.025),
        0.105, 0.085, segments=10, mat_idx=MAT_SANGLE,
    )
    ajouter_sphere(
        bm, (0.0, -0.525, 1.025), (0.052, 0.028, 0.052),
        u_segs=8, v_segs=4, mat_idx=MAT_ACIER,
    )
    # 3 ailettes métalliques inclinées protégeant l'enceinte pectorale.
    for z_lam in (0.975, 1.025, 1.075):
        ajouter_boite(
            bm, (0.0, -0.545, z_lam), (0.45, 0.045, 0.018),
            rot_deg=(-22.0, 0.0, 0.0), biseau=0.0, mat_idx=MAT_ACIER,
        )
    # Barre témoin de résonance bleu acier froid sous la proue pectorale.
    ajouter_boite(bm, (0.0, -0.54, 1.24), (0.34, 0.05, 0.032), biseau=0.0, mat_idx=MAT_CYAN)

    # Sangles lourdes croisées retenant la cuirasse.
    for s in (-1.0, 1.0):
        ajouter_boite(
            bm, (s * 0.34, -0.43, 1.46), (0.11, 0.24, 0.10),
            rot_deg=(28.0, 0.0, -s * 14.0), biseau=0.0, mat_idx=MAT_SANGLE,
        )
        ajouter_boite(
            bm, (s * 0.34, -0.49, 1.42), (0.13, 0.06, 0.07),
            rot_deg=(28.0, 0.0, -s * 14.0), biseau=0.0, mat_idx=MAT_ACIER,
        )

    # Gorgerin blindé frontal protégeant le bas du casque enfoncé sans masquer le respirateur.
    ajouter_prisme_trapeze(
        bm, (0.0, -0.46, 1.40), (0.50, 0.22), (0.44, 0.18), 0.10,
        biseau=0.012, mat_idx=MAT_ACIER,
    )
    # Capot dorsal blindé surplombant l'arrière du casque (silhouette voûtée massive).
    ajouter_prisme_trapeze(
        bm, (0.0, -0.02, 1.60), (0.76, 0.56), (0.58, 0.42), 0.22,
        decalage_haut_xy=(0.0, -0.06), biseau=0.018, mat_idx=MAT_FONTE,
    )
    ajouter_prisme_trapeze(
        bm, (0.0, -0.10, 1.71), (0.56, 0.34), (0.44, 0.24), 0.055,
        biseau=0.010, mat_idx=MAT_ROUILLE,
    )


def _construire_casque(bm: bmesh.types.BMesh) -> None:
    """Tête casquée cyber-nordique géométrique, enfoncée bas entre les épaulières."""
    # Crâne principal octogonal en fonte sombre.
    ajouter_octogone(
        bm, (0.0, -0.41, 1.545), (0.38, 0.40), (0.31, 0.34), 0.27,
        chanfrein=0.26, biseau_bords=0.018, mat_idx=MAT_FONTE,
    )
    # Visière frontale nordique avancée et inclinée vers le bas (regard menaçant).
    ajouter_prisme_trapeze(
        bm, (0.0, -0.55, 1.605), (0.36, 0.16), (0.28, 0.12), 0.085,
        rot_deg=(12.0, 0.0, 0.0), biseau=0.012, mat_idx=MAT_ACIER,
    )
    # Crête géométrique forgée nordique sur le sommet du casque.
    ajouter_prisme_trapeze(
        bm, (0.0, -0.40, 1.695), (0.11, 0.38), (0.06, 0.30), 0.060,
        biseau=0.008, mat_idx=MAT_ROUILLE,
    )
    # Cavité oculaire sombre et fente optique bleu acier / turquoise.
    ajouter_boite(bm, (0.0, -0.565, 1.545), (0.27, 0.07, 0.065), biseau=0.0, mat_idx=MAT_SANGLE)
    ajouter_boite(bm, (0.0, -0.60, 1.545), (0.21, 0.032, 0.030), biseau=0.0, mat_idx=MAT_CYAN)
    # Arête nasale centrale en acier séparant visuellement le regard.
    ajouter_boite(bm, (0.0, -0.61, 1.558), (0.038, 0.045, 0.088), biseau=0.0, mat_idx=MAT_ACIER)

    # Joues blindées anguleuses et respirateur acoustique.
    for s in (-1.0, 1.0):
        ajouter_prisme_trapeze(
            bm, (s * 0.145, -0.53, 1.465), (0.11, 0.14), (0.09, 0.12), 0.125,
            rot_deg=(0.0, 0.0, s * 18.0), biseau=0.009, mat_idx=MAT_FONTE,
        )
        # Baffles acoustiques latéraux (oreilles blindées).
        ajouter_cylindre(
            bm, (s * 0.17, -0.41, 1.535), (s * 0.24, -0.41, 1.535),
            0.078, 0.068, segments=8, mat_idx=MAT_ROUILLE,
        )
        ajouter_cylindre(
            bm, (s * 0.23, -0.41, 1.535), (s * 0.26, -0.41, 1.535),
            0.048, 0.044, segments=8, mat_idx=MAT_ACIER,
        )

    # Grille de mâchoire / respirateur.
    ajouter_boite(bm, (0.0, -0.57, 1.465), (0.18, 0.07, 0.095), biseau=0.008, mat_idx=MAT_GRILLE)
    for dx in (-0.05, 0.0, 0.05):
        ajouter_boite(bm, (dx, -0.605, 1.465), (0.018, 0.025, 0.080), biseau=0.0, mat_idx=MAT_ACIER)


def _construire_epaulieres(bm: bmesh.types.BMesh) -> None:
    """Épaulières monumentales rivetées intégrant des grilles d'amplis/enceintes rouillées."""
    for s in (-1.0, 1.0):
        # Tambour d'ancrage d'épaule relié au torse.
        ajouter_cylindre(
            bm, (s * 0.50, -0.05, 1.32), (s * 0.78, -0.05, 1.30),
            0.19, 0.17, segments=10, mat_idx=MAT_SANGLE,
        )

        # Repère local de l'épaulière : toit incliné vers l'extérieur (+s*16°) et rabattu vers l'avant.
        m_ep = _matrice_locale((s * 0.80, -0.04, 1.48), (5.0, s * 16.0, -s * 8.0))

        # Carapace principale trapézoïdale massive (fonte sombre).
        ajouter_prisme_trapeze(
            bm, (0.0, 0.0, 0.0), (0.52, 0.74), (0.44, 0.62), 0.36,
            biseau=0.022, mat_idx=MAT_FONTE, matrice_parent=m_ep,
        )
        # Plaque supérieure étagée en fer rouillé terne.
        ajouter_prisme_trapeze(
            bm, (-s * 0.02, 0.0, 0.20), (0.43, 0.60), (0.35, 0.50), 0.075,
            biseau=0.014, mat_idx=MAT_ROUILLE, matrice_parent=m_ep,
        )
        # Crête blindée d'acier froid côté interne (culmine à ~1,76 m).
        ajouter_prisme_trapeze(
            bm, (-s * 0.15, 0.0, 0.24), (0.14, 0.54), (0.09, 0.44), 0.065,
            biseau=0.010, mat_idx=MAT_ACIER, matrice_parent=m_ep,
        )
        # Rivets d'acier sur l'arête haute.
        ajouter_rivets_ligne(
            bm, (s * 0.14, -0.22, 0.235), (s * 0.14, 0.22, 0.235),
            3, (0.0, 0.0, 1.0), rayon=0.020, hauteur=0.016, mat_idx=MAT_ACIER, matrice_parent=m_ep,
        )

        # Caisson d'enceinte / ampli rouillé intégré au flanc externe de l'épaulière.
        x_ext = s * 0.265
        ajouter_boite(bm, (x_ext, 0.0, 0.125), (0.08, 0.50, 0.045), biseau=0.0, mat_idx=MAT_ROUILLE, matrice_parent=m_ep)
        ajouter_boite(bm, (x_ext, 0.0, -0.125), (0.08, 0.50, 0.045), biseau=0.0, mat_idx=MAT_ROUILLE, matrice_parent=m_ep)
        ajouter_boite(bm, (x_ext, -0.23, 0.0), (0.08, 0.055, 0.28), biseau=0.0, mat_idx=MAT_ROUILLE, matrice_parent=m_ep)
        ajouter_boite(bm, (x_ext, 0.23, 0.0), (0.08, 0.055, 0.28), biseau=0.0, mat_idx=MAT_ROUILLE, matrice_parent=m_ep)
        # Fond de grille sombre + anneau de boomer + cône central.
        ajouter_boite(bm, (s * 0.23, 0.0, 0.0), (0.06, 0.44, 0.22), biseau=0.0, mat_idx=MAT_GRILLE, matrice_parent=m_ep)
        ajouter_cylindre(
            bm, (s * 0.24, 0.0, 0.0), (s * 0.29, 0.0, 0.0),
            0.11, 0.095, segments=10, mat_idx=MAT_ACIER, matrice_parent=m_ep,
        )
        ajouter_sphere(
            bm, (s * 0.285, 0.0, 0.0), (0.032, 0.06, 0.06),
            u_segs=8, v_segs=4, mat_idx=MAT_SANGLE, matrice_parent=m_ep,
        )
        # 3 lamelles d'acier de protection acoustique devant l'enceinte.
        for z_l in (-0.07, 0.0, 0.07):
            ajouter_boite(
                bm, (s * 0.305, 0.0, z_l), (0.035, 0.43, 0.020),
                rot_deg=(0.0, s * 20.0, 0.0), biseau=0.0, mat_idx=MAT_ACIER, matrice_parent=m_ep,
            )

        # Grille d'ampli frontale secondaire sur la face avant de l'épaulière (très lisible de 3/4).
        ajouter_boite(bm, (0.0, -0.35, 0.0), (0.34, 0.06, 0.22), biseau=0.008, mat_idx=MAT_ROUILLE, matrice_parent=m_ep)
        ajouter_boite(bm, (0.0, -0.37, 0.0), (0.26, 0.04, 0.15), biseau=0.0, mat_idx=MAT_GRILLE, matrice_parent=m_ep)
        for z_f in (-0.035, 0.035):
            ajouter_boite(
                bm, (0.0, -0.39, z_f), (0.27, 0.03, 0.020),
                rot_deg=(-18.0, 0.0, 0.0), biseau=0.0, mat_idx=MAT_ACIER, matrice_parent=m_ep,
            )


def _construire_bras_et_gantelets(bm: bmesh.types.BMesh) -> None:
    """Avant-bras surdimensionnés et gantelets-marteaux pneumatiques prêts à écraser le sol."""
    for s in (-1.0, 1.0):
        # Bras supérieur court et épais (biceps mécanique + manchon blindé + vérin).
        ajouter_cylindre(
            bm, (s * 0.76, -0.05, 1.28), (s * 0.91, -0.10, 0.80),
            0.145, 0.140, segments=8, mat_idx=MAT_SANGLE,
        )
        ajouter_prisme_trapeze(
            bm, (s * 0.88, -0.07, 1.05), (0.24, 0.30), (0.28, 0.32), 0.34,
            rot_deg=(0.0, s * 15.0, 0.0), biseau=0.015, mat_idx=MAT_FONTE,
        )
        # Vérin moteur du biceps (corps rouillé + tige acier).
        ajouter_cylindre(
            bm, (s * 0.89, -0.20, 1.24), (s * 0.96, -0.21, 1.02),
            0.048, 0.048, segments=8, mat_idx=MAT_ROUILLE,
        )
        ajouter_cylindre(
            bm, (s * 0.94, -0.21, 1.06), (s * 1.00, -0.22, 0.83),
            0.030, 0.030, segments=8, mat_idx=MAT_ACIER,
        )

        # Tambour d'articulation de coude surdimensionné.
        ajouter_cylindre(
            bm, (s * 0.77, -0.10, 0.79), (s * 1.05, -0.10, 0.79),
            0.135, 0.135, segments=10, mat_idx=MAT_ACIER,
        )
        ajouter_cylindre(
            bm, (s * 1.04, -0.10, 0.79), (s * 1.08, -0.10, 0.79),
            0.095, 0.080, segments=8, mat_idx=MAT_ROUILLE,
        )

        # Repère local du gantelet-marteau pneumatique : plonge à 24° vers le sol devant le colosse.
        m_gant = _matrice_locale((s * 0.90, -0.45, 0.56), (24.0, 0.0, -s * 8.0))

        # Caisson principal d'avant-bras broyeur (octogone massif en fonte).
        ajouter_octogone(
            bm, (0.0, 0.02, 0.0), (0.37, 0.36), (0.41, 0.40), 0.64,
            chanfrein=0.25, rot_deg=(90.0, 0.0, 0.0), biseau_bords=0.020,
            mat_idx=MAT_FONTE, matrice_parent=m_gant,
        )
        # Bouclier latéral externe rouillé absorbant les chocs + rivets.
        ajouter_prisme_trapeze(
            bm, (s * 0.20, 0.02, 0.03), (0.070, 0.46), (0.060, 0.38), 0.24,
            biseau=0.012, mat_idx=MAT_ROUILLE, matrice_parent=m_gant,
        )
        ajouter_rivets_ligne(
            bm, (s * 0.235, -0.12, 0.09), (s * 0.235, 0.14, 0.09),
            2, (s, 0.0, 0.0), rayon=0.020, hauteur=0.016, mat_idx=MAT_ACIER, matrice_parent=m_gant,
        )

        # Double vérin pneumatique d'écrasement (dorsal + latéral déporté hors du bouclier).
        ajouter_cylindre(
            bm, (0.0, 0.28, 0.21), (0.0, -0.02, 0.21),
            0.056, 0.056, segments=8, mat_idx=MAT_GRILLE, matrice_parent=m_gant,
        )
        ajouter_cylindre(
            bm, (0.0, 0.02, 0.21), (0.0, -0.34, 0.21),
            0.035, 0.035, segments=8, mat_idx=MAT_ACIER, matrice_parent=m_gant,
        )
        ajouter_cylindre(
            bm, (s * 0.235, 0.26, -0.08), (s * 0.235, -0.04, -0.08),
            0.042, 0.042, segments=8, mat_idx=MAT_GRILLE, matrice_parent=m_gant,
        )
        ajouter_cylindre(
            bm, (s * 0.235, 0.0, -0.08), (s * 0.235, -0.35, -0.08),
            0.027, 0.027, segments=8, mat_idx=MAT_ACIER, matrice_parent=m_gant,
        )

        # Jauge de pression pneumatique bleu acier froid protégée sur le poignet.
        ajouter_boite(
            bm, (s * 0.13, -0.14, 0.19), (0.11, 0.15, 0.045),
            biseau=0.0, mat_idx=MAT_ACIER, matrice_parent=m_gant,
        )
        ajouter_boite(
            bm, (s * 0.13, -0.14, 0.215), (0.065, 0.10, 0.022),
            biseau=0.0, mat_idx=MAT_CYAN, matrice_parent=m_gant,
        )

        # Enclume frontale de frappe (tête de marteau-pilon en acier froid).
        ajouter_prisme_trapeze(
            bm, (0.0, -0.36, -0.01), (0.41, 0.17), (0.38, 0.15), 0.34,
            biseau=0.018, mat_idx=MAT_ACIER, matrice_parent=m_gant,
        )
        # Trois nervures-phalanges broyeuses sur la face d'impact frontale.
        for dx_n in (-0.125, 0.0, 0.125):
            ajouter_boite(
                bm, (dx_n, -0.455, -0.02), (0.078, 0.075, 0.26),
                biseau=0.010, mat_idx=MAT_ACIER, matrice_parent=m_gant,
            )
            ajouter_boite(
                bm, (dx_n, -0.435, -0.16), (0.072, 0.09, 0.055),
                biseau=0.0, mat_idx=MAT_FONTE, matrice_parent=m_gant,
            )

        # Pouce-pince blindé interne et bloc de poigne inférieur.
        ajouter_prisme_trapeze(
            bm, (-s * 0.22, -0.28, -0.10), (0.11, 0.18), (0.09, 0.13), 0.16,
            rot_deg=(0.0, 0.0, -s * 18.0), biseau=0.010, mat_idx=MAT_FONTE, matrice_parent=m_gant,
        )
        ajouter_boite(
            bm, (0.0, -0.25, -0.19), (0.30, 0.22, 0.09),
            biseau=0.0, mat_idx=MAT_SANGLE, matrice_parent=m_gant,
        )


def _construire_dos_et_tuyeres(bm: bmesh.types.BMesh) -> None:
    """Module ampli dorsal, bobines lumineuses froides, tuyères sonores évasées et conduits."""
    # Caisson dorsal blindé principal.
    ajouter_octogone(
        bm, (0.0, 0.50, 1.22), (0.86, 0.36), (0.94, 0.42), 0.64,
        chanfrein=0.24, biseau_bords=0.018, mat_idx=MAT_FONTE,
    )
    # Radiateur inférieur rouillé avec grille d'évacuation.
    ajouter_boite(bm, (0.0, 0.55, 0.87), (0.76, 0.26, 0.16), biseau=0.012, mat_idx=MAT_ROUILLE)
    ajouter_boite(bm, (0.0, 0.67, 0.87), (0.58, 0.04, 0.10), biseau=0.0, mat_idx=MAT_GRILLE)
    for z_r in (0.84, 0.87, 0.90):
        ajouter_boite(bm, (0.0, 0.69, z_r), (0.56, 0.025, 0.016), biseau=0.0, mat_idx=MAT_ACIER)

    # Boomer / radiateur circulaire central entre les deux bobines.
    ajouter_cylindre(
        bm, (0.0, 0.66, 1.22), (0.0, 0.74, 1.22),
        0.13, 0.115, segments=10, mat_idx=MAT_ROUILLE,
    )
    ajouter_cylindre(
        bm, (0.0, 0.72, 1.22), (0.0, 0.76, 1.22),
        0.085, 0.085, segments=10, mat_idx=MAT_GRILLE,
    )

    # Sangles de maintien dorsales passant vers les épaules.
    for s in (-1.0, 1.0):
        ajouter_boite(
            bm, (s * 0.36, 0.36, 1.50), (0.11, 0.30, 0.08),
            rot_deg=(-22.0, 0.0, 0.0), biseau=0.0, mat_idx=MAT_SANGLE,
        )

    # Deux bobines de résonance dorsales bleu acier / turquoise cerclées de fonte.
    for s in (-1.0, 1.0):
        bx, by = s * 0.29, 0.73
        # Noyau lumineux froid.
        ajouter_cylindre(
            bm, (bx, by, 1.00), (bx, by, 1.44),
            0.072, 0.072, segments=10, mat_idx=MAT_CYAN,
        )
        # Embouts haut et bas en acier froid.
        ajouter_cylindre(
            bm, (bx, by, 0.95), (bx, by, 1.02),
            0.102, 0.098, segments=8, mat_idx=MAT_ACIER,
        )
        ajouter_cylindre(
            bm, (bx, by, 1.42), (bx, by, 1.49),
            0.098, 0.102, segments=8, mat_idx=MAT_ACIER,
        )
        # 3 anneaux de contention en fonte sombre créant des bandes lumineuses nettes.
        for z_ring in (1.10, 1.22, 1.34):
            ajouter_cylindre(
                bm, (bx, by, z_ring - 0.022), (bx, by, z_ring + 0.022),
                0.094, 0.094, segments=8, mat_idx=MAT_FONTE,
            )

    # Deux tuyères sonores dorsales évasées (culminent exactement à Z = 1,80 m).
    for s in (-1.0, 1.0):
        p_base = (s * 0.33, 0.48, 1.42)
        p_col = (s * 0.39, 0.62, 1.60)
        p_bouche = (s * 0.43, 0.74, 1.735)
        # Fût d'échappement rouillé + collier de renfort en fonte.
        ajouter_cylindre(bm, p_base, p_col, 0.092, 0.086, segments=10, mat_idx=MAT_ROUILLE)
        ajouter_cylindre(
            bm,
            (s * 0.37, 0.57, 1.54),
            (s * 0.40, 0.63, 1.61),
            0.105,
            0.105,
            segments=10,
            mat_idx=MAT_FONTE,
        )
        # Pavillon acoustique évasé creux 100 % manifold.
        ajouter_corne_creuse(
            bm, p_col, p_bouche,
            r0_ext=0.088, r1_ext=0.118, epaisseur=0.024,
            segments=12, mat_ext=MAT_ACIER, mat_int=MAT_GRILLE,
        )

    # Conduits pneumatiques courbes reliant le module ampli dorsal aux gantelets-marteaux.
    for s in (-1.0, 1.0):
        points_tuyau = [
            (s * 0.44, 0.54, 1.18),
            (s * 0.61, 0.49, 1.14),
            (s * 0.76, 0.35, 1.04),
            (s * 0.86, 0.17, 0.93),
            (s * 0.90, -0.04, 0.80),
        ]
        ajouter_tuyau(bm, points_tuyau, rayon=0.046, segments=8, mat_idx=MAT_SANGLE)
        # Colliers métalliques de sertissage sur chaque conduit.
        ajouter_cylindre(
            bm, (s * 0.71, 0.40, 1.07), (s * 0.77, 0.34, 1.03),
            0.058, 0.058, segments=8, mat_idx=MAT_ACIER,
        )
        ajouter_cylindre(
            bm, (s * 0.87, 0.13, 0.91), (s * 0.89, 0.05, 0.85),
            0.058, 0.058, segments=8, mat_idx=MAT_ACIER,
        )


def _deplier_uv_boite(bm: bmesh.types.BMesh) -> None:
    """Projection UV triplanaire déterministe sur chaque face (aucun opérateur UI requis)."""
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x, co.y
            elif ax >= ay and ax >= az:
                u, v = co.y, co.z
            else:
                u, v = co.x, co.z
            loop[uv_layer].uv = (u * 0.45 + 0.5, v * 0.45 + 0.5)


def construire_ennemi_lourd() -> bpy.types.Object:
    """Construit le maillage complet `EnnemiLourd`, ses UVs et ses 6 matières PBR."""
    bm = bmesh.new()
    _construire_jambes(bm)
    _construire_bassin(bm)
    _construire_torse(bm)
    _construire_casque(bm)
    _construire_epaulieres(bm)
    _construire_bras_et_gantelets(bm)
    _construire_dos_et_tuyeres(bm)

    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    _deplier_uv_boite(bm)

    mesh = bpy.data.meshes.new("EnnemiLourdMesh")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    for mat in _construire_materiaux():
        mesh.materials.append(mat)

    obj = bpy.data.objects.new("EnnemiLourd", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


if __name__ == "__main__":
    construire_ennemi_lourd()
