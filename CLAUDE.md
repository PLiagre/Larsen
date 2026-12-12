# CLAUDE.md

Les règles du dépôt sont dans AGENTS.md, importé ici pour être chargé d'office :

@AGENTS.md

Chaque zone a ses règles et ses pièges, chargés quand on y travaille :
`atelier/CLAUDE.md`, `unity/CLAUDE.md`.

## Où en est le dépôt

Le dépôt porte la vision, la feuille de route, la chaîne de Forge copiée
puis adaptée, et le jeu entier en ébauche : le combat, le butin, la run, deux
lieux et leurs boss, trois armes, en formes simples et en sons de synthèse.
La chaîne mène maintenant la finition d'une tranche, sans rien ajouter au
jeu, et d'abord le premier combat de la première salle : [CAP.md](CAP.md),
sections « Le premier combat d'abord », « Rien de neuf avant la tranche
tenue » et « La finition ». Ce qui est posé sur le VPS et sur le PC, et ce qui reste au
propriétaire, est dans sa section « La mise en place ».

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

Unity, sur le PC seulement, une instance par dossier de projet (les pièges
sont dans `unity/CLAUDE.md`) :

```powershell
# les tests EditMode ; on lit testcasecount dans le XML
& $unity -batchmode -projectPath unity -runTests -testPlatform EditMode -assemblyNames "Larsen.Tests" -testResults $xml -logFile $journal
# le plan fixe de la scène, puis les photos d'un groupe de scénarios
& $unity -batchmode -projectPath unity -executeMethod Larsen.Capture.Photographier -larsenCaptures $dossier -larsenScenario exemple -logFile $journal
```

`$unity` est `C:\Program Files\Unity\Hub\Editor\<version>\Editor\Unity.exe`,
la version étant celle de `unity/ProjectSettings/ProjectVersion.txt` ;
`$xml`, `$dossier` et `$journal` sont des chemins absolus.

## Jouer

```powershell
# le build d'un worktree : le construire, puis le lancer
& $unity -batchmode -quit -projectPath unity -executeMethod Larsen.Build.Construire -larsenSortie D:\Larsen\builds\<nom> -logFile $journal
D:\Larsen\builds\<nom>\Larsen.exe
```

Le build figé d'une étape est construit par le PC (`build-nuit.yml`) dans
`D:\Larsen\builds\palier-<n>`, avec son `Jouer.cmd`.

## La chaîne

```bash
python3 -m atelier agents            # les rôles, leurs modèles, leurs délais
python3 -m atelier tour --a-sec      # ce que le pilote ferait, sans rien faire
python3 -m atelier studio --a-sec    # ce que la chaîne secondaire d'assets (Neon) ferait
python3 -m atelier studio-veille     # vérifie Antigravity CLI, Blender, LFS, Meshy et outils audio
python3 -m outils.assets.verifier --racine .  # contrôle provenance, droits et livrables d'assets
```
