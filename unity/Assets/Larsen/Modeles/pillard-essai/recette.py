"""Le pillard d'essai : le guerrier mort de contact, maigre et courbé, une lame courte au poing droit.

    blender -b --factory-startup --python recette.py [-- <dossier de sortie>]

Tout ce qui est commun aux guerriers d'essai est dans `../guerriers_essai.py` : le squelette, les volumes, les gestes
communs, le calage, la provenance et l'export. Cette recette donne ses proportions, son arme, son ton et ses poses clés.

Ses durées viennent des réglages livrés (`guerriers_essai.durees_du_type`) : `Ennemis/ReglagesDeLEnnemi.asset` (type
contact) dit une annonce de 2 temps et une approche de 3,5 m/s ; au tempo de 120 du morceau du lieu
(`Musique/ReglagesDuTemps.asset`), l'annonce dure 1 s (60 images), et son coup touche à sa fin, la frappe ; un cycle de
marche dure 1 s pour 3,5 m. L'étourdi boucle sur un temps de vacillement (`Corps/Resources/ReglagesDesCorps.asset`),
0,5 s. Ce sont des chiffres de départ.
"""

import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

import guerriers_essai as G  # noqa: E402

# Les poses, aux mesures du témoin : face à -Y, sa droite en -X ; les places des mains dans le repère du torse.
GARDE = {
    "dz": -0.14, "bassin": (18.0, 0.0, -6.0), "torse": (36.0, 0.0, 4.0), "tete": (-42.0, 0.0, 0.0),
    "md": (-0.3, -0.32, 1.1), "armeD": (-0.15, -0.8, 0.35), "cd": (-0.4, 0.6, -0.7),
    "mg": (0.28, -0.2, 1.05), "armeG": None, "cg": (0.4, 0.6, -0.7),
    "pg": (0.15, -0.1, 0.09), "pd": (-0.15, 0.12, 0.09), "pieds": (0.0, 0.0, -6.0), "pivot": 0.0,
}
# La lame levée par-dessus l'épaule droite, pointée en arrière : elle est derrière lui.
LEVEE = G.pose(GARDE, dz=-0.08, bassin=(8.0, 0.0, -20.0), torse=(14.0, 0.0, -30.0), tete=(-20.0, 0.0, 25.0),
               md=(-0.3, 0.15, 1.88), armeD=(-0.2, 0.95, 0.2), cd=(-0.6, 0.3, 0.4), mg=(0.3, -0.25, 1.15))
# La lame abattue devant lui, pointée en avant et vers le bas : l'instant où elle touche.
FRAPPE = G.pose(GARDE, dz=-0.18, bassin=(24.0, 0.0, 10.0), torse=(28.0, 0.0, 12.0), tete=(-38.0, 0.0, -10.0),
                md=(-0.12, -0.5, 1.2), armeD=(0.1, -0.93, 0.38), cd=(-0.6, 0.2, -0.7), mg=(0.3, 0.1, 1.05),
                pg=(0.18, -0.25, 0.09), pd=(-0.15, 0.2, 0.09), pieds=(0.0, 0.0, 10.0))
# Hébété, la lame pendante.
HEBETE = G.pose(GARDE, torse=(30.0, 0.0, 0.0), tete=(-10.0, 0.0, 0.0), md=(-0.25, -0.05, 0.9),
                armeD=(-0.1, -0.3, -0.95), mg=(0.25, 0.0, 0.9))


def gestes(nom, duree, coup):
    if nom == "repos":
        return lambda phase: G.respirer(GARDE, phase)
    if nom == "marche":
        return lambda phase: G.marcher(GARDE, phase)
    if nom == "annonce":
        return G.cles_frappe(GARDE, LEVEE, FRAPPE, duree, coup)
    if nom == "coup-recu":
        return G.cles_coup_recu(GARDE, duree)
    if nom == "projection":
        return G.cles_projection(GARDE, duree)
    if nom == "chute":
        return G.cles_chute(GARDE, duree)
    if nom == "etourdi":
        return lambda phase: G.vaciller(HEBETE, phase)
    raise ValueError("geste inconnu : " + nom)


PILLARD = G.Guerrier(
    nom="pillard-essai", type="contact", reglages="ReglagesDeLEnnemi.asset", date="2026-12-11",
    hauteur=2.0, largeur=0.85, epaisseur=0.85, minceur=0.7,
    matiere_du_corps="OsPale", ton_du_corps=(0.6, 0.62, 0.64, 1.0),
    matiere_de_l_arme="Fer", ton_de_l_arme=(0.16, 0.17, 0.2, 1.0),
    # La lame courte, dans la main droite au repos : la poignée traverse le poing, la lame pointe devant lui (-Y).
    pieces=[
        ("cylindre_y", "RightHand", (-0.75, 0.0, 1.44), (0.02, 0.07, 0.02)),
        ("boite", "RightHand", (-0.75, -0.09, 1.44), (0.02, 0.015, 0.08)),
        ("boite", "RightHand", (-0.75, -0.33, 1.44), (0.01, 0.23, 0.035)),
    ],
    axe_droit=(0.0, -1.0, 0.0), axe_gauche=None,
    gestes=gestes,
)

if __name__ == "__main__":
    G.fabriquer(PILLARD, __file__)
