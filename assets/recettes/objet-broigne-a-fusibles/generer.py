"""Recette Blender procédurale de la broigne nordique rare.

Construit une cuirasse de dark fantasy nordique (champ de tertres, sans futur
ni aucune machine) : tunique de broigne en cuir charbon et rangées chevauchantes
d'écailles d'acier froid rivetées, épaulières courtes à écailles métalliques,
harnais de sangles de cuir sombre à boucles ouvertes portant une rangée de
quatre plaquettes runiques bleu glacier serties dans des frettes de fer forgé,
arête dorsale forgée simple à harnais croisé, le tout exposé sur un présentoir
trépied minimaliste en fer forgé.

Contraintes respectées :
- compatible Blender 5.2 LTS en mode `--background` ;
- 1 unité = 1 m, face avant orientée `-Y`, pivot centré au sol (`Z = 0`) ;
- gabarit cible ~0,62 × 0,40 × 0,80 m et budget strictement sous 3 000 triangles ;
- palette froide de champ de tertres, strictement sans vert spectral ni rouge
  ou orangé vif (vérifié en linéaire et en sRGB avant conversion URP Lit).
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


def _verifier_couleur_palette(nom: str, rgb_lin: tuple[float, float, float]) -> None:
    """Garantit l'absence de rouge/orangé vif et de vert spectral en linéaire comme en sRGB."""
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


def creer_materiau(
    nom: str,
    couleur_rgb: tuple[float, float, float],
    *,
    metallique: float = 0.0,
    rugosite: float = 0.5,
    emission_rgb: tuple[float, float, float] | None = None,
    force_emission: float = 0.0,
) -> bpy.types.Material:
    """Crée un matériau Principled BSDF autonome compatible URP Lit et Workbench."""
    _verifier_couleur_palette(nom, couleur_rgb)
    if emission_rgb is not None and force_emission > 0.0:
        _verifier_couleur_palette(f"{nom} (émission)", emission_rgb)

    mat = bpy.data.materials.new(name=nom)
    mat.use_nodes = True
    # Couleur viewport explicite pour un aperçu Workbench fidèle aux teintes PBR.
    mat.diffuse_color = (*couleur_rgb, 1.0)
    mat.metallic = metallique
    mat.roughness = rugosite

    arbre = mat.node_tree
    if arbre is not None:
        bsdf = next((n for n in arbre.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            arbre.nodes.clear()
            bsdf = arbre.nodes.new("ShaderNodeBsdfPrincipled")
            sortie = arbre.nodes.new("ShaderNodeOutputMaterial")
            arbre.links.new(bsdf.outputs["BSDF"], sortie.inputs["Surface"])
        bsdf.inputs["Base Color"].default_value = (*couleur_rgb, 1.0)
        bsdf.inputs["Metallic"].default_value = metallique
        bsdf.inputs["Roughness"].default_value = rugosite
        if emission_rgb is not None and force_emission > 0.0:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (*emission_rgb, 1.0)
            elif "Emission" in bsdf.inputs:
                bsdf.inputs["Emission"].default_value = (*emission_rgb, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = force_emission
        else:
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (0.0, 0.0, 0.0, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = 0.0
    return mat


def palette_materiaux() -> dict[str, bpy.types.Material]:
    """Construit la palette froide de champ de tertres hors plage danger."""
    return {
        # Cuir gris-ardoise/charbon (teinte ~217°, froid)
        "cuir_corps": creer_materiau(
            "Broigne_CuirCharbon",
            (0.13, 0.145, 0.17),
            metallique=0.05,
            rugosite=0.78,
        ),
        # Cuir graphite foncé pour les sangles, le col et la ceinture (teinte ~220°)
        "cuir_sangle": creer_materiau(
            "Broigne_CuirSangle",
            (0.085, 0.095, 0.115),
            metallique=0.08,
            rugosite=0.68,
        ),
        # Acier nordique froid pour les écailles, épaulières, frettes et boucles (teinte ~215°)
        "acier_froid": creer_materiau(
            "Broigne_AcierFroid",
            (0.42, 0.47, 0.54),
            metallique=0.85,
            rugosite=0.36,
        ),
        # Acier clair poli pour les rivets et ardillons forgés (teinte ~210°)
        "acier_brillant": creer_materiau(
            "Broigne_AcierBrillant",
            (0.58, 0.66, 0.74),
            metallique=0.92,
            rugosite=0.22,
        ),
        # Fer forgé sombre pour le présentoir, les sertissages et l'arête dorsale (teinte ~214°)
        "fer_sombre": creer_materiau(
            "Broigne_FerForgeSombre",
            (0.21, 0.24, 0.28),
            metallique=0.82,
            rugosite=0.52,
        ),
        # Patine d'oxyde très sombre et désaturée (S = 0,29 < 0,35 et V = 0,24 < 0,25) :
        # reste strictement hors plage danger en linéaire comme en sRGB.
        "rouille_sombre": creer_materiau(
            "Broigne_PatineRouilleSombre",
            (0.24, 0.195, 0.17),
            metallique=0.55,
            rugosite=0.72,
        ),
        # Pierres et runes nordiques gravées bleu glacier rare (RGB 0,30 / 0,62 / 1,00 ; teinte ~212°)
        "rune_glacier": creer_materiau(
            "Broigne_RuneBleuGlacier",
            (0.30, 0.62, 1.00),
            metallique=0.08,
            rugosite=0.22,
            emission_rgb=(0.26, 0.60, 1.00),
            force_emission=1.35,
        ),
    }


# ----------------------------------------------------------- primitives bmesh
def _matrice(
    centre: tuple[float, float, float] | Vector,
    rot: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> Matrix:
    return Matrix.Translation(Vector(centre)) @ Euler(rot, "XYZ").to_matrix().to_4x4()


class ConstructeurMaillage:
    """Assemble des formes low-poly fermées dans un seul objet maillé multi-matériaux."""

    def __init__(self, nom: str) -> None:
        self.nom = nom
        self.bm = bmesh.new()
        self._mats: list[bpy.types.Material] = []
        self._index: dict[str, int] = {}

    def _slot(self, mat: bpy.types.Material) -> int:
        idx = self._index.get(mat.name)
        if idx is None:
            idx = len(self._mats)
            self._mats.append(mat)
            self._index[mat.name] = idx
        return idx

    def _face(self, verts: list, mat_idx: int, smooth: bool = False) -> None:
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return
        f.material_index = mat_idx
        f.smooth = smooth

    def loft(
        self,
        anneaux: list[list[Vector]],
        mat: bpy.types.Material,
        *,
        fermer_bas: bool = True,
        fermer_haut: bool = True,
        lisse: bool = False,
        mats_bandes: list[bpy.types.Material] | None = None,
        mat_cap_bas: bpy.types.Material | None = None,
        mat_cap_haut: bpy.types.Material | None = None,
    ) -> None:
        """Relie une suite d'anneaux de même cardinal en volume fermé."""
        if len(anneaux) < 2:
            return
        n = len(anneaux[0])
        mi_defaut = self._slot(mat)
        groupes = [[self.bm.verts.new(p) for p in anneau] for anneau in anneaux]
        for r in range(len(groupes) - 1):
            mi_bande = self._slot(mats_bandes[r]) if mats_bandes is not None else mi_defaut
            a, b = groupes[r], groupes[r + 1]
            for i in range(n):
                j = (i + 1) % n
                self._face([a[i], a[j], b[j], b[i]], mi_bande, smooth=lisse)
        if fermer_bas and n >= 3:
            mi_bas = self._slot(mat_cap_bas) if mat_cap_bas is not None else mi_defaut
            self._face(list(reversed(groupes[0])), mi_bas, smooth=False)
        if fermer_haut and n >= 3:
            mi_haut = self._slot(mat_cap_haut) if mat_cap_haut is not None else mi_defaut
            self._face(list(groupes[-1]), mi_haut, smooth=False)

    def boite(
        self,
        centre: tuple[float, float, float] | Vector,
        taille: tuple[float, float, float],
        mat: bpy.types.Material,
        *,
        rot: tuple[float, float, float] = (0.0, 0.0, 0.0),
        echelle_bas: tuple[float, float] = (1.0, 1.0),
        echelle_haut: tuple[float, float] = (1.0, 1.0),
    ) -> None:
        """Construit un prisme quadrangulaire éventuellement effilé (12 triangles)."""
        hx, hy, hz = taille[0] * 0.5, taille[1] * 0.5, taille[2] * 0.5
        m = _matrice(centre, rot)
        bas = [
            m @ Vector((-hx * echelle_bas[0], -hy * echelle_bas[1], -hz)),
            m @ Vector((+hx * echelle_bas[0], -hy * echelle_bas[1], -hz)),
            m @ Vector((+hx * echelle_bas[0], +hy * echelle_bas[1], -hz)),
            m @ Vector((-hx * echelle_bas[0], +hy * echelle_bas[1], -hz)),
        ]
        haut = [
            m @ Vector((-hx * echelle_haut[0], -hy * echelle_haut[1], +hz)),
            m @ Vector((+hx * echelle_haut[0], -hy * echelle_haut[1], +hz)),
            m @ Vector((+hx * echelle_haut[0], +hy * echelle_haut[1], +hz)),
            m @ Vector((-hx * echelle_haut[0], +hy * echelle_haut[1], +hz)),
        ]
        self.loft([bas, haut], mat, fermer_bas=True, fermer_haut=True, lisse=False)

    def boite_repere(
        self,
        centre: Vector,
        axe_x: Vector,
        axe_y: Vector,
        axe_z: Vector,
        dim_x: float,
        dim_y: float,
        dim_z: float,
        mat: bpy.types.Material,
    ) -> None:
        """Construit un pavé fermé centré en `centre` dans une base orthonormée explicite (12 triangles)."""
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
        self.loft([bas, haut], mat, fermer_bas=True, fermer_haut=True, lisse=False)

    def barre_3d(
        self,
        p0: Vector,
        p1: Vector,
        normale_ref: Vector,
        largeur: float,
        epaisseur: float,
        mat: bpy.types.Material,
        *,
        depassement: float = 0.0,
    ) -> None:
        """Construit une sangle ou barre droite entre deux points 3D (12 triangles)."""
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

        self.loft([_sec(p_deb), _sec(p_fin)], mat, fermer_bas=True, fermer_haut=True, lisse=False)

    def boucle_ouverte(
        self,
        centre: Vector,
        tang: Vector,
        norm: Vector,
        longueur: float,
        largeur: float,
        epaisseur: float,
        section: float,
        mat_cadre: bpy.types.Material,
        mat_ardillon: bpy.types.Material,
    ) -> None:
        """Construit une boucle forgée ouverte à quatre barres et ardillon (60 triangles)."""
        n = norm.normalized()
        t = tang.normalized()
        b = n.cross(t).normalized()
        t = b.cross(n).normalized()

        dl = (longueur - section) * 0.5
        dw = (largeur - section) * 0.5
        long_lat = max(0.004, longueur - 2.0 * section)

        self.boite_repere(centre + t * dl, t, b, n, section, largeur, epaisseur, mat_cadre)
        self.boite_repere(centre - t * dl, t, b, n, section, largeur, epaisseur, mat_cadre)
        self.boite_repere(centre + b * dw, t, b, n, long_lat, section, epaisseur, mat_cadre)
        self.boite_repere(centre - b * dw, t, b, n, long_lat, section, epaisseur, mat_cadre)
        self.boite_repere(
            centre + n * (epaisseur * 0.14),
            t,
            b,
            n,
            longueur * 0.78,
            section * 0.65,
            epaisseur * 0.60,
            mat_ardillon,
        )

    def cylindre(
        self,
        centre: tuple[float, float, float] | Vector,
        r_bas: float,
        r_haut: float,
        hauteur: float,
        segments: int,
        mat: bpy.types.Material,
        *,
        rot: tuple[float, float, float] = (0.0, 0.0, 0.0),
        fermer_bas: bool = True,
        fermer_haut: bool = True,
        lisse: bool = False,
    ) -> None:
        """Construit un cylindre ou tronc de cône orienté selon +Z local."""
        hz = hauteur * 0.5
        m = _matrice(centre, rot)
        bas = []
        haut = []
        for i in range(segments):
            a = (2.0 * math.pi * i) / segments
            ca, sa = math.cos(a), math.sin(a)
            bas.append(m @ Vector((r_bas * ca, r_bas * sa, -hz)))
            haut.append(m @ Vector((r_haut * ca, r_haut * sa, +hz)))
        self.loft([bas, haut], mat, fermer_bas=fermer_bas, fermer_haut=fermer_haut, lisse=lisse)

    def ecaille(
        self,
        centre: tuple[float, float, float] | Vector,
        largeur: float,
        hauteur: float,
        epaisseur: float,
        mat: bpy.types.Material,
        *,
        rot: tuple[float, float, float] = (0.0, 0.0, 0.0),
        pointe_ratio: float = 0.34,
        chanfrein: float = 0.88,
    ) -> None:
        """Construit une écaille pentagonale biseautée orientée face avant `-Y` (16 triangles)."""
        hw = largeur * 0.5
        hh = hauteur * 0.5
        hy = epaisseur * 0.5
        z_epaule = -hh * (1.0 - 2.0 * pointe_ratio)
        profil = [
            (-hw, +hh),
            (+hw, +hh),
            (+hw, z_epaule),
            (0.0, -hh),
            (-hw, z_epaule),
        ]
        m = _matrice(centre, rot)
        mi = self._slot(mat)
        # Face arrière (+hy) et face avant légèrement resserrée (-hy) pour accuser les arêtes.
        arriere = [self.bm.verts.new(m @ Vector((px, +hy, pz))) for px, pz in profil]
        avant = [self.bm.verts.new(m @ Vector((px * chanfrein, -hy, pz * chanfrein))) for px, pz in profil]
        self._face(avant, mi, smooth=False)
        self._face(list(reversed(arriere)), mi, smooth=False)
        n = len(profil)
        for i in range(n):
            j = (i + 1) % n
            self._face([arriere[i], arriere[j], avant[j], avant[i]], mi, smooth=False)

    def rivet(
        self,
        centre: tuple[float, float, float] | Vector,
        rayon: float,
        saillie: float,
        mat: bpy.types.Material,
        *,
        rot: tuple[float, float, float] = (0.0, 0.0, 0.0),
    ) -> None:
        """Construit un rivet pyramidal forgé pointant vers `-Y` local (6 triangles)."""
        m = _matrice(centre, rot)
        mi = self._slot(mat)
        base = [
            self.bm.verts.new(m @ Vector((-rayon, 0.0, +rayon))),
            self.bm.verts.new(m @ Vector((+rayon, 0.0, +rayon))),
            self.bm.verts.new(m @ Vector((+rayon, 0.0, -rayon))),
            self.bm.verts.new(m @ Vector((-rayon, 0.0, -rayon))),
        ]
        pointe = self.bm.verts.new(m @ Vector((0.0, -saillie, 0.0)))
        self._face(list(reversed(base)), mi, smooth=False)
        for i in range(4):
            j = (i + 1) % 4
            self._face([base[i], base[j], pointe], mi, smooth=False)

    def poutre_courbe(
        self,
        points: list[Vector],
        demi_largeur: float,
        demi_hauteur: float,
        mat: bpy.types.Material,
    ) -> None:
        """Construit une sangle horizontale courbée à section rectangulaire suivant une polyligne 3D."""
        if len(points) < 2:
            return
        anneaux: list[list[Vector]] = []
        up = Vector((0.0, 0.0, 1.0))
        for idx, pt in enumerate(points):
            if idx == 0:
                t = (points[1] - points[0]).normalized()
            elif idx == len(points) - 1:
                t = (points[-1] - points[-2]).normalized()
            else:
                t = (points[idx + 1] - points[idx - 1]).normalized()
            normal = t.cross(up)
            if normal.length < 1e-5:
                normal = Vector((0.0, -1.0, 0.0))
            else:
                normal.normalize()
            b = normal.cross(t).normalized()
            anneaux.append([
                pt - normal * demi_largeur - b * demi_hauteur,
                pt + normal * demi_largeur - b * demi_hauteur,
                pt + normal * demi_largeur + b * demi_hauteur,
                pt - normal * demi_largeur + b * demi_hauteur,
            ])
        self.loft(anneaux, mat, fermer_bas=True, fermer_haut=True, lisse=False)

    def ruban_sangle(
        self,
        points: list[Vector],
        demi_largeur_x: float,
        demi_epaisseur: float,
        mat: bpy.types.Material,
    ) -> None:
        """Construit une sangle plate suivant un profil sagittal sans torsion aux épaules."""
        if len(points) < 2:
            return
        anneaux: list[list[Vector]] = []
        ref_x = Vector((1.0, 0.0, 0.0))
        for idx, pt in enumerate(points):
            if idx == 0:
                t = (points[1] - points[0]).normalized()
            elif idx == len(points) - 1:
                t = (points[-1] - points[-2]).normalized()
            else:
                t = (points[idx + 1] - points[idx - 1]).normalized()
            u = ref_x - t * ref_x.dot(t)
            u.normalize()
            v = u.cross(t).normalized()
            anneaux.append([
                pt - u * demi_largeur_x - v * demi_epaisseur,
                pt + u * demi_largeur_x - v * demi_epaisseur,
                pt + u * demi_largeur_x + v * demi_epaisseur,
                pt - u * demi_largeur_x + v * demi_epaisseur,
            ])
        self.loft(anneaux, mat, fermer_bas=True, fermer_haut=True, lisse=False)

    def finaliser(self) -> bpy.types.Object:
        """Recalcule les normales vers l'extérieur et crée l'objet dans la scène active."""
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        mesh = bpy.data.meshes.new(self.nom)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for mat in self._mats:
            mesh.materials.append(mat)
        mesh.update()
        obj = bpy.data.objects.new(self.nom, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


# ----------------------------------------------------------- profil du torse
# (z, demi-largeur X, profondeur avant -Y, profondeur arrière +Y, arête sternale)
ANNEAUX_TORSE: tuple[tuple[float, float, float, float, float], ...] = (
    (0.235, 0.174, 0.120, 0.112, 0.002),  # bas du gilet en cuir
    (0.305, 0.168, 0.115, 0.108, 0.003),  # haut des hanches
    (0.355, 0.156, 0.108, 0.102, 0.004),  # taille marquée
    (0.445, 0.178, 0.128, 0.116, 0.006),  # bas des côtes
    (0.565, 0.204, 0.145, 0.128, 0.008),  # plastron large
    (0.665, 0.190, 0.126, 0.118, 0.005),  # clavicules / haut d'épaules
    (0.715, 0.104, 0.088, 0.086, 0.002),  # base de l'encolure
)


def _parametres_torse(z: float) -> tuple[float, float, float, float]:
    """Interpole (rx, ry_avant, ry_arriere, arete) à la hauteur `z`."""
    if z <= ANNEAUX_TORSE[0][0]:
        _, rx, ry_av, ry_ar, ar = ANNEAUX_TORSE[0]
        return rx, ry_av, ry_ar, ar
    if z >= ANNEAUX_TORSE[-1][0]:
        _, rx, ry_av, ry_ar, ar = ANNEAUX_TORSE[-1]
        return rx, ry_av, ry_ar, ar
    for i in range(len(ANNEAUX_TORSE) - 1):
        z0, rx0, av0, ar0, k0 = ANNEAUX_TORSE[i]
        z1, rx1, av1, ar1, k1 = ANNEAUX_TORSE[i + 1]
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0)
            return (
                rx0 + (rx1 - rx0) * t,
                av0 + (av1 - av0) * t,
                ar0 + (ar1 - ar0) * t,
                k0 + (k1 - k0) * t,
            )
    _, rx, ry_av, ry_ar, ar = ANNEAUX_TORSE[-1]
    return rx, ry_av, ry_ar, ar


def point_surface_torse(z: float, angle_rad: float, decalage_normal: float = 0.0) -> tuple[Vector, float]:
    """Renvoie un point sur la surface du torse et le lacet (rad) qui oriente `-Y` vers l'extérieur."""
    rx, ry_av, ry_ar, arete = _parametres_torse(z)
    ca = math.cos(angle_rad)
    sa = math.sin(angle_rad)
    sx = math.copysign(abs(ca) ** 0.86, ca)
    sy = math.copysign(abs(sa) ** 0.86, sa)
    ry = ry_av if sa < 0.0 else ry_ar
    x = rx * sx
    y = ry * sy
    if sa < -0.85:
        poids = (-sa - 0.85) / 0.15
        y -= arete * poids
    nx = ca / max(rx, 1e-4)
    ny = sa / max(ry, 1e-4)
    norme = math.hypot(nx, ny)
    nx /= norme
    ny /= norme
    pt = Vector((x + nx * decalage_normal, y + ny * decalage_normal, z))
    # Sous Rz(yaw), le vecteur local (0, -1, 0) devient (sin(yaw), -cos(yaw), 0).
    yaw = math.atan2(nx, -ny)
    return pt, yaw


# --------------------------------------------------------------- construction
def construire_presentoir(mats: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit le présentoir trépied minimaliste en fer forgé, ancré à Z = 0."""
    c = ConstructeurMaillage("PresentoirFer")
    fer = mats["fer_sombre"]
    rouille = mats["rouille_sombre"]
    brillant = mats["acier_brillant"]

    # Moyeu hexagonal posé au sol (Z = 0,000 à 0,032) et bague patinée.
    c.cylindre((0.0, 0.0, 0.016), 0.086, 0.070, 0.032, 6, fer)
    c.cylindre((0.0, 0.0, 0.044), 0.052, 0.038, 0.026, 8, rouille)

    # Trois pieds forgés écartés (deux à l'avant-côté, un à l'arrière jusqu'à Y ≈ +0,204 m).
    for deg in (-30.0, -150.0, 90.0):
        ang = math.radians(deg)
        ux, uy = math.cos(ang), math.sin(ang)
        yaw = ang - math.pi * 0.5

        # Jambe inclinée reliant le moyeu au patin.
        p_deb = Vector((ux * 0.056, uy * 0.056, 0.030))
        p_fin = Vector((ux * 0.166, uy * 0.166, 0.013))
        milieu = (p_deb + p_fin) * 0.5
        longueur = (p_fin - p_deb).length
        pente = math.atan2(p_fin.z - p_deb.z, math.hypot(p_fin.x - p_deb.x, p_fin.y - p_deb.y))
        c.boite(
            milieu,
            (0.026, longueur, 0.018),
            fer,
            rot=(pente, 0.0, yaw),
            echelle_bas=(1.05, 1.0),
            echelle_haut=(0.86, 0.96),
        )

        # Patin plat posé à Z = 0,000.
        c.boite(
            (ux * 0.178, uy * 0.178, 0.009),
            (0.038, 0.050, 0.018),
            rouille,
            rot=(0.0, 0.0, yaw),
            echelle_bas=(1.06, 1.06),
            echelle_haut=(0.82, 0.85),
        )
        c.rivet(
            (ux * 0.180, uy * 0.180, 0.018),
            0.006,
            0.006,
            brillant,
            rot=(-math.pi * 0.5, 0.0, yaw),
        )

    # Mât vertical octogonal et bague forgée visible sous les tassettes.
    c.cylindre((0.0, 0.0, 0.395), 0.023, 0.019, 0.700, 8, fer)
    c.cylindre((0.0, 0.0, 0.145), 0.033, 0.031, 0.020, 8, rouille)

    # Traverse d'épaules dissimulée sous les épaulières.
    c.boite((0.0, 0.0, 0.676), (0.430, 0.026, 0.024), fer)

    # Collerette supérieure et fleuron de forge culminant exactement à Z = 0,800 m.
    c.cylindre((0.0, 0.0, 0.730), 0.044, 0.036, 0.028, 8, rouille)
    anneaux_fleuron = []
    for z, r in ((0.744, 0.034), (0.772, 0.042), (0.800, 0.018)):
        anneaux_fleuron.append([
            Vector((r * math.cos(2.0 * math.pi * i / 8.0), r * math.sin(2.0 * math.pi * i / 8.0), z))
            for i in range(8)
        ])
    c.loft(anneaux_fleuron, fer, fermer_bas=True, fermer_haut=True, lisse=False)
    return c.finaliser()


def construire_torse_cuir(mats: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit la tunique de broigne en cuir charbon, le col montant, la ceinture et les bretelles."""
    c = ConstructeurMaillage("TorseCuir")
    cuir = mats["cuir_corps"]
    sangle = mats["cuir_sangle"]
    acier = mats["acier_froid"]
    brillant = mats["acier_brillant"]

    # Corps du gilet en cuir (12 facettes par anneau).
    n_seg = 12
    anneaux_corps: list[list[Vector]] = []
    for z, _, _, _, _ in ANNEAUX_TORSE:
        anneau = [point_surface_torse(z, (2.0 * math.pi * i) / n_seg)[0] for i in range(n_seg)]
        anneaux_corps.append(anneau)
    c.loft(anneaux_corps, cuir, fermer_bas=True, fermer_haut=True, lisse=False)

    # Col montant nordique ouvert à l'avant en V et plus haut sur la nuque.
    col_ext_bas: list[Vector] = []
    col_ext_haut: list[Vector] = []
    col_int_haut: list[Vector] = []
    col_int_bas: list[Vector] = []
    for i in range(n_seg):
        ang = (2.0 * math.pi * i) / n_seg
        ca, sa = math.cos(ang), math.sin(ang)
        z_haut = 0.748 + 0.008 * sa if sa >= 0.0 else 0.748 + 0.026 * sa
        rx_ext, ry_ext = 0.106, 0.092
        rx_int, ry_int = 0.084, 0.072
        col_ext_bas.append(Vector((rx_ext * ca, ry_ext * sa, 0.706)))
        col_ext_haut.append(Vector((rx_ext * 0.96 * ca, ry_ext * 0.96 * sa, z_haut)))
        col_int_haut.append(Vector((rx_int * ca, ry_int * sa, z_haut - 0.004)))
        col_int_bas.append(Vector((rx_int * ca, ry_int * sa, 0.706)))
    c.loft([col_ext_bas, col_ext_haut, col_int_haut, col_int_bas, col_ext_bas], sangle, fermer_bas=False, fermer_haut=False)

    # Hausse-col métallique riveté sous l'échancrure avant.
    rot_gorget = (-math.radians(22.0), 0.0, 0.0)
    centre_gorget = (0.0, -0.114, 0.692)
    c.boite(
        centre_gorget,
        (0.128, 0.022, 0.036),
        acier,
        rot=rot_gorget,
        echelle_bas=(1.08, 1.0),
        echelle_haut=(0.78, 0.85),
    )
    m_gorget = _matrice(centre_gorget, rot_gorget)
    for sx in (-0.040, 0.040):
        c.rivet(m_gorget @ Vector((sx, -0.0102, 0.0)), 0.006, 0.007, brillant, rot=rot_gorget)

    # Ceinture épaisse en cuir sombre autour de la taille.
    ceint_bas = [point_surface_torse(0.326, (2.0 * math.pi * i) / n_seg, decalage_normal=0.011)[0] for i in range(n_seg)]
    ceint_haut = [point_surface_torse(0.382, (2.0 * math.pi * i) / n_seg, decalage_normal=0.011)[0] for i in range(n_seg)]
    c.loft([ceint_bas, ceint_haut], sangle, fermer_bas=True, fermer_haut=True)

    # Boucle de ceinture anguleuse en acier froid avec ardillon.
    c.boite((0.0, -0.126, 0.354), (0.088, 0.018, 0.068), acier, echelle_bas=(0.90, 1.0), echelle_haut=(1.0, 1.0))
    c.boite((0.0, -0.135, 0.354), (0.046, 0.010, 0.034), sangle)
    c.boite((0.0, -0.137, 0.354), (0.014, 0.014, 0.056), brillant)

    # Deux bretelles de harnais thoracique en cuir foncé passant sur les épaules.
    for signe in (-1.0, 1.0):
        pts_bretelle = [
            point_surface_torse(0.376, math.radians(-90.0 + signe * 28.0), decalage_normal=0.007)[0],
            point_surface_torse(0.560, math.radians(-90.0 + signe * 34.0), decalage_normal=0.005)[0],
            Vector((signe * 0.132, -0.088, 0.692)),
            Vector((signe * 0.134, +0.004, 0.710)),
            Vector((signe * 0.130, +0.090, 0.684)),
            point_surface_torse(0.540, math.radians(90.0 - signe * 34.0), decalage_normal=0.006)[0],
            point_surface_torse(0.376, math.radians(90.0 - signe * 28.0), decalage_normal=0.007)[0],
        ]
        c.ruban_sangle(pts_bretelle, 0.020, 0.007, sangle)

    return c.finaliser()


def construire_ecailles_broigne(mats: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit les rangées d'écailles métalliques chevauchantes et les tassettes articulées."""
    c = ConstructeurMaillage("EcaillesBroigne")
    acier = mats["acier_froid"]
    rouille = mats["rouille_sombre"]
    brillant = mats["acier_brillant"]

    # Rangée abdominale haute (sous les sangles du harnais thoracique).
    for deg in (-138.0, -114.0, -90.0, -66.0, -42.0):
        pt, yaw = point_surface_torse(0.464, math.radians(deg), decalage_normal=0.011)
        rot_ec = (-math.radians(9.0), 0.0, yaw)
        c.ecaille(pt, 0.068, 0.066, 0.015, acier, rot=rot_ec)
        pt_riv = _matrice(pt, rot_ec) @ Vector((0.0, -0.0075, +0.019))
        c.rivet(pt_riv, 0.0055, 0.006, brillant, rot=rot_ec)

    # Rangée abdominale basse décalée en quinconce (bords latéraux patinés).
    angles_bas = (-152.0, -127.0, -102.0, -78.0, -53.0, -28.0)
    for idx, deg in enumerate(angles_bas):
        mat_ec = rouille if idx in (0, len(angles_bas) - 1) else acier
        pt, yaw = point_surface_torse(0.412, math.radians(deg), decalage_normal=0.010)
        rot_ec = (-math.radians(11.0), 0.0, yaw)
        c.ecaille(pt, 0.064, 0.062, 0.015, mat_ec, rot=rot_ec)
        pt_riv = _matrice(pt, rot_ec) @ Vector((0.0, -0.0075, +0.018))
        c.rivet(pt_riv, 0.005, 0.0055, brillant, rot=rot_ec)

    # Écailles dorsales en 3 rangées encadrant l'arête dorsale forgée centrale.
    for r_idx, z_dos in enumerate((0.422, 0.500, 0.578)):
        for deg in (32.0, 62.0, 118.0, 148.0):
            mat_dos = rouille if (r_idx == 0 and deg in (32.0, 148.0)) else acier
            pt, yaw = point_surface_torse(z_dos, math.radians(deg), decalage_normal=0.010)
            c.ecaille(pt, 0.068, 0.068, 0.015, mat_dos, rot=(-math.radians(9.0), 0.0, yaw))

    # Tassettes articulées sous la ceinture (2 étages chevauchants évasés).
    angles_tassettes = (-122.0, -90.0, -58.0, 0.0, 58.0, 90.0, 122.0, 180.0)
    for idx, deg in enumerate(angles_tassettes):
        ang = math.radians(deg)
        est_cote = deg in (0.0, 180.0)
        larg_sup = 0.092 if not est_cote else 0.100
        pt_sup, yaw = point_surface_torse(0.292, ang, decalage_normal=0.016)
        rot_sup = (-math.radians(13.0), 0.0, yaw)
        c.ecaille(
            pt_sup,
            larg_sup,
            0.082,
            0.016,
            acier,
            rot=rot_sup,
            pointe_ratio=0.26,
        )
        # Second rang pointu qui déborde en bas de jupe (alternance patine/acier).
        mat_inf = rouille if idx % 2 == 0 else acier
        pt_inf, _ = point_surface_torse(0.242, ang, decalage_normal=0.022)
        c.ecaille(
            pt_inf,
            larg_sup * 0.84,
            0.072,
            0.014,
            mat_inf,
            rot=(-math.radians(16.0), 0.0, yaw),
            pointe_ratio=0.38,
        )
        if deg in (-122.0, -90.0, -58.0, 0.0, 180.0):
            pt_riv = _matrice(pt_sup, rot_sup) @ Vector((0.0, -0.008, +0.023))
            c.rivet(pt_riv, 0.006, 0.0065, brillant, rot=rot_sup)

    return c.finaliser()


def construire_epaulieres(mats: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit des épaulières nordiques courtes et anguleuses à écailles métalliques."""
    c = ConstructeurMaillage("Epaulieres")
    acier = mats["acier_froid"]
    fer = mats["fer_sombre"]
    rouille = mats["rouille_sombre"]
    brillant = mats["acier_brillant"]

    # Profil d'une coque d'épaulière courte (X jusqu'à ±0,310 m => largeur totale ~0,62 m).
    stations_coque = (
        # (x_abs, demi_profondeur_Y, z_bords, z_crete, epaisseur)
        (0.162, 0.086, 0.692, 0.724, 0.016),
        (0.236, 0.104, 0.674, 0.712, 0.018),
        (0.308, 0.092, 0.634, 0.666, 0.015),
    )

    for signe in (-1.0, 1.0):
        anneaux_coque: list[list[Vector]] = []
        for x_abs, hy, zb, zc, ep in stations_coque:
            x = signe * x_abs
            section = [
                Vector((x, -hy, zb)),
                Vector((x, 0.0, zc)),
                Vector((x, +hy, zb + 0.003)),
                Vector((x, +hy * 0.90, zb + 0.003 - ep)),
                Vector((x, 0.0, zc - ep)),
                Vector((x, -hy * 0.90, zb - ep)),
            ]
            if signe < 0.0:
                section.reverse()
            anneaux_coque.append(section)
        c.loft(anneaux_coque, acier, fermer_bas=True, fermer_haut=True, lisse=False)

        # Arête forgée courant sur la crête anguleuse.
        c.boite(
            (signe * 0.236, 0.0, 0.710),
            (0.148, 0.022, 0.022),
            fer,
            rot=(0.0, signe * math.radians(21.5), 0.0),
            echelle_bas=(1.0, 1.0),
            echelle_haut=(0.86, 0.65),
        )

        # Bordure inférieure patinée soulignant la pointe externe de l'épaulière.
        c.boite(
            (signe * 0.296, 0.0, 0.640),
            (0.026, 0.172, 0.018),
            rouille,
            rot=(0.0, signe * math.radians(28.0), 0.0),
            echelle_bas=(0.90, 0.92),
            echelle_haut=(1.0, 1.0),
        )

        # Deux étages d'écailles métalliques suspendues sous la coque (signature « broigne »).
        yaw_epaule = math.pi * 0.5 if signe > 0.0 else -math.pi * 0.5
        for y_off in (-0.056, 0.0, 0.056):
            c.ecaille(
                (signe * 0.244, y_off, 0.632),
                0.062,
                0.064,
                0.014,
                acier,
                rot=(-math.radians(22.0), 0.0, yaw_epaule),
            )
        for idx_inf, y_off in enumerate((-0.030, 0.030)):
            mat_ec = rouille if idx_inf == 0 else acier
            c.ecaille(
                (signe * 0.264, y_off, 0.586),
                0.060,
                0.058,
                0.013,
                mat_ec,
                rot=(-math.radians(25.0), 0.0, yaw_epaule),
            )

        # Rivets d'ancrage brillants sur le dessus de l'épaulière.
        for x_riv, y_riv, z_riv in ((0.188, -0.044, 0.704), (0.188, +0.044, 0.704), (0.254, 0.0, 0.714)):
            c.rivet(
                (signe * x_riv, y_riv, z_riv),
                0.006,
                0.0065,
                brillant,
                rot=(-math.pi * 0.5, signe * math.radians(20.0), 0.0),
            )

    return c.finaliser()


# Géométrie partagée des 4 plaquettes runiques thoraciques : (x, y, z, yaw_deg)
POSITIONS_PLAQUETTES: tuple[tuple[float, float, float, float], ...] = (
    (-0.118, -0.146, 0.573, -24.0),
    (-0.041, -0.168, 0.575, -7.0),
    (+0.041, -0.168, 0.575, +7.0),
    (+0.118, -0.146, 0.573, +24.0),
)
INCLINAISON_PLAQUETTE_RAD = -math.radians(7.0)


def _matrice_plaquette(x: float, y: float, z: float, yaw_deg: float) -> Matrix:
    return _matrice((x, y, z), (INCLINAISON_PLAQUETTE_RAD, 0.0, math.radians(yaw_deg)))


def _octogone_plaquette(
    m: Matrix,
    hw: float,
    hh: float,
    y_local: float,
    *,
    chanfrein_x: float = 0.64,
    chanfrein_z: float = 0.78,
) -> list[Vector]:
    """Profil octogonal allongé de tablette nordique dans le repère de la plaquette."""
    profil = (
        (-hw * chanfrein_x, +hh),
        (+hw * chanfrein_x, +hh),
        (+hw, +hh * chanfrein_z),
        (+hw, -hh * chanfrein_z),
        (+hw * chanfrein_x, -hh),
        (-hw * chanfrein_x, -hh),
        (-hw, -hh * chanfrein_z),
        (-hw, +hh * chanfrein_z),
    )
    return [m @ Vector((u, y_local, v)) for u, v in profil]


def construire_harnais_thoracique(mats: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit le harnais de sangles de cuir à boucles d'acier, les quatre frettes de fer forgé
    et l'arête dorsale forgée simple avec harnais dorsal croisé."""
    c = ConstructeurMaillage("HarnaisThoracique")
    sangle = mats["cuir_sangle"]
    fer = mats["fer_sombre"]
    acier = mats["acier_froid"]
    brillant = mats["acier_brillant"]
    rouille = mats["rouille_sombre"]

    # Deux sangles thoraciques horizontales en cuir sombre portant les quatre plaquettes runiques.
    pts_haut = [point_surface_torse(0.629, math.radians(-136.0), decalage_normal=0.011)[0]]
    pts_bas = [point_surface_torse(0.517, math.radians(-136.0), decalage_normal=0.011)[0]]

    for idx, (x, y, z, yaw_deg) in enumerate(POSITIONS_PLAQUETTES):
        rot = (INCLINAISON_PLAQUETTE_RAD, 0.0, math.radians(yaw_deg))
        m = _matrice_plaquette(x, y, z, yaw_deg)
        pts_haut.append(m @ Vector((0.0, +0.006, +0.054)))
        pts_bas.append(m @ Vector((0.0, +0.006, -0.054)))

        # Frette octogonale en fer forgé sombre à chanfrein frontal en acier froid.
        c.loft(
            [
                _octogone_plaquette(m, 0.031, 0.057, +0.014),
                _octogone_plaquette(m, 0.030, 0.056, -0.006),
                _octogone_plaquette(m, 0.025, 0.049, -0.013),
            ],
            fer,
            fermer_bas=True,
            fermer_haut=True,
            mats_bandes=[fer, acier],
            mat_cap_bas=fer,
            mat_cap_haut=fer,
        )

        # Deux agrafes forgées haut et bas pinçant la frette sur les sangles de cuir + rivets.
        mat_agrafe = rouille if idx in (0, 3) else fer
        for z_ag in (-0.055, +0.055):
            c.boite(
                m @ Vector((0.0, +0.002, z_ag)),
                (0.034, 0.026, 0.018),
                mat_agrafe,
                rot=rot,
                echelle_bas=(0.94, 1.0),
                echelle_haut=(0.94, 1.0),
            )
            c.rivet(
                m @ Vector((0.0, -0.011, z_ag)),
                0.0055,
                0.0065,
                brillant,
                rot=rot,
            )

    pts_haut.append(point_surface_torse(0.629, math.radians(-44.0), decalage_normal=0.011)[0])
    pts_bas.append(point_surface_torse(0.517, math.radians(-44.0), decalage_normal=0.011)[0])

    c.poutre_courbe(pts_haut, 0.008, 0.012, sangle)
    c.poutre_courbe(pts_bas, 0.008, 0.012, sangle)

    # Sangles latérales en cuir sombre et boucles ouvertes en acier froid sur les flancs.
    for signe in (-1.0, 1.0):
        pts_flanc = [
            point_surface_torse(0.562, math.radians(-90.0 + signe * 46.0), decalage_normal=0.011)[0],
            point_surface_torse(0.556, math.radians(-90.0 + signe * 78.0), decalage_normal=0.011)[0],
            point_surface_torse(0.552, math.radians(-90.0 + signe * 114.0), decalage_normal=0.011)[0],
            point_surface_torse(0.548, math.radians(-90.0 + signe * 148.0), decalage_normal=0.011)[0],
        ]
        c.poutre_courbe(pts_flanc, 0.007, 0.014, sangle)

        ang_bcl = math.radians(-90.0 + signe * 66.0)
        p_bcl, yaw_bcl = point_surface_torse(0.559, ang_bcl, decalage_normal=0.015)
        n_bcl = Vector((math.sin(yaw_bcl), -math.cos(yaw_bcl), 0.0))
        t_bcl = Vector((math.cos(yaw_bcl), math.sin(yaw_bcl), 0.0))
        c.boucle_ouverte(p_bcl, t_bcl, n_bcl, 0.042, 0.036, 0.011, 0.007, acier, brillant)

    # Arête dorsale forgée simple suivant le galbe du dos + deux rivets d'ancrage.
    p_dos_bas = point_surface_torse(0.395, math.pi * 0.5, decalage_normal=0.014)[0]
    p_dos_mid = point_surface_torse(0.565, math.pi * 0.5, decalage_normal=0.014)[0]
    p_dos_haut = point_surface_torse(0.655, math.pi * 0.5, decalage_normal=0.014)[0]
    for p_a, p_b in ((p_dos_bas, p_dos_mid), (p_dos_mid, p_dos_haut)):
        c.barre_3d(p_a, p_b, Vector((0.0, 1.0, 0.0)), 0.034, 0.016, fer, depassement=0.002)
        c.barre_3d(
            p_a + Vector((0.0, 0.008, 0.0)),
            p_b + Vector((0.0, 0.008, 0.0)),
            Vector((0.0, 1.0, 0.0)),
            0.016,
            0.010,
            acier,
            depassement=0.001,
        )
    for z_riv_d in (0.425, 0.625):
        p_rd = point_surface_torse(z_riv_d, math.pi * 0.5, decalage_normal=0.027)[0]
        c.rivet(p_rd, 0.0055, 0.006, brillant, rot=(0.0, 0.0, math.pi))

    # Harnais dorsal croisé en cuir sombre à boucle ouverte en acier froid et rivets d'angle.
    p_croix = point_surface_torse(0.525, math.pi * 0.5, decalage_normal=0.027)[0]
    for a_haut, a_bas in ((130.0, 52.0), (50.0, 128.0)):
        p_h = point_surface_torse(0.648, math.radians(a_haut), decalage_normal=0.018)[0]
        p_b = point_surface_torse(0.392, math.radians(a_bas), decalage_normal=0.018)[0]
        c.barre_3d(p_h, p_croix, Vector((0.0, 1.0, 0.0)), 0.026, 0.010, sangle, depassement=0.006)
        c.barre_3d(p_croix, p_b, Vector((0.0, 1.0, 0.0)), 0.026, 0.010, sangle, depassement=0.006)
        for z_c, ang_c in ((0.640, a_haut), (0.400, a_bas)):
            p_rc, yaw_rc = point_surface_torse(z_c, math.radians(ang_c), decalage_normal=0.023)
            c.rivet(p_rc, 0.0055, 0.006, brillant, rot=(0.0, 0.0, yaw_rc))

    c.boucle_ouverte(
        p_croix + Vector((0.0, 0.005, 0.0)),
        Vector((1.0, 0.0, 0.0)),
        Vector((0.0, 1.0, 0.0)),
        0.048,
        0.040,
        0.012,
        0.008,
        acier,
        brillant,
    )

    return c.finaliser()


def _ajouter_trait_rune(
    c: ConstructeurMaillage,
    m: Matrix,
    u0: float,
    v0: float,
    u1: float,
    v1: float,
    largeur: float,
    mat: bpy.types.Material,
    *,
    y_face: float = -0.013,
    saillie: float = 0.0065,
) -> None:
    """Grave un trait de rune géométrique biseauté en relief dans le plan de la plaquette (12 triangles)."""
    du, dv = u1 - u0, v1 - v0
    longueur = math.hypot(du, dv)
    if longueur < 1e-5:
        return
    tu, tv = du / longueur, dv / longueur
    pu, pv = -tv, tu
    hw = largeur * 0.5
    hw_av = hw * 0.80
    ext = 0.0015

    su0, sv0 = u0 - tu * ext, v0 - tv * ext
    su1, sv1 = u1 + tu * ext, v1 + tv * ext
    y_ar = y_face + 0.0015
    y_av = y_face - saillie

    arriere = [
        m @ Vector((su0 - pu * hw, y_ar, sv0 - pv * hw)),
        m @ Vector((su1 - pu * hw, y_ar, sv1 - pv * hw)),
        m @ Vector((su1 + pu * hw, y_ar, sv1 + pv * hw)),
        m @ Vector((su0 + pu * hw, y_ar, sv0 + pv * hw)),
    ]
    avant = [
        m @ Vector((su0 - pu * hw_av, y_av, sv0 - pv * hw_av)),
        m @ Vector((su1 - pu * hw_av, y_av, sv1 - pv * hw_av)),
        m @ Vector((su1 + pu * hw_av, y_av, sv1 + pv * hw_av)),
        m @ Vector((su0 + pu * hw_av, y_av, sv0 + pv * hw_av)),
    ]
    c.loft([arriere, avant], mat, fermer_bas=True, fermer_haut=True, lisse=False)


def _ajouter_pierre_runique(
    c: ConstructeurMaillage,
    m: Matrix,
    rx: float,
    rz: float,
    mat: bpy.types.Material,
    *,
    y_face: float = -0.013,
    saillie: float = 0.009,
) -> None:
    """Sertit une pierre runique losange facettée au cœur de la plaquette (12 triangles)."""
    y_ar = y_face + 0.0015
    y_av = y_face - saillie
    base = [
        m @ Vector((0.0, y_ar, -rz)),
        m @ Vector((+rx, y_ar, 0.0)),
        m @ Vector((0.0, y_ar, +rz)),
        m @ Vector((-rx, y_ar, 0.0)),
    ]
    couronne = [
        m @ Vector((0.0, y_av, -rz * 0.52)),
        m @ Vector((+rx * 0.52, y_av, 0.0)),
        m @ Vector((0.0, y_av, +rz * 0.52)),
        m @ Vector((-rx * 0.52, y_av, 0.0)),
    ]
    c.loft([base, couronne], mat, fermer_bas=True, fermer_haut=True, lisse=False)


def construire_plaquettes_runiques(mats: dict[str, bpy.types.Material]) -> bpy.types.Object:
    """Construit les quatre pierres et runes géométriques nordiques inventées en bleu glacier rare."""
    c = ConstructeurMaillage("PlaquettesRuniques")
    glacier = mats["rune_glacier"]

    for idx, (x, y, z, yaw_deg) in enumerate(POSITIONS_PLAQUETTES):
        m = _matrice_plaquette(x, y, z, yaw_deg)
        s = -1.0 if idx < 2 else +1.0
        est_externe = idx in (0, 3)

        if est_externe:
            # Glyphe géométrique inventé d'élan (hampe verticale et chevrons fuyants).
            traits = (
                (0.0, -0.040, 0.0, +0.040, 0.0080),
                (0.0, +0.036, s * 0.018, +0.016, 0.0075),
                (0.0, -0.012, s * 0.018, -0.034, 0.0075),
                (0.0, +0.014, -s * 0.015, +0.028, 0.0070),
            )
            rx_p, rz_p, saillie_p = 0.0135, 0.0185, 0.0090
        else:
            # Glyphe géométrique inventé de garde (hampe verticale, fourche haute et crochet bas).
            traits = (
                (0.0, -0.041, 0.0, +0.041, 0.0085),
                (0.0, +0.018, s * 0.018, +0.038, 0.0075),
                (0.0, +0.020, -s * 0.016, +0.036, 0.0075),
                (0.0, -0.020, s * 0.018, -0.036, 0.0075),
            )
            rx_p, rz_p, saillie_p = 0.0140, 0.0195, 0.0095

        for u0, v0, u1, v1, larg in traits:
            _ajouter_trait_rune(c, m, u0, v0, u1, v1, larg, glacier)
        _ajouter_pierre_runique(c, m, rx_p, rz_p, glacier, saillie=saillie_p)

    return c.finaliser()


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


def construire_broigne_nordique() -> None:
    """Assemble la scène complète de la broigne nordique rare et vérifie le budget triangles."""
    mats = palette_materiaux()
    objets = (
        construire_presentoir(mats),
        construire_torse_cuir(mats),
        construire_ecailles_broigne(mats),
        construire_epaulieres(mats),
        construire_harnais_thoracique(mats),
        construire_plaquettes_runiques(mats),
    )

    total_tris = 0
    for obj in objets:
        obj.data.calc_loop_triangles()
        total_tris += len(obj.data.loop_triangles)
    if total_tris <= 0 or total_tris > BUDGET_TRIANGLES_MAX:
        raise RuntimeError(
            f"Broigne nordique hors budget triangles : {total_tris} (max {BUDGET_TRIANGLES_MAX})"
        )

    _configurer_apercu_workbench()


if __name__ == "__main__":
    construire_broigne_nordique()
