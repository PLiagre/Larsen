# CAP — la feuille de route, en jours

Ce que le jeu doit devenir : [docs/VISION.md](docs/VISION.md). Ce fichier dit
dans quel ordre on y va, en combien de jours, et à quoi on reconnaît qu'on y
est. Il se change en mode direct. L'étape en cours vit sur GitHub : son issue
épinglée, où le propriétaire écrit quand il a joué, et son jalon, qui porte
ses lots. Pour la chaîne, une étape se mène comme un palier : son issue
s'appelle « Palier n ».

## Le cap

Le premier pari est tenu : le propriétaire a joué le jeu entier le 4 décembre
2026 et dit que c'est ce qu'il veut. **On arrête de faire grossir le jeu.**
Le nouveau pari : **une tranche du jeu (un lieu, un boss, une arme) peut
atteindre la finition d'un jeu vendu**, en commençant par le combat, ses
animations et sa musique. La sensation de référence est Hades.

Le centre du jeu a bougé en même temps : le gameplay nerveux et fluide,
l'intensité des combats, la direction artistique, la progression et les
builds. La musique sert le combat et l'ambiance ; elle n'est plus le sujet.

## Rien de neuf avant la tranche tenue

Jusqu'à ce que le propriétaire dise la tranche tenue, **aucun palier n'ajoute
un système, un lieu, une arme, un ennemi ou un objet**. Un lot remplace,
règle, habille ou retire ; il n'étend pas. Si une fiche ne peut s'écrire
qu'en ajoutant quelque chose au jeu, elle sort de l'étape et rejoint « Après
la tranche ».

Trois changements de règle sont voulus par la vision et entrent dans la
finition, chacun avec ses tests mis à jour dans la même PR :

- le butin n'ouvre plus de couche de musique : l'intensité du combat seule
  les pilote ;
- le signal du temps n'apparaît qu'à la réussite : l'anneau permanent sort
  de l'écran, un réglage peut l'afficher ;
- le dash et la parade coupent n'importe quelle animation d'attaque.

## La barre

Une étape de finition se juge deux fois.

**Ce qui se mesure se prouve**, par une commande qui peut échouer :

- une action part dans l'image où le bouton est pressé ;
- le dash et la parade coupent une attaque dans l'image où ils sont pressés ;
- deux animations s'enchaînent sans saut de pose ;
- la cadence d'images tient en plein combat, à un seuil que la première
  étape fixe dans une donnée ;
- la musique ne dérive pas, et une couche entre et sort sur le temps.

**Ce qui se sent ne se prouve pas ainsi** : la fiche dit ce que le
propriétaire essaie manette en main, et l'étape n'est tenue que quand il n'a
plus rien à redire. Une étape tenue ne redescend pas : ce qui s'ajoute
ensuite arrive à son niveau, ou n'entre pas.

## Le rythme

1. **Les étapes se comptent en jours.** Un lot demande deux à quatre heures
   de travail d'agent, plan, CI et relecture compris ; une étape dure son
   plus long enchaînement de lots qui s'attendent, pas la somme de ses lots.
2. **Une étape est tenue quand le propriétaire l'a jouée manette en main et
   le dit.** Dès qu'une étape n'a plus de lot ouvert, le PC en fige un
   build ; le CTO pose sa note de démo et propose la suite, qui s'ouvre
   au tour suivant **sans attendre le propriétaire**. Il joue un build deux
   ou trois fois par semaine : ce qu'il écrit passe devant et fait
   reproposer la suite. Après deux « non tenue » de suite du testeur, le CTO
   tranche et passe à l'étape suivante en y emportant les défauts. La chaîne
   avance, et le propriétaire valide en jouant : avancer n'est pas tenir.
3. **Tout part en parallèle**, sauf ce qui dépend vraiment d'un autre lot.
   Le VPS mène deux lots à la fois, le PC deux lots Unity, chacun dans son
   chantier. Deux lots menés ensemble ne touchent ni la même scène, ni le
   même prefab, ni les mêmes données.
4. **Les retouches senties en jouant se font en mode direct, dans la
   journée** : une durée, une force, une fenêtre, le calage d'une animation.
   C'est le premier outil de la finition.
5. **Le propriétaire garde le dernier mot**, et les questions ouvertes de la
   vision restent les siennes.

## Ce qui borne la vitesse

| la borne | ce qu'elle impose |
|---|---|
| **le jugement du propriétaire** | la chaîne ne l'attend pas pour avancer ; une étape n'est tenue que quand il l'a jouée et le dit |
| **l'abonnement** | mesuré sur Forge : un lot prend 35 à 50 % d'une fenêtre de cinq heures, et la semaine porte une vingtaine de lots |
| **le PC** | Unity ne tourne que là, PC allumé ; ses deux runners mènent deux lots ensemble |
| **la musique** | la chaîne n'en génère pas : le propriétaire produit les morceaux avec Suno, d'après des consignes écrites, et les dépose. Suno compte les téléchargements par mois (20 en formule Pro, 60 en Premier) : un morceau en couches en prend plusieurs |
| **les modèles 3D** | ils viennent de Meshy, que la chaîne fait tourner (Studio, sur le PC) et qui se paie en crédits : l'abonnement en donne un peu plus de mille par mois, un décor en coûte 30, un personnage avec ses neuf gestes une soixantaine |
| **le budget** | les abonnements Meshy et Suno ; tout autre achat est proposé au cas par cas, avec son prix et ce qu'il débloque |

## La mise en place

Tout ce qui précédait le premier lot, fait en mode direct. La chaîne a mené
les paliers 0 à 12 du 29 novembre au 4 décembre 2026.

**Fait.** Le dépôt, public depuis le 6 décembre 2026 (privé, sa CI épuisait
en quatre jours les minutes comptées du compte) ; la chaîne de Forge copiée puis adaptée, avec ses
tests ; `atelier.toml` ; les règles, la vision, cette feuille de route ; le
gabarit d'une fiche ; la CI (`tests.yml`, `security.yml`) ; les workflows du
PC que le pilote appelle (`lot-pc.yml`, `sonde-pc.yml`, `testeur-pc.yml`,
`build-nuit.yml`) et `unity.yml` ; le projet Unity 6 dans `unity/`, avec sa
capture et son build.

Sur les machines :

| où | quoi | comment le refaire |
|---|---|---|
| le VPS, compte `hermes` | le pilote tourné vers `~/Larsen` : sa ligne de crontab a remplacé celle de Forge | `atelier/crons/installer.sh`, puis `atelier-boucle jour` |
| le VPS | `dotnet` 10, dans `~/.dotnet`, sans sudo, relié dans `~/.local/bin` | le script `dotnet-install.sh` de Microsoft, `--channel 10.0` |
| le VPS | la chaîne de Forge à l'arrêt, son dépôt intact dans `~/Forge` ; son journal local rangé sous `~/.atelier/journal-forge.jsonl` | pour y revenir : `~/Forge/atelier/crons/installer.sh`, qui reprend la ligne de crontab |
| le PC | deux runners (`pc-larsen`, `pc-larsen-2`), lancés dans la session ouverte par deux tâches planifiées | `pc\Installer_Runners.cmd` |
| le PC | `dotnet` 10 (le SDK 10.0.404, à côté du SDK 8) : un lot `pc` qui touche `coeur/` y joue les tests du cœur | `winget install Microsoft.DotNet.SDK.10`, dans un terminal administrateur |
| le PC | la tâche planifiée du testeur, `LarsenTesteur` | `pc\Installer_Testeur.cmd` |
| le PC | la fenêtre des pauses : la chaîne, le studio, le PC, et « tout mettre en pause / tout reprendre » | `pc\Disponibilite.cmd` |
| le PC | l'abonnement Meshy (formule payante : licence d'usage commercial) et son CLI, connecté dans la session ouverte où tournent les runners ; `modele_3d = "meshy"` | `npm install -g meshy-cli`, `meshy auth login`, puis `py -m atelier studio-veille` ([docs/STUDIO.md](docs/STUDIO.md)) |
| GitHub | master protégé : `tests` et `gitleaks` exigés, administrateurs compris, ni force-push ni suppression ; la fusion automatique permise ; l'approbation exigée avant tout workflow venu d'une fourche | Settings → Branches, General et Actions |
| le dépôt | la chaîne secondaire d'assets (`studio`, Neon `xhigh`, Blender 5.2, synthèse 48 kHz, `asset-pc.yml`, provenance Steam) | [docs/STUDIO.md](docs/STUDIO.md) |

**Reste.**

| quoi | pourquoi | à qui |
|---|---|---|
| l'abonnement Suno | les morceaux en viennent ; seuls les morceaux créés et téléchargés pendant l'abonnement portent les droits d'usage commercial | propriétaire |
| les personnages de Meshy dans le jeu | ils entrent par `unity/Assets/Larsen/Modeles/<id>/` (slot `modele:<id>`, `animation = "meshy"`) : corps livré tel quel, avatar humanoïde, rendu à contours, calage mesuré, capture `studio-personnage`. Le corps d'essai `brandr-essai` le prouve ; il n'a pas l'épée demandée, et sa texture tire vers le réaliste. Nommé héros, il serait refusé : sans arme, le coup mesuré part la main derrière le corps. Les cinq demandes d'assets ouvertes datent de l'ancien univers : le CTO les juge d'après la vision | le CTO, sur la première demande de Brandr |
| la reprise des chaînes | elles sont en pause depuis le 5 décembre 2026 (`CHAINE_ACTIVE`, `STUDIO_ACTIF`, `PC_ACTIF` à « non ») : elles repartent de `pc\Disponibilite.cmd` quand le propriétaire le veut | propriétaire |
| les runners du PC en service | ils tournent sans mot de passe, donc seulement session ouverte : un PC redémarré sans ouvrir la session ne prend aucun lot. Les passer en service demande le mot de passe Windows du compte | propriétaire, s'il le veut |

## Ce qui est fait

Douze paliers en six jours ont posé un jeu entier, en formes simples et en
sons de synthèse. Le propriétaire l'a joué le 4 décembre 2026 : c'est ce
qu'il veut, et c'est la matière de la finition.

| paliers | ce qui se joue |
|---|---|
| 0 à 4 | le combat dans une arène : frapper, dasher, parer, la spéciale et l'ultime ; trois ennemis ; les vagues ; la mort et la relance ; la pause et les réglages |
| 5 | le butin : des objets de trois raretés, équipés au vol sur le seuil |
| 6 | une run de vingt minutes : douze salles, les portes à récompense, la halte et son marchand |
| 7 | le boss, ses phases sur son morceau |
| 8 | un premier habillage : les corps jouent leurs gestes, l'arène a son ambiance, le lancement et les réglages du son |
| 9 | ce qu'une run laisse : l'objet gardé, le répertoire |
| 10 | trois armes, trois rythmes |
| 11 | les contraintes : plus dur, meilleur butin |
| 12 | un second lieu, les Orgues, et son boss. Son dernier lot (#175) est en cours |

Ce qui manque à ce jeu n'est pas du contenu. Aucun personnage n'a de
squelette : les gestes sont des poses du corps entier. Aucun vrai morceau
n'est en jeu. Le décor et les écrans sont des ébauches.

## La finition

Sept étapes. Les jours sont des jours de chaîne, PC allumé. Les lots de
l'étape en cours font foi sur GitHub. Le prochain palier que le CTO propose
est l'étape 1.

| étape | titre | fini quand le propriétaire a… | durée visée |
|---|---|---|---|
| 1 | Le héros en main | joué cinq minutes contre le mannequin et un ennemi avec le héros définitif, ses animations et ses impacts, sans plus rien à redire sur la main | 1 à 2 semaines |
| 2 | Des ennemis à la hauteur | nettoyé une salle de vagues où chaque ennemi a son corps, ses annonces, ses réactions aux coups et sa chute | 1 semaine |
| 3 | Le son du combat | joué cette salle sur le vrai morceau du lieu, qui monte et retombe avec le combat, et sur des sons d'impact définitifs | 1 semaine |
| 4 | Le lieu | traversé les douze salles, les portes et la halte dans leur décor, leur lumière et leurs effets définitifs | 1 à 2 semaines |
| 5 | Le boss | battu le boss définitif : son corps, ses animations, ses phases sur son morceau, son entrée et sa chute | 1 semaine |
| 6 | Le build se voit | monté un build d'objets dont chaque effet se voit sur les gestes, à travers des écrans définitifs | 1 à 2 semaines |
| 7 | La run d'un trait | joué trois runs de suite sans rien trouver à redire | 1 semaine |

### Ce qui se prépare à côté, sans retenir un lot

Trois choses se font en mode direct avec le propriétaire, pendant que
l'étape 1 avance. Aucune n'arrête la chaîne : tant qu'une réponse manque, le
CTO prend le choix réversible et le note.

| quoi | ce que c'est | ce qui l'attend |
|---|---|---|
| **les consignes des modèles** | l'univers est décidé (vision, « L'univers ») : Brandr, les trois guerriers morts, le roi de tertre, la veilleuse de feu, le champ de tertres. Il reste à écrire, pour chacun, la consigne de son modèle : sa silhouette, ses matières, sa pose | les modèles de Meshy ; Brandr d'abord |
| **la planche de style** | une même scène du jeu rendue avec le rendu à contours, la palette froide à accents chauds et le vert spectral du danger, sur deux ou trois modèles d'essai de Meshy | l'habillage de tout ce qui suit |
| **les consignes de musique** | pour chaque morceau : le genre, le tempo, la structure, les couches à sortir. Le morceau du lieu d'abord, celui du boss ensuite | l'étape 3, puis l'étape 5 : le propriétaire génère pendant les étapes 1 et 2 |

### L'étape 1 — le héros en main

La finition commence par ce que la main touche à chaque seconde. On ne
passe pas aux ennemis tant que le héros seul n'est pas un plaisir à bouger.

- **Le périmètre se gèle** : le choix du lieu disparaît du build, les Orgues,
  leur boss et les deux armes gelées en sortent ; leur code et leurs tests
  restent.
- **Le chemin d'un modèle** : un personnage de Meshy, avec son squelette,
  entre dans Unity, reçoit le rendu à contours et joue une animation. La
  preuve échoue si le modèle n'a pas de squelette humanoïde.
- **Le héros définitif** : son modèle, et ses animations : le repos, la
  course, les coups de l'arme qui tranche, la spéciale, l'ultime, le dash,
  la parade, le coup reçu, la chute.
- **Le héros obéit** : le dash et la parade coupent toute attaque ; une
  animation ne retarde jamais une action.
- **Les impacts** : l'arrêt sur image, la secousse, les éclats et les sons de
  chaque coup, réglés un par un.

Si la bibliothèque d'animations de Meshy ne tient pas la barre, le CTO le
dit dès cette étape et propose un achat au propriétaire, avec son prix : un
pack d'animations de combat se rejoue sur tout squelette humanoïde.

*Ce que le propriétaire essaie* : courir en cercle et s'arrêter net ;
enchaîner les coups puis dasher au milieu de chacun ; parer en plein élan ;
frapper le mannequin jusqu'à ne plus y penser.

### L'étape 2 — des ennemis à la hauteur

Les trois guerriers morts reçoivent leur corps et leurs animations : le
pillard décharné (contact), l'archer de tertre (distance), le porte-bouclier
(lourd). Leur attaque s'annonce sur leur corps, en plus
de la zone au sol. Ils encaissent : un recul, une projection sur un coup
fort, une chute. La salle de vagues se joue à ce niveau.

*Ce que le propriétaire essaie* : lire chaque attaque sans regarder le sol ;
sentir la différence entre toucher l'ennemi de contact et toucher le lourd.

### L'étape 3 — le son du combat

Le vrai morceau du lieu remplace les sons d'essai. Ses couches entrent et
sortent avec l'intensité du combat, sur le temps ; le butin ne les touche
plus. Le signal du temps n'apparaît qu'à la réussite. Les sons d'impact, de
dash, de parade et de coup reçu sont définitifs, et le mixage laisse passer
les coups au-dessus de la musique.

*Ce que le propriétaire essaie* : jouer une salle les yeux sur le combat et
entendre la musique monter quand ça chauffe, sans y avoir pensé.

### L'étape 4 — le lieu

Le premier lieu devient le champ de tertres : des tombes sous la neige, des
pierres dressées, des feux funéraires, une lumière froide et la braise pour
seule chaleur. La veilleuse de feu tient la halte. Ses douze salles, ses portes,
sa halte et son marchand reçoivent leur décor, leurs effets et leurs
transitions. La lisibilité se vérifie salle par salle : le vert spectral du
danger ne sert qu'aux attaques ennemies.

### L'étape 5 — le boss

Le boss du premier lieu devient le roi de tertre : il reçoit son corps, ses
animations, son entrée et sa chute. Ses phases suivent toujours son morceau, qui est maintenant un vrai
morceau.

### L'étape 6 — le build se voit

Chaque objet de la tranche montre ce qu'il fait sur les gestes du héros : un
effet, une trace, un son. Les écrans du butin, du marchand, de la pause, de
la mort et de l'objet gardé reçoivent leur forme définitive. Aucun objet ne
s'ajoute ; un objet dont l'effet ne peut pas se voir se retire ou se
remplace.

### L'étape 7 — la run d'un trait

L'équilibrage de la run entière, son rythme, ses temps morts. Brandr a
ses premières répliques, peu nombreuses ; la run a un début, devant les
portes closes, et une fin. La
tranche est tenue quand le propriétaire la relance par plaisir.

## Après la tranche

Ce que la vision décide et que la tranche laisse de côté revient par ses
propres étapes, dans un ordre à fixer avec le propriétaire quand la tranche
est tenue, chacune au niveau de finition de la tranche :

- les pouvoirs choisis en run ;
- l'arbre permanent ;
- le retour des deux armes gelées ;
- le retour du second lieu et de son boss, rhabillés ;
- le hub, les dialogues et l'histoire du héros ;
- la sortie : la démo Steam, le Steam Deck, les langues.
