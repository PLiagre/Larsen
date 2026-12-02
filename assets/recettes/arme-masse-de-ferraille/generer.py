"""Générateur procédural Blender 5.2 LTS de l'arme commune « Masse de ferraille ».

Construit une masse nordique courte et trapue (hauteur 0,75 m, orientée -Y face
avant, posée sur Z = 0 sur un petit socle octogonal d'appui) :
- socle octogonal forgé avec pattes de stabilité et douille de maintien ;
- pommeau lourd, manche court en bois charbonné cerclé d'acier et enroulé de
  câble tressé gris sombre ;
- tête octogonale massive composée d'un noyau forgé, d'un vieux culot de
  transformateur écrasé (tôles empilées, douilles latérales et couronne
  nervurée), de plaques de ferraille rivetées, d'écrous hexagonaux massifs et
  de colliers métalliques boulonnés prolongés par quatre attelles.

Contraintes respectées :
- 100 % procédural (`bpy`/`bmesh`), aucun opérateur dépendant d'un écran ;
- budget inférieur à 3 500 triangles (cible ~2 500 triangles, sans décimation) ;
- aucune émission lumineuse (arme commune à 0 couche musicale) ;
- matériaux Principled BSDF autonomes (et couleurs Workbench synchronisées)
  strictement hors plage couleur du danger ennemi (HSV [345°, 25°] et famille
  de teintes de `Danger.mat`).
"""

from __future__ import annotations

import math

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector


# Palette PBR sombre et froide (valeurs linéaires Blender, synchronisées pour
# Workbench et URP Lit). Les teintes chaudes (rouille, bois) restent fortement
# désaturées (S <= 0,35) et sombres (V <= 0,15) afin de rester strictement hors
# de la plage danger dans Blender comme dans `CouleurDuDangerTests`.
PALETTE = (
    # (nom, base_color_rgb, metallic, roughness)
    ("MDF_AcierFerraille", (0.24, 0.27, 0.31), 0.85, 0.48),
    ("MDF_AcierClairGivre", (0.48, 0.56, 0.65), 0.90, 0.30),
    ("MDF_RouilleSombre", (0.145, 0.112, 0.095), 0.55, 0.78),
    ("MDF_BoisCharbonne", (0.068, 0.058, 0.050), 0.02, 0.86),
    ("MDF_CableTresse", (0.13, 0.15, 0.18), 0.38, 0.62),
    ("MDF_AcierFonce", (0.10, 0.12, 0.15), 0.82, 0.56),
)

MAT_ACIER = 0
MAT_GIVRE = 1
MAT_ROUILLE = 2
MAT_BOIS = 3
MAT_CABLE = 4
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


def ajouter_ecrou_hex(
    bm: bmesh.types.BMesh,
    matrice: Matrix,
    rayon: float,
    epaisseur: float,
    mat_ecrou: int,
    *,
    avec_boulon: bool = False,
    mat_boulon: int = MAT_FONCE,
    chanfreine: bool = True,
) -> None:
    """Construit un écrou hexagonal massif (avec axe de boulon central optionnel)."""
    if chanfreine:
        profil = [
            (rayon * 0.88, 0.0),
            (rayon, epaisseur * 0.18),
            (rayon, epaisseur * 0.78),
            (rayon * 0.84, epaisseur),
        ]
        bandes = [mat_ecrou, mat_ecrou, MAT_GIVRE if mat_ecrou == MAT_ACIER else mat_ecrou]
    else:
        profil = [
            (rayon, 0.0),
            (rayon, epaisseur * 0.78),
            (rayon * 0.82, epaisseur),
        ]
        bandes = [mat_ecrou, mat_ecrou]

    ajouter_revolution(
        bm,
        profil,
        6,
        mat_ecrou,
        matrice=matrice,
        angle_offset=math.pi / 6.0,
        mat_par_bande=bandes,
        mat_haut=mat_boulon if not avec_boulon else mat_ecrou,
    )

    if avec_boulon:
        r_axe = rayon * 0.50
        profil_axe = [
            (r_axe, epaisseur * 0.65),
            (r_axe * 0.88, epaisseur + 0.007),
        ]
        ajouter_revolution(
            bm,
            profil_axe,
            6,
            mat_boulon,
            matrice=matrice,
            angle_offset=0.0,
        )


def ajouter_cable_helice(
    bm: bmesh.types.BMesh,
    z_debut: float,
    z_fin: float,
    r_debut: float,
    r_fin: float,
    tours: float,
    r_fil: float,
    mat_idx: int,
    *,
    pas_par_tour: int = 8,
    angle_debut: float = 0.0,
) -> None:
    """Enroule un câble tressé gris sombre à section losange autour du manche."""
    n_segs = max(4, int(round(tours * pas_par_tour)))
    cotes = 4
    dtheta_dt = tours * 2.0 * math.pi
    dz_dt = z_fin - z_debut
    dr_dt = r_fin - r_debut

    anneaux: list[list[bmesh.types.BMVert]] = []
    for i in range(n_segs + 1):
        t = i / n_segs
        theta = angle_debut + t * dtheta_dt
        ct = math.cos(theta)
        st = math.sin(theta)
        z = z_debut + t * dz_dt
        r = r_debut + t * dr_dt + 0.0009 * math.sin(theta * 3.0)
        centre = Vector((r * ct, r * st, z))

        tangente = Vector(
            (
                dr_dt * ct - r * st * dtheta_dt,
                dr_dt * st + r * ct * dtheta_dt,
                dz_dt,
            )
        ).normalized()
        radial = Vector((ct, st, 0.0))
        binorm = tangente.cross(radial).normalized()
        normale = binorm.cross(tangente).normalized()

        # Légère modulation de rayon pour évoquer les torons du câble tressé.
        r_local = r_fil * (1.0 + 0.12 * math.sin(theta * 4.0))
        anneau = []
        for k in range(cotes):
            phi = (math.pi * 0.25) + k * (2.0 * math.pi / cotes)
            decal = (normale * math.cos(phi) + binorm * math.sin(phi)) * r_local
            anneau.append(bm.verts.new(centre + decal))
        anneaux.append(anneau)

    for i in range(n_segs):
        a0 = anneaux[i]
        a1 = anneaux[i + 1]
        for k in range(cotes):
            k_suiv = (k + 1) % cotes
            f = bm.faces.new((a0[k], a0[k_suiv], a1[k_suiv], a1[k]))
            f.material_index = mat_idx
            f.smooth = False

    f_debut = bm.faces.new(tuple(reversed(anneaux[0])))
    f_debut.material_index = mat_idx
    f_debut.smooth = False

    f_fin = bm.faces.new(tuple(anneaux[-1]))
    f_fin.material_index = mat_idx
    f_fin.smooth = False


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
    """Construit le pommeau, le manche court en bois noirci, les cerclages et le câble."""
    # Pommeau contrepoids octogonal en acier patiné et arête givrée.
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

    # Cerclage d'acier inférieur du manche.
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

    # Cerclage d'acier médian avec quatre rivets.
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

    # Câble tressé gris sombre enroulé sur les deux zones de prise.
    ajouter_cable_helice(
        bm,
        z_debut=0.132,
        z_fin=0.248,
        r_debut=0.031,
        r_fin=0.0325,
        tours=4.5,
        r_fil=0.0082,
        mat_idx=MAT_CABLE,
        pas_par_tour=8,
        angle_debut=0.0,
    )
    ajouter_cable_helice(
        bm,
        z_debut=0.284,
        z_fin=0.362,
        r_debut=0.033,
        r_fin=0.0355,
        tours=2.75,
        r_fil=0.0082,
        mat_idx=MAT_CABLE,
        pas_par_tour=8,
        angle_debut=math.pi * 0.5,
    )

    # Virole conique renforcée sous la tête.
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

    # Quatre attelles métalliques (langets) solidarisant le manche et la tête.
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
    """Construit la tête octogonale lourde : noyau, culot de transformateur écrasé,
    plaques de ferraille rivetées, colliers de ligature et écrous massifs."""
    # 1. Noyau octogonal sombre formant les creux entre les plaques.
    ajouter_revolution(
        bm,
        [
            (0.068, 0.436),
            (0.088, 0.462),
            (0.098, 0.565),
            (0.086, 0.668),
            (0.068, 0.692),
        ],
        8,
        MAT_FONCE,
        angle_offset=math.pi / 8.0,
    )

    # 2. Tôles empilées du vieux culot de transformateur écrasé, légèrement tordues.
    # Elles restent sous les plaques cardinales (0,086 m) mais affleurent en
    # diagonale (0,111 m) pour signer la récupération mécanique.
    reglages_toles = (
        (0.502, -3.5, 2.5, MAT_ROUILLE),
        (0.532, 3.0, -3.0, MAT_FONCE),
        (0.562, -4.5, 3.5, MAT_ROUILLE),
        (0.592, 3.5, -2.0, MAT_ACIER),
        (0.622, -2.5, 3.0, MAT_ROUILLE),
    )
    a_tole = 0.086
    c_tole = 0.070
    contour_tole = [
        (-c_tole, -a_tole),
        (c_tole, -a_tole),
        (a_tole, -c_tole),
        (a_tole, c_tole),
        (c_tole, a_tole),
        (-c_tole, a_tole),
        (-a_tole, c_tole),
        (-a_tole, -c_tole),
    ]
    for z_t, rx_deg, ry_deg, mat_t in reglages_toles:
        mat_t_m = (
            Matrix.Translation((0.0, 0.0, z_t))
            @ Euler((math.radians(rx_deg), math.radians(ry_deg), 0.0), "XYZ").to_matrix().to_4x4()
        )
        ajouter_prisme_trapezoidal(
            bm,
            [(contour_tole, -0.006), (contour_tole, 0.006)],
            mat_t,
            matrice=mat_t_m,
        )

    # 3. Culot de transformateur écrasé martelé sur le sommet (Z ~ 0,680 à 0,750 m).
    mat_couronne = (
        Matrix.Translation((0.0, 0.0, 0.680))
        @ Euler((math.radians(-3.2), math.radians(3.8), math.radians(14.0)), "XYZ").to_matrix().to_4x4()
    )
    ajouter_revolution(
        bm,
        [
            (0.068, 0.000),
            (0.072, 0.010),
            (0.056, 0.016),
            (0.063, 0.028),
            (0.046, 0.036),
            (0.042, 0.050),
            (0.025, 0.061),
        ],
        8,
        MAT_ROUILLE,
        matrice=mat_couronne,
        angle_offset=math.pi / 8.0,
        mat_par_bande=[
            MAT_FONCE,
            MAT_ROUILLE,
            MAT_ACIER,
            MAT_ROUILLE,
            MAT_ACIER,
            MAT_GIVRE,
        ],
        mat_haut=MAT_GIVRE,
    )
    # Clou / boulon de frappe terminal au sommet du culot.
    ajouter_ecrou_hex(
        bm,
        mat_couronne @ Matrix.Translation((0.0, 0.0, 0.056)),
        rayon=0.018,
        epaisseur=0.013,
        mat_ecrou=MAT_GIVRE,
        mat_boulon=MAT_GIVRE,
        chanfreine=False,
    )

    # 4. Deux borniers / douilles écrasées latérales symétriques en diagonale (-45°, +135°).
    for idx_b, az_deg in enumerate((-45.0, 135.0)):
        incl = math.radians(8.5 if idx_b == 0 else -7.5)
        mat_b = matrice_radiale(math.radians(az_deg), 0.538, r_base=0.092, inclinaison_x=incl)
        ajouter_revolution(
            bm,
            [
                (0.022, 0.000),
                (0.022, 0.016),
                (0.015, 0.021),
                (0.018, 0.035),
                (0.012, 0.041),
            ],
            6,
            MAT_ROUILLE,
            matrice=mat_b,
            mat_par_bande=[MAT_ROUILLE, MAT_FONCE, MAT_ACIER, MAT_GIVRE],
            mat_haut=MAT_FONCE,
        )

    # 5. Quatre plaques de ferraille principales biseautées et rivetées (-Y, +X, +Y, -X).
    # Légers décalages de roulis pour un aspect forgé et riveté à la main.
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

        # Quatre gros rivets forgés aux angles de chaque plaque principale.
        for sx in (-1.0, 1.0):
            for sy in (-1.0, 1.0):
                mat_r = mat_p @ Matrix.Translation((sx * 0.022, sy * 0.064, 0.038))
                ajouter_rivet(bm, mat_r, 0.0062, 0.016, MAT_GIVRE)

        # Gros écrou hexagonal d'impact boulonné au centre de chaque plaque.
        mat_ecrou = mat_p @ Matrix.Translation((0.0, 0.0, 0.038))
        ajouter_ecrou_hex(
            bm,
            mat_ecrou,
            rayon=0.029,
            epaisseur=0.028,
            mat_ecrou=MAT_GIVRE,
            avec_boulon=True,
            mat_boulon=MAT_FONCE,
            chanfreine=True,
        )

    # 6. Deux rustines de ferraille rouillée maintenues par les rivets avant/arrière.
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

    # 7. Quatre plaques d'angle diagonales (alternant acier patiné et rouille sombre)
    # et quatre écrous d'impact diagonaux en couronne haute.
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

        # Écrou hexagonal d'impact incliné vers le haut sur chaque angle supérieur.
        mat_ec_diag = matrice_radiale(
            az,
            0.618,
            r_base=0.098,
            inclinaison_x=math.radians(-18.0),
        )
        ajouter_ecrou_hex(
            bm,
            mat_ec_diag,
            rayon=0.021,
            epaisseur=0.032,
            mat_ecrou=MAT_ACIER,
            avec_boulon=False,
            mat_boulon=MAT_FONCE,
            chanfreine=False,
        )

    # 8. Deux colliers métalliques lourds ligaturant le bas et le haut de la tête.
    # Collier inférieur (serre les plaques et reçoit les quatre attelles).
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
    # Collier supérieur (serre le sommet des plaques autour du culot).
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

    # Pattes de serrage boulonnées et écrous de tension sur les deux colliers.
    for z_col, az_paire in ((0.456, (-45.0, 135.0)), (0.669, (45.0, -135.0))):
        for az_deg in az_paire:
            az = math.radians(az_deg)
            mat_patte = matrice_radiale(az, z_col, r_base=0.108)
            ajouter_prisme_trapezoidal(
                bm,
                [
                    (rectangle_ccw(-0.016, 0.016, -0.013, 0.013), 0.000),
                    (rectangle_ccw(-0.014, 0.014, -0.011, 0.011), 0.022),
                ],
                MAT_ACIER,
                matrice=mat_patte,
                mat_haut=MAT_GIVRE,
            )
            if z_col < 0.50:
                mat_vis = mat_patte @ Matrix.Translation((0.0, 0.0, 0.016))
                ajouter_ecrou_hex(
                    bm,
                    mat_vis,
                    rayon=0.012,
                    epaisseur=0.014,
                    mat_ecrou=MAT_GIVRE,
                    mat_boulon=MAT_FONCE,
                    chanfreine=False,
                )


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
