"""Générateur procédural Blender 5.2 LTS du mannequin d'entraînement nordique.

Construit un poteau d'entraînement de guerriers du nord en dark fantasy nordique
(bois équarri, cuir sanglé, peau tendue et fer forgé riveté) :
- 100 % procédural (`bpy` / `bmesh`), compatible mode `--background` ;
- socle octogonal lourd boulonné (0,80 m × 0,80 m), pieu central en fer sombre
  à bague de cuir sanglé, torse-cible en fût de tambour de guerre cerclé de fer
  et blindé de tôles rivetées avec coussin de frappe frontal (-Y) en peau claire,
  traverse de bois sanglée de cuir portant deux petits boucliers ronds cerclés
  de fer avec umbos forgés, et heaume nordique géométrique sans cornes, cabossé
  et gravé de runes peintes mates ;
- échelle métrique exacte : hauteur 1,85 m (Z ∈ [0 ; 1,85]), emprise au sol
  octogonale 0,80 m × 0,80 m, face avant orientée -Y, aucun collider ;
- budget maîtrisé (~3 116 triangles, cible 1 800–3 200, plafond classe `decor`
  4 000) ;
- palette dark fantasy nordique contrastée pour rester lisible sur le sol sombre
  de l'arène Unity URP, vérifiée contre la garde couleur du danger (plage HSV
  `reglages.toml`, contrôle strict `CouleurDuDangerTests` et vert spectral),
  entièrement mate et forgée sans émission.
"""

from __future__ import annotations

import colorsys
import math

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector


# ------------------------------------------------ garde couleur du danger
# `Danger.mat` (_BaseColor = 1.0, 0.35, 0.08) -> teinte HSV 0.04891 (~17,6°).
_TEINTE_DANGER_UNITY = colorsys.rgb_to_hsv(1.0, 0.35, 0.08)[0]


def _lin_vers_srgb(c: float) -> float:
    c = min(max(c, 0.0), 1.0)
    return 12.92 * c if c <= 0.0031308 else 1.055 * (c ** (1.0 / 2.4)) - 0.055


def _verifier_couleur_hors_danger(nom: str, rgb: tuple[float, float, float]) -> None:
    """Vérifie qu'une couleur RGB ne tombe ni dans la plage danger actuelle
    (orange-rouge) ni dans le vert spectral réservé au danger par `VISION.md`."""
    variantes = (
        ("direct", rgb),
        ("sRGB", tuple(_lin_vers_srgb(c) for c in rgb)),
    )
    for espace, (r, g, b) in variantes:
        h, s, v = colorsys.rgb_to_hsv(r, g, b)
        deg = h * 360.0
        # Garde `outils/assets/reglages.toml` ([345°, 25°], S >= 0.55, V >= 0.45).
        if (deg >= 345.0 or deg <= 25.0) and s >= 0.55 and v >= 0.45:
            raise ValueError(f"{nom} ({espace}) viole la plage danger reglages.toml : HSV=({deg:.1f}°, {s:.2f}, {v:.2f})")
        # Garde stricte `CouleurDuDangerTests` (écart <= 0.08, S >= 0.45, V >= 0.25).
        ecart = abs(h - _TEINTE_DANGER_UNITY)
        ecart = min(ecart, 1.0 - ecart)
        if ecart <= 0.08 and s >= 0.45 and v >= 0.25:
            raise ValueError(f"{nom} ({espace}) viole CouleurDuDangerTests : HSV=({deg:.1f}°, {s:.2f}, {v:.2f})")
        # Garde préventive vert spectral (`docs/VISION.md` : [85°, 165°]).
        if 85.0 <= deg <= 165.0 and s >= 0.40 and v >= 0.25:
            raise ValueError(f"{nom} ({espace}) empiète sur le vert spectral du danger : HSV=({deg:.1f}°, {s:.2f}, {v:.2f})")


# ----------------------------------------------------------- matériaux PBR
# 8 matériaux Principled BSDF autonomes (sans texture externe, sans émission).
# Les valeurs d'albédo et de métallique modéré assurent une lecture franche du
# tambour, de la peau cible, des boucliers et du heaume sur le sol sombre URP.
SPECS_MATERIAUX = {
    "AcierSombre": {
        "base": (0.260, 0.300, 0.360),
        "metallic": 0.48,
        "roughness": 0.54,
    },
    "AcierBrosse": {
        "base": (0.520, 0.570, 0.640),
        "metallic": 0.55,
        "roughness": 0.38,
    },
    "AcierNoir": {
        "base": (0.170, 0.190, 0.230),
        "metallic": 0.35,
        "roughness": 0.66,
    },
    "BoisTambourFroid": {
        # Bois nordique vieilli lisible (S = 0,341 < 0,45 en direct et 0,174 en sRGB).
        "base": (0.440, 0.360, 0.290),
        "metallic": 0.00,
        "roughness": 0.84,
    },
    "PeauTambourFroide": {
        # Peau de tambour parchemin clair pour détacher la cible au premier coup d'œil.
        "base": (0.760, 0.710, 0.620),
        "metallic": 0.00,
        "roughness": 0.78,
    },
    "CuirSombre": {
        # Cuir épais sanglé (S = 0,357 < 0,45 en direct et 0,184 en sRGB).
        "base": (0.280, 0.220, 0.180),
        "metallic": 0.02,
        "roughness": 0.76,
    },
    "RouilleSombre": {
        # Patine oxydée très sombre et désaturée : S = 0,292 < 0,35 et V = 0,240 < 0,25.
        "base": (0.240, 0.190, 0.170),
        "metallic": 0.20,
        "roughness": 0.80,
    },
    "RuneGlacier": {
        # Pigment minéral bleu givre mat pour les gravures runiques peintes (zéro émission).
        "base": (0.520, 0.720, 0.820),
        "metallic": 0.00,
        "roughness": 0.72,
    },
}

NOMS_MATERIAUX = tuple(SPECS_MATERIAUX.keys())
IDX_MAT = {nom: idx for idx, nom in enumerate(NOMS_MATERIAUX)}


def creer_materiaux() -> list[bpy.types.Material]:
    """Crée les matériaux Principled BSDF mats/forgés et vérifie chaque couleur hors danger."""
    crees: list[bpy.types.Material] = []
    for nom in NOMS_MATERIAUX:
        cfg = SPECS_MATERIAUX[nom]
        base = cfg["base"]
        _verifier_couleur_hors_danger(f"Mat_{nom} BaseColor", base)

        mat = bpy.data.materials.new(name=f"Mat_{nom}")
        if not mat.use_nodes:
            mat.use_nodes = True
        arbre = mat.node_tree
        bsdf = next((n for n in arbre.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            arbre.nodes.clear()
            bsdf = arbre.nodes.new(type="ShaderNodeBsdfPrincipled")
            sortie = arbre.nodes.new(type="ShaderNodeOutputMaterial")
            arbre.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

        bsdf.inputs["Base Color"].default_value = (base[0], base[1], base[2], 1.0)
        bsdf.inputs["Metallic"].default_value = cfg["metallic"]
        bsdf.inputs["Roughness"].default_value = cfg["roughness"]
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (0.0, 0.0, 0.0, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0

        # Renseigne aussi les attributs Viewport utilisés par BLENDER_WORKBENCH
        # afin que l'aperçu 3/4 rende fidèlement les contrastes de la palette.
        mat.diffuse_color = (base[0], base[1], base[2], 1.0)
        mat.metallic = cfg["metallic"]
        mat.roughness = cfg["roughness"]
        crees.append(mat)
    return crees


# ----------------------------------------- primitives bmesh 100 % autonomes
def _matrice_tr(centre=(0.0, 0.0, 0.0), euler=(0.0, 0.0, 0.0)) -> Matrix:
    return Matrix.Translation(Vector(centre)) @ Euler(euler, "XYZ").to_matrix().to_4x4()


def _ajouter_loft(
    bm: bmesh.types.BMesh,
    anneaux_pts: list[list[Vector]],
    mat_idx: int,
    *,
    cap_bas: bool = True,
    cap_haut: bool = True,
    smooth_sides: bool = False,
) -> None:
    """Construit un volume fermé (ou ouvert) par empilement d'anneaux CCW."""
    n = len(anneaux_pts[0])
    anneaux_v = [[bm.verts.new(p) for p in ring] for ring in anneaux_pts]
    for k in range(len(anneaux_v) - 1):
        r0 = anneaux_v[k]
        r1 = anneaux_v[k + 1]
        for i in range(n):
            j = (i + 1) % n
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.material_index = mat_idx
            f.smooth = smooth_sides
    if cap_bas:
        f = bm.faces.new(list(reversed(anneaux_v[0])))
        f.material_index = mat_idx
        f.smooth = False
    if cap_haut:
        f = bm.faces.new(anneaux_v[-1])
        f.material_index = mat_idx
        f.smooth = False


def ajouter_revolution(
    bm: bmesh.types.BMesh,
    profils: list[tuple[float, float, float]],
    segments: int,
    mat_idx: int,
    *,
    rot_z: float = 0.0,
    cap_bas: bool = True,
    cap_haut: bool = True,
    smooth_sides: bool = False,
    matrice: Matrix | None = None,
    deformer=None,
) -> None:
    """Volume de révolution elliptique : `profils` est une liste de `(z, rx, ry)`."""
    m = matrice if matrice is not None else Matrix.Identity(4)
    anneaux: list[list[Vector]] = []
    for k, (z, rx, ry) in enumerate(profils):
        ring: list[Vector] = []
        for i in range(segments):
            ang = rot_z + (2.0 * math.pi * i) / segments
            x = rx * math.cos(ang)
            y = ry * math.sin(ang)
            zz = z
            if deformer is not None:
                x, y, zz = deformer(k, i, x, y, zz)
            ring.append(m @ Vector((x, y, zz)))
        anneaux.append(ring)
    _ajouter_loft(bm, anneaux, mat_idx, cap_bas=cap_bas, cap_haut=cap_haut, smooth_sides=smooth_sides)


def ajouter_anneau_creux(
    bm: bmesh.types.BMesh,
    z0: float,
    z1: float,
    r_in: float | tuple[float, float],
    r_out: float | tuple[float, float],
    segments: int,
    mat_idx: int,
    *,
    rot_z: float = 0.0,
    angle_debut: float = 0.0,
    angle_fin: float = 2.0 * math.pi,
    smooth_sides: bool = False,
    matrice: Matrix | None = None,
) -> None:
    """Anneau plein fermé ou arc blindé courbé (tous deux fermés et étanches)."""
    m = matrice if matrice is not None else Matrix.Identity(4)
    rx_in, ry_in = r_in if isinstance(r_in, tuple) else (r_in, r_in)
    rx_out, ry_out = r_out if isinstance(r_out, tuple) else (r_out, r_out)
    span = angle_fin - angle_debut
    ferme = abs(span) >= (2.0 * math.pi - 1e-4)
    nb_pts = segments if ferme else segments + 1

    bo, to, ti, bi = [], [], [], []
    for i in range(nb_pts):
        ang = rot_z + angle_debut + (2.0 * math.pi * i / segments if ferme else span * i / segments)
        ca, sa = math.cos(ang), math.sin(ang)
        bo.append(bm.verts.new(m @ Vector((rx_out * ca, ry_out * sa, z0))))
        to.append(bm.verts.new(m @ Vector((rx_out * ca, ry_out * sa, z1))))
        ti.append(bm.verts.new(m @ Vector((rx_in * ca, ry_in * sa, z1))))
        bi.append(bm.verts.new(m @ Vector((rx_in * ca, ry_in * sa, z0))))

    for i in range(segments):
        j = (i + 1) % segments if ferme else i + 1
        for sommets, lisse in (
            ((bo[i], bo[j], to[j], to[i]), smooth_sides),
            ((bi[j], bi[i], ti[i], ti[j]), smooth_sides),
            ((to[i], to[j], ti[j], ti[i]), False),
            ((bi[i], bi[j], bo[j], bo[i]), False),
        ):
            f = bm.faces.new(sommets)
            f.material_index = mat_idx
            f.smooth = lisse

    if not ferme:
        for sommets in (
            (bi[0], bo[0], to[0], ti[0]),
            (bo[-1], bi[-1], ti[-1], to[-1]),
        ):
            f = bm.faces.new(sommets)
            f.material_index = mat_idx
            f.smooth = False


def ajouter_boite(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    taille: tuple[float, float, float],
    mat_idx: int,
    *,
    euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    matrice: Matrix | None = None,
) -> None:
    """Parallélépipède orienté fermé (12 triangles)."""
    hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
    m = _matrice_tr(centre, euler)
    if matrice is not None:
        m = matrice @ m
    anneaux = [
        [
            m @ Vector((-hx, -hy, -hz)),
            m @ Vector((hx, -hy, -hz)),
            m @ Vector((hx, hy, -hz)),
            m @ Vector((-hx, hy, -hz)),
        ],
        [
            m @ Vector((-hx, -hy, hz)),
            m @ Vector((hx, -hy, hz)),
            m @ Vector((hx, hy, hz)),
            m @ Vector((-hx, hy, hz)),
        ],
    ]
    _ajouter_loft(bm, anneaux, mat_idx, cap_bas=True, cap_haut=True, smooth_sides=False)


def ajouter_boite_octogonale(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float],
    taille: tuple[float, float, float],
    chanfrein: float,
    mat_idx: int,
    *,
    euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    matrice: Matrix | None = None,
) -> None:
    """Poutre ou bloc équarri à 4 arêtes longitudinales chanfreinées (28 triangles)."""
    hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
    c = min(chanfrein, hx * 0.45, hy * 0.45)
    m = _matrice_tr(centre, euler)
    if matrice is not None:
        m = matrice @ m
    profil_xy = (
        (hx - c, -hy),
        (hx, -hy + c),
        (hx, hy - c),
        (hx - c, hy),
        (-hx + c, hy),
        (-hx, hy - c),
        (-hx, -hy + c),
        (-hx + c, -hy),
    )
    anneaux = [
        [m @ Vector((x, y, -hz)) for x, y in profil_xy],
        [m @ Vector((x, y, hz)) for x, y in profil_xy],
    ]
    _ajouter_loft(bm, anneaux, mat_idx, cap_bas=True, cap_haut=True, smooth_sides=False)


def ajouter_extrusion_2d(
    bm: bmesh.types.BMesh,
    profil_uv: list[tuple[float, float]],
    epaisseur: float,
    mat_idx: int,
    *,
    matrice: Matrix | None = None,
) -> None:
    """Extrude un polygone 2D CCW `(u, v)` selon son axe local W ∈ [-e/2 ; +e/2]."""
    m = matrice if matrice is not None else Matrix.Identity(4)
    hw = epaisseur * 0.5
    anneaux = [
        [m @ Vector((u, v, -hw)) for u, v in profil_uv],
        [m @ Vector((u, v, hw)) for u, v in profil_uv],
    ]
    _ajouter_loft(bm, anneaux, mat_idx, cap_bas=True, cap_haut=True, smooth_sides=False)


def ajouter_bande_arche(
    bm: bmesh.types.BMesh,
    points_int: list[tuple[float, float]],
    points_ext: list[tuple[float, float]],
    epaisseur: float,
    mat_idx: int,
    *,
    plan: str = "YZ",
) -> None:
    """Extrude une arche blindée (crête ou nervure de heaume) dans le plan YZ ou XZ."""
    hw = epaisseur * 0.5

    def _pt(a: float, b: float, w: float) -> Vector:
        if plan == "YZ":
            return Vector((w, a, b))
        return Vector((a, w, b))

    m_pts = len(points_int)
    v_in_m = [bm.verts.new(_pt(a, b, -hw)) for a, b in points_int]
    v_in_p = [bm.verts.new(_pt(a, b, hw)) for a, b in points_int]
    v_ex_m = [bm.verts.new(_pt(a, b, -hw)) for a, b in points_ext]
    v_ex_p = [bm.verts.new(_pt(a, b, hw)) for a, b in points_ext]

    for i in range(m_pts - 1):
        j = i + 1
        for sommets in (
            (v_ex_m[i], v_ex_p[i], v_ex_p[j], v_ex_m[j]),
            (v_in_m[j], v_in_p[j], v_in_p[i], v_in_m[i]),
            (v_in_m[i], v_ex_m[i], v_ex_m[j], v_in_m[j]),
            (v_ex_p[i], v_in_p[i], v_in_p[j], v_ex_p[j]),
        ):
            f = bm.faces.new(sommets)
            f.material_index = mat_idx
            f.smooth = False

    for sommets in (
        (v_in_m[0], v_in_p[0], v_ex_p[0], v_ex_m[0]),
        (v_ex_m[-1], v_ex_p[-1], v_in_p[-1], v_in_m[-1]),
    ):
        f = bm.faces.new(sommets)
        f.material_index = mat_idx
        f.smooth = False


def finaliser_objet(nom: str, bm: bmesh.types.BMesh, materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Recalcule les normales, compacte les slots matériaux et lie l'objet à la scène."""
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    indices_utilises = sorted({f.material_index for f in bm.faces})
    correspondance = {ancien: nouveau for nouveau, ancien in enumerate(indices_utilises)}
    for f in bm.faces:
        f.material_index = correspondance[f.material_index]

    maillage = bpy.data.meshes.new(nom)
    bm.to_mesh(maillage)
    bm.free()
    maillage.update()

    for idx in indices_utilises:
        maillage.materials.append(materiaux[idx])

    objet = bpy.data.objects.new(nom, maillage)
    objet.location = (0.0, 0.0, 0.0)
    objet.rotation_euler = (0.0, 0.0, 0.0)
    objet.scale = (1.0, 1.0, 1.0)
    bpy.context.scene.collection.objects.link(objet)
    return objet


# ------------------------------------ construction des 6 parties du poteau
def construire_socle(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Socle octogonal lourd boulonné (0,80 m × 0,80 m, Z ∈ [0,000 ; 0,265 m])."""
    bm = bmesh.new()
    m_sombre = IDX_MAT["AcierSombre"]
    m_brosse = IDX_MAT["AcierBrosse"]
    m_rouille = IDX_MAT["RouilleSombre"]

    # Octogone à pans alignés sur ±X et ±Y : apothème 0,400 m -> emprise exacte 0,80 m × 0,80 m.
    r_plat = 0.400 / math.cos(math.pi / 8.0)
    rot_oct = math.pi / 8.0

    # Dalle octogonale principale chanfreinée (Z = 0,000 à 0,108 m).
    ajouter_revolution(
        bm,
        [
            (0.000, r_plat, r_plat),
            (0.072, r_plat * 0.985, r_plat * 0.985),
            (0.108, r_plat * 0.905, r_plat * 0.905),
        ],
        segments=8,
        mat_idx=m_sombre,
        rot_z=rot_oct,
    )

    # Gradin octogonal supérieur (Z = 0,104 à 0,158 m).
    ajouter_revolution(
        bm,
        [
            (0.104, 0.255, 0.255),
            (0.158, 0.228, 0.228),
        ],
        segments=8,
        mat_idx=m_brosse,
        rot_z=rot_oct,
    )

    # Manchon de blocage du pieu central (Z = 0,152 à 0,262 m).
    ajouter_revolution(
        bm,
        [
            (0.152, 0.145, 0.145),
            (0.262, 0.118, 0.118),
        ],
        segments=8,
        mat_idx=m_sombre,
        rot_z=rot_oct,
    )

    # Collier forgé oxydé à la jonction du pieu (patine rouille sombre).
    ajouter_anneau_creux(
        bm,
        z0=0.225,
        z1=0.265,
        r_in=0.105,
        r_out=0.132,
        segments=8,
        mat_idx=m_rouille,
        rot_z=rot_oct,
    )

    # 4 contreforts radiaux lourds aux diagonales (45°, 135°, 225°, 315°),
    # ancrés dans la dalle octogonale et le manchon du pieu central.
    profil_contrefort = [
        (0.070, 0.075),
        (0.345, 0.075),
        (0.345, 0.128),
        (0.118, 0.256),
        (0.070, 0.256),
    ]
    mat_plan_xz = Matrix.Rotation(math.pi * 0.5, 4, "X")
    for k in range(4):
        ang = math.pi * 0.25 + k * (math.pi * 0.5)
        m_gousset = Matrix.Rotation(ang, 4, "Z") @ mat_plan_xz
        ajouter_extrusion_2d(bm, profil_contrefort, epaisseur=0.052, mat_idx=m_brosse, matrice=m_gousset)

    # 8 gros boulons hexagonaux d'ancrage sur le pourtour de la dalle octogonale.
    for i in range(8):
        ang = rot_oct + i * (math.pi * 0.25)
        bx = 0.340 * math.cos(ang)
        by = 0.340 * math.sin(ang)
        ajouter_revolution(
            bm,
            [
                (0.098, 0.030, 0.030),
                (0.132, 0.026, 0.026),
            ],
            segments=6,
            mat_idx=m_brosse if i % 2 == 0 else m_rouille,
            rot_z=ang,
            matrice=Matrix.Translation((bx, by, 0.0)),
        )

    # 4 écrous carrés sur le gradin supérieur (axes cardinaux).
    for k in range(4):
        ang = k * (math.pi * 0.5)
        ajouter_boite(
            bm,
            centre=(0.186 * math.cos(ang), 0.186 * math.sin(ang), 0.168),
            taille=(0.034, 0.034, 0.026),
            mat_idx=m_sombre,
            euler=(0.0, 0.0, ang),
        )

    # 2 plaques d'usure patinées rivetées sur les pans avant-droit et arrière-gauche.
    for sx, sy, rz in ((0.285, -0.145, -0.35), (-0.285, 0.145, -0.35)):
        ajouter_boite(
            bm,
            centre=(sx, sy, 0.110),
            taille=(0.095, 0.068, 0.014),
            mat_idx=m_rouille,
            euler=(0.0, 0.0, rz),
        )

    return finaliser_objet("Totem_Socle", bm, materiaux)


def construire_pieu(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Pieu central en fer sombre, bride forgée et bague de cou en cuir sanglé et fer."""
    bm = bmesh.new()
    m_sombre = IDX_MAT["AcierSombre"]
    m_brosse = IDX_MAT["AcierBrosse"]
    m_noir = IDX_MAT["AcierNoir"]
    m_cuir = IDX_MAT["CuirSombre"]

    # Fût inférieur visible entre le socle et le tambour (espace négatif de silhouette).
    ajouter_revolution(
        bm,
        [
            (0.240, 0.076, 0.076),
            (0.655, 0.072, 0.072),
        ],
        segments=12,
        mat_idx=m_sombre,
        smooth_sides=True,
    )

    # Bride métallique centrale de renfort sur le pieu (Z = 0,415 à 0,468 m) + 2 boulons.
    ajouter_revolution(
        bm,
        [
            (0.415, 0.106, 0.106),
            (0.468, 0.106, 0.106),
        ],
        segments=12,
        mat_idx=m_brosse,
    )
    for sx in (-0.108, 0.108):
        ajouter_boite(bm, centre=(sx, 0.0, 0.442), taille=(0.024, 0.032, 0.030), mat_idx=m_noir)

    # Pieu supérieur traversant le sommet du tambour jusque dans l'intérieur du heaume.
    ajouter_revolution(
        bm,
        [
            (1.310, 0.064, 0.064),
            (1.645, 0.054, 0.054),
        ],
        segments=12,
        mat_idx=m_noir,
        smooth_sides=True,
    )

    # Collerette de cou en fer forgé et cuir sanglé épais.
    ajouter_revolution(
        bm,
        [
            (1.325, 0.114, 0.114),
            (1.356, 0.106, 0.106),
        ],
        segments=10,
        mat_idx=m_brosse,
    )
    ajouter_anneau_creux(
        bm,
        z0=1.354,
        z1=1.384,
        r_in=0.068,
        r_out=0.112,
        segments=8,
        mat_idx=m_cuir,
        smooth_sides=False,
    )
    ajouter_revolution(
        bm,
        [
            (1.382, 0.104, 0.104),
            (1.415, 0.092, 0.092),
        ],
        segments=10,
        mat_idx=m_sombre,
    )

    return finaliser_objet("Totem_Pieu", bm, materiaux)


def construire_tambour(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Torse-cible : fût de tambour de guerre en bois cerclé de fer et coussin-cible frontal (-Y)."""
    bm = bmesh.new()
    m_bois = IDX_MAT["BoisTambourFroid"]
    m_peau = IDX_MAT["PeauTambourFroide"]
    m_brosse = IDX_MAT["AcierBrosse"]
    m_sombre = IDX_MAT["AcierSombre"]
    m_peint = IDX_MAT["RuneGlacier"]

    # Fût bombé en douves de bois nordique (12 pans, Z = 0,635 à 1,328 m).
    ajouter_revolution(
        bm,
        [
            (0.635, 0.232, 0.232),
            (0.785, 0.258, 0.258),
            (0.985, 0.268, 0.268),
            (1.185, 0.256, 0.256),
            (1.328, 0.234, 0.234),
        ],
        segments=12,
        mat_idx=m_bois,
        smooth_sides=True,
    )

    # Peau tendue claire au sommet du tambour (Z = 1,322 à 1,340 m).
    ajouter_revolution(
        bm,
        [
            (1.322, 0.224, 0.224),
            (1.340, 0.220, 0.220),
        ],
        segments=12,
        mat_idx=m_peau,
    )

    # 4 cerclages de fer forgé enserrant le fût (alignés sur les 12 pans du tambour).
    for z0, z1, r_in, r_out, mat_c in (
        (0.648, 0.702, 0.226, 0.256, m_brosse),
        (0.955, 1.010, 0.258, 0.284, m_sombre),
        (1.238, 1.288, 0.236, 0.264, m_brosse),
        (1.308, 1.348, 0.216, 0.250, m_brosse),
    ):
        ajouter_anneau_creux(bm, z0=z0, z1=z1, r_in=r_in, r_out=r_out, segments=12, mat_idx=mat_c)

    # Coussin-cible frontal orienté -Y (centré à Z = 0,985 m) :
    # local +Z tourné de +90° autour de X pointe exactement vers -Y.
    # Ancré dans le fût et dégagé devant le cerclage médian (y = -0,284 m).
    m_cible = Matrix.Translation((0.0, -0.278, 0.985)) @ Matrix.Rotation(math.pi * 0.5, 4, "X")

    # Cadre circulaire forgé du coussin de frappe.
    ajouter_anneau_creux(
        bm,
        z0=-0.055,
        z1=0.036,
        r_in=0.146,
        r_out=0.184,
        segments=12,
        mat_idx=m_brosse,
        matrice=m_cible,
    )

    # Peau de tambour cible parchemin clair tendue et encastrée dans le cadre.
    ajouter_revolution(
        bm,
        [
            (-0.040, 0.152, 0.152),
            (0.022, 0.148, 0.148),
        ],
        segments=12,
        mat_idx=m_peau,
        matrice=m_cible,
    )

    # Anneau cible intérieur en fer sombre.
    ajouter_anneau_creux(
        bm,
        z0=0.016,
        z1=0.030,
        r_in=0.072,
        r_out=0.092,
        segments=8,
        mat_idx=m_sombre,
        matrice=m_cible,
    )

    # Glyphe cible runique peint en bleu givre mat (losange central + 4 traits radiaux).
    ajouter_boite(
        bm,
        centre=(0.0, 0.0, 0.025),
        taille=(0.048, 0.048, 0.010),
        mat_idx=m_peint,
        euler=(0.0, 0.0, math.pi * 0.25),
        matrice=m_cible,
    )
    for k in range(4):
        ang = k * (math.pi * 0.5)
        ajouter_boite(
            bm,
            centre=(0.114 * math.cos(ang), 0.114 * math.sin(ang), 0.025),
            taille=(0.038, 0.016, 0.010),
            mat_idx=m_peint,
            euler=(0.0, 0.0, ang),
            matrice=m_cible,
        )

    # 6 rivets trapus autour du cadre circulaire de la cible.
    for i in range(6):
        ang = math.pi / 6.0 + i * (math.pi / 3.0)
        ajouter_boite(
            bm,
            centre=(0.165 * math.cos(ang), 0.165 * math.sin(ang), 0.038),
            taille=(0.020, 0.020, 0.014),
            mat_idx=m_sombre,
            euler=(0.0, 0.0, ang),
            matrice=m_cible,
        )

    return finaliser_objet("Totem_Tambour", bm, materiaux)


def construire_blindage(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Tôles blindées rivetées et patines oxydées rapportées sur le tambour."""
    bm = bmesh.new()
    m_sombre = IDX_MAT["AcierSombre"]
    m_brosse = IDX_MAT["AcierBrosse"]
    m_rouille = IDX_MAT["RouilleSombre"]

    # 2 tôles blindées courbes sur les flancs bas du tambour (gauche et droite).
    for centre_ang in (0.0, math.pi):
        ajouter_anneau_creux(
            bm,
            z0=0.712,
            z1=0.946,
            r_in=0.250,
            r_out=0.284,
            segments=4,
            mat_idx=m_sombre,
            angle_debut=centre_ang - 0.52,
            angle_fin=centre_ang + 0.52,
        )

    # 2 plaques de plastron inclinées sur le haut-avant du tambour (suivant le galbe du fût).
    for signe in (-1.0, 1.0):
        ang = -math.pi * 0.5 + signe * 0.62
        r_pl = 0.256
        ajouter_boite(
            bm,
            centre=(r_pl * math.cos(ang), r_pl * math.sin(ang), 1.168),
            taille=(0.145, 0.028, 0.140),
            mat_idx=m_brosse,
            euler=(-0.12, 0.0, ang + math.pi * 0.5),
        )

    # Plaque dorsale blindée courbe côté +Y + nervure verticale patinée.
    ajouter_anneau_creux(
        bm,
        z0=0.730,
        z1=1.225,
        r_in=0.252,
        r_out=0.286,
        segments=4,
        mat_idx=m_sombre,
        angle_debut=math.pi * 0.5 - 0.65,
        angle_fin=math.pi * 0.5 + 0.65,
    )
    ajouter_boite(bm, centre=(0.0, 0.288, 0.980), taille=(0.062, 0.024, 0.440), mat_idx=m_rouille)

    # 2 rustines de tôle oxydée (patine rouille très sombre) posées tangentes au fût.
    for ang_r, r_r, z_r, larg_r, haut_r in (
        (-0.78, 0.262, 0.785, 0.095, 0.105),
        (2.45, 0.264, 1.115, 0.112, 0.115),
    ):
        ajouter_boite(
            bm,
            centre=(r_r * math.cos(ang_r), r_r * math.sin(ang_r), z_r),
            taille=(larg_r, 0.024, haut_r),
            mat_idx=m_rouille,
            euler=(0.0, 0.0, ang_r + math.pi * 0.5),
        )

    # 10 rivets lourds assis sur les tôles latérales et les plaques de plastron.
    for centre_ang in (0.0, math.pi):
        for d_ang in (-0.26, 0.26):
            ang = centre_ang + d_ang
            for rz in (0.765, 0.900):
                ajouter_boite(
                    bm,
                    centre=(0.284 * math.cos(ang), 0.284 * math.sin(ang), rz),
                    taille=(0.022, 0.022, 0.022),
                    mat_idx=m_brosse,
                    euler=(0.0, 0.0, ang),
                )
    for signe in (-1.0, 1.0):
        ang = -math.pi * 0.5 + signe * 0.62
        ajouter_boite(
            bm,
            centre=(0.266 * math.cos(ang), 0.266 * math.sin(ang), 1.210),
            taille=(0.022, 0.022, 0.022),
            mat_idx=m_brosse,
            euler=(0.0, 0.0, ang + math.pi * 0.5),
        )

    return finaliser_objet("Totem_Blindage", bm, materiaux)


def construire_boucliers(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Traverse de bois nordique sanglée de cuir portant deux petits boucliers ronds cerclés de fer."""
    bm = bmesh.new()
    m_bois = IDX_MAT["BoisTambourFroid"]
    m_cuir = IDX_MAT["CuirSombre"]
    m_brosse = IDX_MAT["AcierBrosse"]
    m_sombre = IDX_MAT["AcierSombre"]
    m_noir = IDX_MAT["AcierNoir"]
    m_peint = IDX_MAT["RuneGlacier"]

    # Poutre horizontale équarrie traversant le haut du tambour (X ∈ [-0,340 ; +0,340], Y = +0,015, Z = 1,055 m).
    m_traverse = Matrix.Translation((0.0, 0.015, 1.055)) @ Matrix.Rotation(math.pi * 0.5, 4, "Y")
    ajouter_boite_octogonale(
        bm,
        centre=(0.0, 0.0, 0.0),
        taille=(0.080, 0.076, 0.680),
        chanfrein=0.014,
        mat_idx=m_bois,
        matrice=m_traverse,
    )

    # Deux contrefiches en bois, ligatures de cuir et petits boucliers ronds de garde
    # orientés vers l'avant-extérieur (42° de part et d'autre de -Y).
    for signe in (-1.0, 1.0):
        # Contrefiche diagonale en bois soutenant la traverse contre le flanc du tambour.
        ajouter_boite(
            bm,
            centre=(signe * 0.270, 0.015, 0.970),
            taille=(0.140, 0.050, 0.044),
            mat_idx=m_bois,
            euler=(0.0, -signe * 0.56, 0.0),
        )

        # Ligature épaisse en cuir sanglé à la sortie du fût et frette de fer en bout de poutre.
        ajouter_boite(
            bm,
            centre=(signe * 0.276, 0.015, 1.055),
            taille=(0.038, 0.092, 0.096),
            mat_idx=m_cuir,
        )
        ajouter_boite(
            bm,
            centre=(signe * 0.335, 0.015, 1.055),
            taille=(0.026, 0.088, 0.092),
            mat_idx=m_brosse,
        )

        # Repère du bouclier rond : local +Z pointe vers l'avant-extérieur (signe * 42° autour de -Y),
        # local +Y pointe vers le haut (+Z monde). La traverse reste strictement derrière le bouclier.
        m_bouclier = (
            _matrice_tr((signe * 0.355, -0.058, 1.055), (0.0, 0.0, signe * math.radians(42.0)))
            @ Matrix.Rotation(math.pi * 0.5, 4, "X")
        )

        # Patte de sanglage arrière en cuir reliant solidement le bouclier à la poutre de bois.
        ajouter_boite(
            bm,
            centre=(0.0, 0.0, -0.036),
            taille=(0.058, 0.072, 0.072),
            mat_idx=m_cuir,
            matrice=m_bouclier,
        )

        # Disque de planches de bois nordique (10 pans, diamètre 0,256 m).
        ajouter_revolution(
            bm,
            [
                (-0.011, 0.128, 0.128),
                (0.011, 0.126, 0.126),
            ],
            segments=10,
            mat_idx=m_bois,
            matrice=m_bouclier,
        )

        # Cerclage périphérique en fer forgé (diamètre extérieur 0,268 m).
        ajouter_anneau_creux(
            bm,
            z0=-0.015,
            z1=0.016,
            r_in=0.114,
            r_out=0.134,
            segments=10,
            mat_idx=m_brosse,
            matrice=m_bouclier,
        )

        # Collerette sombre et umbo central bombé en fer forgé.
        ajouter_revolution(
            bm,
            [
                (0.008, 0.052, 0.052),
                (0.018, 0.048, 0.048),
            ],
            segments=8,
            mat_idx=m_noir,
            matrice=m_bouclier,
        )
        ajouter_revolution(
            bm,
            [
                (0.015, 0.042, 0.042),
                (0.032, 0.034, 0.034),
                (0.044, 0.014, 0.014),
            ],
            segments=8,
            mat_idx=m_brosse,
            matrice=m_bouclier,
        )

        # Deux bandes de peinture de guerre nordique bleu givre mat de part et d'autre de l'umbo.
        for dy in (-0.074, 0.074):
            ajouter_boite(
                bm,
                centre=(0.0, dy, 0.013),
                taille=(0.094, 0.020, 0.006),
                mat_idx=m_peint,
                matrice=m_bouclier,
            )

        # 4 rivets en fer sombre sur le cerclage du bouclier.
        for k in range(4):
            ang = k * (math.pi * 0.5)
            ajouter_boite(
                bm,
                centre=(0.124 * math.cos(ang), 0.124 * math.sin(ang), 0.018),
                taille=(0.016, 0.016, 0.010),
                mat_idx=m_sombre,
                euler=(0.0, 0.0, ang),
                matrice=m_bouclier,
            )

    return finaliser_objet("Totem_Boucliers", bm, materiaux)


def construire_heaume(materiaux: list[bpy.types.Material]) -> bpy.types.Object:
    """Heaume nordique géométrique cabossé sans cornes et gravures runiques peintes (sommet Z = 1,850 m)."""
    bm = bmesh.new()
    m_brosse = IDX_MAT["AcierBrosse"]
    m_sombre = IDX_MAT["AcierSombre"]
    m_rouille = IDX_MAT["RouilleSombre"]
    m_peint = IDX_MAT["RuneGlacier"]

    # Calotte géométrique facettée (10 pans) à intérieur fermé sombre et bosses asymétriques.
    # À rot_z = 0, le pan frontal (entre 252° et 288°) est strictement plat face à -Y.
    rot_heaume = 0.0

    def _cabosser(k: int, i: int, x: float, y: float, z: float) -> tuple[float, float, float]:
        # Bosse de combat sur la tempe avant-gauche (i = 6, 216°) et sur la tempe avant-droite (i = 9, 324°).
        if k in (3, 4) and i == 6:
            return x * 0.84, y * 0.84, z - 0.012
        if k == 4 and i == 9:
            return x * 0.86, y * 0.86, z - 0.010
        return x, y, z

    ajouter_revolution(
        bm,
        [
            (1.620, 0.102, 0.112),  # plafond intérieur creux autour du pieu
            (1.545, 0.130, 0.146),  # bord inférieur intérieur
            (1.545, 0.150, 0.168),  # bord inférieur extérieur
            (1.635, 0.148, 0.166),  # tempe
            (1.725, 0.122, 0.138),  # haut du crâne
            (1.788, 0.072, 0.084),  # épaule de calotte
            (1.816, 0.024, 0.028),  # sommet calotte
        ],
        segments=10,
        mat_idx=m_brosse,
        rot_z=rot_heaume,
        smooth_sides=False,
        deformer=_cabosser,
    )

    # Crête dorsale nordique géométrique avant-arrière (culmine exactement à Z = 1,850 m, sans cornes).
    ajouter_bande_arche(
        bm,
        points_int=[
            (-0.146, 1.605),
            (-0.122, 1.705),
            (-0.066, 1.772),
            (0.000, 1.796),
            (0.066, 1.772),
            (0.122, 1.705),
            (0.146, 1.605),
        ],
        points_ext=[
            (-0.174, 1.622),
            (-0.148, 1.742),
            (-0.088, 1.822),
            (0.000, 1.850),
            (0.088, 1.822),
            (0.148, 1.742),
            (0.174, 1.622),
        ],
        epaisseur=0.028,
        mat_idx=m_brosse,
        plan="YZ",
    )

    # Nervure transversale spangen (gauche-droite sur la calotte).
    ajouter_bande_arche(
        bm,
        points_int=[
            (-0.136, 1.588),
            (-0.106, 1.708),
            (0.000, 1.796),
            (0.106, 1.708),
            (0.136, 1.588),
        ],
        points_ext=[
            (-0.160, 1.596),
            (-0.134, 1.732),
            (0.000, 1.832),
            (0.134, 1.732),
            (0.160, 1.596),
        ],
        epaisseur=0.024,
        mat_idx=m_sombre,
        plan="XZ",
    )

    # Bandeau frontal riveté cerclant la base du heaume (Z = 1,538 à 1,598 m).
    # Face frontale plane à y = -0,180 * cos(18°) = -0,1712 m.
    ajouter_anneau_creux(
        bm,
        z0=1.538,
        z1=1.598,
        r_in=(0.138, 0.154),
        r_out=(0.162, 0.180),
        segments=10,
        mat_idx=m_sombre,
        rot_z=rot_heaume,
    )

    # 4 rivets sur les flancs et l'arrière du bandeau.
    for ang in (0.314, math.pi - 0.314, math.pi * 0.5 - 0.314, math.pi * 0.5 + 0.314):
        ajouter_boite(
            bm,
            centre=(0.158 * math.cos(ang), 0.175 * math.sin(ang), 1.568),
            taille=(0.018, 0.018, 0.018),
            mat_idx=m_brosse,
            euler=(0.0, 0.0, ang),
        )

    # Nasal angulaire et arcades sourcilières nordiques (face avant -Y).
    m_nasal = _matrice_tr((0.0, -0.174, 1.500), (-0.06, 0.0, 0.0))
    ajouter_boite(bm, centre=(0.0, 0.0, 0.0), taille=(0.030, 0.020, 0.106), mat_idx=m_brosse, matrice=m_nasal)
    for signe in (-1.0, 1.0):
        ajouter_boite(
            bm,
            centre=(signe * 0.056, -0.158, 1.540),
            taille=(0.090, 0.018, 0.024),
            mat_idx=m_brosse,
            euler=(0.0, -signe * 0.14, signe * 0.38),
        )

    # 2 protège-joues angulaires encadrant le vide sombre autour du pieu central :
    # (u = profondeur Y, v = hauteur Z, w = épaisseur X) via Rz(+90°) @ Rx(+90°).
    profil_joue = [
        (-0.056, -0.054),
        (0.052, -0.032),
        (0.058, 0.054),
        (-0.048, 0.054),
        (-0.068, 0.005),
    ]
    mat_plan_yz = Matrix.Rotation(math.pi * 0.5, 4, "Z") @ Matrix.Rotation(math.pi * 0.5, 4, "X")
    for signe in (-1.0, 1.0):
        m_joue = (
            Matrix.Translation((signe * 0.140, -0.055, 1.495))
            @ Euler((0.0, signe * 0.16, -signe * 0.22), "XYZ").to_matrix().to_4x4()
            @ mat_plan_yz
        )
        ajouter_extrusion_2d(bm, profil_joue, epaisseur=0.018, mat_idx=m_sombre, matrice=m_joue)
        # Gravure runique verticale peinte en bleu givre mat sur le protège-joue.
        ajouter_boite(
            bm,
            centre=(-0.012, 0.002, signe * 0.011),
            taille=(0.010, 0.044, 0.008),
            mat_idx=m_peint,
            matrice=m_joue,
        )

    # Rustine de réparation patinée (rouille sombre) rivetée sur la bosse de la tempe avant-droite (324°).
    m_rustine = _matrice_tr((0.094, -0.078, 1.705), (0.0, -0.46, -0.628))
    ajouter_boite(bm, centre=(0.0, 0.0, 0.0), taille=(0.022, 0.074, 0.062), mat_idx=m_rouille, matrice=m_rustine)
    for dy, dz in ((-0.020, -0.016), (0.020, 0.016)):
        ajouter_boite(
            bm,
            centre=(0.012, dy, dz),
            taille=(0.012, 0.013, 0.013),
            mat_idx=m_brosse,
            matrice=m_rustine,
        )

    # Gravures runiques géométriques originales peintes en bleu givre mat
    # sur le bandeau frontal (au-dessus du nasal) et le long de l'arête nasale.
    ajouter_boite(bm, centre=(0.0, -0.175, 1.574), taille=(0.010, 0.010, 0.036), mat_idx=m_peint)
    for signe in (-1.0, 1.0):
        ajouter_boite(
            bm,
            centre=(signe * 0.014, -0.175, 1.579),
            taille=(0.009, 0.010, 0.024),
            mat_idx=m_peint,
            euler=(0.0, -signe * 0.62, 0.0),
        )
    ajouter_boite(bm, centre=(0.0, -0.011, 0.0), taille=(0.008, 0.008, 0.064), mat_idx=m_peint, matrice=m_nasal)

    # Runes latérales peintes à plat sur les facettes avant-gauche (234°) et avant-droite (306°) du bandeau.
    for signe in (-1.0, 1.0):
        ajouter_boite(
            bm,
            centre=(signe * 0.092, -0.141, 1.568),
            taille=(0.010, 0.010, 0.036),
            mat_idx=m_peint,
            euler=(0.0, 0.0, signe * 0.679),
        )

    return finaliser_objet("Totem_Heaume", bm, materiaux)


# -------------------------------------------- configuration Workbench + auto-contrôle
def _configurer_apercu_workbench() -> None:
    """Règle l'affichage Workbench pour un aperçu 3/4 lisible aux vraies couleurs matériaux."""
    shading = getattr(getattr(bpy.context.scene, "display", None), "shading", None)
    if shading is None:
        return
    if hasattr(shading, "light"):
        shading.light = "STUDIO"
    if hasattr(shading, "color_type"):
        shading.color_type = "MATERIAL"
    if hasattr(shading, "show_cavity"):
        shading.show_cavity = True


def _verifier_geometrie(objets: list[bpy.types.Object]) -> None:
    """Vérifie le budget triangles et la hauteur exacte avant passage au pipeline."""
    total_tris = 0
    z_min = float("inf")
    z_max = float("-inf")
    for obj in objets:
        obj.data.calc_loop_triangles()
        total_tris += len(obj.data.loop_triangles)
        for v in obj.data.vertices:
            z_min = min(z_min, v.co.z)
            z_max = max(z_max, v.co.z)
    hauteur = z_max - z_min
    if total_tris < 1200 or total_tris > 4000:
        raise RuntimeError(f"Budget triangles hors cible pour decor-mannequin : {total_tris} (attendu <= 4000)")
    if abs(z_min) > 0.02 or abs(hauteur - 1.85) > 0.05:
        raise RuntimeError(f"Dimensions verticales inattendues : z_min={z_min:.3f} m, hauteur={hauteur:.3f} m")


def construire() -> None:
    materiaux = creer_materiaux()
    objets = [
        construire_socle(materiaux),
        construire_pieu(materiaux),
        construire_tambour(materiaux),
        construire_blindage(materiaux),
        construire_boucliers(materiaux),
        construire_heaume(materiaux),
    ]
    _configurer_apercu_workbench()
    _verifier_geometrie(objets)


if __name__ == "__main__":
    construire()
