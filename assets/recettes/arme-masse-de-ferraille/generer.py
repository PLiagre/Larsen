"""Générateur procédural Blender 5.2 LTS de l'arme commune « Masse de ferraille ».

Univers dark fantasy nordique (« Les Refusés », champ de tertres, sans futur ni
aucune machine) : masse nordique courte et trapue (hauteur 0,75 m, orientée -Y
face avant, posée sur Z = 0 sur un petit socle octogonal d'appui) assemblée de
fers de récupération forgés (lames brisées, fers et clous reforgés) :
- socle octogonal forgé avec pattes de stabilité, douille de maintien et rivets ;
- pommeau lourd, manche court octogonal en bois charbonné cerclé de frettes de
  fer rivetées et gainé de lanières de cuir anthracite enroulées en biais ;
- tête octogonale massive bâtie autour d'un noyau et d'une calotte sommitale de
  fer forgé martelé, blindée de plaques de fer forgé biseautées et rivetées
  avec éclats de fer oxydé, hérissée de pointes forgées pyramidales et de gros
  clous forgés à tête carrée, et cerclée de deux frettes de fer forgé rivetées
  prolongées par quatre attelles.

Contraintes respectées :
- 100 % procédural (`bpy`/`bmesh`), aucun opérateur dépendant d'un écran ;
- budget inférieur à 3 500 triangles (cible ~2 274 triangles, sans décimation) ;
- aucune émission lumineuse (arme commune) ;
- matériaux Principled BSDF autonomes (et couleurs Workbench synchronisées),
  palette froide de champ de tertres strictement sans aucun vert (réservé au
  danger spectral) ni rouge ou orangé vif (`blender_pipeline` et
  `CouleurDuDangerTests`).
"""

from __future__ import annotations

import math

import bmesh
import bpy
from mathutils import Matrix, Vector


# Palette PBR froide de champ de tertres (valeurs linéaires Blender,
# synchronisées pour Workbench et URP Lit). Les teintes d'oxyde et de bois
# charbonné restent fortement désaturées (S <= 0,34) et sombres (V <= 0,15),
# sans aucun vert ni rouge ou orangé vif.
PALETTE = (
    # (nom, base_color_rgb, metallic, roughness)
    ("MDF_AcierFerraille", (0.26, 0.30, 0.35), 0.82, 0.46),
    ("MDF_AcierClairGivre", (0.52, 0.60, 0.70), 0.88, 0.28),
    ("MDF_RouilleSombre", (0.15, 0.118, 0.100), 0.52, 0.78),
    ("MDF_BoisCharbonne", (0.11, 0.098, 0.088), 0.02, 0.86),
    ("MDF_CuirAnthracite", (0.105, 0.118, 0.140), 0.04, 0.82),
    ("MDF_AcierFonce", (0.12, 0.145, 0.180), 0.78, 0.54),
)

MAT_ACIER = 0
MAT_GIVRE = 1
MAT_ROUILLE = 2
MAT_BOIS = 3
MAT_CUIR = 4
MAT_FONCE = 5


def creer_materiau(
    nom: str,
    couleur: tuple[float, float, float],
    metallic: float,
    roughness: float,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF autonome et règle son rendu Workbench."""
    mat = bpy.data.materials.new(name=nom)
    if hasattr(mat, "use_nodes"):
        mat.use_nodes = True

    rgba = (couleur[0], couleur[1], couleur[2], 1.0)
    mat.diffuse_color = rgba
    mat.metallic = metallic
    mat.roughness = roughness

    nt = mat.node_tree
    if nt is not None:
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
            sortie = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None)
            if sortie is None:
                sortie = nt.nodes.new("ShaderNodeOutputMaterial")
            nt.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (0.0, 0.0, 0.0, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0

    return mat


def matrice_radiale(
    azimut: float,
    z_centre: float,
    r_base: float = 0.0,
    inclinaison_x: float = 0.0,
    roulis_z: float = 0.0,
) -> Matrix:
    """Repère droit local sur la face radiale d'azimut donné (+Z local vers
    l'extérieur, +Y local vers le haut monde, +X local tangent à droite)."""
    ca = math.cos(azimut)
    sa = math.sin(azimut)
    z_loc = Vector((ca, sa, 0.0))
    y_loc = Vector((0.0, 0.0, 1.0))
    x_loc = Vector((-sa, ca, 0.0))
    origine = Vector((r_base * ca, r_base * sa, z_centre))

    mat = Matrix(
        (
            (x_loc.x, y_loc.x, z_loc.x, origine.x),
            (x_loc.y, y_loc.y, z_loc.y, origine.y),
            (x_loc.z, y_loc.z, z_loc.z, origine.z),
            (0.0, 0.0, 0.0, 1.0),
        )
    )
    if inclinaison_x != 0.0:
        mat = mat @ Matrix.Rotation(inclinaison_x, 4, "X")
    if roulis_z != 0.0:
        mat = mat @ Matrix.Rotation(roulis_z, 4, "Z")
    return mat


def ajouter_revolution(
    bm: bmesh.types.BMesh,
    profil: list[tuple[float, float]],
    segments: int,
    mat_idx: int,
    *,
    matrice: Matrix | None = None,
    angle_offset: float = 0.0,
    smooth: bool = False,
    mat_par_bande: list[int] | None = None,
    mat_haut: int | None = None,
    mat_bas: int | None = None,
) -> None:
    """Construit un solide de révolution fermé à partir d'un profil (rayon, z)."""
    anneaux: list[list[bmesh.types.BMVert]] = []
    pas = (2.0 * math.pi) / segments
    for rayon, z_loc in profil:
        anneau = []
        for k in range(segments):
            ang = angle_offset + k * pas
            v = Vector((rayon * math.cos(ang), rayon * math.sin(ang), z_loc))
            if matrice is not None:
                v = matrice @ v
            anneau.append(bm.verts.new(v))
        anneaux.append(anneau)

    for i in range(len(anneaux) - 1):
        a0 = anneaux[i]
        a1 = anneaux[i + 1]
        m_bande = mat_par_bande[i] if mat_par_bande is not None else mat_idx
        for k in range(segments):
            k_suiv = (k + 1) % segments
            f = bm.faces.new((a0[k], a0[k_suiv], a1[k_suiv], a1[k]))
            f.material_index = m_bande
            f.smooth = smooth

    f_bas = bm.faces.new(tuple(reversed(anneaux[0])))
    f_bas.material_index = mat_bas if mat_bas is not None else mat_idx
    f_bas.smooth = False

    f_haut = bm.faces.new(tuple(anneaux[-1]))
    f_haut.material_index = mat_haut if mat_haut is not None else mat_idx
    f_haut.smooth = False


def ajouter_prisme_trapezoidal(
    bm: bmesh.types.BMesh,
    sections: list[tuple[list[tuple[float, float]], float]],
    mat_idx: int,
    *,
    matrice: Matrix | None = None,
    mat_par_bande: list[int] | None = None,
    mat_haut: int | None = None,
    mat_bas: int | None = None,
) -> None:
    """Construit un solide fermé par empilement de sections polygonales 2D (CCW)."""
    anneaux: list[list[bmesh.types.BMVert]] = []
    n_pts = len(sections[0][0])
    for pts_2d, z_loc in sections:
        anneau = []
        for x, y in pts_2d:
            v = Vector((x, y, z_loc))
            if matrice is not None:
                v = matrice @ v
            anneau.append(bm.verts.new(v))
        anneaux.append(anneau)

    for i in range(len(anneaux) - 1):
        a0 = anneaux[i]
        a1 = anneaux[i + 1]
        m_bande = mat_par_bande[i] if mat_par_bande is not None else mat_idx
        for k in range(n_pts):
            k_suiv = (k + 1) % n_pts
            f = bm.faces.new((a0[k], a0[k_suiv], a1[k_suiv], a1[k]))
            f.material_index = m_bande
            f.smooth = False

    f_bas = bm.faces.new(tuple(reversed(anneaux[0])))
    f_bas.material_index = mat_bas if mat_bas is not None else mat_idx
    f_bas.smooth = False

    f_haut = bm.faces.new(tuple(anneaux[-1]))
    f_haut.material_index = mat_haut if mat_haut is not None else mat_idx
    f_haut.smooth = False


def rectangle_ccw(
    x0: float, x1: float, y0: float, y1: float
) -> list[tuple[float, float]]:
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def losange_ccw(rayon: float) -> list[tuple[float, float]]:
    return [(0.0, -rayon), (rayon, 0.0), (0.0, rayon), (-rayon, 0.0)]


def plaque_octogonale_ccw(
    demi_l: float, demi_h: float, biseau_h: float
) -> list[tuple[float, float]]:
    """Octogone allongé verticalement (CCW) pour les plaques de frappe."""
    epaule_y = demi_h - biseau_h
    return [
        (-demi_l * 0.62, -demi_h),
        (demi_l * 0.62, -demi_h),
        (demi_l, -epaule_y),
        (demi_l, epaule_y),
        (demi_l * 0.62, demi_h),
        (-demi_l * 0.62, demi_h),
        (-demi_l, epaule_y),
        (-demi_l, -epaule_y),
    ]


def ajouter_rivet(
    bm: bmesh.types.BMesh,
    matrice: Matrix,
    rayon_base: float,
    hauteur: float,
    mat_idx: int,
) -> None:
    """Ajoute un rivet forgé carré à tête biseautée orienté selon +Z local."""
    r0 = rayon_base
    r1 = rayon_base * 0.62
    sections = [
        (rectangle_ccw(-r0, r0, -r0, r0), 0.0),
        (rectangle_ccw(-r1, r1, -r1, r1), hauteur),
    ]
    ajouter_prisme_trapezoidal(bm, sections, mat_idx, matrice=matrice)


def ajouter_pointe_forgee(
    bm: bmesh.types.BMesh,
    matrice: Matrix,
    rayon_base: float,
    hauteur: float,
    mat_col: int,
    mat_pointe: int,
) -> None:
    """Construit une pointe de guerre forgée pyramidale à embase carrée en losange."""
    coupes = (
        (losange_ccw(rayon_base), 0.0),
        (losange_ccw(rayon_base * 0.94), hauteur * 0.18),
        (losange_ccw(rayon_base * 0.72), hauteur * 0.30),
    )
    anneaux: list[list[bmesh.types.BMVert]] = []
    for pts_2d, z_loc in coupes:
        anneau = [bm.verts.new(matrice @ Vector((x, y, z_loc))) for x, y in pts_2d]
        anneaux.append(anneau)

    mats_bandes = (MAT_FONCE if mat_col == MAT_ACIER else mat_col, mat_col)
    for i in range(2):
        a0, a1 = anneaux[i], anneaux[i + 1]
        for k in range(4):
            k_suiv = (k + 1) % 4
            f = bm.faces.new((a0[k], a0[k_suiv], a1[k_suiv], a1[k]))
            f.material_index = mats_bandes[i]
            f.smooth = False

    v_sommet = bm.verts.new(matrice @ Vector((0.0, 0.0, hauteur)))
    a_haut = anneaux[-1]
    for k in range(4):
        k_suiv = (k + 1) % 4
        f = bm.faces.new((a_haut[k], a_haut[k_suiv], v_sommet))
        f.material_index = mat_pointe
        f.smooth = False

    f_bas = bm.faces.new(tuple(reversed(anneaux[0])))
    f_bas.material_index = mat_col
    f_bas.smooth = False


def ajouter_gros_clou_forge(
    bm: bmesh.types.BMesh,
    matrice: Matrix,
    rayon_tete: float,
    hauteur_tete: float,
    mat_col: int,
    mat_tete: int,
) -> None:
    """Construit un gros clou forgé nordique à tête carrée martelée en pointe de diamant."""
    r0 = rayon_tete * 0.52
    r1 = rayon_tete
    r2 = rayon_tete * 0.88
    coupes = (
        (rectangle_ccw(-r0, r0, -r0, r0), 0.0),
        (rectangle_ccw(-r1, r1, -r1, r1), hauteur_tete * 0.32),
        (rectangle_ccw(-r2, r2, -r2, r2), hauteur_tete * 0.70),
    )
    anneaux: list[list[bmesh.types.BMVert]] = []
    for pts_2d, z_loc in coupes:
        anneau = [bm.verts.new(matrice @ Vector((x, y, z_loc))) for x, y in pts_2d]
        anneaux.append(anneau)

    mats_bandes = (mat_col, mat_tete)
    for i in range(2):
        a0, a1 = anneaux[i], anneaux[i + 1]
        for k in range(4):
            k_suiv = (k + 1) % 4
            f = bm.faces.new((a0[k], a0[k_suiv], a1[k_suiv], a1[k]))
            f.material_index = mats_bandes[i]
            f.smooth = False

    v_sommet = bm.verts.new(matrice @ Vector((0.0, 0.0, hauteur_tete)))
    a_haut = anneaux[-1]
    for k in range(4):
        k_suiv = (k + 1) % 4
        f = bm.faces.new((a_haut[k], a_haut[k_suiv], v_sommet))
        f.material_index = mat_tete
        f.smooth = False

    f_bas = bm.faces.new(tuple(reversed(anneaux[0])))
    f_bas.material_index = mat_col
    f_bas.smooth = False


def ajouter_lanieres_cuir(
    bm: bmesh.types.BMesh,
    bandes: list[tuple[float, float, float]],
    demi_hauteur: float,
    mat_idx: int,
) -> None:
    """Enroule des lanières plates de cuir anthracite en biais alterné sur le manche."""
    for idx_b, (z_centre, rayon, inclinaison_deg) in enumerate(bandes):
        az_biais = math.radians(22.5 if (idx_b % 2 == 0) else -22.5)
        mat_b = (
            Matrix.Translation((0.0, 0.0, z_centre))
            @ Matrix.Rotation(az_biais, 4, "Z")
            @ Matrix.Rotation(math.radians(inclinaison_deg), 4, "Y")
        )
        ajouter_revolution(
            bm,
            [(rayon, -demi_hauteur), (rayon, demi_hauteur)],
            8,
            mat_idx,
            matrice=mat_b,
            angle_offset=math.pi / 8.0,
        )


def construire_base_appui(bm: bmesh.types.BMesh) -> None:
    """Construit la petite base octogonale stable posée sur Z = 0."""
    # Socle octogonal forgé.
    ajouter_revolution(
        bm,
        [
            (0.104, 0.000),
            (0.102, 0.013),
            (0.090, 0.020),
            (0.056, 0.022),
        ],
        8,
        MAT_FONCE,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[MAT_FONCE, MAT_ACIER, MAT_FONCE],
        mat_haut=MAT_FONCE,
    )

    # Douille de maintien oxydée accueillant le pommeau.
    ajouter_revolution(
        bm,
        [
            (0.056, 0.016),
            (0.054, 0.042),
            (0.046, 0.048),
        ],
        8,
        MAT_ROUILLE,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[MAT_ROUILLE, MAT_ACIER],
        mat_haut=MAT_FONCE,
    )

    # Quatre pattes/goussets obliques en diagonale et quatre rivets cardinaux sur le socle.
    for k in range(4):
        az_patte = math.radians(45.0 + k * 90.0)
        rot_patte = Matrix.Rotation(az_patte, 4, "Z")
        sections_patte = [
            (rectangle_ccw(0.038, 0.088, -0.012, 0.012), 0.014),
            (rectangle_ccw(0.038, 0.052, -0.009, 0.009), 0.046),
        ]
        ajouter_prisme_trapezoidal(
            bm,
            sections_patte,
            MAT_ACIER,
            matrice=rot_patte,
            mat_haut=MAT_GIVRE,
        )

        # Rivet posé entre deux goussets, sur le plat supérieur du socle.
        az_riv = math.radians(k * 90.0)
        r_riv = 0.074
        mat_riv = (
            Matrix.Translation((r_riv * math.cos(az_riv), r_riv * math.sin(az_riv), 0.019))
            @ Matrix.Rotation(az_riv, 4, "Z")
        )
        ajouter_rivet(bm, mat_riv, 0.0065, 0.008, MAT_GIVRE)


def construire_manche(bm: bmesh.types.BMesh) -> None:
    """Construit le pommeau, le manche court en bois noirci, ses frettes et ses lanières de cuir."""
    # Pommeau contrepoids octogonal en fer forgé patiné et arête givrée.
    ajouter_revolution(
        bm,
        [
            (0.038, 0.036),
            (0.047, 0.054),
            (0.046, 0.076),
            (0.036, 0.092),
            (0.031, 0.098),
        ],
        8,
        MAT_ACIER,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[MAT_FONCE, MAT_ACIER, MAT_GIVRE, MAT_FONCE],
    )

    # Manche court octogonal en bois charbonné, légèrement renflé vers la tête.
    ajouter_revolution(
        bm,
        [
            (0.028, 0.092),
            (0.027, 0.190),
            (0.029, 0.270),
            (0.032, 0.365),
            (0.035, 0.440),
        ],
        8,
        MAT_BOIS,
        angle_offset=math.pi / 8.0,
    )

    # Frette inférieure en fer forgé du manche.
    ajouter_revolution(
        bm,
        [
            (0.033, 0.104),
            (0.036, 0.109),
            (0.036, 0.123),
            (0.033, 0.128),
        ],
        8,
        MAT_ACIER,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[MAT_FONCE, MAT_ACIER, MAT_GIVRE],
    )

    # Frette médiane rivetée du manche.
    ajouter_revolution(
        bm,
        [
            (0.034, 0.252),
            (0.038, 0.257),
            (0.038, 0.274),
            (0.034, 0.279),
        ],
        8,
        MAT_ACIER,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[MAT_ROUILLE, MAT_ACIER, MAT_GIVRE],
    )
    for k in range(4):
        az = math.radians(45.0 + k * 90.0)
        mat_r = matrice_radiale(az, 0.2655, r_base=0.034)
        ajouter_rivet(bm, mat_r, 0.0055, 0.0065, MAT_GIVRE)

    # Lanières plates de cuir anthracite enroulées en biais alterné sur les deux prises.
    lanieres_bas = [
        (0.141, 0.0320, 10.5),
        (0.160, 0.0330, -10.5),
        (0.179, 0.0322, 10.5),
        (0.198, 0.0334, -10.5),
        (0.217, 0.0328, 10.5),
        (0.236, 0.0340, -10.5),
    ]
    ajouter_lanieres_cuir(bm, lanieres_bas, demi_hauteur=0.0105, mat_idx=MAT_CUIR)

    lanieres_haut = [
        (0.294, 0.0348, -9.5),
        (0.313, 0.0360, 9.5),
        (0.332, 0.0358, -9.5),
        (0.351, 0.0372, 9.5),
    ]
    ajouter_lanieres_cuir(bm, lanieres_haut, demi_hauteur=0.0105, mat_idx=MAT_CUIR)

    # Virole conique forgée sous la tête.
    ajouter_revolution(
        bm,
        [
            (0.037, 0.368),
            (0.044, 0.398),
            (0.060, 0.428),
            (0.072, 0.438),
        ],
        8,
        MAT_FONCE,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[MAT_FONCE, MAT_ACIER, MAT_GIVRE],
    )

    # Quatre attelles métalliques forgées (langets) solidarisant le manche et la tête.
    for k in range(4):
        az = math.radians(k * 90.0)
        rot = Matrix.Rotation(az, 4, "Z")
        sections_attelle = [
            (rectangle_ccw(0.024, 0.041, -0.011, 0.011), 0.344),
            (rectangle_ccw(0.035, 0.054, -0.013, 0.013), 0.394),
            (rectangle_ccw(0.072, 0.104, -0.016, 0.016), 0.444),
            (rectangle_ccw(0.098, 0.122, -0.014, 0.014), 0.476),
        ]
        ajouter_prisme_trapezoidal(
            bm,
            sections_attelle,
            MAT_ACIER,
            matrice=rot,
            mat_par_bande=[MAT_ACIER, MAT_ACIER, MAT_GIVRE],
            mat_haut=MAT_GIVRE,
        )
        mat_riv = matrice_radiale(az, 0.362, r_base=0.039)
        ajouter_rivet(bm, mat_riv, 0.0055, 0.007, MAT_GIVRE)


def construire_tete_ferraille(bm: bmesh.types.BMesh) -> None:
    """Construit la tête octogonale lourde entièrement forgée : noyau et calotte
    martelés, plaques de fer rivetées, pointes pyramidales, gros clous carrés
    et frettes de fer forgé rivetées."""
    # 1. Noyau octogonal de fer noirci martelé formant les creux entre les plaques.
    ajouter_revolution(
        bm,
        [
            (0.068, 0.436),
            (0.090, 0.462),
            (0.100, 0.565),
            (0.088, 0.666),
            (0.072, 0.690),
        ],
        8,
        MAT_FONCE,
        angle_offset=math.pi / 8.0,
    )

    # 2. Calotte sommitale en fer forgé martelé (Z = 0,676 à 0,714 m), rivetée
    # sur la frette haute et coiffée d'une grosse pointe pyramidale (sommet à Z = 0,750 m).
    ajouter_revolution(
        bm,
        [
            (0.080, 0.676),
            (0.076, 0.690),
            (0.058, 0.705),
            (0.034, 0.714),
        ],
        8,
        MAT_ACIER,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[MAT_ROUILLE, MAT_ACIER, MAT_GIVRE],
        mat_haut=MAT_GIVRE,
    )
    for k in range(4):
        az_dom = math.radians(45.0 + k * 90.0)
        mat_r_dom = matrice_radiale(
            az_dom,
            0.695,
            r_base=0.060,
            inclinaison_x=math.radians(-50.0),
        )
        ajouter_rivet(bm, mat_r_dom, 0.0058, 0.008, MAT_GIVRE)

    # Pointe forgée pyramidale sommitale culminant exactement à Z = 0,750 m.
    ajouter_pointe_forgee(
        bm,
        Matrix.Translation((0.0, 0.0, 0.708)),
        rayon_base=0.025,
        hauteur=0.042,
        mat_col=MAT_ACIER,
        mat_pointe=MAT_GIVRE,
    )

    # 3. Quatre plaques de fer forgé principales biseautées et rivetées (-Y, +X, +Y, -X).
    # Légers décalages de roulis pour évoquer des fers de récupération reforgés à la main.
    roulis_plaques = (1.8, -2.2, 1.5, -1.9)
    for k in range(4):
        az = math.radians(-90.0 + k * 90.0)
        mat_p = matrice_radiale(
            az,
            0.565,
            r_base=0.082,
            roulis_z=math.radians(roulis_plaques[k]),
        )
        sections_plaque = [
            (plaque_octogonale_ccw(0.042, 0.104, 0.022), 0.000),
            (plaque_octogonale_ccw(0.045, 0.095, 0.022), 0.032),
            (plaque_octogonale_ccw(0.027, 0.076, 0.018), 0.046),
        ]
        ajouter_prisme_trapezoidal(
            bm,
            sections_plaque,
            MAT_ACIER,
            matrice=mat_p,
            mat_par_bande=[MAT_FONCE, MAT_ACIER],
            mat_haut=MAT_GIVRE,
        )

        # Quatre gros rivets forgés carrés aux angles de chaque plaque principale.
        for sx in (-1.0, 1.0):
            for sy in (-1.0, 1.0):
                mat_r = mat_p @ Matrix.Translation((sx * 0.022, sy * 0.064, 0.038))
                ajouter_rivet(bm, mat_r, 0.0062, 0.016, MAT_GIVRE)

        # Grosse pointe forgée pyramidale plantée au centre de chaque plaque de frappe.
        mat_pointe = mat_p @ Matrix.Translation((0.0, 0.0, 0.038))
        ajouter_pointe_forgee(
            bm,
            mat_pointe,
            rayon_base=0.028,
            hauteur=0.044,
            mat_col=MAT_ACIER,
            mat_pointe=MAT_GIVRE,
        )

    # 4. Deux éclats de fer oxydé (lames brisées reforgées) rivetés sur les plaques avant/arrière.
    for az_deg, dx, dy, rot_deg in ((-90.0, 0.015, -0.056, 10.0), (90.0, -0.015, 0.056, -11.0)):
        mat_patch = (
            matrice_radiale(math.radians(az_deg), 0.565, r_base=0.122)
            @ Matrix.Translation((dx, dy, 0.0))
            @ Matrix.Rotation(math.radians(rot_deg), 4, "Z")
        )
        ajouter_prisme_trapezoidal(
            bm,
            [
                (rectangle_ccw(-0.018, 0.018, -0.018, 0.018), 0.000),
                (rectangle_ccw(-0.015, 0.015, -0.015, 0.015), 0.010),
            ],
            MAT_ROUILLE,
            matrice=mat_patch,
        )

    # 5. Quatre plaques d'angle diagonales en fer forgé/oxydé, armées d'une pointe
    # pyramidale en couronne haute et d'un gros clou forgé à tête carrée en partie basse.
    for k in range(4):
        az = math.radians(45.0 + k * 90.0)
        mat_diag = MAT_ROUILLE if (k % 2 == 0) else MAT_ACIER
        mat_p = matrice_radiale(az, 0.565, r_base=0.082)
        sections_diag = [
            (rectangle_ccw(-0.026, 0.026, -0.072, 0.072), 0.000),
            (rectangle_ccw(-0.028, 0.028, -0.068, 0.068), 0.024),
            (rectangle_ccw(-0.018, 0.018, -0.056, 0.056), 0.032),
        ]
        ajouter_prisme_trapezoidal(
            bm,
            sections_diag,
            mat_diag,
            matrice=mat_p,
            mat_par_bande=[MAT_FONCE, mat_diag],
            mat_haut=MAT_ACIER if mat_diag == MAT_ROUILLE else MAT_GIVRE,
        )

        # Pointe forgée pyramidale d'angle inclinée vers le haut en couronne haute.
        mat_pt_diag = matrice_radiale(
            az,
            0.616,
            r_base=0.102,
            inclinaison_x=math.radians(-18.0),
        )
        ajouter_pointe_forgee(
            bm,
            mat_pt_diag,
            rayon_base=0.020,
            hauteur=0.036,
            mat_col=MAT_ACIER,
            mat_pointe=MAT_GIVRE,
        )

        # Gros clou forgé à tête carrée martelée sur la moitié basse de chaque flanc diagonal.
        mat_clou = matrice_radiale(
            az,
            0.524,
            r_base=0.104,
            inclinaison_x=math.radians(6.0),
        )
        ajouter_gros_clou_forge(
            bm,
            mat_clou,
            rayon_tete=0.015,
            hauteur_tete=0.024,
            mat_col=MAT_FONCE,
            mat_tete=MAT_GIVRE if (k % 2 == 0) else MAT_ACIER,
        )

    # 6. Deux lourdes frettes octogonales de fer forgé rivetées ligaturant la tête.
    # Frette inférieure (enserre les plaques et reçoit les quatre attelles).
    ajouter_revolution(
        bm,
        [
            (0.104, 0.438),
            (0.124, 0.443),
            (0.124, 0.469),
            (0.108, 0.474),
        ],
        8,
        MAT_ACIER,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[MAT_FONCE, MAT_ACIER, MAT_GIVRE],
    )
    # Frette supérieure (enserre le haut des plaques sous la calotte martelée).
    ajouter_revolution(
        bm,
        [
            (0.104, 0.654),
            (0.120, 0.659),
            (0.120, 0.679),
            (0.098, 0.684),
        ],
        8,
        MAT_ROUILLE,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[MAT_FONCE, MAT_ROUILLE, MAT_GIVRE],
    )

    # Agrafes de recouvrement forgées et rivets carrés sur les deux frettes.
    for z_frette, az_agrafes, az_rivets in (
        (0.456, (-45.0, 135.0), (45.0, -135.0)),
        (0.669, (45.0, -135.0), (-45.0, 135.0)),
    ):
        for az_deg in az_agrafes:
            az = math.radians(az_deg)
            mat_agrafe = matrice_radiale(az, z_frette, r_base=0.108)
            ajouter_prisme_trapezoidal(
                bm,
                [
                    (rectangle_ccw(-0.020, 0.020, -0.013, 0.013), 0.000),
                    (rectangle_ccw(-0.018, 0.018, -0.011, 0.011), 0.013),
                ],
                MAT_ACIER,
                matrice=mat_agrafe,
                mat_haut=MAT_ACIER,
            )
            for sx in (-1.0, 1.0):
                mat_r_ag = mat_agrafe @ Matrix.Translation((sx * 0.010, 0.0, 0.011))
                ajouter_rivet(bm, mat_r_ag, 0.0048, 0.008, MAT_GIVRE)

        for az_deg in az_rivets:
            az = math.radians(az_deg)
            mat_r_fr = matrice_radiale(az, z_frette, r_base=0.107)
            ajouter_rivet(bm, mat_r_fr, 0.0058, 0.013, MAT_GIVRE)


def configurer_apercu_workbench() -> None:
    """Renforce la lecture des chanfreins et rivets dans l'aperçu 3/4 Workbench."""
    try:
        shading = bpy.context.scene.display.shading
        shading.light = "STUDIO"
        shading.color_type = "MATERIAL"
        shading.show_cavity = True
        shading.cavity_type = "BOTH"
        shading.cavity_ridge_factor = 0.8
        shading.cavity_valley_factor = 1.0
    except (AttributeError, TypeError):
        pass


def main() -> None:
    bm = bmesh.new()
    construire_base_appui(bm)
    construire_manche(bm)
    construire_tete_ferraille(bm)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new("Arme_MasseDeFerraille_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    obj = bpy.data.objects.new("Arme_MasseDeFerraille", mesh)
    bpy.context.scene.collection.objects.link(obj)

    for nom, couleur, metallic, roughness in PALETTE:
        mat = creer_materiau(nom, couleur, metallic, roughness)
        obj.data.materials.append(mat)

    configurer_apercu_workbench()


if __name__ == "__main__":
    main()
