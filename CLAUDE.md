# CLAUDE.md

Les règles du dépôt sont dans AGENTS.md, importé ici pour être chargé d'office :

@AGENTS.md

La chaîne a ses propres règles et ses pièges, chargés quand on y travaille :
`atelier/CLAUDE.md`.

## Où en est le dépôt

Le dépôt vient d'être créé. Il porte la vision, la feuille de route, et la
chaîne de Forge copiée puis adaptée. Il n'y a encore ni projet Unity, ni
code du jeu, et la chaîne n'est pas branchée : ce qui reste à faire avant le
premier lot est dans [CAP.md](CAP.md), section « La mise en place ».

## Tester

`python3` sur le VPS, `py` sur le PC. Sur le PC, toujours `PYTHONUTF8=1`,
`--basetemp=<un dossier à soi, hors du dépôt>` et `-p no:cacheprovider`.

```bash
# la chaîne : un GitHub en mémoire et des agents dictés, aucun quota dépensé
python3 -m pytest atelier/tests -q
# les tests de ce qu'on touche : un fichier, un nom
python3 -m pytest atelier/tests/test_lots.py -q -k depend
```

La CI (`tests.yml`) joue trois travaux : `atelier`, `outils` (tout test
Python hors de l'atelier) et `coeur` (`dotnet test` sur chaque solution de
`coeur/`, s'il y en a). Unity n'y tourne pas : ses tests EditMode sont joués
sur le PC par le passage d'un lot.

## La chaîne

```bash
python3 -m atelier agents          # les rôles, leurs modèles, leurs délais
python3 -m atelier tour --a-sec    # ce que le pilote ferait, sans rien faire
```
