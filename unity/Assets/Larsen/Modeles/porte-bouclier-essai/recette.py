"""Le porte-bouclier d'essai : le guerrier mort lourd, large et bas, un bouclier au bras gauche, une hache courte au poing
droit.

    blender -b --factory-startup --python recette.py [-- <dossier de sortie>]

Tout ce qui est commun aux guerriers d'essai est dans `../guerriers_essai.py` : le squelette, les volumes, les gestes
communs, le calage, la provenance et l'export. Cette recette donne ses proportions, ses armes, son ton et ses poses clés.

Ses durées viennent des réglages livrés (`guerriers_essai.durees_du_type`) : `Ennemis/ReglagesDuLourd.asset` (type
lourd) dit une annonce de 4 temps et une approche de 1,8 m/s ; au tempo de 120 du morceau du lieu
(`Musique/ReglagesDuTemps.asset`), l'annonce dure 2 s (120 images), et son coup touche à sa fin, la frappe ; un cycle de
marche dure 1 s pour 1,8 m. L'étourdi boucle sur un temps de vacillement (`Corps/Resources/ReglagesDesCorps.asset`),
0,5 s. Ce sont des chiffres de départ.
"""

import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

import guerriers_essai as G  # noqa: E402

# Les poses, aux mesures du témoin : face à -Y, sa droite en -X ; les places des mains dans le repère du torse. `armeG`
# est la face du bouclier, `armeD` le manche de la hache, vers sa tête.
GARDE = {
    "dz": -0.12, "bassin": (8.0, 0.0, -10.0), "torse": (8.0, 0.0, -5.0), "tete": (-8.0, 0.0, 8.0),
    "md": (-0.35, -0.2, 1.05), "armeD": (0.0, -0.6, 0.8), "cd": (-0.4, 0.6, -0.7),
    "mg": (0.1, -0.42, 1.2), "armeG": (-0.15, -1.0, 0.0), "cg": (0.7, 0.2, -0.7),
    "pg": (0.22, -0.08, 0.09), "pd": (-0.2, 0.12, 0.09), "pieds": (0.0, 0.0, -10.0), "pivot": 0.0,
}
# La hache levée par-dessus l'épaule droite, pointée en arrière ; le bouclier reste devant lui.
LEVEE = G.pose(GARDE, dz=-0.08, torse=(4.0, 0.0, -25.0), tete=(-8.0, 0.0, 25.0), md=(-0.3, 0.15, 1.85),
               armeD=(0.0, 0.75, 0.65), cd=(-0.6, 0.3, 0.4), mg=(0.15, -0.4, 1.25), armeG=(-0.35, -0.95, 0.0))
# La hache abattue devant lui, à côté du bouclier : l'instant où elle touche.
FRAPPE = G.pose(GARDE, dz=-0.2, bassin=(20.0, 0.0, 10.0), torse=(20.0, 0.0, 15.0), tete=(-25.0, 0.0, -15.0),
                md=(-0.1, -0.5, 1.2), armeD=(0.05, -1.0, 0.05), cd=(-0.6, 0.2, -0.7), mg=(0.2, -0.35, 1.1),
                armeG=(0.2, -1.0, 0.0), pg=(0.24, -0.25, 0.09), pd=(-0.2, 0.22, 0.09), pieds=(0.0, 0.0, 10.0))
# Hébété, le bouclier et la hache baissés.
HEBETE = G.pose(GARDE, mg=(0.3, -0.15, 0.95), armeG=(0.3, -0.7, -0.6), md=(-0.3, -0.05, 0.9), armeD=(0.0, -0.3, -0.95))


def gestes(nom, duree, coup):
    if nom == "repos":
        return lambda phase: G.respirer(GARDE, phase)
    if nom == "marche":
        return lambda phase: G.marcher(GARDE, phase, pas=0.22, lever=0.1)
    if nom == "annonce":
        return G.cles_frappe(GARDE, LEVEE, FRAPPE, duree, coup, tenue=0.15)
    if nom == "coup-recu":
        return G.cles_coup_recu(GARDE, duree)
    if nom == "projection":
        return G.cles_projection(GARDE, duree)
    if nom == "chute":
        return G.cles_chute(GARDE, duree)
    if nom == "etourdi":
        return lambda phase: G.vaciller(HEBETE, phase)
    raise ValueError("geste inconnu : " + nom)


PORTE_BOUCLIER = G.Guerrier(
    nom="porte-bouclier-essai", type="lourd", reglages="ReglagesDuLourd.asset", date="2026-12-11",
    hauteur=1.8, largeur=1.45, epaisseur=1.25, minceur=1.35,
    matiere_du_corps="OsPale", ton_du_corps=(0.6, 0.62, 0.64, 1.0),
    matiere_de_l_arme="Fer", ton_de_l_arme=(0.16, 0.17, 0.2, 1.0),
    pieces=[
        # Le bouclier, au poing gauche au repos (le bras en T), sa face devant lui (-Y), et son umbo.
        ("cylindre_y", "LeftHand", (0.7, -0.07, 1.44), (0.26, 0.03, 0.31)),
        ("sphere", "LeftHand", (0.7, -0.11, 1.44), (0.06, 0.04, 0.06)),
        # La hache courte, au poing droit : le manche traverse le poing, la tête au bout, devant lui (-Y).
        ("cylindre_y", "RightHand", (-0.75, -0.17, 1.44), (0.02, 0.26, 0.02)),
        ("boite", "RightHand", (-0.75, -0.4, 1.49), (0.015, 0.05, 0.1)),
    ],
    axe_droit=(0.0, -1.0, 0.0), axe_gauche=(0.0, -1.0, 0.0),
    gestes=gestes,
)

if __name__ == "__main__":
    G.fabriquer(PORTE_BOUCLIER, __file__)
