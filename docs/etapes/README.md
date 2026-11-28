# Les étapes préparées

Les lots de l'étape en cours vivent sur GitHub, dans son jalon : ils y font
foi. Ce dossier porte les lots de l'étape **suivante**, écrits d'avance, pour
qu'elle parte dès que l'étape en cours est jouée et dite tenue.

Un fichier `etape-<n>.json` a la forme d'une proposition de palier
(`atelier/consignes.py`, `schema_palier`) : un titre, un but, et des fiches
avec, pour chacune, ce que je joue de plus, ce que je vois à la démo, la
règle du jeu, les preuves, la piste, la machine, qui la mène, et les rangs
des fiches qu'elle attend (`apres`).

Quand une étape n'a plus de lot ouvert, le CTO pose sa note de démo, puis
propose l'étape suivante sur son issue : il part du fichier préparé et le
corrige de ce que le code est devenu. Elle s'ouvre sur le « oui » du
propriétaire, qui a joué manette en main. Un fichier se retire quand son
étape est ouverte.

| fichier | étape | lots | ce qui part ensemble |
|---|---|---|---|
| [etape-1.json](etape-1.json) | 1 — une salle qui se joue | 5 | sur le PC, les trois ennemis (1) à côté de la spéciale et de l'ultime (2) ; sur le VPS, la salle en données (3) ; puis les vagues (4), puis la mort et la relance (5) |

Ces fichiers se changent en mode direct : `atelier/tests/test_palier.py`
échoue si l'un d'eux n'a plus la forme d'un palier, ou si une fiche en attend
une qui n'existe pas.
