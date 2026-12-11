"""L'archer d'essai : le guerrier mort qui tire, haut et étroit, son arc au poing droit, une flèche au poing gauche, un
carquois au dos.

    blender -b --factory-startup --python recette.py [-- <dossier de sortie>]

Tout ce qui est commun aux guerriers d'essai est dans `../guerriers_essai.py` : le squelette, les volumes, les gestes
communs, le calage, la provenance et l'export. Cette recette donne ses proportions, son arc, son ton et ses poses clés.
Il tient l'arc de la main droite, celle dont le contrôle des modèles juge l'arme : au départ du tir, l'arc tendu est
devant lui.

Ses durées viennent des réglages livrés (`guerriers_essai.durees_du_type`) : `Ennemis/ReglagesDuTireur.asset` (type
tireur) dit une annonce de 2 temps, un tir qui part un demi-temps avant la frappe et une approche de 2,5 m/s ; au tempo
de 120 du morceau du lieu (`Musique/ReglagesDuTemps.asset`), l'annonce dure 1 s (60 images) et le tir part à 0,75 s ;
un cycle de marche dure 1 s pour 2,5 m. L'étourdi boucle sur un temps de vacillement
(`Corps/Resources/ReglagesDesCorps.asset`), 0,5 s. Ce sont des chiffres de départ.
"""

import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

import guerriers_essai as G  # noqa: E402

# Les poses, aux mesures du témoin : face à -Y, sa droite en -X ; les places des mains dans le repère du torse. `armeD`
# est l'axe de l'arc, de la poignée vers le haut de l'arc ; `armeG` celui de la flèche que tient la main gauche, de
# l'encoche vers la pointe.
GARDE = {
    "dz": -0.02, "bassin": (2.0, 0.0, 0.0), "torse": (3.0, 0.0, 0.0), "tete": (0.0, 0.0, 0.0),
    "md": (-0.3, -0.12, 1.0), "armeD": (0.0, -0.25, 0.97), "cd": (-0.4, 0.6, -0.7),
    "mg": (0.25, -0.02, 0.98), "armeG": (0.0, 0.2, -1.0), "cg": (0.4, 0.6, -0.7),
    "pg": (0.12, -0.04, 0.09), "pd": (-0.12, 0.06, 0.09), "pieds": (0.0, 0.0, 0.0), "pivot": 0.0,
}
# La ligne de tir, dans le repère du torse tourné de profil : droit devant lui, vers la cible.
VISEE = (-0.77, -0.64, 0.0)
# De profil, l'épaule droite vers la cible, le bras de l'arc tendu devant lui, la main gauche encoche la flèche sur la
# corde.
ENCOCHE = G.pose(GARDE, bassin=(0.0, 0.0, 25.0), torse=(0.0, 0.0, 25.0), tete=(0.0, 0.0, -45.0),
                 md=(-0.55, -0.32, 1.47), armeD=(-0.1, 0.0, 1.0), cd=(-0.6, 0.2, -0.6),
                 mg=(-0.35, -0.2, 1.47), armeG=VISEE, cg=(0.6, 0.6, 0.2), pg=(0.2, 0.05, 0.09),
                 pd=(-0.15, -0.1, 0.09), pieds=(0.0, 0.0, 25.0))
# La corde tirée jusqu'au menton, la flèche sur la ligne de tir : l'arc est levé, prêt à tirer.
BANDE = G.pose(ENCOCHE, mg=(-0.09, 0.07, 1.52))
# La corde lâchée : la flèche est partie, la corde est vide ; la main gauche part au carquois, derrière l'épaule
# gauche, et en tire la flèche suivante, pointe en haut.
LACHE = G.pose(BANDE, mg=(0.12, 0.22, 1.62), armeG=(0.1, 0.2, 1.0), cg=(0.7, 0.2, 0.6), md=(-0.57, -0.34, 1.46))
# Hébété, l'arc pendant.
HEBETE = G.pose(GARDE, torse=(8.0, 0.0, 0.0), tete=(10.0, 0.0, 0.0), md=(-0.28, -0.05, 0.85), armeD=(0.0, -0.6, 0.8))


def cles_tir(duree, coup):
    """L'annonce du tir : il lève l'arc et encoche, tend la corde jusqu'au menton et la tient, puis la lâche à
    l'instant `coup`."""
    return [(0.0, GARDE, "doux"), (coup * 0.45, ENCOCHE, "doux"), (coup - 0.08, BANDE, "doux"),
            (coup, G.pose(BANDE, dz=BANDE["dz"] - 0.005), "lin"), (coup + 0.06, LACHE, "doux"), (duree, LACHE, "doux")]


def gestes(nom, duree, coup):
    if nom == "repos":
        return lambda phase: G.respirer(GARDE, phase)
    if nom == "marche":
        return lambda phase: G.marcher(GARDE, phase, pas=0.3)
    if nom == "annonce":
        return cles_tir(duree, coup)
    if nom == "coup-recu":
        return G.cles_coup_recu(GARDE, duree)
    if nom == "projection":
        return G.cles_projection(GARDE, duree)
    if nom == "chute":
        return G.cles_chute(GARDE, duree)
    if nom == "etourdi":
        return lambda phase: G.vaciller(HEBETE, phase)
    raise ValueError("geste inconnu : " + nom)


# L'arc, dans la main droite au repos (le bras en T) : la poignée au poing, les branches vers le haut et le bas, leurs
# bouts ramenés vers l'archer (+Y), la corde tendue de l'un à l'autre. Le carquois est au dos.
ARC = [("cylindre", "RightHand", (-0.75, 0.0, 1.44), (0.022, 0.022, 0.07))]
for _signe in (1, -1):
    ARC += [
        ("boite", "RightHand", (-0.75, 0.0, 1.44 + _signe * 0.13), (0.014, 0.018, 0.07)),
        ("boite", "RightHand", (-0.75, 0.025, 1.44 + _signe * 0.24), (0.012, 0.016, 0.05)),
        ("boite", "RightHand", (-0.75, 0.06, 1.44 + _signe * 0.32), (0.01, 0.014, 0.04)),
    ]
ARC += [
    ("cylindre", "RightHand", (-0.75, 0.075, 1.44), (0.004, 0.004, 0.35)),
    ("cylindre", "Spine2", (0.08, 0.17, 1.3), (0.06, 0.06, 0.25)),
]
# La flèche, au poing gauche au repos (le bras en T) : l'encoche et l'empennage au poing, la hampe et la pointe devant
# lui (-Y).
FLECHE = [
    ("boite", "LeftHand", (0.75, 0.0, 1.44), (0.003, 0.05, 0.02)),
    ("cylindre_y", "LeftHand", (0.75, -0.3, 1.44), (0.006, 0.34, 0.006)),
    ("boite", "LeftHand", (0.75, -0.66, 1.44), (0.01, 0.03, 0.015)),
]

ARCHER = G.Guerrier(
    nom="archer-essai", type="tireur", reglages="ReglagesDuTireur.asset", date="2026-12-11",
    hauteur=2.6, largeur=0.72, epaisseur=0.8, minceur=0.75,
    matiere_du_corps="OsPale", ton_du_corps=(0.6, 0.62, 0.64, 1.0),
    matiere_de_l_arme="Fer", ton_de_l_arme=(0.16, 0.17, 0.2, 1.0),
    pieces=ARC + FLECHE,
    axe_droit=(0.0, 0.0, 1.0), axe_gauche=(0.0, -1.0, 0.0),
    gestes=gestes,
)

if __name__ == "__main__":
    G.fabriquer(ARCHER, __file__)
