# Les règles du jeu

Ce que le jeu fait, tel que le code le joue : chaque règle, et ses chiffres.
[VISION.md](VISION.md) dit ce que le jeu doit devenir ; ce fichier dit ce
qu'il fait aujourd'hui. Un lot qui change une règle met ce fichier à jour
dans la même PR, et un test juge la règle écrite ici.

Les règles que la vision pose et qu'aucun lot n'a le droit de contredire
viennent d'abord ; chaque lot ajoute ensuite sa section.

## Les règles qui ne se négocient pas

1. **Le temps se lit sur l'horloge audio.** Jamais sur les images, jamais
   sur l'horloge du système : une image en retard ne décale pas la musique.
2. **Le tempo récompense et ne punit jamais.** Un geste sur le temps reçoit
   un bonus. Un geste hors du temps part quand même, avec son effet normal :
   aucun malus, aucune action annulée.
3. **Une action part quand le bouton est pressé.** Elle n'attend pas le
   temps suivant.
4. **Aucun bonus chiffré n'est sans plafond.**
5. **Un chiffre de réglage vit dans une donnée**, pas dans le code : une
   fenêtre, un bonus, une durée, un seuil.
6. **La couleur du danger ne sert qu'aux attaques ennemies.**
7. **Tout signal du temps existe aussi sans le son.**

## L'horloge du morceau

**Le temps se compte en échantillons joués**, à la fréquence de la sortie
audio. L'horloge ne reçoit qu'un nombre d'échantillons déjà joués, un entier
positif ou nul : jamais une image, jamais l'horloge du système. L'instant vaut
échantillons ÷ fréquence, en secondes. Le code vit dans `coeur/`, en C# sans
Unity (netstandard2.1, C# 9), que Unity lira tel quel. Un test refuse, dans les
sources et le projet de `coeur/Larsen.Coeur`, toute référence à Unity et toute
lecture de l'horloge du système.

### La carte des temps

Une carte dit où tombent les temps d'un morceau. C'est un fichier texte UTF-8
(avec ou sans marque d'ordre des octets, fins de ligne Windows ou Linux) : une
clé et ses valeurs par ligne, séparées par des espaces. `#` ouvre un
commentaire jusqu'à la fin de la ligne. Les lignes vides sont ignorées. Les
clés s'écrivent en minuscules, dans l'ordre qu'on veut.

| clé | unité | présence | valeurs | sens |
|---|---|---|---|---|
| `tempo` | battements par minute | obligatoire | une seule, > 0 | le tempo ; avec une liste de temps, le tempo de référence du morceau |
| `decalage` | secondes | obligatoire | une seule, ≥ 0 | à tempo constant, l'instant du premier temps ; avec une liste, l'origine qui s'ajoute à chaque temps listé |
| `temps` | secondes | facultative, répétable sur plusieurs lignes | au moins une par ligne | la liste des temps, quand le tempo n'est pas constant |

Les nombres s'écrivent avec un point décimal (`0.5`), quelle que soit la
langue de la machine.

Où tombent les temps :

- **Sans `temps`, le tempo est constant.** Le temps k (k ≥ 0) tombe à
  `decalage + k × 60 / tempo` secondes. Il se calcule depuis k, sans jamais
  additionner de durées : l'erreur ne grandit pas au fil du morceau. La carte
  est sans fin.
- **Avec `temps`, la carte liste ses temps.** Le temps k tombe à
  `decalage + temps[k]`. Il n'y a aucun temps après le dernier.

Un morceau qui accélère, à tempo variable :

```
# un morceau qui accélère
tempo 120
decalage 1.5   # le premier temps
temps 0 0.5 1.0
temps 1.45 1.85
```

Ses temps tombent à 1,5 s, 2,0 s, 2,5 s, 2,95 s et 3,35 s.

La carte d'essai, `coeur/cartes/essai-120.txt`, sert aux tests et au relevé :
120 battements par minute, le premier temps au premier échantillon.

```
tempo 120
decalage 0
```

Une carte invalide est refusée avec sa raison et sa ligne (-1 quand aucune
ligne n'est en cause). Elle n'est jamais corrigée en silence. Sont refusés :

- un fichier introuvable ;
- un texte vide, ou qui n'a rien que des commentaires et des lignes vides ;
- une clé manquante (`tempo` ou `decalage`) ;
- une clé inconnue, majuscule comprise (`Tempo` est inconnue) ;
- `tempo` ou `decalage` donné deux fois ;
- `tempo` ou `decalage` avec zéro valeur ou plusieurs ;
- un nombre illisible, la virgule décimale comprise (`0,5`) ;
- un nombre infini ou NaN, ou trop grand pour un flottant double ;
- un tempo nul ou négatif ;
- un décalage négatif ;
- une ligne `temps` sans valeur ;
- un temps négatif ;
- une liste qui n'est pas strictement croissante une fois le décalage ajouté,
  d'une ligne `temps` à la suivante comme au sein d'une ligne.

### Les trois questions de l'horloge

| question | réponse |
|---|---|
| le temps en cours (`TempsEnCours`) | l'indice du dernier temps atteint ; -1 avant le premier ; pile sur un temps, c'est ce temps ; après le dernier temps d'une liste, c'est le dernier |
| le prochain temps (`ProchainTemps`) | le premier temps qui n'est pas encore passé, avec son indice et son instant ; pile sur un temps, c'est ce temps, qui tombe dans l'échantillon en cours ; après le dernier temps d'une liste, aucun : indice -1 |
| l'écart au temps le plus proche (`EcartAuTempsLePlusProche`) | en millisecondes, signé : positif quand l'instant vient après le temps, donc un geste en retard ; négatif en avance |

Le temps le plus proche est celui que `TempsLePlusProche` rend. À égale distance
de deux temps, c'est le temps passé. Avant le premier temps, c'est le premier ;
après le dernier temps d'une liste, c'est le dernier.

### Ses chiffres

**La précision est prouvée.** Sur cinq minutes à 120 battements par minute et
48 000 échantillons par seconde, l'écart entre l'instant que l'horloge annonce
et l'instant attendu ne dépasse jamais 1 ms : 600 temps sont relevés. La même
preuve tient à 128 battements par minute et 44 100 échantillons par seconde
(640 temps ; un temps y dure 20 671,875 échantillons, donc la plupart ne
tombent pas sur un échantillon), et, à la même fréquence, à 137,3 battements
par minute avec 0,0371 s de décalage (687 temps).

**Comment la mesure se fait.** Le compteur d'échantillons avance par tampons de
tailles irrégulières (512, 441, 1 024, 256, 480, 2 048, 333, 128 échantillons,
en boucle), comme le fil audio les livre. Pour chaque temps, l'instant annoncé
au premier tampon qui le voit venir est comparé à l'instant attendu. À tempo
constant, l'instant attendu est recalculé en décimal depuis le tempo et le
décalage de la carte ; avec une liste, c'est l'instant de la liste. Un relevé
vide échoue : il ne prouve rien. Un tampon plus long qu'un temps, qui en saute un
sans que personne le voie venir, fait échouer la mesure plutôt que de laisser
un trou dans le relevé.

Les commandes :

```
dotnet test coeur/Larsen.Coeur.sln --filter Horloge
dotnet test coeur/Larsen.Coeur.sln --filter CarteDesTemps
dotnet test coeur/Larsen.Coeur.sln --filter ProjetSansUnity
dotnet run --project coeur/Larsen.Coeur.Releve -- [carte [fréquence [durée en secondes]]]
```

La console du relevé imprime chaque temps relevé, son instant calculé, son
instant attendu et leur écart. Par défaut, elle lit la carte d'essai, à 48 000
échantillons par seconde, sur 300 secondes. La fréquence est un entier positif,
la durée un nombre positif, écrit avec un point. Ses codes de sortie :

| code | sens |
|---|---|
| 0 | l'écart maximal ne dépasse pas 1 ms |
| 1 | l'écart maximal dépasse 1 ms (les temps en cause sont listés), ou le relevé est vide |
| 2 | la carte est refusée, un argument est illisible, ou le relevé ne peut pas se faire |

## Le héros

Le héros se joue à la manette ou au clavier et à la souris, toujours actifs
ensemble.

**Les entrées**

- Manette : le stick gauche pour marcher, le bouton ouest pour attaquer, le
  bouton sud pour dasher.
- Clavier et souris : ZQSD ou WASD et les flèches pour marcher (les touches se
  lisent à leur place sur le clavier, pas à leur lettre), le clic gauche pour
  attaquer (il vise le point du sol sous le curseur), l'espace pour dasher.
- Le stick se lit par rapport à la caméra : pousser vers le haut fait monter le
  héros à l'écran.

**Une action part à l'image où le bouton est pressé**, sans attendre la
musique ni l'image suivante. Une pression refusée ne fait rien et n'est pas
mise en attente.

**La marche.** Le stick, borné à sa course, donne la vitesse de marche.

**L'attaque**

- Elle part quand le héros est libre, pendant la récupération, ou pendant le
  dash, qu'elle coupe.
- Elle passe par l'élan, puis le coup, puis la récupération, avant de rendre le
  héros libre.
- Le héros reste planté pendant l'élan et le coup.
- Elle ne touche que pendant le coup, chaque cible une fois par attaque. La
  zone touchée est une part de disque devant le héros (portée, demi-angle) : le
  corps de la cible compte, et une cible collée au héros est toujours touchée.
- Elle est refusée pendant l'élan et le coup.
- Un mouvement du stick pendant la récupération rend la main aussitôt.
- Sa direction : la visée de la souris, sinon le stick, sinon le regard du
  héros.

**Le dash**

- Il part de tout état sauf d'un dash : il est refusé pendant un dash. Il n'y a
  pas de recharge.
- Il coupe l'attaque à toutes ses phases, et l'attaque coupée ne touche plus
  personne.
- Sa direction se fige à la pression : le stick, sinon le regard.
- Il parcourt sa distance en sa durée.
- Pendant le dash seulement, le héros traverse les corps des cibles (le
  mannequin), jamais les bords de l'arène.

**Le temps.** Un pas de temps plus long qu'une phase ne la fait pas durer : ce
qui dépasse passe à la suivante. Les durées du héros sont en secondes de jeu.
Le jeu ne lit encore aucune musique : le jugement du temps lira l'horloge
audio, dans son propre lot.

**Un coup porté**

- Il arrête l'image : le temps du héros ne passe plus. Deux coups de suite ne
  s'additionnent pas, et une pression acceptée lève l'arrêt.
- Il fait trembler la caméra, sans hasard, jamais au-delà de son amplitude, et
  le tremblement s'éteint jusqu'à zéro.
- Il allume un éclat blanc atténué au bord du corps touché.
- Le mannequin touché s'éclaire en blanc le temps de son éclair.
- Aucun de ces effets ne prend la couleur du danger.

**Le mannequin** encaisse sans riposter.

### Les réglages du héros

Ces chiffres vivent dans `unity/Assets/Larsen/Heros/ReglagesDuHeros.asset`, et
un test garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| vitesse de marche | `vitesseDeMarche` | 7 m/s |
| durée de l'élan | `dureeDeLElan` | 0,08 s |
| durée du coup | `dureeDuCoup` | 0,1 s |
| durée de la récupération | `dureeDeLaRecuperation` | 0,22 s |
| portée du coup | `porteeDuCoup` | 1,8 m |
| demi-angle du coup | `demiAngleDuCoup` | 60 ° |
| durée du dash | `dureeDuDash` | 0,18 s |
| distance du dash | `distanceDuDash` | 4,5 m |
| durée de l'arrêt sur image | `dureeDeLArretSurImage` | 0,07 s |
| amplitude du tremblement | `amplitudeDuTremblement` | 0,15 m |
| durée du tremblement | `dureeDuTremblement` | 0,18 s |
| fréquence du tremblement | `frequenceDuTremblement` | 30 tours/s |
| taille de l'éclat | `tailleDeLEclat` | 0,6 m |
| durée de l'éclat | `dureeDeLEclat` | 0,12 s |
| durée de l'éclair du mannequin | `dureeDeLEclairDuMannequin` | 0,15 s |

## Les sections à venir

Chacune est écrite par le lot qui pose la règle : le jugement du temps, les
ennemis, la défense, le combo et les couches, les salles, le butin.
