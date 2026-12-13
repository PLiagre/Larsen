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

## Le premier combat d'abord

Le 12 décembre 2026, le propriétaire resserre la finition sur **la première
salle** : Brandr entre dans la salle 1 du champ de tertres et en sort
vainqueur de ses pillards. Ces quelques dizaines de secondes doivent avoir,
manette en main, la sensation du combat de Hades. **Tant qu'il ne dit pas le
premier combat tenu, aucun palier ne sort de cette salle** : ni les autres
salles, ni la halte, ni le boss, ni les écrans du butin. Ce que les paliers
13 à 17 ont posé reste dans le jeu tel quel ; on n'y revient que là où la
première salle le demande.

Les paliers 18 et 19 mènent les trois premières tranches (« L'étape 1 — le
premier combat »). Le 13 décembre, le propriétaire a joué le build du
palier 18 : « c'est pas mal ». Il a demandé quatre choses, qui passent
devant la suite (« Ce que le propriétaire a demandé le 13 décembre »).

### Ce que veut dire « la sensation de Hades »

La référence est une sensation, pas un modèle : rien ne se reprend de Hades,
ni un coup, ni un ennemi, ni une salle (principe 9). Elle tient en neuf
choses, qui sont la grille de l'étape :

| la sensation | ce qui la fait | où en est le jeu le 12 décembre |
|---|---|---|
| **chaque appui compte** | un appui pressé pendant un coup est gardé un court instant et part à la première image où il le peut ; le dash et la parade coupent tout | le dash et la parade coupent tout ; un appui refusé est perdu : qui martèle l'attaque en perd une partie |
| **les coups s'enchaînent** | l'attaque de l'arme qui tranche est une suite de trois coups, le troisième plus lourd ; chaque coup avance d'un pas ; une attaque pressée au sortir du dash devient un coup de dash | un seul coup en éventail, répété, le héros planté sur place |
| **on glisse d'un ennemi à l'autre** | une course vive qui part et s'arrête net, un dash court toujours disponible, des coups qui partent vers le stick avec une légère aimantation vers l'ennemi dans l'axe | course à 7 m/s, dash de 4,5 m en 0,18 s, aucune aimantation |
| **chaque coup porte** | l'arrêt sur image fige le héros **et** sa cible ; la cible blanchit, recule selon le coup et perd son élan ; une traînée de lame, des éclats, un son par coup de la suite ; la caméra cogne dans le sens du coup | l'arrêt ne fige que le héros ; un recul de 0,5 m ; ni traînée ni secousse dirigée |
| **les ennemis donnent la réplique** | les pillards sortent de la neige, viennent à plusieurs, frappent tôt, et éclatent en tombant ; la salle en compte assez pour ne jamais souffler | trois pillards en deux vagues, la première huit temps après l'entrée ; ils apparaissent d'un coup |
| **la salle a une fin** | le dernier coup ralentit le temps un instant, la caméra s'approche, la musique retombe, la récompense apparaît | rien ne marque la fin du combat |
| **les corps sont ceux du jeu** | Brandr et le pillard de Meshy, leurs animations calées sur l'instant de chaque coup | des corps d'essai ; Brandr est en cours au Studio, le pillard prêt à partir |
| **on lit ce que font les coups** | les dégâts portés s'écrivent un instant sur l'ennemi touché, les dégâts reçus sur le héros ; les enchaînements possibles se lisent en icônes | les dégâts ne s'écrivent qu'au-dessus du mannequin ; les dégâts reçus nulle part ; les commandes sont des lignes de texte |
| **la salle est un lieu** | une salle fermée, dessinée, dont les bords se voient, dans le style du jeu ; l'arrivée et la salle sont le même endroit | des formes simples sur un sol uni ; le décor change d'un coup en entrant dans le cercle |

Chaque chiffre de cette grille (la fenêtre de l'appui gardé, l'avancée d'un
coup, la force de l'aimantation, la durée du ralenti) vit dans une donnée,
avec un plafond, et se règle en jouant. Ces chiffres sont des choix
réversibles : le CTO les prend, le propriétaire les juge manette en main.

Trois contraintes tiennent la grille dans les principes du jeu :

- **l'appui gardé ne retarde rien** : un appui qui peut partir part dans
  l'image ; seul celui qui serait refusé est gardé, et il est perdu au-delà
  de sa fenêtre (principe 3) ;
- **l'arrêt sur image fige le corps de la cible, jamais l'horloge de ses
  attaques** : l'instant où elle frappe reste lu sur l'horloge audio
  (principe 1) ;
- **le ralenti de fin ne part que salle vide** : aucun ennemi vivant n'a
  d'attaque à tenir sur le temps.

### Ce que le propriétaire a demandé le 13 décembre

Après avoir joué le palier 18, le propriétaire veut quatre choses. Elles
font partie du premier combat et passent devant le son des coups.

1. **Voir les dégâts.** Chaque coup porté écrit ses dégâts un instant à côté
   de l'ennemi touché ; chaque coup reçu écrit les siens à côté du héros. Le
   chiffre monte et s'efface vite ; le troisième coup de la suite et le coup
   de dash se distinguent des autres. Les dégâts reçus ne prennent pas la
   couleur du danger, qui reste aux attaques ennemies, et aucun chiffre ne
   se pose sur la zone d'une attaque (principe 6). Un réglage de la pause
   les cache. Le héros a cinq points de vie : un « 1 » reçu ne dit rien. Le
   CTO peut changer l'échelle des points de vie du héros et des coups
   ennemis, sans changer combien de coups il encaisse.
2. **De vrais corps.** Brandr et le pillard de Meshy remplacent les corps
   d'essai, puis le porte-bouclier et l'archer de tertre quand ils sont
   livrés. Le lot qui met un corps en jeu dépend de sa demande au Studio
   (« Dépend de : » la demande de Brandr, celle du pillard) et part dès
   qu'elle est livrée. Les trois gestes de plus de Brandr (« Les corps »,
   plus bas) partent dans une seconde demande après la livraison des neuf :
   changer la demande en cours referait payer à Meshy les gestes déjà faits.
3. **Une vraie salle, dans son style.** La première salle devient un lieu
   fermé et dessiné : ses bords se voient (murets, tertres, pierres
   dressées), son sol a sa matière, une lumière froide et la braise des
   feux. L'arrivée devant le cercle et la salle sont le même endroit : plus
   de décor qui change d'un coup. Chaque pièce du décor est un modèle de
   Meshy dans le style de la planche (« Ce qui se prépare à côté ») ; tant
   que la planche manque, le CTO fixe le style d'après la vision. Le vert du
   danger ne sert qu'aux attaques, et le décor ne cache jamais une zone
   d'attaque.
4. **Les enchaînements en icônes.** Un panneau montre chaque enchaînement
   possible de l'arme (la suite de trois coups, le coup de dash, la parade,
   la spéciale, l'ultime) en icônes : les boutons de la manette branchée, ou
   les touches du clavier, puis l'icône du coup. Les icônes remplacent les
   lignes de texte du panneau des commandes. Il se montre entier devant le
   cercle et dans la pause ; pendant le combat, le CTO décide s'il se replie
   en rappel ou s'il allume un instant le coup que Brandr vient de porter.
   Il ne masque jamais une attaque.

## Rien de neuf avant la tranche tenue

Jusqu'à ce que le propriétaire dise la tranche tenue, **aucun palier n'ajoute
un système, un lieu, une arme, un ennemi ou un objet**. Un lot remplace,
règle, habille ou retire ; il n'étend pas. Si une fiche ne peut s'écrire
qu'en ajoutant quelque chose au jeu, elle sort de l'étape et rejoint « Après
la tranche ».

La suite de trois coups et le coup de dash ne sont pas une arme de plus :
ils remplacent l'attaque de l'arme qui tranche, et entrent dans le premier
combat. Le banc de réglage n'est pas du jeu : c'est un outil du propriétaire,
absent d'un build de joueur. Les chiffres de dégâts et les icônes des
enchaînements n'ajoutent rien au jeu non plus : ils montrent ce que le combat
fait déjà.

Les trois changements de règle que la vision voulait sont entrés, chacun
avec ses tests : le butin n'ouvre plus de couche de musique, l'intensité du
combat seule les pilote ; le signal du temps n'apparaît qu'à la réussite, un
réglage peut afficher l'anneau ; le dash et la parade coupent n'importe
quelle animation d'attaque.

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
   **Le premier combat fait exception** : il ne se quitte que sur le « oui »
   du propriétaire, et la suite qu'on propose sans lui reste dans la première
   salle (« L'étape 1 — le premier combat »).
3. **Tout part en parallèle**, sauf ce qui dépend vraiment d'un autre lot.
   Le VPS mène deux lots à la fois, le PC deux lots Unity, chacun dans son
   chantier. Deux lots menés ensemble ne touchent ni la même scène, ni le
   même prefab, ni les mêmes données.
4. **Les retouches senties en jouant se font en mode direct, dans la
   journée** : une durée, une force, une fenêtre, le calage d'une animation.
   C'est le premier outil de la finition ; le banc de réglage du premier
   combat le met dans la main du propriétaire.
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
| les personnages de Meshy dans le jeu | ils entrent par `unity/Assets/Larsen/Modeles/<id>/` (slot `modele:<id>`, `animation = "meshy"`) : corps livré tel quel, avatar humanoïde, rendu à contours, calage mesuré, capture `studio-personnage`. Le corps d'essai `brandr-essai` le prouve ; il n'a pas l'épée demandée, et sa texture tire vers le réaliste. Brandr (en cours), le pillard et le porte-bouclier sont demandés au Studio ; la suite de trois coups et le coup de dash ajoutent quatre gestes à la demande de Brandr | le CTO, sur la demande de Brandr |
| le testeur | il est en pause (`TESTEUR_ACTIF` à « non ») : la démo part sans lui. La chaîne et le studio tournent ; tout se bascule de `pc\Disponibilite.cmd` | propriétaire |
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
| 12 | un second lieu, les Orgues, et son boss |

Puis sept paliers de finition, du 5 au 13 décembre 2026. Aucun n'a été dit
tenu ; le propriétaire a joué le 18 et l'a trouvé « pas mal ».

| palier | ce qui se joue |
|---|---|
| 13 | un lieu, un boss, une arme ; le dash et la parade coupent tout ; chaque coup a son arrêt, sa secousse et son son |
| 14 | le héros sur son squelette : un corps d'essai et ses neuf gestes |
| 15 | trois corps d'essai pour les guerriers morts ; les coups repoussent, renversent, abattent |
| 16 | la musique suit l'intensité du combat ; le temps ne se montre qu'à la réussite ; les coups passent au-dessus de la musique ; un morceau déposé se joue |
| 17 | le champ de tertres : la neige, la nuit, le danger en vert, chaque salle son coin du champ ; la veilleuse de feu tient la halte ; le danger se lit dans chaque salle |
| 18 | la main de Brandr : l'appui gardé, la suite de trois coups, le coup de dash, l'aimantation ; dix pillards en trois vagues qui sortent de la neige ; le banc de réglage |
| 19 | le coup porte, jusqu'au dernier : l'arrêt partagé, le recul, l'éclat du pillard ; la fin de la salle ; le banc du coup. En cours |

Ce qui manque encore n'est pas du contenu. Les corps sont des corps d'essai :
Brandr est resté bloqué au Studio du 12 au 13 décembre, sur une tâche de
Meshy dont la réponse s'était perdue, et il est reparti. La salle n'est pas
encore un lieu. Aucun vrai morceau n'est en jeu. Et le combat n'a pas encore
la sensation voulue : c'est l'étape 1.

## La finition

Six étapes. Les jours sont des jours de chaîne, PC allumé. Les lots de
l'étape en cours font foi sur GitHub. La première, le premier combat, ne se
quitte que sur le « oui » du propriétaire.

| étape | titre | fini quand le propriétaire a… | durée visée |
|---|---|---|---|
| 1 | Le premier combat | nettoyé la première salle avec Brandr contre ses pillards, et dit qu'elle a la sensation de Hades | 2 à 3 semaines, depuis le 5 décembre |
| 2 | La première série | traversé les quatre salles de la première série, où l'archer de tertre et le porte-bouclier rejoignent les pillards au niveau du premier combat, sur le vrai morceau du lieu | 1 semaine |
| 3 | Le lieu | traversé les douze salles, les portes et la halte dans leur décor, leur lumière et leurs effets définitifs | 1 semaine |
| 4 | Le boss | battu le boss définitif : son corps, ses animations, ses phases sur son morceau, son entrée et sa chute | 1 semaine |
| 5 | Le build se voit | monté un build d'objets dont chaque effet se voit sur les gestes, à travers des écrans définitifs | 1 à 2 semaines |
| 6 | La run d'un trait | joué trois runs de suite sans rien trouver à redire | 1 semaine |

### Ce qui se prépare à côté, sans retenir un lot

Trois choses se font en mode direct avec le propriétaire, pendant que
l'étape 1 avance. Aucune n'arrête la chaîne : tant qu'une réponse manque, le
CTO prend le choix réversible et le note.

| quoi | ce que c'est | ce qui l'attend |
|---|---|---|
| **les consignes des modèles** | l'univers est décidé (vision, « L'univers ») : Brandr, les trois guerriers morts, le roi de tertre, la veilleuse de feu, le champ de tertres. Il reste à écrire, pour chacun, la consigne de son modèle : sa silhouette, ses matières, sa pose | les modèles de Meshy ; Brandr et le pillard d'abord, pour le premier combat |
| **la planche de style** | une même scène du jeu rendue avec le rendu à contours, la palette froide à accents chauds et le vert spectral du danger, sur deux ou trois modèles d'essai de Meshy | la salle du premier combat, puis l'habillage de tout ce qui suit |
| **les consignes de musique** | pour chaque morceau : le genre, le tempo, la structure, les couches à sortir. Le morceau du lieu d'abord, celui du boss ensuite | la première salle le joue dès qu'il est déposé ; l'étape 2 l'exige ; l'étape 4 attend celui du boss |

### L'étape 1 — le premier combat

La finition commence par les quelques dizaines de secondes que le joueur vit
en premier et revit à chaque run. On ne sort pas de la première salle tant
que ce combat n'a pas la sensation de Hades.

Ses tranches, dans cet ordre. Deux partent ensemble dans un palier quand
leurs fichiers ne se croisent pas ; la grille de « Ce que veut dire la
sensation de Hades » dit ce que chacune vise. Les paliers 18 et 19 ont mené
les trois premières. Les tranches 4 à 6 sont les demandes du propriétaire du
13 décembre : elles partent ensemble au palier qui suit le 19, car l'écran,
les corps et le décor ne touchent pas les mêmes fichiers. Le son vient
ensuite.

1. **La main.** L'appui gardé ; la suite de trois coups et son avancée ; le
   coup de dash ; l'aimantation ; la course et le dash revus (le départ,
   l'arrêt, la traînée du dash). Et **le banc de réglage** : dans le build,
   une touche ouvre les chiffres de la main et des coups (vitesse, dash,
   durées et avancées des coups, arrêts, secousses, reculs, aimantation) ;
   le propriétaire les change en jouant, rejoue la première salle d'une
   touche, et un bouton écrit les chiffres dans un fichier à côté du build,
   qu'un agent en mode direct reporte dans les données.
2. **Le coup porte.** L'arrêt partagé ; la cible qui blanchit, recule selon
   le coup de la suite et perd son élan ; la traînée de lame ; les éclats ;
   la secousse dirigée ; un son par coup de la suite ; le pillard qui éclate
   en tombant.
3. **La salle.** Le pillard plus vif : il vient au contact à plusieurs,
   contourne, frappe tôt après son annonce. Il sort de la neige, annoncé au
   sol un instant avant. Trois vagues, une dizaine de pillards : la première
   dans les deux secondes après l'entrée, la suivante dès que la précédente
   faiblit. La fin de salle : le ralenti, la caméra, la musique qui retombe,
   la récompense.
4. **Ce qui se lit.** Les dégâts portés et reçus à côté de qui les prend ;
   les enchaînements en icônes (« Ce que le propriétaire a demandé le
   13 décembre », points 1 et 4).
5. **Les corps.** Brandr et le pillard de Meshy prennent la place des corps
   d'essai, chacun dès que le Studio l'a livré. La suite de trois coups et
   le coup de dash demandent leurs animations : le dossier du héros passe de
   neuf gestes à douze (trois attaques et le coup de dash), par une seconde
   demande au Studio après la livraison des neuf. Chaque animation se cale
   sur les instants de son coup. Si la bibliothèque de Meshy ne tient pas la
   barre, le CTO propose l'achat d'un pack d'animations de combat, avec son
   prix.
6. **La salle, un lieu.** La première salle fermée, dessinée et éclairée
   dans le style du jeu, l'arrivée comprise (point 3 de la même section).
   Les onze autres salles et la halte attendent l'étape 3 et suivront sa
   barre.
7. **Le son des coups.** Les sons définitifs de chaque coup de la suite, du
   coup de dash, de la parade, du coup reçu, du pillard touché et du pillard
   qui tombe. Le vrai morceau du lieu dès qu'il est déposé.

**Après la dernière tranche**, tant que le propriétaire n'a pas dit le
premier combat tenu, la suite reste le premier combat : une passe de
finition sur ce que la démo et ses essais ont laissé (un calage, un effet
qui masque une attaque, une chute de cadence, un chiffre du banc), jamais
l'étape d'après. Le propriétaire peut mettre la chaîne en pause
(`pc\Disponibilite.cmd`) en attendant de jouer.

**Ce qui se prouve**, en plus de « La barre » :

- un appui pressé dans la fenêtre gardée part à la première image permise ;
  un appui pressé avant elle est perdu ;
- une suite entière abat un pillard, sans bonus : la preuve lit les dégâts
  des trois coups et les points de vie du pillard dans les données ;
- pendant l'arrêt sur image, la cible ne bouge pas, et l'instant de sa
  prochaine attaque ne change pas ;
- le ralenti de fin ne part jamais tant qu'un ennemi vit ;
- la cadence d'images tient salle pleine, au seuil de la donnée ;
- un coup porté écrit, à côté de sa cible, les dégâts que les données
  donnent à ce coup de la suite ; un coup reçu écrit, à côté du héros, la vie
  qu'il a perdue ; aucun chiffre ne se pose sur une zone d'attaque ennemie ;
- le panneau des enchaînements se dérive des liaisons réelles et de l'arme :
  changer une liaison change son icône, sans toucher au panneau.

*Ce que le propriétaire essaie* : entrer dans la salle et la nettoyer sans
s'arrêter de bouger ; marteler l'attaque et sentir chaque appui partir ;
enchaîner les trois coups puis dasher au milieu du troisième ; dasher sur un
pillard qui arme son coup et le frapper au sortir du dash ; parer en plein
élan ; sentir le dernier coup de la salle ; rejouer la salle par plaisir.
Lire d'un coup d'œil ce que vaut chaque coup et ce qu'on vient de prendre,
sans que les chiffres gênent la lecture des attaques ; retrouver un
enchaînement dans le panneau sans lire de texte ; regarder la salle avant
d'entrer dans le cercle et croire au lieu.

### L'étape 2 — la première série

Les quatre salles de la première série mêlent les trois guerriers morts.
L'archer de tertre (distance) et le porte-bouclier (lourd) reçoivent leurs
corps de Meshy et passent par la grille du premier combat : leur attaque
s'annonce sur leur corps, en plus de la zone au sol ; ils encaissent,
reculent, tombent, au niveau du pillard. Le vrai morceau du lieu monte et
retombe avec le combat, sur le temps.

*Ce que le propriétaire essaie* : lire chaque attaque sans regarder le sol ;
sentir la différence entre toucher le pillard et toucher le porte-bouclier ;
jouer une salle les yeux sur le combat et entendre la musique monter quand
ça chauffe.

### L'étape 3 — le lieu

Le premier lieu devient le champ de tertres : des tombes sous la neige, des
pierres dressées, des feux funéraires, une lumière froide et la braise pour
seule chaleur. Le palier 17 en a posé la neige, la nuit et les coins du
champ ; l'étape 1 aura fait de la première salle un lieu : c'est sa barre.
La veilleuse de feu tient la halte. Ses douze salles, ses portes, sa
halte et son marchand reçoivent leur décor, leurs effets et leurs
transitions. La lisibilité se vérifie salle par salle : le vert spectral du
danger ne sert qu'aux attaques ennemies.

### L'étape 4 — le boss

Le boss du premier lieu devient le roi de tertre : il reçoit son corps, ses
animations, son entrée et sa chute. Ses phases suivent toujours son morceau,
qui est maintenant un vrai morceau.

### L'étape 5 — le build se voit

Chaque objet de la tranche montre ce qu'il fait sur les gestes du héros : un
effet, une trace, un son. Les écrans du butin, du marchand, de la pause, de
la mort et de l'objet gardé reçoivent leur forme définitive. Aucun objet ne
s'ajoute ; un objet dont l'effet ne peut pas se voir se retire ou se
remplace.

### L'étape 6 — la run d'un trait

L'équilibrage de la run entière, son rythme, ses temps morts. Brandr a
ses premières répliques, peu nombreuses ; la run a un début, devant les
portes closes, et une fin. La tranche est tenue quand le propriétaire la
relance par plaisir.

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
