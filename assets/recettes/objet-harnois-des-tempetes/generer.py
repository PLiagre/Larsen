"""Génération procédurale Blender 5.2 LTS du « Harnois des tempêtes ».

Armure de poitrine et d'épaulières forgées de dark fantasy nordique (« Les Refusés »,
champ de tertres — sans aucun élément futuriste ni machine) :
- plastron forgé dominant en acier givré froid, creux avec encolure ouverte lisible
  vue de dessus et emmanchures dégagées doublées de cuir sombre ;
- gorgerin haut forgé à bordure en acier givré clair et col de fourrure nordique ;
- braconnière à deux lames forgées, ceinture de cuir sombre à boucle ouverte en acier
  clair et quatre tassettes évasées à fente frontale en V posées exactement sur Z = 0 ;
- deux épaulières asymétriques nettement détachées du torse et plus compactes que le
  plastron : côté gauche (-X) à double lame courbée et crête de fer forgé culminant
  à 0,65 m ; côté droit (+X) en trois lames forgées étagées et sangles de cuir à boucle ;
- médaillon sternal octogonal forgé gravé de runes géométriques inventées en bleu
  glacier autour d'une pierre runique violet légendaire (#9E7AFF) retenue ;
- dorsale forgée à arête vertébrale et harnais dorsal croisé en cuir sombre.

Contraintes techniques respectées :
- face avant -Y, pivot centré au sol Z = 0, hauteur native 0,65 m ;
- budget strict <= 3 000 triangles (classe `objet`, maillage unique ~2 588 triangles) ;
- matières Principled BSDF autonomes (converties en URP Lit par `IntegrationStudio`),
  palette froide de champ de tertres bien détachée du sol sombre, sans vert spectral
  ni rouge/orangé vif (vérifié en linéaire et en sRGB).
"""

from __future__ import annotations

import colorsys
import math

import bmesh
import bpy
from mathutils import Vector


BUDGET_TRIANGLES_MAX = 3000


# ------------------------------------------------------------------ matériaux
def _lineaire_vers_srgb(c: float) -> float:
    c = min(max(float(c), 0.0), 1.0)
    if c <= 0.0031308:
        return 12.92 * c
    return 1.055 * (c ** (1.0 / 2.4)) - 0.055


def _verifier_couleur_palette(nom: str, rgb_lin: tuple[float, float, float]) -> None:
    """Garantit l'absence de rouge/orangé vif (danger actuel) et de vert spectral
    (danger dark fantasy) en linéaire Blender comme en sRGB Unity."""
    for espace, rgb in (
        ("linéaire", rgb_lin),
        ("sRGB", tuple(_lineaire_vers_srgb(c) for c in rgb_lin)),
    ):
        r, g, b = (min(max(float(c), 0.0), 1.0) for c in rgb)
        h, s, v = colorsys.rgb_to_hsv(r, g, b)
        teinte = h * 360.0
        dans_rouge_orange = teinte >= 345.0 or teinte <= 47.0
        dans_vert = 75.0 <= teinte <= 175.0
        if dans_rouge_orange and s >= 0.45 and v >= 0.25:
            raise ValueError(
                f"matériau `{nom}` ({espace}) empiète sur le rouge/orangé : "
                f"H={teinte:.1f}°, S={s:.3f}, V={v:.3f}"
            )
        if dans_vert and s >= 0.20 and v >= 0.15:
            raise ValueError(
                f"matériau `{nom}` ({espace}) empiète sur le vert spectral : "
                f"H={teinte:.1f}°, S={s:.3f}, V={v:.3f}"
            )


def _creer_materiau(
    nom: str,
    base_rgb: tuple[float, float, float],
    *,
    metallique: float,
    rugosite: float,
    emission_rgb: tuple[float, float, float] | None = None,
    emission_force: float = 0.0,
    workbench_rgb: tuple[float, float, float] | None = None,
) -> bpy.types.Material:
    _verifier_couleur_palette(nom, base_rgb)
    if emission_rgb is not None and emission_force > 0.0:
        _verifier_couleur_palette(f"{nom} (émission)", emission_rgb)

    mat = bpy.data.materials.new(name=nom)
    if mat.node_tree is None:
        try:
            mat.use_nodes = True
        except Exception:
            pass

    arbre = mat.node_tree
    if arbre is not None:
        noeuds = arbre.nodes
        bsdf = next((n for n in noeuds if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            noeuds.clear()
            bsdf = noeuds.new("ShaderNodeBsdfPrincipled")
            sortie = noeuds.new("ShaderNodeOutputMaterial")
            arbre.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])

        bsdf.inputs["Base Color"].default_value = (base_rgb[0], base_rgb[1], base_rgb[2], 1.0)
        bsdf.inputs["Metallic"].default_value = float(metallique)
        bsdf.inputs["Roughness"].default_value = float(rugosite)

        em_socket = (
            bsdf.inputs["Emission Color"]
            if "Emission Color" in bsdf.inputs
            else (bsdf.inputs["Emission"] if "Emission" in bsdf.inputs else None)
        )
        if emission_rgb is not None and emission_force > 0.0:
            if em_socket is not None:
                em_socket.default_value = (emission_rgb[0], emission_rgb[1], emission_rgb[2], 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = float(emission_force)
        else:
            if em_socket is not None:
                em_socket.default_value = (0.0, 0.0, 0.0, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = 0.0

    wb = workbench_rgb if workbench_rgb is not None else base_rgb
    mat.diffuse_color = (wb[0], wb[1], wb[2], 1.0)
    mat.metallic = float(metallique)
    mat.roughness = float(rugosite)
    return mat


def _creer_palette() -> tuple[list[bpy.types.Material], dict[str, int]]:
    """Palette froide de champ de tertres, lisible sur le sol sombre de l'arène :
    acier givré lumineux pour les plaques dominantes, acier clair sur les arêtes,
    fer forgé froid sur les sous-lames, fourrure givrée, cuir froid pour les creux,
    runes bleu glacier et accent violet légendaire (#9E7AFF) retenu."""
    defs = (
        (
            "acier_clair",
            _creer_materiau(
                "Mat_Harnois_AcierGivreClair",
                (0.540, 0.610, 0.700),
                metallique=0.84,
                rugosite=0.25,
                workbench_rgb=(0.640, 0.710, 0.790),
            ),
        ),
        (
            "acier",
            _creer_materiau(
                "Mat_Harnois_AcierGivre",
                (0.360, 0.425, 0.515),
                metallique=0.76,
                rugosite=0.34,
                workbench_rgb=(0.450, 0.520, 0.615),
            ),
        ),
        (
            "fer",
            _creer_materiau(
                "Mat_Harnois_FerForgeFroid",
                (0.215, 0.250, 0.305),
                metallique=0.68,
                rugosite=0.48,
                workbench_rgb=(0.275, 0.315, 0.380),
            ),
        ),
        (
            "fourrure",
            _creer_materiau(
                "Mat_Harnois_FourrureNordique",
                (0.275, 0.305, 0.350),
                metallique=0.00,
                rugosite=0.90,
                workbench_rgb=(0.355, 0.390, 0.440),
            ),
        ),
        (
            "cuir",
            _creer_materiau(
                "Mat_Harnois_CuirSombre",
                (0.095, 0.108, 0.130),
                metallique=0.04,
                rugosite=0.82,
                workbench_rgb=(0.135, 0.152, 0.180),
            ),
        ),
        (
            "glacier",
            _creer_materiau(
                "Mat_Harnois_RunesGlacier",
                (0.360, 0.740, 0.980),
                metallique=0.10,
                rugosite=0.24,
                emission_rgb=(0.380, 0.780, 1.000),
                emission_force=1.25,
                workbench_rgb=(0.440, 0.820, 1.000),
            ),
        ),
        (
            "legendaire",
            _creer_materiau(
                "Mat_Harnois_AccentLegendaire",
                (0.342, 0.210, 0.880),
                metallique=0.12,
                rugosite=0.22,
                emission_rgb=(0.342, 0.210, 0.880),
                emission_force=1.15,
                workbench_rgb=(0.560, 0.430, 0.960),
            ),
        ),
    )
    mats = [m for _, m in defs]
    idx = {cle: i for i, (cle, _) in enumerate(defs)}
    return mats, idx


# ---------------------------------------------- géométrie anatomique du torse
# Profil du plastron (z, demi-largeur rx, profondeur avant -Y, profondeur arrière +Y).
PROFIL_TORSE = (
    (0.000, 0.168, 0.128, 0.116),  # bas des tassettes évasées (Z = 0,000 exact)
    (0.145, 0.138, 0.106, 0.096),  # base de ceinture
    (0.215, 0.132, 0.104, 0.094),  # taille marquée en V
    (0.305, 0.162, 0.128, 0.108),  # bas des côtes
    (0.405, 0.190, 0.146, 0.118),  # poitrine dominante
    (0.485, 0.172, 0.124, 0.106),  # clavicules
    (0.535, 0.105, 0.088, 0.086),  # ouverture de l'encolure
    (0.615, 0.114, 0.094, 0.096),  # sommet du gorgerin arrière
)


def _lin(a: float, b: float, n: int) -> list[float]:
    if n <= 1:
        return [a]
    return [a + (b - a) * (i / (n - 1)) for i in range(n)]


def _interpoler_torse(z: float) -> tuple[float, float, float]:
    """Interpole en douceur (cosinus) `(rx, ry_avant, ry_arriere)` à la cote `z`."""
    if z <= PROFIL_TORSE[0][0]:
        _, rx, rya, ryb = PROFIL_TORSE[0]
        return rx, rya, ryb
    if z >= PROFIL_TORSE[-1][0]:
        _, rx, rya, ryb = PROFIL_TORSE[-1]
        return rx, rya, ryb
    for i in range(len(PROFIL_TORSE) - 1):
        z0, rx0, rya0, ryb0 = PROFIL_TORSE[i]
        z1, rx1, rya1, ryb1 = PROFIL_TORSE[i + 1]
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0)
            s = 0.5 - 0.5 * math.cos(math.pi * t)
            return (
                rx0 + (rx1 - rx0) * s,
                rya0 + (rya1 - rya0) * s,
                ryb0 + (ryb1 - ryb0) * s,
            )
    _, rx, rya, ryb = PROFIL_TORSE[-1]
    return rx, rya, ryb


def point_torse_base(z: float, theta: float) -> Vector:
    """Point de référence sur la coque anatomique du torse.

    Convention : `theta = 0` face avant `-Y`, `+pi/2` droite `+X`, `pi` dos `+Y`, `-pi/2` gauche `-X`.
    """
    rx, ry_av, ry_ar = _interpoler_torse(z)
    c = math.cos(theta)
    s = math.sin(theta)
    ry = ry_av if c >= 0.0 else ry_ar
    # Carène sternale forgée en proue sur le devant du plastron.
    poids_proue = math.exp(-((z - 0.375) / 0.135) ** 2)
    car_av = 0.017 * poids_proue * (max(0.0, c) ** 2.1)
    # Galbe dorsal discret le long de l'échine.
    poids_dos = math.exp(-((z - 0.395) / 0.140) ** 2)
    car_ar = 0.010 * poids_dos * (max(0.0, -c) ** 2.0)
    return Vector((rx * s, -ry * c - car_av + car_ar, z))


def normale_torse(z: float, theta: float) -> Vector:
    """Normale sortante unitaire calculée par différences centrées sur la surface du torse."""
    eps_t = 0.015
    eps_z = 0.004
    dt = point_torse_base(z, theta + eps_t) - point_torse_base(z, theta - eps_t)
    dz = point_torse_base(z + eps_z, theta) - point_torse_base(z - eps_z, theta)
    n = dt.cross(dz)
    if n.length < 1e-8:
        return Vector((math.sin(theta), -math.cos(theta), 0.0)).normalized()
    return n.normalized()


def point_torse(z: float, theta: float, decalage: float = 0.0) -> Vector:
    """Point décalé vers l'extérieur de `decalage` mètres depuis la surface du torse."""
    return point_torse_base(z, theta) + normale_torse(z, theta) * decalage


# ----------------------------------------------------------- primitives bmesh
def _fusionner_solide(dest: bmesh.types.BMesh, src: bmesh.types.BMesh) -> None:
    """Recalcule les normales sortantes d'un solide fermé isolé puis le fusionne dans `dest`."""
    bmesh.ops.recalc_face_normals(src, faces=list(src.faces))
    src.verts.ensure_lookup_table()
    src.verts.index_update()
    carte = [dest.verts.new(v.co) for v in src.verts]
    for f in src.faces:
        nf = dest.faces.new([carte[v.index] for v in f.verts])
        nf.material_index = f.material_index
        nf.smooth = f.smooth
    src.free()


def ajouter_coque_epaisse(
    dest: bmesh.types.BMesh,
    anneaux_ext: list[list[Vector]],
    anneaux_int: list[list[Vector]],
    mat_ext: int,
    mat_int: int,
    mat_bord: int,
    *,
    ferme_u: bool = False,
) -> None:
    """Construit une coque d'armure creuse étanche (face extérieure, doublure intérieure, chants)."""
    src = bmesh.new()
    nb_m = len(anneaux_ext)
    nb_n = len(anneaux_ext[0])
    ge = [[src.verts.new(p) for p in ring] for ring in anneaux_ext]
    gi = [[src.verts.new(p) for p in ring] for ring in anneaux_int]
    seg_u = nb_n if ferme_u else nb_n - 1

    def _face(vs: list[bmesh.types.BMVert], m: int) -> None:
        f = src.faces.new(vs)
        f.material_index = m
        f.smooth = False

    for m in range(nb_m - 1):
        for n in range(seg_u):
            n2 = (n + 1) % nb_n
            _face([ge[m][n], ge[m][n2], ge[m + 1][n2], ge[m + 1][n]], mat_ext)
            _face([gi[m][n], gi[m + 1][n], gi[m + 1][n2], gi[m][n2]], mat_int)

    for n in range(seg_u):
        n2 = (n + 1) % nb_n
        _face([ge[0][n], gi[0][n], gi[0][n2], ge[0][n2]], mat_bord)
        _face([ge[nb_m - 1][n], ge[nb_m - 1][n2], gi[nb_m - 1][n2], gi[nb_m - 1][n]], mat_bord)

    if not ferme_u:
        for m in range(nb_m - 1):
            _face([ge[m][0], ge[m + 1][0], gi[m + 1][0], gi[m][0]], mat_bord)
            _face([ge[m][nb_n - 1], gi[m][nb_n - 1], gi[m + 1][nb_n - 1], ge[m + 1][nb_n - 1]], mat_bord)

    _fusionner_solide(dest, src)


def ajouter_loft_ferme(
    dest: bmesh.types.BMesh,
    anneaux: list[list[Vector]],
    mat_defaut: int,
    *,
    mat_par_bande: list[int] | None = None,
    mat_cap_bas: int | None = None,
    mat_cap_haut: int | None = None,
) -> None:
    """Solide fermé reliant des anneaux successifs de même cardinalité."""
    src = bmesh.new()
    n = len(anneaux[0])
    couches = [[src.verts.new(p) for p in ring] for ring in anneaux]
    for i in range(len(couches) - 1):
        mat_b = mat_par_bande[i] if mat_par_bande is not None else mat_defaut
        r0, r1 = couches[i], couches[i + 1]
        for k in range(n):
            kn = (k + 1) % n
            f = src.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_b
            f.smooth = False
    f_bas = src.faces.new(list(reversed(couches[0])))
    f_bas.material_index = mat_cap_bas if mat_cap_bas is not None else mat_defaut
    f_bas.smooth = False
    f_haut = src.faces.new(couches[-1])
    f_haut.material_index = mat_cap_haut if mat_cap_haut is not None else mat_defaut
    f_haut.smooth = False
    _fusionner_solide(dest, src)


def ajouter_boite_repere(
    dest: bmesh.types.BMesh,
    centre: Vector,
    axe_x: Vector,
    axe_y: Vector,
    axe_z: Vector,
    dim_x: float,
    dim_y: float,
    dim_z: float,
    mat_idx: int,
) -> None:
    """Pavé droit fermé centré en `centre` dans la base `(axe_x, axe_y, axe_z)`."""
    hx = axe_x.normalized() * (dim_x * 0.5)
    hy = axe_y.normalized() * (dim_y * 0.5)
    hz = axe_z.normalized() * (dim_z * 0.5)
    bas = [
        centre - hx - hy - hz,
        centre + hx - hy - hz,
        centre + hx + hy - hz,
        centre - hx + hy - hz,
    ]
    haut = [
        centre - hx - hy + hz,
        centre + hx - hy + hz,
        centre + hx + hy + hz,
        centre - hx + hy + hz,
    ]
    ajouter_loft_ferme(dest, [bas, haut], mat_idx)


def ajouter_barre_3d(
    dest: bmesh.types.BMesh,
    p0: Vector,
    p1: Vector,
    normale_ref: Vector,
    largeur: float,
    epaisseur: float,
    mat_idx: int,
    *,
    depassement: float = 0.0,
) -> None:
    """Barre ou sangle de section rectangulaire reliant deux points 3D."""
    axe = p1 - p0
    longueur = axe.length
    if longueur < 1e-5:
        return
    t = axe / longueur
    ref = normale_ref.normalized()
    if abs(t.dot(ref)) > 0.95:
        ref = Vector((0.0, 0.0, 1.0)) if abs(t.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    cote = t.cross(ref).normalized()
    norm = cote.cross(t).normalized()

    p_deb = p0 - t * depassement
    p_fin = p1 + t * depassement
    hw = largeur * 0.5
    he = epaisseur * 0.5

    def _sec(pt: Vector) -> list[Vector]:
        return [
            pt - cote * hw - norm * he,
            pt + cote * hw - norm * he,
            pt + cote * hw + norm * he,
            pt - cote * hw + norm * he,
        ]

    ajouter_loft_ferme(dest, [_sec(p_deb), _sec(p_fin)], mat_idx)


def ajouter_boucle_ouverte(
    dest: bmesh.types.BMesh,
    centre: Vector,
    tang: Vector,
    norm: Vector,
    longueur: float,
    largeur: float,
    epaisseur: float,
    section: float,
    mat_idx: int,
) -> None:
    """Boucle forgée ouverte en acier clair (4 barres jointives + ardillon)."""
    n = norm.normalized()
    t = tang.normalized()
    b = n.cross(t).normalized()
    t = b.cross(n).normalized()

    dl = (longueur - section) * 0.5
    dw = (largeur - section) * 0.5
    long_lat = max(0.004, longueur - 2.0 * section)

    ajouter_boite_repere(dest, centre + t * dl, t, b, n, section, largeur, epaisseur, mat_idx)
    ajouter_boite_repere(dest, centre - t * dl, t, b, n, section, largeur, epaisseur, mat_idx)
    ajouter_boite_repere(dest, centre + b * dw, t, b, n, long_lat, section, epaisseur, mat_idx)
    ajouter_boite_repere(dest, centre - b * dw, t, b, n, long_lat, section, epaisseur, mat_idx)
    ajouter_boite_repere(
        dest,
        centre + n * (epaisseur * 0.14),
        t,
        b,
        n,
        longueur * 0.80,
        section * 0.65,
        epaisseur * 0.60,
        mat_idx,
    )


def ajouter_rivet_forge(
    dest: bmesh.types.BMesh,
    pos: Vector,
    norm: Vector,
    rayon: float,
    hauteur: float,
    mat_idx: int,
) -> None:
    """Rivet forgé carré biseauté (12 triangles, très net en vue trois quarts)."""
    n = norm.normalized()
    ref = Vector((1.0, 0.0, 0.0)) if abs(n.z) > 0.9 else Vector((0.0, 0.0, 1.0))
    u = (ref - n * ref.dot(n)).normalized()
    v = n.cross(u).normalized()
    r0 = [
        pos - n * 0.002 + (u * math.cos(a) + v * math.sin(a)) * rayon
        for a in (0.0, math.pi * 0.5, math.pi, math.pi * 1.5)
    ]
    r1 = [
        pos + n * hauteur + (u * math.cos(a) + v * math.sin(a)) * (rayon * 0.55)
        for a in (0.0, math.pi * 0.5, math.pi, math.pi * 1.5)
    ]
    ajouter_loft_ferme(dest, [r0, r1], mat_idx)


# -------------------------------------------- construction du Harnois nordique
def _construire_plastron_creux(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Plastron forgé dominant à encolure ouverte et emmanchures dégagées."""
    acier = idx["acier"]
    clair = idx["acier_clair"]
    fer = idx["fer"]
    cuir = idx["cuir"]

    # 1. Noyau interne de taille et bas des côtes (Z = 0,150 à 0,340), nettement en retrait
    #    sous le plastron, la braconnière et la ceinture pour éviter toute percée de facettes.
    ext_bas, int_bas = [], []
    n_tour = 16
    for z in (0.150, 0.245, 0.340):
        re, ri = [], []
        for k in range(n_tour):
            th = 2.0 * math.pi * k / n_tour
            re.append(point_torse(z, th, 0.012))
            ri.append(point_torse(z, th, 0.000))
        ext_bas.append(re)
        int_bas.append(ri)
    ajouter_coque_epaisse(bm, ext_bas, int_bas, fer, cuir, fer, ferme_u=True)

    # 2. Plastron supérieur avant échancré aux emmanchures et à l'encolure (Z = 0,278 à 0,530).
    niveaux_av = (
        # (z_base, demi_angle_deg, creux_encolure_centre)
        (0.278, 82.0, 0.000),
        (0.375, 70.0, 0.000),
        (0.468, 56.0, 0.008),
        (0.530, 58.0, 0.030),
    )
    ext_av, int_av = [], []
    for z_b, demi_deg, creux in niveaux_av:
        re, ri = [], []
        for deg in _lin(-demi_deg, +demi_deg, 9):
            th = math.radians(deg)
            u_centre = max(0.0, 1.0 - abs(deg) / max(1.0, demi_deg))
            z_cur = z_b - creux * (u_centre ** 1.6)
            re.append(point_torse(z_cur, th, 0.022))
            ri.append(point_torse(z_cur, th, 0.006))
        ext_av.append(re)
        int_av.append(ri)
    ajouter_coque_epaisse(bm, ext_av, int_av, acier, cuir, clair, ferme_u=False)

    # 3. Dorsale supérieure échancrée aux emmanchures (Z = 0,278 à 0,542).
    niveaux_ar = (
        (0.278, 98.0, 262.0),
        (0.375, 112.0, 248.0),
        (0.475, 120.0, 240.0),
        (0.542, 118.0, 242.0),
    )
    ext_ar, int_ar = [], []
    for z_b, a0, a1 in niveaux_ar:
        re, ri = [], []
        for deg in _lin(a0, a1, 9):
            th = math.radians(deg)
            re.append(point_torse(z_b, th, 0.021))
            ri.append(point_torse(z_b, th, 0.006))
        ext_ar.append(re)
        int_ar.append(ri)
    ajouter_coque_epaisse(bm, ext_ar, int_ar, acier, cuir, clair, ferme_u=False)

    # 4. Deux bretelles forgées d'épaule reliant le bord supérieur du plastron avant et de la dorsale.
    #    Logées dans l'épaisseur du rebord haut (sans traverser la face avant) et laissant l'encolure ouverte.
    for sx in (-1.0, 1.0):
        txs = _lin(0.0, 1.0, 3)
        ext_b: list[list[Vector]] = []
        int_b: list[list[Vector]] = []

        # Ancrage dans l'épaisseur du rebord supérieur du plastron avant.
        re_av, ri_av = [], []
        for tx in txs:
            th_av = sx * math.radians(42.0 + 13.0 * tx)
            re_av.append(point_torse(0.520, th_av, 0.015))
            ri_av.append(point_torse(0.520, th_av, 0.007))
        ext_b.append(re_av)
        int_b.append(ri_av)

        # Voûte supérieure d'épaule (avant-haut et arrière-haut).
        for y_c, z_c, ny_c in ((-0.024, 0.556, -0.16), (+0.024, 0.558, +0.16)):
            re, ri = [], []
            for tx in txs:
                xv = sx * (0.100 + 0.056 * tx)
                yv = y_c * (1.0 - 0.25 * tx)
                zv = z_c - 0.014 * tx
                n_u = Vector((sx * 0.14 * tx, ny_c, 0.98)).normalized()
                p_e = Vector((xv, yv, zv))
                re.append(p_e)
                ri.append(p_e - n_u * 0.014)
            ext_b.append(re)
            int_b.append(ri)

        # Ancrage dans l'épaisseur du rebord supérieur de la dorsale.
        re_ar, ri_ar = [], []
        for tx in txs:
            th_ar = sx * math.radians(138.0 - 15.0 * tx)
            re_ar.append(point_torse(0.530, th_ar, 0.015))
            ri_ar.append(point_torse(0.530, th_ar, 0.007))
        ext_b.append(re_ar)
        int_b.append(ri_ar)

        ajouter_coque_epaisse(bm, ext_b, int_b, fer, cuir, fer, ferme_u=False)

    # 5. Carène sternale forgée en acier clair sur l'axe avant du plastron.
    p_sternum_bas = point_torse(0.282, 0.0, 0.026)
    p_sternum_mid = point_torse(0.312, 0.0, 0.026)
    ajouter_barre_3d(bm, p_sternum_bas, p_sternum_mid, Vector((0.0, -1.0, 0.0)), 0.018, 0.012, clair)

    # 6. Deux nervures pectorales forgées en V avec fin liseré runique bleu glacier.
    for sx in (-1.0, 1.0):
        p_in = point_torse(0.372, sx * math.radians(24.0), 0.026)
        p_out = point_torse(0.454, sx * math.radians(52.0), 0.026)
        n_moy = (normale_torse(0.372, sx * math.radians(24.0)) + normale_torse(0.454, sx * math.radians(52.0))).normalized()
        ajouter_barre_3d(bm, p_in, p_out, n_moy, 0.018, 0.010, clair)
        ajouter_barre_3d(
            bm,
            point_torse(0.354, sx * math.radians(26.0), 0.025),
            point_torse(0.432, sx * math.radians(52.0), 0.025),
            n_moy,
            0.008,
            0.008,
            idx["glacier"],
        )

    # 7. Arête dorsale forgée + deux nervures d'omoplate + harnais arrière croisé en cuir sombre.
    ajouter_barre_3d(
        bm,
        point_torse(0.284, math.pi, 0.026),
        point_torse(0.520, math.pi, 0.026),
        Vector((0.0, 1.0, 0.0)),
        0.020,
        0.014,
        clair,
    )
    for sx in (-1.0, 1.0):
        p_d0 = point_torse(0.345, math.pi + sx * math.radians(16.0), 0.025)
        p_d1 = point_torse(0.468, math.pi + sx * math.radians(46.0), 0.025)
        n_d = normale_torse(0.405, math.pi + sx * math.radians(30.0))
        ajouter_barre_3d(bm, p_d0, p_d1, n_d, 0.016, 0.010, clair)
        # Harnais dorsal croisé en cuir sombre ancré du haut du dos à la ceinture.
        p_s0 = point_torse(0.488, math.pi + sx * math.radians(48.0), 0.030)
        p_s1 = point_torse(0.175, math.pi - sx * math.radians(38.0), 0.032)
        ajouter_barre_3d(bm, p_s0, p_s1, Vector((0.0, 1.0, 0.0)), 0.026, 0.010, cuir)
    ajouter_boucle_ouverte(
        bm,
        point_torse(0.355, math.pi, 0.034),
        Vector((1.0, 0.0, 0.0)),
        Vector((0.0, 1.0, 0.0)),
        0.046,
        0.038,
        0.012,
        0.008,
        clair,
    )


def _construire_gorgerin_et_fourrure(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Gorgerin haut forgé laissant l'encolure ouverte et col de fourrure nordique."""
    acier = idx["acier"]
    clair = idx["acier_clair"]
    cuir = idx["cuir"]
    fourrure = idx["fourrure"]

    # 1. Gorgerin forgé enveloppant l'encolure ouverte (ovale propre de 17,6 × 15,6 cm),
    #    partant franchement à l'intérieur de l'encolure et s'évasant jusqu'à Z = 0,614 m.
    def _point_col(z_cur: float, th: float, decal_r: float) -> Vector:
        rx = 0.088 + decal_r
        ry = 0.078 + decal_r
        return Vector((rx * math.sin(th), -ry * math.cos(th), z_cur))

    angles_col = _lin(24.0, 336.0, 9)
    ext_col, int_col = [], []
    for niv in (0.0, 0.5, 1.0):
        re, ri = [], []
        for deg in angles_col:
            th = math.radians(deg)
            arriere = 0.5 * (1.0 - math.cos(th))
            z_bas = 0.516 + 0.018 * arriere
            z_haut = 0.554 + 0.060 * arriere
            z_cur = z_bas + (z_haut - z_bas) * niv
            evase = 0.018 * niv
            re.append(_point_col(z_cur, th, 0.014 + evase))
            ri.append(_point_col(z_cur, th, 0.000 + evase))
        ext_col.append(re)
        int_col.append(ri)
    ajouter_coque_epaisse(bm, ext_col, int_col, acier, cuir, clair, ferme_u=False)

    # 2. Col de fourrure nordique stylisé : 11 mèches anguleuses drapées autour du gorgerin.
    #    Les mèches partent de la face externe du gorgerin vers l'extérieur (jamais dans l'ouverture).
    meches_deg = (-40.0, -72.0, -104.0, -134.0, -160.0, 180.0, 160.0, 134.0, 104.0, 72.0, 40.0)
    for i, deg in enumerate(meches_deg):
        th = math.radians(deg)
        arriere = 0.5 * (1.0 - math.cos(th))
        z_haut = 0.544 + 0.034 * arriere
        long_m = 0.072 + 0.030 * arriere + (0.008 if i % 2 == 0 else -0.004)
        larg_m = 0.044 + 0.010 * arriere

        p_anc = _point_col(z_haut, th, 0.022)
        n_horiz = Vector((math.sin(th), -math.cos(th), 0.0)).normalized()
        tang = Vector((-n_horiz.y, n_horiz.x, 0.0)).normalized()
        # La mèche retombe naturellement vers le bas et l'extérieur sur les épaules et le haut du dos.
        dir_chute = (n_horiz * 0.68 + Vector((0.0, 0.0, -0.73))).normalized()
        n_surf = tang.cross(dir_chute).normalized()
        if n_surf.dot(n_horiz) < 0.0:
            n_surf = -n_surf

        p_mid = p_anc + dir_chute * (long_m * 0.48) + n_surf * 0.014
        p_tip = p_anc + dir_chute * long_m + n_surf * 0.004

        hw0, he0 = larg_m * 0.52, 0.016
        hw1, he1 = larg_m * 0.44, 0.015
        hw2, he2 = 0.006, 0.005

        def _anneau_meche(c: Vector, hw: float, he: float) -> list[Vector]:
            return [
                c - tang * hw - n_surf * (he * 0.4),
                c + tang * hw - n_surf * (he * 0.4),
                c + tang * (hw * 0.72) + n_surf * he,
                c - tang * (hw * 0.72) + n_surf * he,
            ]

        ajouter_loft_ferme(
            bm,
            [
                _anneau_meche(p_anc, hw0, he0),
                _anneau_meche(p_mid, hw1, he1),
                _anneau_meche(p_tip, hw2, he2),
            ],
            fourrure,
        )


def _construire_braconniere_ceinture_tassettes(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Braconnière forgée à deux lames, ceinture de cuir à boucle ouverte et 4 tassettes posées à Z = 0."""
    acier = idx["acier"]
    clair = idx["acier_clair"]
    fer = idx["fer"]
    cuir = idx["cuir"]
    legendaire = idx["legendaire"]

    n_tour = 16
    # 1. Braconnière à deux lames forgées superposées autour de la taille (Z = 0,156 à 0,268),
    #    étagées en rayon sans croisement ni chevauchement avec les tassettes.
    for z_bas, z_haut, decal, pointe_amp, mat_lame in (
        (0.212, 0.268, 0.025, 0.014, acier),
        (0.168, 0.218, 0.028, 0.012, fer),
    ):
        ext_l, int_l = [], []
        for z_niv in (z_bas, z_haut):
            re, ri = [], []
            for k in range(n_tour):
                th = 2.0 * math.pi * k / n_tour
                pointe_v = pointe_amp * (max(0.0, math.cos(th)) ** 2.5)
                z_cur = z_niv - pointe_v
                re.append(point_torse(z_cur, th, decal))
                ri.append(point_torse(z_cur, th, decal - 0.013))
            ext_l.append(re)
            int_l.append(ri)
        ajouter_coque_epaisse(bm, ext_l, int_l, mat_lame, cuir, clair, ferme_u=True)

    # 2. Ceinture de cuir sombre massif (Z = 0,140 à 0,186) nettement en saillie (+8 mm) + boucle ouverte.
    ext_c, int_c = [], []
    for z_niv in (0.140, 0.186):
        re, ri = [], []
        for k in range(n_tour):
            th = 2.0 * math.pi * k / n_tour
            re.append(point_torse(z_niv, th, 0.036))
            ri.append(point_torse(z_niv, th, 0.020))
        ext_c.append(re)
        int_c.append(ri)
    ajouter_coque_epaisse(bm, ext_c, int_c, cuir, cuir, cuir, ferme_u=True)

    centre_boucle = point_torse(0.163, 0.0, 0.041)
    ajouter_boucle_ouverte(
        bm,
        centre_boucle,
        Vector((1.0, 0.0, 0.0)),
        Vector((0.0, -1.0, 0.0)),
        0.064,
        0.048,
        0.014,
        0.010,
        clair,
    )
    # Rappel très retenu de la pierre runique violet légendaire sur le fermoir de ceinture.
    p_gem_c = centre_boucle + Vector((0.0, -0.008, 0.0))
    r_g0 = [
        p_gem_c + Vector((0.0, 0.004, -0.013)),
        p_gem_c + Vector((0.010, 0.004, 0.0)),
        p_gem_c + Vector((0.0, 0.004, +0.013)),
        p_gem_c + Vector((-0.010, 0.004, 0.0)),
    ]
    r_g1 = [
        p_gem_c + Vector((0.0, -0.005, -0.008)),
        p_gem_c + Vector((0.006, -0.005, 0.0)),
        p_gem_c + Vector((0.0, -0.005, +0.008)),
        p_gem_c + Vector((-0.006, -0.005, 0.0)),
    ]
    ajouter_loft_ferme(bm, [r_g0, r_g1], legendaire)

    # 3. Quatre tassettes forgées évasées reposant exactement à Z = 0,000, avec fente avant en V.
    tassettes = (
        # (angle_debut_deg, angle_fin_deg, mat_ext)
        (+11.0, +72.0, acier),
        (-72.0, -11.0, acier),
        (+108.0, +169.0, fer),
        (-169.0, -108.0, fer),
    )
    for a0, a1, mat_t in tassettes:
        angs = _lin(a0, a1, 4)
        ext_t, int_t = [], []
        for niv, z_niv in ((0.0, 0.000), (0.5, 0.076), (1.0, 0.152)):
            re, ri = [], []
            for deg in angs:
                th = math.radians(deg)
                decal = 0.026 * (1.0 - niv) + 0.021 * niv
                pe = point_torse(z_niv, th, decal)
                pi = point_torse(z_niv, th, decal - 0.015)
                if z_niv == 0.000:
                    pe.z = 0.000
                    pi.z = 0.000
                re.append(pe)
                ri.append(pi)
            ext_t.append(re)
            int_t.append(ri)
        ajouter_coque_epaisse(bm, ext_t, int_t, mat_t, cuir, clair, ferme_u=False)

        # Bordure inférieure en acier givré clair exactement posée au sol (Z = 0,000 à 0,018).
        ext_r, int_r = [], []
        for z_niv in (0.000, 0.018):
            re, ri = [], []
            for deg in angs:
                th = math.radians(deg)
                pe = point_torse(z_niv, th, 0.030)
                pi = point_torse(z_niv, th, 0.007)
                if z_niv == 0.000:
                    pe.z = 0.000
                    pi.z = 0.000
                re.append(pe)
                ri.append(pi)
            ext_r.append(re)
            int_r.append(ri)
        ajouter_coque_epaisse(bm, ext_r, int_r, clair, cuir, clair, ferme_u=False)


def _construire_medaillon_runique(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Médaillon sternal octogonal forgé gravé de runes géométriques inventées en bleu glacier
    avec une pierre runique centrale violet légendaire (#9E7AFF) retenue."""
    clair = idx["acier_clair"]
    fer = idx["fer"]
    glacier = idx["glacier"]
    legendaire = idx["legendaire"]

    z_c = 0.378
    centre = point_torse(z_c, 0.0, 0.022)
    norm = normale_torse(z_c, 0.0).normalized()
    droite = Vector((1.0, 0.0, 0.0))
    haut = droite.cross(norm).normalized()
    if haut.z < 0.0:
        haut = -haut

    def _pt(u: float, v: float, d: float) -> Vector:
        return centre + droite * u + haut * v + norm * d

    def _octogone(rx: float, rz: float, d: float) -> list[Vector]:
        facteur = 1.0 / math.cos(math.pi / 8.0)
        pts = []
        for k in range(8):
            ang = (2 * k + 1) * math.pi / 8.0
            pts.append(_pt(rx * math.cos(ang) * facteur, rz * math.sin(ang) * facteur, d))
        return pts

    # 1. Cadre octogonal forgé en acier givré clair (base ancrée à -0,013 dans la paroi du plastron).
    ajouter_loft_ferme(
        bm,
        [
            _octogone(0.064, 0.076, -0.013),
            _octogone(0.060, 0.072, +0.008),
            _octogone(0.052, 0.062, +0.014),
        ],
        clair,
        mat_par_bande=[fer, clair],
        mat_cap_haut=fer,
    )

    # 2. Rune nordique géométrique inventée en bleu glacier gravée en relief sur le fond sombre.
    traits_runes = (
        ((0.0, +0.025), (0.0, +0.054), 0.009),
        ((0.0, -0.054), (0.0, -0.025), 0.009),
        ((0.0, +0.024), (+0.036, +0.044), 0.008),
        ((0.0, +0.024), (-0.036, +0.044), 0.008),
        ((0.0, -0.024), (+0.036, -0.044), 0.008),
        ((0.0, -0.024), (-0.036, -0.044), 0.008),
    )
    for (u0, v0), (u1, v1), larg in traits_runes:
        ajouter_barre_3d(
            bm,
            _pt(u0, v0, 0.0155),
            _pt(u1, v1, 0.0155),
            norm,
            larg,
            0.006,
            glacier,
            depassement=0.002,
        )

    # 3. Sertissage losange en acier clair + pierre runique centrale violet légendaire (#9E7AFF).
    def _losange(rx: float, rz: float, d: float) -> list[Vector]:
        return [
            _pt(0.0, -rz, d),
            _pt(+rx, 0.0, d),
            _pt(0.0, +rz, d),
            _pt(-rx, 0.0, d),
        ]

    ajouter_loft_ferme(bm, [_losange(0.022, 0.030, 0.012), _losange(0.019, 0.026, 0.017)], clair)
    ajouter_loft_ferme(bm, [_losange(0.014, 0.021, 0.016), _losange(0.008, 0.013, 0.022)], legendaire)


def _point_epaule(
    courbe_u: tuple[tuple[float, float, float, float, float], ...],
    ui: int,
    v: float,
    signe_x: float,
) -> tuple[Vector, Vector]:
    """Point et normale sortante exacts sur la surface externe d'une lame d'épaulière."""
    ax, zc, hy, chute, recul = courbe_u[ui]
    tu = ui / max(1, len(courbe_u) - 1)
    y = v * hy + recul
    x = signe_x * (ax - 0.022 * (v * v) * (0.35 + 0.65 * tu))
    z = zc - chute * (abs(v) ** 1.45)
    n_loc = Vector((signe_x * (0.24 + 0.70 * tu), 0.26 * v, 0.94 - 0.66 * tu)).normalized()
    return Vector((x, y, z)), n_loc


def _grille_epaule_courbe(
    courbe_u: tuple[tuple[float, float, float, float, float], ...],
    signe_x: float,
    epaisseur: float,
    nb_v: int = 5,
) -> tuple[list[list[Vector]], list[list[Vector]]]:
    """Génère les grilles externe et interne d'une lame d'épaulière forgée courbée et creuse.

    `courbe_u` liste `(abs_x, z_crete, demi_largeur_y, chute_bord_z, recul_y)` de l'intérieur
    vers l'extérieur de l'épaule.
    """
    vs = _lin(-1.0, 1.0, nb_v)
    ext, intr = [], []
    for ui in range(len(courbe_u)):
        re, ri = [], []
        for v in vs:
            p_ext, n_loc = _point_epaule(courbe_u, ui, v, signe_x)
            re.append(p_ext)
            ri.append(p_ext - n_loc * epaisseur)
        ext.append(re)
        intr.append(ri)
    return ext, intr


def _construire_epauliere_gauche_crete(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Épaulière gauche (-X) nettement détachée du torse : double lame forgée courbée et
    crête de fer forgé culminant à 0,650 m (plus compacte que le plastron)."""
    acier = idx["acier"]
    clair = idx["acier_clair"]
    fer = idx["fer"]
    cuir = idx["cuir"]

    # 1. Coque supérieure forgée (X ∈ [-0,328 ; -0,184], Y ∈ [-0,108 ; +0,108], Z ∈ [0,460 ; 0,596]).
    courbe_sup = (
        (0.184, 0.578, 0.088, 0.022, 0.000),
        (0.234, 0.596, 0.104, 0.032, 0.003),
        (0.288, 0.546, 0.108, 0.030, 0.007),
        (0.328, 0.462, 0.100, 0.024, 0.010),
    )
    ext_s, int_s = _grille_epaule_courbe(courbe_sup, -1.0, 0.014, nb_v=5)
    ajouter_coque_epaisse(bm, ext_s, int_s, acier, cuir, clair, ferme_u=False)

    # 2. Seconde lame articulée inférieure en fer forgé froid (Z ∈ [0,362 ; 0,482]).
    courbe_inf = (
        (0.284, 0.482, 0.092, 0.020, 0.006),
        (0.318, 0.426, 0.096, 0.022, 0.010),
        (0.344, 0.362, 0.088, 0.018, 0.012),
    )
    ext_i, int_i = _grille_epaule_courbe(courbe_inf, -1.0, 0.013, nb_v=4)
    ajouter_coque_epaisse(bm, ext_i, int_i, fer, cuir, clair, ferme_u=False)

    # 3. Crête sommitale unique de fer forgé courbée le long de l'arête centrale (culmine à Z = 0,650).
    stations_crete = (
        # (x_base, z_base, x_haut, z_haut, demi_y_bas, demi_y_haut)
        (-0.190, 0.574, -0.200, 0.620, 0.016, 0.008),
        (-0.234, 0.592, -0.250, 0.646, 0.019, 0.009),
        (-0.282, 0.544, -0.304, 0.606, 0.017, 0.008),
        (-0.320, 0.468, -0.340, 0.506, 0.014, 0.006),
    )
    anneaux_crete = []
    for xb, zb, xh, zh, hyb, hyh in stations_crete:
        anneaux_crete.append(
            [
                Vector((xb, -hyb, zb)),
                Vector((xb, +hyb, zb)),
                Vector((xh, +hyh, zh)),
                Vector((xh, -hyh, zh)),
            ]
        )
    ajouter_loft_ferme(
        bm,
        anneaux_crete,
        fer,
        mat_par_bande=[fer, clair, fer],
        mat_cap_bas=fer,
        mat_cap_haut=clair,
    )
    # Fil d'arête supérieur en acier clair sur la crête forgée (culmine à Z = 0,650).
    for k in range(len(stations_crete) - 1):
        p0 = Vector((stations_crete[k][2], 0.0, stations_crete[k][3]))
        p1 = Vector((stations_crete[k + 1][2], 0.0, stations_crete[k + 1][3]))
        ajouter_barre_3d(bm, p0, p1, Vector((-0.5, 0.0, 0.86)), 0.014, 0.008, clair)

    # 4. Trois rivets forgés en acier clair posés exactement sur la surface externe des lames.
    for courbe_r, ui_r, v_r in ((courbe_sup, 1, -0.82), (courbe_sup, 2, -0.82), (courbe_inf, 1, -0.78)):
        pos, nrm = _point_epaule(courbe_r, ui_r, v_r, -1.0)
        ajouter_rivet_forge(bm, pos, nrm, 0.010, 0.007, clair)

    # 5. Sangles de cuir sombre avant/arrière et boucle en acier clair arrimant l'épaulière au plastron.
    p_s_av0, _ = _point_epaule(courbe_sup, 1, -0.94, -1.0)
    p_s_av1 = point_torse(0.456, math.radians(-44.0), 0.026)
    ajouter_barre_3d(bm, p_s_av0, p_s_av1, Vector((-0.3, -0.9, 0.2)), 0.026, 0.011, cuir, depassement=0.008)
    ajouter_boucle_ouverte(
        bm,
        (p_s_av0 + p_s_av1) * 0.5 + Vector((0.0, -0.006, 0.0)),
        (p_s_av1 - p_s_av0).normalized(),
        Vector((-0.3, -0.9, 0.2)),
        0.036,
        0.034,
        0.011,
        0.007,
        clair,
    )
    p_s_ar0, _ = _point_epaule(courbe_sup, 1, +0.94, -1.0)
    p_s_ar1 = point_torse(0.468, math.radians(-136.0), 0.025)
    ajouter_barre_3d(bm, p_s_ar0, p_s_ar1, Vector((-0.3, +0.9, 0.2)), 0.024, 0.010, cuir, depassement=0.008)


def _construire_epauliere_droite_lames(bm: bmesh.types.BMesh, idx: dict[str, int]) -> None:
    """Épaulière droite (+X, côté caméra 3/4) plus nerveuse et compacte : trois lames forgées
    étagées, nervure centrale en acier clair, sangles de cuir à boucle et rivets forgés."""
    acier = idx["acier"]
    clair = idx["acier_clair"]
    fer = idx["fer"]
    cuir = idx["cuir"]
    glacier = idx["glacier"]

    # 1. Calotte supérieure forgée (X ∈ [+0,184 ; +0,300], Z ∈ [0,500 ; 0,594]).
    courbe_1 = (
        (0.184, 0.568, 0.084, 0.020, 0.000),
        (0.242, 0.594, 0.098, 0.028, 0.003),
        (0.300, 0.506, 0.098, 0.024, 0.007),
    )
    ext_1, int_1 = _grille_epaule_courbe(courbe_1, +1.0, 0.013, nb_v=5)
    ajouter_coque_epaisse(bm, ext_1, int_1, acier, cuir, clair, ferme_u=False)

    # 2. Lame médiane forgée étagée (X ∈ [+0,268 ; +0,324], Z ∈ [0,426 ; 0,518]).
    courbe_2 = (
        (0.268, 0.518, 0.088, 0.018, 0.006),
        (0.300, 0.472, 0.092, 0.020, 0.009),
        (0.324, 0.426, 0.086, 0.018, 0.011),
    )
    ext_2, int_2 = _grille_epaule_courbe(courbe_2, +1.0, 0.012, nb_v=4)
    ajouter_coque_epaisse(bm, ext_2, int_2, fer, cuir, clair, ferme_u=False)

    # 3. Lame basse articulée (X ∈ [+0,298 ; +0,336], Z ∈ [0,350 ; 0,438]).
    courbe_3 = (
        (0.298, 0.438, 0.080, 0.016, 0.010),
        (0.320, 0.394, 0.082, 0.016, 0.012),
        (0.336, 0.350, 0.074, 0.014, 0.014),
    )
    ext_3, int_3 = _grille_epaule_courbe(courbe_3, +1.0, 0.012, nb_v=4)
    ajouter_coque_epaisse(bm, ext_3, int_3, acier, cuir, clair, ferme_u=False)

    # 4. Nervure forgée centrale en acier clair liant les trois lames + fin chevron glacier.
    pts_nervure = (
        _point_epaule(courbe_1, 0, 0.0, +1.0)[0] + Vector((0.002, 0.0, 0.004)),
        _point_epaule(courbe_1, 1, 0.0, +1.0)[0] + Vector((0.004, 0.0, 0.004)),
        _point_epaule(courbe_1, 2, 0.0, +1.0)[0] + Vector((0.004, 0.0, 0.003)),
        _point_epaule(courbe_2, 2, 0.0, +1.0)[0] + Vector((0.004, 0.0, 0.002)),
        _point_epaule(courbe_3, 2, 0.0, +1.0)[0] + Vector((0.004, 0.0, 0.002)),
    )
    for k in range(len(pts_nervure) - 1):
        ajouter_barre_3d(
            bm,
            pts_nervure[k],
            pts_nervure[k + 1],
            Vector((0.7, 0.0, 0.7)),
            0.018,
            0.011,
            clair,
        )
    # Fin chevron runique bleu glacier posé sur la calotte supérieure (+X).
    p_ch_g, n_ch_g = _point_epaule(courbe_1, 1, -0.45, +1.0)
    p_ch_d, n_ch_d = _point_epaule(courbe_1, 1, +0.45, +1.0)
    p_ch_p, n_ch_p = _point_epaule(courbe_1, 2, 0.0, +1.0)
    ajouter_barre_3d(bm, p_ch_g + n_ch_g * 0.003, p_ch_p + n_ch_p * 0.003, (n_ch_g + n_ch_p).normalized(), 0.008, 0.006, glacier)
    ajouter_barre_3d(bm, p_ch_d + n_ch_d * 0.003, p_ch_p + n_ch_p * 0.003, (n_ch_d + n_ch_p).normalized(), 0.008, 0.006, glacier)

    # 5. Trois rivets forgés alignés exactement sur la tranche avant des trois lames.
    for courbe_r, ui_r, v_r in ((courbe_1, 1, -0.82), (courbe_2, 1, -0.78), (courbe_3, 1, -0.78)):
        pos, nrm = _point_epaule(courbe_r, ui_r, v_r, +1.0)
        ajouter_rivet_forge(bm, pos, nrm, 0.010, 0.007, clair)

    # 6. Sangles de cuir sombre avant/arrière et boucle ouverte en acier clair reliant au plastron.
    p_s1_a, _ = _point_epaule(courbe_1, 1, -0.94, +1.0)
    p_s1_b = point_torse(0.456, math.radians(+44.0), 0.026)
    ajouter_barre_3d(bm, p_s1_a, p_s1_b, Vector((0.3, -0.9, 0.2)), 0.026, 0.011, cuir, depassement=0.008)
    ajouter_boucle_ouverte(
        bm,
        (p_s1_a + p_s1_b) * 0.5 + Vector((0.0, -0.006, 0.0)),
        (p_s1_b - p_s1_a).normalized(),
        Vector((0.3, -0.9, 0.2)),
        0.036,
        0.034,
        0.011,
        0.007,
        clair,
    )
    p_s2_a, _ = _point_epaule(courbe_1, 1, +0.94, +1.0)
    p_s2_b = point_torse(0.468, math.radians(+136.0), 0.025)
    ajouter_barre_3d(bm, p_s2_a, p_s2_b, Vector((0.3, +0.9, 0.2)), 0.024, 0.010, cuir, depassement=0.008)


def _configurer_apercu_workbench() -> None:
    """Configure Workbench pour un aperçu trois quarts net, lumineux et contrasté."""
    shading = getattr(getattr(bpy.context.scene, "display", None), "shading", None)
    if shading is None:
        return
    for attr, valeur in (
        ("light", "STUDIO"),
        ("color_type", "MATERIAL"),
        ("show_cavity", True),
        ("cavity_type", "BOTH"),
        ("cavity_ridge_factor", 0.85),
        ("cavity_valley_factor", 0.95),
        ("show_shadows", True),
    ):
        if hasattr(shading, attr):
            try:
                setattr(shading, attr, valeur)
            except (AttributeError, TypeError, ValueError):
                pass


def construire_harnois() -> bpy.types.Object:
    """Assemble le Harnois des tempêtes dans un maillage fermé prêt pour Unity 6."""
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    materiaux, idx = _creer_palette()
    bm = bmesh.new()

    _construire_plastron_creux(bm, idx)
    _construire_gorgerin_et_fourrure(bm, idx)
    _construire_braconniere_ceinture_tassettes(bm, idx)
    _construire_medaillon_runique(bm, idx)
    _construire_epauliere_gauche_crete(bm, idx)
    _construire_epauliere_droite_lames(bm, idx)

    mesh = bpy.data.meshes.new("HarnoisDesTempetes")
    for mat in materiaux:
        mesh.materials.append(mat)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    # Contrôle local du budget de triangles avant normalisation.
    mesh.calc_loop_triangles()
    nb_tris = len(mesh.loop_triangles)
    if nb_tris <= 0 or nb_tris > BUDGET_TRIANGLES_MAX:
        raise RuntimeError(
            f"HarnoisDesTempetes hors budget triangles : {nb_tris} (max {BUDGET_TRIANGLES_MAX})"
        )

    obj = bpy.data.objects.new("HarnoisDesTempetes", mesh)
    scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    _configurer_apercu_workbench()
    return obj


if __name__ == "__main__":
    construire_harnois()
