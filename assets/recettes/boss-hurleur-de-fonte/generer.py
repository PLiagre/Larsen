"""Générateur procédural Blender 5.2 LTS du boss « Hurleur de fonte ».

Construit un colosse acoustique viking électro (hauteur 3,2 m, envergure ~3,0 m,
face avant -Y, centré en X/Y, pieds posés à Z = 0) composé de huit sous-maillages
propres et étanches :
- jambes blindées, sabatons ancrés au sol et faudes nordiques ;
- corps-caisson en fonte sombre, plaques d'acier givré rivetées et épaulières ;
- cage thoracique d'amplificateurs (subwoofer central, grilles et fentes émissives) ;
- casque-couronne à deux pavillons acoustiques creux recourbés en cornes ;
- grand tambour de guerre à peau tendue cerclé de fer et tirants dans le dos ;
- bras gauche en brassard-baffle blindé pour les salves ;
- bras droit articulé et gantelet de fonte serrant le manche ;
- massif marteau-diapason en fonte à deux branches parallèles et cœur résonant.

Contraintes respectées :
- matériaux Principled BSDF autonomes convertibles en URP Lit et propriétés
  Workbench renseignées pour un aperçu 3/4 fidèle ;
- toutes les couleurs (base, aperçu, émission) strictement hors de la plage
  danger ennemi (HSV rouge/orangé vif de `Danger.mat` et `reglages.toml`) ;
- géométrie solide double-face (aucun plan mince ouvert), budget visé 11 000 à
  15 500 triangles (plafond classe `boss` : 20 000).
"""

import math
import bpy
import bmesh
from mathutils import Euler, Matrix, Quaternion, Vector


# ------------------------------------------------------------ matériaux PBR
def creer_materiau(
    nom,
    base_color,
    *,
    metallic=0.0,
    roughness=0.5,
    diffuse_color=None,
    emission_color=None,
    emission_strength=0.0,
):
    """Crée un matériau Principled BSDF autonome compatible Blender 5.2 et URP Lit."""
    mat = bpy.data.materials.new(name=nom)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        out = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None)
        if out is None:
            out = nt.nodes.new("ShaderNodeOutputMaterial")
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    bsdf.inputs["Base Color"].default_value = base_color
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness

    cle_emis = "Emission Color" if "Emission Color" in bsdf.inputs else (
        "Emission" if "Emission" in bsdf.inputs else None
    )
    if emission_color is not None and emission_strength > 0.0:
        if cle_emis is not None:
            bsdf.inputs[cle_emis].default_value = emission_color
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    else:
        if cle_emis is not None:
            bsdf.inputs[cle_emis].default_value = (0.0, 0.0, 0.0, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 0.0

    # Couleurs viewport utilisées par le rendu aperçu Blender Workbench.
    mat.diffuse_color = diffuse_color if diffuse_color is not None else base_color
    mat.metallic = metallic
    mat.roughness = roughness
    return mat


def creer_palette():
    """Palette froide nordique / cyberpunk, 100 % hors de la famille du danger."""
    return {
        # Fonte bleu-gris sombre (corps-caisson, membres, tête du marteau, fût)
        "fonte": creer_materiau(
            "Boss_FonteSombre",
            (0.055, 0.068, 0.088, 1.0),
            metallic=0.78,
            roughness=0.56,
            diffuse_color=(0.17, 0.20, 0.25, 1.0),
        ),
        # Acier brossé froid (biseaux, grilles, pavillons, dents du diapason, cercles)
        "acier": creer_materiau(
            "Boss_AcierGivre",
            (0.28, 0.34, 0.41, 1.0),
            metallic=0.88,
            roughness=0.32,
            diffuse_color=(0.52, 0.59, 0.67, 1.0),
        ),
        # Fonte noire / cœur forgé (recesses, membranes de haut-parleurs, câbles)
        "noir": creer_materiau(
            "Boss_FonteNoire",
            (0.022, 0.027, 0.038, 1.0),
            metallic=0.58,
            roughness=0.66,
            diffuse_color=(0.08, 0.095, 0.13, 1.0),
        ),
        # Rouille nordique très sombre et désaturée (S <= 0,31 linéaire / 0,16 sRGB)
        "rouille": creer_materiau(
            "Boss_RouilleNordique",
            (0.078, 0.062, 0.054, 1.0),
            metallic=0.38,
            roughness=0.82,
            diffuse_color=(0.25, 0.20, 0.175, 1.0),
        ),
        # Peau de tambour vieillie parchemin-cendre (teinte ~49°, S <= 0,18)
        "peau": creer_materiau(
            "Boss_PeauTambour",
            (0.24, 0.232, 0.196, 1.0),
            metallic=0.0,
            roughness=0.84,
            diffuse_color=(0.54, 0.52, 0.45, 1.0),
        ),
        # Accent émissif cryo-cyan (fentes des baffles, visière, cœur du diapason)
        "cyan": creer_materiau(
            "Boss_CryoCyan",
            (0.06, 0.72, 0.92, 1.0),
            metallic=0.15,
            roughness=0.20,
            diffuse_color=(0.14, 0.88, 1.0, 1.0),
            emission_color=(0.08, 0.84, 1.0, 1.0),
            emission_strength=2.4,
        ),
        # Accent émissif bleu-violet électrique (égaliseurs, évents, résonance)
        "violet": creer_materiau(
            "Boss_BleuViolet",
            (0.22, 0.16, 0.88, 1.0),
            metallic=0.20,
            roughness=0.22,
            diffuse_color=(0.38, 0.28, 0.98, 1.0),
            emission_color=(0.30, 0.22, 1.0, 1.0),
            emission_strength=2.0,
        ),
    }


# ---------------------------------------------------- utilitaires géométriques
def _base_orthonormee(axe_z, ref_hint=None):
    """Retourne un repère orthonormé direct (nx, by, tz) tel que nx × by = tz."""
    tz = axe_z.normalized()
    if tz.length < 1e-6:
        tz = Vector((0.0, 0.0, 1.0))
    if ref_hint is not None:
        ref = ref_hint.normalized()
        if abs(tz.dot(ref)) > 0.92:
            ref = Vector((0.0, 0.0, 1.0)) if abs(tz.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    else:
        ref = Vector((0.0, 0.0, 1.0)) if abs(tz.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    by = tz.cross(ref).normalized()
    nx = by.cross(tz).normalized()
    return nx, by, tz


def _repere_avec_haut(axe_z, haut_souhaite=(0.0, 0.0, 1.0)):
    """Retourne un repère orthonormé direct (nx, by, tz) avec `tz` aligné sur `axe_z`
    et `by` aligné au plus près de `haut_souhaite` (et `nx = by × tz`)."""
    tz = Vector(axe_z).normalized()
    if tz.length < 1e-6:
        tz = Vector((0.0, 0.0, 1.0))
    up = Vector(haut_souhaite)
    by = up - tz * up.dot(tz)
    if by.length < 1e-5:
        secours = Vector((0.0, 1.0, 0.0)) if abs(tz.y) < 0.9 else Vector((1.0, 0.0, 0.0))
        by = secours - tz * secours.dot(tz)
    by = by.normalized()
    nx = by.cross(tz).normalized()
    return nx, by, tz


def _matrice_rigide(centre, rot_deg=(0.0, 0.0, 0.0)):
    """Construit une matrice 4×4 translation + rotation XYZ en degrés (déterminant +1)."""
    rx, ry, rz = (math.radians(a) for a in rot_deg)
    return Matrix.Translation(Vector(centre)) @ Euler((rx, ry, rz), "XYZ").to_matrix().to_4x4()


def _matrice_repere(origine, nx, by, tz):
    """Construit une matrice 4×4 directe à partir d'une origine et de trois axes unitaires."""
    m = Matrix.Identity(4)
    m[0][0], m[1][0], m[2][0] = nx.x, nx.y, nx.z
    m[0][1], m[1][1], m[2][1] = by.x, by.y, by.z
    m[0][2], m[1][2], m[2][2] = tz.x, tz.y, tz.z
    m[0][3], m[1][3], m[2][3] = origine.x, origine.y, origine.z
    return m


def _evaluer_bezier_cubique(p0, p1, p2, p3, n_steps):
    """Échantillonne une courbe de Bézier cubique 3D en `n_steps + 1` points."""
    pts = []
    for i in range(n_steps + 1):
        t = i / n_steps
        u = 1.0 - t
        p = (u ** 3) * p0 + 3.0 * (u ** 2) * t * p1 + 3.0 * u * (t ** 2) * p2 + (t ** 3) * p3
        pts.append(p)
    return pts


def _repere_transport_parallele(points):
    """Calcule des repères directs sans torsion (transport parallèle) le long d'une polyligne."""
    m = len(points)
    tangentes = []
    for i in range(m):
        if i == 0:
            t = points[1] - points[0]
        elif i == m - 1:
            t = points[-1] - points[-2]
        else:
            t = points[i + 1] - points[i - 1]
            if t.length < 1e-6:
                t = points[i + 1] - points[i]
        tangentes.append(t.normalized())

    nx, by, tz = _base_orthonormee(tangentes[0])
    reperes = [(nx, by, tz)]
    for i in range(1, m):
        t_prev = tangentes[i - 1]
        t_curr = tangentes[i]
        axe = t_prev.cross(t_curr)
        if axe.length > 1e-6:
            cos_a = max(-1.0, min(1.0, t_prev.dot(t_curr)))
            q = Quaternion(axe.normalized(), math.acos(cos_a))
            nx = (q @ nx).normalized()
        nx = (nx - t_curr * nx.dot(t_curr)).normalized()
        if nx.length < 1e-6:
            nx, by, _ = _base_orthonormee(t_curr)
        else:
            by = t_curr.cross(nx).normalized()
        reperes.append((nx, by, t_curr))
    return reperes


class ConstructeurMaillage:
    """Assemble des primitives analytiques étanches dans un unique objet Mesh multi-matériaux."""

    def __init__(self, nom, palette):
        self.nom = nom
        self.palette = palette
        self.bm = bmesh.new()
        self._slots = {}
        self._mats = []

    def _slot(self, cle_mat):
        if cle_mat not in self._slots:
            self._slots[cle_mat] = len(self._mats)
            self._mats.append(self.palette[cle_mat])
        return self._slots[cle_mat]

    def _face(self, verts, slot_idx, smooth):
        if len(verts) < 3:
            return None
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return None
        f.material_index = slot_idx
        f.smooth = smooth
        return f

    def loft(
        self,
        cle_mat,
        anneaux,
        *,
        cap_debut=True,
        cap_fin=True,
        smooth=True,
        fermer_boucle=False,
        mats_bandes=None,
        mat_cap_debut=None,
        mat_cap_fin=None,
    ):
        """Relie une suite d'anneaux 3D de même cardinal par des quads propres."""
        if len(anneaux) < 2:
            return
        n = len(anneaux[0])
        bm_anneaux = [[self.bm.verts.new(p) for p in ring] for ring in anneaux]
        slot_defaut = self._slot(cle_mat)
        nb_bandes = len(bm_anneaux) if fermer_boucle else len(bm_anneaux) - 1

        for k in range(nb_bandes):
            r0 = bm_anneaux[k]
            r1 = bm_anneaux[(k + 1) % len(bm_anneaux)]
            cle_b = mats_bandes[k] if (mats_bandes is not None and k < len(mats_bandes)) else cle_mat
            slot_b = self._slot(cle_b)
            for i in range(n):
                j = (i + 1) % n
                self._face((r0[i], r0[j], r1[j], r1[i]), slot_b, smooth)

        if not fermer_boucle:
            if cap_debut:
                slot_d = self._slot(mat_cap_debut) if mat_cap_debut else slot_defaut
                self._face(list(reversed(bm_anneaux[0])), slot_d, False)
            if cap_fin:
                slot_f = self._slot(mat_cap_fin) if mat_cap_fin else slot_defaut
                self._face(bm_anneaux[-1], slot_f, False)

    def boite_simple(
        self,
        cle_mat,
        centre,
        taille,
        *,
        rot_deg=(0.0, 0.0, 0.0),
        effilage_haut=(1.0, 1.0),
        effilage_bas=(1.0, 1.0),
        matrice=None,
    ):
        """Prisme trapézoïdal économique (12 triangles) pour lamelles, fentes et barres."""
        hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
        bx, by = effilage_bas
        tx, ty = effilage_haut
        m = matrice if matrice is not None else _matrice_rigide(centre, rot_deg)
        r0 = [
            m @ Vector((hx * bx, -hy * by, -hz)),
            m @ Vector((hx * bx, hy * by, -hz)),
            m @ Vector((-hx * bx, hy * by, -hz)),
            m @ Vector((-hx * bx, -hy * by, -hz)),
        ]
        r1 = [
            m @ Vector((hx * tx, -hy * ty, hz)),
            m @ Vector((hx * tx, hy * ty, hz)),
            m @ Vector((-hx * tx, hy * ty, hz)),
            m @ Vector((-hx * tx, -hy * ty, hz)),
        ]
        self.loft(cle_mat, [r0, r1], cap_debut=True, cap_fin=True, smooth=False)

    def boite_chanfreinee(
        self,
        cle_mat,
        centre,
        taille,
        *,
        chanfrein=0.022,
        rot_deg=(0.0, 0.0, 0.0),
        effilage_haut=(1.0, 1.0),
        effilage_bas=(1.0, 1.0),
        cisaillement_haut=(0.0, 0.0),
        matrice=None,
        smooth=False,
    ):
        """Bloc d'armure biseauté sur toutes ses arêtes (60 triangles, étanche)."""
        hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
        bx, by = effilage_bas
        tx, ty = effilage_haut
        ox, oy = cisaillement_haut

        hx0, hy0 = hx * bx, hy * by
        hx1, hy1 = hx * tx, hy * ty
        b_z = max(0.002, min(chanfrein, hz * 0.36))
        b0 = max(0.002, min(chanfrein, hx0 * 0.36, hy0 * 0.36))
        b1 = max(0.002, min(chanfrein, hx1 * 0.36, hy1 * 0.36))

        def _octo(sx, sy, c, dx, dy, z):
            return [
                Vector((dx + sx - c, dy - sy, z)),
                Vector((dx + sx, dy - sy + c, z)),
                Vector((dx + sx, dy + sy - c, z)),
                Vector((dx + sx - c, dy + sy, z)),
                Vector((dx - sx + c, dy + sy, z)),
                Vector((dx - sx, dy + sy - c, z)),
                Vector((dx - sx, dy - sy + c, z)),
                Vector((dx - sx + c, dy - sy, z)),
            ]

        frac_b = b_z / max(taille[2], 1e-4)
        anneaux_loc = [
            _octo(hx0 - b0 * 0.82, hy0 - b0 * 0.82, b0 * 0.55, 0.0, 0.0, -hz),
            _octo(hx0, hy0, b0, ox * frac_b, oy * frac_b, -hz + b_z),
            _octo(hx1, hy1, b1, ox * (1.0 - frac_b), oy * (1.0 - frac_b), hz - b_z),
            _octo(hx1 - b1 * 0.82, hy1 - b1 * 0.82, b1 * 0.55, ox, oy, hz),
        ]
        m = matrice if matrice is not None else _matrice_rigide(centre, rot_deg)
        anneaux_monde = [[m @ p for p in ring] for ring in anneaux_loc]
        self.loft(cle_mat, anneaux_monde, cap_debut=True, cap_fin=True, smooth=smooth)

    def barre_segment(
        self,
        cle_mat,
        p1,
        p2,
        largeur,
        epaisseur,
        *,
        chanfrein=0.0,
        ref_hint=None,
    ):
        """Relie deux points 3D par une barre rectangulaire (simple ou biseautée)."""
        v1, v2 = Vector(p1), Vector(p2)
        d = v2 - v1
        longueur = d.length
        if longueur < 1e-5:
            return
        nx, by, tz = _base_orthonormee(d, ref_hint=ref_hint)
        m = _matrice_repere((v1 + v2) * 0.5, nx, by, tz)
        if chanfrein > 0.0:
            self.boite_chanfreinee(
                cle_mat, (0.0, 0.0, 0.0), (largeur, epaisseur, longueur),
                chanfrein=chanfrein, matrice=m,
            )
        else:
            self.boite_simple(cle_mat, (0.0, 0.0, 0.0), (largeur, epaisseur, longueur), matrice=m)

    def cylindre(
        self,
        cle_mat,
        p_debut,
        p_fin,
        r_debut,
        r_fin,
        *,
        segments=12,
        chanfrein=0.0,
        cap_debut=True,
        cap_fin=True,
        smooth=True,
        ovale_y=1.0,
    ):
        """Construit un cylindre ou tronc de cône entre deux points 3D."""
        v0, v1 = Vector(p_debut), Vector(p_fin)
        d = v1 - v0
        longueur = d.length
        if longueur < 1e-5:
            return
        nx, by, tz = _base_orthonormee(d)

        if chanfrein > 0.0 and longueur > 2.6 * chanfrein:
            stations = [
                (0.0, max(0.002, r_debut - chanfrein * 0.7)),
                (chanfrein, r_debut),
                (longueur - chanfrein, r_fin),
                (longueur, max(0.002, r_fin - chanfrein * 0.7)),
            ]
        else:
            stations = [(0.0, r_debut), (longueur, r_fin)]

        anneaux = []
        for s_pos, rad in stations:
            c = v0 + tz * s_pos
            ring = []
            for i in range(segments):
                a = 2.0 * math.pi * i / segments
                ring.append(c + nx * (math.cos(a) * rad) + by * (math.sin(a) * rad * ovale_y))
            anneaux.append(ring)
        self.loft(cle_mat, anneaux, cap_debut=cap_debut, cap_fin=cap_fin, smooth=smooth)

    def anneau_creux(
        self,
        cle_mat,
        centre,
        axe_z,
        r_ext,
        r_int,
        profondeur,
        *,
        segments=16,
        smooth=True,
    ):
        """Construit un cercle ou collier creux solide (4 faces par segment)."""
        c = Vector(centre)
        nx, by, tz = _base_orthonormee(Vector(axe_z))
        demi = profondeur * 0.5
        profils = [
            (r_ext, -demi),
            (r_ext, demi),
            (r_int, demi),
            (r_int, -demi),
        ]
        anneaux = []
        for rad, dz in profils:
            o = c + tz * dz
            ring = []
            for i in range(segments):
                a = 2.0 * math.pi * i / segments
                ring.append(o + nx * (math.cos(a) * rad) + by * (math.sin(a) * rad))
            anneaux.append(ring)
        self.loft(cle_mat, anneaux, fermer_boucle=True, smooth=smooth)

    def dome(
        self,
        cle_mat,
        centre,
        rayons,
        *,
        u_seg=12,
        v_seg=6,
        rot_deg=(0.0, 0.0, 0.0),
        demi=False,
        smooth=True,
    ):
        """Construit un ellipsoïde ou un dôme fermé sans sommets dupliqués aux pôles."""
        rx, ry, rz = rayons
        m = _matrice_rigide(centre, rot_deg)
        slot = self._slot(cle_mat)
        phi_min = 0.0 if demi else -math.pi * 0.5
        phi_max = math.pi * 0.5

        bm_rings = []
        j_debut = 0 if demi else 1
        for j in range(j_debut, v_seg):
            phi = phi_min + (phi_max - phi_min) * (j / v_seg)
            cp, sp = math.cos(phi), math.sin(phi)
            ring = []
            for i in range(u_seg):
                th = 2.0 * math.pi * i / u_seg
                p = Vector((math.cos(th) * cp * rx, math.sin(th) * cp * ry, sp * rz))
                ring.append(self.bm.verts.new(m @ p))
            bm_rings.append(ring)

        for k in range(len(bm_rings) - 1):
            r0, r1 = bm_rings[k], bm_rings[k + 1]
            for i in range(u_seg):
                j = (i + 1) % u_seg
                self._face((r0[i], r0[j], r1[j], r1[i]), slot, smooth)

        if demi:
            self._face(list(reversed(bm_rings[0])), slot, False)
        else:
            v_sud = self.bm.verts.new(m @ Vector((0.0, 0.0, -rz)))
            r0 = bm_rings[0]
            for i in range(u_seg):
                j = (i + 1) % u_seg
                self._face((v_sud, r0[j], r0[i]), slot, smooth)

        v_nord = self.bm.verts.new(m @ Vector((0.0, 0.0, rz)))
        r_top = bm_rings[-1]
        for i in range(u_seg):
            j = (i + 1) % u_seg
            self._face((r_top[i], r_top[j], v_nord), slot, smooth)

    def tube_courbe(
        self,
        cle_mat,
        points,
        rayons,
        *,
        segments=10,
        cap_debut=True,
        cap_fin=True,
        smooth=True,
    ):
        """Balaie une section circulaire le long d'une polyligne 3D sans torsion."""
        reperes = _repere_transport_parallele(points)
        anneaux = []
        for p, rad, (nx, by, _) in zip(points, rayons, reperes):
            ring = []
            for i in range(segments):
                a = 2.0 * math.pi * i / segments
                ring.append(p + nx * (math.cos(a) * rad) + by * (math.sin(a) * rad))
            anneaux.append(ring)
        self.loft(cle_mat, anneaux, cap_debut=cap_debut, cap_fin=cap_fin, smooth=smooth)

    def pavillon_acoustique(
        self,
        points,
        rayons,
        *,
        segments=12,
        mat_corps="fonte",
        mat_levre="acier",
        mat_gorge="noir",
        mat_coeur="cyan",
        profondeur_gorge=4,
    ):
        """Construit une corne-pavillon acoustique creuse à paroi épaisse et lèvre d'acier."""
        reperes = _repere_transport_parallele(points)
        m = len(points)
        anneaux = []
        mats_bandes = []

        def _cercle(pt, rad, nx, by):
            return [
                pt + nx * (math.cos(2.0 * math.pi * i / segments) * rad)
                + by * (math.sin(2.0 * math.pi * i / segments) * rad)
                for i in range(segments)
            ]

        # Paroi extérieure de la base vers la bouche évasée.
        for k in range(m):
            nx, by, _ = reperes[k]
            anneaux.append(_cercle(points[k], rayons[k], nx, by))
            if k > 0:
                mats_bandes.append(mat_levre if k >= m - 2 else mat_corps)

        # Rebord d'acier givré épaissi à l'ouverture du pavillon.
        p_fin = points[-1]
        r_fin = rayons[-1]
        nx_f, by_f, tz_f = reperes[-1]
        anneaux.append(_cercle(p_fin + tz_f * 0.018, r_fin * 1.08, nx_f, by_f))
        mats_bandes.append(mat_levre)
        anneaux.append(_cercle(p_fin + tz_f * 0.030, r_fin * 0.96, nx_f, by_f))
        mats_bandes.append(mat_levre)
        anneaux.append(_cercle(p_fin + tz_f * 0.010, r_fin * 0.80, nx_f, by_f))
        mats_bandes.append(mat_levre)

        # Paroi intérieure creuse redescendant dans la gorge acoustique.
        k_min = max(1, m - 1 - profondeur_gorge)
        for step, k in enumerate(range(m - 2, k_min - 1, -1)):
            nx, by, _ = reperes[k]
            ratio_int = max(0.32, 0.76 - step * 0.11)
            anneaux.append(_cercle(points[k], rayons[k] * ratio_int, nx, by))
            mats_bandes.append(mat_gorge)

        self.loft(
            mat_corps,
            anneaux,
            cap_debut=True,
            cap_fin=True,
            smooth=True,
            mats_bandes=mats_bandes,
            mat_cap_debut=mat_corps,
            mat_cap_fin=mat_coeur,
        )
        return reperes

    def cone_haut_parleur(
        self,
        centre,
        axe_avant,
        r_ext,
        r_coeur,
        profondeur,
        *,
        segments=14,
        mat_corps="noir",
        mat_bord="acier",
        mat_coeur="cyan",
    ):
        """Haut-parleur / subwoofer conique solide avec bord en acier et noyau émissif."""
        c = Vector(centre)
        nx, by, tz = _base_orthonormee(Vector(axe_avant))
        profils = [
            (r_ext, -profondeur, mat_bord),
            (r_ext, 0.0, mat_bord),
            (r_ext * 0.86, 0.018, mat_bord),
            (r_ext * 0.62, -profondeur * 0.42, mat_corps),
            (r_ext * 0.54, -profondeur * 0.34, mat_corps),
            (r_coeur * 1.18, -profondeur * 0.78, mat_corps),
            (r_coeur, -profondeur * 0.70, mat_coeur),
            (r_coeur * 0.52, -profondeur * 0.42, mat_coeur),
        ]
        anneaux = []
        mats_bandes = []
        for idx, (rad, dz, cle_m) in enumerate(profils):
            o = c + tz * dz
            ring = [
                o + nx * (math.cos(2.0 * math.pi * i / segments) * rad)
                + by * (math.sin(2.0 * math.pi * i / segments) * rad)
                for i in range(segments)
            ]
            anneaux.append(ring)
            if idx > 0:
                mats_bandes.append(cle_m)

        self.loft(
            mat_corps,
            anneaux,
            cap_debut=True,
            cap_fin=True,
            smooth=True,
            mats_bandes=mats_bandes,
            mat_cap_debut=mat_corps,
            mat_cap_fin=mat_coeur,
        )

    def rivet(self, cle_mat, pos, normale, *, rayon=0.022, hauteur=0.016):
        """Pose un boulon hexagonal en relief (12 triangles) orienté selon la normale."""
        p = Vector(pos)
        n = Vector(normale).normalized()
        if n.length < 1e-6:
            n = Vector((0.0, -1.0, 0.0))
        nx, by, tz = _base_orthonormee(n)
        slot = self._slot(cle_mat)
        v_base = []
        p0 = p - tz * 0.004
        for i in range(6):
            a = 2.0 * math.pi * i / 6.0
            v_base.append(self.bm.verts.new(p0 + nx * (math.cos(a) * rayon) + by * (math.sin(a) * rayon)))
        v_sommet = self.bm.verts.new(p + tz * hauteur)
        for i in range(6):
            j = (i + 1) % 6
            self._face((v_base[i], v_base[j], v_sommet), slot, False)
        self._face(list(reversed(v_base)), slot, False)

    def terminer(self):
        """Finalise le bmesh, lie les matériaux avant `to_mesh` et ajoute l'objet à la scène."""
        mesh = bpy.data.meshes.new(self.nom)
        for mat in self._mats:
            mesh.materials.append(mat)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        self.bm.to_mesh(mesh)
        self.bm.free()
        mesh.update()

        obj = bpy.data.objects.new(self.nom, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


# ---------------------------------------------- construction des 8 ensembles
def construire_jambes(palette):
    """Sabatons ancrés à Z = 0, jambières rivetées, genouillères, bassin et faudes."""
    b = ConstructeurMaillage("Hurleur_Jambes", palette)

    for signe in (-1.0, 1.0):
        yaw = signe * 14.0
        xc = signe * 0.46
        yc = -0.05

        # Semelle blindée parfaitement posée sur Z = 0.000
        b.boite_chanfreinee(
            "noir", (xc, yc, 0.036), (0.37, 0.56, 0.072),
            chanfrein=0.014, rot_deg=(0.0, 0.0, yaw), effilage_haut=(0.94, 0.94),
        )
        # Coque de sabaton en fonte sombre
        b.boite_chanfreinee(
            "fonte", (xc, yc - 0.03, 0.145), (0.33, 0.48, 0.165),
            chanfrein=0.028, rot_deg=(0.0, 0.0, yaw), effilage_haut=(0.82, 0.76),
            cisaillement_haut=(0.0, 0.04),
        )
        # Protège-orteils en acier givré et deux griffes frontales d'ancrage
        m_pied = _matrice_rigide((xc, yc, 0.0), (0.0, 0.0, yaw))
        b.boite_chanfreinee(
            "acier", (0.0, 0.0, 0.0), (0.28, 0.19, 0.105),
            chanfrein=0.02, effilage_haut=(0.76, 0.70),
            matrice=m_pied @ _matrice_rigide((0.0, -0.22, 0.105), (14.0, 0.0, 0.0)),
        )
        for gx in (-0.09, 0.09):
            b.boite_simple(
                "acier", (0.0, 0.0, 0.0), (0.065, 0.14, 0.085),
                effilage_haut=(0.65, 0.50),
                matrice=m_pied @ _matrice_rigide((gx, -0.29, 0.064), (18.0, 0.0, 0.0)),
            )
        # Éperon arrière de talon
        b.boite_simple(
            "rouille", (0.0, 0.0, 0.0), (0.16, 0.13, 0.11),
            effilage_haut=(0.75, 0.65),
            matrice=m_pied @ _matrice_rigide((0.0, 0.25, 0.085), (-12.0, 0.0, 0.0)),
        )

        # Colonne interne de cheville et piston hydraulique arrière
        b.cylindre("noir", (xc, 0.01, 0.16), (signe * 0.42, 0.03, 0.78), 0.135, 0.165, segments=10)
        b.cylindre("acier", (xc + signe * 0.02, 0.14, 0.17), (signe * 0.43, 0.16, 0.68), 0.038, 0.034, segments=8)

        # Jambière massive évasée (fonte + arête acier + sangles rouille)
        b.boite_chanfreinee(
            "fonte", (signe * 0.44, -0.01, 0.47), (0.37, 0.40, 0.54),
            chanfrein=0.034, rot_deg=(0.0, -signe * 3.0, signe * 10.0),
            effilage_bas=(0.98, 0.96), effilage_haut=(1.06, 1.02),
        )
        b.boite_chanfreinee(
            "acier", (signe * 0.43, -0.20, 0.48), (0.15, 0.10, 0.48),
            chanfrein=0.018, rot_deg=(4.0, 0.0, signe * 10.0),
            effilage_bas=(0.82, 0.85), effilage_haut=(1.08, 1.0),
        )
        for z_sangle in (0.32, 0.58):
            b.boite_simple(
                "rouille", (signe * 0.44, -0.01, z_sangle), (0.40, 0.42, 0.055),
                rot_deg=(0.0, 0.0, signe * 10.0),
            )
        for z_riv in (0.38, 0.52, 0.65):
            b.rivet("acier", (signe * 0.62, -0.03, z_riv), (signe, -0.15, 0.0), rayon=0.022, hauteur=0.016)

        # Genouillère-bouclier à crête d'acier et fente cryo-cyan
        b.boite_chanfreinee(
            "fonte", (signe * 0.41, -0.20, 0.80), (0.31, 0.18, 0.27),
            chanfrein=0.026, rot_deg=(-8.0, 0.0, signe * 8.0), effilage_haut=(0.88, 0.85),
        )
        b.boite_chanfreinee(
            "acier", (signe * 0.41, -0.28, 0.82), (0.21, 0.085, 0.21),
            chanfrein=0.016, rot_deg=(-12.0, 0.0, signe * 8.0), effilage_haut=(0.72, 0.80),
        )
        b.boite_simple(
            "cyan", (signe * 0.53, -0.19, 0.80), (0.035, 0.075, 0.12),
            rot_deg=(0.0, 0.0, signe * 14.0),
        )

        # Cuisse blindée reliant genou et bassin
        b.cylindre("noir", (signe * 0.42, 0.02, 0.74), (signe * 0.35, 0.02, 1.24), 0.175, 0.20, segments=10)
        b.boite_chanfreinee(
            "fonte", (signe * 0.39, -0.01, 1.02), (0.36, 0.39, 0.40),
            chanfrein=0.032, rot_deg=(0.0, -signe * 5.0, signe * 6.0), effilage_haut=(1.08, 1.04),
        )
        b.boite_chanfreinee(
            "acier", (signe * 0.52, -0.04, 1.04), (0.11, 0.28, 0.30),
            chanfrein=0.016, rot_deg=(0.0, -signe * 8.0, signe * 8.0),
        )

    # Bassin-caisson, ceinturon blindé et boucle runique bleu-violet
    b.boite_chanfreinee(
        "fonte", (0.0, 0.01, 1.20), (0.94, 0.58, 0.36),
        chanfrein=0.035, effilage_bas=(0.88, 0.90), effilage_haut=(1.04, 1.02),
    )
    b.boite_chanfreinee("rouille", (0.0, 0.01, 1.31), (1.02, 0.64, 0.13), chanfrein=0.02)
    b.boite_chanfreinee("acier", (0.0, -0.32, 1.31), (0.30, 0.10, 0.19), chanfrein=0.02)
    b.boite_simple("violet", (0.0, -0.365, 1.31), (0.14, 0.03, 0.07))

    # Tablier blindé frontal (identique à une bannière de fonte articulée)
    b.boite_chanfreinee(
        "fonte", (0.0, -0.31, 1.01), (0.32, 0.09, 0.40),
        chanfrein=0.018, rot_deg=(-8.0, 0.0, 0.0), effilage_bas=(0.76, 0.90),
    )
    b.boite_simple("acier", (0.0, -0.35, 1.01), (0.075, 0.035, 0.34), rot_deg=(-8.0, 0.0, 0.0))

    # Faudes latérales de hanche et plaques arrière (évasées vers l'extérieur en bas)
    for signe in (-1.0, 1.0):
        b.boite_chanfreinee(
            "fonte", (signe * 0.55, -0.02, 1.08), (0.12, 0.46, 0.36),
            chanfrein=0.02, rot_deg=(0.0, -signe * 14.0, 0.0), effilage_bas=(0.90, 0.85),
        )
        b.boite_simple(
            "acier", (signe * 0.60, -0.02, 1.08), (0.04, 0.42, 0.065),
            rot_deg=(0.0, -signe * 14.0, 0.0),
        )
        b.rivet("acier", (signe * 0.61, -0.14, 1.18), (signe, -0.2, 0.0), rayon=0.022)
        b.rivet("acier", (signe * 0.61, 0.12, 1.18), (signe, 0.2, 0.0), rayon=0.022)

    b.boite_chanfreinee(
        "fonte", (0.0, 0.31, 1.08), (0.72, 0.11, 0.32),
        chanfrein=0.02, rot_deg=(10.0, 0.0, 0.0), effilage_bas=(0.88, 0.90),
    )

    return b.terminer()


def construire_corps_caisson(palette):
    """Corps-caisson en fonte, plaques d'acier givré rivetées, gorgerin et épaulières."""
    b = ConstructeurMaillage("Hurleur_CorpsCaisson", palette)

    # Noyau châssis sombre et caisson thoracique monumental évasé vers les épaules
    b.boite_chanfreinee(
        "noir", (0.0, 0.06, 1.88), (1.12, 0.72, 1.06),
        chanfrein=0.04, effilage_bas=(0.76, 0.78), effilage_haut=(1.14, 1.08),
    )
    b.boite_chanfreinee(
        "fonte", (0.0, 0.15, 1.92), (1.36, 0.66, 1.06),
        chanfrein=0.05, effilage_bas=(0.70, 0.82), effilage_haut=(1.10, 1.06),
    )
    # Bande ventrale rouillée et linteau supérieur d'acier au-dessus des baffles
    b.boite_chanfreinee(
        "rouille", (0.0, -0.14, 1.44), (0.94, 0.48, 0.22),
        chanfrein=0.026, effilage_haut=(1.08, 1.06),
    )
    b.boite_chanfreinee(
        "acier", (0.0, -0.28, 2.38), (1.18, 0.42, 0.18),
        chanfrein=0.026, effilage_haut=(0.94, 0.90),
    )
    # Flancs thoraciques blindés et contreforts d'acier givré rivetés encadrant la cage ampli
    for signe in (-1.0, 1.0):
        b.boite_chanfreinee(
            "fonte", (signe * 0.58, -0.22, 1.92), (0.34, 0.46, 0.90),
            chanfrein=0.032, rot_deg=(0.0, signe * 7.0, signe * 10.0),
            effilage_bas=(0.82, 0.86), effilage_haut=(1.08, 1.04),
        )
        b.boite_chanfreinee(
            "acier", (signe * 0.57, -0.43, 1.94), (0.20, 0.12, 0.82),
            chanfrein=0.022, rot_deg=(0.0, signe * 7.0, signe * 14.0),
            effilage_bas=(0.80, 0.85), effilage_haut=(1.06, 1.0),
        )
        b.boite_simple(
            "rouille", (signe * 0.72, -0.05, 1.72), (0.08, 0.46, 0.12),
            rot_deg=(0.0, signe * 8.0, 0.0),
        )
        for z_riv in (1.60, 1.82, 2.04, 2.24):
            b.rivet("acier", (signe * 0.62, -0.47, z_riv), (signe * 0.25, -0.96, 0.0), rayon=0.024, hauteur=0.018)
    for x_riv in (-0.42, -0.18, 0.18, 0.42):
        b.rivet("acier", (x_riv, -0.48, 2.38), (0.0, -1.0, 0.0), rayon=0.022, hauteur=0.016)

    # Gorgerin-forteresse nordique protégeant la base du casque
    b.boite_chanfreinee(
        "fonte", (0.0, 0.10, 2.50), (0.86, 0.56, 0.28),
        chanfrein=0.032, effilage_haut=(0.92, 0.90),
    )
    for signe in (-1.0, 1.0):
        b.boite_chanfreinee(
            "acier", (signe * 0.36, -0.18, 2.48), (0.22, 0.30, 0.24),
            chanfrein=0.024, rot_deg=(0.0, signe * 12.0, signe * 22.0),
            effilage_haut=(0.85, 0.85),
        )

    # Épaulières monumentales multi-plaques avec évent tweeter bleu-violet intégré
    for signe in (-1.0, 1.0):
        # Rotule d'épaule massive
        b.dome("noir", (signe * 0.80, 0.00, 2.18), (0.23, 0.24, 0.22), u_seg=10, v_seg=5)

        # Jupe basse d'épaulière en fonte
        b.boite_chanfreinee(
            "fonte", (signe * 0.94, 0.00, 2.14), (0.48, 0.62, 0.38),
            chanfrein=0.038, rot_deg=(0.0, signe * 18.0, 0.0),
            effilage_haut=(0.88, 0.90),
        )
        # Dôme-carapace supérieur monumental (largeur d'épaules ~2,26 m)
        b.boite_chanfreinee(
            "fonte", (signe * 0.92, 0.00, 2.42), (0.58, 0.70, 0.42),
            chanfrein=0.048, rot_deg=(0.0, signe * 16.0, 0.0),
            effilage_haut=(0.72, 0.78),
        )
        # Bordure crêtée en acier givré sur le sommet de l'épaulière
        b.boite_chanfreinee(
            "acier", (signe * 0.94, 0.00, 2.61), (0.44, 0.62, 0.12),
            chanfrein=0.022, rot_deg=(0.0, signe * 20.0, 0.0),
            effilage_haut=(0.76, 0.86),
        )
        # Sangle de rouille nordique rivetée sur la coque
        b.boite_simple(
            "rouille", (signe * 0.96, 0.00, 2.34), (0.61, 0.20, 0.44),
            rot_deg=(0.0, signe * 16.0, 0.0),
        )
        # Baffle-évent acoustique frontal sur l'épaulière (fente bleu-violet + grille)
        b.boite_simple(
            "noir", (signe * 0.93, -0.34, 2.38), (0.34, 0.09, 0.24),
            rot_deg=(-10.0, signe * 14.0, signe * 8.0),
        )
        b.boite_simple(
            "violet", (signe * 0.93, -0.37, 2.38), (0.28, 0.04, 0.16),
            rot_deg=(-10.0, signe * 14.0, signe * 8.0),
        )
        for z_lat in (2.33, 2.38, 2.43):
            b.boite_simple(
                "acier", (signe * 0.93, -0.395, z_lat), (0.32, 0.028, 0.022),
                rot_deg=(-10.0, signe * 14.0, signe * 8.0),
            )
        # Rivets sur la joue extérieure de l'épaulière
        for y_riv in (-0.20, 0.0, 0.20):
            b.rivet("acier", (signe * 1.18, y_riv, 2.24), (signe, 0.0, 0.25), rayon=0.025, hauteur=0.018)

        # Câble audio blindé reliant le tambour dorsal à la poitrine par-dessus le trapèze
        pts_cable = _evaluer_bezier_cubique(
            Vector((signe * 0.38, 0.44, 2.28)),
            Vector((signe * 0.56, 0.34, 2.64)),
            Vector((signe * 0.54, -0.14, 2.60)),
            Vector((signe * 0.40, -0.36, 2.32)),
            8,
        )
        b.tube_courbe("noir", pts_cable, [0.042] * len(pts_cable), segments=8)
        b.anneau_creux("rouille", pts_cable[4], pts_cable[5] - pts_cable[3], 0.056, 0.036, 0.06, segments=8)

    return b.terminer()


def construire_cage_ampli(palette):
    """Cage thoracique d'amplificateurs : subwoofer central, égaliseurs et grilles acier."""
    b = ConstructeurMaillage("Hurleur_CageAmpli", palette)

    # Fond sombre encastré de la baie d'amplification
    b.boite_simple("noir", (0.0, -0.34, 1.88), (0.94, 0.16, 0.84))

    # Colossal subwoofer central orienté face avant (-Y)
    b.cone_haut_parleur(
        (0.0, -0.40, 1.98), (0.0, -1.0, 0.0),
        r_ext=0.28, r_coeur=0.095, profondeur=0.14,
        segments=14, mat_corps="noir", mat_bord="acier", mat_coeur="cyan",
    )
    b.anneau_creux("fonte", (0.0, -0.40, 1.98), (0.0, -1.0, 0.0), 0.305, 0.265, 0.06, segments=14)
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0 + math.pi / 8.0
        b.rivet(
            "acier",
            (math.cos(a) * 0.286, -0.43, 1.98 + math.sin(a) * 0.286),
            (0.0, -1.0, 0.0), rayon=0.018, hauteur=0.014,
        )

    # Deux évents bass-reflex inférieurs avec barres d'égaliseur bleu-violet
    for signe in (-1.0, 1.0):
        bx = signe * 0.22
        b.boite_chanfreinee("fonte", (bx, -0.40, 1.58), (0.34, 0.12, 0.18), chanfrein=0.016)
        b.boite_simple("noir", (bx, -0.445, 1.58), (0.28, 0.04, 0.12))
        b.boite_simple("violet", (bx, -0.458, 1.58), (0.24, 0.028, 0.082))
        for dx in (-0.08, 0.0, 0.08):
            b.boite_simple("acier", (bx + dx, -0.474, 1.58), (0.022, 0.022, 0.125))

        # Fentes latérales cryo-cyan de médiums dans les joues de la cage
        b.boite_simple(
            "rouille", (signe * 0.42, -0.40, 1.96), (0.12, 0.08, 0.44),
            rot_deg=(0.0, 0.0, signe * 16.0),
        )
        b.boite_simple(
            "cyan", (signe * 0.42, -0.432, 1.96), (0.065, 0.032, 0.36),
            rot_deg=(0.0, 0.0, signe * 16.0),
        )

    # Montant central vertical verrouillant la cage thoracique
    b.boite_simple("fonte", (0.0, -0.45, 1.60), (0.085, 0.075, 0.26))
    b.boite_simple("acier", (0.0, -0.48, 2.27), (0.11, 0.065, 0.14))

    # Quatre paires de côtes métalliques blindées en acier givré barrant les baffles
    for z_cote, y_pointe in ((1.72, -0.50), (1.89, -0.52), (2.06, -0.52), (2.22, -0.49)):
        for signe in (-1.0, 1.0):
            p_ext = Vector((signe * 0.50, -0.44, z_cote + 0.04))
            p_int = Vector((signe * 0.11, y_pointe, z_cote - 0.02))
            b.barre_segment("acier", p_ext, p_int, 0.036, 0.032, chanfrein=0.008)

    return b.terminer()


def construire_casque_couronne(palette):
    """Casque-couronne nordique, visière cryo-cyan, vocaliseur et deux pavillons-cornes."""
    b = ConstructeurMaillage("Hurleur_CasqueCouronne", palette)

    # Calotte blindée facettée et crête sagittale en acier givré
    b.boite_chanfreinee(
        "fonte", (0.0, -0.05, 2.68), (0.44, 0.48, 0.44),
        chanfrein=0.055, effilage_haut=(0.86, 0.88),
    )
    b.boite_chanfreinee(
        "acier", (0.0, -0.02, 2.91), (0.08, 0.44, 0.16),
        chanfrein=0.016, effilage_haut=(0.55, 0.80),
    )
    # Visage encastré sombre, garde-joues blindés et protège-nuque
    b.boite_simple("noir", (0.0, -0.25, 2.62), (0.30, 0.10, 0.30))
    for signe in (-1.0, 1.0):
        b.boite_chanfreinee(
            "fonte", (signe * 0.19, -0.20, 2.58), (0.13, 0.22, 0.28),
            chanfrein=0.02, rot_deg=(0.0, 0.0, signe * 16.0),
        )
        b.boite_simple(
            "rouille", (signe * 0.22, -0.12, 2.56), (0.06, 0.18, 0.10),
            rot_deg=(0.0, 0.0, signe * 10.0),
        )

    # Couronne frontale nordique crénelée en acier givré (3 pointes forgées)
    b.boite_chanfreinee(
        "acier", (0.0, -0.25, 2.82), (0.46, 0.14, 0.10),
        chanfrein=0.016, effilage_haut=(0.94, 0.90),
    )
    b.boite_simple("acier", (0.0, -0.30, 2.93), (0.09, 0.065, 0.17), effilage_haut=(0.28, 0.55))
    for signe in (-1.0, 1.0):
        b.boite_simple(
            "acier", (signe * 0.15, -0.27, 2.91), (0.075, 0.06, 0.14),
            rot_deg=(0.0, signe * 14.0, signe * 12.0), effilage_haut=(0.30, 0.55),
        )

    # Visière acoustique cryo-cyan en V et nasal forgé
    for signe in (-1.0, 1.0):
        b.boite_simple(
            "cyan", (signe * 0.085, -0.295, 2.69), (0.135, 0.04, 0.044),
            rot_deg=(0.0, -signe * 12.0, signe * 10.0),
        )
    b.boite_simple("acier", (0.0, -0.305, 2.65), (0.048, 0.055, 0.14))

    # Mâchoire-vocaliseur à grille d'acier sur gorge bleu-violet (« Hurleur »)
    b.boite_simple("violet", (0.0, -0.282, 2.53), (0.20, 0.04, 0.11))
    for dx in (-0.075, -0.025, 0.025, 0.075):
        b.boite_simple("acier", (dx, -0.302, 2.53), (0.022, 0.032, 0.13))
    b.boite_simple("fonte", (0.0, -0.28, 2.455), (0.24, 0.09, 0.045))

    # Deux grands pavillons acoustiques recourbés en cornes (creux, lèvre en acier)
    for signe in (-1.0, 1.0):
        p0 = Vector((signe * 0.20, -0.04, 2.74))
        p1 = Vector((signe * 0.56, 0.06, 2.66))
        p2 = Vector((signe * 0.80, -0.08, 2.88))
        p3 = Vector((signe * 0.62, -0.28, 3.00))
        pts = _evaluer_bezier_cubique(p0, p1, p2, p3, 10)
        rayons = [
            0.072 + 0.134 * ((i / 10.0) ** 2.15)
            for i in range(11)
        ]
        reperes = b.pavillon_acoustique(
            pts, rayons, segments=16,
            mat_corps="fonte", mat_levre="acier", mat_gorge="noir", mat_coeur="cyan",
            profondeur_gorge=4,
        )

        # Colliers rouillés et anneau d'acier à l'embase et à mi-courbe
        b.anneau_creux("rouille", pts[0], reperes[0][2], 0.105, 0.068, 0.075, segments=10)
        b.anneau_creux("rouille", pts[4], reperes[4][2], rayons[4] + 0.022, rayons[4] - 0.005, 0.052, segments=10)
        b.anneau_creux("acier", pts[7], reperes[7][2], rayons[7] + 0.020, rayons[7] - 0.005, 0.042, segments=12)

        # Trois ailettes radiales de diffusion sonore dans la bouche du pavillon
        p_bouche = pts[-1]
        nx_f, by_f, tz_f = reperes[-1]
        for k in range(3):
            a = 2.0 * math.pi * k / 3.0
            dir_r = nx_f * math.cos(a) + by_f * math.sin(a)
            p_a = p_bouche - tz_f * 0.06 + dir_r * 0.025
            p_b = p_bouche + tz_f * 0.005 + dir_r * (rayons[-1] * 0.78)
            b.barre_segment("acier", p_a, p_b, 0.018, 0.024, ref_hint=tz_f)

    return b.terminer()


def construire_tambour_dos(palette):
    """Grand tambour de guerre dorsal à peau tendue cerclé de fer, tirants et tuyaux."""
    b = ConstructeurMaillage("Hurleur_TambourDos", palette)

    centre = Vector((0.0, 0.72, 2.40))
    tilt = math.radians(-10.0)
    axe_y = Vector((0.0, math.cos(tilt), -math.sin(tilt))).normalized()
    nx, by, tz = _base_orthonormee(axe_y, ref_hint=Vector((0.0, 0.0, 1.0)))

    r_fut = 0.70
    demi_prof = 0.20

    # Fût cylindrique du tambour en fonte + bande centrale de rouille nordique
    b.cylindre(
        "fonte", centre - tz * demi_prof, centre + tz * demi_prof,
        r_fut, r_fut, segments=20, chanfrein=0.018, smooth=True,
    )
    b.anneau_creux("rouille", centre, tz, r_fut + 0.018, r_fut - 0.01, 0.14, segments=20)

    # Peaux tendues avant et arrière (contraste pâle très lisible en vue 3/4)
    for cote in (-1.0, 1.0):
        pos_peau = centre + tz * (cote * (demi_prof - 0.005))
        b.cylindre(
            "peau", pos_peau - tz * (cote * 0.015), pos_peau + tz * (cote * 0.024),
            r_fut - 0.02, r_fut - 0.05, segments=20, smooth=True,
        )
        # Double cercle de fer (corps fonte + bord extérieur acier givré)
        b.anneau_creux("fonte", centre + tz * (cote * (demi_prof - 0.01)), tz, r_fut + 0.048, r_fut - 0.028, 0.082, segments=20)
        b.anneau_creux("acier", centre + tz * (cote * (demi_prof + 0.022)), tz, r_fut + 0.056, r_fut - 0.015, 0.032, segments=20)

    # Motif acoustique géométrique nordique original sur la face arrière + anneau frontal visible en 3/4
    face_av = centre - tz * (demi_prof + 0.022)
    b.anneau_creux("noir", face_av, tz, 0.50, 0.43, 0.020, segments=16)

    face_ar = centre + tz * (demi_prof + 0.022)
    b.anneau_creux("noir", face_ar, tz, 0.44, 0.37, 0.022, segments=16)
    b.anneau_creux("violet", face_ar + tz * 0.004, tz, 0.24, 0.19, 0.020, segments=16)
    b.cylindre("acier", face_ar - tz * 0.01, face_ar + tz * 0.045, 0.11, 0.065, segments=8, smooth=False)
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0
        dir_r = nx * math.cos(a) + by * math.sin(a)
        p_in = face_ar + dir_r * 0.25 + tz * 0.006
        p_out = face_ar + dir_r * 0.57 + tz * 0.006
        b.barre_segment("fonte", p_in, p_out, 0.022, 0.036, ref_hint=tz)

    # 12 tirants de tension forgés et laçages croisés en zigzag autour du fût
    n_tirants = 12
    for i in range(n_tirants):
        a0 = 2.0 * math.pi * i / n_tirants
        a1 = 2.0 * math.pi * ((i + 0.5) % n_tirants) / n_tirants
        a2 = 2.0 * math.pi * ((i + 1) % n_tirants) / n_tirants
        d0 = nx * math.cos(a0) + by * math.sin(a0)
        d1 = nx * math.cos(a1) + by * math.sin(a1)
        d2 = nx * math.cos(a2) + by * math.sin(a2)

        # Tirant axial acier entre les deux cercles
        p_av = centre - tz * (demi_prof + 0.01) + d0 * (r_fut + 0.042)
        p_ar = centre + tz * (demi_prof + 0.01) + d0 * (r_fut + 0.042)
        b.barre_segment("acier", p_av, p_ar, 0.036, 0.036, ref_hint=d0)

        # Laçage diagonal rouillé en zigzag
        p_mid_ar = centre + tz * (demi_prof - 0.02) + d1 * (r_fut + 0.022)
        p_next_av = centre - tz * (demi_prof - 0.02) + d2 * (r_fut + 0.022)
        b.barre_segment("rouille", p_av - d0 * 0.016, p_mid_ar, 0.022, 0.018, ref_hint=d0)
        b.barre_segment("rouille", p_mid_ar, p_next_av, 0.022, 0.018, ref_hint=d2)

    # Berceau de fixation en fonte reliant solidement le tambour au dos du torse
    b.boite_chanfreinee("fonte", (0.0, 0.46, 2.04), (0.76, 0.34, 0.62), chanfrein=0.032)
    for signe in (-1.0, 1.0):
        b.barre_segment(
            "acier",
            (signe * 0.34, 0.38, 1.72),
            (signe * 0.54, 0.62, 2.18),
            0.09, 0.09, chanfrein=0.014,
        )
        # Deux tuyaux d'orgue / résonateurs dorsaux flanquant le tambour
        p_bas = Vector((signe * 0.66, 0.50, 2.18))
        p_haut = Vector((signe * 0.78, 0.56, 3.04))
        b.cylindre("fonte", p_bas, p_haut, 0.082, 0.072, segments=10, chanfrein=0.012)
        b.anneau_creux("acier", p_haut - Vector((0.0, 0.0, 0.04)), p_haut - p_bas, 0.092, 0.056, 0.075, segments=10)
        b.anneau_creux("rouille", (p_bas + p_haut) * 0.5, p_haut - p_bas, 0.095, 0.072, 0.065, segments=10)
        b.boite_simple("violet", (signe * 0.75, 0.48, 2.86), (0.045, 0.03, 0.14), rot_deg=(0.0, signe * 8.0, 0.0))

    return b.terminer()


def construire_bras_gauche_baffle(palette):
    """Bras gauche (+X) en brassard-baffle blindé à canon acoustique pour les salves."""
    b = ConstructeurMaillage("Hurleur_BrasGaucheBaffle", palette)

    p_epaule = Vector((0.84, 0.00, 2.16))
    p_coude = Vector((1.06, -0.06, 1.62))
    p_bouche = Vector((1.22, -0.82, 1.48))

    # Bicep blindé + bande rouillée + coudière d'acier
    b.cylindre("noir", p_epaule, p_coude, 0.145, 0.135, segments=10)
    b.boite_chanfreinee(
        "fonte", (0.97, -0.03, 1.88), (0.30, 0.32, 0.44),
        chanfrein=0.028, rot_deg=(-8.0, -22.0, 0.0),
    )
    b.boite_simple("rouille", (1.02, -0.04, 1.76), (0.32, 0.34, 0.07), rot_deg=(-8.0, -22.0, 0.0))
    b.boite_chanfreinee(
        "acier", (1.13, 0.08, 1.60), (0.24, 0.24, 0.26),
        chanfrein=0.026, rot_deg=(18.0, -15.0, 0.0), effilage_haut=(0.82, 0.82),
    )

    # Repère local aligné sur l'avant-bras : tz vers la bouche, by vers le haut (+Z), nx vers +X
    axe_avant = (p_bouche - p_coude).normalized()
    nx, by, tz = _repere_avec_haut(axe_avant, (0.0, 0.0, 1.0))
    m_baffle = _matrice_repere((p_coude + p_bouche) * 0.5 + tz * 0.03, nx, by, tz)

    # Colossal caisson-brassard blindé englobant tout l'avant-bras
    b.boite_chanfreinee(
        "fonte", (0.0, 0.0, 0.0), (0.44, 0.50, 0.78),
        chanfrein=0.042, effilage_bas=(0.84, 0.84), effilage_haut=(1.08, 1.06),
        matrice=m_baffle,
    )
    # Visière supérieure blindée et nageoires latérales en acier givré
    b.boite_chanfreinee(
        "acier", (0.0, 0.0, 0.0), (0.46, 0.11, 0.72),
        chanfrein=0.02, effilage_haut=(1.04, 0.90),
        matrice=m_baffle @ _matrice_rigide((0.0, 0.25, 0.06), (6.0, 0.0, 0.0)),
    )
    for sx in (-1.0, 1.0):
        b.boite_chanfreinee(
            "acier", (0.0, 0.0, 0.0), (0.09, 0.34, 0.64),
            chanfrein=0.016,
            matrice=m_baffle @ _matrice_rigide((sx * 0.24, 0.02, 0.04), (0.0, 0.0, 0.0)),
        )
    # Sangles rouillées et rivets latéraux sur le brassard
    for dz in (-0.18, 0.16):
        b.boite_simple(
            "rouille", (0.0, 0.0, 0.0), (0.48, 0.52, 0.065),
            matrice=m_baffle @ _matrice_rigide((0.0, 0.0, dz)),
        )
        p_riv = m_baffle @ Vector((0.25, 0.14, dz))
        b.rivet("acier", p_riv, nx, rayon=0.022, hauteur=0.016)
        p_riv2 = m_baffle @ Vector((0.25, -0.14, dz))
        b.rivet("acier", p_riv2, nx, rayon=0.022, hauteur=0.016)

    # Bouche frontale du brassard-baffle : canon acoustique central + évents de salve
    p_face = m_baffle @ Vector((0.0, 0.0, 0.395))
    b.cone_haut_parleur(
        p_face, tz, r_ext=0.145, r_coeur=0.058, profondeur=0.11,
        segments=12, mat_corps="noir", mat_bord="acier", mat_coeur="cyan",
    )
    # Évents haut et bas bleu-violet protégés par barreaux d'acier
    for sy in (-0.185, 0.185):
        b.boite_simple(
            "noir", (0.0, 0.0, 0.0), (0.30, 0.075, 0.05),
            matrice=m_baffle @ _matrice_rigide((0.0, sy, 0.385)),
        )
        b.boite_simple(
            "violet", (0.0, 0.0, 0.0), (0.25, 0.048, 0.035),
            matrice=m_baffle @ _matrice_rigide((0.0, sy, 0.402)),
        )
    for dy in (-0.10, 0.10):
        b.boite_simple(
            "acier", (0.0, 0.0, 0.0), (0.38, 0.024, 0.026),
            matrice=m_baffle @ _matrice_rigide((0.0, dy, 0.415)),
        )

    # Main blindée recourbée sous la garde du brassard (poignée interne)
    b.boite_chanfreinee(
        "fonte", (0.0, 0.0, 0.0), (0.20, 0.14, 0.22),
        chanfrein=0.02,
        matrice=m_baffle @ _matrice_rigide((-0.02, -0.25, 0.18)),
    )
    for idx in range(4):
        z_doigt = 0.09 + idx * 0.055
        b.boite_simple(
            "acier", (0.0, 0.0, 0.0), (0.14, 0.085, 0.042),
            matrice=m_baffle @ _matrice_rigide((-0.05, -0.32, z_doigt), (0.0, 0.0, 18.0)),
        )

    # Câble d'alimentation acoustique reliant le flanc gauche au brassard-baffle
    pts_cab = _evaluer_bezier_cubique(
        Vector((0.68, -0.14, 1.82)),
        Vector((0.88, -0.22, 1.50)),
        Vector((1.00, -0.34, 1.38)),
        m_baffle @ Vector((-0.18, -0.12, -0.18)),
        7,
    )
    b.tube_courbe("noir", pts_cab, [0.034] * len(pts_cab), segments=8)

    return b.terminer()


def construire_bras_droit(palette, p_poigne, axe_manche):
    """Bras droit (-X) massif et gantelet de fonte serrant le manche du marteau."""
    b = ConstructeurMaillage("Hurleur_BrasDroit", palette)

    p_epaule = Vector((-0.84, 0.00, 2.16))
    p_coude = Vector((-1.14, -0.02, 1.62))

    # Bicep blindé + bande rouillée + coudière d'acier givré
    b.cylindre("noir", p_epaule, p_coude, 0.15, 0.14, segments=10)
    b.boite_chanfreinee(
        "fonte", (-1.00, -0.01, 1.88), (0.31, 0.33, 0.45),
        chanfrein=0.028, rot_deg=(-4.0, 24.0, 0.0),
    )
    b.boite_simple("rouille", (-1.06, -0.01, 1.76), (0.33, 0.35, 0.07), rot_deg=(-4.0, 24.0, 0.0))
    b.boite_chanfreinee(
        "acier", (-1.20, 0.10, 1.60), (0.25, 0.25, 0.26),
        chanfrein=0.026, rot_deg=(16.0, 14.0, 0.0), effilage_haut=(0.82, 0.82),
    )

    # Avant-bras blindé : tz vers le poignet, by vers le haut (+Z), -nx vers l'extérieur (-X)
    axe_av = (p_poigne - p_coude).normalized()
    nx_a, by_a, tz_a = _repere_avec_haut(axe_av, (0.0, 0.0, 1.0))
    m_av = _matrice_repere((p_coude + p_poigne) * 0.5, nx_a, by_a, tz_a)
    long_av = (p_poigne - p_coude).length

    b.cylindre("noir", p_coude, p_poigne, 0.135, 0.115, segments=10)
    b.boite_chanfreinee(
        "fonte", (0.0, 0.0, 0.0), (0.30, 0.31, long_av * 0.92),
        chanfrein=0.03, effilage_bas=(1.04, 1.04), effilage_haut=(0.86, 0.88),
        matrice=m_av,
    )
    b.boite_chanfreinee(
        "acier", (0.0, 0.0, 0.0), (0.12, 0.10, long_av * 0.78),
        chanfrein=0.016,
        matrice=m_av @ _matrice_rigide((0.0, 0.15, 0.0)),
    )
    for dz in (-0.12, 0.12):
        b.rivet("acier", m_av @ Vector((-0.15, 0.02, dz)), -nx_a, rayon=0.02)

    # Gantelet géant de fonte refermé autour du manche à `p_poigne` (-by face avant -Y)
    nx_h, by_h, tz_h = _repere_avec_haut(axe_manche, (0.0, 1.0, 0.0))
    m_main = _matrice_repere(p_poigne, nx_h, by_h, tz_h)

    b.boite_chanfreinee(
        "fonte", (0.0, 0.0, 0.0), (0.24, 0.24, 0.28),
        chanfrein=0.03, matrice=m_main,
    )
    # Phalanges blindées en acier givré enroulées devant le manche
    for k in range(4):
        z_f = -0.095 + k * 0.063
        b.boite_simple(
            "acier", (0.0, 0.0, 0.0), (0.26, 0.095, 0.048),
            matrice=m_main @ _matrice_rigide((0.02, -0.09, z_f)),
        )
    # Pouce blindé verrouillant la prise
    b.boite_simple(
        "acier", (0.0, 0.0, 0.0), (0.14, 0.085, 0.09),
        matrice=m_main @ _matrice_rigide((0.08, -0.06, 0.13), (20.0, 0.0, 25.0)),
    )

    return b.terminer()


def construire_marteau_diapason(palette, p_poigne, axe_manche):
    """Massif marteau-diapason en fonte à deux branches parallèles et cœur résonant."""
    b = ConstructeurMaillage("Hurleur_MarteauDiapason", palette)

    tz = axe_manche.normalized()
    # Plan des deux branches du diapason orienté ~30° pour être pleinement lisible en 3/4
    dir_fourche_brut = Vector((0.86, 0.50, 0.0))
    nx = (dir_fourche_brut - tz * dir_fourche_brut.dot(tz)).normalized()
    by = tz.cross(nx).normalized()
    m_arme = _matrice_repere(p_poigne, nx, by, tz)

    def _pt(x, y, z):
        return m_arme @ Vector((x, y, z))

    # Pommeau contrepoids à pointe d'acier (t = -0.96 à -0.76, reste bien au-dessus de Z = 0)
    b.boite_chanfreinee(
        "fonte", (0.0, 0.0, 0.0), (0.17, 0.17, 0.18),
        chanfrein=0.024, effilage_bas=(0.76, 0.76),
        matrice=m_arme @ _matrice_rigide((0.0, 0.0, -0.82)),
    )
    b.cylindre("acier", _pt(0.0, 0.0, -0.91), _pt(0.0, 0.0, -1.03), 0.062, 0.012, segments=8, smooth=False)
    b.anneau_creux("rouille", _pt(0.0, 0.0, -0.71), tz, 0.086, 0.056, 0.055, segments=10)

    # Hampe octogonale renforcée en fonte noire + grip cuir vieilli + bagues rouillées
    b.cylindre("noir", _pt(0.0, 0.0, -0.74), _pt(0.0, 0.0, 0.76), 0.058, 0.064, segments=10, smooth=False)
    for z_grip in (-0.28, -0.16, 0.16, 0.28):
        b.anneau_creux("peau", _pt(0.0, 0.0, z_grip), tz, 0.068, 0.054, 0.082, segments=10)
    for z_bag in (-0.36, 0.38, 0.62):
        b.anneau_creux("rouille", _pt(0.0, 0.0, z_bag), tz, 0.082, 0.056, 0.058, segments=10)
    b.boite_chanfreinee(
        "acier", (0.0, 0.0, 0.0), (0.20, 0.20, 0.12),
        chanfrein=0.02, effilage_bas=(0.75, 0.75),
        matrice=m_arme @ _matrice_rigide((0.0, 0.0, 0.71)),
    )

    # Joug-enclume massif en fonte (tête de frappe principale, t = +0.74 à +1.10)
    b.boite_chanfreinee(
        "fonte", (0.0, 0.0, 0.0), (0.60, 0.36, 0.36),
        chanfrein=0.038, effilage_bas=(0.86, 0.90), effilage_haut=(1.04, 1.00),
        matrice=m_arme @ _matrice_rigide((0.0, 0.0, 0.92)),
    )
    # Caps de frappe frontale/arrière en acier givré sur l'enclume
    for sy in (-1.0, 1.0):
        b.boite_chanfreinee(
            "acier", (0.0, 0.0, 0.0), (0.46, 0.10, 0.26),
            chanfrein=0.02,
            matrice=m_arme @ _matrice_rigide((0.0, sy * 0.19, 0.92)),
        )
    # Brides de rouille nordique et rivets sur le joug
    for sx in (-0.22, 0.22):
        b.boite_simple(
            "rouille", (0.0, 0.0, 0.0), (0.065, 0.39, 0.38),
            matrice=m_arme @ _matrice_rigide((sx, 0.0, 0.92)),
        )
        b.rivet("acier", _pt(sx, -0.24, 0.92), -by, rayon=0.022)
        b.rivet("acier", _pt(sx, 0.24, 0.92), by, rayon=0.022)

    # Cœur résonant cryo-cyan logé au creux du U du diapason
    b.boite_chanfreinee(
        "acier", (0.0, 0.0, 0.0), (0.24, 0.22, 0.09),
        chanfrein=0.016,
        matrice=m_arme @ _matrice_rigide((0.0, 0.0, 1.12)),
    )
    b.boite_simple(
        "cyan", (0.0, 0.0, 0.0), (0.17, 0.16, 0.15),
        matrice=m_arme @ _matrice_rigide((0.0, 0.0, 1.21)),
    )

    # Deux branches parallèles massives du diapason (fente centrale dégagée de 0,22 m)
    for sx in (-1.0, 1.0):
        xc = sx * 0.21
        # Corps principal de la branche en fonte sombre (t = +1.06 à +1.68)
        b.boite_chanfreinee(
            "fonte", (0.0, 0.0, 0.0), (0.18, 0.27, 0.62),
            chanfrein=0.026, effilage_haut=(0.88, 0.90),
            matrice=m_arme @ _matrice_rigide((xc, 0.0, 1.38)),
        )
        # Tranchant-masse extérieur en acier givré + saillie de frappe latérale
        b.boite_chanfreinee(
            "acier", (0.0, 0.0, 0.0), (0.085, 0.29, 0.56),
            chanfrein=0.016,
            matrice=m_arme @ _matrice_rigide((xc + sx * 0.075, 0.0, 1.40)),
        )
        b.boite_chanfreinee(
            "acier", (0.0, 0.0, 0.0), (0.14, 0.24, 0.19),
            chanfrein=0.02, effilage_haut=(0.76, 0.85),
            matrice=m_arme @ _matrice_rigide((xc + sx * 0.11, 0.0, 1.54)),
        )
        # Bande résonante bleu-violet et trois dents acoustiques sur la face interne du U
        b.boite_simple(
            "violet", (0.0, 0.0, 0.0), (0.032, 0.15, 0.46),
            matrice=m_arme @ _matrice_rigide((xc - sx * 0.085, 0.0, 1.42)),
        )
        for z_dent in (1.28, 1.43, 1.58):
            b.boite_simple(
                "acier", (0.0, 0.0, 0.0), (0.052, 0.18, 0.042),
                matrice=m_arme @ _matrice_rigide((xc - sx * 0.10, 0.0, z_dent)),
            )

    return b.terminer()


# --------------------------------------------------------------- assemblage
def construire_hurleur_de_fonte():
    """Construit l'ensemble complet du boss « Hurleur de fonte » dans la scène active."""
    palette = creer_palette()

    # Point de prise verrouillé entre le gantelet droit et la hampe du marteau-diapason
    p_poigne = Vector((-1.08, -0.46, 1.44))
    axe_manche = Vector((-0.15, -0.16, 0.975)).normalized()

    construire_jambes(palette)
    construire_corps_caisson(palette)
    construire_cage_ampli(palette)
    construire_casque_couronne(palette)
    construire_tambour_dos(palette)
    construire_bras_gauche_baffle(palette)
    construire_bras_droit(palette, p_poigne, axe_manche)
    construire_marteau_diapason(palette, p_poigne, axe_manche)


if __name__ == "__main__":
    construire_hurleur_de_fonte()
