# Les étapes préparées

Les lots de l'étape en cours vivent sur GitHub, dans son jalon : ils y font
foi. Ce dossier porte les lots de l'étape **suivante**, écrits d'avance, pour
qu'elle parte dès que l'étape en cours n'a plus de lot ouvert.

Un fichier `etape-<n>.json` a la forme d'une proposition de palier
(`atelier/consignes.py`, `schema_palier`) : un titre, un but, et des fiches
avec, pour chacune, ce que je joue de plus, ce que je vois à la démo, la
règle du jeu, les preuves, la piste, la machine, qui la mène, et les rangs
des fiches qu'elle attend (`apres`).

Quand une étape n'a plus de lot ouvert, le CTO pose sa note de démo, puis
propose l'étape suivante sur son issue : il part du fichier préparé et le
corrige de ce que le code est devenu. Elle s'ouvre au tour suivant, sans
attendre le propriétaire ; ce qu'il écrit sur l'issue la fait reproposer, et
son « oui » l'ouvre tout de suite. Un fichier se retire quand son étape est
ouverte.

| fichier | étape | lots | ce qui part ensemble |
|---|---|---|---|
| [etape-1.json](etape-1.json) | 1 — une salle qui se joue | 5, **tous livrés en mode direct** ([#28](https://github.com/PLiagre/Larsen/pull/28) à [#32](https://github.com/PLiagre/Larsen/pull/32)) | rien : aucune de ses fiches ne s'ouvre en lot |

**Une étape livrée garde son fichier** tant que la suivante n'est pas
préparée : il faut toujours un fichier ici, et le sien est la trace de ce qui
a été livré, chaque fiche corrigée de ce que le code est devenu. Sa `note` dit
alors qu'elle est faite. Le CTO ne la propose pas : il propose l'étape
d'après, dans l'ordre de [CAP.md](../../CAP.md).

Ces fichiers se changent en mode direct : `atelier/tests/test_palier.py`
échoue si l'un d'eux n'a plus la forme d'un palier, ou si une fiche en attend
une qui n'existe pas.
