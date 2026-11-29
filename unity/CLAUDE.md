# unity — le projet du jeu

Un seul projet Unity, en version `ProjectSettings/ProjectVersion.txt`. Unity
ne tourne que sur le PC.

| chemin | assembly | quoi |
|---|---|---|
| `Assets/Larsen/` | `Larsen` | le jeu : héros, ennemis, arène, écrans |
| `Assets/Larsen/Editor/` | `Larsen.Editeur` | les outils que la chaîne appelle : la capture, le build |
| `Assets/Larsen/Editor/Captures/` | `Larsen.Editeur` | les scénarios de capture, un fichier par chose montrée |
| `Assets/Larsen/Tests/` | `Larsen.Tests` | les tests EditMode, joués par le passage d'un lot |
| `Assets/Larsen/Scenes/Arene.unity` | | la première scène du build : celle que la capture et le joueur ouvrent |
| `Assets/Larsen/Rendu/` | | le pipeline de rendu universel et les matières |
| `Assets/Vendor/` | | les packs achetés : hors de git, reliés par jonction |

## Les règles de la zone

- **Tout code du jeu vit dans une assembly nommée**, jamais dans
  `Assembly-CSharp` : une assembly de tests ne peut pas la référencer. Un
  nouveau dossier de code prend sa définition d'assembly, ou entre dans
  `Larsen`.
- **Les entrées passent par le paquet Input System** : l'ancien gestionnaire
  est coupé (`activeInputHandler: 1`), et `Input.GetKey` lève une exception.
- **Un chiffre de réglage vit dans une donnée** (un `ScriptableObject` ou un
  fichier lu), jamais dans le code du jeu.
- **Un écran se prouve par une capture regardée à l'œil** ; une sensation
  se juge manette en main, sur un build.
- **Les packs achetés restent hors de git** : `Assets/Vendor/` est ignoré.
  Sur le PC, la chaîne le relie par jonction vers
  `D:\Larsen\unity\Assets\Vendor`.
- **Les noms que la chaîne appelle ne se renomment pas d'un seul côté** :
  `Larsen.Capture.Photographier`, `Larsen.Build.Construire`, leurs arguments
  `-larsen…`, l'assembly `Larsen.Tests`, `Larsen.exe`.
  `atelier/tests/test_projet_unity.py` les garde.

## Lancer Unity sans écran

`$unity` est `C:\Program Files\Unity\Hub\Editor\<version>\Editor\Unity.exe`.

```powershell
# les tests EditMode ; on lit testcasecount dans le XML
& $unity -batchmode -projectPath D:\Larsen\unity -runTests -testPlatform EditMode -assemblyNames "Larsen.Tests" -testResults $xml -logFile $journal
# le plan fixe, puis les photos d'un groupe de scénarios
& $unity -batchmode -projectPath D:\Larsen\unity -executeMethod Larsen.Capture.Photographier -larsenCaptures $dossier -larsenScenario exemple -logFile $journal
# le joueur Windows
& $unity -batchmode -quit -projectPath D:\Larsen\unity -executeMethod Larsen.Build.Construire -larsenSortie D:\Larsen\builds\<nom> -logFile $journal
```

- **Une seule instance à la fois sur un dossier de projet.** Deux worktrees
  ont chacun leur projet et leur `Library` : deux Unity y tournent ensemble.
- **Unity peut pendre après avoir fini.** Le lancer par
  `Start-Process -PassThru`, attendre avec une borne (`WaitForExit(ms)`), le
  tuer au-delà, et lire le résultat dans le XML ou le journal, pas dans le
  code de sortie.
- **`-assemblyNames` se sépare par « ; »**, entre guillemets sous
  PowerShell. Avec une virgule, Unity joue 0 cas et sort 0 : toujours lire
  `testcasecount` dans le XML.
- **Les chemins relatifs ne partent pas du même dossier** : `-testResults`
  et `-larsenCaptures` se résolvent depuis le projet, `-logFile` depuis le
  dossier courant. Donner des chemins absolus.
- **La capture se lance sans `-quit` ni `-nographics`** : elle entre en
  Play, une caméra doit rendre, et c'est elle qui ferme l'éditeur.
- **Unity vide `unity/Temp` à chaque démarrage** : copier un journal hors du
  projet avant de lancer la session suivante.
- **« No valid Unity Editor license »** : c'est un geste du propriétaire
  (Unity Hub → Licences) ; ne jamais se connecter à sa place.

## Les captures

- **Un scénario s'écrit sur le modèle de
  `Editor/Captures/ScenarioExemple.cs`** :
  `[ScenarioDeCapture("<groupe>", "<nom>")] static IEnumerator X(Camera camera)`.
  Le groupe dit ce qu'il montre, jamais un numéro de lot. Un scénario mal
  formé fait échouer `Larsen.Tests` avant d'arriver à la capture.
- **La capture écrit** `<scène>.png` (le plan fixe), puis
  `<scène>--<nom>.png` par scénario, avec `.ecart.txt` : la part des pixels
  changés depuis le plan fixe. Une photo identique au plan fixe ne prouve
  rien.
- **Un scénario a 60 s.** Un échec se lit au journal : « CAPTURE : le
  scénario … a échoué ».
- **Ce qu'un scénario pose reste dans la scène** pour sa photo et pour les
  scénarios suivants du groupe, joués dans l'ordre de leur nom.
- **Une photo se prend trois images après la fin du scénario** : le premier
  rendu d'une caméra hors de l'écran peut prêter à une matière la couleur
  d'une autre.
- **Un écran d'interface se photographie s'il est une toile (`Canvas`)
  posée par-dessus l'écran** : la capture la confie à la caméra le temps de
  la photo. Un écran fait autrement (UI Toolkit) n'apparaît pas sur la
  photo : il lui faut alors sa propre prise de vue dans le scénario.
- **Le jeu n'a pas de fenêtre pendant une capture** : ce qui lit la taille
  de l'écran lit celle de la photo, 1600 × 900.
