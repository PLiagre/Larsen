"""Génération procédurale Blender 5.2 LTS (`bpy`) de l'ennemi de contact de Larsen.

Identité originale : pillard de mêlée cyber-nordique des clans de la ferraille,
corps compact tendu et penché vers l'avant (charge au corps à corps), casque-masque
anguleux avancé en groin/mâchoire de fer, épaulières crantées étroites, avant-bras
droit prolongé en lame-griffe brutale de contact, ampli-résonateur dorsal compact
et petit tambour-cylindre de peau cabossé sanglé à la taille.

Conventions respectées :
- 1 unité = 1 m, hauteur cible exacte 2,00 m, largeur <= 1,05 m, profondeur ~1,06 m ;
- face avant vers -Y (+Z dans Unity après export FBX), droite du personnage vers -X ;
- pieds posés à plat sur Z = 0, maillage fermé prêt pour UV Smart Project et LODs ;
- matériaux Principled BSDF sombres et froids (et couleurs viewport Workbench assorties),
  strictement hors de la famille du danger ennemi (rouille désaturée S <= 0,20).
"""

from __future__ import annotations

import math

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector


# Indices des matériaux assignés au maillage unifié.
MAT_FER_FORGE = 0
MAT_TOLE_ROUILLEE = 1
MAT_SANGLES_CHARBON = 2
MAT_ACIER_TRANCHANT = 3
MAT_PEAU_TAMBOUR = 4
MAT_OPTIQUE_CYBER = 5


def _creer_materiau(
    nom: str,
    rgb: tuple[float, float, float],
    *,
    metallic: float,
    roughness: float,
    emission_rgb: tuple[float, float, float] | None = None,
    emission_strength: float = 0.0,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF autonome et synchronise son rendu Workbench."""
    mat = bpy.data.materials.new(name=nom)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        nt.nodes.clear()
        sortie = nt.nodes.new("ShaderNodeOutputMaterial")
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        nt.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

    r, g, b = rgb
    bsdf.inputs["Base Color"].default_value = (r, g, b, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.5

    if emission_rgb is not None and emission_strength > 0.0:
        er, eg, eb = emission_rgb
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (er, eg, eb, 1.0)
        elif "Emission" in bsdf.inputs:
            bsdf.inputs["Emission"].default_value = (er, eg, eb, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength

    # Synchronisation Workbench pour l'aperçu 3/4 1024x1024.
    mat.diffuse_color = (r, g, b, 1.0)
    mat.metallic = metallic
    mat.roughness = roughness
    return mat


def _creer_palette() -> list[bpy.types.Material]:
    """Palette PBR sombre et froide, strictement hors de la famille du danger."""
    return [
        # Fer forgé bleu ardoise sombre fidèle à Ennemi.mat (0.20, 0.25, 0.34).
        _creer_materiau(
            "EnnemiContact_FerForge",
            (0.18, 0.23, 0.32),
            metallic=0.65,
            roughness=0.42,
        ),
        # Tôle rouillée très terne et désaturée (S = 0.19 <= 0.25, hors danger).
        _creer_materiau(
            "EnnemiContact_ToleRouillee",
            (0.32, 0.29, 0.26),
            metallic=0.38,
            roughness=0.72,
        ),
        # Sangles, sous-armure et câbles charbon froid.
        _creer_materiau(
            "EnnemiContact_SanglesCharbon",
            (0.12, 0.14, 0.17),
            metallic=0.08,
            roughness=0.82,
        ),
        # Accent métallique froid gris-bleu clair sur le tranchant, les crans et rivets.
        _creer_materiau(
            "EnnemiContact_AcierFroid",
            (0.48, 0.56, 0.64),
            metallic=0.88,
            roughness=0.26,
        ),
        # Peau de tambour et collet nordique givré très neutre (S = 0.10).
        _creer_materiau(
            "EnnemiContact_PeauGivree",
            (0.40, 0.39, 0.36),
            metallic=0.0,
            roughness=0.88,
        ),
        # Optique cyber glacée (teinte cyan ~198 deg, opposée au rouge/orangé du danger).
        _creer_materiau(
            "EnnemiContact_OptiqueCyber",
            (0.24, 0.52, 0.64),
            metallic=0.20,
            roughness=0.20,
            emission_rgb=(0.18, 0.44, 0.55),
            emission_strength=0.60,
        ),
    ]


# ------------------------------------------- primitives bmesh déterministes
def _matrice(centre: tuple[float, float, float], rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0)) -> Matrix:
    rx, ry, rz = (math.radians(a) for a in rot_deg)
    return Matrix.Translation(Vector(centre)) @ Euler((rx, ry, rz), "XYZ").to_matrix().to_4x4()


def _face(bm: bmesh.types.BMesh, sommets: tuple[bmesh.types.BMVert, ...], mat_idx: int, smooth: bool) -> None:
    f = bm.faces.new(sommets)
    f.material_index = mat_idx
    f.smooth = smooth


def _ajouter_loft(
    bm: bmesh.types.BMesh,
    anneaux: list[list[Vector]],
    mat_idx: int,
    *,
    smooth: bool = False,
    fermer_debut: bool = True,
    fermer_fin: bool = True,
) -> None:
    """Relie une suite d'anneaux convexes CCW en un volume fermé sans dépendre d'opérateurs bpy."""
    n = len(anneaux[0])
    verts_anneaux = [[bm.verts.new(p) for p in anneau] for anneau in anneaux]
    for i in range(len(verts_anneaux) - 1):
        r0 = verts_anneaux[i]
        r1 = verts_anneaux[i + 1]
        for j in range(n):
            jn = (j + 1) % n
            _face(bm, (r0[j], r0[jn], r1[jn], r1[j]), mat_idx, smooth)
    if fermer_debut:
        c0 = sum(anneaux[0], Vector((0.0, 0.0, 0.0))) / n
        vc0 = bm.verts.new(c0)
        r0 = verts_anneaux[0]
        for j in range(n):
            jn = (j + 1) % n
            _face(bm, (vc0, r0[jn], r0[j]), mat_idx, False)
    if fermer_fin:
        c1 = sum(anneaux[-1], Vector((0.0, 0.0, 0.0))) / n
        vc1 = bm.verts.new(c1)
        rf = verts_anneaux[-1]
        for j in range(n):
            jn = (j + 1) % n
            _face(bm, (vc1, rf[j], rf[jn]), mat_idx, False)


def _ajouter_boite(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    taille: tuple[float, float, float],
    rot_deg: tuple[float, float, float],
    mat_idx: int,
    *,
    taper_haut: tuple[float, float] = (1.0, 1.0),
    taper_bas: tuple[float, float] = (1.0, 1.0),
    smooth: bool = False,
) -> None:
    """Boîte ou prisme trapézoïdal fermé (12 triangles exacts)."""
    hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
    bx, by = hx * taper_bas[0], hy * taper_bas[1]
    tx, ty = hx * taper_haut[0], hy * taper_haut[1]
    m = _matrice(centre, rot_deg)
    bas_pts = [
        Vector((-bx, -by, -hz)),
        Vector((bx, -by, -hz)),
        Vector((bx, by, -hz)),
        Vector((-bx, by, -hz)),
    ]
    haut_pts = [
        Vector((-tx, -ty, hz)),
        Vector((tx, -ty, hz)),
        Vector((tx, ty, hz)),
        Vector((-tx, ty, hz)),
    ]
    b = [bm.verts.new(m @ p) for p in bas_pts]
    t = [bm.verts.new(m @ p) for p in haut_pts]
    _face(bm, (b[0], b[3], b[2], b[1]), mat_idx, smooth)
    _face(bm, (t[0], t[1], t[2], t[3]), mat_idx, smooth)
    for k in range(4):
        kn = (k + 1) % 4
        _face(bm, (b[k], b[kn], t[kn], t[k]), mat_idx, smooth)


def _ajouter_plaque_chanfreinee(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    taille: tuple[float, float, float],
    rot_deg: tuple[float, float, float],
    mat_idx: int,
    *,
    chanfrein: float = 0.014,
    taper_haut: tuple[float, float] = (1.0, 1.0),
    smooth: bool = False,
) -> None:
    """Plaque d'armure chanfreinée à 8 pans pour accrocher les reflets d'arêtes (64 triangles)."""
    hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
    c = min(chanfrein, hx * 0.35, hy * 0.35, hz * 0.40)
    m = _matrice(centre, rot_deg)

    def _oct(rx: float, ry: float, cut: float, z: float) -> list[Vector]:
        cut_eff = min(cut, rx * 0.45, ry * 0.45)
        pts = [
            Vector((rx - cut_eff, -ry, z)),
            Vector((rx, -ry + cut_eff, z)),
            Vector((rx, ry - cut_eff, z)),
            Vector((rx - cut_eff, ry, z)),
            Vector((-rx + cut_eff, ry, z)),
            Vector((-rx, ry - cut_eff, z)),
            Vector((-rx, -ry + cut_eff, z)),
            Vector((-rx + cut_eff, -ry, z)),
        ]
        return [m @ p for p in pts]

    tx, ty = taper_haut
    anneaux = [
        _oct(max(hx - c, 0.003), max(hy - c, 0.003), c * 0.7, -hz),
        _oct(hx, hy, c, -hz + c),
        _oct(hx * tx, hy * ty, c * min(tx, ty), hz - c),
        _oct(max(hx * tx - c, 0.003), max(hy * ty - c, 0.003), c * 0.7 * min(tx, ty), hz),
    ]
    _ajouter_loft(bm, anneaux, mat_idx, smooth=smooth)


def _ajouter_tube(
    bm: bmesh.types.BMesh,
    points: list[tuple[float, float, float]],
    rayons: list[float] | float,
    segments: int,
    mat_idx: int,
    *,
    smooth: bool = True,
    echelle_ab: list[tuple[float, float]] | tuple[float, float] = (1.0, 1.0),
    fermer_debut: bool = True,
    fermer_fin: bool = True,
) -> None:
    """Tube à transport parallèle (sans torsion) le long d'une polyligne 3D."""
    pts = [Vector(p) for p in points]
    k = len(pts)
    r_list = [float(rayons)] * k if isinstance(rayons, (int, float)) else [float(r) for r in rayons]
    ab_list = [echelle_ab] * k if isinstance(echelle_ab, tuple) else list(echelle_ab)

    tangentes: list[Vector] = []
    for i in range(k):
        if i == 0:
            t = (pts[1] - pts[0]).normalized()
        elif i == k - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t_av = (pts[i] - pts[i - 1]).normalized()
            t_ap = (pts[i + 1] - pts[i]).normalized()
            t = t_av + t_ap
            t = t_av if t.length < 1e-6 else t.normalized()
        tangentes.append(t)

    ref = Vector((0.0, 0.0, 1.0)) if abs(tangentes[0].z) < 0.9 else Vector((1.0, 0.0, 0.0))
    n_vec = ref.cross(tangentes[0]).normalized()
    b_vec = tangentes[0].cross(n_vec).normalized()

    anneaux: list[list[Vector]] = []
    for i in range(k):
        t = tangentes[i]
        if i > 0:
            n_proj = n_vec - t * n_vec.dot(t)
            if n_proj.length < 1e-6:
                ref_alt = Vector((0.0, 0.0, 1.0)) if abs(t.z) < 0.9 else Vector((1.0, 0.0, 0.0))
                n_vec = ref_alt.cross(t).normalized()
            else:
                n_vec = n_proj.normalized()
            b_vec = t.cross(n_vec).normalized()

        r = max(r_list[i], 0.002)
        sa, sb = ab_list[i]
        anneau = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            offset = (math.cos(ang) * r * sa) * n_vec + (math.sin(ang) * r * sb) * b_vec
            anneau.append(pts[i] + offset)
        anneaux.append(anneau)

    _ajouter_loft(bm, anneaux, mat_idx, smooth=smooth, fermer_debut=fermer_debut, fermer_fin=fermer_fin)


def _ajouter_anneau_ferme(
    bm: bmesh.types.BMesh,
    matrice: Matrix,
    r_int: float,
    r_ext: float,
    demi_h: float,
    segments: int,
    mat_idx: int,
    *,
    smooth: bool = False,
) -> None:
    """Cerclage métallique fermé (section rectangulaire, 8*segments triangles)."""
    sections: list[list[bmesh.types.BMVert]] = []
    for i in range(segments):
        ang = 2.0 * math.pi * i / segments
        ca, sa = math.cos(ang), math.sin(ang)
        pts_loc = [
            Vector((r_int * ca, r_int * sa, -demi_h)),
            Vector((r_ext * ca, r_ext * sa, -demi_h)),
            Vector((r_ext * ca, r_ext * sa, demi_h)),
            Vector((r_int * ca, r_int * sa, demi_h)),
        ]
        sections.append([bm.verts.new(matrice @ p) for p in pts_loc])

    for i in range(segments):
        inext = (i + 1) % segments
        s0 = sections[i]
        s1 = sections[inext]
        for k in range(4):
            kn = (k + 1) % 4
            _face(bm, (s0[k], s1[k], s1[kn], s0[kn]), mat_idx, smooth)


def _ajouter_rivet(
    bm: bmesh.types.BMesh,
    pos: tuple[float, float, float],
    normale: tuple[float, float, float],
    rayon: float,
    hauteur: float,
    mat_idx: int,
    *,
    segments: int = 6,
) -> None:
    """Rivet hexagonal fermé ancré dans la plaque (12 triangles pour 6 pans)."""
    n = Vector(normale).normalized()
    p0 = Vector(pos) - n * 0.004
    ref = Vector((0.0, 0.0, 1.0)) if abs(n.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    u = ref.cross(n).normalized()
    v = n.cross(u).normalized()
    base = [
        bm.verts.new(p0 + (math.cos(2.0 * math.pi * i / segments) * rayon) * u
                     + (math.sin(2.0 * math.pi * i / segments) * rayon) * v)
        for i in range(segments)
    ]
    sommet = bm.verts.new(p0 + n * (hauteur + 0.004))
    centre_bas = bm.verts.new(p0)
    for i in range(segments):
        inext = (i + 1) % segments
        _face(bm, (base[i], base[inext], sommet), mat_idx, False)
        _face(bm, (centre_bas, base[inext], base[i]), mat_idx, False)


def _ajouter_section_ellipse(
    bm: bmesh.types.BMesh,
    sections: list[tuple[tuple[float, float, float], float, float, float]],
    segments: int,
    mat_idx: int,
    *,
    smooth: bool = False,
    fermer_debut: bool = True,
    fermer_fin: bool = True,
) -> None:
    """Loft d'ellipses horizontales inclinées autour de X : (centre, rx, ry, pitch_deg)."""
    anneaux: list[list[Vector]] = []
    for centre, rx, ry, pitch_deg in sections:
        m = _matrice(centre, (pitch_deg, 0.0, 0.0))
        anneau = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            anneau.append(m @ Vector((math.cos(ang) * rx, math.sin(ang) * ry, 0.0)))
        anneaux.append(anneau)
    _ajouter_loft(bm, anneaux, mat_idx, smooth=smooth, fermer_debut=fermer_debut, fermer_fin=fermer_fin)


# ------------------------------------------- assemblage anatomique du pillard
def _construire_jambes_et_bottes(bm: bmesh.types.BMesh) -> None:
    """Foulée agressive tendue : pied gauche en appui avant, pied droit propulseur arrière."""
    jambes = [
        # (pied_xy, yaw_deg, cheville, genou, hanche, cote_signe)
        ((0.20, -0.14), 10.0, (0.20, -0.11, 0.14), (0.21, -0.19, 0.52), (0.16, 0.05, 0.95), 1.0),
        ((-0.22, 0.24), -14.0, (-0.22, 0.26, 0.14), (-0.23, 0.07, 0.50), (-0.16, 0.10, 0.95), -1.0),
    ]
    for (fx, fy), yaw, cheville, genou, hanche, signe in jambes:
        # Semelle posée exactement à Z = 0.000 m (rotation uniquement autour de Z).
        _ajouter_boite(bm, (fx, fy - 0.03, 0.028), (0.15, 0.30, 0.056), (0.0, 0.0, yaw), MAT_SANGLES_CHARBON, taper_haut=(0.94, 0.96))
        # Corps de botte charbon.
        _ajouter_boite(bm, (fx, fy - 0.02, 0.095), (0.135, 0.25, 0.09), (0.0, 0.0, yaw), MAT_SANGLES_CHARBON, taper_haut=(0.86, 0.78))
        # Coque de pointe ferrée acier froid (protège la charge).
        rad_y = math.radians(yaw)
        avant_dir = Vector((-math.sin(rad_y), -math.cos(rad_y), 0.0))
        bout = Vector((fx, fy - 0.03, 0.068)) + avant_dir * 0.115
        _ajouter_boite(bm, (bout.x, bout.y, bout.z), (0.13, 0.10, 0.062), (10.0, 0.0, yaw), MAT_ACIER_TRANCHANT, taper_haut=(0.74, 0.65))
        # Éperon arrière de talon en fer forgé.
        talon = Vector((fx, fy - 0.03, 0.068)) - avant_dir * 0.125
        _ajouter_boite(bm, (talon.x, talon.y, talon.z), (0.11, 0.065, 0.075), (-8.0, 0.0, yaw), MAT_FER_FORGE, taper_haut=(0.82, 0.80))

        # Mollet & cuisse en sous-armure sombre.
        _ajouter_tube(
            bm,
            [(cheville[0], cheville[1], 0.10), cheville, genou],
            [0.068, 0.064, 0.082],
            8,
            MAT_SANGLES_CHARBON,
            smooth=True,
        )
        _ajouter_tube(
            bm,
            [genou, ((genou[0] + hanche[0]) * 0.5, (genou[1] + hanche[1]) * 0.5 - 0.02, (genou[2] + hanche[2]) * 0.5), hanche],
            [0.086, 0.108, 0.115],
            8,
            MAT_SANGLES_CHARBON,
            smooth=True,
        )

        # Grève avant en fer forgé (plaque inclinée le long du tibia).
        v_tib = Vector(genou) - Vector(cheville)
        mid_tib = (Vector(cheville) + Vector(genou)) * 0.5 + Vector((0.0, -0.055, 0.01))
        pitch_tib = math.degrees(math.atan2(v_tib.y, v_tib.z))
        _ajouter_plaque_chanfreinee(
            bm,
            (mid_tib.x, mid_tib.y, mid_tib.z),
            (0.125, 0.052, v_tib.length * 0.88),
            (-pitch_tib, 0.0, yaw * 0.6),
            MAT_FER_FORGE,
            chanfrein=0.012,
            taper_haut=(1.12, 1.0),
        )
        # Crête acier sur la grève.
        _ajouter_boite(
            bm,
            (mid_tib.x, mid_tib.y - 0.026, mid_tib.z),
            (0.024, 0.022, v_tib.length * 0.72),
            (-pitch_tib, 0.0, yaw * 0.6),
            MAT_ACIER_TRANCHANT,
            taper_haut=(0.75, 0.70),
        )

        # Genouillère anguleuse en tôle rouillée terne + rivet central.
        _ajouter_plaque_chanfreinee(
            bm,
            (genou[0], genou[1] - 0.082, genou[2] + 0.01),
            (0.135, 0.055, 0.125),
            (6.0, 0.0, yaw * 0.5),
            MAT_TOLE_ROUILLEE,
            chanfrein=0.014,
            taper_haut=(0.86, 0.90),
        )
        _ajouter_rivet(bm, (genou[0], genou[1] - 0.110, genou[2] + 0.01), (0.0, -1.0, 0.2), 0.013, 0.010, MAT_ACIER_TRANCHANT)

        # Plaque latérale de cuisse en fer forgé.
        v_cui = Vector(hanche) - Vector(genou)
        mid_cui = (Vector(genou) + Vector(hanche)) * 0.5 + Vector((signe * 0.075, -0.025, 0.0))
        pitch_cui = math.degrees(math.atan2(v_cui.y, v_cui.z))
        _ajouter_plaque_chanfreinee(
            bm,
            (mid_cui.x, mid_cui.y, mid_cui.z),
            (0.052, 0.145, v_cui.length * 0.72),
            (-pitch_cui, signe * 10.0, 0.0),
            MAT_FER_FORGE,
            chanfrein=0.012,
        )


def _construire_bassin_et_ceinture(bm: bmesh.types.BMesh) -> None:
    """Bassin blindé, ceinturon charbon à boucle acier et tassettes de pillard."""
    _ajouter_section_ellipse(
        bm,
        [
            ((0.0, 0.08, 0.84), 0.17, 0.14, 10.0),
            ((0.0, 0.07, 0.96), 0.22, 0.17, 14.0),
            ((0.0, 0.06, 1.07), 0.20, 0.16, 18.0),
        ],
        10,
        MAT_SANGLES_CHARBON,
        smooth=True,
    )
    # Ceinturon lourd.
    _ajouter_section_ellipse(
        bm,
        [
            ((0.0, 0.065, 0.97), 0.235, 0.185, 15.0),
            ((0.0, 0.055, 1.06), 0.232, 0.182, 16.0),
        ],
        12,
        MAT_SANGLES_CHARBON,
        smooth=False,
    )
    # Boucle anguleuse acier froid au centre avant.
    _ajouter_plaque_chanfreinee(bm, (0.0, -0.125, 0.995), (0.12, 0.048, 0.095), (16.0, 0.0, 0.0), MAT_ACIER_TRANCHANT, chanfrein=0.012)
    _ajouter_boite(bm, (0.0, -0.142, 0.995), (0.055, 0.025, 0.048), (16.0, 0.0, 0.0), MAT_FER_FORGE)

    # Tassette frontale en fer forgé + lèvre inférieure rouillée.
    _ajouter_plaque_chanfreinee(bm, (0.0, -0.11, 0.81), (0.21, 0.052, 0.26), (-6.0, 0.0, 0.0), MAT_FER_FORGE, chanfrein=0.014, taper_haut=(1.08, 1.0))
    _ajouter_boite(bm, (0.0, -0.125, 0.69), (0.17, 0.042, 0.07), (-8.0, 0.0, 0.0), MAT_TOLE_ROUILLEE, taper_bas=(0.78, 0.90))
    _ajouter_rivet(bm, (-0.065, -0.136, 0.87), (0.0, -1.0, 0.10), 0.012, 0.009, MAT_ACIER_TRANCHANT)
    _ajouter_rivet(bm, (0.065, -0.136, 0.87), (0.0, -1.0, 0.10), 0.012, 0.009, MAT_ACIER_TRANCHANT)

    # Plaque arrière de bassin.
    _ajouter_plaque_chanfreinee(bm, (0.0, 0.24, 0.89), (0.24, 0.048, 0.22), (14.0, 0.0, 0.0), MAT_FER_FORGE, chanfrein=0.012, taper_haut=(1.05, 1.0))

    # Plaque de hanche droite (tôle rouillée, équilibre le tambour à gauche).
    _ajouter_plaque_chanfreinee(bm, (-0.255, 0.05, 0.90), (0.048, 0.20, 0.21), (4.0, -18.0, 0.0), MAT_TOLE_ROUILLEE, chanfrein=0.012)
    _ajouter_rivet(bm, (-0.285, 0.01, 0.94), (-1.0, -0.2, 0.2), 0.012, 0.009, MAT_ACIER_TRANCHANT)
    _ajouter_rivet(bm, (-0.285, 0.09, 0.94), (-1.0, 0.2, 0.2), 0.012, 0.009, MAT_ACIER_TRANCHANT)


def _construire_tambour_ceinture(bm: bmesh.types.BMesh) -> None:
    """Petit tambour-cylindre de peau cabossé sanglé sur la hanche gauche (+X)."""
    centre = (0.275, -0.015, 0.94)
    # Incliné vers l'extérieur (+X) et l'avant (-Y) pour bien exposer la peau tendue en vue 3/4.
    m_drum = _matrice(centre, (24.0, 28.0, -14.0))
    segs = 14
    rayon = 0.128
    demi_h = 0.112

    # Fût cylindrique cabossé (tôle rouillée) avec 3 bosses déterministes.
    bosses = [(0.6, 0.02, 0.11), (2.4, -0.03, 0.09), (4.5, 0.01, 0.10)]
    h_fut = demi_h - 0.008
    z_niveaux = [-h_fut, -h_fut * 0.55, 0.0, h_fut * 0.55, h_fut]
    anneaux_fut: list[list[Vector]] = []
    for zn in z_niveaux:
        anneau = []
        facteur_z = 1.0 - 0.04 * (1.0 - (zn / h_fut) ** 2)
        for i in range(segs):
            ang = 2.0 * math.pi * i / segs
            creux = 0.0
            for b_ang, b_z, b_amp in bosses:
                da = math.atan2(math.sin(ang - b_ang), math.cos(ang - b_ang))
                dz = (zn - b_z) / h_fut
                creux += b_amp * math.exp(-(da * da) / 0.22 - (dz * dz) / 0.35)
            r_loc = rayon * facteur_z * (1.0 - creux)
            anneau.append(m_drum @ Vector((math.cos(ang) * r_loc, math.sin(ang) * r_loc, zn)))
        anneaux_fut.append(anneau)
    _ajouter_loft(bm, anneaux_fut, MAT_TOLE_ROUILLEE, smooth=False, fermer_debut=True, fermer_fin=True)

    # Deux cerclages de tension en acier froid dépassant légèrement les peaux.
    for signe_z in (-1.0, 1.0):
        m_cercle = m_drum @ Matrix.Translation(Vector((0.0, 0.0, signe_z * (demi_h - 0.004))))
        _ajouter_anneau_ferme(bm, m_cercle, rayon * 0.93, rayon * 1.08, 0.016, segs, MAT_ACIER_TRANCHANT, smooth=False)

    # Peaux de tambour tendues, saillantes au-dessus du fût et encadrées par les cerclages acier.
    for signe_z in (-1.0, 1.0):
        z_int = signe_z * (h_fut - 0.006)
        z_ext = signe_z * (demi_h + 0.004)
        anneaux_peau = [
            [
                m_drum @ Vector((math.cos(2.0 * math.pi * i / segs) * rayon * 0.95,
                                 math.sin(2.0 * math.pi * i / segs) * rayon * 0.95,
                                 z_int))
                for i in range(segs)
            ],
            [
                m_drum @ Vector((math.cos(2.0 * math.pi * i / segs) * rayon * 0.93,
                                 math.sin(2.0 * math.pi * i / segs) * rayon * 0.93,
                                 z_ext))
                for i in range(segs)
            ],
        ]
        if signe_z < 0:
            anneaux_peau.reverse()
        _ajouter_loft(bm, anneaux_peau, MAT_PEAU_TAMBOUR, smooth=False, fermer_debut=True, fermer_fin=True)

    # Laçage en zigzag autour du fût (7 cordes croisées).
    n_lacets = 7
    r_corde = rayon * 1.05
    for i in range(n_lacets):
        a0 = 2.0 * math.pi * i / n_lacets
        a1 = 2.0 * math.pi * (i + 0.5) / n_lacets
        a2 = 2.0 * math.pi * (i + 1.0) / n_lacets
        p_haut = m_drum @ Vector((math.cos(a0) * r_corde, math.sin(a0) * r_corde, demi_h - 0.012))
        p_bas = m_drum @ Vector((math.cos(a1) * r_corde, math.sin(a1) * r_corde, -demi_h + 0.012))
        p_haut2 = m_drum @ Vector((math.cos(a2) * r_corde, math.sin(a2) * r_corde, demi_h - 0.012))
        _ajouter_tube(bm, [tuple(p_haut), tuple(p_bas), tuple(p_haut2)], 0.007, 4, MAT_SANGLES_CHARBON, smooth=False)

    # Deux sangles robustes arrimant le tambour à la ceinture.
    ancre_haut = m_drum @ Vector((-rayon * 0.88, -0.03, demi_h * 0.72))
    ancre_bas = m_drum @ Vector((-rayon * 0.88, 0.05, -demi_h * 0.40))
    _ajouter_tube(bm, [(0.19, -0.05, 1.03), tuple(ancre_haut)], 0.014, 4, MAT_SANGLES_CHARBON, smooth=False)
    _ajouter_tube(bm, [(0.19, 0.06, 1.01), tuple(ancre_bas)], 0.014, 4, MAT_SANGLES_CHARBON, smooth=False)

    # Petit maillet de guerre glissé à la ceinture devant le tambour.
    _ajouter_tube(bm, [(0.17, -0.17, 0.90), (0.24, -0.16, 1.11)], 0.011, 5, MAT_SANGLES_CHARBON, smooth=False)
    _ajouter_boite(bm, (0.245, -0.16, 1.125), (0.042, 0.042, 0.052), (10.0, -18.0, 0.0), MAT_ACIER_TRANCHANT)


def _construire_torse_et_ampli_dorsal(bm: bmesh.types.BMesh) -> None:
    """Torse penché vers l'avant, cuirasse en V, collet nordique et ampli-résonateur dorsal."""
    # Tronc musculeux penché vers l'avant (-Y).
    _ajouter_section_ellipse(
        bm,
        [
            ((0.0, 0.07, 0.98), 0.19, 0.15, 16.0),
            ((0.0, 0.04, 1.15), 0.21, 0.165, 20.0),
            ((0.0, -0.02, 1.34), 0.27, 0.20, 24.0),
            ((0.0, -0.09, 1.52), 0.32, 0.215, 22.0),
            ((0.0, -0.04, 1.66), 0.25, 0.195, 10.0),
            ((0.0, 0.04, 1.75), 0.15, 0.135, -5.0),
        ],
        12,
        MAT_SANGLES_CHARBON,
        smooth=True,
    )

    # Cuirasse pectorale anguleuse en fer forgé (forme en V qui capte la lumière).
    anneaux_cuirasse: list[list[Vector]] = []
    profil_y = [
        (1.08, 0.04, 0.20, 0.16, -0.18),
        (1.24, -0.01, 0.25, 0.18, -0.21),
        (1.42, -0.06, 0.30, 0.19, -0.22),
        (1.56, -0.09, 0.31, 0.18, -0.21),
        (1.66, -0.05, 0.23, 0.16, -0.15),
    ]
    for z, yc, wx, y_dos, y_avant in profil_y:
        # 8 sommets convexes CCW avec arête centrale prononcée vers -Y.
        pts = [
            Vector((0.0, yc + y_avant, z)),
            Vector((wx * 0.72, yc + y_avant * 0.68, z)),
            Vector((wx, yc - 0.02, z)),
            Vector((wx * 0.78, yc + y_dos * 0.72, z)),
            Vector((0.0, yc + y_dos, z)),
            Vector((-wx * 0.78, yc + y_dos * 0.72, z)),
            Vector((-wx, yc - 0.02, z)),
            Vector((-wx * 0.72, yc + y_avant * 0.68, z)),
        ]
        anneaux_cuirasse.append(pts)
    _ajouter_loft(bm, anneaux_cuirasse, MAT_FER_FORGE, smooth=False)

    # Quille centrale acier saillante sur l'arête de la cuirasse.
    _ajouter_boite(bm, (0.0, -0.270, 1.38), (0.032, 0.038, 0.36), (19.0, 0.0, 0.0), MAT_ACIER_TRANCHANT, taper_haut=(1.2, 0.9), taper_bas=(0.7, 0.8))

    # Plaque pectorale asymétrique en tôle rouillée (côté gauche +X, très lisible en vue 3/4).
    _ajouter_plaque_chanfreinee(bm, (0.145, -0.245, 1.43), (0.175, 0.044, 0.185), (18.0, 0.0, -18.0), MAT_TOLE_ROUILLEE, chanfrein=0.012)
    for rx, rz in ((0.10, 1.48), (0.195, 1.47), (0.11, 1.37), (0.185, 1.37)):
        _ajouter_rivet(bm, (rx, -0.268, rz), (0.31, -0.92, 0.24), 0.011, 0.009, MAT_ACIER_TRANCHANT)

    # Sangles croisées en X épousant la cuirasse + fermoir central acier.
    _ajouter_tube(
        bm,
        [(-0.18, -0.24, 1.56), (-0.09, -0.282, 1.44), (0.0, -0.285, 1.34), (0.10, -0.235, 1.21), (0.17, -0.135, 1.04)],
        0.018,
        4,
        MAT_SANGLES_CHARBON,
        smooth=False,
        echelle_ab=(1.7, 0.55),
    )
    _ajouter_tube(
        bm,
        [(0.18, -0.24, 1.56), (0.09, -0.282, 1.44), (0.0, -0.285, 1.34), (-0.10, -0.235, 1.21), (-0.17, -0.135, 1.04)],
        0.018,
        4,
        MAT_SANGLES_CHARBON,
        smooth=False,
        echelle_ab=(1.7, 0.55),
    )
    _ajouter_boite(bm, (0.0, -0.292, 1.34), (0.072, 0.036, 0.072), (19.0, 0.0, 0.0), MAT_ACIER_TRANCHANT)

    # Collet de fourrure/peau givrée stylisée autour du cou et de la bosse dorsale.
    touffes = [
        (-0.20, -0.09, 1.65, (14.0, -22.0, 18.0)),
        (-0.11, -0.02, 1.71, (8.0, -14.0, 10.0)),
        (0.0, 0.04, 1.74, (-6.0, 0.0, 0.0)),
        (0.11, -0.02, 1.71, (8.0, 14.0, -10.0)),
        (0.20, -0.07, 1.65, (14.0, 22.0, -18.0)),
    ]
    for tx, ty, tz, trot in touffes:
        _ajouter_boite(bm, (tx, ty, tz), (0.115, 0.105, 0.095), trot, MAT_PEAU_TAMBOUR, taper_haut=(0.76, 0.72))

    # Ampli-résonateur dorsal compact épousant le dos penché vers l'avant (+18 deg sur X).
    _ajouter_plaque_chanfreinee(bm, (0.0, 0.195, 1.48), (0.28, 0.16, 0.35), (18.0, 0.0, 0.0), MAT_TOLE_ROUILLEE, chanfrein=0.018, taper_haut=(0.88, 0.85))
    # Cadre latéral en fer forgé.
    for sx in (-1.0, 1.0):
        _ajouter_boite(bm, (sx * 0.145, 0.198, 1.485), (0.045, 0.17, 0.33), (18.0, 0.0, 0.0), MAT_FER_FORGE, taper_haut=(0.90, 0.86))
    # Grille de résonateur arrière (3 lames sombres) + barre optique cyan glacée.
    for k in range(3):
        _ajouter_boite(bm, (0.0, 0.305 - k * 0.017, 1.38 + k * 0.052), (0.18, 0.025, 0.024), (18.0, 0.0, 0.0), MAT_SANGLES_CHARBON)
    _ajouter_boite(bm, (0.0, 0.242, 1.57), (0.17, 0.032, 0.032), (18.0, 0.0, 0.0), MAT_OPTIQUE_CYBER)

    # Doubles ailerons résonateurs dressés en crête dorsale jusqu'à Z = 2.000 m.
    for sx in (-1.0, 1.0):
        base_f = Vector((sx * 0.11, 0.18, 1.65))
        mil_f = Vector((sx * 0.14, 0.27, 1.85))
        som_f = Vector((sx * 0.16, 0.34, 1.995))
        _ajouter_tube(bm, [tuple(base_f), tuple(mil_f)], [0.034, 0.024], 6, MAT_FER_FORGE, smooth=False, echelle_ab=(0.75, 1.25))
        _ajouter_tube(bm, [tuple(mil_f - Vector((0.0, 0.005, 0.01))), tuple(som_f)], [0.024, 0.007], 6, MAT_ACIER_TRANCHANT, smooth=False, echelle_ab=(0.65, 1.30))

    # Câbles d'alimentation reliant l'ampli dorsal au casque et au gantelet-lame droit.
    _ajouter_tube(
        bm,
        [(0.06, 0.18, 1.66), (0.07, 0.06, 1.76), (0.03, -0.10, 1.72)],
        0.015,
        6,
        MAT_SANGLES_CHARBON,
        smooth=True,
    )
    _ajouter_tube(
        bm,
        [(-0.13, 0.19, 1.56), (-0.29, 0.15, 1.52), (-0.40, 0.08, 1.35), (-0.42, -0.12, 1.20)],
        0.017,
        6,
        MAT_SANGLES_CHARBON,
        smooth=True,
    )


def _construire_casque_groin(bm: bmesh.types.BMesh) -> None:
    """Casque-masque anguleux avancé en groin/mâchoire de fer (mufle directionnel vers -Y)."""
    # Cou + gorgerin blindé.
    _ajouter_tube(bm, [(0.0, -0.12, 1.54), (0.0, -0.22, 1.68)], [0.095, 0.085], 8, MAT_SANGLES_CHARBON, smooth=True)
    m_gorg = _matrice((0.0, -0.15, 1.58), (22.0, 0.0, 0.0))
    _ajouter_anneau_ferme(bm, m_gorg, 0.085, 0.135, 0.036, 10, MAT_FER_FORGE, smooth=False)

    # Repère local du casque (avancé vers -Y et incliné en charge de +12 deg).
    m_tete = _matrice((0.0, -0.24, 1.72), (12.0, 0.0, 0.0))

    # Dôme nordique facetté en fer forgé.
    niveaux_crane = [
        (-0.07, 0.125, 0.145, 0.01),
        (0.01, 0.148, 0.168, -0.01),
        (0.09, 0.140, 0.162, -0.02),
        (0.16, 0.100, 0.125, -0.01),
        (0.20, 0.045, 0.070, 0.00),
    ]
    anneaux_crane: list[list[Vector]] = []
    for zl, rx, ry, y_off in niveaux_crane:
        anneau = []
        for i in range(10):
            ang = 2.0 * math.pi * i / 10
            # Légère pointe vers l'avant (-Y) pour un profil agressif.
            sy = math.sin(ang)
            etirement_avant = 1.15 if sy < 0.0 else 0.92
            anneau.append(m_tete @ Vector((math.cos(ang) * rx, sy * ry * etirement_avant + y_off, zl)))
        anneaux_crane.append(anneau)
    _ajouter_loft(bm, anneaux_crane, MAT_FER_FORGE, smooth=False)

    # Crête centrale en acier froid balayant le sommet du casque jusqu'au front.
    p_crete = [
        m_tete @ Vector((0.0, 0.15, 0.12)),
        m_tete @ Vector((0.0, 0.04, 0.235)),
        m_tete @ Vector((0.0, -0.10, 0.23)),
        m_tete @ Vector((0.0, -0.20, 0.12)),
    ]
    _ajouter_tube(bm, [tuple(p) for p in p_crete], [0.018, 0.026, 0.022, 0.014], 4, MAT_ACIER_TRANCHANT, smooth=False, echelle_ab=(0.55, 1.45))

    # Visière frontale en V surplombant les yeux.
    for sx in (-1.0, 1.0):
        c_front = m_tete @ Vector((sx * 0.068, -0.165, 0.055))
        _ajouter_boite(bm, tuple(c_front), (0.125, 0.095, 0.045), (18.0, sx * -14.0, sx * -20.0), MAT_FER_FORGE, taper_haut=(0.90, 0.82))
        # Fente optique cyber glacée encastrée sous le sourcil de fer.
        c_oeil = m_tete @ Vector((sx * 0.055, -0.158, 0.020))
        _ajouter_boite(bm, tuple(c_oeil), (0.078, 0.032, 0.020), (14.0, sx * -12.0, sx * -22.0), MAT_OPTIQUE_CYBER)

    # Groin / museau de fer avancé vers -Y (signature silhouette « mufle devant »).
    anneaux_groin: list[list[Vector]] = []
    # Sections le long de -Y (du visage vers la pointe du groin).
    groin_defs = [
        (-0.11, 0.115, 0.068, -0.015),
        (-0.17, 0.098, 0.056, -0.025),
        (-0.23, 0.072, 0.044, -0.036),
        (-0.26, 0.048, 0.030, -0.042),
    ]
    for yl, wx, hz, zc in groin_defs:
        # 6 sommets convexes autour de l'axe -Y (CCW vu de -Y).
        pts_loc = [
            Vector((0.0, yl, zc + hz)),
            Vector((-wx * 0.85, yl, zc + hz * 0.45)),
            Vector((-wx, yl, zc - hz * 0.55)),
            Vector((0.0, yl, zc - hz)),
            Vector((wx, yl, zc - hz * 0.55)),
            Vector((wx * 0.85, yl, zc + hz * 0.45)),
        ]
        anneaux_groin.append([m_tete @ p for p in pts_loc])
    _ajouter_loft(bm, anneaux_groin, MAT_FER_FORGE, smooth=False)

    # Mâchoire inférieure anguleuse en tôle rouillée + 3 barres-crocs acier.
    c_mach = m_tete @ Vector((0.0, -0.175, -0.088))
    _ajouter_plaque_chanfreinee(bm, tuple(c_mach), (0.145, 0.145, 0.068), (18.0, 0.0, 0.0), MAT_TOLE_ROUILLEE, chanfrein=0.012, taper_haut=(1.08, 1.05))
    for gx in (-0.042, 0.0, 0.042):
        c_croc = m_tete @ Vector((gx, -0.235, -0.070))
        _ajouter_boite(bm, tuple(c_croc), (0.015, 0.026, 0.078), (22.0, 0.0, 0.0), MAT_ACIER_TRANCHANT, taper_haut=(0.70, 0.75))

    # Plaques de joues blindées + ailettes temporales balayées vers l'arrière.
    for sx in (-1.0, 1.0):
        c_joue = m_tete @ Vector((sx * 0.125, -0.10, -0.055))
        _ajouter_boite(bm, tuple(c_joue), (0.042, 0.155, 0.105), (14.0, sx * 12.0, sx * -16.0), MAT_FER_FORGE, taper_haut=(0.85, 0.90))
        p_riv = m_tete @ Vector((sx * 0.148, -0.11, -0.045))
        _ajouter_rivet(bm, tuple(p_riv), (sx, -0.3, 0.1), 0.010, 0.008, MAT_ACIER_TRANCHANT)
        # Ailette temporale compacte (largeur contenue).
        p0_a = m_tete @ Vector((sx * 0.135, -0.01, 0.04))
        p1_a = m_tete @ Vector((sx * 0.195, 0.11, 0.125))
        _ajouter_tube(bm, [tuple(p0_a), tuple(p1_a)], [0.026, 0.008], 4, MAT_FER_FORGE, smooth=False, echelle_ab=(0.55, 1.35))


def _construire_epaulieres_crantees(bm: bmesh.types.BMesh) -> None:
    """Épaulières crantées étroites (largeur totale <= 1,02 m)."""
    configs = [
        # (centre, signe_x, yaw_deg, est_gauche)
        ((0.335, -0.035, 1.565), 1.0, -8.0, True),
        ((-0.335, -0.115, 1.555), -1.0, 12.0, False),
    ]
    for centre, sx, yaw, est_gauche in configs:
        m_ep = _matrice(centre, (12.0, sx * 24.0, yaw))
        # Coque arquée principale en fer forgé (étroite le long de X).
        anneaux_coque: list[list[Vector]] = []
        y_pts = [-0.145, -0.075, 0.0, 0.075, 0.145]
        for yl in y_pts:
            t = abs(yl) / 0.145
            ep_h = 0.055 * (1.0 - 0.30 * t)
            w_ext = 0.135 * (1.0 - 0.18 * t)
            w_int = 0.075 * (1.0 - 0.15 * t)
            z_bas = -0.075 + 0.025 * t
            pts = [
                Vector((-sx * w_int, yl, 0.045)),
                Vector((sx * 0.02, yl, 0.072 - 0.015 * t)),
                Vector((sx * w_ext, yl, z_bas + ep_h)),
                Vector((sx * (w_ext + 0.015), yl, z_bas)),
                Vector((sx * (w_ext - 0.035), yl, z_bas - 0.012)),
                Vector((-sx * (w_int - 0.02), yl, 0.012)),
            ]
            # Assure un ordre homogène CCW quelle que soit la symétrie sx.
            if sx < 0:
                pts.reverse()
            anneaux_coque.append([m_ep @ p for p in pts])
        _ajouter_loft(bm, anneaux_coque, MAT_FER_FORGE, smooth=False)

        # Deuxième lame basse superposée (en tôle rouillée à gauche pour asymétrie de ferraille).
        mat_lame = MAT_TOLE_ROUILLEE if est_gauche else MAT_FER_FORGE
        c_lame = m_ep @ Vector((sx * 0.115, 0.0, -0.095))
        _ajouter_plaque_chanfreinee(bm, tuple(c_lame), (0.048, 0.21, 0.095), (10.0, sx * 18.0, yaw), mat_lame, chanfrein=0.010, taper_haut=(0.90, 0.92))

        # Trois crans anguleux acérés sur la crête de l'épaulière (signature « crantées »).
        for yc in (-0.088, 0.0, 0.088):
            p_base = m_ep @ Vector((sx * 0.075, yc, 0.048))
            p_tip = m_ep @ Vector((sx * 0.145, yc * 1.05, 0.112))
            _ajouter_tube(bm, [tuple(p_base), tuple(p_tip)], [0.026, 0.008], 4, MAT_ACIER_TRANCHANT, smooth=False, echelle_ab=(0.70, 1.35))

        # Rivets latéraux acier froid.
        for yr in (-0.065, 0.065):
            p_riv = m_ep @ Vector((sx * 0.135, yr, -0.015))
            _ajouter_rivet(bm, tuple(p_riv), (sx, 0.0, 0.2), 0.010, 0.008, MAT_ACIER_TRANCHANT)


def _construire_bras_gauche(bm: bmesh.types.BMesh) -> None:
    """Bras gauche en garde compacte avec brassard blindé et poing à pointes."""
    epaule = (0.30, -0.04, 1.50)
    coude = (0.40, 0.09, 1.24)
    poignet = (0.36, -0.14, 1.12)
    poing = (0.34, -0.22, 1.10)

    # Bras et avant-bras sous-armure.
    _ajouter_tube(bm, [epaule, (0.36, 0.03, 1.36), coude], [0.082, 0.074, 0.068], 8, MAT_SANGLES_CHARBON, smooth=True)
    _ajouter_tube(bm, [coude, (0.38, -0.03, 1.18), poignet], [0.068, 0.065, 0.056], 8, MAT_SANGLES_CHARBON, smooth=True)

    # Bandeau de biceps en fer forgé.
    _ajouter_tube(bm, [(0.34, 0.01, 1.40), (0.37, 0.05, 1.32)], [0.082, 0.080], 8, MAT_FER_FORGE, smooth=False)

    # Coudière anguleuse en tôle rouillée.
    _ajouter_plaque_chanfreinee(bm, (0.425, 0.135, 1.235), (0.095, 0.085, 0.105), (-22.0, 18.0, -14.0), MAT_TOLE_ROUILLEE, chanfrein=0.012)

    # Brassard renforcé en fer forgé + arête rouillée.
    _ajouter_plaque_chanfreinee(bm, (0.415, -0.04, 1.175), (0.068, 0.21, 0.115), (-24.0, 14.0, -10.0), MAT_FER_FORGE, chanfrein=0.012, taper_haut=(0.90, 0.92))
    _ajouter_boite(bm, (0.448, -0.04, 1.18), (0.022, 0.16, 0.052), (-24.0, 14.0, -10.0), MAT_TOLE_ROUILLEE)

    # Poing fermé blindé + 3 pointes de phalanges acier froid.
    _ajouter_plaque_chanfreinee(bm, poing, (0.095, 0.115, 0.095), (-18.0, 10.0, -12.0), MAT_FER_FORGE, chanfrein=0.014)
    for kz in (-0.028, 0.0, 0.028):
        _ajouter_boite(bm, (poing[0] + 0.022, poing[1] - 0.062, poing[2] + kz), (0.018, 0.036, 0.018), (0.0, 0.0, -12.0), MAT_ACIER_TRANCHANT, taper_haut=(0.55, 0.55))


def _construire_bras_droit_lame_griffe(bm: bmesh.types.BMesh) -> None:
    """Avant-bras droit prolongé en lame-griffe brutale cyber-forgée pointée vers -Y."""
    epaule = (-0.30, -0.12, 1.50)
    coude = (-0.39, 0.04, 1.25)
    poignet = (-0.36, -0.27, 1.14)

    # Haut du bras + anneau de biceps + coudière.
    _ajouter_tube(bm, [epaule, (-0.35, -0.04, 1.37), coude], [0.086, 0.078, 0.072], 8, MAT_SANGLES_CHARBON, smooth=True)
    _ajouter_tube(bm, [(-0.335, -0.06, 1.41), (-0.365, -0.01, 1.33)], [0.088, 0.084], 8, MAT_FER_FORGE, smooth=False)
    _ajouter_plaque_chanfreinee(bm, (-0.42, 0.09, 1.245), (0.10, 0.09, 0.11), (-24.0, -18.0, 14.0), MAT_TOLE_ROUILLEE, chanfrein=0.012)

    # Gantelet cyber-forgé massif enveloppant l'avant-bras droit.
    _ajouter_tube(
        bm,
        [coude, (-0.385, -0.07, 1.20), (-0.37, -0.19, 1.16), poignet],
        [0.082, 0.096, 0.102, 0.088],
        8,
        MAT_FER_FORGE,
        smooth=False,
        echelle_ab=(0.92, 1.12),
    )
    # Plaque de renfort externe rouillée + 3 rivets + diode cyber cyan.
    _ajouter_plaque_chanfreinee(bm, (-0.445, -0.14, 1.18), (0.046, 0.23, 0.12), (-18.0, -8.0, 8.0), MAT_TOLE_ROUILLEE, chanfrein=0.010)
    for ry, rz in ((-0.07, 1.21), (-0.15, 1.185), (-0.22, 1.16)):
        _ajouter_rivet(bm, (-0.470, ry, rz), (-1.0, -0.1, 0.15), 0.011, 0.009, MAT_ACIER_TRANCHANT)
    _ajouter_boite(bm, (-0.44, -0.17, 1.245), (0.032, 0.075, 0.022), (-18.0, -10.0, 8.0), MAT_OPTIQUE_CYBER)

    # Vérin hydraulique externe en acier froid reliant le coude au collier de lame.
    _ajouter_tube(bm, [(-0.44, 0.01, 1.29), (-0.43, -0.25, 1.20)], 0.016, 6, MAT_ACIER_TRANCHANT, smooth=False)
    _ajouter_boite(bm, (-0.44, 0.01, 1.29), (0.042, 0.045, 0.042), (-18.0, 0.0, 8.0), MAT_FER_FORGE)
    _ajouter_boite(bm, (-0.425, -0.25, 1.20), (0.046, 0.052, 0.046), (-18.0, 0.0, 8.0), MAT_FER_FORGE)

    # Collier de fixation lourd à la base de la lame.
    _ajouter_plaque_chanfreinee(bm, (-0.36, -0.27, 1.135), (0.14, 0.095, 0.16), (-16.0, -6.0, 8.0), MAT_FER_FORGE, chanfrein=0.012)

    # Lame-griffe principale : dos épais en fer forgé + tranchant biseauté en acier froid clair.
    # Prolongement direct vers -Y jusqu'à Y = -0.66 m (lisible de face, de côté et d'en haut).
    sections_dos = [
        # (x_centre, y, z_haut, z_bas_dos, demi_ep_haut, demi_ep_bas)
        (-0.355, -0.26, 1.225, 1.105, 0.022, 0.024),
        (-0.345, -0.36, 1.220, 1.095, 0.021, 0.022),
        (-0.332, -0.47, 1.205, 1.080, 0.018, 0.019),
        (-0.318, -0.57, 1.175, 1.068, 0.014, 0.014),
        (-0.305, -0.64, 1.120, 1.060, 0.008, 0.008),
    ]
    anneaux_dos: list[list[Vector]] = []
    for xc, y, zh, zb, eh, eb in sections_dos:
        # Section hexagonale convexe CCW autour de -Y.
        anneaux_dos.append([
            Vector((xc, y, zh)),
            Vector((xc - eh, y, zh - 0.014)),
            Vector((xc - eb, y, zb)),
            Vector((xc, y, zb - 0.006)),
            Vector((xc + eb, y, zb)),
            Vector((xc + eh, y, zh - 0.014)),
        ])
    _ajouter_loft(bm, anneaux_dos, MAT_FER_FORGE, smooth=False)

    # Biseau tranchant acier froid clair (soudé sous et devant le dos de la lame, pointe crochue à -0.66 m).
    sections_tranchant = [
        # (x_centre, y, z_jonction, z_fil, demi_ep_jonction, demi_ep_fil)
        (-0.355, -0.26, 1.115, 1.045, 0.022, 0.004),
        (-0.345, -0.36, 1.105, 1.028, 0.020, 0.004),
        (-0.332, -0.47, 1.090, 1.020, 0.017, 0.004),
        (-0.318, -0.57, 1.078, 1.026, 0.013, 0.003),
        (-0.302, -0.66, 1.095, 1.055, 0.007, 0.003),
    ]
    anneaux_tranchant: list[list[Vector]] = []
    for xc, y, zj, zf, ej, ef in sections_tranchant:
        anneaux_tranchant.append([
            Vector((xc - ej, y, zj)),
            Vector((xc - ef, y, zf)),
            Vector((xc + ef, y, zf)),
            Vector((xc + ej, y, zj)),
        ])
    _ajouter_loft(bm, anneaux_tranchant, MAT_ACIER_TRANCHANT, smooth=False)

    # Deux crans dorsaux acérés sur le dos de la lame (silhouette « lame-griffe brutale »).
    _ajouter_tube(bm, [(-0.348, -0.34, 1.21), (-0.346, -0.31, 1.275)], [0.020, 0.006], 4, MAT_ACIER_TRANCHANT, smooth=False, echelle_ab=(0.55, 1.35))
    _ajouter_tube(bm, [(-0.334, -0.46, 1.195), (-0.332, -0.43, 1.255)], [0.018, 0.006], 4, MAT_ACIER_TRANCHANT, smooth=False, echelle_ab=(0.55, 1.35))

    # Griffe inférieure secondaire crochue sous le gantelet.
    _ajouter_tube(
        bm,
        [(-0.36, -0.25, 1.05), (-0.35, -0.37, 1.015), (-0.335, -0.46, 0.985)],
        [0.024, 0.018, 0.012],
        6,
        MAT_FER_FORGE,
        smooth=False,
        echelle_ab=(0.65, 1.20),
    )
    _ajouter_tube(
        bm,
        [(-0.335, -0.45, 0.988), (-0.322, -0.535, 0.955)],
        [0.013, 0.004],
        6,
        MAT_ACIER_TRANCHANT,
        smooth=False,
        echelle_ab=(0.60, 1.25),
    )


def construire_ennemi_contact() -> bpy.types.Object:
    """Assemble le maillage unifié multi-matériaux de l'ennemi de contact."""
    scene = bpy.context.scene
    materiaux = _creer_palette()

    bm = bmesh.new()
    _construire_jambes_et_bottes(bm)
    _construire_bassin_et_ceinture(bm)
    _construire_tambour_ceinture(bm)
    _construire_torse_et_ampli_dorsal(bm)
    _construire_casque_groin(bm)
    _construire_epaulieres_crantees(bm)
    _construire_bras_gauche(bm)
    _construire_bras_droit_lame_griffe(bm)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new("EnnemiContactMesh")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    for mat in materiaux:
        mesh.materials.append(mat)

    obj = bpy.data.objects.new("EnnemiContact", mesh)
    scene.collection.objects.link(obj)

    # Améliore la lecture des arêtes dans l'aperçu Workbench sans jamais bloquer le pipeline.
    try:
        scene.display.shading.color_type = "MATERIAL"
        scene.display.shading.show_cavity = True
    except Exception:
        pass

    return obj


if __name__ == "__main__":
    construire_ennemi_contact()
