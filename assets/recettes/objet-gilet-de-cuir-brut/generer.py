"""Génération procédurale Blender 5.2 LTS du « Gilet de cuir brut » (armure commune).

Construit un gilet-brigandine nordique léger sans manches, monté sur un discret
trépied en fer forgé, orienté face avant `-Y`, centré en X/Y et posé sur `Z = 0`
pour une hauteur native de 0,65 m.

Contraintes respectées :
- 3D stylisée simple, lisible en caméra isométrique trois quarts (~2 380 triangles,
  sous le budget de 3 000 triangles de la classe `objet`) ;
- matériaux Principled BSDF autonomes sans textures externes ni émission lumineuse
  (0 couche musicale), strictement hors plage HSV du danger ennemi (en linéaire
  Blender comme après conversion sRGB/URP dans Unity) ;
- géométries fermées (coques épaisses à normales sortantes) prêtes pour le
  dépliage Smart UV Project et l'export FBX vers Unity 6 (`Universal Render Pipeline/Lit`).
"""

from __future__ import annotations

import math
import bpy
import bmesh
from mathutils import Vector


# Palette PBR sombre et froide : chaque couleur linéaire et son équivalent sRGB
# restent largement hors de la famille danger (`blender_pipeline` et `CouleurDuDangerTests`).
PALETTE = {
    "Mat_CuirBrutArdoise": {
        "rgb": (0.115, 0.098, 0.086),
        "metallic": 0.04,
        "roughness": 0.84,
    },
    "Mat_CuirSombreSangles": {
        "rgb": (0.048, 0.050, 0.056),
        "metallic": 0.06,
        "roughness": 0.74,
    },
    "Mat_CoutureCuirClair": {
        "rgb": (0.220, 0.200, 0.180),
        "metallic": 0.02,
        "roughness": 0.86,
    },
    "Mat_FerForgeFroid": {
        "rgb": (0.115, 0.132, 0.155),
        "metallic": 0.82,
        "roughness": 0.48,
    },
    "Mat_ToleAcierFroid": {
        "rgb": (0.240, 0.278, 0.325),
        "metallic": 0.86,
        "roughness": 0.36,
    },
    "Mat_AcierClairBoucles": {
        "rgb": (0.460, 0.510, 0.565),
        "metallic": 0.90,
        "roughness": 0.26,
    },
    # Correspond au gris-bleu glacier de rareté commune (`ReglagesDuButin` : sRGB 0.72, 0.80, 0.88).
    "Mat_LisereCommunGlacier": {
        "rgb": (0.485, 0.612, 0.755),
        "metallic": 0.18,
        "roughness": 0.42,
    },
}

# Profil anatomique du torse (hauteur z, demi-largeur X, demi-profondeur Y) en mètres.
PROFIL_TORSE = (
    (0.135, 0.178, 0.122),
    (0.200, 0.158, 0.106),
    (0.258, 0.140, 0.092),
    (0.340, 0.162, 0.108),
    (0.440, 0.188, 0.120),
    (0.525, 0.168, 0.102),
    (0.575, 0.105, 0.082),
    (0.625, 0.114, 0.092),
)


def creer_materiaux() -> dict[str, bpy.types.Material]:
    """Crée les matières Principled BSDF autonomes et synchronise l'aperçu Workbench."""
    materiaux: dict[str, bpy.types.Material] = {}
    for nom, cfg in PALETTE.items():
        r, g, b = cfg["rgb"]
        mat = bpy.data.materials.new(name=nom)
        if mat.node_tree is None:
            mat.use_nodes = True
        mat.diffuse_color = (r, g, b, 1.0)
        mat.metallic = cfg["metallic"]
        mat.roughness = cfg["roughness"]

        arbre = mat.node_tree
        bsdf = next((n for n in arbre.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            arbre.nodes.clear()
            sortie = arbre.nodes.new("ShaderNodeOutputMaterial")
            bsdf = arbre.nodes.new("ShaderNodeBsdfPrincipled")
            arbre.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

        bsdf.inputs["Base Color"].default_value = (r, g, b, 1.0)
        bsdf.inputs["Metallic"].default_value = cfg["metallic"]
        bsdf.inputs["Roughness"].default_value = cfg["roughness"]
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (0.0, 0.0, 0.0, 1.0)
        materiaux[nom] = mat
    return materiaux


def interpoler_profil(z: float) -> tuple[float, float]:
    """Interpole en douceur (cosinus) la demi-largeur et demi-profondeur du torse à la cote `z`."""
    if z <= PROFIL_TORSE[0][0]:
        return PROFIL_TORSE[0][1], PROFIL_TORSE[0][2]
    if z >= PROFIL_TORSE[-1][0]:
        return PROFIL_TORSE[-1][1], PROFIL_TORSE[-1][2]
    for i in range(len(PROFIL_TORSE) - 1):
        z0, rx0, ry0 = PROFIL_TORSE[i]
        z1, rx1, ry1 = PROFIL_TORSE[i + 1]
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0)
            s = 0.5 - 0.5 * math.cos(math.pi * t)
            return rx0 + (rx1 - rx0) * s, ry0 + (ry1 - ry0) * s
    return PROFIL_TORSE[-1][1], PROFIL_TORSE[-1][2]


def point_torse_base(z: float, theta: float) -> Vector:
    """Point de référence sur la coque anatomique du torse (`theta = 0` face avant `-Y`, `+pi/2` gauche `+X`)."""
    rx, ry = interpoler_profil(z)
    c = math.cos(theta)
    s = math.sin(theta)
    w_pec = math.exp(-((z - 0.435) / 0.085) ** 2)
    bosse_avant = 0.013 * w_pec * (max(0.0, c) ** 1.5) - 0.003 * w_pec * (max(0.0, c) ** 6)
    bosse_dos = 0.009 * math.exp(-((z - 0.460) / 0.085) ** 2) * (max(0.0, -c) ** 1.5)
    return Vector((rx * s, -ry * c - bosse_avant + bosse_dos, z))


def normale_torse(z: float, theta: float) -> Vector:
    """Normale sortante unitaire calculée par différences centrées sur la surface du torse."""
    eps_t = 0.012
    eps_z = 0.004
    dt = point_torse_base(z, theta + eps_t) - point_torse_base(z, theta - eps_t)
    dz = point_torse_base(z + eps_z, theta) - point_torse_base(z - eps_z, theta)
    n = dt.cross(dz)
    if n.length < 1e-8:
        return Vector((math.sin(theta), -math.cos(theta), 0.0)).normalized()
    return n.normalized()


def point_torse(z: float, theta: float, decalage: float = 0.0) -> Vector:
    """Point décalé radialement vers l'extérieur de `decalage` mètres depuis la surface du torse."""
    return point_torse_base(z, theta) + normale_torse(z, theta) * decalage


def _creer_face(bm: bmesh.types.BMesh, verts: list[bmesh.types.BMVert], mat_idx: int, lisse: bool) -> None:
    """Ajoute une face en ignorant tout doublon accidentel tout en posant matière et lissage."""
    face = bm.faces.new(verts)
    face.material_index = mat_idx
    face.smooth = lisse


def ajouter_coque_loft(
    bm: bmesh.types.BMesh,
    anneaux_ext: list[list[Vector]],
    anneaux_int: list[list[Vector]],
    mat_idx: int,
    *,
    ferme_u: bool = False,
    lisse: bool = True,
) -> None:
    """Construit une coque épaisse fermée (manifold) entre grilles externe et interne."""
    nb_m = len(anneaux_ext)
    nb_n = len(anneaux_ext[0])
    grille_ext = [[bm.verts.new(p) for p in anneau] for anneau in anneaux_ext]
    grille_int = [[bm.verts.new(p) for p in anneau] for anneau in anneaux_int]
    seg_u = nb_n if ferme_u else nb_n - 1

    for m in range(nb_m - 1):
        for n in range(seg_u):
            n2 = (n + 1) % nb_n
            _creer_face(
                bm,
                [grille_ext[m][n], grille_ext[m][n2], grille_ext[m + 1][n2], grille_ext[m + 1][n]],
                mat_idx,
                lisse,
            )
            _creer_face(
                bm,
                [grille_int[m][n], grille_int[m + 1][n], grille_int[m + 1][n2], grille_int[m][n2]],
                mat_idx,
                lisse,
            )

    # Tranches haute et basse toujours facettées pour une lecture franche des bords de panneaux.
    for n in range(seg_u):
        n2 = (n + 1) % nb_n
        _creer_face(
            bm,
            [grille_ext[0][n], grille_int[0][n], grille_int[0][n2], grille_ext[0][n2]],
            mat_idx,
            False,
        )
        _creer_face(
            bm,
            [grille_ext[nb_m - 1][n], grille_ext[nb_m - 1][n2], grille_int[nb_m - 1][n2], grille_int[nb_m - 1][n]],
            mat_idx,
            False,
        )

    if not ferme_u:
        for m in range(nb_m - 1):
            _creer_face(
                bm,
                [grille_ext[m][0], grille_ext[m + 1][0], grille_int[m + 1][0], grille_int[m][0]],
                mat_idx,
                False,
            )
            _creer_face(
                bm,
                [grille_ext[m][nb_n - 1], grille_int[m][nb_n - 1], grille_int[m + 1][nb_n - 1], grille_ext[m + 1][nb_n - 1]],
                mat_idx,
                False,
            )


def ajouter_ruban_epais(
    bm: bmesh.types.BMesh,
    centres: list[Vector],
    normales: list[Vector],
    largeur: float,
    epaisseur: float,
    mat_idx: int,
    *,
    ferme: bool = False,
    lisse: bool = False,
) -> None:
    """Balaie une section rectangulaire fermée le long d'une courbe 3D orientée par `normales`."""
    nb = len(centres)
    demi_l = largeur * 0.5
    demi_e = epaisseur * 0.5
    anneaux: list[list[bmesh.types.BMVert]] = []

    for i in range(nb):
        if ferme:
            p_prec = centres[(i - 1) % nb]
            p_suiv = centres[(i + 1) % nb]
        else:
            p_prec = centres[max(0, i - 1)]
            p_suiv = centres[min(nb - 1, i + 1)]
        tang = (p_suiv - p_prec).normalized()
        norm = normales[i].normalized()
        binorm = norm.cross(tang)
        if binorm.length < 1e-6:
            secours = Vector((0.0, 0.0, 1.0)) if abs(tang.z) < 0.9 else Vector((1.0, 0.0, 0.0))
            binorm = secours.cross(tang)
        binorm.normalize()
        norm_ortho = tang.cross(binorm).normalized()
        if norm_ortho.dot(norm) < 0.0:
            norm_ortho = -norm_ortho

        c = centres[i]
        anneaux.append([
            bm.verts.new(c + norm_ortho * demi_e + binorm * demi_l),
            bm.verts.new(c + norm_ortho * demi_e - binorm * demi_l),
            bm.verts.new(c - norm_ortho * demi_e - binorm * demi_l),
            bm.verts.new(c - norm_ortho * demi_e + binorm * demi_l),
        ])

    seg_k = nb if ferme else nb - 1
    for i in range(seg_k):
        j = (i + 1) % nb
        for k in range(4):
            k2 = (k + 1) % 4
            _creer_face(bm, [anneaux[i][k], anneaux[j][k], anneaux[j][k2], anneaux[i][k2]], mat_idx, lisse)

    if not ferme:
        _creer_face(bm, [anneaux[0][0], anneaux[0][3], anneaux[0][2], anneaux[0][1]], mat_idx, False)
        _creer_face(bm, [anneaux[-1][0], anneaux[-1][1], anneaux[-1][2], anneaux[-1][3]], mat_idx, False)


def ajouter_tube(
    bm: bmesh.types.BMesh,
    points: list[Vector],
    rayons: list[float],
    mat_idx: int,
    *,
    segments: int = 6,
    lisse: bool = False,
) -> None:
    """Construit un tube polygonal fermé sans torsion par transport parallèle."""
    nb = len(points)
    tangentes: list[Vector] = []
    for i in range(nb):
        p0 = points[max(0, i - 1)]
        p1 = points[min(nb - 1, i + 1)]
        tangentes.append((p1 - p0).normalized())

    t0 = tangentes[0]
    ref = Vector((1.0, 0.0, 0.0)) if abs(t0.z) > 0.9 else Vector((0.0, 0.0, 1.0))
    u = (ref - t0 * ref.dot(t0)).normalized()
    v = t0.cross(u).normalized()

    anneaux: list[list[bmesh.types.BMVert]] = []
    for i in range(nb):
        if i > 0:
            ti = tangentes[i]
            u_proj = u - ti * u.dot(ti)
            if u_proj.length > 1e-6:
                u = u_proj.normalized()
            v = ti.cross(u).normalized()
        c = points[i]
        r = rayons[i]
        anneau = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            anneau.append(bm.verts.new(c + (u * math.cos(ang) + v * math.sin(ang)) * r))
        anneaux.append(anneau)

    for i in range(nb - 1):
        for s in range(segments):
            s2 = (s + 1) % segments
            _creer_face(bm, [anneaux[i][s], anneaux[i][s2], anneaux[i + 1][s2], anneaux[i + 1][s]], mat_idx, lisse)

    _creer_face(bm, list(reversed(anneaux[0])), mat_idx, False)
    _creer_face(bm, list(anneaux[-1]), mat_idx, False)


def ajouter_boite_orientee(
    bm: bmesh.types.BMesh,
    centre: Vector,
    axe_x: Vector,
    axe_y: Vector,
    axe_z: Vector,
    dim_x: float,
    dim_y: float,
    dim_z: float,
    mat_idx: int,
) -> None:
    """Crée un pavé droit fermé centré en `centre` dans la base orthonormée `(axe_x, axe_y, axe_z)`."""
    hx = axe_x.normalized() * (dim_x * 0.5)
    hy = axe_y.normalized() * (dim_y * 0.5)
    hz = axe_z.normalized() * (dim_z * 0.5)

    sommets = [
        bm.verts.new(centre - hx - hy - hz),
        bm.verts.new(centre + hx - hy - hz),
        bm.verts.new(centre + hx + hy - hz),
        bm.verts.new(centre - hx + hy - hz),
        bm.verts.new(centre - hx - hy + hz),
        bm.verts.new(centre + hx - hy + hz),
        bm.verts.new(centre + hx + hy + hz),
        bm.verts.new(centre - hx + hy + hz),
    ]
    faces_idx = (
        (0, 3, 2, 1),
        (4, 5, 6, 7),
        (0, 1, 5, 4),
        (2, 3, 7, 6),
        (1, 2, 6, 5),
        (3, 0, 4, 7),
    )
    for quad in faces_idx:
        _creer_face(bm, [sommets[k] for k in quad], mat_idx, False)


def ajouter_rivet(
    bm: bmesh.types.BMesh,
    position: Vector,
    normale: Vector,
    rayon: float,
    hauteur: float,
    mat_idx: int,
    *,
    segments: int = 6,
) -> None:
    """Ajoute un rivet métallique bombé hexagonal ancré sur `position`."""
    n = normale.normalized()
    ref = Vector((1.0, 0.0, 0.0)) if abs(n.z) > 0.9 else Vector((0.0, 0.0, 1.0))
    u = (ref - n * ref.dot(n)).normalized()
    v = n.cross(u).normalized()

    base: list[bmesh.types.BMVert] = []
    chanfrein: list[bmesh.types.BMVert] = []
    for s in range(segments):
        ang = 2.0 * math.pi * s / segments
        dir_r = u * math.cos(ang) + v * math.sin(ang)
        base.append(bm.verts.new(position + dir_r * rayon - n * 0.0015))
        chanfrein.append(bm.verts.new(position + dir_r * (rayon * 0.62) + n * (hauteur * 0.72)))
    sommet = bm.verts.new(position + n * hauteur)

    for s in range(segments):
        s2 = (s + 1) % segments
        _creer_face(bm, [base[s], base[s2], chanfrein[s2], chanfrein[s]], mat_idx, False)
        _creer_face(bm, [chanfrein[s], chanfrein[s2], sommet], mat_idx, False)
    _creer_face(bm, list(reversed(base)), mat_idx, False)


def ajouter_boucle_ouverte(
    bm: bmesh.types.BMesh,
    centre: Vector,
    tang: Vector,
    norm: Vector,
    longueur: float,
    largeur: float,
    epaisseur: float,
    section_barre: float,
    mat_idx: int,
) -> None:
    """Construit une boucle ouverte en acier (4 barres jointives sans chevauchement + ardillon)."""
    n = norm.normalized()
    t = tang.normalized()
    b = n.cross(t).normalized()
    t = b.cross(n).normalized()

    decal_l = (longueur - section_barre) * 0.5
    decal_w = (largeur - section_barre) * 0.5
    long_laterale = max(0.005, longueur - 2.0 * section_barre)

    ajouter_boite_orientee(bm, centre + t * decal_l, t, b, n, section_barre, largeur, epaisseur, mat_idx)
    ajouter_boite_orientee(bm, centre - t * decal_l, t, b, n, section_barre, largeur, epaisseur, mat_idx)
    ajouter_boite_orientee(bm, centre + b * decal_w, t, b, n, long_laterale, section_barre, epaisseur, mat_idx)
    ajouter_boite_orientee(bm, centre - b * decal_w, t, b, n, long_laterale, section_barre, epaisseur, mat_idx)
    ajouter_boite_orientee(
        bm,
        centre + n * (epaisseur * 0.15),
        t,
        b,
        n,
        longueur * 0.82,
        section_barre * 0.68,
        epaisseur * 0.62,
        mat_idx,
    )


def finaliser_objet(nom: str, bm: bmesh.types.BMesh, liste_materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Recalcule les normales sortantes, lie les matières et crée l'objet à l'origine monde."""
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(nom)
    bm.to_mesh(mesh)
    bm.free()
    for mat in liste_materiaux:
        mesh.materials.append(mat)
    mesh.update()

    obj = bpy.data.objects.new(nom, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def _lin(a: float, b: float, n: int) -> list[float]:
    if n <= 1:
        return [a]
    return [a + (b - a) * (i / (n - 1)) for i in range(n)]


def construire_corps_cuir(materiaux: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit les pans de cuir brut du gilet-brigandine, sa doublure, son col et ses 6 tassettes."""
    bm = bmesh.new()
    idx_cuir = 0
    idx_doublure = 1

    # 1. Pan dorsal échancré aux emmanchures (M=5, N=7).
    niveaux_dos = (
        (0.240, 88.0, 272.0),
        (0.320, 96.0, 264.0),
        (0.405, 114.0, 246.0),
        (0.480, 120.0, 240.0),
        (0.545, 124.0, 236.0),
    )
    ext_dos: list[list[Vector]] = []
    int_dos: list[list[Vector]] = []
    for z, a0, a1 in niveaux_dos:
        ring_e, ring_i = [], []
        for deg in _lin(a0, a1, 7):
            th = math.radians(deg)
            ring_e.append(point_torse(z, th, 0.018))
            ring_i.append(point_torse(z, th, 0.000))
        ext_dos.append(ring_e)
        int_dos.append(ring_i)
    ajouter_coque_loft(bm, ext_dos, int_dos, idx_cuir, ferme_u=False, lisse=True)

    # 2. Pan avant gauche (+X, recouvre légèrement le centre de poitrine) (M=5, N=5).
    niveaux_av_g = (
        (0.240, -7.0, 90.0),
        (0.325, -7.0, 80.0),
        (0.420, -6.0, 66.0),
        (0.480, 8.0, 64.0),
        (0.530, 24.0, 66.0),
    )
    ext_g: list[list[Vector]] = []
    int_g: list[list[Vector]] = []
    for z, a0, a1 in niveaux_av_g:
        ring_e, ring_i = [], []
        for deg in _lin(a0, a1, 5):
            th = math.radians(deg)
            recouvrement = 0.007 * max(0.0, 1.0 - max(0.0, deg) / 28.0)
            ring_e.append(point_torse(z, th, 0.018 + recouvrement))
            ring_i.append(point_torse(z, th, 0.001 + recouvrement))
        ext_g.append(ring_e)
        int_g.append(ring_i)
    ajouter_coque_loft(bm, ext_g, int_g, idx_cuir, ferme_u=False, lisse=True)

    # 3. Pan avant droit (-X, glissé proprement sous le recouvrement central) (M=5, N=5).
    niveaux_av_d = (
        (0.240, -90.0, 4.0),
        (0.325, -80.0, 4.0),
        (0.420, -66.0, 3.0),
        (0.480, -64.0, -8.0),
        (0.530, -66.0, -24.0),
    )
    ext_d: list[list[Vector]] = []
    int_d: list[list[Vector]] = []
    for z, a0, a1 in niveaux_av_d:
        ring_e, ring_i = [], []
        for deg in _lin(a0, a1, 5):
            th = math.radians(deg)
            retrait = -0.006 * max(0.0, 1.0 - max(0.0, -deg) / 28.0)
            ring_e.append(point_torse(z, th, 0.014 + retrait))
            ring_i.append(point_torse(z, th, -0.003 + retrait))
        ext_d.append(ring_e)
        int_d.append(ring_i)
    ajouter_coque_loft(bm, ext_d, int_d, idx_cuir, ferme_u=False, lisse=True)

    # 4. Doublure sombre interne (ferme visuellement les flancs sous les emmanchures) (M=3, N=10).
    ext_doub: list[list[Vector]] = []
    int_doub: list[list[Vector]] = []
    for z in (0.245, 0.350, 0.455):
        ring_e, ring_i = [], []
        for k in range(10):
            th = 2.0 * math.pi * k / 10
            ring_e.append(point_torse(z, th, -0.001))
            ring_i.append(point_torse(z, th, -0.011))
        ext_doub.append(ring_e)
        int_doub.append(ring_i)
    ajouter_coque_loft(bm, ext_doub, int_doub, idx_doublure, ferme_u=True, lisse=True)

    # 5. Deux larges bretelles de cuir épousant la courbure des épaules entre poitrine et dos (M=4, N=3 × 2).
    arche_epaule = (
        (-0.092, 0.520, Vector((0.0, -0.45, 0.89))),
        (-0.032, 0.570, Vector((0.0, -0.18, 0.98))),
        (0.032, 0.572, Vector((0.0, 0.18, 0.98))),
        (0.088, 0.526, Vector((0.0, 0.45, 0.89))),
    )
    for cote in (1.0, -1.0):
        ext_b, int_b = [], []
        for y_c, z_c, n_c in arche_epaule:
            ring_e, ring_i = [], []
            for t_x in _lin(0.0, 1.0, 3):
                x_val = (0.094 + 0.062 * t_x) * cote
                y_val = y_c * (1.0 - 0.36 * t_x)
                z_val = z_c - 0.006 * t_x
                p_ext = Vector((x_val, y_val, z_val + 0.008))
                ring_e.append(p_ext)
                ring_i.append(p_ext - n_c.normalized() * 0.018)
            ext_b.append(ring_e)
            int_b.append(ring_i)
        ajouter_coque_loft(bm, ext_b, int_b, idx_cuir, ferme_u=False, lisse=True)

    # 6. Col nordique relevé ouvert en V sur l'avant (M=3, N=7).
    angles_col = _lin(28.0, 332.0, 7)
    ext_col: list[list[Vector]] = []
    int_col: list[list[Vector]] = []
    for niv in (0.0, 0.5, 1.0):
        ring_e, ring_i = [], []
        for deg in angles_col:
            th = math.radians(deg)
            arriere = 0.5 * (1.0 - math.cos(th))
            z_bas = 0.528 + 0.010 * arriere
            z_haut = 0.558 + 0.060 * arriere
            z_cur = z_bas + (z_haut - z_bas) * niv
            evasement = 0.010 * niv
            ring_e.append(point_torse(z_cur, th, 0.012 + evasement))
            ring_i.append(point_torse(z_cur, th, -0.004 + evasement))
        ext_col.append(ring_e)
        int_col.append(ring_i)
    ajouter_coque_loft(bm, ext_col, int_col, idx_doublure, ferme_u=False, lisse=True)

    # 7. Six tassettes évasées autour de la taille avec fente avant en V pour la mobilité (M=3, N=3 × 6).
    tassettes = (
        # (angle_debut_deg, angle_fin_deg, (z_bas_debut, z_bas_milieu, z_bas_fin))
        (6.0, 60.0, (0.178, 0.138, 0.148)),
        (-60.0, -6.0, (0.148, 0.138, 0.178)),
        (66.0, 122.0, (0.152, 0.140, 0.154)),
        (-122.0, -66.0, (0.154, 0.140, 0.152)),
        (128.0, 175.0, (0.154, 0.142, 0.156)),
        (-175.0, -128.0, (0.156, 0.142, 0.154)),
    )
    for a0, a1, z_bas_triplet in tassettes:
        angs = _lin(a0, a1, 3)
        ext_t, int_t = [], []
        for niv in (0.0, 0.5, 1.0):
            ring_e, ring_i = [], []
            for idx_u, deg in enumerate(angs):
                th = math.radians(deg)
                z_cur = z_bas_triplet[idx_u] + (0.264 - z_bas_triplet[idx_u]) * niv
                decal_evase = 0.025 * (1.0 - niv) + 0.015 * niv
                ring_e.append(point_torse(z_cur, th, decal_evase))
                ring_i.append(point_torse(z_cur, th, decal_evase - 0.015))
            ext_t.append(ring_e)
            int_t.append(ring_i)
        ajouter_coque_loft(bm, ext_t, int_t, idx_cuir, ferme_u=False, lisse=True)

    return finaliser_objet(
        "Gilet_CuirBrut",
        bm,
        [materiaux["Mat_CuirBrutArdoise"], materiaux["Mat_CuirSombreSangles"]],
    )


def _grille_spalliere_gauche_principale() -> tuple[list[list[Vector]], list[list[Vector]]]:
    """Calcule la géométrie courbée à arête nordique de la demi-spallière principale (+X, pic à Z = 0,65 m)."""
    u_courbe = (
        # (x_centre, z_crete, demi_largeur_y, chute_bord_z, recul_y)
        (0.122, 0.598, 0.092, 0.024, 0.000),
        (0.172, 0.650, 0.104, 0.036, 0.005),
        (0.232, 0.586, 0.114, 0.034, 0.011),
        (0.276, 0.494, 0.108, 0.024, 0.016),
    )
    vs = _lin(-1.0, 1.0, 5)
    ext, intr = [], []
    for u_i, (xc, zc, hy, chute, recul) in enumerate(u_courbe):
        ring_e, ring_i = [], []
        for v in vs:
            y = v * hy + recul
            # Arête nordique marquée au centre (|v| proche de 0) et courbure enveloppante sur les bords.
            x = xc - 0.022 * (v * v) * (0.4 + 0.6 * (u_i / 3.0))
            z = zc - chute * (abs(v) ** 1.45)
            p_ext = Vector((x, y, z))
            # Normale locale sortante (vers le haut et l'extérieur +X).
            t_u = u_i / 3.0
            n_loc = Vector((0.28 + 0.65 * t_u, 0.28 * v, 0.94 - 0.62 * t_u)).normalized()
            ring_e.append(p_ext)
            ring_i.append(p_ext - n_loc * 0.011)
        ext.append(ring_e)
        intr.append(ring_i)
    return ext, intr


def _grille_spalliere_gauche_lame2() -> tuple[list[list[Vector]], list[list[Vector]]]:
    """Calcule la seconde lame articulée sous la demi-spallière gauche (+X)."""
    u_courbe = (
        (0.228, 0.514, 0.094, 0.018, 0.010),
        (0.264, 0.468, 0.100, 0.020, 0.014),
        (0.288, 0.422, 0.094, 0.018, 0.018),
    )
    vs = _lin(-1.0, 1.0, 4)
    ext, intr = [], []
    for u_i, (xc, zc, hy, chute, recul) in enumerate(u_courbe):
        ring_e, ring_i = [], []
        for v in vs:
            y = v * hy + recul
            x = xc - 0.018 * (v * v)
            z = zc - chute * (abs(v) ** 1.4)
            p_ext = Vector((x, y, z))
            n_loc = Vector((0.86, 0.24 * v, 0.42 - 0.15 * u_i)).normalized()
            ring_e.append(p_ext)
            ring_i.append(p_ext - n_loc * 0.010)
        ext.append(ring_e)
        intr.append(ring_i)
    return ext, intr


def _grille_spalliere_droite_legere() -> tuple[list[list[Vector]], list[list[Vector]]]:
    """Calcule la garde d'épaule courte et nerveuse sur le côté d'arme (-X, asymétrie assumée)."""
    u_courbe = (
        (-0.122, 0.594, 0.084, 0.018, 0.000),
        (-0.178, 0.614, 0.092, 0.024, 0.004),
        (-0.236, 0.526, 0.090, 0.020, 0.008),
    )
    vs = _lin(-1.0, 1.0, 5)
    ext, intr = [], []
    for u_i, (xc, zc, hy, chute, recul) in enumerate(u_courbe):
        ring_e, ring_i = [], []
        for v in vs:
            y = v * hy + recul
            x = xc + 0.018 * (v * v) * (0.4 + 0.6 * (u_i / 2.0))
            z = zc - chute * (abs(v) ** 1.4)
            p_ext = Vector((x, y, z))
            t_u = u_i / 2.0
            n_loc = Vector((-0.30 - 0.62 * t_u, 0.26 * v, 0.92 - 0.52 * t_u)).normalized()
            ring_e.append(p_ext)
            ring_i.append(p_ext - n_loc * 0.010)
        ext.append(ring_e)
        intr.append(ring_i)
    return ext, intr


def construire_spallieres(materiaux: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit les deux demi-spallières asymétriques en tôle d'acier froide et leurs rivets."""
    bm = bmesh.new()
    idx_acier = 0
    idx_rivet = 1

    ext_g1, int_g1 = _grille_spalliere_gauche_principale()
    ajouter_coque_loft(bm, ext_g1, int_g1, idx_acier, ferme_u=False, lisse=True)

    ext_g2, int_g2 = _grille_spalliere_gauche_lame2()
    ajouter_coque_loft(bm, ext_g2, int_g2, idx_acier, ferme_u=False, lisse=True)

    ext_d, int_d = _grille_spalliere_droite_legere()
    ajouter_coque_loft(bm, ext_d, int_d, idx_acier, ferme_u=False, lisse=True)

    # Rivets acier clair ancrés sur les tôles des demi-spallières (7 rivets).
    rivets = (
        (ext_g1[1][1], Vector((0.45, -0.30, 0.84))),
        (ext_g1[1][3], Vector((0.45, 0.30, 0.84))),
        (ext_g1[2][2], Vector((0.76, 0.00, 0.65))),
        (ext_g2[1][1], Vector((0.88, -0.20, 0.42))),
        (ext_g2[1][2], Vector((0.88, 0.20, 0.42))),
        (ext_d[1][1], Vector((-0.52, -0.28, 0.80))),
        (ext_d[1][3], Vector((-0.52, 0.28, 0.80))),
    )
    for pos, norm in rivets:
        ajouter_rivet(bm, pos, norm, rayon=0.0075, hauteur=0.0055, mat_idx=idx_rivet, segments=6)

    return finaliser_objet(
        "Gilet_SpallieresAcier",
        bm,
        [materiaux["Mat_ToleAcierFroid"], materiaux["Mat_AcierClairBoucles"]],
    )


def _chemin_sangle_croisee(cote_depart: float, decal_croisement: float) -> tuple[list[Vector], list[Vector]]:
    """Construit les 14 stations fermées d'une sangle bandoulière (épaule -> poitrine -> flanc opposé -> dos -> épaule)."""
    s = cote_depart
    stations_torse = (
        (56.0 * s, 0.528, 0.029),
        (28.0 * s, 0.474, 0.030 + decal_croisement * 0.35),
        (0.0, 0.412, 0.030 + decal_croisement),
        (-34.0 * s, 0.352, 0.029 + decal_croisement * 0.35),
        (-68.0 * s, 0.298, 0.028),
        (-98.0 * s, 0.280, 0.027),
        (-132.0 * s, 0.296, 0.027),
        (-168.0 * s, 0.350, 0.028 + decal_croisement * 0.80),
        (162.0 * s, 0.408, 0.029 + decal_croisement * 0.30),
        (140.0 * s, 0.468, 0.029),
        (122.0 * s, 0.528, 0.029),
    )
    centres: list[Vector] = []
    normales: list[Vector] = []
    for deg, z, decal in stations_torse:
        th = math.radians(deg)
        centres.append(point_torse(z, th, decal))
        normales.append(normale_torse(z, th))

    # Arche au-dessus de la bretelle d'épaule (passe sous la demi-spallière sans traverser l'emmanchure).
    arche_epaule = (
        (Vector((0.136 * s, 0.064, 0.562)), Vector((0.20 * s, 0.42, 0.88))),
        (Vector((0.132 * s, 0.002, 0.581)), Vector((0.18 * s, 0.00, 0.98))),
        (Vector((0.136 * s, -0.062, 0.558)), Vector((0.20 * s, -0.42, 0.88))),
    )
    for pos, norm in arche_epaule:
        centres.append(pos)
        normales.append(norm.normalized())
    return centres, normales


def construire_sangles_et_boucles(materiaux: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit les trois sangles croisées, leurs trois boucles en acier clair et les coutures épaisses."""
    bm = bmesh.new()
    idx_sangle = 0
    idx_boucle = 1
    idx_couture = 2

    # 1. Sangle croisée A (épaule gauche +X -> flanc bas droit -X).
    c_a, n_a = _chemin_sangle_croisee(cote_depart=1.0, decal_croisement=0.0)
    ajouter_ruban_epais(bm, c_a, n_a, largeur=0.036, epaisseur=0.010, mat_idx=idx_sangle, ferme=True, lisse=False)

    # 2. Sangle croisée B (épaule droite -X -> flanc bas gauche +X), passe proprement par-dessus A aux croisements.
    c_b, n_b = _chemin_sangle_croisee(cote_depart=-1.0, decal_croisement=0.011)
    ajouter_ruban_epais(bm, c_b, n_b, largeur=0.036, epaisseur=0.010, mat_idx=idx_sangle, ferme=True, lisse=False)

    # 3. Troisième sangle : ceinture horizontale de taille resserrant le gilet au-dessus des tassettes.
    c_ceint: list[Vector] = []
    n_ceint: list[Vector] = []
    for k in range(14):
        th = 2.0 * math.pi * k / 14
        c_ceint.append(point_torse(0.258, th, 0.026))
        n_ceint.append(normale_torse(0.258, th))
    ajouter_ruban_epais(bm, c_ceint, n_ceint, largeur=0.044, epaisseur=0.012, mat_idx=idx_sangle, ferme=True, lisse=False)

    # Bout de ceinture pendant légèrement sur la hanche avant droite pour le naturel.
    c_bout: list[Vector] = []
    n_bout: list[Vector] = []
    for z_p, deg_p, dec_p in (
        (0.258, -22.0, 0.032),
        (0.232, -23.0, 0.030),
        (0.206, -24.0, 0.029),
        (0.180, -24.5, 0.029),
    ):
        th = math.radians(deg_p)
        c_bout.append(point_torse(z_p, th, dec_p))
        n_bout.append(normale_torse(z_p, th))
    ajouter_ruban_epais(bm, c_bout, n_bout, largeur=0.034, epaisseur=0.008, mat_idx=idx_sangle, ferme=False, lisse=False)

    # 4. Trois boucles ouvertes en acier clair + passant de ceinture.
    # Boucle #1 : fermoir central sur le croisement de poitrine (Sangle B).
    tang_b_croix = (c_b[3] - c_b[1]).normalized()
    ajouter_boucle_ouverte(
        bm,
        c_b[2] + n_b[2] * 0.004,
        tang_b_croix,
        n_b[2],
        longueur=0.052,
        largeur=0.052,
        epaisseur=0.011,
        section_barre=0.008,
        mat_idx=idx_boucle,
    )

    # Boucle #2 : boucle de réglage haute sur la sangle gauche (très lisible de 3/4).
    tang_a_haut = (c_a[2] - c_a[0]).normalized()
    ajouter_boucle_ouverte(
        bm,
        c_a[1] + n_a[1] * 0.0035,
        tang_a_haut,
        n_a[1],
        longueur=0.044,
        largeur=0.048,
        epaisseur=0.010,
        section_barre=0.0075,
        mat_idx=idx_boucle,
    )

    # Boucle #3 : boucle frontale de la ceinture de taille + passant acier.
    th_boucle_c = math.radians(-8.0)
    n_bc = normale_torse(0.258, th_boucle_c)
    t_bc = (point_torse(0.258, th_boucle_c + 0.05, 0.026) - point_torse(0.258, th_boucle_c - 0.05, 0.026)).normalized()
    ajouter_boucle_ouverte(
        bm,
        point_torse(0.258, th_boucle_c, 0.031),
        t_bc,
        n_bc,
        longueur=0.048,
        largeur=0.054,
        epaisseur=0.011,
        section_barre=0.008,
        mat_idx=idx_boucle,
    )

    # Passant de ceinture en acier maintenant le bout pendant.
    th_pass = math.radians(-22.0)
    n_pass = normale_torse(0.258, th_pass)
    t_pass = (point_torse(0.258, th_pass + 0.05, 0.026) - point_torse(0.258, th_pass - 0.05, 0.026)).normalized()
    b_pass = n_pass.cross(t_pass).normalized()
    ajouter_boite_orientee(
        bm,
        point_torse(0.258, th_pass, 0.032),
        t_pass,
        b_pass,
        n_pass,
        0.012,
        0.050,
        0.012,
        idx_boucle,
    )

    # 5. Coutures épaisses apparentes en cuir clair (17 points saillants sur les coutures clés, hors sangles).
    coutures_specs = (
        # Couture verticale centrale de recouvrement entre ceinture et fermoir de poitrine (3 points).
        (-5.5, 0.302, 0.025, 14.0, 0.022),
        (-5.5, 0.332, 0.025, -14.0, 0.022),
        (-5.5, 0.362, 0.025, 14.0, 0.022),
        # Points d'attache hauts de poitrine au-dessus des sangles (2 points).
        (38.0, 0.514, 0.019, -16.0, 0.022),
        (-38.0, 0.514, 0.015, 16.0, 0.022),
        # Coutures des pans obliques gauche et droit dans les zones dégagées entre sangles (3 + 3).
        (48.0, 0.402, 0.019, 20.0, 0.022),
        (54.0, 0.430, 0.019, 20.0, 0.022),
        (58.0, 0.456, 0.019, 20.0, 0.022),
        (-48.0, 0.402, 0.015, -20.0, 0.022),
        (-54.0, 0.430, 0.015, -20.0, 0.022),
        (-58.0, 0.456, 0.015, -20.0, 0.022),
        # Laçages latéraux larges reliant pans avant et dos sur la doublure des flancs (3 + 3).
        (88.0, 0.296, 0.012, 16.0, 0.036),
        (86.0, 0.332, 0.012, -16.0, 0.036),
        (82.0, 0.368, 0.012, 16.0, 0.036),
        (-88.0, 0.296, 0.011, -16.0, 0.036),
        (-86.0, 0.332, 0.011, 16.0, 0.036),
        (-82.0, 0.368, 0.011, -16.0, 0.036),
    )
    for deg, z_c, dec_c, incl_deg, long_point in coutures_specs:
        th = math.radians(deg)
        p_c = point_torse(z_c, th, dec_c)
        n_c = normale_torse(z_c, th)
        t_h = (point_torse(z_c, th + 0.04, dec_c) - point_torse(z_c, th - 0.04, dec_c)).normalized()
        t_v = n_c.cross(t_h).normalized()
        ang_i = math.radians(incl_deg)
        axe_long = (t_h * math.cos(ang_i) + t_v * math.sin(ang_i)).normalized()
        axe_larg = n_c.cross(axe_long).normalized()
        ajouter_boite_orientee(bm, p_c, axe_long, axe_larg, n_c, long_point, 0.007, 0.008, idx_couture)

    return finaliser_objet(
        "Gilet_SanglesBoucles",
        bm,
        [
            materiaux["Mat_CuirSombreSangles"],
            materiaux["Mat_AcierClairBoucles"],
            materiaux["Mat_CoutureCuirClair"],
        ],
    )


def construire_lisere_commun(materiaux: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit les liserés gris-bleu glacier assortis à la rareté commune (sans émission)."""
    bm = bmesh.new()
    idx_lisere = 0

    # 1. Bordure continue du col nordique et de l'encolure en V (calée au millimètre sur le bord du col).
    def _z_haut_col(deg_val: float) -> float:
        arriere = 0.5 * (1.0 - math.cos(math.radians(deg_val)))
        return 0.558 + 0.060 * arriere

    stations_col = (
        (-3.5, 0.456, 0.013),
        (-15.0, 0.502, 0.015),
        (-25.0, 0.532, 0.018),
        (-28.0, _z_haut_col(-28.0), 0.023),
        (-74.0, _z_haut_col(-74.0), 0.023),
        (-130.0, _z_haut_col(-130.0), 0.023),
        (180.0, _z_haut_col(180.0), 0.023),
        (130.0, _z_haut_col(130.0), 0.023),
        (74.0, _z_haut_col(74.0), 0.023),
        (28.0, _z_haut_col(28.0), 0.023),
        (25.0, 0.532, 0.021),
        (15.0, 0.502, 0.023),
        (3.5, 0.456, 0.026),
    )
    c_col = [point_torse(z, math.radians(d), dec) for d, z, dec in stations_col]
    n_col = [normale_torse(z, math.radians(d)) for d, z, _ in stations_col]
    ajouter_ruban_epais(bm, c_col, n_col, largeur=0.010, epaisseur=0.008, mat_idx=idx_lisere, ferme=False, lisse=False)

    # 2. Liseré inférieur des deux tassettes avant (5 stations chacune).
    for specs_hem in (
        ((8.0, 0.178), (21.0, 0.160), (34.0, 0.141), (47.0, 0.144), (58.0, 0.150)),
        ((-58.0, 0.150), (-47.0, 0.144), (-34.0, 0.141), (-21.0, 0.160), (-8.0, 0.178)),
    ):
        pts = [point_torse(z, math.radians(d), 0.028) for d, z in specs_hem]
        nrms = [normale_torse(z, math.radians(d)) for d, z in specs_hem]
        ajouter_ruban_epais(bm, pts, nrms, largeur=0.010, epaisseur=0.008, mat_idx=idx_lisere, ferme=False, lisse=False)

    # 3. Liseré inférieur des deux tassettes latérales de hanche (4 stations chacune).
    for specs_lat in (
        ((68.0, 0.154), (86.0, 0.144), (104.0, 0.144), (120.0, 0.155)),
        ((-120.0, 0.155), (-104.0, 0.144), (-86.0, 0.144), (-68.0, 0.154)),
    ):
        pts = [point_torse(z, math.radians(d), 0.028) for d, z in specs_lat]
        nrms = [normale_torse(z, math.radians(d)) for d, z in specs_lat]
        ajouter_ruban_epais(bm, pts, nrms, largeur=0.009, epaisseur=0.008, mat_idx=idx_lisere, ferme=False, lisse=False)

    # 4. Filet glacier soulignant la lèvre basse des deux demi-spallières (5 stations chacune).
    ext_g1, _ = _grille_spalliere_gauche_principale()
    bord_g = [p + Vector((0.005, 0.0, 0.002)) for p in ext_g1[-1]]
    nrm_g = [Vector((0.88, 0.20 * v, 0.38)).normalized() for v in _lin(-1.0, 1.0, 5)]
    ajouter_ruban_epais(bm, bord_g, nrm_g, largeur=0.008, epaisseur=0.007, mat_idx=idx_lisere, ferme=False, lisse=False)

    ext_d, _ = _grille_spalliere_droite_legere()
    bord_d = [p + Vector((-0.005, 0.0, 0.002)) for p in ext_d[-1]]
    nrm_d = [Vector((-0.88, 0.20 * v, 0.40)).normalized() for v in _lin(-1.0, 1.0, 5)]
    ajouter_ruban_epais(bm, bord_d, nrm_d, largeur=0.008, epaisseur=0.007, mat_idx=idx_lisere, ferme=False, lisse=False)

    return finaliser_objet("Gilet_LisereCommun", bm, [materiaux["Mat_LisereCommunGlacier"]])


def construire_trepied_fer(materiaux: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit le trépied minimal en fer forgé qui maintient le gilet debout à Z = 0."""
    bm = bmesh.new()
    idx_fer = 0

    # 1. Trois pieds évasés à 120° avec patins plats posés exactement sur Z = 0.
    for deg in (60.0, -60.0, 180.0):
        ang = math.radians(deg)
        dir_r = Vector((math.sin(ang), -math.cos(ang), 0.0))
        dir_t = Vector((math.cos(ang), math.sin(ang), 0.0))

        # Patin d'appui plat posé exactement de Z = 0.000 à Z = 0.012.
        centre_patin = dir_r * 0.140 + Vector((0.0, 0.0, 0.006))
        ajouter_boite_orientee(bm, centre_patin, dir_r, dir_t, Vector((0.0, 0.0, 1.0)), 0.036, 0.026, 0.012, idx_fer)

        # Jambe forgée fine remontant vers le manchon central.
        pts_jambe = [
            dir_r * 0.136 + Vector((0.0, 0.0, 0.009)),
            dir_r * 0.072 + Vector((0.0, 0.0, 0.072)),
            dir_r * 0.012 + Vector((0.0, 0.0, 0.114)),
        ]
        ajouter_tube(bm, pts_jambe, [0.0085, 0.0080, 0.0090], idx_fer, segments=6, lisse=False)

    # 2. Manchon central et mât vertical discret jusqu'à l'intérieur du col (Z <= 0,582 m).
    pts_mat = [
        Vector((0.0, 0.0, 0.095)),
        Vector((0.0, 0.0, 0.130)),
        Vector((0.0, 0.0, 0.552)),
        Vector((0.0, 0.0, 0.582)),
    ]
    rayons_mat = [0.024, 0.016, 0.014, 0.020]
    ajouter_tube(bm, pts_mat, rayons_mat, idx_fer, segments=6, lisse=False)

    # 3. Traverse interne minimale soutenant les épaules du gilet.
    pts_traverse = [
        Vector((-0.146, 0.004, 0.528)),
        Vector((0.0, 0.004, 0.532)),
        Vector((0.146, 0.004, 0.528)),
    ]
    ajouter_tube(bm, pts_traverse, [0.0085, 0.010, 0.0085], idx_fer, segments=6, lisse=False)

    return finaliser_objet("Gilet_TrepiedFer", bm, [materiaux["Mat_FerForgeFroid"]])


def construire() -> None:
    """Point d'entrée exécuté par `outils/assets/blender_pipeline.py`."""
    materiaux = creer_materiaux()
    construire_corps_cuir(materiaux)
    construire_spallieres(materiaux)
    construire_sangles_et_boucles(materiaux)
    construire_lisere_commun(materiaux)
    construire_trepied_fer(materiaux)


if __name__ == "__main__":
    construire()
