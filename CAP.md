# CAP — la feuille de route, en jours

Ce que le jeu doit devenir : [docs/VISION.md](docs/VISION.md). Ce fichier dit
dans quel ordre on y va, en combien de jours, et à quoi on reconnaît qu'on y
est. Il se change en mode direct. L'étape en cours vit sur GitHub : son issue
épinglée, où le propriétaire écrit quand il a joué, et son jalon, qui porte
ses lots. Pour la chaîne, une étape se mène comme un palier : son issue
s'appelle « Palier n ».

## Le pari

Le jeu repose sur une hypothèse que personne n'a encore jouée : **un combat
nerveux calé sur le tempo, sans jamais punir le hors-temps, est agréable
manette en main**. Tout le reste (butin, run, boss) n'a de sens que si elle
tient. L'étape 0 ne sert qu'à le savoir, vite et pour presque rien.

## Le rythme

1. **Les étapes se comptent en jours.** Un lot demande deux à quatre heures
   de travail d'agent, plan, CI et relecture compris ; une étape dure son
   plus long enchaînement de lots qui s'attendent, pas la somme de ses lots.
2. **Une étape est tenue quand le propriétaire l'a jouée manette en main et
   le dit.** Dès qu'une étape n'a plus de lot ouvert, le PC en fige un
   build ; le CTO pose sa note de démo et propose la suite, qui s'ouvre
   au tour suivant **sans attendre le propriétaire**. Il joue quand il veut :
   ce qu'il écrit passe devant et fait reproposer la suite. Après deux
   « non tenue » de suite du testeur, le CTO tranche et passe à l'étape
   suivante en y emportant les défauts. La chaîne avance, et le propriétaire
   valide en jouant : avancer n'est pas tenir.
3. **Ce qui se mesure se prouve.** Un écart au temps, une dérive, une durée
   de relance : une commande qui peut échouer. Ce qui se sent ne se prouve
   pas ainsi, et la fiche le dit.
4. **Tout part en parallèle**, sauf ce qui dépend vraiment d'un autre lot.
   Le VPS mène deux lots à la fois, le PC deux lots Unity, chacun dans son
   chantier. Deux lots menés ensemble ne touchent ni la même scène, ni le
   même prefab, ni les mêmes données.
5. **Les retouches senties en jouant se font en mode direct, dans la
   journée** : une durée, une force, une fenêtre. Un système complet reste un
   lot de la chaîne.
6. **Le propriétaire garde le dernier mot**, et les questions ouvertes de la
   vision restent les siennes.

## Ce qui borne la vitesse

| la borne | ce qu'elle impose |
|---|---|
| **le jugement du propriétaire** | la chaîne ne l'attend pas pour avancer ; une étape n'est tenue que quand il l'a jouée et le dit |
| **l'abonnement** | mesuré sur Forge : un lot prend 35 à 50 % d'une fenêtre de cinq heures, et la semaine porte une vingtaine de lots |
| **le PC** | Unity ne tourne que là, PC allumé ; ses deux runners mènent deux lots ensemble |
| **la musique** | la chaîne n'en génère pas : le propriétaire produit les morceaux et les dépose |
| **le budget** | aucun pour l'instant : le prototype se fait en formes simples et en sons de synthèse ; un achat ou une formule payante se décide quand il est jugé |

## La mise en place

Tout ce qui précédait le premier lot, fait en mode direct. La chaîne mène
l'étape 0 depuis le 29 novembre 2026.

**Fait.** Le dépôt privé ; la chaîne de Forge copiée puis adaptée, avec ses
tests ; `atelier.toml` ; les règles, la vision, cette feuille de route ; le
gabarit d'une fiche ; la CI (`tests.yml`, `security.yml`) ; les workflows du
PC que le pilote appelle (`lot-pc.yml`, `sonde-pc.yml`, `testeur-pc.yml`,
`build-nuit.yml`) et `unity.yml` ; le projet Unity 6 dans `unity/`, avec sa
capture et son build ; l'étape 0 sur GitHub, l'étape 1 préparée.

Sur les machines :

| où | quoi | comment le refaire |
|---|---|---|
| le VPS, compte `hermes` | le pilote tourné vers `~/Larsen` : sa ligne de crontab a remplacé celle de Forge | `atelier/crons/installer.sh`, puis `atelier-boucle jour` |
| le VPS | `dotnet` 10, dans `~/.dotnet`, sans sudo, relié dans `~/.local/bin` | le script `dotnet-install.sh` de Microsoft, `--channel 10.0` |
| le VPS | la chaîne de Forge à l'arrêt, son dépôt intact dans `~/Forge` ; son journal local rangé sous `~/.atelier/journal-forge.jsonl` | pour y revenir : `~/Forge/atelier/crons/installer.sh`, qui reprend la ligne de crontab |
| le PC | deux runners (`pc-larsen`, `pc-larsen-2`), lancés dans la session ouverte par deux tâches planifiées | `pc\Installer_Runners.cmd` |
| le PC | `dotnet` 10 (le SDK 10.0.404, à côté du SDK 8) : un lot `pc` qui touche `coeur/` y joue les tests du cœur | `winget install Microsoft.DotNet.SDK.10`, dans un terminal administrateur |
| le PC | la tâche planifiée du testeur, `LarsenTesteur` | `pc\Installer_Testeur.cmd` |
| le dépôt | la chaîne secondaire d'assets (`studio`, Neon `xhigh`, Blender 5.2, synthèse 48 kHz, `asset-pc.yml`, provenance Steam) | [docs/STUDIO.md](docs/STUDIO.md) |

**Reste.** Rien de cela ne retient un lot.

| quoi | pourquoi | à qui |
|---|---|---|
| la protection de master (`tests` et `gitleaks` exigés) | GitHub la refuse à un dépôt privé sans formule payante : c'est une dépense. Sans elle, le pilote ne fusionne toujours qu'après la CI verte et la relecture, mais rien n'empêche une fusion à la main avant le vert | propriétaire |
| les runners du PC en service | ils tournent sans mot de passe, donc seulement session ouverte : un PC redémarré sans ouvrir la session ne prend aucun lot. Les passer en service demande le mot de passe Windows du compte | propriétaire, s'il le veut |
| l'outil du testeur (`jouer_le_build.ps1`) essayé sur un build de Larsen | il lance le jeu seul, mais n'a encore joué aucun build : il prend l'écran, et ne s'essaie que le propriétaire loin du clavier | mode direct, avec l'accord du propriétaire |
| l'activation unique du Studio sur le VPS et le PC | lancer `bash atelier/crons/installer_studio.sh` puis connecter `agy` (Google AI Pro) sur le VPS, et lancer `pc\Installer_Studio.cmd` (Blender LTS + audio) sur le PC | propriétaire |

## Les étapes

Les jours sont des jours de chaîne, PC allumé. Les lots de l'étape en cours
font foi sur GitHub ; ceux de la suivante sont préparés dans
[docs/etapes/](docs/etapes/).

| étape | titre | fini quand le propriétaire a… | durée visée |
|---|---|---|---|
| 0 | Le temps tient | joué trois minutes dans une arène et senti chaque geste juste : frapper, dasher, parer sur le temps, entendre le morceau monter et retomber | 1 à 2 semaines |
| 1 | Une salle qui se joue | nettoyé une salle à vagues avec trois ennemis et ses cinq actions, puis relancé après une mort en moins de cinq secondes | 1 semaine |
| 2 | Le butin s'entend | entendu le morceau changer en équipant un objet rare, au vol, sur le seuil d'une porte | 1 à 2 semaines |
| 3 | Une run | enchaîné séries, haltes, portes et marchand pendant vingt minutes | 1 à 2 semaines |
| 4 | Le boss | battu un boss dont les phases suivent son morceau | 1 semaine |
| 5 | La tranche | joué le tout habillé, calibré, sur Steam Deck | 1 à 2 semaines |

### Où on en est, au 30 novembre 2026

Le testeur a jugé l'étape 0 non tenue sur le build `palier-1` (issue #24) : le
combat partait pendant qu'il lisait. Le propriétaire a choisi d'avancer sans
attendre d'avoir jugé le combat manette en main. Les corrections, puis toute
l'étape 1, ont été faites **en mode direct**, hors de la chaîne, les 29 et 30
novembre :

| quoi | PR |
|---|---|
| les trois défauts du testeur et les défauts mineurs du palier 1 : l'ennemi attend, l'écran dit le combo et la Vie, le retard du son se règle à la main | [#27](https://github.com/PLiagre/Larsen/pull/27) |
| étape 1 — une salle se décrit en données | [#28](https://github.com/PLiagre/Larsen/pull/28) |
| étape 1 — trois ennemis, trois silhouettes | [#29](https://github.com/PLiagre/Larsen/pull/29) |
| étape 1 — la spéciale et l'ultime | [#30](https://github.com/PLiagre/Larsen/pull/30) |
| étape 1 — les vagues s'enchaînent | [#31](https://github.com/PLiagre/Larsen/pull/31) |
| étape 1 — mourir et relancer en cinq secondes | [#32](https://github.com/PLiagre/Larsen/pull/32) |

Deux builds figés sur le PC, chacun avec son `Jouer.cmd` :
`D:\Larsen\builds\corrections-palier-1` (l'arène corrigée, avant l'étape 1) et
`D:\Larsen\builds\etape-1` (la salle).

**Ce que la chaîne ne refait pas.**

- La correction que le CTO propose sur l'issue #24 (« L'arène attend et
  explique ») est livrée par [#27](https://github.com/PLiagre/Larsen/pull/27). Un « oui » sur cette issue ouvrirait des lots
  déjà faits : le propriétaire y écrit plutôt ce qu'il a joué, et le CTO refait
  sa proposition d'après lui.
- Les cinq fiches de [docs/etapes/etape-1.json](docs/etapes/etape-1.json) sont
  livrées. Elles ne s'ouvrent pas en lots : le fichier reste comme la trace de
  ce qui a été livré, chaque fiche corrigée de ce que le code est devenu.
- La suite à proposer est l'étape 2, dont les fiches ne sont pas préparées.

**Ce qui n'est pas tenu.** Ni l'étape 0 ni l'étape 1 n'est tenue au sens de ce
fichier : personne ne les a jouées manette en main, et aucun build n'a été joué
dans une fenêtre depuis les corrections. Le propriétaire n'a pas encore jugé le
combat ; il n'a jamais essayé la parade. Le pari reste ouvert, et c'est lui qui
le tranche en jouant `builds\etape-1`.

### L'étape 0 — le temps tient

Six lots. Le cœur (l'horloge du morceau) et la découpe d'un morceau généré
se font sur le VPS ; le héros, le geste sur le temps, l'ennemi et les
couches, sur le PC. Elle se joue sur des sons de synthèse et des formes
simples : rien ne s'achète avant qu'elle soit jugée.

Si elle n'est pas tenue, on ne passe pas à l'étape 1 : on corrige, ou on
revoit le pari avec le propriétaire.

### L'étape 1 — une salle qui se joue

Cinq fiches, faites en mode direct. Le joueur lit les commandes sans être
frappé, lance la salle en entrant dans un cercle au sol, affronte trois vagues
qui mêlent l'ennemi de contact, le tireur et le lourd, avec ses cinq actions
(frapper, dasher, parer, la spéciale, l'ultime), et la porte s'ouvre quand le
dernier tombe. Tombé, un écran de mort lui dit ce qui l'a frappé et son
meilleur combo ; un geste relance la salle sur place, sans chargement. Ses
règles sont dans [docs/REGLES.md](docs/REGLES.md), sections « Les salles »,
« Les ennemis », « Le héros » et « La mort et la relance », chacune avec ce que
le propriétaire essaie manette en main.

### Après la tranche

Ce que la vision décide et que la tranche laisse de côté revient par ses
propres étapes, dans un ordre à fixer avec le propriétaire quand la tranche
est jouée : l'arbre de run, l'objet gardé et le répertoire, l'arbre
permanent et les défis, le hub vivant et les dialogues, les armes 2 à 4, les
contraintes de difficulté, les autres biomes.
