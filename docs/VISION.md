# Larsen — la vision

« Larsen » est un nom de travail. Ce document dit ce que le jeu doit devenir.
Il a été tiré d'une interview du propriétaire, le 28 novembre 2026 : chaque
ligne de « Décisions » est un choix qu'il a fait ; ce qu'il n'a pas tranché
est dans « Questions ouvertes », et personne ne le tranche à sa place.
L'ordre dans lequel on y va est dans [CAP.md](../CAP.md).

## Le pitch

**Hades × Diablo sur scène** : un combat nerveux au tempo, des runs courtes,
et un butin qui change ce qu'on joue et ce qu'on entend.

Un action roguelite vu de trois quarts, à l'identité originale : on ne copie
ni les personnages, ni l'univers, ni la direction artistique d'un autre jeu.

## Les piliers

1. **On progresse parce qu'on maîtrise**, pas grâce aux stats.
2. **Pression constante en combat** ; on respire aux haltes.
3. **Rapide, nerveux, lisible.**
4. **Mourir et relancer** en cinq secondes.
5. **La musique est le cœur** : le tempo récompense, le build s'entend.
6. **La satisfaction du butin**, sans que le butin joue à la place du joueur.

## Ce que le joueur ressent

Un arc dans chaque run : la **survie** au début, quand on n'a rien ; la
**maîtrise** au milieu ; la **puissance** quand le build prend ; la
**transe** au boss, quand tout s'aligne avec le morceau.

## La boucle

- **À la seconde.** J'entends le temps ; je frappe, je pare ou j'esquive
  dessus. Le geste juste donne un bonus et nourrit le combo.
- **À la salle.** Des vagues qui s'enchaînent, des ennemis agressifs dont les
  attaques tombent sur le temps. Sur le seuil, j'équipe ou je laisse un objet
  d'un seul bouton, puis je choisis ma porte d'après la récompense qu'elle
  affiche.
- **À la run** (20 à 30 minutes). Des séries de trois ou quatre salles sans
  pause, une halte (marchand, talents de run), puis un boss qui a son propre
  morceau.
- **Entre les runs.** La relance immédiate, ou le retour au hub : l'arbre
  permanent, l'objet gardé, les dialogues.

## La musique

- **Le genre** : viking électro, un seul son pour tout le jeu. Les couches
  s'empilent dans cet ordre : tambours de guerre et chants tribaux, basse
  darksynth, guitares metal, chœurs et orchestre.
- **Le tempo récompense, il n'exige rien.** Agir sur le temps donne des
  dégâts, un critique ou de la charge d'ultime. Agir hors du temps reste
  efficace, et n'est jamais puni.
- **Les couches d'intensité.** Le butin équipé fixe combien de couches sont
  disponibles ; le combo les remplit ; un coup reçu les fait retomber.
- **Les boss.** Un morceau complet par boss ; ses phases suivent couplet,
  refrain, pont, final.
- **Le signal.** Un anneau au sol, sous le héros, bat avec le morceau et
  éclate sur un geste juste ; un son de réussite l'accompagne.
- **L'origine.** Toute la musique est générée. Le propriétaire produit les
  morceaux ; la chaîne ne génère pas de musique.

## Le combat

- Caméra isométrique, pensée pour la manette ; clavier et souris supportés.
- Cinq actions : attaque, attaque spéciale, dash, parade, ultime. Le dash
  sur le temps est l'esquive parfaite ; la parade sur le temps renvoie le
  coup.
- Trois ou quatre armes à terme, chacune avec son rythme.
- La pression : le combo qui retombe, des ennemis qui viennent au contact,
  des vagues enchaînées. Pas de jauge qui se vide.
- Le retour des coups est classique : arrêt sur image, tremblement d'écran,
  sons d'impact indépendants de la musique.
- Une fois le jeu fini une première fois, le joueur monte la difficulté en
  choisissant des contraintes, contre un meilleur butin.

## Le butin et la progression

- Le butin d'une run est perdu à la mort, sauf un ou deux objets gardés.
  Tout objet rencontré rejoint les drops possibles des runs suivantes.
- Une seule monnaie. En série, on équipe ou on laisse au vol ; la vraie
  gestion se fait au hub.
- Deux arbres de talents : un arbre de run, dépensé aux haltes ; un arbre
  permanent, qui ouvre des façons de jouer et porte des bonus chiffrés
  **plafonnés**.
- Après la mort : la relance en cinq secondes, un répertoire qui grandit,
  des défis de maîtrise.

## L'univers

Des clans vikings d'un futur en ruine vénèrent les machines sonores d'un
monde disparu : tambours de peau et amplis rouillés côte à côte. Le héros
est un guerrier éternel, qui se relève après chaque mort. Le hub est un lieu
vivant, dont les personnages ont des dialogues qui avancent à chaque retour.
Le ton est épique flamboyant : sincère et démesuré, sans parodie.

## La direction artistique

- 3D stylisée simple : le caractère vient de la lumière, des shaders et des
  effets, pas du détail des modèles.
- Une ambiance sombre : rouille, froid du nord, une touche cyberpunk.
  Warhammer est une inspiration d'esprit (massif, démesuré) ; on n'en reprend
  ni emblème, ni armure, ni faction.
- Le décor et la lumière pulsent doucement sur le temps ; les ennemis
  annoncent leurs attaques très nettement.
- La lisibilité : une couleur réservée au danger, des zones au sol, des
  silhouettes distinctes, des effets du joueur atténués.
- L'accessibilité : une fenêtre du temps réglable, un calibrage du décalage
  audio, et tout signal du temps lisible sans le son.

## Les références

Hades (la structure), Hi-Fi Rush (le tempo récompensé), Metal: Hellsinger
(les couches), Furi (les boss), Diablo et Path of Exile 2 (le butin).

**À éviter à tout prix** : le rythme qui punit, les builds qui jouent seuls,
les stats qui font le travail.

## Le cadre

- Unity 6, la même version que Forge. PC (Steam) et Steam Deck. Solo
  uniquement.
- L'objectif est une démo Steam : une tranche jouable d'un biome et d'un
  boss.
- Les visuels viennent de kits achetés, complétés par des formes faites par
  script. Aucun budget pour l'instant : le prototype se fait avec du gratuit,
  et les achats se décident quand il est jugé.

## La tranche jouable

| dans la tranche | proposition chiffrée, à confirmer |
|---|---|
| biome | 1, une douzaine de salles en séries, 2 haltes |
| arme | 1 |
| ennemis | 3 types (contact, distance, lourd) |
| boss | 1, avec son morceau en phases |
| musique | 1 morceau de biome en 4 couches, 1 morceau de boss |
| butin | une quinzaine d'objets, 3 raretés, équipés au vol, une monnaie, un marchand |
| boucle | la mort, puis la relance en cinq secondes |
| confort | l'anneau du temps, le calibrage audio, la manette, le Steam Deck |

**Hors de la tranche, pour y revenir ensuite** : le hub vivant et les
dialogues, l'arbre permanent et les défis, l'arbre de run, l'objet gardé et
le répertoire, les armes 2 à 4, les contraintes de difficulté, les autres
biomes.

## Décisions

| thème | ce qui est décidé |
|---|---|
| vision | le pitch ; l'arc des quatre émotions ; « ton butin est ta musique » ; les trois choses à éviter |
| musique | viking électro en couches ; tempo récompensé ; le build et le combo font monter les couches ; un morceau par boss ; tout est généré |
| combat | isométrique à la manette ; cinq actions avec parade ; peu d'armes très différentes ; combo, ennemis agressifs, vagues ; retour classique ; contraintes choisies |
| boucle | 20 à 30 minutes ; portes à récompense ; séries puis halte ; une monnaie ; butin au vol ; butin perdu sauf un ou deux objets ; deux arbres ; hub vivant ; relance en cinq secondes, répertoire, défis |
| univers | vikings d'un futur en ruine ; guerrier éternel ; dialogues à chaque retour ; épique flamboyant |
| direction artistique | 3D stylisée simple ; sombre, rouille et froid ; décor doux, ennemis nets ; quatre règles de lisibilité ; anneau et son de réussite ; deux aides d'accessibilité |
| technique | Unity 6 ; PC et Steam Deck ; solo ; démo Steam ; kits et scripts ; aucun budget pour l'instant ; un prototype, puis la tranche |
| chaîne | dépôt privé ; la chaîne de Forge copiée et adaptée ; une étape est tenue sur le « oui » du propriétaire manette en main, appuyé par des mesures ; le testeur juge les écrans ; Forge s'arrête, son dépôt reste intact |

## Questions ouvertes

1. Ce qui relie la résurrection du héros à la musique, et ce qu'il cherche.
2. La ou les langues du jeu.
3. Ce qui ramène le joueur au hub s'il peut relancer en cinq secondes.
4. Le plafond chiffré de l'arbre permanent.
5. D'où viennent les points de l'arbre de run, et ce que rapportent les
   défis.
6. NecroDancer : une référence d'ambiance seulement, puisque le tempo n'est
   jamais obligatoire ?
7. L'outil de musique générée, et ses droits pour une démo publique. Une
   formule gratuite n'autorise en général pas l'usage commercial ; l'usage
   d'IA se déclare sur Steam.
8. La règle exacte qui lie le butin équipé au nombre de couches (étape 2).
9. Écrire les règles (horloge, jugement, combo, butin) en C# sans Unity,
   pour les tester hors du PC : une proposition du cadrage, que le premier
   lot met en œuvre et que le propriétaire peut encore refuser.
