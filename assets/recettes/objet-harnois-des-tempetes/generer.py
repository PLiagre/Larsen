"""Génération procédurale Blender 5.2 LTS du « Harnois des tempêtes ».

Armure de poitrine et d'épaulières massives d'esprit épique nordique dans un
futur en ruine (identité originale Larsen, emplacement `armure`, rareté
légendaire, 2 couches) :
- plastron à plaques anguleuses en acier ardoise sombre avec bordures en acier
  brossé froid, gorgerin haut et tassettes blindées posées au sol (`Z = 0`) ;
- grille de baffle centrale gravée de motifs runiques géométriques, rétroéclairée
  en bleu glacier avec noyau acoustique violet-indigo légendaire (`#9E7AFF`) ;
- deux condensateurs cylindriques cryo-acoustiques inclinés sur les clavicules,
  reliés par des conduits au dissipateur dorsal à ailettes ;
- épaulières asymétriques massives : côté gauche (`-X`) surmonté d'une crête de
  quatre ailettes de dissipateur d'amplificateur atteignant 0,65 m ; côté droit
  (`+X`) en lames superposées à trois ailettes, sangles croisées en cuir brut
  très sombre et résonateur cryo-acoustique latéral.

Contraintes respectées :
- face avant `-Y`, pivot centré au sol `Z = 0`, hauteur cible ~0,65 m ;
- budget strict ≤ 3 000 triangles (classe `objet`, marge confortable avant LODs) ;
- matières Principled BSDF convertibles URP Lit, strictement hors de la plage
  du danger (`H ∈ [345°, 47°]` avec `S ≥ 0,45` et `V ≥ 0,25`) en linéaire comme
  en sRGB.
"""

from __future__ import annotations

import colorsys
import math

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector


BUDGET_TRIANGLES_MAX = 3000


# ------------------------------------------------------------------ matériaux
def _lineaire_vers_srgb(c: float) -> float:
    c = min(max(float(c), 0.0), 1.0)
    if c <= 0.0031308:
        return 12.92 * c
    return 1.055 * (c ** (1.0 / 2.4)) - 0.055


def _verifier_couleur_hors_danger(nom: str, rgb_lin: tuple[float, float, float]) -> None:
    """Vérifie qu'une couleur (linéaire Blender et équivalent sRGB Unity) reste
    strictement hors de la zone réservée au danger ennemi."""
    variantes = (
        ("linéaire", rgb_lin),
        ("sRGB", tuple(_lineaire_vers_srgb(c) for c in rgb_lin)),
    )
    for espace, rgb in variantes:
        r, g, b = (min(max(float(c), 0.0), 1.0) for c in rgb)
        h, s, v = colorsys.rgb_to_hsv(r, g, b)
        teinte = h * 360.0
        dans_teinte_danger = teinte >= 345.0 or teinte <= 47.0
        if dans_teinte_danger and s >= 0.45 and v >= 0.25:
            raise ValueError(
                f"matériau `{nom}` ({espace}) empiète sur la couleur du danger : "
                f"H={teinte:.1f}°, S={s:.3f}, V={v:.3f}"
            )


def _creer_materiau(
    nom: str,
    base_rgb: tuple[float, float, float],
    *,
    metallique: float = 0.0,
    rugosite: float = 0.5,
    emission_rgb: tuple[float, float, float] | None = None,
    emission_force: float = 0.0,
) -> bpy.types.Material:
    _verifier_couleur_hors_danger(nom, base_rgb)
    if emission_rgb is not None and emission_force > 0.0:
        _verifier_couleur_hors_danger(f"{nom} (émission)", emission_rgb)

    mat = bpy.data.materials.new(name=nom)
    try:
        mat.use_nodes = True
    except Exception:
        pass

    # Couleurs d'aperçu Workbench pour un rendu 3/4 fidèle dès le contrôle CTO.
    mat.diffuse_color = (base_rgb[0], base_rgb[1], base_rgb[2], 1.0)
    mat.metallic = metallique
    mat.roughness = rugosite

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
        bsdf.inputs["Metallic"].default_value = metallique
        bsdf.inputs["Roughness"].default_value = rugosite

        if emission_rgb is not None and emission_force > 0.0:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (
                    emission_rgb[0], emission_rgb[1], emission_rgb[2], 1.0
                )
            elif "Emission" in bsdf.inputs:
                bsdf.inputs["Emission"].default_value = (
                    emission_rgb[0], emission_rgb[1], emission_rgb[2], 1.0
                )
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_force
        else:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (0.0, 0.0, 0.0, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = 0.0

    return mat


def _creer_palette() -> tuple[list[bpy.types.Material], dict[str, int]]:
    """Palette sombre et froide : acier ardoise, acier brossé froid, fer patiné
    très désaturé, cuir brut sombre, émissifs violet-indigo (#9E7AFF) et bleu glacier."""
    definitions = (
        ("AcierArdoise", (0.095, 0.125, 0.170), 0.78, 0.42, None, 0.0),
        ("AcierBrosseClair", (0.260, 0.310, 0.390), 0.88, 0.28, None, 0.0),
        ("FerPatine", (0.055, 0.048, 0.044), 0.62, 0.68, None, 0.0),
        ("CuirBrutSombre", (0.032, 0.028, 0.026), 0.04, 0.82, None, 0.0),
        ("EmissionLegendaireViolet", (0.350, 0.200, 0.980), 0.15, 0.18, (0.350, 0.200, 0.980), 1.8),
        ("EmissionBleuGlacier", (0.140, 0.580, 0.960), 0.10, 0.15, (0.140, 0.580, 0.960), 1.6),
    )
    materiaux: list[bpy.types.Material] = []
    indices: dict[str, int] = {}
    for idx, (nom, base, met, rug, emi, force) in enumerate(definitions):
        materiaux.append(
            _creer_materiau(
                nom,
                base,
                metallique=met,
                rugosite=rug,
                emission_rgb=emi,
                emission_force=force,
            )
        )
        indices[nom] = idx
    return materiaux, indices


# ----------------------------------------------------------- primitives bmesh
def _matrice_transformation(
    centre: tuple[float, float, float] | Vector,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> Matrix:
    return Matrix.Translation(Vector(centre)) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()


def _creer_face(bm: bmesh.types.BMesh, sommets: list[bmesh.types.BMVert], mat_idx: int) -> None:
    face = bm.faces.new(sommets)
    face.material_index = mat_idx
    face.smooth = False


def ajouter_lofte_ferme(
    bm: bmesh.types.BMesh,
    anneaux: list[list[Vector]],
    mat_idx: int,
    *,
    boucher_bas: bool = True,
    boucher_haut: bool = True,
) -> None:
    """Volume fermé en empilant des anneaux de même cardinalité (ordre trigonométrique)."""
    if len(anneaux) < 2:
        raise ValueError("un loft fermé demande au moins 2 anneaux")
    n = len(anneaux[0])
    grilles = [[bm.verts.new(p) for p in anneau] for anneau in anneaux]
    for r in range(len(grilles) - 1):
        a0 = grilles[r]
        a1 = grilles[r + 1]
        for i in range(n):
            j = (i + 1) % n
            _creer_face(bm, [a0[i], a0[j], a1[j], a1[i]], mat_idx)
    if boucher_bas:
        _creer_face(bm, list(reversed(grilles[0])), mat_idx)
    if boucher_haut:
        _creer_face(bm, grilles[-1], mat_idx)


def ajouter_boite(
    bm: bmesh.types.BMesh,
    centre: tuple[float, float, float] | Vector,
    taille: tuple[float, float, float],
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    mat_idx: int = 0,
) -> None:
    """Parallélépipède fermé centré en `centre`, orienté par `rot_euler`."""
    hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
    xf = _matrice_transformation(centre, rot_euler)
    bas = [
        xf @ Vector((-hx, -hy, -hz)),
        xf @ Vector((+hx, -hy, -hz)),
        xf @ Vector((+hx, +hy, -hz)),
        xf @ Vector((-hx, +hy, -hz)),
    ]
    haut = [
        xf @ Vector((-hx, -hy, +hz)),
        xf @ Vector((+hx, -hy, +hz)),
        xf @ Vector((+hx, +hy, +hz)),
        xf @ Vector((-hx, +hy, +hz)),
    ]
    ajouter_lofte_ferme(bm, [bas, haut], mat_idx)


def ajouter_cylindre(
    bm: bmesh.types.BMesh,
    rayon_bas: float,
    rayon_haut: float,
    hauteur: float,
    segments: int,
    centre: tuple[float, float, float] | Vector,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    mat_idx: int = 0,
) -> None:
    """Cylindre ou tronc de cône fermé le long de son axe local Z."""
    xf = _matrice_transformation(centre, rot_euler)
    hz = hauteur * 0.5
    bas: list[Vector] = []
    haut: list[Vector] = []
    for i in range(segments):
        a = 2.0 * math.pi * i / segments
        ca, sa = math.cos(a), math.sin(a)
        bas.append(xf @ Vector((rayon_bas * ca, rayon_bas * sa, -hz)))
        haut.append(xf @ Vector((rayon_haut * ca, rayon_haut * sa, +hz)))
    ajouter_lofte_ferme(bm, [bas, haut], mat_idx)


def ajouter_anneau(
    bm: bmesh.types.BMesh,
    rayon_int: float,
    rayon_ext: float,
    hauteur: float,
    segments: int,
    centre: tuple[float, float, float] | Vector,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    mat_idx: int = 0,
    *,
    rayon_ext_haut: float | None = None,
    rayon_int_haut: float | None = None,
) -> None:
    """Anneau creux fermé autour de son axe local Z (cadres de baffle et bagues)."""
    r_ext_h = rayon_ext if rayon_ext_haut is None else rayon_ext_haut
    r_int_h = rayon_int if rayon_int_haut is None else rayon_int_haut
    xf = _matrice_transformation(centre, rot_euler)
    hz = hauteur * 0.5

    ib, eb, et, it = [], [], [], []
    for i in range(segments):
        a = 2.0 * math.pi * i / segments
        ca, sa = math.cos(a), math.sin(a)
        ib.append(bm.verts.new(xf @ Vector((rayon_int * ca, rayon_int * sa, -hz))))
        eb.append(bm.verts.new(xf @ Vector((rayon_ext * ca, rayon_ext * sa, -hz))))
        et.append(bm.verts.new(xf @ Vector((r_ext_h * ca, r_ext_h * sa, +hz))))
        it.append(bm.verts.new(xf @ Vector((r_int_h * ca, r_int_h * sa, +hz))))

    for i in range(segments):
        j = (i + 1) % segments
        _creer_face(bm, [eb[i], eb[j], et[j], et[i]], mat_idx)
        _creer_face(bm, [it[i], it[j], ib[j], ib[i]], mat_idx)
        _creer_face(bm, [et[i], et[j], it[j], it[i]], mat_idx)
        _creer_face(bm, [ib[i], ib[j], eb[j], eb[i]], mat_idx)


def ajouter_arche_epaisse(
    bm: bmesh.types.BMesh,
    rayon_int: float,
    rayon_ext: float,
    hauteur: float,
    angle_debut: float,
    angle_fin: float,
    segments: int,
    centre: tuple[float, float, float] | Vector,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    mat_idx: int = 0,
    *,
    echelle_haut: float = 1.0,
) -> None:
    """Arc blindé épais fermé, balayant le plan local XY sur `hauteur` en Z."""
    if angle_fin < angle_debut:
        angle_debut, angle_fin = angle_fin, angle_debut
    xf = _matrice_transformation(centre, rot_euler)
    hz = hauteur * 0.5

    ib, eb, et, it = [], [], [], []
    for i in range(segments + 1):
        t = i / segments
        a = angle_debut + (angle_fin - angle_debut) * t
        ca, sa = math.cos(a), math.sin(a)
        ib.append(bm.verts.new(xf @ Vector((rayon_int * ca, rayon_int * sa, -hz))))
        eb.append(bm.verts.new(xf @ Vector((rayon_ext * ca, rayon_ext * sa, -hz))))
        et.append(bm.verts.new(xf @ Vector((rayon_ext * echelle_haut * ca, rayon_ext * echelle_haut * sa, +hz))))
        it.append(bm.verts.new(xf @ Vector((rayon_int * echelle_haut * ca, rayon_int * echelle_haut * sa, +hz))))

    for i in range(segments):
        j = i + 1
        _creer_face(bm, [eb[i], eb[j], et[j], et[i]], mat_idx)
        _creer_face(bm, [it[i], it[j], ib[j], ib[i]], mat_idx)
        _creer_face(bm, [et[i], et[j], it[j], it[i]], mat_idx)
        _creer_face(bm, [ib[i], ib[j], eb[j], eb[i]], mat_idx)

    _creer_face(bm, [ib[0], eb[0], et[0], it[0]], mat_idx)
    _creer_face(bm, [it[-1], et[-1], eb[-1], ib[-1]], mat_idx)


def ajouter_plaque_extrudee(
    bm: bmesh.types.BMesh,
    contour_2d: list[tuple[float, float]],
    epaisseur: float,
    centre: tuple[float, float, float] | Vector,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
    mat_idx: int = 0,
    *,
    biseau: float = 0.0,
    biseau_y: float = 0.0,
    bombe: float = 0.0,
    courbure_x: float = 0.0,
) -> None:
    """Plaque d'armure forgée (contour CCW dans le plan local XZ, face avant `-Y`)."""
    n = len(contour_2d)
    xf = _matrice_transformation(centre, rot_euler)
    y_av = -epaisseur * 0.5
    y_ar = +epaisseur * 0.5

    pf = [bm.verts.new(xf @ Vector((u, y_av + courbure_x * u * u, v))) for u, v in contour_2d]
    pb = [bm.verts.new(xf @ Vector((u, y_ar + courbure_x * u * u, v))) for u, v in contour_2d]

    for i in range(n):
        j = (i + 1) % n
        _creer_face(bm, [pf[i], pb[i], pb[j], pf[j]], mat_idx)

    if biseau > 0.0:
        uc = sum(u for u, _ in contour_2d) / n
        vc = sum(v for _, v in contour_2d) / n
        pi = []
        for u, v in contour_2d:
            ui = uc + (u - uc) * (1.0 - biseau)
            vi = vc + (v - vc) * (1.0 - biseau)
            pi.append(bm.verts.new(xf @ Vector((ui, y_av - biseau_y + courbure_x * ui * ui, vi))))
        cf = bm.verts.new(xf @ Vector((uc, y_av - biseau_y - bombe + courbure_x * uc * uc, vc)))
        cb = bm.verts.new(xf @ Vector((uc, y_ar + courbure_x * uc * uc, vc)))
        for i in range(n):
            j = (i + 1) % n
            _creer_face(bm, [cf, pi[i], pi[j]], mat_idx)
            _creer_face(bm, [pi[i], pf[i], pf[j], pi[j]], mat_idx)
            _creer_face(bm, [cb, pb[j], pb[i]], mat_idx)
    elif abs(courbure_x) > 1e-6 or abs(bombe) > 1e-6:
        uc = sum(u for u, _ in contour_2d) / n
        vc = sum(v for _, v in contour_2d) / n
        cf = bm.verts.new(xf @ Vector((uc, y_av - bombe + courbure_x * uc * uc, vc)))
        cb = bm.verts.new(xf @ Vector((uc, y_ar + courbure_x * uc * uc, vc)))
        for i in range(n):
            j = (i + 1) % n
            _creer_face(bm, [cf, pf[i], pf[j]], mat_idx)
            _creer_face(bm, [cb, pb[j], pb[i]], mat_idx)
    else:
        _creer_face(bm, pf, mat_idx)
        _creer_face(bm, list(reversed(pb)), mat_idx)


def ajouter_pave_oriente(
    bm: bmesh.types.BMesh,
    p0: tuple[float, float, float] | Vector,
    p1: tuple[float, float, float] | Vector,
    largeur: float,
    epaisseur: float,
    mat_idx: int,
    *,
    normale_ref: tuple[float, float, float] = (0.0, -1.0, 0.0),
    depassement: float = 0.0,
) -> None:
    """Barre, sangle ou entretoise reliant deux points 3D avec section rectangulaire."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    axe = v1 - v0
    longueur = axe.length
    if longueur < 1e-5:
        return
    t = axe / longueur
    ref = Vector(normale_ref).normalized()
    if abs(t.dot(ref)) > 0.95:
        ref = Vector((0.0, 0.0, 1.0)) if abs(t.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    cote = t.cross(ref).normalized()
    norm = cote.cross(t).normalized()

    p_deb = v0 - t * depassement
    p_fin = v1 + t * depassement
    hw = largeur * 0.5
    he = epaisseur * 0.5

    def _section(pt: Vector) -> list[Vector]:
        return [
            pt - cote * hw - norm * he,
            pt + cote * hw - norm * he,
            pt + cote * hw + norm * he,
            pt - cote * hw + norm * he,
        ]

    ajouter_lofte_ferme(bm, [_section(p_deb), _section(p_fin)], mat_idx)


def ajouter_tube_courbe(
    bm: bmesh.types.BMesh,
    points: list[Vector],
    rayon: float,
    segments: int,
    mat_idx: int,
) -> None:
    """Conduit cylindrique balayé le long d'une ligne brisée par transport parallèle."""
    if len(points) < 2:
        return
    anneaux: list[list[Vector]] = []
    u_prec: Vector | None = None
    for idx, pt in enumerate(points):
        if idx == 0:
            tang = (points[1] - points[0]).normalized()
        elif idx == len(points) - 1:
            tang = (points[-1] - points[-2]).normalized()
        else:
            t_av = (points[idx] - points[idx - 1]).normalized()
            t_ap = (points[idx + 1] - points[idx]).normalized()
            somme = t_av + t_ap
            tang = somme.normalized() if somme.length > 1e-5 else t_ap

        if u_prec is None:
            ref = Vector((0.0, 0.0, 1.0)) if abs(tang.z) < 0.9 else Vector((1.0, 0.0, 0.0))
            u = tang.cross(ref).normalized()
        else:
            proj = u_prec - tang * u_prec.dot(tang)
            if proj.length < 1e-5:
                ref = Vector((0.0, 0.0, 1.0)) if abs(tang.z) < 0.9 else Vector((1.0, 0.0, 0.0))
                u = tang.cross(ref).normalized()
            else:
                u = proj.normalized()
        v = tang.cross(u).normalized()
        u_prec = u

        anneau = []
        for k in range(segments):
            a = 2.0 * math.pi * k / segments
            anneau.append(pt + (u * math.cos(a) + v * math.sin(a)) * rayon)
        anneaux.append(anneau)

    ajouter_lofte_ferme(bm, anneaux, mat_idx)


# ---------------------------------------------- construction du Harnois
def _construire_torse_et_tassettes(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Corps interne blindé, ceinture en cuir brut, tassettes posées à Z = 0,
    plaques pectorales anguleuses et gorgerin haut."""
    acier = mats["AcierArdoise"]
    clair = mats["AcierBrosseClair"]
    fer = mats["FerPatine"]
    cuir = mats["CuirBrutSombre"]

    # 1. Coque structurelle interne du torse (silhouette héroïque en V).
    sections_torse = (
        # (z, rx, ry_avant, ry_arriere)
        (0.075, 0.145, 0.105, 0.100),
        (0.175, 0.168, 0.125, 0.115),
        (0.305, 0.215, 0.155, 0.135),
        (0.435, 0.238, 0.145, 0.130),
        (0.495, 0.195, 0.105, 0.100),
        (0.510, 0.085, 0.075, 0.075),
    )
    anneaux_torse: list[list[Vector]] = []
    segs_torse = 10
    for z, rx, ry_av, ry_ar in sections_torse:
        anneau = []
        for i in range(segs_torse):
            a = 2.0 * math.pi * i / segs_torse
            ca, sa = math.cos(a), math.sin(a)
            ry = ry_av if sa < 0.0 else ry_ar
            anneau.append(Vector((rx * ca, ry * sa, z)))
        anneaux_torse.append(anneau)
    ajouter_lofte_ferme(bm, anneaux_torse, cuir)

    # 2. Ceinture massive en cuir brut + boucle nordique en acier brossé.
    anneaux_ceinture: list[list[Vector]] = []
    for z in (0.074, 0.132):
        anneau = []
        for i in range(segs_torse):
            a = 2.0 * math.pi * i / segs_torse
            ca, sa = math.cos(a), math.sin(a)
            ry = 0.122 if sa < 0.0 else 0.116
            anneau.append(Vector((0.160 * ca, ry * sa, z)))
        anneaux_ceinture.append(anneau)
    ajouter_lofte_ferme(bm, anneaux_ceinture, cuir)

    ajouter_boite(bm, (0.0, -0.128, 0.103), (0.076, 0.024, 0.056), mat_idx=clair)
    ajouter_boite(bm, (0.0, -0.135, 0.103), (0.044, 0.016, 0.032), mat_idx=fer)

    # 3. Cinq tassettes blindées formant une base stable exactement posée à Z = 0,000.
    #    Plaque centrale avant (proue trapézoïdale inclinée vers l'avant).
    contour_proue = [
        (-0.032, -0.052),
        (+0.032, -0.052),
        (+0.046, +0.052),
        (-0.046, +0.052),
    ]
    ajouter_plaque_extrudee(
        bm, contour_proue, 0.024, (0.0, -0.132, 0.053),
        rot_euler=(math.radians(-10.0), 0.0, 0.0), mat_idx=acier,
    )
    # Bordure inférieure de la proue (assise nette sur Z = 0).
    ajouter_boite(
        bm, (0.0, -0.143, 0.008), (0.068, 0.028, 0.016),
        rot_euler=(math.radians(-10.0), 0.0, 0.0), mat_idx=clair,
    )

    #    Tassettes avant gauche/droite (évasées pour l'assise et la silhouette).
    contour_tassette = [
        (-0.068, -0.052),
        (+0.068, -0.052),
        (+0.056, +0.052),
        (-0.056, +0.052),
    ]
    for signe in (-1.0, 1.0):
        ajouter_plaque_extrudee(
            bm, contour_tassette, 0.024, (signe * 0.122, -0.098, 0.053),
            rot_euler=(math.radians(-10.0), 0.0, signe * math.radians(34.0)),
            mat_idx=acier,
        )
        ajouter_boite(
            bm, (signe * 0.130, -0.106, 0.008), (0.140, 0.028, 0.016),
            rot_euler=(math.radians(-10.0), 0.0, signe * math.radians(34.0)),
            mat_idx=clair,
        )
        # Tassettes arrière gauche/droite posées à Z = 0.
        ajouter_plaque_extrudee(
            bm, contour_tassette, 0.024, (signe * 0.106, +0.098, 0.053),
            rot_euler=(math.radians(+10.0), 0.0, signe * math.radians(-32.0)),
            mat_idx=acier,
        )
        ajouter_boite(
            bm, (signe * 0.114, +0.107, 0.008), (0.136, 0.026, 0.016),
            rot_euler=(math.radians(+10.0), 0.0, signe * math.radians(-32.0)),
            mat_idx=fer,
        )

    # 4. Plaque abdominale basse en chevron nordique sous le baffle.
    contour_abdo = [
        (0.0, -0.062),
        (+0.072, -0.036),
        (+0.112, +0.044),
        (0.0, +0.056),
        (-0.112, +0.044),
        (-0.072, -0.036),
    ]
    ajouter_plaque_extrudee(
        bm, contour_abdo, 0.028, (0.0, -0.146, 0.175),
        rot_euler=(math.radians(+10.0), 0.0, 0.0), mat_idx=acier,
        biseau=0.22, biseau_y=0.010, bombe=0.006,
    )
    for signe in (-1.0, 1.0):
        ajouter_pave_oriente(
            bm,
            (signe * 0.012, -0.156, 0.122),
            (signe * 0.106, -0.168, 0.214),
            largeur=0.016, epaisseur=0.012, mat_idx=clair,
        )

    # 5. Plaques pectorales anguleuses gauche/droite encadrant le baffle central.
    for signe in (-1.0, 1.0):
        if signe > 0:
            contour_pec = [
                (-0.064, -0.108),
                (+0.048, -0.088),
                (+0.082, +0.025),
                (+0.058, +0.112),
                (-0.038, +0.118),
                (-0.074, +0.015),
            ]
        else:
            contour_pec = [
                (-0.048, -0.088),
                (+0.064, -0.108),
                (+0.074, +0.015),
                (+0.038, +0.118),
                (-0.058, +0.112),
                (-0.082, +0.025),
            ]
        ajouter_plaque_extrudee(
            bm, contour_pec, 0.032, (signe * 0.132, -0.142, 0.342),
            rot_euler=(math.radians(-10.0), 0.0, signe * math.radians(22.0)),
            mat_idx=acier, biseau=0.20, biseau_y=0.010, bombe=0.008,
        )
        # Nervure oblique en acier brossé soulignant le volume pectoral.
        ajouter_pave_oriente(
            bm,
            (signe * 0.088, -0.172, 0.250),
            (signe * 0.195, -0.122, 0.420),
            largeur=0.018, epaisseur=0.012, mat_idx=clair,
        )

    # 6. Plaques latérales des flancs (deux lames superposées par côté).
    contour_flanc = [
        (-0.060, -0.036),
        (+0.060, -0.036),
        (+0.068, +0.036),
        (-0.068, +0.036),
    ]
    for signe in (-1.0, 1.0):
        ajouter_plaque_extrudee(
            bm, contour_flanc, 0.022, (signe * 0.212, -0.008, 0.285),
            rot_euler=(0.0, 0.0, signe * math.radians(90.0)), mat_idx=acier,
        )
        ajouter_plaque_extrudee(
            bm, contour_flanc, 0.020, (signe * 0.190, -0.006, 0.205),
            rot_euler=(0.0, 0.0, signe * math.radians(90.0)), mat_idx=fer,
        )

    # 7. Gorgerin haut massif (encolure blindée) + bordure acier brossé + mentonnière.
    ajouter_arche_epaisse(
        bm, 0.088, 0.118, 0.086,
        math.radians(-42.0), math.radians(222.0), 6,
        (0.0, 0.005, 0.514), mat_idx=acier, echelle_haut=1.12,
    )
    ajouter_arche_epaisse(
        bm, 0.095, 0.135, 0.018,
        math.radians(-44.0), math.radians(224.0), 6,
        (0.0, 0.005, 0.564), mat_idx=clair, echelle_haut=1.03,
    )
    # Garde-gorge avant plus bas pour l'échancrure nordique.
    contour_gorge = [
        (-0.072, -0.028),
        (+0.072, -0.028),
        (+0.090, +0.026),
        (-0.090, +0.026),
    ]
    ajouter_plaque_extrudee(
        bm, contour_gorge, 0.026, (0.0, -0.104, 0.478),
        rot_euler=(math.radians(+16.0), 0.0, 0.0), mat_idx=fer,
    )
    ajouter_boite(
        bm, (0.0, -0.114, 0.506), (0.178, 0.020, 0.014),
        rot_euler=(math.radians(+16.0), 0.0, 0.0), mat_idx=clair,
    )


def _construire_baffle_runique(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Grille de baffle octogonale centrale gravée de motifs runiques géométriques,
    membrane cryo bleu glacier et noyau légendaire violet-indigo (#9E7AFF)."""
    clair = mats["AcierBrosseClair"]
    fer = mats["FerPatine"]
    violet = mats["EmissionLegendaireViolet"]
    glacier = mats["EmissionBleuGlacier"]

    # Axe local Z du baffle orienté vers -Y (et légèrement vers le haut pour la caméra 3/4).
    centre = Vector((0.0, -0.168, 0.305))
    pitch = math.radians(-8.0)
    # Rx(+90° + pitch) envoie local +Z sur (0, -cos(pitch), -sin(pitch)) ≈ -Y, +Z.
    rot_baffle = (math.pi * 0.5 + pitch, 0.0, 0.0)
    xf = _matrice_transformation(centre, rot_baffle)

    # 1. Boîtier octogonal extérieur en fer patiné sombre.
    ajouter_anneau(
        bm, 0.082, 0.114, 0.044, 8, centre, rot_baffle, fer,
        rayon_ext_haut=0.104, rayon_int_haut=0.078,
    )
    # 2. Lunette intérieure chanfreinée en acier brossé clair.
    ajouter_anneau(
        bm, 0.070, 0.090, 0.020, 8, xf @ Vector((0.0, 0.0, 0.022)), rot_baffle, clair,
        rayon_ext_haut=0.084, rayon_int_haut=0.072,
    )
    # 3. Membrane cryo-acoustique bleu glacier encastrée dans le baffle.
    ajouter_cylindre(
        bm, 0.076, 0.072, 0.014, 8, xf @ Vector((0.0, 0.0, 0.004)), rot_baffle, glacier,
    )
    # 4. Noyau résonant central en violet-indigo légendaire (#9E7AFF).
    ajouter_cylindre(
        bm, 0.032, 0.020, 0.022, 8, xf @ Vector((0.0, 0.0, 0.016)), rot_baffle, violet,
    )

    # 5. Grille runique géométrique posée devant la membrane (local Z = +0,024).
    z_g = 0.024
    norm_baffle = tuple(xf.to_3x3() @ Vector((0.0, 0.0, 1.0)))
    # Tiges verticales haute et basse encadrant le noyau violet.
    ajouter_pave_oriente(
        bm, xf @ Vector((0.0, 0.030, z_g)), xf @ Vector((0.0, 0.076, z_g)),
        largeur=0.012, epaisseur=0.008, mat_idx=clair, normale_ref=norm_baffle,
    )
    ajouter_pave_oriente(
        bm, xf @ Vector((0.0, -0.076, z_g)), xf @ Vector((0.0, -0.030, z_g)),
        largeur=0.012, epaisseur=0.008, mat_idx=clair, normale_ref=norm_baffle,
    )
    # Quatre chevrons diagonaux formant une rune géométrique en losange foudroyant.
    sommets_losange = (
        Vector((0.0, 0.056, z_g)),
        Vector((0.052, 0.0, z_g)),
        Vector((0.0, -0.056, z_g)),
        Vector((-0.052, 0.0, z_g)),
    )
    for idx in range(4):
        p_a = xf @ sommets_losange[idx]
        p_b = xf @ sommets_losange[(idx + 1) % 4]
        ajouter_pave_oriente(
            bm, p_a, p_b, largeur=0.010, epaisseur=0.008, mat_idx=clair,
            normale_ref=norm_baffle, depassement=0.003,
        )

    # Quatre lamelles horizontales d'amplificateur sur les flancs du baffle.
    for sy in (-0.034, +0.034):
        for sx in (-1.0, 1.0):
            ajouter_pave_oriente(
                bm,
                xf @ Vector((sx * 0.026, sy, z_g - 0.002)),
                xf @ Vector((sx * 0.072, sy, z_g - 0.002)),
                largeur=0.008, epaisseur=0.007, mat_idx=fer, normale_ref=norm_baffle,
            )

    # Quatre boulons forgés d'angle sur le boîtier octogonal.
    for ang_deg in (45.0, 135.0, 225.0, 315.0):
        ang = math.radians(ang_deg)
        pos_boulon = xf @ Vector((0.095 * math.cos(ang), 0.095 * math.sin(ang), 0.022))
        ajouter_boite(bm, pos_boulon, (0.016, 0.016, 0.014), rot_baffle, mat_idx=clair)


def _construire_condensateurs_cryo(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Deux condensateurs cylindriques cryo-acoustiques sur les clavicules et leurs
    conduits arrière reliés au dissipateur dorsal."""
    acier = mats["AcierArdoise"]
    clair = mats["AcierBrosseClair"]
    fer = mats["FerPatine"]
    violet = mats["EmissionLegendaireViolet"]
    glacier = mats["EmissionBleuGlacier"]

    for signe in (-1.0, 1.0):
        base = Vector((signe * 0.140, -0.116, 0.422))
        # Inclinés vers l'avant (+18° en X -> -Y) et vers l'extérieur (±24° en Y -> ±X).
        rot = (math.radians(+18.0), signe * math.radians(24.0), 0.0)
        xf = _matrice_transformation(base, rot)
        norm_cap = tuple(xf.to_3x3() @ Vector((0.0, -1.0, 0.0)))

        # Embase blindée ancrée dans le haut du plastron.
        ajouter_cylindre(bm, 0.044, 0.039, 0.052, 8, xf @ Vector((0.0, 0.0, 0.002)), rot, fer)
        # Tube cryo-acoustique central émissif violet-indigo (#9E7AFF).
        ajouter_cylindre(bm, 0.030, 0.030, 0.114, 8, xf @ Vector((0.0, 0.0, 0.078)), rot, violet)
        # Trois bagues de confinement / bobines étagées laissant luire la colonne violette.
        ajouter_cylindre(bm, 0.040, 0.040, 0.014, 8, xf @ Vector((0.0, 0.0, 0.044)), rot, fer)
        ajouter_cylindre(bm, 0.042, 0.042, 0.016, 8, xf @ Vector((0.0, 0.0, 0.078)), rot, clair)
        ajouter_cylindre(bm, 0.040, 0.040, 0.014, 8, xf @ Vector((0.0, 0.0, 0.112)), rot, fer)
        # Deux arceaux de protection latéraux longeant le condensateur.
        for cote_x in (-0.036, +0.036):
            ajouter_pave_oriente(
                bm,
                xf @ Vector((cote_x, -0.006, 0.022)),
                xf @ Vector((cote_x, -0.006, 0.136)),
                largeur=0.010, epaisseur=0.010, mat_idx=acier, normale_ref=norm_cap,
            )
        # Chapeau isolateur sombre et borne cryo bleu glacier au sommet.
        ajouter_cylindre(bm, 0.038, 0.026, 0.024, 8, xf @ Vector((0.0, 0.0, 0.138)), rot, fer)
        ajouter_cylindre(bm, 0.021, 0.010, 0.022, 8, xf @ Vector((0.0, 0.0, 0.158)), rot, glacier)

        # Conduit blindé reliant l'embase du condensateur au collecteur dorsal.
        points_conduit = [
            Vector((signe * 0.140, -0.100, 0.436)),
            Vector((signe * 0.148, -0.022, 0.494)),
            Vector((signe * 0.118, +0.078, 0.486)),
            Vector((signe * 0.038, +0.150, 0.448)),
        ]
        ajouter_tube_courbe(bm, points_conduit, 0.015, 6, fer)


def _construire_epauliere_gauche_cretes(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Épaulière `-X` massive surmontée d'une crête de 4 ailettes de dissipateur
    d'amplificateur culminant à Z = 0,650 m."""
    acier = mats["AcierArdoise"]
    clair = mats["AcierBrosseClair"]
    fer = mats["FerPatine"]
    cuir = mats["CuirBrutSombre"]
    violet = mats["EmissionLegendaireViolet"]
    glacier = mats["EmissionBleuGlacier"]

    rot_arche = (math.pi * 0.5, 0.0, 0.0)
    centre_arc = Vector((-0.235, 0.0, 0.395))

    # 1. Manchon d'articulation interne en cuir brut très sombre.
    ajouter_cylindre(
        bm, 0.095, 0.088, 0.140, 8, (-0.232, 0.0, 0.415),
        rot_euler=(0.0, math.radians(78.0), 0.0), mat_idx=cuir,
    )
    # 2. Voûte principale blindée en acier ardoise sombre.
    ajouter_arche_epaisse(
        bm, 0.110, 0.138, 0.282,
        math.radians(65.0), math.radians(188.0), 6,
        centre_arc, rot_arche, acier,
    )
    # Bordures avant et arrière en acier brossé clair pour un contour net.
    ajouter_arche_epaisse(
        bm, 0.114, 0.147, 0.024,
        math.radians(66.0), math.radians(189.0), 5,
        (-0.235, -0.141, 0.395), rot_arche, clair,
    )
    ajouter_arche_epaisse(
        bm, 0.114, 0.147, 0.024,
        math.radians(66.0), math.radians(189.0), 5,
        (-0.235, +0.141, 0.395), rot_arche, clair,
    )
    # 3. Jupe lamellaire inférieure protégeant le haut du bras.
    contour_jupe = [
        (-0.108, -0.056),
        (+0.108, -0.056),
        (+0.122, +0.056),
        (-0.122, +0.056),
    ]
    ajouter_plaque_extrudee(
        bm, contour_jupe, 0.024, (-0.362, 0.0, 0.320),
        rot_euler=(math.radians(-14.0), 0.0, math.radians(-90.0)), mat_idx=acier,
    )
    ajouter_boite(
        bm, (-0.377, 0.0, 0.268), (0.026, 0.220, 0.016),
        rot_euler=(0.0, math.radians(+14.0), 0.0), mat_idx=clair,
    )

    # 4. Rail de dissipateur et 4 ailettes d'amplificateur étagées jusqu'à Z = 0,650 m.
    rot_rail = (0.0, math.radians(-14.0), 0.0)
    xf_rail = _matrice_transformation((-0.270, 0.0, 0.518), rot_rail)
    ajouter_boite(bm, (-0.270, 0.0, 0.518), (0.088, 0.234, 0.024), rot_rail, mat_idx=fer)
    ajouter_boite(bm, xf_rail @ Vector((-0.036, -0.006, +0.012)), (0.016, 0.190, 0.012), rot_rail, mat_idx=glacier)
    ajouter_boite(bm, xf_rail @ Vector((0.0, -0.118, +0.004)), (0.044, 0.016, 0.018), rot_rail, mat_idx=violet)

    # Quatre ailettes trapézoïdales inclinées vers l'extérieur (crête épique asymétrique).
    reglages_ailettes = (
        (-0.088, 0.092),
        (-0.030, 0.130),
        (+0.030, 0.148),  # culmine à ~0,650 m
        (+0.088, 0.110),
    )
    rot_fin = (0.0, math.radians(-12.0), 0.0)
    for y_pos, haut_fin in reglages_ailettes:
        centre_fin = (-0.274, y_pos, 0.516)
        xf_fin = _matrice_transformation(centre_fin, rot_fin)
        # Contour dans le plan local XZ (épaisseur le long de Y = 0,016 m).
        contour_fin = [
            (-0.042, 0.0),
            (+0.042, 0.0),
            (+0.026, haut_fin * 0.84),
            (-0.056, haut_fin),
        ]
        ajouter_plaque_extrudee(
            bm, contour_fin, 0.016, centre_fin, rot_euler=rot_fin, mat_idx=fer,
        )
        # Arête supérieure en acier brossé clair sur chaque ailette.
        p_haut_ext = xf_fin @ Vector((-0.056, 0.0, haut_fin))
        p_haut_int = xf_fin @ Vector((+0.026, 0.0, haut_fin * 0.84))
        ajouter_pave_oriente(
            bm, p_haut_ext, p_haut_int, largeur=0.018, epaisseur=0.010,
            mat_idx=clair, normale_ref=tuple(xf_fin.to_3x3() @ Vector((0.0, 0.0, 1.0))),
        )

    # 5. Sangles de cuir brut et boucles métalliques arrimant l'épaulière au torse.
    ajouter_pave_oriente(
        bm, (-0.242, -0.150, 0.455), (-0.132, -0.164, 0.375),
        largeur=0.028, epaisseur=0.012, mat_idx=cuir, depassement=0.010,
    )
    ajouter_boite(
        bm, (-0.188, -0.162, 0.415), (0.030, 0.020, 0.036),
        rot_euler=(0.0, math.radians(-35.0), math.radians(-18.0)), mat_idx=clair,
    )
    ajouter_pave_oriente(
        bm, (-0.242, +0.148, 0.450), (-0.132, +0.154, 0.375),
        largeur=0.028, epaisseur=0.012, mat_idx=cuir, normale_ref=(0.0, 1.0, 0.0), depassement=0.010,
    )
    ajouter_boite(
        bm, (-0.188, +0.156, 0.412), (0.030, 0.018, 0.034),
        rot_euler=(0.0, math.radians(35.0), math.radians(18.0)), mat_idx=clair,
    )


def _construire_epauliere_droite_lamellaire(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Épaulière `+X` en trois lames étagées, 3 ailettes de dissipateur basses,
    sangles croisées en cuir brut et résonateur cryo-acoustique latéral."""
    acier = mats["AcierArdoise"]
    clair = mats["AcierBrosseClair"]
    fer = mats["FerPatine"]
    cuir = mats["CuirBrutSombre"]
    violet = mats["EmissionLegendaireViolet"]
    glacier = mats["EmissionBleuGlacier"]

    rot_arche = (math.pi * 0.5, 0.0, 0.0)
    centre_arc = Vector((+0.230, 0.0, 0.390))

    # 1. Manchon interne en cuir brut sombre.
    ajouter_cylindre(
        bm, 0.094, 0.088, 0.135, 8, (+0.230, 0.0, 0.410),
        rot_euler=(0.0, math.radians(-78.0), 0.0), mat_idx=cuir,
    )
    # 2. Trois lames blindées superposées en cascade vers le bras droit.
    ajouter_arche_epaisse(
        bm, 0.112, 0.136, 0.280,
        math.radians(30.0), math.radians(114.0), 5,
        centre_arc, rot_arche, acier,
    )
    ajouter_arche_epaisse(
        bm, 0.118, 0.142, 0.252,
        math.radians(-6.0), math.radians(46.0), 5,
        centre_arc, rot_arche, acier,
    )
    ajouter_arche_epaisse(
        bm, 0.124, 0.148, 0.218,
        math.radians(-38.0), math.radians(8.0), 5,
        centre_arc, rot_arche, acier,
    )
    # Bordure avant chanfreinée en acier brossé sur la lame supérieure.
    ajouter_arche_epaisse(
        bm, 0.115, 0.145, 0.022,
        math.radians(30.0), math.radians(114.0), 5,
        (+0.230, -0.140, 0.390), rot_arche, clair,
    )

    # 3. Trois ailettes de dissipateur massives plus basses que la crête gauche.
    rot_bloc = (0.0, math.radians(+12.0), 0.0)
    xf_bloc = _matrice_transformation((+0.256, 0.0, 0.514), rot_bloc)
    ajouter_boite(bm, (+0.256, 0.0, 0.514), (0.090, 0.195, 0.022), rot_bloc, mat_idx=fer)
    ajouter_boite(bm, xf_bloc @ Vector((+0.036, 0.0, +0.012)), (0.016, 0.165, 0.010), rot_bloc, mat_idx=glacier)
    for y_pos in (-0.068, 0.0, +0.068):
        contour_ailette = [
            (-0.044, 0.0),
            (+0.044, 0.0),
            (+0.054, 0.056),
            (-0.030, 0.064),
        ]
        ajouter_plaque_extrudee(
            bm, contour_ailette, 0.018, (+0.262, y_pos, 0.514),
            rot_euler=(0.0, math.radians(+10.0), 0.0), mat_idx=fer,
        )
    # Barre de serrage supérieure en acier brossé traversant les 3 ailettes.
    ajouter_boite(bm, xf_bloc @ Vector((+0.010, 0.0, +0.058)), (0.026, 0.172, 0.012), rot_bloc, mat_idx=clair)

    # 4. Résonateur cryo-acoustique latéral orienté vers la vue 3/4 (+X, -Y).
    centre_res = Vector((+0.362, -0.015, 0.398))
    # Local +Z orienté vers (+0,931, -0,339, +0,139) : face extérieure droite et avant 3/4.
    rot_res = (0.0, math.radians(82.0), math.radians(-20.0))
    xf_res = _matrice_transformation(centre_res, rot_res)
    norm_res = tuple(xf_res.to_3x3() @ Vector((0.0, 0.0, 1.0)))
    ajouter_anneau(
        bm, 0.040, 0.062, 0.032, 8, centre_res, rot_res, fer,
        rayon_ext_haut=0.054, rayon_int_haut=0.038,
    )
    ajouter_cylindre(
        bm, 0.042, 0.036, 0.018, 8, xf_res @ Vector((0.0, 0.0, 0.008)), rot_res, violet,
    )
    # Deux arceaux croisés en acier brossé protégeant le cœur du résonateur.
    ajouter_pave_oriente(
        bm, xf_res @ Vector((-0.048, 0.0, 0.019)), xf_res @ Vector((+0.048, 0.0, 0.019)),
        largeur=0.010, epaisseur=0.008, mat_idx=clair, normale_ref=norm_res,
    )
    ajouter_pave_oriente(
        bm, xf_res @ Vector((0.0, -0.048, 0.019)), xf_res @ Vector((0.0, +0.048, 0.019)),
        largeur=0.010, epaisseur=0.008, mat_idx=clair, normale_ref=norm_res,
    )

    # 5. Doubles sangles croisées en cuir brut sombre + boucles + rivets forgés.
    ajouter_pave_oriente(
        bm, (+0.242, -0.150, 0.460), (+0.132, -0.168, 0.362),
        largeur=0.028, epaisseur=0.012, mat_idx=cuir, depassement=0.010,
    )
    ajouter_pave_oriente(
        bm, (+0.250, -0.146, 0.375), (+0.138, -0.156, 0.448),
        largeur=0.026, epaisseur=0.012, mat_idx=cuir, depassement=0.010,
    )
    ajouter_boite(
        bm, (+0.190, -0.162, 0.415), (0.034, 0.020, 0.036),
        rot_euler=(0.0, math.radians(15.0), math.radians(18.0)), mat_idx=clair,
    )
    # Trois rivets forgés sur la tranche avant des lames.
    for rx, ry, rz in ((0.305, -0.128, 0.475), (0.345, -0.114, 0.405), (0.352, -0.098, 0.325)):
        ajouter_boite(bm, (rx, ry, rz), (0.016, 0.016, 0.016), mat_idx=clair)


def _construire_dorsale(bm: bmesh.types.BMesh, mats: dict[str, int]) -> None:
    """Plaques dorsales anguleuses, colonne de dissipateur d'amplificateur à cinq
    ailettes, fente cryo bleu glacier et harnais arrière en cuir brut."""
    acier = mats["AcierArdoise"]
    clair = mats["AcierBrosseClair"]
    fer = mats["FerPatine"]
    cuir = mats["CuirBrutSombre"]
    violet = mats["EmissionLegendaireViolet"]
    glacier = mats["EmissionBleuGlacier"]

    # 1. Deux plaques dorsales anguleuses symétriques.
    for signe in (-1.0, 1.0):
        contour_dos = [
            (-0.058, -0.115),
            (+0.058, -0.115),
            (+0.072, +0.020),
            (+0.054, +0.122),
            (-0.054, +0.122),
            (-0.068, +0.020),
        ]
        ajouter_plaque_extrudee(
            bm, contour_dos, 0.028, (signe * 0.112, +0.134, 0.305),
            rot_euler=(math.radians(-6.0), 0.0, math.pi + signe * math.radians(-16.0)),
            mat_idx=acier, biseau=0.18, biseau_y=0.008, bombe=0.005,
        )

    # 2. Colonne centrale de dissipateur dorsal.
    ajouter_boite(bm, (0.0, +0.155, 0.315), (0.106, 0.056, 0.275), mat_idx=fer)
    # Cinq ailettes horizontales d'amplificateur projetées vers +Y.
    for z_fin in (0.205, 0.258, 0.311, 0.364, 0.417):
        ajouter_boite(bm, (0.0, +0.186, z_fin), (0.128, 0.044, 0.014), mat_idx=fer)
    # Deux rails verticaux en acier brossé encadrant la colonne.
    for signe in (-1.0, 1.0):
        ajouter_boite(bm, (signe * 0.056, +0.182, 0.315), (0.014, 0.024, 0.265), mat_idx=clair)
    # Fente verticale cryo bleu glacier + tête de collecteur violet-indigo.
    ajouter_boite(bm, (0.0, +0.194, 0.312), (0.020, 0.018, 0.210), mat_idx=glacier)
    ajouter_cylindre(bm, 0.038, 0.028, 0.036, 8, (0.0, +0.158, 0.456), mat_idx=violet)

    # 3. Harnais dorsal en X en cuir brut sombre + fermoir inférieur acier.
    ajouter_pave_oriente(
        bm, (-0.165, +0.150, 0.435), (+0.105, +0.142, 0.130),
        largeur=0.026, epaisseur=0.012, mat_idx=cuir, normale_ref=(0.0, 1.0, 0.0),
    )
    ajouter_pave_oriente(
        bm, (+0.165, +0.150, 0.435), (-0.105, +0.142, 0.130),
        largeur=0.026, epaisseur=0.012, mat_idx=cuir, normale_ref=(0.0, 1.0, 0.0),
    )
    ajouter_boite(bm, (0.0, +0.154, 0.155), (0.054, 0.022, 0.036), mat_idx=clair)


def _configurer_apercu_workbench() -> None:
    """Active les couleurs matériaux et les ombres de cavité dans Workbench pour
    que la planche d'aperçu reflète fidèlement la palette sombre et les accents."""
    scene = bpy.context.scene
    display = getattr(scene, "display", None)
    shading = getattr(display, "shading", None) if display is not None else None
    if shading is None:
        return
    for attr, valeur in (
        ("light", "STUDIO"),
        ("color_type", "MATERIAL"),
        ("show_cavity", True),
        ("show_shadows", True),
        ("cavity_ridge_factor", 1.15),
        ("cavity_valley_factor", 1.15),
    ):
        if hasattr(shading, attr):
            try:
                setattr(shading, attr, valeur)
            except Exception:
                pass


def construire_harnois() -> bpy.types.Object:
    materiaux, mats = _creer_palette()

    bm = bmesh.new()
    _construire_torse_et_tassettes(bm, mats)
    _construire_baffle_runique(bm, mats)
    _construire_condensateurs_cryo(bm, mats)
    _construire_epauliere_gauche_cretes(bm, mats)
    _construire_epauliere_droite_lamellaire(bm, mats)
    _construire_dorsale(bm, mats)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new("HarnoisDesTempetes")
    for mat in materiaux:
        mesh.materials.append(mat)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    # Contrôle local du budget de triangles avant normalisation et LODs.
    mesh.calc_loop_triangles()
    nb_tris = len(mesh.loop_triangles)
    if nb_tris <= 0 or nb_tris > BUDGET_TRIANGLES_MAX:
        raise RuntimeError(
            f"HarnoisDesTempetes hors budget triangles : {nb_tris} (max {BUDGET_TRIANGLES_MAX})"
        )

    obj = bpy.data.objects.new("HarnoisDesTempetes", mesh)
    bpy.context.scene.collection.objects.link(obj)
    _configurer_apercu_workbench()
    return obj


if __name__ == "__main__":
    construire_harnois()
