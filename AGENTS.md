# AGENTS.md — les règles, en une page

Les Refusés (nom de travail du jeu ; le dépôt, le code et les builds
gardent « Larsen ») est un action roguelite nerveux de dark fantasy
nordique, vu de trois quarts : un combat fluide et intense, une direction
artistique à contours, des builds qui changent la façon de jouer, sur une
musique qui pousse sans être le sujet
([docs/VISION.md](docs/VISION.md)). Le jeu ne grossit plus : on finit une
tranche avant d'y ajouter quoi que ce soit. On avance par **étapes comptées en
jours, jugées manette en main** par le propriétaire. La chaîne ne
l'attend pas pour avancer : la suite s'ouvre seule, et ce qu'il écrit passe
devant ([CAP.md](CAP.md)). Tout s'écrit en **français
clair**.

## 1. La chaîne — elle fait le travail d'une étape

Six rôles : cinq répartis par niveau de jugement sur le code, et un testeur
qui joue le build sans jamais le voir. Celui qui conçoit un lot le
construit. Le détail : [docs/WORKFLOW.md](docs/WORKFLOW.md).

| rôle | modèle | il fait | il ne fait jamais |
|---|---|---|---|
| **le CTO** | Fable | quand une étape n'a plus de lot ouvert, écrit sa note de démo et propose la suite ; quand le propriétaire a écrit, la refait d'après ce qu'il a dit ; pendant l'étape, tranche les questions, débloque ou redécoupe un lot, relit après le relecteur ce qui touche le cœur du jeu | coder ; trancher une question ouverte de la vision |
| **le chef de lot** | Opus | conçoit, écrit le plan dans la PR, code le difficile, confie le reste, tient la PR jusqu'à la fusion | relire son propre lot |
| **le développeur** | Sonnet | les tâches bornées que le chef lui confie, dans la session du chef ; mène seul les lots simples (données, écran courant) | décider d'une règle du jeu |
| **le relecteur** | Opus, autre session, lecture seule | lit la fiche et le diff, rejoue des tests, rend un verdict | écrire |
| **le lecteur** | Haiku | résume un journal de CI, écrit le journal du matin | juger : ni verdict, ni tri d'un blocage |
| **le testeur** | Opus, sur le PC, par l'écran seul | joue geste par geste les écrans qui se jouent sans réflexes (menus, butin, haltes, réglages), vérifie qu'ils fonctionnent et tiennent leur promesse, et rend un récit prouvé par ses photos | juger un combat, le son ou les sensations ; lire le code ; ouvrir une étape ; demander du texte à l'écran pour une règle que le joueur découvre en jouant |

- **Un lot = une issue = une session = une PR.** La session du chef est
  reprise à chaque étape et à chaque correction, jamais relancée à froid.
- **Les agents éditent des fichiers ou rendent un texte.** Commit, poussée,
  PR, commentaire, étiquette et fusion appartiennent au pilote
  (`python3 -m atelier tour`, sur le VPS).
- **Un lot ne touche jamais** `atelier/`, `.github/`, `atelier.toml`,
  `AGENTS.md`, `CLAUDE.md`, `CAP.md`, `SUIVI.md`, `docs/suivi/` : le pilote retire ces changements.
- **Les lots partent ensemble** : deux sur le VPS, deux sur le PC, tout ce
  qui est prêt. Un lot n'attend que ce dont il dépend vraiment ; ce qui
  touche les mêmes fichiers va dans le même lot.
- **Aucune question n'attend le propriétaire pendant une étape.** Le CTO
  prend le choix réversible, le note dans « à revoir à la démo », et le lot
  continue. Seuls l'irréversible, l'argent et les droits lui arrivent tout de
  suite : une dépense, une licence, un morceau à produire.
- **Une étape est tenue quand le propriétaire l'a jouée manette en main et
  le dit.** Les sensations d'un combat et le son ne se jugent qu'en jouant.
  Ce qui se mesure (un écart au temps, une dérive, une durée) est prouvé par
  une commande qui peut échouer ; le testeur informe sur les écrans.
- **La chaîne n'attend pas le propriétaire entre deux étapes.** La suite que
  le CTO propose s'ouvre au tour suivant, que le testeur ait joué ou non ;
  ce que le propriétaire écrit sur l'issue de l'étape la fait reproposer, et
  son « oui » l'ouvre tout de suite. Après deux « non tenue » de suite, le
  CTO tranche : l'étape suivante part, avec les défauts qui restent. Le
  premier combat seul ne se quitte que sur le « oui » du propriétaire
  ([CAP.md](CAP.md), « Le premier combat d'abord »).
- **Ce que le propriétaire écrit sur une issue suit le lot** : le chef et le
  relecteur le reçoivent comme une consigne, avec ses raisons.
- Les rôles, leurs modèles et leurs délais : `python3 -m atelier agents`.
  Changer un rôle de modèle, c'est changer une ligne de
  [`atelier.toml`](atelier.toml).
- **La chaîne secondaire (Studio)** crée les assets de la tranche (modèles
  3D, animations, sons du combat ; pas la musique, que le propriétaire
  produit) en parallèle du code, dirigée par **Gemini 4 Neon**
  (`antigravity/gemini-4-neon@xhigh`) sur issues `asset` et PR `asset/...`,
  importés automatiquement dans Unity (`CatalogueDesAssetsStudio.asset`) et
  validés par le **CTO (Fable)** sur les aperçus et captures en jeu avant
  fusion ([docs/STUDIO.md](docs/STUDIO.md)).

## 2. Le mode direct — réparer, retoucher, changer la chaîne

Quand le propriétaire ouvre un agent dans `D:\Larsen` (PC) ou `~/Larsen`
(VPS) pour réparer, pour retoucher ce qu'il vient de sentir en jouant, ou
pour changer la chaîne, l'agent modifie directement, et la PR entre dans la
journée :

1. une branche `direct/<sujet>` partie de `origin/master`, dans un worktree
   (`git worktree add .atelier/direct/<sujet> -b direct/<sujet> origin/master`) :
   la copie principale reste sur master, c'est de là que tourne le pilote ;
2. une PR, puis `gh pr merge --auto --squash` : elle entre seule sur CI verte ;
3. avant de commencer, il regarde les lots en cours
   (`gh pr list --search "head:lot/"`) et prévient si l'un touche les mêmes
   fichiers.

Un système complet du jeu passe par la chaîne ; une retouche qui tient en
une PR se fait en mode direct : un réglage de sensation (une durée, une
force, une fenêtre) en est le cas type. Seul le mode direct touche
`atelier/`, `.github/`, `atelier.toml`, `AGENTS.md`, `CLAUDE.md`, `CAP.md`,
`SUIVI.md` et `docs/suivi/`.

## 3. Les principes du jeu, non négociables

Leur raison est dans [docs/VISION.md](docs/VISION.md) ; leur état dans le
code, dans [docs/REGLES.md](docs/REGLES.md).

1. **Le temps se lit sur l'horloge audio**, jamais sur les images ni sur
   l'horloge du système.
2. **Le tempo récompense et ne punit jamais.** Un geste hors du temps part
   quand même, sans malus.
3. **Une action part quand le bouton est pressé** : le jeu reste nerveux.
4. **Les stats ne font pas le travail.** Aucun bonus chiffré n'est sans
   plafond ; un joueur excellent gagne avec peu.
5. **Un chiffre de réglage vit dans une donnée**, pas dans le code.
6. **Le combat reste lisible.** La couleur du danger ne sert qu'aux attaques
   ennemies ; les effets du joueur ne masquent jamais une attaque.
7. **Tout signal du temps existe aussi sans le son.**
8. **Une capacité n'existe que si sa preuve peut échouer.** Prouver le rouge
   d'abord ; un échantillon vide échoue. Un changement de règle met à jour
   les tests qu'il touche, dans la même PR, en disant pourquoi. Une
   sensation ne se prouve pas par une commande : la fiche dit ce que le
   propriétaire essaie manette en main.
9. **Une identité originale.** Rien ne se reprend d'un autre jeu : ni
   personnage, ni emblème, ni morceau, ni niveau.

## 4. Les règles payées par un vrai défaut

Héritées de Forge, où chacune a coûté un défaut.

- `py` sur Windows, `python3` sur Linux, jamais `python` nu.
- Un contrôle **dérive** sa référence des données ; `-1` veut dire « non
  calculé », `0` est une mesure. Une absence de donnée se **déclare**.
- **Jouer les tests de ce qu'on touche avant de rendre la main**, jamais la
  suite entière sur le VPS (deux processeurs).
- **Regarder les captures et jouer le build soi-même** : des suites vertes
  ont laissé passer des défauts visibles à l'œil.
- **Un commentaire dit ce que le code fait et la contrainte qu'il respecte**,
  jamais une date, un numéro de lot, une décision ou un auteur.
- Sous `bash -e` (la CI), un code de retour se lit par `cmd || code=$?`.
- **Les packs achetés restent hors de git** : `**/Assets/Vendor/` est ignoré,
  et la chaîne relie ce dossier dans chaque chantier du PC.
- Jamais de force-push sur master ; jamais de secret affiché ni committé.

## 5. Où vit quoi

| chemin | quoi |
|---|---|
| `docs/` | la vision, les règles du jeu, le workflow, le studio d'assets, les étapes préparées |
| `atelier/` | la chaîne : le pilote, les rôles, le studio, le journal ; `crons/` pour le VPS ([atelier/CLAUDE.md](atelier/CLAUDE.md)) |
| `pc/` | les lanceurs Windows de la chaîne et du studio |
| `coeur/` | les règles du jeu en C# sans Unity : l'horloge, le jugement du temps. Posé par le premier lot |
| `unity/` | le projet Unity : le jeu, ses tests EditMode, et les outils d'éditeur que la chaîne appelle, la capture et le build ([unity/CLAUDE.md](unity/CLAUDE.md)) |
| `outils/` | les outils en Python : découpe musicale et pipeline d'assets (`outils/assets/`) |
| `assets/` | les recettes, le catalogue et la provenance Steam de la chaîne secondaire d'assets |

Les commandes pour tester : [CLAUDE.md](CLAUDE.md).
