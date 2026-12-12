"""La veilleuse d'essai : la vivante de la halte, droite et immobile près de son feu, les mains jointes devant elle, en
longue robe rouille, sans arme.

    blender -b --factory-startup --python recette.py [-- <dossier de sortie>]

Tout ce qui est commun aux personnages d'essai est dans `../guerriers_essai.py` : le squelette, les volumes, les gestes
communs, le calage, la provenance et l'export. Cette recette donne ses proportions, sa robe, ses tons et sa pose.

Elle n'est pas un ennemi : elle ne lit ni type ni réglages d'ennemi, et n'a qu'un geste, le repos, qui boucle sur la
respiration. Sa durée est le chiffre de départ du repos (`guerriers_essai.DUREES_DE_DEPART`), arrondi à l'image. Sans
marche ni annonce, son calage ne dit ni cycle ni coup. Un corps de Meshy la remplacera.
"""

import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

import guerriers_essai as G  # noqa: E402

# La garde, aux mesures du témoin : face à -Y, sa droite en -X. Bassin, torse et tête droits ; les mains jointes devant
# le ventre, dans le repère du torse, les coudes un peu écartés vers l'arrière ; les pieds côte à côte sous les hanches.
# Le bassin est à peine descendu : les genoux, sous la robe, restent un peu pliés, et la respiration ne tend jamais la
# jambe au point d'en soulever la cheville.
GARDE = {
    "dz": -0.02, "bassin": (0.0, 0.0, 0.0), "torse": (0.0, 0.0, 0.0), "tete": (0.0, 0.0, 0.0),
    "md": (-0.07, -0.2, 1.12), "armeD": None, "cd": (-0.5, 0.35, -0.8),
    "mg": (0.07, -0.2, 1.12), "armeG": None, "cg": (0.5, 0.35, -0.8),
    "pg": (0.1, 0.0, 0.09), "pd": (-0.1, 0.0, 0.09), "pieds": (0.0, 0.0, 0.0), "pivot": 0.0,
}

# Le souffle d'un repos de veilleuse : plus doux que celui d'un guerrier, mais assez ample pour qu'un os tourne de plus
# de 0,16° d'une image à la suivante (voir `guerriers_essai.respirer`).
AMPLEUR_DU_SOUFFLE = 0.8


def gestes(nom, duree, coup):
    if nom == "repos":
        return lambda phase: G.respirer(GARDE, phase, AMPLEUR_DU_SOUFFLE)
    raise ValueError("geste inconnu : " + nom)


def durees(veilleuse):
    """Les durées de son seul geste, arrondies à l'image ; ni cycle de marche ni coup d'annonce."""
    repos = G.images_de(G.DUREES_DE_DEPART["repos"]) / G.IMAGES_PAR_SECONDE
    return {"repos": repos}, None, None


VEILLEUSE = G.Guerrier(
    nom="veilleuse-essai", date="2026-12-12",
    hauteur=1.75, largeur=0.78, epaisseur=0.78, minceur=0.6,
    # La peau (ocre pâle et chaud : mains, bras, cou, tête) et la robe (rouille sombre, comme une braise qui couve) : ni
    # l'un ni l'autre n'est vert, la couleur du danger.
    matiere_du_corps="Peau", ton_du_corps=(0.62, 0.4, 0.25, 1.0),
    matiere_de_l_arme="Robe", ton_de_l_arme=(0.22, 0.045, 0.02, 1.0),
    # La robe, du cou-de-pied aux épaules : une jupe évasée en deux marches, pesée au bassin, un corsage en deux marches,
    # pesé à l'échine ; les bras, le cou et la tête restent nus.
    pieces=[
        ("cylindre", "Hips", (0.0, 0.0, 0.3), (0.25, 0.22, 0.25)),
        ("cylindre", "Hips", (0.0, 0.0, 0.8), (0.2, 0.16, 0.25)),
        ("cylindre", "Spine", (0.0, 0.0, 1.17), (0.14, 0.1, 0.12)),
        ("cylindre", "Spine1", (0.0, 0.0, 1.38), (0.145, 0.1, 0.09)),
    ],
    axe_droit=None, axe_gauche=None,
    gestes=gestes,
    noms_des_gestes=["repos"], gestes_qui_bouclent={"repos"}, durees_des_gestes=durees,
)

if __name__ == "__main__":
    G.fabriquer(VEILLEUSE, __file__)
