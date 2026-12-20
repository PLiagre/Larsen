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

## Un morceau

### Ce que l'outil fait

Un outil en Python, dans `outils/`, découpe un morceau généré. Il le lit, mesure
son tempo et la place de ses temps, et **le refuse si son tempo flotte**. Sinon
il écrit ses quatre pistes et sa carte des temps, au format de l'horloge (voir
« La carte des temps » plus haut).

Un morceau se dépose de deux manières :

- **un fichier seul** : l'outil le sépare lui-même en quatre pistes, avec
  Demucs, et vérifie que les pistes sont calées sur l'original ;
- **un dossier en couches** : le propriétaire y dépose les pistes téléchargées de
  Suno et dit, dans `couches.txt`, lesquelles vont dans chacune des quatre
  couches du jeu. **Rien ne se sépare** : la piste d'une couche est la somme de
  ses fichiers, et l'outil n'a ni Demucs ni calage à vérifier.

Dans les deux cas, le tempo se mesure et se refuse au même seuil de dérive.

Il ne génère aucune musique. Les morceaux viennent du propriétaire, qui les
demande à tempo constant. Le temps se lit en échantillons du morceau, à sa
fréquence : jamais sur l'horloge du système.

### Où déposer, et ce qui s'écrit où

- On dépose le morceau dans `musique/depot/`. Les formats lus sont ceux de
  `audio.EXTENSIONS` : `.wav`, `.flac`, `.ogg` et `.mp3`.
- Un morceau accepté reçoit le dossier `musique/morceaux/<nom>/`, où `<nom>` est
  le nom du fichier sans son extension. Il y tient six fichiers :
  `percussions.wav`, `basse.wav`, `voix.wav`, `reste.wav`, `carte.txt` et
  `releve.txt`. Avec `--sans-pistes`, il n'en tient que deux : `carte.txt` et
  `releve.txt`.
- Un morceau refusé n'écrit rien : ni dossier, ni carte, ni piste.
- Une nouvelle découpe remplace l'ancienne en entier : tout s'écrit à côté, dans
  `.<nom>.en-cours`, puis prend la place du dossier précédent. Un dossier de
  sortie n'est jamais à moitié écrit, et rien de l'ancienne découpe ne survit.
- Deux morceaux de même nom (`a.wav` et `a.mp3`) sont refusés avant toute
  lecture : leurs découpes se remplaceraient. Un dossier en couches et un
  fichier de même nom (`a/` et `a.wav`) sont deux morceaux de même nom.

#### Un morceau en couches

- Un dossier `musique/depot/<nom>/` qui porte un fichier `couches.txt` est un
  morceau en couches. Les fichiers audio du dossier sont les pistes de Suno.
- Sa découpe va dans `musique/morceaux/<nom du dossier>/`, avec les mêmes six
  fichiers : `percussions.wav`, `basse.wav`, `voix.wav`, `reste.wav`,
  `carte.txt` et `releve.txt`. Avec `--sans-pistes`, il n'en tient que deux.
- `couches.txt` range chaque fichier audio du dossier dans l'une des quatre
  couches du jeu, ou l'écarte. La couche 1 est la base, qui joue toujours ; les
  trois autres entrent dans l'ordre. Un exemple :

```
# les pistes du morceau
couche 1 : Tambours.wav Chant grave.wav
couche 2 : Basse.wav
couche 3 : Guitares.wav
couche 4 : Choeurs.wav
ecarte : Synthé.wav
```

Le format de `couches.txt` :

- une ligne est `couche 1 : …` à `couche 4 : …`, ou `ecarte : …` (`écarte` est
  accepté aussi) ; la clé est lue sans tenir compte des majuscules ;
- une ligne vide, ou qui commence par `#`, ne compte pas ;
- les quatre lignes de couche sont là, chacune une fois, et chacune nomme au
  moins un fichier ; une ligne `ecarte` peut revenir plusieurs fois, ou être
  vide ;
- le fichier est en UTF-8 ; une marque d'ordre des octets est acceptée (le
  Bloc-notes de Windows peut en écrire une) ;
- un nom finit à son extension lue (`audio.EXTENSIONS`), suivie d'un blanc ou de
  la fin de la ligne : un nom qui porte des espaces passe sans guillemets
  (`Chant grave.wav`) ;
- chaque fichier audio du dossier est nommé une fois, dans une couche ou sur une
  ligne `ecarte` ; les fichiers qui ne sont pas audio (un `.md`, par exemple)
  sont ignorés.

### Les morceaux et les pistes vivent en LFS

`.gitattributes` range en LFS les `.wav`, `.mp3`, `.flac` et `.ogg` : les
morceaux déposés et les pistes écrites. `carte.txt` et `releve.txt` restent du
texte.

Le VPS n'a pas git-lfs. **Un morceau se dépose et se découpe depuis le PC**, où
git-lfs range le fichier. Un fichier qui n'est qu'un pointeur LFS (son contenu
n'a pas été tiré) est refusé avec la consigne `git lfs pull --include "<chemin>"`.

### Comment les temps se mesurent

Tout se fait sur le mélange mono (la moyenne des canaux).

1. **Le tempo grossier.** Le flux spectral (des trames de 1 024 échantillons,
   d'un pas de 256) est la hausse du spectre d'une trame à la suivante. Le plus
   haut pic de son autocorrélation, dans l'intervalle [`tempo_min`,
   `tempo_max`[, donne le tempo grossier.
2. **Pourquoi une octave.** L'intervalle ne dépasse pas une octave
   (`tempo_max` ≤ 2 × `tempo_min`) : un tempo et son double n'y sont jamais
   ensemble, donc le tempo trouvé n'a qu'une lecture.
3. **L'ancre.** Un peigne de huit dents, espacées d'une période, est posé sur
   chaque bloc de huit temps du morceau. Le bloc le plus net désigne l'ancre :
   son premier temps, recalé sur l'attaque la plus forte à `fenetre_recherche`
   temps de là.
4. **La poursuite.** Depuis l'ancre, vers l'avant puis vers l'arrière, chaque
   temps est prévu une période après le précédent, et cherché à
   `fenetre_recherche` temps de part et d'autre de cet instant. La recherche se
   fait sur la fonction d'attaque fine : la hausse du logarithme de l'énergie
   d'une trame de 256 échantillons, d'un pas de 32, affinée par interpolation
   parabolique.
   - Un temps n'est **vu** que si son attaque atteint `force_min` fois la
     médiane de la force des 16 derniers temps vus (l'ancre comprise).
   - Un temps non vu est placé à l'instant prévu, et noté non vu.
   - La période suit les écarts mesurés : à chaque temps vu qui suit un temps
     vu, elle avance de 0,1 de l'écart entre la période mesurée et la période
     suivie. Un tempo qui glisse reste suivi, et sa dérive se mesure.
5. **La régression.** Une droite des moindres carrés sur les temps vus donne le
   tempo (60 ÷ sa pente) et le premier temps (son origine).
6. **Le temps isolé.** Pour chaque temps vu, on prend ses voisins vus, à
   `fenetre_derive_temps` ÷ 2 temps au plus (lui exclu), et la droite de
   Theil-Sen de leurs résidus (la médiane des pentes de leurs paires, et la
   médiane des origines). Un temps qui s'écarte de cette droite de plus de
   `seuil_derive_ms` est un accident de détection : il est écarté, et la
   régression est refaite sur les temps gardés.
7. **Les bords.** La grille commence et finit sur des temps gardés : un temps
   écarté au bord n'est souvent que le début du son pris pour une attaque. Les
   temps non vus aux bords ne disent rien non plus : la grille les prolonge.
8. **Le décalage de la carte** est le premier temps de la grille au moins égal à
   0. Un premier temps trouvé moins de `tolerance_debut_ms` avant le premier
   échantillon est placé sur le premier échantillon : la carte n'a pas de
   décalage négatif.

### La dérive, exactement

On prend les **résidus** des temps vus et gardés à la droite de la régression
finale. Pour chaque fenêtre de `fenetre_derive_temps` temps consécutifs (comptés
par indice), on prend la **médiane des résidus** qu'elle contient, si elle en
contient au moins la moitié (la moitié des temps de la grille quand elle compte
moins de `fenetre_derive_temps` temps). Si aucune fenêtre n'en contient assez, la
dérive vaut 0.

**La dérive est la plus grande de ces médianes en valeur absolue**, en
millisecondes. Son instant est le milieu de la fenêtre où elle culmine.

Le morceau est refusé si la dérive dépasse `seuil_derive_ms`. Le message est :

```
le tempo flotte : la dérive atteint 18.3 ms vers 42.0 s, au-delà du seuil de 15 ms
```

La dérive y porte une décimale, l'instant une décimale, le seuil s'écrit comme
dans les réglages. Ces chiffres (la fenêtre, le seuil) vivent dans
`outils/reglages.toml`, pas dans le code. Les valeurs 18.3 et 42.0 de l'exemple
sont inventées.

### Les refus et leurs raisons

Un morceau refusé n'écrit rien : la dernière colonne le dit pour chaque cas.

| refus | la raison | le message | ce qui s'écrit |
|---|---|---|---|
| vide | aucun échantillon | `le morceau est vide : aucun échantillon` | rien |
| muet | la crête ne dépasse pas `silence_dbfs` | `le morceau est muet : sa crête reste sous -60 dB` | rien |
| trop court | le morceau ne contient pas deux fois la plus longue période cherchée, celle de `tempo_min` | `le morceau est trop court pour y trouver un tempo : <durée> s` | rien |
| aucune attaque | aucune attaque autour de l'ancre | `aucune attaque n'a été trouvée : le morceau n'a pas de temps à suivre` | rien |
| trop peu de temps vus | moins de `temps_min` temps vus | `trop peu de temps vus : <n>, il en faut 32` | rien |
| trop peu de temps réguliers | moins de `temps_min` temps gardés une fois les isolés écartés | `trop peu de temps réguliers : <n>, il en faut 32` | rien |
| temps qui ne vont pas en avançant | la pente de la régression finale est nulle ou négative | `les temps trouvés ne vont pas en avançant : aucun tempo ne se lit` | rien |
| tempo qui flotte | la dérive dépasse `seuil_derive_ms` | le message de « La dérive, exactement » | rien |
| pistes décalées | la somme des pistes ne culmine pas au décalage 0 de l'original | `les pistes ne sont pas calées sur l'original : leur somme culmine à <n> échantillons (<x> ms) vers <t> s, au lieu de 0` | rien |
| calage invérifiable | l'original ou la somme des pistes est muet sur chaque extrait regardé | `le calage des pistes ne peut pas se vérifier : l'original ou leur somme est muet` | rien |
| `couches.txt` pas en UTF-8 | le fichier ne se décode pas | `couches.txt est illisible : il n'est pas écrit en UTF-8` | rien |
| ligne sans « : » | une ligne qui compte n'a pas de deux-points | `couches.txt est illisible, ligne <n> : « <ligne> » n'a pas de « : »` | rien |
| clé inconnue | la clé n'est ni `couche 1` à `couche 4`, ni `ecarte` | `couches.txt est illisible, ligne <n> : « <clé> » n'est ni « couche 1 » à « couche 4 », ni « ecarte »` | rien |
| couche hors de 1 à 4 | le jeu a quatre couches | `couches.txt est illisible, ligne <n> : la couche <k> n'existe pas : le jeu en a 4` | rien |
| couche donnée deux fois | deux lignes pour la même couche | `couches.txt est illisible, ligne <n> : la couche <k> est déjà donnée ligne <m>` | rien |
| ligne d'une couche absente | une des quatre couches n'a pas de ligne | `couches.txt est illisible : il n'a pas de ligne « couche <k> »` | rien |
| nom sans extension lue | un nom ne finit par aucune extension de `audio.EXTENSIONS` | `couches.txt est illisible, ligne <n> : « <reste de la ligne> » ne finit pas par une extension lue (.wav, .flac, .ogg, .mp3)` | rien |
| couche sans fichier | la ligne d'une couche est vide | `la couche <k> n'a aucun fichier (couches.txt, ligne <n>)` | rien |
| fichier nommé plus d'une fois | un nom revient, dans une couche ou avec `ecarte` | `un fichier est nommé plus d'une fois dans couches.txt : <fichiers>` | rien |
| fichier absent | `couches.txt` nomme un fichier que le dossier n'a pas | `couches.txt nomme un fichier qui n'est pas dans le dossier : <fichiers>` | rien |
| fichier oublié | un fichier audio du dossier n'est nommé nulle part | `un fichier du dossier n'est rangé ni dans une couche ni sur la ligne « ecarte » de couches.txt : <fichiers>` | rien |
| fréquences différentes | les fichiers ne sont pas tous à la même fréquence | `les fichiers n'ont pas tous la même fréquence : <fichier> à <f>, …` | rien |
| canaux différents | les fichiers n'ont pas tous le même nombre de canaux | `les fichiers n'ont pas tous le même nombre de canaux : <fichier> en <n>, …` | rien |
| longueurs trop éloignées | l'écart entre le plus long et le plus court dépasse `tolerance_longueur_ms` | `les fichiers n'ont pas la même longueur : <le plus long> fait <d> s, <le plus court> <d> s ; l'écart de <x> ms dépasse la tolérance de 50 ms` | rien |
| couche muette | la somme des fichiers d'une couche a une crête qui ne dépasse pas `silence_dbfs` | `la couche <k> (<piste>) est muette : sa crête reste sous -60 dB` | rien |

Dans les messages de `couches.txt`, `<fichiers>` est la liste des noms, séparés
par `, ` : dans l'ordre des couches puis des écartés pour un fichier absent,
dans l'ordre des noms pour un fichier nommé plusieurs fois ou oublié. `<piste>` est le nom de la piste
de la couche (`percussions`, `basse`, `reste` ou `voix`). Les durées s'écrivent
avec trois décimales, l'écart avec une décimale.

Un dépôt en couches refusé n'écrit rien, comme un fichier seul. Son relevé dit
le rangement quand `couches.txt` a été lu.

Un morceau refusé pour sa dérive n'est jamais séparé : le refus vient avant la
séparation. Son relevé s'imprime quand même.

### La carte écrite

Un morceau accepté est à tempo constant : la carte n'a que `tempo` et
`decalage`, et le temps k tombe à `decalage + k × 60 / tempo`.

Les nombres s'écrivent avec un point décimal, sans exposant, avec neuf décimales
au plus ; les zéros de fin sont retirés (120 s'écrit `120`). Un nombre infini
n'entre pas dans la carte. Le fichier est du texte UTF-8, aux fins de ligne
Linux.

Le relevé de la mesure est résumé en commentaires `#`, au-dessus des deux clés.
Un exemple, pour un morceau inventé, `exemple.wav`, de 120 s :

```
# la carte des temps de exemple.wav
# temps vus : 238 sur 240 ; écartés comme isolés : 2
# dérive 1.37 ms vers 62.5 s, seuil 15 ms
# 5760000 échantillons à 48000 par seconde, 120.000 s
tempo 120.01
decalage 0.253
```

Les lignes disent, dans l'ordre : le nom du fichier, les temps vus sur les temps
de la grille et ceux écartés comme isolés, la dérive avec son seuil, la durée.

### Les quatre pistes

| piste | fichier | source de Demucs |
|---|---|---|
| percussions | `percussions.wav` | `drums` |
| basse | `basse.wav` | `bass` |
| voix | `voix.wav` | `vocals` |
| reste | `reste.wav` | `other` |

Le séparateur annonce sa fréquence et son nombre de canaux. L'outil :

- passe le morceau à la fréquence et aux canaux du séparateur : un mono se
  double, un stéréo se moyenne quand le séparateur est mono ; la fréquence
  change par `resample_poly`, dont le filtre est centré, donc sans retard ;
- ramène chaque piste à la fréquence et aux canaux de l'original, **un morceau
  mono rendant des pistes mono** ;
- coupe chaque piste, ou la complète de silence, à **la longueur exacte** de
  l'original.

Il lit un morceau mono ou stéréo.

**Le calage est vérifié.** L'intercorrélation de la somme des quatre pistes
avec l'original doit culminer au décalage 0. Elle est cherchée à
`calage_portee_ms` de part et d'autre, sur des extraits de `calage_extrait_s`
secondes pris au début, au milieu et à la fin du morceau (un morceau qui n'est
pas plus long qu'un extrait n'en a qu'un). Un extrait où l'original ou la somme
est muet ne dit rien et n'est pas regardé. Si un extrait culmine ailleurs que
sur 0, le morceau est refusé, avec le message
`les pistes ne sont pas calées sur l'original : leur somme culmine à <n> échantillons (<x> ms) vers <t> s, au lieu de 0`.

**Le format.** Chaque piste est un WAV en 16 bits. Dès qu'une piste dépasse la
pleine échelle, les quatre passent en flottant 32 bits : elles gardent toutes le
même format.

#### Les pistes d'un morceau en couches

Le tableau ci-dessus est celui d'un fichier seul, séparé par Demucs. Un dossier
en couches écrit les mêmes quatre fichiers, rangés par couche :

| couche | fichier |
|---|---|
| 1 | `percussions.wav` |
| 2 | `basse.wav` |
| 3 | `reste.wav` |
| 4 | `voix.wav` |

L'assemblage :

- **la piste d'une couche est la somme de ses fichiers** ;
- tous les fichiers ont la même fréquence et les mêmes canaux ;
- un fichier plus court est complété de silence à sa fin, tant que l'écart entre
  le plus long et le plus court ne dépasse pas `tolerance_longueur_ms` ; au-delà,
  le dépôt est refusé ;
- une couche muette est refusée : sa crête, une fois ses fichiers sommés, doit
  dépasser `silence_dbfs` ;
- **le tempo se mesure sur la somme des quatre pistes**, au même seuil de dérive
  qu'un fichier seul ;
- il n'y a ni Demucs ni vérification du calage : les pistes sont celles du
  dépôt, à l'échantillon près ;
- un dépôt mono rend des pistes mono ; le format WAV (16 bits, ou flottant dès
  qu'une piste dépasse la pleine échelle) est celui d'un fichier seul.

**La part muette.** Pour chaque couche, l'outil compte les mesures entières où sa
crête reste sous `silence_dbfs`, et en dit la part dans le relevé. Les mesures
sont de `temps_par_mesure` temps et partent du décalage de la carte ; le premier
échantillon d'une mesure est le premier dont l'instant atteint son début. Une
mesure est entière quand elle finit au plus tard avec le morceau. La part muette
informe sur le morceau : elle ne refuse rien.

### Le séparateur

C'est Demucs (licence MIT), avec le modèle `modele_separation` (`htdemucs`), sur
processeur : aucune carte graphique n'est utilisée.

- torch et demucs s'installent à part, par `outils/requirements-separation.txt`,
  qui passe d'abord par l'index CPU de PyTorch. La CI ne les installe pas.
- Les dépendances de base viennent de `outils/requirements.txt` : numpy (≥ 1.26),
  scipy (≥ 1.11) et soundfile (≥ 0.12).
- Les poids du modèle se téléchargent une fois, hors du dépôt, dans le cache de
  torch.
- Sur le VPS, deux cœurs séparent 20 s de musique en 19 s.
- torch et demucs ne s'importent qu'à la construction du séparateur : la mesure
  et la carte s'en passent, et `--sans-pistes` n'en a pas besoin. Un séparateur
  qui manque (torch, demucs ou le modèle) arrête la découpe avec le code 2 et la
  commande d'installation.

### Les commandes

L'installation (`python3` sous Linux, `py` sur le PC) :

```
python3 -m pip install -r outils/requirements.txt
python3 -m pip install -r outils/requirements-separation.txt
```

La découpe :

```
python3 -m outils.decouper [morceau|dossier ...] [--sortie dossier] [--sans-pistes]
```

- Sans argument, elle prend chaque morceau de `musique/depot/` : ce que donne un
  dossier en argument.
- Un fichier est pris tel quel. Un dossier donne chacun de ses fichiers aux
  extensions lues et chacun de ses sous-dossiers en couches, dans l'ordre des
  noms ; ses autres sous-dossiers sont ignorés.
- Un dossier en couches nommé en argument est un seul morceau.
- `--sortie` change le dossier qui reçoit celui de chaque morceau accepté
  (`musique/morceaux/` par défaut).
- `--sans-pistes` mesure et écrit la carte et le relevé, sans séparer les
  pistes : ni torch ni demucs. Sur un dossier en couches, il n'écrit que
  `carte.txt` et `releve.txt` ; le dossier est quand même lu et assemblé, pour
  mesurer le tempo.

Pour chaque fichier seul, dans cet ordre : lire, mesurer les temps, refuser si la
dérive dépasse le seuil, séparer les pistes, vérifier leur calage, écrire.

Pour chaque dossier en couches, dans cet ordre : lire `couches.txt`, assembler la
piste de chaque couche, mesurer les temps sur leur somme, refuser si la dérive
dépasse le seuil, compter les mesures où chaque couche se tait, écrire. Rien ne
se sépare : ni torch ni demucs ne servent.

**Le relevé** de chaque morceau s'imprime. Celui d'un morceau accepté s'écrit
aussi dans `releve.txt`, tel qu'il s'imprime. Ses lignes :

| ligne | ce qu'elle dit |
|---|---|
| `morceau` | le chemin du morceau |
| `durée` | la durée en secondes (trois décimales), puis le nombre d'échantillons, la fréquence et le nombre de canaux ; absente quand le fichier ne se lit pas |
| `tempo trouvé` | le tempo, en battements par minute, à quatre décimales |
| `premier temps` | le décalage de la carte, en secondes, à quatre décimales |
| `temps vus` | les temps vus sur ceux de la grille, et ceux écartés comme isolés |
| `dérive` | la dérive en ms (deux décimales), son instant en s (une décimale), le seuil |
| `couche 1` à `couche 4` | un dépôt en couches seulement : la piste écrite et les fichiers qu'elle somme, puis, pour un morceau accepté, `muette sur <m> des <n> mesures (<p> %)` : les mesures entières où la couche se tait, et leur part sans décimale |
| `écartés` | un dépôt en couches seulement : les fichiers écartés, ou `aucun` |
| `longueurs` | un dépôt en couches seulement : `égales`, ou `le fichier le plus court est complété de <x> ms de silence` (une décimale) |
| `verdict` | `accepté`, ou `refusé : ` suivi de la raison |
| `pistes` | quand les pistes sont séparées : leur format (`PCM_16` ou `FLOAT`), puis le décalage de leur somme à chaque extrait regardé, en échantillons, avec son instant ; pour un dépôt en couches : leur format, puis `déposées en couches, sans séparation` |
| une ligne par piste | le fichier, son nombre d'échantillons, sa fréquence et ses canaux |
| `écrit dans` | le dossier du morceau |

Un morceau refusé n'a ni ligne `pistes` ni ligne `écrit dans`, et les lignes de la mesure
ne s'y trouvent que si la mesure a abouti. Un dépôt en couches refusé n'a de
lignes `couche`, `écartés` et `longueurs` que celles que sa lecture a atteintes :
`couches.txt` lu pour les deux premières, les fichiers assemblés pour la
dernière ; la part muette n'y paraît jamais, car elle ne se compte que pour un
morceau accepté. Les morceaux d'une même commande s'impriment l'un après l'autre,
séparés par une ligne vide.

Le relevé d'un dépôt en couches, pour un morceau de 121 s, au tempo de 120
battements par minute, déposé en cinq fichiers dont un écarté (`<dépôt>` et
`<sortie>` sont les chemins de la commande) :

```
morceau        <dépôt>/essai
durée          121.000 s : 5808000 échantillons à 48000 par seconde, 2 canaux
tempo trouvé   120.0000 battements par minute
premier temps  0.0004 s (le décalage de la carte)
temps vus      242 sur 242 ; écartés comme isolés : 0
dérive         0.03 ms vers 113.3 s, seuil 15 ms
couche 1       percussions.wav = grosse caisse.wav + bruit.wav ; muette sur 0 des 60 mesures (0 %)
couche 2       basse.wav = basse.wav ; muette sur 0 des 60 mesures (0 %)
couche 3       reste.wav = nappe.wav ; muette sur 0 des 60 mesures (0 %)
couche 4       voix.wav = choeur.wav ; muette sur 30 des 60 mesures (50 %)
écartés        brouillon.wav
longueurs      égales
verdict        accepté
pistes         en PCM_16, déposées en couches, sans séparation
  percussions.wav  5808000 échantillons à 48000 par seconde, 2 canaux
  basse.wav        5808000 échantillons à 48000 par seconde, 2 canaux
  voix.wav         5808000 échantillons à 48000 par seconde, 2 canaux
  reste.wav        5808000 échantillons à 48000 par seconde, 2 canaux
écrit dans     <sortie>/essai
```

Les codes de sortie :

| code | sens |
|---|---|
| 0 | chaque morceau est accepté et écrit |
| 1 | un morceau est refusé : vide, muet, sans temps, tempo qui flotte, pistes décalées, `couches.txt` faux, pistes déposées qui ne vont pas ensemble |
| 2 | un fichier est illisible ou n'est ni mono ni stéréo, un argument est faux, les réglages sont faux ou le séparateur manque |

Le code d'une commande est le plus grand de ceux de ses morceaux : un morceau
refusé ou illisible n'empêche pas de découper les suivants. Le code 2 couvre aussi
un dossier sans morceau, deux morceaux de même nom, et un dossier de sortie où
rien ne s'écrit. Un morceau qui n'est ni mono ni stéréo est écarté dès sa
lecture, avant toute mesure.

Pour un dépôt en couches, un `couches.txt` faux et des pistes qui ne vont pas
ensemble (fréquences, canaux, longueurs, couche muette) donnent 1. Un fichier
illisible ou un pointeur LFS donnent 2, comme pour un fichier seul. Des pistes
déposées ni mono ni stéréo donnent 2 aussi, avec le message
`les pistes déposées ont <n> canaux : la découpe lit un morceau mono ou stéréo`.

Un séparateur qui manque, ou une sortie qui ne s'écrit pas, arrête la commande
aussitôt.

### Les preuves

```
python3 -m pytest outils/tests -q -k carte
python3 -m pytest outils/tests -q -k derive
python3 -m pytest outils/tests -q -k pistes -m "not longue"
python3 -m pytest outils/tests/test_pistes.py -q -m longue
python3 -m pytest outils/tests -q -k couches
```

| commande | ce qu'elle prouve |
|---|---|
| `-k carte` | sur 120 s de musique de synthèse, chaque temps de la carte tombe à moins de 5 ms du vrai temps (120 battements par minute à 48 000 échantillons par seconde ; 137,3 à 44 100 avec 0,3712 s de décalage ; 128 avec 2 ms de bruit de placement) ; un tempo faussé de 0,01 battement par minute sort des 5 ms, donc la preuve peut échouer ; un morceau vide, muet ou sans attaque est refusé sans rien écrire |
| `-k derive` | un tempo qui glisse de 120 à 123 battements par minute est refusé, et sa dérive annoncée est à 20 % près celle calculée depuis les vrais temps ; le seuil vient bien de la donnée ; un tempo constant avec 2 ou 3 ms de bruit de placement passe ; un coup isolé 40 ms trop tard est écarté sans faire refuser le morceau |
| `-k pistes -m "not longue"` | avec des séparateurs de substitution, qui travaillent à une autre fréquence et rendent des échantillons de trop, les quatre pistes ont la même durée, la même fréquence et les mêmes canaux que l'original, et leur somme est calée ; un séparateur qui décale de 10 ms est refusé avec le décalage |
| `test_pistes.py -m longue` | avec le vrai Demucs, sur 20 s de synthèse puis sur chaque morceau de `musique/depot/`, les quatre pistes ont la même durée, la même fréquence et les mêmes canaux que l'original, et leur somme est calée ; la grosse caisse se retrouve d'abord dans les percussions, avec une corrélation de plus de 0,8 |
| `-k couches` | sur 120 s de synthèse déposées en cinq fichiers, les quatre pistes ont la durée, la fréquence et les canaux du dépôt ; chaque piste est la somme des fichiers de sa couche, et un rangement permuté se voit ; la somme des pistes écrites est celle des fichiers à un pas de 16 bits près, au décalage 0 ; chaque temps de la carte tombe à moins de 5 ms du vrai ; chaque refus a son cas, et rien n'est écrit ; la part muette de chaque couche est exacte |

Les preuves `longue` ne sont pas jouées par la CI d'une PR. **Celle des morceaux
déposés échoue tant que `musique/depot/` est vide** : un échantillon vide ne
prouve rien. Elle échoue aussi quand Demucs manque.

Les codes de sortie et le relevé, ceux des dépôts en couches compris, sont prouvés par
`python3 -m pytest outils/tests/test_decouper.py -q`, les domaines des réglages
par `python3 -m pytest outils/tests/test_reglages.py -q`.

### Les réglages

Ils vivent dans `outils/reglages.toml`. Le chargeur refuse une clé inconnue, une
clé manquante, un fichier introuvable ou illisible, un type faux (un booléen
n'est pas un nombre ; `fenetre_derive_temps`, `temps_min` et `temps_par_mesure` sont des entiers) et
un chiffre hors de son domaine.

| clé | valeur | unité | sens | refusé si |
|---|---|---|---|---|
| `tempo_min` | 85 | battements par minute | début de l'intervalle où le tempo se cherche | pas dans 0 < `tempo_min` < `tempo_max` ≤ 2 × `tempo_min` |
| `tempo_max` | 170 | battements par minute | fin de l'intervalle, exclue | idem |
| `seuil_derive_ms` | 15 | ms | au-delà, le tempo flotte ; sert aussi à écarter un temps isolé | ≤ 0 |
| `fenetre_derive_temps` | 16 | temps | largeur de la fenêtre de dérive ; la moitié donne l'étendue des voisins d'un temps isolé | < 2 |
| `temps_min` | 32 | temps | temps vus (puis gardés) qu'il faut au moins pour juger un morceau | < `fenetre_derive_temps` |
| `fenetre_recherche` | 0,125 | part d'un temps | un temps se cherche à cette fraction de la période de part et d'autre de l'instant prévu | hors de ]0 ; 0,25[ |
| `force_min` | 0,25 | part de la force médiane | force minimale d'une attaque, par rapport à la médiane des 16 derniers temps vus | hors de [0 ; 1[ |
| `silence_dbfs` | -60 | dB sous la pleine échelle | une crête qui ne dépasse pas ce niveau fait un morceau muet | ≥ 0 |
| `tolerance_debut_ms` | 2 | ms | un premier temps trouvé aussi peu avant le premier échantillon est placé sur lui | < 0 |
| `modele_separation` | `"htdemucs"` | texte | le modèle de Demucs qui sépare les quatre pistes | texte vide |
| `calage_portee_ms` | 250 | ms | distance de part et d'autre où le pic de l'intercorrélation se cherche | ≤ 0 |
| `calage_extrait_s` | 20 | s | durée de chacun des extraits (début, milieu, fin) où le calage se vérifie | pas plus long que deux portées : 1 000 × `calage_extrait_s` ≤ 2 × `calage_portee_ms` |
| `tolerance_longueur_ms` | 50 | ms | l'écart de longueur qu'un morceau en couches tolère entre son fichier le plus long et le plus court ; le plus court est complété de silence | < 0 |
| `temps_par_mesure` | 4 | temps | temps d'une mesure, pour compter la part muette de chaque couche d'un morceau en couches | < 1 |

## Le héros

Le héros se joue à la manette ou au clavier et à la souris, toujours actifs
ensemble.

**Les entrées**

- Manette : le stick gauche pour marcher, le bouton ouest pour attaquer, le
  bouton sud pour dasher, le bouton de tranche gauche (LB) pour parer, le bouton
  nord (Y) pour la spéciale, le bouton de tranche droit (RB) pour l'ultime.
- Clavier et souris : ZQSD ou WASD et les flèches pour marcher (les touches se
  lisent à leur place sur le clavier, pas à leur lettre), le clic gauche pour
  attaquer (il vise le point du sol sous le curseur), l'espace pour dasher, le
  clic droit pour parer, E pour la spéciale (elle vise le curseur, comme
  l'attaque), R pour l'ultime.
- Aucune liaison ne sert à deux actions : les cinq tombent sous des doigts
  différents.
- Le stick se lit par rapport à la caméra : pousser vers le haut fait monter le
  héros à l'écran.

**Une action part à l'image où le bouton est pressé**, sans attendre la
musique ni l'image suivante : rien n'est jamais retardé.

**L'appui gardé.** Une pression d'attaque, de spéciale, de dash ou de parade
que l'état du héros refuse est gardée `fenetreDeLAppuiGarde` (0,2 s, plafond
`fenetreMaximaleDeLAppuiGarde`, 0,3 s), en secondes de l'image, arrêt sur image
compris. Elle part à la première image où l'état la permet, à la fin du pas du
héros ; au-delà de la fenêtre, elle est perdue.

- Un seul appui est gardé, le dernier pressé : il remplace celui qui attendait.
- Toute action qui part efface l'appui gardé, le dash et la parade compris : un
  appui plus ancien ne part jamais après une pression plus récente. La chute,
  la relance et les entrées coupées l'effacent aussi.
- L'ultime non chargé n'est jamais gardé.
- L'appui gardé est jugé sur le temps à l'instant où il a été pressé, pas à
  celui où il part : il porte le bonus, la charge de l'ultime et le temps de la
  parade ou du dash de sa pression. Pressé sur le temps et parti à côté, il
  garde son bonus ; pressé à côté et parti sur le temps, il n'en gagne pas. Il
  ne s'annonce qu'en partant.
- Pressé pendant un dash, un dash est gardé et part à sa fin.
- Sans visée à la souris, une attaque gardée s'aimante quand elle part.
- **À revoir à la démo** : la fiche disait « un dash ou une parade qui part
  efface l'appui gardé » ; toute action qui part l'efface, pour qu'une parade
  gardée pendant un dash ne coupe pas l'attaque pressée juste après.

**L'animation suit l'automate et ne retarde rien.** Le héros joue chaque geste
sur son corps à squelette (« Les modèles », « Le héros sur son squelette ») :
l'état du héros et le temps passé dedans donnent l'instant de l'animation, et
le passage d'un geste à un autre est un fondu qui commence à l'image de la
pression. L'automate a déjà changé d'état : le dash et la parade coupent
n'importe quelle animation à l'image où ils sont pressés, et aucune animation
ne fait attendre une action. Les durées, les portées, les dégâts et les
fenêtres de coup sont ceux de l'automate, avec et sans animation.

**La course.** Le stick, borné à sa course, donne la vitesse de marche
(`vitesseDeMarche`, 7,5 m/s). La vitesse monte en ligne droite jusqu'à celle du
stick en `dureeDeLaMontee` (0,05 s), et retombe à zéro, stick lâché, en
`dureeDeLArret` (0,04 s), toutes deux sous `dureeMaximaleDeLaMonteeEtDeLArret`
(0,1 s). Le chemin d'un pas est l'aire exacte sous la vitesse : le même à toute
cadence. Le héros marche libre et pendant la récupération de la parade ; toute
autre action part d'une vitesse nulle.

**L'attaque est une suite de trois coups.** Sans genre d'arme (« L'arme portée
change l'attaque »), chaque pression lance un coup de `suiteDeLAttaque`, chacun
avec son élan, son coup, sa récupération, sa portée, son demi-angle, ses dégâts,
son avancée et sa ligne d'impact :

| coup | élan + coup + récupération | portée, demi-angle | dégâts | avancée | force |
|---|---|---|---|---|---|
| le premier | 0,06 + 0,08 + 0,18 s | 1,8 m, 60° | 15 points | 0,5 m | coup (repousse) |
| le deuxième | 0,06 + 0,08 + 0,2 s | 1,8 m, 60° | 15 points | 0,5 m | coup (repousse) |
| le troisième | 0,12 + 0,1 + 0,3 s | 1,8 m, 60° | 30 points | 0,9 m | coup fort (projette) |
| le coup de dash | 0,04 + 0,08 + 0,2 s | 1,8 m, 60° | 20 points | 1,2 m | coup (repousse) |

- **Quel coup part.** À la pression : pendant le dash, ou dans les
  `fenetreDuCoupDeDash` (0,15 s) qui suivent sa fin, le coup de dash ; pendant la
  récupération d'un coup de la suite, ou dans les `delaiDeLaSuite` (0,35 s) qui
  suivent sa fin (naturelle, ou abrégée par le stick), le coup suivant ; après
  le troisième, le premier ; sinon, le premier. Le coup de dash, un dash, une
  parade, une spéciale ou un ultime ramènent la suite au premier coup.
- **Les dégâts.** 15 + 15 + 30 = 60, la vie du pillard (`ReglagesDeLEnnemi.asset`) :
  une suite entière hors du temps l'abat, deux coups non.
- Elle part quand le héros est libre, pendant la récupération d'un coup, ou
  pendant le dash, qu'elle coupe (le coup de dash).
- Chaque coup passe par l'élan, puis le coup, puis la récupération, avant de
  rendre le héros libre.
- **L'avancée.** Pendant l'élan, le héros avance de l'avancée du coup, en ligne
  droite dans la direction du coup ; il s'arrête contre le corps d'une cible et
  contre les bords. Aucune avancée ne dépasse `avanceeMaximale` (1,5 m). Pendant
  le coup, il est planté.
- Chaque coup ne touche que pendant son coup, chaque cible une fois. La zone
  touchée est une part de disque devant le héros (portée, demi-angle) : le corps
  de la cible compte, et une cible collée au héros est toujours touchée.
- Elle est refusée (et gardée) pendant l'élan et le coup, pendant la parade et
  pendant la récupération de la parade.
- Un mouvement du stick pendant la récupération rend la main aussitôt.
- Sa direction : la visée de la souris, sinon le stick, sinon le regard du
  héros.
- **L'aimantation.** Sans visée à la souris, le coup tourne vers la cible
  touchable la plus proche à moins de `porteeDeLAimantation` (3,5 m) et à moins
  de `demiAngleDuConeDAimantation` (35°) de l'axe du stick (ou du regard), de
  `angleDAimantation` au plus (35°, plafond `angleMaximalDAimantation`, 45°). Hors
  du cône, rien ne tourne ; l'aimantation ne déplace jamais le héros, qui
  n'avance que de l'avancée du coup.
- Tous ces chiffres sont des points de départ, à régler au banc. Chaque coup de
  la suite et le coup de dash jouent leur propre geste quand le corps du héros le
  porte (`attaque`, `attaque-2`, `attaque-3`, `coup-de-dash`, « Les gestes d'un
  héros ») ; sinon ils jouent `attaque`, chacun à ses durées. Brandr n'a pas
  encore les trois derniers : ses quatre coups jouent `attaque`.
- **À revoir à la démo** : les lignes d'impact des coups 2 et 3 et du coup de
  dash (« Les impacts ») ; la suite qui repart du premier coup après une
  spéciale ou un ultime ; la spéciale (25 points), plus faible que le troisième
  coup (30 points).

**L'arme portée change l'attaque.** Le genre de l'arme que le héros porte
(« Le butin », « Les genres d'arme ») donne l'élan, le coup, la récupération,
la portée, le demi-angle et les dégâts de l'attaque, et dit si elle enchaîne.
**Cette règle est gelée hors du build** : elle reste dans le code, avec ses
tests, mais le fichier d'objets du jeu ne déclare aucun genre et aucun objet n'en
nomme. Dans le jeu, les cinq armes frappent donc comme le héros sans arme, avec
la suite de trois coups et le coup de dash de `ReglagesDuHeros.asset` (« L'attaque
est une suite de trois coups »). Les genres ci-dessous sont ceux du fichier
d'objets à genres, gardé hors du build (`ObjetsAGenres.txt`), sur lequel ses
tests se jouent :

- **Sans arme, ou avec une arme qui ne nomme aucun genre** (dans le jeu, les
  cinq : la masse de ferraille, le pic à ressort, la lance à bobine, la faux à
  câble et la hache du grand ampli), l'attaque est la suite de
  `ReglagesDuHeros.asset`, sans rien changer : c'est la taille, qui enchaîne ;
  pressée à chaque temps, elle porte un coup par temps.
- **Un genre garde un seul coup** : chaque pression rejoue le coup du genre,
  sans avancée, même pendant le dash (il n'a pas de coup de dash), avec la ligne
  d'impact du premier coup de la suite.
- **L'estoc** (la lance à bobine, le pic à ressort) pique : un coup court,
  étroit et long, 0,04 + 0,06 + 0,09 s, 3 m, 12° de part et d'autre, 6 points.
  Il enchaîne : deux coups par temps.
- **La masse** (la masse de ferraille) écrase : un élan qui se voit, un coup
  large et lourd, 0,26 + 0,12 + 0,38 s, 2,2 m, 80°, 22 points. Elle
  **n'enchaîne pas** : pendant sa récupération, ni l'attaque ni la spéciale ne
  partent, et un mouvement ne l'abrège pas ; le héros y reste planté. Le dash,
  la parade et l'ultime en sortent, comme de la spéciale. Pressée à chaque
  temps, une pression sur deux est refusée : un coup tous les deux temps, et
  entre deux coups la place d'un dash ou d'une parade.
- **L'attaque se fige à la pression** : ses sept données et l'effet de dégâts
  porté sont ceux de la pression. Changer d'arme sur le seuil en plein coup ne
  change pas ce coup ; la pression suivante prend l'arme portée.
- Le temps ne change pas : le même jugement à la pression, le même bonus, aucun
  malus hors du temps. Seul le temps récompense : un coup d'estoc pressé sur le
  contretemps part entier, sans bonus, sans charger l'ultime ni monter le combo.
- Le dash, la parade, la spéciale et l'ultime ne changent pas avec l'arme.
- **À revoir à la démo** : l'arme vient du butin, pas d'un choix avant la run ;
  la spéciale et l'ultime sont les mêmes pour toutes les armes ; le contretemps
  n'est pas récompensé à l'estoc ; tous les chiffres. Une attaque coupe le dash :
  une masse, un dash puis une masse pressés très vite peuvent rendre deux coups
  de masse en moins de deux temps. Ces trois points ne se jouent que sur le
  fichier à genres : le jeu n'a ni estoc ni masse.
- **Ce que le propriétaire essaie manette en main**, dans le build figé (une
  sensation ne se prouve pas par une commande) : prendre les portes « arme »,
  nettoyer une salle avec chacune des armes, et dire si l'attaque est la même
  quelle que soit l'arme, la suite de trois coups, et si l'effet
  de l'arme (les dégâts, le dash, l'ultime) se sent sans que l'attaque change.
  Les genres (l'estoc en croches, la masse un temps sur deux) ne se jouent pas
  dans ce build ; le scénario de capture « armes » les montre, relié au fichier
  à genres.

**Le dash**

- Il s'enchaîne sur lui-même : pressé à la fin d'un dash, le suivant repart
  aussitôt.
- Il part de tout état sauf d'un dash : il est refusé pendant un dash, et alors
  gardé (« L'appui gardé ») : il part à la fin du dash. Il n'y a pas de
  recharge.
- **Sa traînée** est un effet du héros (« Les effets du héros sont plafonnés ») :
  une bande plate de `largeurDeLaTraineeDuDash` (0,6 m), du point d'où le dash est
  parti jusqu'au héros, puis jusqu'où le dash s'est arrêté, même coupé. Pleine
  pendant le dash, elle s'éteint en `dureeDeLaTraineeDuDash` (0,2 s).
- Il coupe toute attaque à toutes ses phases : l'attaque, la spéciale et
  l'ultime, élan et coup compris. Le coup coupé ne touche plus personne. Il
  coupe aussi la parade et sa récupération.
- Sa direction se fige à la pression : le stick, sinon le regard.
- Il parcourt sa distance en sa durée : `distanceDuDash` (3,6 m) plus l'effet de
  dash porté (« Ce que le héros porte »), figée à la pression, dans la même
  `dureeDuDash` (0,14 s).
- Pendant le dash seulement, le héros traverse les corps des cibles (le
  mannequin, l'ennemi), jamais les bords de l'arène.

**La parade**

- Elle part quand le héros est libre, ou pendant toute attaque, qu'elle coupe à
  toutes ses phases : l'attaque, la spéciale et l'ultime, élan et coup compris.
  Le coup coupé ne touche plus personne.
- Elle est refusée pendant un dash, pendant la parade et pendant sa
  récupération ; refusée, elle est gardée (« L'appui gardé »).
- Le héros reste planté et bloque pendant la durée de la parade. Vient ensuite
  la récupération de la parade : le héros y marche mais ne bloque plus, et
  l'attaque comme une nouvelle parade attendent sa fin. Un mouvement ne l'abrège
  pas ; seul le dash la coupe. La parade ne se répète donc pas sans pause.
- La parade et le dash retiennent le temps du morceau de leur dernière pression
  quand elle était sur le temps (« Le jugement du temps ») : c'est lui que le coup
  de l'ennemi compare au sien (« La défense »). Ils retiennent aussi le morceau où
  elle a été pressée : quand le jeu change de morceau (« Le morceau du boss »), ce
  temps ne vaut plus rien, et ni la parade ni le dash d'avant ne renvoient ou ne
  traversent un coup du nouveau morceau.

**Les cinq actions.** L'attaque, le dash, la parade, la spéciale et l'ultime.
Ce tableau dit, pour chaque état du héros, celles qui partent ; les autres sont
refusées et ne font rien sur l'instant : refusées par l'état, elles sont gardées
(« L'appui gardé ») et partent à la première image où la ligne de l'état suivant
dit « oui », dans la fenêtre. Il vaut pour les trois armes ; seule la
récupération de l'attaque change avec elle. Les trois coups de la suite et le
coup de dash suivent les lignes de l'attaque. `CinqActionsTests` le garde, case
par case, pour chaque arme.

| état du héros | attaque | spéciale | dash | parade | ultime (chargé) |
|---|---|---|---|---|---|
| libre | oui | oui | oui | oui | oui |
| élan ou coup de l'attaque | non, gardée | non, gardée | oui, la coupe | oui, la coupe | oui, la coupe |
| récupération de l'attaque (taille ou estoc) | oui : sans genre, le coup suivant de la suite | oui | oui | oui | oui |
| récupération de la masse | non, gardée | non, gardée | oui, la coupe | oui, la coupe | oui, la coupe |
| dash | oui, le coupe : coup de dash | oui, le coupe | non, gardé | non, gardée | oui, le coupe |
| parade, ou sa récupération | non, gardée | non, gardée | oui, la coupe | non, gardée | oui, la coupe |
| élan ou coup de la spéciale | non, gardée | non, gardée | oui, la coupe | oui, la coupe | oui, la coupe |
| récupération de la spéciale | oui | non, gardée | oui | oui | oui |
| élan ou coup de l'ultime | non, gardée | non, gardée | oui, le coupe | oui, le coupe | non : il s'est vidé |
| récupération de l'ultime | oui | oui | oui | oui | non : il s'est vidé |

Un coup coupé ne touche plus personne.

**La spéciale**

- Plus lente et plus large que l'attaque : un élan plus long, qui se lit, puis
  son coup, puis sa récupération. Le héros reste planté pendant les trois ; un
  mouvement n'abrège pas sa récupération.
- Elle touche pendant son coup, chaque cible une fois, dans une part de disque
  devant le héros : `porteeDeLaSpeciale`, `demiAngleDeLaSpeciale`.
- Elle ne s'enchaîne pas sur elle-même : une nouvelle spéciale attend la fin de
  sa récupération. L'attaque, le dash, la parade et l'ultime en sortent.
- Sa direction : la visée de la souris, sinon le stick, sinon le regard.

**L'ultime**

- **Il ne se charge que par les gestes sur le temps.** Chaque geste accepté et
  jugé sur le temps (l'attaque, le dash, la parade, la spéciale) ajoute
  `chargeParGesteJuste` à sa charge, jusqu'à la charge qu'il faut. Un geste
  hors du temps ne change pas la charge ; un coup reçu non plus ; sans morceau
  qui joue, rien ne la charge.
- **La charge qu'il faut** est `chargeMaximaleDeLUltime` moins l'effet
  d'ultime porté (« Ce que le héros porte »), jamais sous un cran.
- **Il ne part qu'avec la charge qu'il faut, et se vide en partant.** Pressé
  avant, il est refusé. Un ultime sur le temps ne se recharge pas lui-même.
- **Changer d'objet ne fait pas perdre une charge acquise.** Une charge qui
  dépasse ce qu'il faut (7 crans quand un objet en fait demander 6) rend
  l'ultime prêt ; un objet retiré ne baisse pas la charge, l'ultime attend
  seulement qu'elle atteigne ce qu'il faut de nouveau.
- Il part de tout état, et coupe ce qu'il interrompt. Pendant son élan et son
  coup, ni l'attaque, ni la spéciale, ni un second ultime ne partent : seuls le
  dash et la parade le coupent, à l'image de leur pression. L'ultime coupé ne
  touche plus personne, son onde s'éteint à cette image, et sa charge ne
  revient pas : il s'est vidé en partant. Le geste qui le coupe charge comme
  tout geste : un cran s'il est sur le temps. Un mouvement abrège sa
  récupération.
- Il touche pendant son coup, chaque cible une fois, tout autour du héros,
  jusqu'à `rayonDeLUltime`.
- Il sonne une fois quand il part : la banque `ultime` du Studio.

**Le temps leur donne le même bonus qu'à l'attaque.** Pressée sur le temps, la
spéciale ou l'ultime porte ses dégâts × (1 + `bonusDeDegats`) ; hors du temps,
ses dégâts entiers, sans malus.

**La jauge de l'ultime**, sous la jauge de vie : le mot « Ultime », puis un cran
par cran de la charge qu'il faut (8 sans objet, 6 avec un objet de −2 crans) ;
quand ce compte change, les crans se refont. Un cran chargé prend
`couleurDUnCranCharge`, un cran vide `couleurDUnCranVide`. À plein, tous prennent
`couleurDeLUltimePret`, et le mot « prêt » s'écrit après le dernier cran montré.
Sa place à l'écran est celle de `chargeMaximaleDeLUltime` crans, la plus
longue : ce qui l'évite ne bouge pas avec l'équipement. Ses couleurs sont
froides, jamais celle du danger. Sa toile est fabriquée au démarrage.

**Ce que le héros porte change ses gestes.** Le héros lit les effets que le cœur
calcule de son équipement, chacun borné par son plafond du fichier des objets
(« Le butin », « Les effets ») :

- `degats` s'ajoute aux dégâts de chaque coup de l'attaque (chaque coup de la
  suite et le coup de dash, ou le coup de l'arme portée, « L'arme portée change
  l'attaque »), avant le bonus du temps : avec +3 points, le premier coup sans
  arme vaut 18 hors du temps et 27 sur le temps ; dans le jeu, au premier coup,
  la masse de ferraille, qui ne nomme aucun genre, vaut 15 + 2 = 17, la lance à
  bobine 15 + 4 = 19 et la hache du grand ampli, légendaire, 15 + 5 = 20 ;
  avec le fichier à genres, la masse vaut 22 + 4 = 26, et 39 sur le temps, et la
  lance à bobine 6 + 2 = 8, et 12 sur le temps. La spéciale et l'ultime ne
  changent pas ;
- `dash` s'ajoute à la distance du dash, parcourue dans la même durée : avec
  +1 m, 4,6 m en 0,14 s ; avec le harnois des tempêtes, légendaire, +1,5 m,
  5,1 m (3,6 + 1,5) ;
- `ultime` retire des crans à la charge qu'il faut : avec −2 crans, l'ultime
  part à 6 et la jauge montre 6 crans ; avec l'œil du haut-parleur, légendaire,
  −3 crans, il part à 5 (8 − 3).

Les plafonds : +5 points, +1,5 m, −3 crans ; trois objets de +3 points font un
premier coup de 20, pas de 24, et la hache (+5) avec le croc de fonte (+2) font
20, pas 22. Un légendaire porte à lui seul le plafond de son effet. Le hors-temps n'est
jamais puni : un effet s'ajoute pareil sur le temps, hors du temps et sans
morceau. Un objet équipé compte dès le geste suivant. Le genre de l'arme portée
change l'attaque (« L'arme portée change l'attaque ») ; avec le fichier à
genres, masse de ferraille, peau à clous et croc de fonte font un coup de
22 + 5, pas de 22 + 10. **Sans objet, chaque chiffre du héros est celui de
`ReglagesDuHeros.asset`.**

**Les effets du héros sont plafonnés.**

- **La trace du coup** est la part de disque que l'attaque va toucher, devant
  le héros, à la portée et au demi-angle du coup figé à la pression (« L'arme
  portée change l'attaque ») : un éventail court pour chaque coup de la suite et
  le coup de dash, sans arme et avec chacune des cinq armes du jeu (1,8 m, 60°) ;
  avec le fichier à genres, un trait fin et
  long à l'estoc (3 m, 12°), un large éventail à la masse (2,2 m, 80°).
  Elle s'ouvre pendant l'élan, du héros jusqu'à la portée, reste entière pendant
  le coup, et s'éteint à la récupération ou quand le coup est coupé (le dash, la
  parade, l'ultime). L'élan de la masse se lit donc aussi au sol.
- L'éventail de la spéciale est la part de disque qu'elle va toucher : il
  s'ouvre pendant l'élan, du héros jusqu'à la portée, et reste entier pendant
  le coup. L'onde de l'ultime est le bord du disque qu'il va toucher : un
  anneau large de `epaisseurDeLOnde`, qui grandit pendant l'élan jusqu'au
  rayon de l'ultime et y reste pendant le coup. Un anneau, pas un disque
  plein : il se voit de loin sans couvrir le sol.
- La traînée du dash (« Le dash ») se dessine comme eux, à la même hauteur, de la
  même matière et de la même couleur, sous le même plafond d'opacité.
- **La traînée de lame.** Chaque coup de la suite et le coup de dash laissent
  un ruban plat à `hauteurDeLaLame` (1 m) au-dessus des pieds du héros, large
  de `largeurDeLaTraineeDeLame`, le long du chemin de la pointe : pendant la
  fenêtre du coup, la pointe va de l'angle et du rayon de départ du coup à son
  angle et son rayon d'arrivée (l'angle compté depuis la droite du héros, 90°
  devant lui). Le premier coup balaie de la droite vers la gauche, le deuxième
  en sens inverse, le troisième plus large, le coup de dash droit devant, de
  près vers loin. Elle est menée par l'automate, le coup figé à la pression,
  jamais par un os. Son opacité croît de la queue à la pointe ; à la fin de la
  fenêtre, ou quand le coup est coupé, elle s'éteint en
  `dureeDeLaTraineeDeLame` (0,12 s), en temps de l'image. Son rayon ne dépasse
  jamais `tailleMaximaleDesEffets`.
- **Les éclats.** Chaque cible que touche un coup de la suite ou le coup de
  dash fait partir ses éclats par cible (6, 6, 12 et 8), de son bord du côté du
  héros, dans le sens du coup, répartis sans hasard dans `ouvertureDesEclats`
  de part et d'autre, à `vitesseDesEclats`, de `tailleDUnEclat` (sous
  `tailleMaximaleDUnEclat`) ; le coup entier n'en fait jamais partir plus de
  `eclatsMaximauxParCoup` (16), et jamais plus de `eclatsVivantsMaximaux` ne
  vivent ensemble : au-delà, le plus vieux laisse sa place. Ils s'éteignent en
  `dureeDesEclats` (0,25 s), en temps de l'image, sans allocation à chaque
  coup. La spéciale et l'ultime n'en font pas partir.
- La traînée de lame est à l'or du héros (`couleurDeLaLame`), les éclats à sa
  braise (`couleurDesEclats`), jamais dans la famille du vert, sous
  `opaciteMaximaleDesTraces` (0,4). Leur matière (`Rendu/TraineeEtEclats.mat`,
  `matiereDesTraces`) est transparente et se dessine avant celle du danger :
  une zone sous une traînée la recouvre et garde sa teinte.
  `LisibiliteDuLieuTests` le mesure sur la photo de la première salle : la
  zone pleine d'un pillard, sous la traînée et les éclats au plus fort, garde
  son contraste au seuil de l'ambiance, et ses pixels sous les traces gardent
  la teinte du danger ; la matière passée après le danger est vue. Le tempo ne
  change rien à ces effets.
- **En taille** : aucun effet ne se dessine au-delà de
  `tailleMaximaleDesEffets`, quelle que soit la portée du coup.
- **En opacité** : aucun effet n'est plus opaque que
  `opaciteMaximaleDesEffets`.
- **Ils ne masquent jamais une attaque ennemie.** Ils se dessinent à
  `hauteurDesEffets` au-dessus des pieds du héros, plus bas que la zone du
  danger de chaque type d'ennemi et du boss, avec une matière (`Rendu/EffetDuHeros.mat`)
  dessinée avant celle du danger, dans une couleur froide (`couleurDesEffets`).

**La vie**

- Le héros commence avec ses points de vie. Un coup reçu en retire ses dégâts,
  sans descendre sous zéro ; le héros touché s'éclaire en blanc le temps de son
  éclair, et la caméra tremble de la ligne du coup reçu (« Les impacts »).
- **Sous « coups lourds »** (« Les contraintes »), un coup qui retire de la vie
  en retire un point de plus : sur les 5 points du héros, un coup de contact ou
  de tireur en coûte 2 au lieu de 1, un coup de lourd 3 au lieu de 2. Un coup
  paré, renvoyé ou traversé ne coûte toujours rien. La run donne ce chiffre au
  héros à son départ et le lui retire à sa clôture (`ControleDuHeros.Contraintes`) :
  hors d'une run, contre le mannequin ou le boss du cercle, un coup coûte ses
  points.
- À zéro point de vie, le héros tombe : il l'annonce une seule fois, et ne
  reçoit plus de coup.
- **La chute se voit.** Tombé, le héros ne marche plus et ses pressions ne font
  rien ; le combat autour de lui est suspendu (« Les ennemis », état suspendu),
  que la pause soit ouverte ou non ; la jauge montre toutes ses marques
  éteintes, et l'écran de mort s'ouvre (« La mort et la relance »). Le héros
  retient qui a porté le dernier coup reçu, si celui qui frappe le dit.
- **La vie ne remonte que par la relance et par la halte.** Le héros qui entre
  dans la halte d'une run retrouve tous ses points de vie, à l'image de la porte
  (`Soigner`), sans que l'ultime, ses compteurs ou sa place changent ; le héros
  tombé ne se soigne pas. Sous « halte sèche », la halte ne rend que 2 points,
  sans dépasser la vie de départ : un héros à 1 point en a 3. Rien d'autre ne
  soigne : aucun autre chemin ne rend un point de vie.
- La jauge de vie, en haut à gauche de l'écran, porte une marque carrée par
  point de vie de départ. Une marque est d'un bleu glacier
  (`couleurDUnPointDeVie`) tant que son point reste, et d'un bleu sombre à demi
  transparent (`couleurDUnPointPerdu`) une fois perdu. Ses deux couleurs sont
  froides, jamais celle du danger. Sa toile est fabriquée au démarrage, jamais
  posée dans la scène. `JaugeDeVieTests` le prouve.
- La jauge porte son mot : « Vie », à la marge du coin, à la hauteur d'une
  marque et centré sur elles, dans une place de `largeurDuMotVie` pixels. La
  première marque commence `ecartDuMotVie` pixels après cette place. Le mot est
  de la couleur froide `couleurDuMotVie`, de la taille `tailleDuMotVie`. Il
  n'est pas une marque : les marques gardent leur taille, leur écart et leurs
  couleurs, et le compte des marques allumées ne le voit pas.

**Le temps.** Un pas de temps plus long qu'une phase ne la fait pas durer : ce
qui dépasse passe à la suivante. Les durées du héros sont en secondes de jeu.
Les durées du héros ne lisent jamais la musique : le jugement d'un geste lit
l'horloge audio (« Le jugement du temps »), et il ne change ni les phases, ni
les distances, ni le moment où une action part.

**Un coup porté**

- Chaque coup a son poids : les deux premiers coups de la suite claquent court,
  le troisième et la spéciale pèsent, l'ultime secoue tout. Chacun rend la ligne
  d'impact de son tableau (« Les impacts ») : un coup de la suite ou le coup de
  dash, celle du coup figé à sa pression.
- **Il s'entend en deux temps.** À l'image où le coup part, qu'il touche ou
  non, le sifflement de sa lame ; à l'image où il touche, son claquement. Chaque
  coup a son claquement et son repli, dans sa ligne d'impact (« Les impacts »),
  et son sifflement dans sa ligne de son (« Les sons des coups »). L'ultime n'a
  pas de sifflement : il garde sa seule banque.
- Il arrête l'image : le temps du héros ne passe plus. Deux coups de suite ne
  s'additionnent pas, et une pression acceptée lève l'arrêt : aucun impact ne
  freine une action.
- **L'arrêt est partagé.** Le corps de chaque cible touchée se fige l'arrêt de
  la ligne du coup (sous `arretSurImageMaximal` ; aucun si la ligne n'arrête
  pas l'image), à partir de l'image du coup : il ne marche pas, ne décide
  aucune attaque, et son recul ne commence qu'à la fin de l'arrêt. L'arrêt fige
  le corps, jamais l'horloge de ses attaques : un ennemi en annonce garde son
  geste d'annonce et sa zone, lus sur l'horloge audio, et frappe sur son temps.
  Une pression acceptée lève l'arrêt du héros, pas celui de la cible ; un
  nouveau coup relance l'arrêt de la cible sans l'additionner. Le mannequin et
  le boss ne bougent pas sous les coups : l'arrêt n'y change rien.
- Il fait trembler la caméra, sans hasard, jamais au-delà de son amplitude, et
  le tremblement s'éteint jusqu'à zéro. L'image du coup cogne : le premier
  écart de la caméra est toute l'amplitude, quelle que soit la cadence.
- **La secousse dirigée.** Un coup porté (un coup de la suite, le coup de
  dash, la spéciale, l'ultime) fait cogner la caméra dans le sens du coup : son
  premier écart va dans le sens du héros vers la première cible touchée, vu à
  l'écran, puis elle oscille sur cet axe et s'éteint. Son amplitude et sa durée
  restent celles de la ligne, sous leurs plafonds. Le coup bloqué, le coup
  renvoyé et le coup reçu gardent un tremblement sans sens, qui tourne dans le
  plan de l'écran. `SecousseDirigeeTests` le prouve avec la caméra de l'arène,
  dans quatre sens.
- Il allume un éclat blanc atténué au bord du premier corps touché.
- Il rend son impact une fois, à l'image où il touche pour la première fois :
  un ultime qui touche trois cibles ne s'arrête pas trois fois. Chaque cible
  touchée compte un coup porté.
- Le temps ne change rien : un coup hors du temps a la même ligne qu'un coup
  sur le temps.
- Le mannequin touché s'éclaire en blanc le temps de son éclair.
- Aucun de ces effets ne prend la couleur du danger.

**Les impacts.** Chaque coup que le héros porte, bloque, renvoie ou reçoit a sa
ligne dans `ReglagesDuHeros.asset`. Une case qui dit « aucun » est une valeur
réglée (`sansArret`, éclat `Aucun`), pas un oubli. Aucun arrêt ne dépasse
`arretSurImageMaximal` (0,12 s), aucune secousse
`amplitudeMaximaleDuTremblement` (0,3 m), aucun éclat `tailleMaximaleDesEffets`
(6 m) : une ligne réglée au-delà est ramenée au plafond. Toutes les secousses
tournent à `frequenceDuTremblement`. L'éclat est blanc, d'opacité 0,35
(`Rendu/Eclat.mat`, sous `opaciteMaximaleDesEffets`). Le son part à l'image du
coup, de la banque du Studio de sa ligne, à son volume et à sa hauteur (1, la
hauteur enregistrée). Tant que cette banque n'a aucun clip, la ligne joue son
repli, à son volume et à la hauteur du repli ; une ligne « sans repli » dont la
banque est vide reste muette, et le journal le dit une fois. Le troisième coup
et la spéciale claquent de `impact_lourd`, le coup de dash de `coup_de_dash` :
le Studio les a livrées, et aucun ne joue plus son repli, `impact`, qui reste
dans la donnée pour un son qu'on refait. Le volume de la ligne multiplie le
niveau des coups, et chaque son de coup passe au-dessus de la musique (« Le
mixage »).

Chaque ligne dit aussi sa force (`force`), que le coup porte jusqu'à l'ennemi
qu'il touche, avec son sens : au sol, du héros vers l'ennemi, à l'image du
coup. Les deux premiers coups de la suite et le coup de dash sont des coups
(`Coup`, ils repoussent) ; le troisième coup, la spéciale et l'ultime sont des
coups forts (`CoupFort`, ils projettent). Ce que chaque ennemi en fait est à « Les ennemis ». Les
coups que le héros ne porte pas se déclarent sans force (« aucune ») : le coup
renvoyé étourdit l'ennemi, comme il l'a toujours fait (« La défense »). Le
tempo ne change pas la force : un coup hors du temps porte la même qu'un coup
sur le temps.

Une ligne de coup (`Coup`) dit aussi sa part du recul (`partDuRecul`) : la part
du recul du type touché qu'elle lui donne, jamais au-delà de
`partMaximaleDuRecul` (2) ; une part réglée au-delà est ramenée au plafond. La
part est sans objet (0) pour un coup fort et un coup sans force. Une ligne de
coup sans part n'est pas réglée.

| coup | arrêt sur image | secousse | éclat | son | force | part du recul |
|---|---|---|---|---|---|---|
| le premier coup de la suite (`suiteDeLAttaque[0].impact`) | 0,05 s | 0,08 m en 0,12 s | 0,6 m, 0,12 s, sur la cible | `impact`, volume 0,8, hauteur 1, sans repli | coup | 1 |
| le deuxième coup (`suiteDeLAttaque[1].impact`) | 0,05 s | 0,08 m en 0,12 s | 0,6 m, 0,12 s, sur la cible | `impact`, volume 0,8, hauteur 1,08, sans repli | coup | 1,2 |
| le troisième coup (`suiteDeLAttaque[2].impact`) | 0,08 s | 0,16 m en 0,18 s | 0,9 m, 0,14 s, sur la cible | `impact_lourd`, volume 1, hauteur 1, repli `impact` à 0,85 | coup fort | sans objet |
| le coup de dash (`coupDeDash.impact`) | 0,06 s | 0,1 m en 0,14 s | 0,7 m, 0,12 s, sur la cible | `coup_de_dash`, volume 0,9, hauteur 1, repli `impact` à 0,95 | coup | 1,6 |
| la spéciale (`impactDeLaSpeciale`) | 0,09 s | 0,18 m en 0,2 s | 0,9 m, 0,16 s, sur la cible | `impact_lourd`, volume 1, hauteur 0,95, repli `impact` à 0,85 | coup fort | sans objet |
| l'ultime (`impactDeLUltime`) | 0,12 s | 0,3 m en 0,3 s | 1,2 m, 0,2 s, sur la cible | `impact`, volume 1, hauteur 0,7, sans repli | coup fort | sans objet |
| le coup bloqué (`impactDuCoupBloque`) | 0,03 s | 0,05 m en 0,1 s | 0,4 m, 0,1 s, sur le héros | `parade`, volume 0,8, hauteur 1, sans repli | aucune | sans objet |
| le coup renvoyé (`impactDuCoupRenvoye`) | 0,1 s | 0,2 m en 0,2 s | 0,9 m, 0,16 s, sur l'ennemi | `parade`, volume 1, hauteur 1,2, sans repli | aucune : l'étourdissement | sans objet |
| le coup reçu (`impactDuCoupRecu`) | aucun | 0,25 m en 0,25 s | aucun : l'éclair blanc | `coup_recu`, volume 1, hauteur 1, sans repli | aucune | sans objet |

**Les sons des coups.** Chaque coup de la suite, le coup de dash et la spéciale
font partir le sifflement de leur lame à l'image où le coup part, qu'il touche
ou non : l'appui gardé à l'image où il part, l'appui perdu jamais. L'ultime n'en
a pas : il garde sa seule banque. Un coup qui touche fait donc entendre son
sifflement, puis son claquement. Le temps ne change aucun de ces sons : un coup
hors du temps sonne comme un coup sur le temps, et le geste juste garde son
seul son, `geste_juste`, en plus du sifflement du coup, qui est le son du coup
et non celui du temps (« Le jugement du temps »). Chaque ligne de son dit sa
banque, son volume, sa hauteur et son repli, dans `ReglagesDuHeros.asset` ; elle
joue comme une ligne d'impact : sa banque, à sa hauteur, dès qu'elle a un clip ;
sinon son repli, à la hauteur du repli et au volume de la ligne. Sans repli, la
ligne est muette et le journal le dit une fois (`STUDIO : banque de sons vide, le
coup reste muet : <banque>, sans repli`, ou `…, repli vide : <repli>`). Aucune ne part au-delà de
`volumeMaximalDUnSon` (1), ni hors de `hauteurMinimaleDUnSon` (0,5) et
`hauteurMaximaleDUnSon` (2), repli compris : une valeur au-delà est ramenée au
plafond. `sifflementsDEmpruntMuets` (« non ») rend muet un sifflement dont la
banque est vide, au lieu de son repli. Une ligne non réglée reste muette, et le
héros le dit au journal à son démarrage. Le son de l'ennemi touché et celui de
l'ennemi qui tombe sont dits à « Les ennemis ».

| son | volume | hauteur | banque | repli |
|---|---|---|---|---|
| le sifflement du premier coup de la suite (`suiteDeLAttaque[0].sifflement`) | 0,33 | 1 | `lame` | `dash` à 1,5 |
| le sifflement du deuxième coup (`suiteDeLAttaque[1].sifflement`) | 0,33 | 1,08 | `lame` | `dash` à 1,6 |
| le sifflement du troisième coup (`suiteDeLAttaque[2].sifflement`) | 0,42 | 0,85 | `lame` | `dash` à 1,2 |
| le sifflement du coup de dash (`coupDeDash.sifflement`) | 0,37 | 1,15 | `lame` | `dash` à 1,7 |
| le sifflement de la spéciale (`sifflementDeLaSpeciale`) | 0,42 | 0,8 | `lame` | `dash` à 1,1 |
| l'ennemi touché (`sonDeLEnnemiTouche`) | 0,38 | 1 | `ennemi_touche` | sans repli |
| l'ennemi qui tombe (`sonDeLEnnemiTombe`) | 0,9 | 1 | `ennemi_tombe` | `impact` à 0,6 |

Les cinq banques du combat (`lame`, `impact_lourd`, `coup_de_dash`,
`ennemi_touche`, `ennemi_tombe`) sont livrées par le Studio : chaque ligne
ci-dessus joue sa banque, aucune ne joue son repli. Leurs volumes sont réglés sur
les clips livrés, au relevé du mixage (« Le mixage », « Les sons du combat
mesurés ») ; les replis restent dans la donnée, pour un son qu'on refait.

`SonsDesCoupsTests` le prouve : chaque ligne de son livrée est réglée, et une
ligne non réglée est une faute nommée, que le héros dit ; chaque coup de la
suite, le coup de dash et la spéciale, lancés dans le vide, font partir un
sifflement et un seul, à l'image où le coup part, au volume et à la hauteur de
sa ligne ; un appui gardé siffle au pas où il part, un appui perdu jamais, et
l'ultime ne joue que sa banque ; sans `lame`, le sifflement joue `dash` à la
hauteur du repli ; chaque ligne joue sa banque livrée, sinon son repli ; une
ligne sans banque ni repli est muette et se dit une fois ; un volume ou une
hauteur au-delà du plafond est ramené ; le champ `sifflementsDEmpruntMuets` fait
taire le sifflement d'emprunt ; le tableau ci-dessus est égal à l'asset, et une
case changée est vue. Pour les claquements, `ImpactsTests.ChaqueCoupClaqueDeSaBanqueQuandElleEstLivreeSinonDeSonRepli`
et `ImpactsTests.UnRepliFauxDansLeTableauEstVu` prouvent qu'une ligne d'impact
joue sa banque ou son repli, et qu'un repli faux dans « Les impacts » est vu ;
`ImpactsTests.ChaqueCoupClaqueDeSaBanqueDuCatalogueLivreSansAucunRepli` prouve
qu'avec le catalogue livré chaque coup claque de sa banque, le troisième coup et la
spéciale de `impact_lourd`, le coup de dash de `coup_de_dash`, et qu'aucun son
parti ne joue un repli.

**Ce que le propriétaire essaie manette en main**, d'un trait, dans le build
figé, cinq minutes (une sensation ne se prouve pas par une commande) :

- courir en cercle, lâcher le stick et repartir : le héros part et s'arrête net,
  sans glisser ;
- devant le mannequin, presser l'attaque trois fois : trois coups différents,
  le héros avance à chacun, le troisième projette ;
- marteler l'attaque sans compter : aucun appui ne se perd, la suite tourne ;
- enchaîner les trois coups, puis dasher au milieu du troisième : il est coupé
  net ; dasher aussi au milieu de la spéciale et de l'ultime, à leur élan comme
  à leur coup ;
- dasher vers un pillard qui arme son coup et presser l'attaque en arrivant :
  un coup de dash, qui glisse jusqu'à lui, la traînée du dash sous sa zone ;
- viser un peu à côté d'un pillard : le coup tourne vers lui ;
- parer en plein élan d'un coup ;
- charger l'ultime sur le temps, le lancer, et en sortir d'un dash au milieu
  de son élan : le héros part tout de suite, l'onde s'éteint, l'ultime est
  dépensé ;
- frapper le mannequin jusqu'à ne plus y penser : les premiers coups claquent
  court, le troisième et la spéciale pèsent, l'ultime secoue tout ;
- entrer dans le cercle et nettoyer la première salle en bloquant, en
  renvoyant et en encaissant : le coup bloqué, le coup renvoyé et le coup
  reçu ne se confondent ni à l'œil ni à l'oreille.

Il dit ce qui claque trop, pas assez, ou freine : chaque chiffre du tableau
des impacts se retouche en mode direct dans la journée. Sur le corps à
squelette, il dit aussi quelle animation traîne, saute, ou ment sur l'instant du
coup : chaque calage et chaque fondu se retouche de même (« Le héros sur son
squelette »).

**Le mannequin** encaisse sans riposter. Au-dessus de lui est écrit son nom
(« Mannequin : frappez-le pour essayer vos gestes ») avant le premier coup et
après la relance. Au premier coup, le nom se tait : ce que vaut chaque coup
s'écrit en chiffre au-dessus de lui, comme sur toute cible (« Les chiffres des
dégâts » : « 15 », « 15 », puis « 30 » doré) ; plus aucune trace du dernier coup
ne s'écrit. Il retient le nombre de coups reçus, ce qu'a valu le dernier et s'il
était sur le temps. La relance remet les compteurs à zéro et réécrit le nom. Le
texte est fabriqué au démarrage du jeu, jamais dans la scène en édition ; sans
réglages posés sur le mannequin, aucun nom ne s'écrit.

**Face à un boss, le mannequin se retire.** À l'image où un boss est engagé, par
son cercle ou par la porte de la run, à la fonderie comme aux Orgues, le mannequin
s'éteint avec son nom (`Mannequin.Retirer`) : il ne se voit plus, ne se touche
plus et ne bloque plus. La remise du boss, donc la relance, le rallume et réécrit
son nom (`Mannequin.Rendre`) ; un mannequin éteint par ailleurs au moment du
retrait reste éteint. En salle, il reste où il est.

Le texte se pose au plus près de son point (à `hauteurDuTexteDuMannequin` au-dessus
du mannequin), dans l'écran et hors des rectangles de l'interface qui se montrent :
le panneau des commandes entier quand il est affiché, sa seule rangée repliée
quand il est replié (pendant le combat de la salle), les deux jauges, la rangée du
combo, les cases de l'équipement quand la scène en a, la carte du butin quand elle se
montre (`CarteDuButin.Rectangle`) et le bandeau, chacun calculé par la
fonction de son écran, jamais d'un chiffre recopié. Le panneau replié ne retient
plus rien : en combat, le texte reste près de son point, au-dessus du mannequin,
même là où le panneau entier se trouvait, au lieu d'être chassé sur la ligne
« Vie ». Il peut toucher un rectangle, jamais le couper, et il ne sort pas de
l'écran ; le nom se lit donc en entier, où que le héros se place. Le coup que le
mannequin retient et la jauge de l'ultime lisent le même jugement, celui de la
pression du coup : un coup « sur le temps » (22 points au premier coup, avec les
réglages livrés, et son chiffre « 22 ») charge l'ultime d'un cran, un coup « hors
du temps » (15 points) ne le charge pas.

### Les réglages du héros

Ces chiffres vivent dans `unity/Assets/Larsen/Heros/ReglagesDuHeros.asset`, et
un test garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| vitesse de marche | `vitesseDeMarche` | 7,5 m/s |
| durée de la montée de la course | `dureeDeLaMontee` | 0,05 s, de l'arrêt à la pleine vitesse |
| durée de l'arrêt de la course | `dureeDeLArret` | 0,04 s, de la pleine vitesse à l'arrêt |
| durée maximale de la montée et de l'arrêt | `dureeMaximaleDeLaMonteeEtDeLArret` | 0,1 s, plafond de la montée et de l'arrêt |
| durée de l'élan du premier coup de la suite | `suiteDeLAttaque[0].elan` | 0,06 s |
| fenêtre où touche le premier coup de la suite | `suiteDeLAttaque[0].coup` | 0,08 s |
| durée de la récupération du premier coup de la suite | `suiteDeLAttaque[0].recuperation` | 0,18 s |
| portée du premier coup de la suite | `suiteDeLAttaque[0].portee` | 1,8 m |
| demi-angle du premier coup de la suite | `suiteDeLAttaque[0].demiAngle` | 60 ° |
| dégâts du premier coup de la suite | `suiteDeLAttaque[0].degats` | 15 points |
| avancée du premier coup de la suite | `suiteDeLAttaque[0].avancee` | 0,5 m |
| éclats par cible touchée du premier coup de la suite | `suiteDeLAttaque[0].eclatsParCible` | 6 |
| angle de départ de la traînée de lame du premier coup de la suite | `suiteDeLAttaque[0].angleDeDepartDeLaLame` | 30 °, depuis la droite du héros |
| angle d'arrivée de la traînée de lame du premier coup de la suite | `suiteDeLAttaque[0].angleDArriveeDeLaLame` | 150 °, depuis la droite du héros |
| rayon de départ de la traînée de lame du premier coup de la suite | `suiteDeLAttaque[0].rayonDeDepartDeLaLame` | 1,4 m du héros |
| rayon d'arrivée de la traînée de lame du premier coup de la suite | `suiteDeLAttaque[0].rayonDArriveeDeLaLame` | 1,4 m du héros |
| échelle du chiffre du premier coup de la suite | `suiteDeLAttaque[0].echelleDuChiffre` | 1 fois la taille d'un chiffre |
| chiffre du premier coup de la suite doré | `suiteDeLAttaque[0].chiffreDore` | non : blanc chaud |
| durée de l'élan du deuxième coup de la suite | `suiteDeLAttaque[1].elan` | 0,06 s |
| fenêtre où touche le deuxième coup de la suite | `suiteDeLAttaque[1].coup` | 0,08 s |
| durée de la récupération du deuxième coup de la suite | `suiteDeLAttaque[1].recuperation` | 0,2 s |
| portée du deuxième coup de la suite | `suiteDeLAttaque[1].portee` | 1,8 m |
| demi-angle du deuxième coup de la suite | `suiteDeLAttaque[1].demiAngle` | 60 ° |
| dégâts du deuxième coup de la suite | `suiteDeLAttaque[1].degats` | 15 points |
| avancée du deuxième coup de la suite | `suiteDeLAttaque[1].avancee` | 0,5 m |
| éclats par cible touchée du deuxième coup de la suite | `suiteDeLAttaque[1].eclatsParCible` | 6 |
| angle de départ de la traînée de lame du deuxième coup de la suite | `suiteDeLAttaque[1].angleDeDepartDeLaLame` | 150 °, depuis la droite du héros |
| angle d'arrivée de la traînée de lame du deuxième coup de la suite | `suiteDeLAttaque[1].angleDArriveeDeLaLame` | 30 °, depuis la droite du héros |
| rayon de départ de la traînée de lame du deuxième coup de la suite | `suiteDeLAttaque[1].rayonDeDepartDeLaLame` | 1,4 m du héros |
| rayon d'arrivée de la traînée de lame du deuxième coup de la suite | `suiteDeLAttaque[1].rayonDArriveeDeLaLame` | 1,4 m du héros |
| échelle du chiffre du deuxième coup de la suite | `suiteDeLAttaque[1].echelleDuChiffre` | 1 fois la taille d'un chiffre |
| chiffre du deuxième coup de la suite doré | `suiteDeLAttaque[1].chiffreDore` | non : blanc chaud |
| durée de l'élan du troisième coup de la suite | `suiteDeLAttaque[2].elan` | 0,12 s |
| fenêtre où touche le troisième coup de la suite | `suiteDeLAttaque[2].coup` | 0,1 s |
| durée de la récupération du troisième coup de la suite | `suiteDeLAttaque[2].recuperation` | 0,3 s |
| portée du troisième coup de la suite | `suiteDeLAttaque[2].portee` | 1,8 m |
| demi-angle du troisième coup de la suite | `suiteDeLAttaque[2].demiAngle` | 60 ° |
| dégâts du troisième coup de la suite | `suiteDeLAttaque[2].degats` | 30 points |
| avancée du troisième coup de la suite | `suiteDeLAttaque[2].avancee` | 0,9 m |
| éclats par cible touchée du troisième coup de la suite | `suiteDeLAttaque[2].eclatsParCible` | 12 |
| angle de départ de la traînée de lame du troisième coup de la suite | `suiteDeLAttaque[2].angleDeDepartDeLaLame` | 5 °, depuis la droite du héros |
| angle d'arrivée de la traînée de lame du troisième coup de la suite | `suiteDeLAttaque[2].angleDArriveeDeLaLame` | 175 °, depuis la droite du héros |
| rayon de départ de la traînée de lame du troisième coup de la suite | `suiteDeLAttaque[2].rayonDeDepartDeLaLame` | 1,6 m du héros |
| rayon d'arrivée de la traînée de lame du troisième coup de la suite | `suiteDeLAttaque[2].rayonDArriveeDeLaLame` | 1,6 m du héros |
| échelle du chiffre du troisième coup de la suite | `suiteDeLAttaque[2].echelleDuChiffre` | 1,5 fois la taille d'un chiffre |
| chiffre du troisième coup de la suite doré | `suiteDeLAttaque[2].chiffreDore` | oui |
| délai de la suite | `delaiDeLaSuite` | 0,35 s après la récupération d'un coup, pour lancer le suivant |
| durée de l'élan du coup de dash | `coupDeDash.elan` | 0,04 s |
| fenêtre où touche le coup de dash | `coupDeDash.coup` | 0,08 s |
| durée de la récupération du coup de dash | `coupDeDash.recuperation` | 0,2 s |
| portée du coup de dash | `coupDeDash.portee` | 1,8 m |
| demi-angle du coup de dash | `coupDeDash.demiAngle` | 60 ° |
| dégâts du coup de dash | `coupDeDash.degats` | 20 points |
| avancée du coup de dash | `coupDeDash.avancee` | 1,2 m |
| éclats par cible touchée du coup de dash | `coupDeDash.eclatsParCible` | 8 |
| angle de départ de la traînée de lame du coup de dash | `coupDeDash.angleDeDepartDeLaLame` | 90 °, depuis la droite du héros |
| angle d'arrivée de la traînée de lame du coup de dash | `coupDeDash.angleDArriveeDeLaLame` | 90 °, depuis la droite du héros |
| rayon de départ de la traînée de lame du coup de dash | `coupDeDash.rayonDeDepartDeLaLame` | 0,4 m du héros |
| rayon d'arrivée de la traînée de lame du coup de dash | `coupDeDash.rayonDArriveeDeLaLame` | 1,7 m du héros |
| échelle du chiffre du coup de dash | `coupDeDash.echelleDuChiffre` | 1,25 fois la taille d'un chiffre |
| chiffre du coup de dash doré | `coupDeDash.chiffreDore` | oui |
| fenêtre du coup de dash | `fenetreDuCoupDeDash` | 0,15 s après la fin du dash |
| avancée maximale d'un coup | `avanceeMaximale` | 1,5 m, plafond de l'avancée de chaque coup |
| fenêtre de l'appui gardé | `fenetreDeLAppuiGarde` | 0,2 s réelles |
| fenêtre maximale de l'appui gardé | `fenetreMaximaleDeLAppuiGarde` | 0,3 s, plafond de la fenêtre |
| portée de l'aimantation | `porteeDeLAimantation` | 3,5 m |
| demi-angle du cône d'aimantation | `demiAngleDuConeDAimantation` | 35 ° |
| angle d'aimantation | `angleDAimantation` | 35 ° |
| angle maximal d'aimantation | `angleMaximalDAimantation` | 45 °, plafond de l'angle |
| durée de l'élan de la spéciale | `dureeDeLElanDeLaSpeciale` | 0,25 s |
| durée du coup de la spéciale | `dureeDuCoupDeLaSpeciale` | 0,12 s |
| durée de la récupération de la spéciale | `dureeDeLaRecuperationDeLaSpeciale` | 0,35 s |
| portée de la spéciale | `porteeDeLaSpeciale` | 2,8 m |
| demi-angle de la spéciale | `demiAngleDeLaSpeciale` | 100 ° |
| dégâts de la spéciale | `degatsDeLaSpeciale` | 25 points |
| charge qu'il faut à l'ultime | `chargeMaximaleDeLUltime` | 8 crans |
| charge par geste sur le temps | `chargeParGesteJuste` | 1 cran |
| durée de l'élan de l'ultime | `dureeDeLElanDeLUltime` | 0,2 s |
| durée du coup de l'ultime | `dureeDuCoupDeLUltime` | 0,12 s |
| durée de la récupération de l'ultime | `dureeDeLaRecuperationDeLUltime` | 0,3 s |
| rayon de l'ultime | `rayonDeLUltime` | 6 m |
| dégâts de l'ultime | `degatsDeLUltime` | 60 points |
| taille maximale des effets | `tailleMaximaleDesEffets` | 6 m |
| opacité maximale des effets | `opaciteMaximaleDesEffets` | 0,35 |
| hauteur des effets | `hauteurDesEffets` | 0,012 m au-dessus des pieds |
| segments des effets | `segmentsDesEffets` | 64 |
| épaisseur de l'onde de l'ultime | `epaisseurDeLOnde` | 0,7 m |
| durée du dash | `dureeDuDash` | 0,14 s |
| distance du dash | `distanceDuDash` | 3,6 m |
| durée de la traînée du dash | `dureeDeLaTraineeDuDash` | 0,2 s après la fin du dash |
| largeur de la traînée du dash | `largeurDeLaTraineeDuDash` | 0,6 m |
| durée de la parade | `dureeDeLaParade` | 0,4 s |
| durée de la récupération de la parade | `dureeDeLaRecuperationDeLaParade` | 0,25 s |
| points de vie | `pointsDeVie` | 5 points |
| durée de l'éclair du héros | `dureeDeLEclairDuHeros` | 0,15 s |
| délai avant la relance | `delaiAvantLaRelance` | 0,6 s après la chute, avant que l'écran de mort lise le geste qui relance |
| arrêt sur image maximal | `arretSurImageMaximal` | 0,12 s, plafond de chaque ligne d'impact |
| amplitude maximale du tremblement | `amplitudeMaximaleDuTremblement` | 0,3 m, plafond de chaque ligne d'impact |
| fréquence du tremblement | `frequenceDuTremblement` | 30 tours/s, pour toutes les secousses |
| part maximale du recul | `partMaximaleDuRecul` | 2, plafond de la part du recul de chaque ligne d'impact |
| durée de l'éclair du mannequin | `dureeDeLEclairDuMannequin` | 0,15 s |
| sifflements d'emprunt muets | `sifflementsDEmpruntMuets` | non : un sifflement dont la banque est vide joue son repli |
| volume maximal d'un son | `volumeMaximalDUnSon` | 1 de la pleine échelle, plafond de chaque ligne de son |
| hauteur minimale d'un son | `hauteurMinimaleDUnSon` | 0,5, plancher de la hauteur de chaque ligne de son et de son repli |
| hauteur maximale d'un son | `hauteurMaximaleDUnSon` | 2, plafond de la hauteur de chaque ligne de son et de son repli |
| durée de la traînée de lame | `dureeDeLaTraineeDeLame` | 0,12 s après la fin de la fenêtre du coup |
| hauteur de la lame | `hauteurDeLaLame` | 1 m au-dessus des pieds |
| largeur de la traînée de lame | `largeurDeLaTraineeDeLame` | 0,35 m |
| vitesse des éclats | `vitesseDesEclats` | 6 m/s |
| ouverture des éclats | `ouvertureDesEclats` | 35 °, de part et d'autre du sens du coup |
| taille d'un éclat | `tailleDUnEclat` | 0,12 m |
| taille maximale d'un éclat | `tailleMaximaleDUnEclat` | 0,3 m, plafond de chaque éclat |
| durée des éclats | `dureeDesEclats` | 0,25 s |
| éclats maximaux par coup | `eclatsMaximauxParCoup` | 16, toutes cibles comprises |
| éclats vivants maximaux | `eclatsVivantsMaximaux` | 256 ensemble |
| opacité maximale des traces | `opaciteMaximaleDesTraces` | 0,4, plafond de la traînée de lame et des éclats |
| taille du texte du mannequin | `tailleDuTexteDuMannequin` | 20 points |
| hauteur du texte du mannequin | `hauteurDuTexteDuMannequin` | 2 m au-dessus de son milieu |
| départ d'un chiffre des dégâts | `hauteurDuChiffre` | 0,4 m au-dessus de la tête de la cible, ou du héros |
| montée d'un chiffre | `monteeDuChiffre` | 0,8 m pendant sa durée |
| montée maximale d'un chiffre | `monteeMaximaleDuChiffre` | 1,5 m, plafond de la montée |
| durée d'un chiffre | `dureeDuChiffre` | 0,6 s de jeu ; il s'efface sur la seconde moitié |
| durée maximale d'un chiffre | `dureeMaximaleDuChiffre` | 1 s, plafond de la durée |
| taille d'un chiffre | `tailleDuChiffre` | 22 points, à l'échelle 1 |
| taille maximale d'un chiffre | `tailleMaximaleDuChiffre` | 36 points, plafond de la taille |
| échelle maximale d'un chiffre | `echelleMaximaleDuChiffre` | 2, plafond de l'échelle de chaque coup |
| échelle du chiffre de la spéciale | `echelleDuChiffreDeLaSpeciale` | 1 fois la taille d'un chiffre |
| chiffre de la spéciale doré | `chiffreDeLaSpecialeDore` | non : blanc chaud |
| échelle du chiffre de l'ultime | `echelleDuChiffreDeLUltime` | 1,5 fois la taille d'un chiffre |
| chiffre de l'ultime doré | `chiffreDeLUltimeDore` | oui |
| chiffres à l'écran au plus | `chiffresMaximaux` | 24 ; au-delà, le plus ancien laisse sa place |
| déplacement maximal d'un chiffre | `deplacementMaximalDuChiffre` | 80 pixels vers la place libre la plus proche ; au-delà, il ne s'écrit pas |
| décalage de côté | `decalageDeCoteDuChiffre` | 28 pixels entre deux chiffres de suite sur la même cible |
| épaisseur du contour d'un chiffre | `epaisseurDuContourDuChiffre` | 2 pixels |
| valeur d'un point de vie à l'écran | `valeurDUnPointDeVie` | 10 : un point de vie perdu s'écrit « −10 » |
| côté d'une marque de vie | `tailleDUneMarque` | 28 pixels de la toile |
| écart entre deux marques | `ecartEntreLesMarques` | 10 pixels |
| marge de la jauge | `margeDeLaJauge` | 24 pixels du coin haut gauche |
| taille du mot « Vie » | `tailleDuMotVie` | 22 points |
| largeur réservée au mot « Vie » | `largeurDuMotVie` | 48 pixels de la toile |
| écart entre le mot « Vie » et la première marque | `ecartDuMotVie` | 12 pixels |
| taille du mot « Ultime » | `tailleDuMotUltime` | 18 points |
| largeur réservée au mot « Ultime » | `largeurDuMotUltime` | 62 pixels |
| côté d'un cran de l'ultime | `tailleDUnCran` | 16 pixels |
| écart entre deux crans | `ecartEntreLesCrans` | 6 pixels |
| écart entre la jauge de vie et celle de l'ultime | `ecartDeLaJaugeDeLUltime` | 12 pixels |
| marge du panneau des commandes | `margeDuPanneau` | 16 pixels du coin bas gauche |
| largeur du panneau des commandes | `largeurDuPanneau` | 380 pixels |
| rembourrage du panneau entier | `rembourrageDuPanneau` | 10 pixels |
| taille d'un signe sur un bouton | `tailleDuTexteDuPanneau` | 14 points |
| rangées de la phrase de la zone | `rangeesDeLaPhraseDeLaZone` | 2 rangées |
| rangées de la phrase du hors-temps | `rangeesDeLaPhraseHorsDuTemps` | 2 rangées |
| rangées de la phrase de la vie | `rangeesDeLaPhraseDeLaVie` | 2 rangées |
| rangées de la phrase du combo | `rangeesDeLaPhraseDuCombo` | 4 rangées |
| rangées de la phrase de l'ultime | `rangeesDeLaPhraseDeLUltime` | 2 rangées |
| côté d'une icône du panneau | `tailleDUneIcone` | 36 pixels, la hauteur d'une ligne d'icônes |
| côté d'une icône du panneau replié | `tailleDUneIconeRepliee` | 36 pixels |
| rembourrage du panneau replié | `rembourrageDuPanneauReplie` | 4 pixels autour de ses icônes |
| écart entre deux icônes | `ecartEntreLesIcones` | 4 pixels |
| espace entre deux rangées d'icônes | `espaceEntreLesRangeesDIcones` | 4 pixels |
| hauteur maximale du panneau entier | `hauteurMaximaleDuPanneau` | 312 pixels |
| hauteur maximale du panneau replié | `hauteurMaximaleDuPanneauReplie` | 44 pixels |
| durée de l'allumage d'une icône | `dureeDeLAllumage` | 0,35 s de jeu |
| durée maximale de l'allumage | `dureeMaximaleDeLAllumage` | 0,6 s, plafond de l'allumage |
| résolution des icônes | `resolutionDesIcones` | 64 pixels de côté par texture |
| marge du bandeau | `margeDuBandeau` | 16 pixels du coin haut droit |
| largeur du bandeau | `largeurDuBandeau` | 560 pixels |
| rembourrage du bandeau | `rembourrageDuBandeau` | 10 pixels |
| taille du texte du bandeau | `tailleDuTexteDuBandeau` | 18 points |
| hauteur d'une rangée du bandeau | `hauteurDUneRangeeDuBandeau` | 23 pixels |
| rangées du bandeau | `rangeesDuBandeau` | 3 rangées |

Les couleurs des chiffres des dégâts ne sont jamais celle du danger :
`couleurDuChiffre`, un blanc chaud (1 ; 0,94 ; 0,82) ; `couleurDuChiffreDore`, l'or
du héros (1 ; 0,8 ; 0,3) ; `couleurDuChiffreRecu`, un rouge clair (1 ; 0,55 ; 0,5) ;
et `couleurDuContourDuChiffre`, un bleu presque noir qui les détache du sol. Un coup
dont le chiffre n'a pas d'échelle est déclaré (`ReglagesDuHeros.FautesDesChiffres`) :
son style ne se devine pas, et le coup reste jouable.

## Le jugement du temps

**Un geste est sur le temps** si son écart au temps le plus proche, corrigé du
décalage calibré, tient dans la fenêtre, bornes comprises. Le décalage
(positif quand les gestes arrivent en retard, par la latence du matériel) se
retire de l'instant du geste ; le temps le plus proche de cet instant corrigé
est son temps, et l'écart corrigé est l'instant corrigé moins ce temps. Il est
sur le temps quand |écart corrigé| ≤ demi-fenêtre. Les instants étant des
flottants, la borne se compare à un millionième de milliseconde près, très loin
sous un échantillon (0,02 ms à 48 kHz) : un geste pile sur la borne est sur le
temps, l'échantillon d'après ne l'est plus. Le code vit dans le cœur
(`coeur/Larsen.Coeur/JugementDuTemps.cs`).

**Quand un geste est jugé.** À l'image où le bouton est pressé, sur les
échantillons que l'horloge audio dit joués à cette image, avec la fenêtre et le
décalage du joueur. Seule une pression acceptée est jugée. Le geste se lit donc
jusqu'à une image plus un tampon de mixage (5,3 ms) après la pression réelle,
toujours dans le même sens : le calibrage en absorbe la moyenne, pas la
variation d'une image à l'autre. C'est tenable avec ±90 ms, et à reprendre si la
fenêtre se resserre vers ±40 ms. Avant le premier échantillon du morceau (son
délai de départ), aucun geste n'est jugé. L'attaque garde le
jugement de sa pression jusqu'à son coup : pressée sur le temps, elle porte son
bonus même si le coup tombe à côté, et pressée à côté, elle n'en porte pas,
même si le coup tombe sur un temps.

**Ce que le temps rapporte.**

- Une attaque sur le temps porte les dégâts du coup × (1 + `bonusDeDegats`) :
  15 points au lieu de 10. Le bonus est fixe, donc plafonné ; un bonus négatif
  est refusé.
- Hors du temps, un geste part quand même, avec son effet entier : les dégâts
  du coup exactement, la même attaque au même pas, le même dash sur toute sa
  distance. Aucun malus, aucune action annulée, retardée ni abrégée.
- Le dash et la parade sont jugés et signalés (l'éclat, le son), comme
  l'attaque. Chacun retient le temps du morceau de sa dernière pression quand
  elle était sur le temps, et -1 sinon. Hors du temps, ils partent quand même,
  avec leur effet entier : toute la distance du dash, toute la durée de la
  parade.
- Sans morceau qui joue (aucune sortie audio), aucun geste n'est jugé, donc
  aucun n'est sur le temps, et chacun garde son effet normal.

**L'horloge du morceau dans Unity.** Le cœur est un paquet Unity local
(`com.larsen.coeur`, lu par `unity/Packages/manifest.json`) : Unity compile ses
sources telles quelles, sans moteur (`noEngineReferences`), avec les
annotations de nullabilité (`csc.rsp`, qui n'admet aucune ligne de
commentaire). dotnet y écrit dans `bin~` et `obj~`, que Unity ignore.

- Le morceau des salles est le morceau déposé quand la donnée de `Resources`
  en nomme un et qu'il est accepté (« L'intensité et les couches », « Le morceau
  déposé »). Sinon, c'est un morceau de synthèse au tempo parfait, fabriqué par
  le cœur (`MorceauDeSynthese`) à la fréquence de la sortie audio. Sa boucle
  fait un nombre entier de temps. La grosse caisse frappe chaque temps, la
  caisse claire un temps sur deux, le charleston chaque contretemps. Une
  recette dont le temps ne fait pas un nombre entier d'échantillons est
  refusée.
- **Le temps se compte toujours à la fréquence de la sortie.** Une piste
  déposée garde la sienne (44 100 Hz pour une sortie à 48 000, par exemple) :
  sa source la joue à cette fréquence, et Unity la rééchantillonne. L'horloge,
  le jugement, les gains des couches et les durées comptées d'un morceau à
  l'autre restent en échantillons de la sortie.
- Il est programmé sur l'horloge audio (`AudioSource.PlayScheduled`) à
  `delaiDuDepart` après sa fabrication. Les échantillons joués se comptent
  depuis cet instant, sur `AudioSettings.dspTime` seul : arrondi((dsp − départ)
  × fréquence), jamais négatif. Rien dans `unity/Assets/Larsen/Musique/` ne lit
  `Time` ni l'horloge du système, et un test le vérifie.
- **L'horloge suit la musique entendue, même après une interruption.** À
  chaque image, la position que la source joue dans sa boucle
  (`AudioSource.timeSamples`) se compare à celle que l'horloge annonce. Leur
  écart est ramené dans une demi-boucle de part et d'autre : la boucle fait un
  nombre entier de temps, et un décalage d'une boucle entière ne change aucun
  temps. Au-delà de `ecartDeRecalage`, le départ se déplace de cet écart.
  - La position se lit en échantillons du clip, à sa fréquence. Quand le clip
    ne joue pas à la fréquence de la sortie (un morceau déposé), la position
    que l'horloge annonce se ramène à la fréquence du clip. L'écart s'y mesure
    dans une demi-boucle de part et d'autre, puis revient à la fréquence de la
    sortie, arrondi à l'échantillon, avant d'être jugé contre le seuil.
  - Une pause du jeu (le build se met en pause quand il perd le focus) peut
    arrêter la source pendant que l'horloge audio continue : au retour,
    l'horloge reprend sur la musique, et l'éclat comme le battement affiché de
    l'anneau, comme le jugement, restent calés sur elle.
  - En jeu normal, l'écart mesuré sur un build sans fenêtre, sur 427 094 images
    en 20 s à 48 kHz, vaut 0. Une fois sur 4 500 environ, il vaut un ou deux
    tampons (256 ou 512 échantillons, soit 5,3 ou 10,7 ms). Le seuil de 30 ms ne
    se déclenche donc jamais sans interruption.
  - Ce qu'une vraie perte de focus fait à `dspTime` n'a pas été mesuré, car il
    faut prendre l'écran du propriétaire. Le recalage tient dans les deux cas :
    si l'horloge audio s'arrête aussi, l'écart reste nul et rien ne bouge.
- Le tampon de mixage demandé fait 256 échantillons
  (`ProjectSettings/AudioManager.asset`) : l'horloge audio avance par pas de
  5,3 ms au plus à 48 kHz.
- **La précision est prouvée.** Une horloge audio simulée avance par tampons
  entiers (256, 512 et 1 024 échantillons, à 48 000 et 44 100 Hz), bat un
  dix-millième plus vite que l'horloge du système, et se lit à des images de 7
  à 33 ms. Sur cinq minutes, l'instant que l'horloge du morceau annonce reste à
  moins de 10 ms de dsp − départ (l'écart mesuré : 3·10⁻⁶ ms), et les 600
  temps sont atteints. Une passerelle qui compte à 44 100 Hz pour une sortie à
  48 000, ou qui additionne les durées des images, sort des 10 ms.

**Le calibrage.** Le joueur tape `tapesDuCalibrage` fois sur les temps qu'il
entend ; le décalage mesuré est la médiane des écarts de ses tapes au temps le
plus proche, lus sans décalage. Une tape ratée ne le déplace donc pas. Moins de
tapes que demandé ne mesurent rien. Le décalage est ensuite borné à
±`decalageMax`. Le calibrage est refusé quand ses tapes sont trop dispersées,
c'est-à-dire quand l'écart médian de leurs écarts à leur médiane dépasse
`dispersionMaxDuCalibrage`. C'est le cas de tapes au hasard, ou d'un retard
proche d'un demi-temps, dont les écarts se replient d'un temps sur l'autre. Le
décalage reste alors tel quel, et la pause dit de combien les appuis
s'écartent, combien il faut au plus, et qu'on peut recommencer ou régler à la
main. À l'écran, une tape s'appelle un « appui ».

**Le retard se règle aussi à la main**, cran par cran de `pasDuDecalage`, dans
±`decalageMax`, depuis la valeur en cours ramenée sur un cran : c'est le recours
de qui n'arrive pas à mesurer, ou joue sans le son.

**Le signal.** Au repos, rien ne se dessine sous le héros : le sol est nu. Le
temps ne se montre qu'à la réussite. Un geste accepté et jugé sur le temps
(attaque, dash, parade, spéciale, ultime) allume l'anneau à l'image même de la
pression : à la taille de l'éclat (1 + `tailleDeLEclat` du rayon, décroissant
jusqu'à la fin), blanchi (de la couleur de sa matière vers le blanc). Il s'éteint
au bout de `dureeDeLEclat` secondes d'horloge audio, jamais sur les images. Un
geste hors du temps ne montre rien et ne fait entendre aucun son du temps.

- **Un seul son du temps** : la banque `geste_juste` du Studio (`HabilleurStudio`),
  une variation par geste juste. L'anneau n'a plus de son à lui, et sans cette
  banque le geste juste est muet. Le coup qui part fait aussi entendre le
  sifflement de sa lame, qu'il soit sur le temps ou non : c'est le son du coup,
  pas celui du temps (« Les sons des coups »). Sur le temps, la pression fait donc
  partir le sifflement du coup et un seul `geste_juste` ; hors du temps, le seul
  sifflement.
- **Le signal existe sans le son** : l'éclat suffit.
- **Le battement au sol.** Quand le joueur l'a réglé sur « affiché » (la pause,
  plus bas), l'anneau se montre toujours et bat comme avant : sa taille grandit de
  `amplitudeDuBattement` sur le temps, puis revient au repos au bout de
  `dureeDuBattement` d'un temps, selon la phase lue sur l'horloge audio. Il bat
  sur les temps de la musique, sans le décalage calibré, et ne bat pas avant le
  premier échantillon du morceau. L'éclat s'y ajoute : la taille de l'éclat
  multiplie celle du battement.
- Sa matière (`Rendu/Anneau.mat`, URP Unlit) est d'un bleu glacier, jamais la
  couleur du danger.

**La pause.** Start à la manette et Échap au clavier l'ouvrent et la referment.
Ouverte, elle coupe les entrées du héros et suspend le combat (« Les ennemis »,
état suspendu), sans arrêter la musique, l'horloge audio ni le battement de
l'anneau quand il est affiché, et sans toucher `Time.timeScale`. Le combo ne
s'érode pas pendant qu'elle est ouverte, et l'intensité ne retombe pas non plus
(« Le combo », « L'intensité et les couches »). Sa toile passe au-dessus de toutes les autres
(ordre 32767), et le panneau des commandes comme le bandeau de l'arène se
cachent tant qu'elle est ouverte : elle ne les coupe pas en plein mot.

- **Le combat suspendu se dit.** Sous le titre : « Le combat est suspendu : la
  Vie, le combo et l'ultime ne bougent pas. », puis ce que vaut le combo du
  héros (`ComboDuHeros`, relié à la pause dans l'arène) et ce qu'il risque à la
  reprise, lus sur le combo, qui ne bouge pas tant que la pause est ouverte :
  - tant qu'il reste des temps avant l'érosion : « Combo : n, qui commence à
    retomber dans d temps. », d étant le nombre de marques allumées de la
    rangée fixe, celles qu'on retrouve à la reprise ;
  - le combo qui retombe déjà : « Combo : n, qui retombe de e par temps dès la
    reprise. », e étant `erosionParTemps` ;
  - à combo nul : « Combo : 0. ».

  La phrase tient sur `rangeesDeLaPhraseDuCombat` rangées, même au combo le
  plus haut. Sans combo relié, elle ne dit pas de nombre, et le journal le
  déclare une fois.
- **Ce que le héros porte se dit.** Sous cette phrase, un texte dit chaque
  emplacement du butin et ce qu'il porte, une rangée par emplacement : « arme :
  lance a bobine », « armure : rien », « talisman : rien ». Le nom est celui du
  fichier d'objets sans ses tirets (« Le butin », « La carte, les cases et la
  pause »). Le texte tient sur `rangeesDesEmplacements` rangées réservées
  (`ReglagesDuButin`, une par emplacement) : la hauteur du panneau ne dépend pas
  de ce que le héros porte. Il se refait à chaque ouverture. Sans équipement
  relié à la pause, il n'y a ni texte ni rangées.
- **Huit lignes** : Reprendre (choisie à l'ouverture, sauf au premier lancement,
  qui s'ouvre sur Retard du son : « Le premier lancement », plus bas), Tolérance du geste,
  Retard du son, Battement au sol, Chiffres des dégâts, Commandes et règles, Répertoire,
  Quitter le jeu.
  Monter et descendre font le tour.
- **La page « Commandes et règles ».** Valider sa ligne (ou cliquer dessus)
  ouvre sa page à la place du panneau des lignes : à gauche, le panneau des
  commandes entier en icônes (« Les légendes de l'arène » : les mêmes rangées,
  tirées des liaisons réelles, avec les boutons du dernier appareil que le joueur
  a utilisé), sans aucune ligne en texte ; à droite, les cinq phrases de
  règles (la zone, le hors-temps, la Vie, le combo, l'ultime), que le panneau ne
  porte plus ; aucune ne parle de l'anneau, que le joueur découvre en jouant ; en
  bas, comment revenir, tiré des liaisons. Les icônes sont posées comme au
  panneau, leurs signes à la taille `tailleDuSigneDeLaPage` des réglages du temps
  (assez grande pour que le signe garde la taille minimale du texte sur le Steam
  Deck) ; la page est refaite à chaque ouverture :
  une liaison changée, un autre appareil s'y lisent, et la phrase du combo ne parle
  ni du morceau ni d'aucune couche ; sans les réglages des couches, dont elle tire
  ses chiffres, la page n'a que quatre phrases. Valider,
  cliquer, Échap, Start ou le bouton est referment la page sur sa ligne, la
  pause restée ouverte ; la page ouverte, rien d'autre ne compte. Fermer la
  pause referme la page. Chaque phrase se réserve ses rangées
  (`hauteurDUneRangeeDeLaPage`, celles que les réglages du héros lui réservent), la
  colonne des icônes la hauteur des icônes du panneau sans son rembourrage : la
  hauteur de la page se calcule des réglages et de la plus haute des deux colonnes,
  et ses phrases comme ses icônes y tiennent, dans leur colonne, de 1280 × 720 à
  1920 × 1080 et sur le Steam Deck (1280 × 800).
- **La page « Répertoire ».** Valider sa ligne (ou cliquer dessus) ouvre sa page
  à la place du panneau des lignes, opaque et centrée comme la page des
  commandes, de même largeur et de mêmes marges. Elle porte, sous son titre, une
  rangée par emplacement du butin de la run (`ControleDeLaRun`, reliée à la
  pause), dans l'ordre du butin : une case par objet de l'emplacement, dans
  l'ordre du butin, la rangée centrée. Un objet que le joueur connaît (son
  répertoire : « Le répertoire en scène ») a une case de la couleur de sa
  rareté (`couleursDesRaretes`) et son nom dessous, celui du fichier d'objets
  sans ses tirets ; un objet qu'il ne connaît pas a une case de la couleur
  `couleurDUnObjetInconnu` et pas de nom : la page ne dit ni son nom, ni sa
  rareté. Dessous, le compte des objets connus sur ceux du butin (« 10 sur
  15 »), puis comment revenir, tiré des liaisons. La page est refaite à chaque
  ouverture : un objet que l'étal d'une halte vient de faire rencontrer y est
  compté dès l'ouverture suivante. Elle se ferme comme la page des commandes :
  valider, cliquer, Échap, Start ou le bouton est la referment sur sa ligne, la
  pause restée ouverte ; monter ou descendre dessous ne change pas de ligne ;
  fermer la pause la referme aussi. Une seule page est ouverte à la fois : en
  ouvrir une quand l'autre l'est la remplace. Sans run reliée, sans butin lu ou
  sans réglages du butin, la page ne s'ouvre pas, le panneau des lignes reste et
  le journal le dit (`PAUSE : …`). Les tailles de la page sont en unités de la
  toile et viennent de `ReglagesDuButin` (« Les réglages du seuil »), celles de
  ses textes et sa hauteur de rangée des réglages du temps ; la hauteur de la
  page se calcule des réglages et des rangées, et elle tient de 1280 × 720 à
  1920 × 1080 et sur le Steam Deck (1280 × 800), les quinze objets connus et
  tous leurs noms montrés.
- **Les entrées, par matériel.**
  - Choisir : flèches haut et bas, Z et S (lues à leur place sur le clavier),
    croix, stick gauche.
  - Changer d'un cran la tolérance ou le retard du son, sur leur ligne : flèches
    gauche et droite, Q et D, croix, stick, clic sur les ◄ ► de la ligne (qui la
    choisit aussi). La molette (un cran par cran reçu) change le retard quand sa
    ligne est choisie ; sinon la tolérance, dont elle choisit la ligne.
  - Changer le battement au sol, sur sa ligne, avec les mêmes touches : gauche
    (flèche gauche, Q, croix, stick, clic sur ◄) le cache, droite (flèche
    droite, D, croix, stick, clic sur ►) l'affiche. La molette ne le change pas.
  - Valider : Entrée (et celle du pavé), Espace, bouton sud, clic sur une ligne
    (qui la choisit et la valide). Sur la ligne du battement au sol, valider le
    bascule.
  - Reprendre : Échap, Start, bouton est, ou valider « Reprendre ».
- **Le stick compte une pression par poussée.** Quand sa direction dominante
  dépasse `seuilDuStick` (0,5 de sa course), la suivante attend qu'il repasse
  sous le seuil ou change de direction.
- **La tolérance** est la demi-fenêtre : 90 ms au départ, de 40 à 150 ms, par
  crans de 5 ms. Elle vaut de chaque côté du temps, et la pause le dit : le nom
  de la ligne porte en petit « 90 ms avant ou après le temps », et sa phrase
  « De ±40 à ±150 ms ; ±90 ms au départ. ».
- **Le retard du son, mesuré.** La première validation lance la mesure ; chaque
  suivante est un appui, lu sur l'horloge audio à l'image de la pression, quel
  que soit le matériel. Pendant la mesure, la phrase nomme ce qui compte pour
  un appui, tiré des liaisons de valider et du clic (« bouton du bas, Espace,
  Entrée ou clic »), et compte les appuis faits. Au 8e, le décalage mesuré
  s'applique (« Le calibrage », plus haut) et la phrase dit sa valeur ; refusée,
  elle dit la dispersion mesurée, celle permise, et les deux recours. Une
  mesure interrompue (ligne changée, pause fermée ou rouverte) ne change rien.
- **Le retard du son, à la main.** Gauche, droite, ses ◄ ► ou la molette le
  changent d'un cran de `pasDuDecalage` (5 ms), dans ±`decalageMax`, et
  l'enregistrent. Régler à la main abandonne la mesure en cours et efface son
  résultat affiché. Au repos, la phrase dit le sens à suivre, dérivé du témoin :
  il lit l'échantillon joué moins le décalage, donc un décalage plus grand lui
  fait lire un échantillon plus ancien et le fait battre plus tard. Elle dit
  « Le témoin bat avant le son : aller vers + » (plus tard) et « Après le son :
  aller vers − » (plus tôt) ; aucun signe n'y est écrit à la main, il sort du
  calcul du témoin (`EcranDuTemps.EchantillonDuTemoin`).
- **Le battement au sol.** La ligne vient juste sous « Retard du son ». Elle se
  nomme « Battement au sol : caché » ou « Battement au sol : affiché », sans
  phrase dessous : le joueur découvre le temps en jouant. Elle a ses ◄ ► : gauche
  cache le battement, droite l'affiche (leurs touches, par matériel, sont plus
  haut), et la flèche du bout atteint prend `couleurDeLaFlecheEteinte`. Valider,
  ou un clic sur la ligne (qui la choisit et la valide), le bascule. La molette ne
  le change pas : sur cette ligne, elle change la tolérance et en choisit la
  ligne, comme ailleurs. Il est caché au départ. Chaque changement s'enregistre
  dans `temps.json` ; l'anneau le lit à l'image suivante. Un fichier sans cette
  clé (écrit avant elle) se lit, compte comme lu et vaut « caché ».
- **Les chiffres des dégâts.** La ligne vient juste sous « Battement au sol ». Elle
  se nomme « Chiffres des dégâts : affichés » ou « Chiffres des dégâts : cachés »,
  sans phrase dessous, et se comporte comme le battement : elle a ses ◄ ► (gauche
  cache les chiffres, droite les affiche), la flèche du bout atteint prend
  `couleurDeLaFlecheEteinte`, valider ou un clic sur la ligne la bascule, la
  molette ne la change pas. Elle est affichée au départ. Chaque changement
  s'enregistre dans `temps.json` sous la clé `chiffresCaches` (« Les chiffres des
  dégâts »). Cachés, aucun chiffre n'est fabriqué ni écrit, et ceux qui vivent
  s'effacent.
- **Le témoin du temps** montre le temps à l'image : un disque sur la ligne du
  retard, qui bat comme le battement affiché de l'anneau (`amplitudeDuBattement`,
  `dureeDuBattement`),
  de `couleurDuTemoinEteint` entre deux temps à `couleurDuChoix` sur le temps.
  Il lit l'horloge audio à l'échantillon joué moins le décalage du joueur : il
  bat à l'instant où le son du temps est entendu quand le décalage est juste.
  C'est ce que le réglage à la main cherche, et ce qu'on vérifie après une
  mesure. **Il ne bat pas pendant la mesure** : de la validation qui la lance à
  son dernier appui, il reste au repos (`couleurDuTemoinEteint`, sa taille de
  repos). La mesure mesure ce que le joueur entend ; un repère à l'image,
  retardé du décalage en cours, le ferait taper sur l'image et rendrait ce
  décalage au lieu de le mesurer. Finie, refusée ou abandonnée, il rebat. Qui
  joue sans le son règle le retard à la main. L'anneau du héros, battement
  affiché, bat lui sans le décalage. Le témoin de la pause, lui, bat toujours,
  que le battement au sol soit caché ou affiché.
- **Les plages.** La phrase de chaque réglage dit d'où à où il va et sa valeur
  de départ, lues des réglages. Une flèche arrivée au bout de sa plage prend
  `couleurDeLaFlecheEteinte`.
- **Le pointeur choisit.** Le pointeur de la souris qui bouge sur une ligne la
  choisit, sans la valider : valider agit alors sur elle. Un pointeur immobile
  ne choisit rien, même posé sur une ligne à l'ouverture. Pendant une mesure du
  retard, il ne choisit pas une autre ligne : la mesure continue. La ligne
  choisie sous le pointeur prend le fond `couleurDuSurvol` ; aucune autre ne
  s'éclaire : une seule ligne est désignée à la fois.
- **Quitter.** Une première validation fait répondre la ligne « Valider encore
  pour quitter » ; une seconde ferme le jeu (`Application.Quit`). Changer de
  ligne ou reprendre annule la confirmation. L'action de quitter se remplace
  dans un test.
- **La pression qui ferme la pause n'est pas un geste du héros** : ni dash
  (Espace, bouton sud), ni attaque (clic), à son image comme tant que le bouton
  reste tenu.
- **Les mots.** Chaque ligne de réglage porte une phrase en mots de joueur ; les
  millisecondes restent en petit derrière le nom. La ligne des touches, en bas,
  se tire des liaisons réelles des entrées (une lettre se lit sur le clavier
  branché : Z sur un AZERTY), jamais d'un texte écrit à la main.
- **La mise en page.** Le texte est posé sur un panneau opaque
  (`couleurDuPanneau`, alpha 1), centré, large de `largeurDuPanneau`, haut de ce
  qu'il empile ; le voile `couleurDuFondDeLEcran` (85 % d'opacité) couvre le
  reste de l'écran. La phrase d'un réglage se réserve ses rangées
  (`rangeesDeLaPhraseDeLaTolerance`, `rangeesDeLaPhraseDuRetard`, de
  `hauteurDUneRangeeDePhrase` chacune) quoi qu'elle dise : la hauteur du panneau
  et la place des lignes ne changent pas quand la mesure commence, finit ou
  échoue. La toile suit la hauteur de l'écran (une unité vaut un pixel à 1080
  de haut) : le panneau et son texte tiennent en entier de 1280 × 720 à
  1920 × 1080.
- Les choix s'enregistrent dans `temps.json` (la tolérance, le retard du son, le
  battement au sol et les chiffres des dégâts), sous le dossier de données du
  joueur (`Application.persistentDataPath`). Un fichier abîmé rend les valeurs de
  départ ; une valeur hors des bornes y est ramenée. Les chiffres des dégâts sont
  affichés au départ et s'enregistrent sous la clé `chiffresCaches` : un fichier
  sans elle, écrit avant, se lit et les garde affichés.

### Le premier lancement

La première fois que le jeu se lance sur une machine, il s'ouvre sur le réglage
du retard du son, puis ne le montre plus : le réglage reste dans la pause.

- **Sans `temps.json` lisible, la pause s'ouvre à la première image**, sur sa
  ligne Retard du son. C'est la même pause, avec le même texte : rien n'est
  ajouté à l'écran. Elle coupe les entrées du héros et suspend le combat, comme
  toute pause. Un fichier abîmé (vide, illisible) compte comme un fichier
  absent. Un fichier écrit avant le battement au sol (sans sa clé) compte comme
  lu : le jeu s'ouvre sur l'arène, et le battement y est caché.
- **Reprendre l'enregistre.** Reprendre cette pause (Start, Échap, le bouton
  est, ou valider « Reprendre »), mesure faite ou non, enregistre les valeurs en
  cours (le battement au sol compris, caché ou affiché s'il a été réglé là) : le
  fichier existe, et le jeu ne s'ouvre plus jamais sur la pause. Une
  mesure finie s'enregistre déjà d'elle-même ; une mesure interrompue par la
  reprise ne change rien, et ce sont les valeurs d'avant elle qui s'enregistrent.
- **Quitter n'enregistre rien.** Quitter le jeu depuis cette pause, ou le fermer
  autrement, laisse la machine sans fichier : le lancement suivant rouvre la pause.
- **Seul le jeu construit s'ouvre ainsi.** L'éditeur, la capture et les tests
  partagent le fichier du joueur de la machine : ce qu'ils montrent n'en dépend
  pas. La capture et les tests appellent eux-mêmes l'ouverture du premier
  lancement (`EcranDuTemps.OuvrirAuLancement`) sur un fichier à eux.
- Ouverte à la main, la pause n'enregistre rien en se refermant : seuls les
  réglages changés s'enregistrent, chacun quand il change.

### Les réglages du temps

Ces chiffres vivent dans `unity/Assets/Larsen/Musique/ReglagesDuTemps.asset`,
et un test garde ce tableau égal à l'asset. Leurs valeurs de départ sont à
revoir manette en main.

| réglage | champ | valeur |
|---|---|---|
| tempo du morceau | `tempo` | 120 battements par minute |
| longueur de la boucle | `tempsDeLaBoucle` | 8 temps |
| graine du bruit | `graineDuBruit` | 7919 |
| délai du départ | `delaiDuDepart` | 0,2 s |
| écart de recalage sur la musique | `ecartDeRecalage` | 0,03 s |
| durée de la grosse caisse | `dureeDeLaGrosseCaisse` | 0,22 s |
| fréquence de départ de la grosse caisse | `frequenceDeDepartDeLaGrosseCaisse` | 160 Hz |
| fréquence d'arrivée de la grosse caisse | `frequenceDArriveeDeLaGrosseCaisse` | 48 Hz |
| volume de la grosse caisse | `volumeDeLaGrosseCaisse` | 0,3 |
| durée de la caisse claire | `dureeDeLaCaisseClaire` | 0,16 s |
| volume de la caisse claire | `volumeDeLaCaisseClaire` | 0,14 |
| durée du charleston | `dureeDuCharleston` | 0,04 s |
| volume du charleston | `volumeDuCharleston` | 0,06 |
| demi-fenêtre de départ | `demiFenetreDeDepart` | 90 ms |
| demi-fenêtre la plus étroite | `demiFenetreMin` | 40 ms |
| demi-fenêtre la plus large | `demiFenetreMax` | 150 ms |
| cran de la fenêtre | `pasDeLaFenetre` | 5 ms |
| décalage de départ | `decalageDeDepart` | 0 ms |
| décalage le plus grand | `decalageMax` | 250 ms, en avance comme en retard |
| cran du retard réglé à la main | `pasDuDecalage` | 5 ms |
| bonus de dégâts sur le temps | `bonusDeDegats` | 0,5 (+50 %) |
| tapes du calibrage | `tapesDuCalibrage` | 8 |
| dispersion la plus grande du calibrage | `dispersionMaxDuCalibrage` | 40 ms |
| rayon de l'anneau | `rayonDeLAnneau` | 0,9 m |
| épaisseur de l'anneau | `epaisseurDeLAnneau` | 0,08 m |
| segments de l'anneau | `segmentsDeLAnneau` | 64 |
| hauteur de l'anneau | `hauteurDeLAnneau` | 0,02 m au-dessus des pieds |
| amplitude du battement | `amplitudeDuBattement` | 0,12 du rayon |
| durée du battement | `dureeDuBattement` | 0,35 d'un temps |
| taille de l'éclat | `tailleDeLEclat` | 0,6 du rayon |
| durée de l'éclat | `dureeDeLEclat` | 0,18 s d'horloge audio |
| taille du nom d'une ligne de la pause | `tailleDuTexteDeLEcran` | 40 points de la toile |
| seuil du stick dans la pause | `seuilDuStick` | 0,5 de sa course |
| taille du titre de la pause | `tailleDuTitre` | 56 points |
| taille des phrases | `tailleDesPhrases` | 26 points |
| taille des millisecondes | `tailleDesMillisecondes` | 24 points |
| taille de la ligne des touches | `tailleDeLAide` | 24 points |
| largeur du panneau | `largeurDuPanneau` | 1200 unités de la toile |
| marge du panneau | `margeDuPanneau` | 34 unités |
| écart entre deux lignes | `ecartEntreLesLignes` | 4 unités |
| largeur d'une flèche ◄ ► | `largeurDesFleches` | 64 unités |
| hauteur d'une rangée de phrase | `hauteurDUneRangeeDePhrase` | 30 unités |
| rangées de la phrase de la tolérance | `rangeesDeLaPhraseDeLaTolerance` | 3 rangées |
| rangées de la phrase du retard | `rangeesDeLaPhraseDuRetard` | 5 rangées |
| diamètre du témoin du temps | `tailleDuTemoin` | 36 unités |
| rangées de la phrase du combat suspendu | `rangeesDeLaPhraseDuCombat` | 2 rangées |
| largeur de la page des commandes | `largeurDeLaPage` | 1640 unités |
| marge de la page | `margeDeLaPage` | 40 unités |
| écart entre les deux colonnes de la page | `ecartEntreLesColonnes` | 48 unités |
| taille du texte de la page | `tailleDuTexteDeLaPage` | 22 points |
| taille du signe d'un bouton sur la page | `tailleDuSigneDeLaPage` | 17 points : à 800 de haut (le Steam Deck), 12,6 pixels, au-dessus de la taille minimale du texte |
| hauteur d'une rangée de la page | `hauteurDUneRangeeDeLaPage` | 30 unités |
| écart entre deux textes d'une colonne | `ecartEntreLesTextesDeLaPage` | 10 unités |
| hauteur du titre de la page | `hauteurDuTitreDeLaPage` | 72 unités |
| rangées de la ligne du retour | `rangeesDuRetourDeLaPage` | 1 rangée |
| largeur de référence de la toile | `largeurDeReference` | 1920 pixels |
| hauteur de référence de la toile | `hauteurDeReference` | 1080 pixels : une unité vaut un pixel à cette hauteur |

**À revoir à la démo** : l'écart entre deux lignes est passé de 18 à 10, puis à 4 unités
pour que la pause tienne dans la toile de 1080 unités, équipement relié ; la marge du panneau est passée
de 48 à 34 unités pour que la pause à huit lignes, « Chiffres des dégâts » comprise, y tienne avec la
rangée des quatre contraintes ;
il resserre aussi les lignes de l'écran de mort et de l'écran de fin. Les rangées des
phrases ne peuvent pas servir de levier : la phrase du retard remplit ses cinq rangées au
repos. « Battement au sol » est placée juste sous « Retard du son », avec les autres
réglages du temps.

### Ses preuves

```
dotnet test coeur/Larsen.Coeur.sln --filter JugementDuTemps
dotnet test coeur/Larsen.Coeur.sln --filter Calibrage
dotnet test coeur/Larsen.Coeur.sln --filter MorceauDeSynthese
```

- `JugementDuTemps` : 201 gestes placés à l'échantillon près, de −200 à +200 ms
  tous les 2 ms autour d'un temps (120 battements par minute, 48 kHz), sont
  classés comme la fenêtre le veut, pour des demi-fenêtres de 40, 90 et 150
  ms. Les bornes sont sur le temps, et l'échantillon d'après ne l'est plus. Un
  décalage de +30 ms ou de −45 ms déplace la fenêtre d'autant. Une épreuve
  sans geste échoue, et un juge fautif (qui oublie le décalage, ou rapporte le
  geste à un autre temps) est vu mal classé.
- Les tests EditMode `Larsen.Tests`, joués par le passage du PC :
  - `HorlogeDuMorceauTests` prouve les cinq minutes à 10 ms ;
  - `GesteSurLeTempsTests` prouve qu'une attaque hors du temps part à la
    pression, touche au même pas qu'une attaque sans morceau, et donne
    exactement les dégâts du coup, qu'un dash hors du temps parcourt toute
    sa distance, et qu'une parade hors du temps bloque toute sa durée ; une
    parade ou un dash sur le temps retient son temps, hors du temps -1 ;
  - `HerosTests` couvre les phases de la parade, et `VieDuHerosTests` les
    points de vie, le coup reçu et la chute ; `HalteTests` (« La run ») prouve
    que l'entrée dans la halte rend tous les points de vie ;
  - `MannequinTests` : le mannequin porte son nom avant le premier coup, qui le
    tait ; un vrai coup hors du temps puis un sur le temps sont retenus avec leurs
    dégâts et « hors du temps » puis « sur le temps », d'après le coup de la suite
    parti, et leur chiffre dit « 15 » puis « 22 » avec les réglages livrés ; sans
    morceau, le coup n'est ni l'un ni l'autre ; la relance remet les compteurs
    à zéro et le nom ; sa toile est sous la pause, sans entrée, sans parent, et
    jamais fabriquée dans la scène en édition ; le héros marche pour de vrai de sa
    place de départ jusqu'au cercle, puis le long du bord sud jusqu'aux murs
    ouest et est, à 1280 × 720, 1600 × 900, 1920 × 1080 et 1280 × 800 : à chaque
    pas, le rectangle du nom, puis celui d'une trace de 88 coups, reste dans
    l'écran et ne coupe aucun rectangle de l'interface, tirés de la fonction de
    chaque écran (le panneau entier quand il est affiché, son seul rappel quand il
    est replié : la marche se joue des deux façons), et sur la même marche l'ancienne
    pose, au point du monde, sort de l'écran ou coupe l'interface ; à 1280 × 720,
    1600 × 900, 1920 × 1080 et 1280 × 800, le héros placé là où le point du texte
    tombe sous le panneau entier et sous lui seul (une recherche dans l'arène ; sans
    place, le test échoue) : le panneau affiché, le texte l'évite et quitte son point ;
    la salle en combat et le panneau replié, il reste à son point du monde, là où le
    panneau entier se trouvait, hors du rappel et de tout autre rectangle ; un texte
    posé sous le panneau, hors de l'écran ou vide est vu fautif ; vingt vraies attaques d'un vrai héros,
    pressées de 25 ms en 25 ms sur un temps (120 battements par minute, demi-fenêtre
    de 90 ms), qui enchaînent les trois coups de la suite, donnent 7 traces « sur le
    temps » aux dégâts du coup parti plus le bonus et 13 « hors du temps » aux dégâts
    du coup, et la charge de l'ultime gagne un cran par trace « sur le temps » et
    aucun sinon ; le test échoue si toutes les traces disent la même chose, ou si
    les vingt coups ne passent pas par chacun des trois ;
  - `AnneauDuTempsTests` : battement caché (le départ), aucun rendu n'est allumé
    sur 600 temps sans geste, et le même contrôle sur un battement affiché les voit
    allumés (il sait échouer) ; vingt gestes hors du temps ne montrent rien ;
    un geste sur le temps allume l'anneau à l'image de la pression, à la taille de
    l'éclat et blanchi ; il s'éteint après `dureeDeLEclat` d'horloge audio, et pas
    parce que les images passent (un rendu laissé allumé est vu) ; avec le
    catalogue livré (`UnGesteSurLeTempsNeFaitPartirQueLaBanqueDuGesteJuste`), une
    attaque hors du temps ne fait partir que le sifflement de son coup, et une
    attaque sur le temps le sifflement et un seul son de la banque `geste_juste`,
    sans autre son du temps ; l'anneau n'a pas de source
    audio ; sans morceau qui joue, il reste éteint ; battement affiché :
    l'amplitude et la durée des réglages sur l'horloge audio, rien avant le
    premier échantillon, aucun décalage calibré, et l'éclat qui s'ajoute au
    battement ; l'anneau suit le héros, a le maillage et la matière des
    réglages, froide et jamais celle du danger ;
  - `EntreesDuTempsTests` : les liaisons, Entrée qui valide comme Espace, une
    poussée du stick = une pression, le seuil de la donnée, la molette, la
    description qui suit une liaison changée ;
  - `EcranDuTempsTests` : les huit lignes (« Battement au sol » entre « Retard du
    son » et « Chiffres des dégâts », celle-ci juste avant « Commandes et règles »,
    « Répertoire » juste avant « Quitter le jeu » et juste après « Commandes et
    règles », le tour dans les deux sens),
    la tolérance dans ses bornes, la
    molette et ◄ ►, le clic, le calibrage, quitter et sa confirmation, les
    phrases, la ligne des touches, le panneau opaque qui couvre le texte aux
    deux tailles ; le retard réglé à la main (un cran par pression, borné,
    enregistré, le cran lu de la donnée, la mesure en cours abandonnée) ; la
    phrase de la mesure qui nomme ses touches et suit une liaison changée ; le
    refus qui porte la dispersion mesurée et celle de la donnée, la réussite
    sa valeur ; les plages affichées qui suivent les réglages, la flèche
    éteinte à sa borne, aux deux bornes de chaque réglage ; la ligne du battement
    au sol : « caché » au départ et dit dans son nom, sans phrase, droite et gauche
    l'affichent et le cachent et l'enregistrent, valider le bascule sans fermer
    la pause ni changer de ligne, un clic sur ► ou ◄ le règle et choisit la
    ligne, un clic sur la ligne le bascule, la molette ne le change pas (elle
    change la tolérance et en choisit la ligne), et gauche et droite hors d'une
    ligne de réglage ne le changent pas ; la ligne des chiffres des dégâts, sur le
    même modèle : « affichés » au départ et dit dans son nom, sans phrase, gauche
    les cache et droite les affiche et chaque état est relu du fichier, valider
    les bascule sans fermer la pause, un clic sur ◄, ► ou la ligne les règle, la
    flèche du bout est éteinte, la molette ne les change pas ; le pointeur qui
    bouge sur une ligne la choisit, valider agit sur elle seule, un pointeur
    immobile ne choisit rien, une mesure en cours survit au pointeur qui passe
    sur une autre ligne, une seule ligne désignée ; la phrase du combat
    suspendu, qui dit le combo du héros et son délai dans les trois cas (délai
    en cours, combo qui retombe, combo nul) et tient dans ses rangées au combo
    le plus haut ; les emplacements du butin dits sous elle (« rien » d'abord,
    puis le nom à l'écran de l'objet équipé, relu à la réouverture, puis « rien »
    après avoir vidé l'équipement), sur les rangées des réglages du butin, avec un
    panneau de la même hauteur quoi que le héros porte, et plus haut que sans
    équipement des seules rangées réservées et de leur écart ; avec
    l'équipement relié, le panneau tient à l'écran et la page aussi, aux quatre
    tailles, au pire des noms ; combat suspendu 60 s d'horloge audio, le délai dit à
    l'ouverture est le nombre de marques allumées à la reprise ; la page « Commandes et règles », qui
    s'ouvre et se referme, porte à gauche les rangées du panneau en icônes (les mêmes que
    les légendes : une icône par bouton, une pointe, une icône par coup ; les boutons de
    la famille de l'appareil, lettres, formes ou clavier) et
    à droite exactement les cinq phrases de règles, dans l'ordre et avec leurs rangées
    (une phrase retirée de la liste est vue ; sans couches, quatre phrases ; une liaison
    changée change l'icône ; aucune ligne en texte : tout ce qu'elle écrit de plus est le
    signe d'un bouton, d'un mot ; elle prend la hauteur de la plus haute de ses deux
    colonnes ; une icône qui sort de sa colonne, une page trop basse pour ses icônes sont
    vues), la phrase du combo, qui ne nomme aucune couche et reste la
    même à chaque ouverture, sans objet, avec un rare porté ou l'équipement vidé, sans que
    la page bouge d'un pixel, une rangée de trop vue comme
    un blanc (la preuve se fait sur la phrase de la vie), et dont les textes
    tiennent aux quatre
    tailles d'écran (une page trop étroite est vue fautive) ; la hauteur du panneau et la place
    des lignes, les mêmes au repos, pendant la mesure, après un refus, après
    une réussite et pendant la confirmation ; le témoin, allumé sur le temps,
    éteint entre deux, retardé du décalage, au repos pendant toute la mesure
    même sur le temps entendu, et qui rebat quand la mesure finit, est
    refusée ou abandonnée ; le sens du retard, prouvé avec un son entendu 60 ms
    en retard : le cran dans le sens que la phrase nomme rapproche le témoin du
    son (le battement lu au même instant monte ou baisse comme le témoin se
    déplace, l'écart en ms diminue), l'autre l'en éloigne, pour un témoin avant
    le son (décalage 0) comme après (120 ms) ; le signe nommé qui suit le
    calcul de l'échantillon du témoin, et ce calcul lui-même ; le nom de la
    tolérance, qui dit « avant ou après le temps » et suit un cran ;
  - `PauseAuxTroisMaterielsTests` : le parcours complet, la sortie et le retard
    réglé à la main (Q et D ; ◄ ►, molette ; croix, stick), au clavier sans
    flèche, à la souris et à la manette, chaque pression traversant les
    liaisons, la première abandonnant une mesure en cours, le fichier relu au
    bon nombre de crans ; le battement au sol, caché au départ : au clavier (D
    l'affiche, Q le cache, Entrée et Espace le basculent), à la souris (► l'affiche,
    ◄ le cache, un clic sur la ligne le bascule, la molette change la tolérance et
    pas lui) et à la manette (la croix et le stick l'affichent et le cachent, le
    bouton du bas le bascule), chaque changement enregistré et le fichier relu au
    même état, la pause refermée et les entrées du héros rendues ; la page
    « Commandes et règles » ouverte et refermée
    à chaque matériel (la manette y monte de trois lignes depuis « Reprendre ») ;
    une liaison retirée fait échouer son matériel ;
  - `PageDuRepertoireTests`, sur la scène de la run en essai, avec un fichier du
    joueur à soi (rouge d'abord : sans la sixième ligne, valider « Répertoire »
    n'ouvre rien) : un fichier qui connaît dix objets (les neuf de départ et
    `faux-a-cable`) ouvre la page à la place du panneau, en trois rangées de cinq
    cases dans l'ordre du butin, chaque rangée centrée ; chaque objet connu a la
    couleur de sa rareté et son nom sous la case, chacun des cinq inconnus la
    couleur de l'inconnu (qui n'est ni celle d'une case vide, ni celle du panneau,
    ni d'une rareté) et pas de nom ; le compte dit « 10 sur 15 », le retour nomme
    les touches des liaisons ; valider, cliquer, reprendre et ouvrir referment la
    page sur sa ligne, monter ou descendre dessous ne change pas de ligne, fermer
    la pause referme la page, un clic sur la ligne l'ouvre ; une seule page est
    ouverte à la fois, dans les deux sens ; partie d'un répertoire qui ne connaît
    que la hache, la run arrive à la halte et la page rouverte compte les objets
    que l'étal a dressés, ses cases refaites (aucune ne reste de l'ouverture
    d'avant) ; sans run, ou sans réglages du butin, la page ne s'ouvre pas et le
    journal le dit ; au pire (les quinze objets connus, tous les noms montrés), la
    page tient de 1280 × 720 à 1920 × 1080 et en 1280 × 800, et sa hauteur est
    celle des réglages ; le contrôle sait échouer : une page sans objet, une page
    sur une toile trop petite, une page trop étroite pour ses cinq places, une place
    trop étroite pour son nom (qui revient à la ligne), deux places qui se
    chevauchent, un compte ou un retour posé sur une rangée sont vus fautifs ; au
    clavier (Échap, Z, Entrée ; Entrée et Échap referment), à la souris (un clic sur
    la ligne l'ouvre, un clic sur la page la referme) et à la manette (Start,
    croix, bouton du bas ; bouton de droite, Start et bouton du bas referment),
    chaque pression traversant les liaisons ;
  - `SonDeLInterfaceTests` : choisir « Répertoire » et le valider sonnent une fois
    chacun, comme les autres lignes ;
  - `PremierLancementTests` (« Le premier lancement ») : sans fichier, la pause
    s'ouvre sur Retard du son, sans choix compté, les entrées du héros coupées et
    le combat suspendu, avec exactement le texte d'une pause ouverte à la main sur
    la même ligne, et rien n'est encore écrit ; la reprendre par le bouton est, par
    Start ou en validant « Reprendre » écrit les valeurs en cours, relues ensuite
    comme un fichier lu, et le lancement suivant reste fermé ; avec un fichier, le
    jeu s'ouvre sur l'arène ; un fichier abîmé rouvre la pause une fois (le journal
    le dit), puis il est réécrit ; une mesure réussie puis reprise garde le
    décalage mesuré, une mesure interrompue par la reprise enregistre les valeurs
    de départ ; la reprise enregistre le battement au sol (caché, ou affiché s'il
    a été réglé pendant cette pause) ; un fichier sans la clé du battement ouvre
    sur l'arène, battement caché, et compte comme lu ; quitter, puis la fermeture
    qui suit, n'écrit rien ; une pause ouverte à la main et reprise n'écrit rien.
  - `PreferencesDuTempsTests` : seul un fichier trouvé et lu est dit lu, jamais un
    fichier absent, abîmé, ou juste enregistré ; le battement au sol est caché au
    départ, affiché il s'enregistre et se relit, et caché de nouveau aussi ; un
    fichier sans la clé du battement se lit (compté lu, ses autres valeurs
    gardées) et y vaut « caché ».
- La capture `-larsenScenario geste-sur-le-temps`, regardée à l'œil :
  « 1-sol-nu », le héros face au mannequin, l'horloge figée pile sur un temps, le
  sol nu sous lui (le scénario échoue si l'anneau se dessine) ; « 2-eclat », le
  coup pile sur le temps, l'éclat blanc à ses pieds et « 15 » sur le mannequin
  (le scénario échoue si l'anneau n'est pas allumé à la taille de l'éclat ou si
  le coup ne porte pas son bonus), la pression ne faisant partir qu'un
  `geste_juste` et le sifflement du coup ; « 3-reglages », la pause, calibrage en
  cours.
- La capture `-larsenScenario pause`, regardée à l'œil : la pause ouverte sur
  une annonce (la zone disparaît), le combo monté à 3 et dit dans la phrase du
  combat avec son délai (« Combo : 3, qui commence à retomber dans 2 temps. ») ;
  la mesure en cours, ses touches nommées et
  le témoin au repos, l'horloge pourtant sur un temps ; la mesure refusée, ses chiffres et la voie à
  la main ; la page « Commandes et règles » à la place des lignes (le panneau des
  commandes en icônes, les cinq phrases de règles, le titre, le retour) ; la confirmation de
  quitter ; le retard réglé à la main, le témoin retardé d'autant, une ligne
  survolée, et la phrase du retard qui dit dans quel sens le régler ; la ligne
  « Battement au sol » passée sur « affiché ».

## L'affichage, la manette et l'écran du Deck

Le jeu se joue d'un trait sur le Steam Deck, à la manette seule, du premier
lancement à « Run finie » ou à la chute.

- **L'affichage.** Le jeu construit se lance en plein écran à la taille de
  l'écran, synchronisation verticale active, 60 images par seconde au plus ;
  ces chiffres vivent dans
  `unity/Assets/Larsen/Affichage/Resources/ReglagesDeLAffichage.asset`, appliqués
  avant la première scène (`AffichageDuJeu`). Tous les niveaux de qualité du
  projet ont la synchronisation de la donnée. La synchronisation verticale
  active, le moteur ne lit plus le plafond : le jeu suit alors l'écran, 60
  images par seconde sur l'écran à 60 Hz du Deck, 90 sur un écran à 90 Hz. Le
  plafond ne vaut que synchronisation coupée. C'est à revoir sur le Deck,
  l'affichage de performance ouvert. L'éditeur, la capture et les tests ne
  changent pas l'affichage de la machine. Le seuil de la finition est d'au
  moins `imagesParSecondeAuMoins` (60) images par seconde, tenu par
  `partDesImagesTenues` (99 sur 100) des images, mesuré en jeu sans
  synchronisation verticale ni plafond ; il ne règle rien, il juge la commande
  de mesure de la cadence.
- **La manette seule.** Chaque geste de chaque écran a une liaison de manette :
  le héros (marcher, frapper, dasher, parer, la spéciale, l'ultime, équiper),
  le seuil (équiper), l'étal (acheter ou reprendre), la pause (l'ouvrir, la
  reprendre, choisir une ligne, changer un réglage, valider ; quitter, c'est
  valider sur sa ligne), l'écran de mort et l'écran de fin (relancer, et changer
  l'objet gardé : la croix, le stick gauche, les flèches, Q et D). Les
  gestes se lisent dans les liaisons des entrées telles qu'elles valent, jamais
  dans une liste recopiée (`Gestes` de chaque écran, `Manette`). La souris et
  le clavier doublent la manette : le clic, la molette et le pointeur n'ont pas
  de manette, mais chacun double un geste qui en a une.
- **L'écran du Deck.** Tout tient en 1280 × 800 avec l'habillage, à chaque état
  de la run. Au départ, en combat, au seuil, à la halte et au boss, aucun
  rectangle de l'interface affichée n'en coupe un autre ni ne sort de l'écran.
  La mort, la fin et la pause sont des écrans posés sur un voile : ils couvrent
  l'interface du dessous, et leur panneau et leurs lignes tiennent à l'écran.
  Aucun texte n'est plus petit que `tailleMinimaleDuTexte` (12 pixels). Le plus
  petit d'aujourd'hui fait 14 pixels : le panneau des commandes et les mots du
  combo.
- **Le build.** Le build reste celui de Windows, joué sur le Deck par Proton.
  C'est à revoir à la démo, avec l'ouverture sur la pause.

### Les réglages de l'affichage

Un test garde ce tableau égal à l'asset. Le texte de la valeur commence par le
nombre de l'asset (pour le mode d'écran, la valeur de `FullScreenMode` ; un
nombre décimal s'écrit avec une virgule).

| réglage | champ | valeur |
|---|---|---|
| mode d'écran | `modeDEcran` | 1 (plein écran fenêtré, à la taille de l'écran) |
| synchronisation verticale | `synchronisationVerticale` | 1 image de l'écran par image du jeu |
| images par seconde au plus | `imagesParSecondeAuPlus` | 60 images par seconde |
| taille minimale du texte | `tailleMinimaleDuTexte` | 12 pixels |
| images par seconde au moins, seuil de la finition | `imagesParSecondeAuMoins` | 60 images par seconde |
| part des images tenues au seuil | `partDesImagesTenues` | 0,99 (99 images sur 100) |

### Ses preuves

Les tests EditMode `Larsen.Tests`, joués par le passage du PC :

- `AffichageTests` : la donnée se charge par `Resources`, à ses chiffres
  valides ; `AffichageDuJeu.Appliquer` règle la synchronisation verticale et
  le plafond d'images de l'asset livré, puis ceux d'un asset aux chiffres
  changés ; des réglages absents ne changent rien, et le journal le dit ; chaque
  niveau de `QualitySettings.asset` porte la synchronisation de la donnée (un
  niveau changé, un fichier sans niveau sont vus) ; ce tableau est égal à
  l'asset (une ligne retirée, une valeur changée, une ligne en trop sont vues).
- `ManetteSeuleTests` : pour le héros, le seuil, l'étal, la pause, l'écran de
  mort et l'écran de fin, sur les entrées réelles de chacun, aucun geste sans
  liaison de manette ; chaque action publique des entrées du héros et de la
  pause, lue par réflexion, appartient à un geste ; le seuil, l'étal, la mort et
  la fin portent les actions mêmes qu'ils lisent, la mort et la fin deux gestes,
  relancer (valider, le clic) et changer l'objet gardé (gauche, droite, le stick),
  chacun avec sa liaison de manette. Les erreurs sont vues : un
  geste au clavier et à la souris seuls, un composite au clavier seul, le bouton
  de manette de l'attaque remplacé par une touche, une action hors de tout
  geste, une liste vide.
- `TrancheEn1280x800Tests` : en 1280 × 800, l'interface du départ (le panneau
  des commandes entier), celle du combat (sa rangée repliée), celle du seuil (les
  mots des deux portes, la carte de l'objet), celle de la halte (l'étal et sa
  carte) et celle du boss (la barre, le mot de sa porte) : aucun rectangle n'en
  coupe un autre ni ne sort de l'écran, chacun tiré de la fonction de son écran ;
  la mort et la fin tiennent dans l'écran, lignes comprises, et aussi avec la
  rangée des objets gardés au pire (trois objets aux noms les plus longs, chacun
  sur sa ligne, le répertoire et la ligne des touches du choix), et la pause
  aussi, panneau (ses huit lignes) et page des commandes, avec et sans l'équipement
  (la page du répertoire a sa preuve dans `PageDuRepertoireTests`). Une carte posée sur la Vie,
  une liste vide, une rangée sur un panneau trop étroit, un cadre hors du choix
  et un nom trop long sont vus.
- `TrancheEn1280x800TextesTests` : les écrans montés en scène, au départ, en
  combat, au seuil, à la halte, à la halte du boss et dans son combat, à la
  mort et à la fin (le héros portant trois objets : la rangée, ses noms, le
  répertoire et les touches du choix comptent), dans la pause et sur ses deux
  pages (les commandes, et le répertoire aux noms de ses objets connus ; le nom
  d'un objet inconnu est vide, donc non compté). Chaque texte actif compte pour
  sa taille, `fontSize` et chaque `<size=N>`, multipliée par l'échelle de sa
  toile à 800 pixels de haut. Le plus petit vaut au moins
  `tailleMinimaleDuTexte`. Un texte de 11 pixels, un `<size=10>` et une toile
  qui suit la hauteur sont vus ; aucun texte ramassé échoue.

La capture `-larsenScenario tranche`, regardée à l'œil, montre la run habillée
d'un bout à l'autre :

- le premier lancement, la pause sur Retard du son ;
- après la reprise, l'arène et ses deux cercles, le second lancement fermé ;
- une salle en combat, un ennemi en pleine annonce ;
- le seuil, son objet et sa carte ;
- la halte et son étal ;
- le boss et sa barre ;
- l'écran de fin, « Run finie ».

### Ce que le propriétaire essaie manette en main

La preuve de l'étape, que seul le propriétaire donne. Sur le Steam Deck, il
efface `temps.json` s'il existe (le dossier de données du jeu, sous Proton), et
lance le build :

- la pause s'ouvre sur « Retard du son » : il valide, tape huit fois sur les
  tambours, lit la valeur, et reprend ;
- il joue d'un trait, manette seule, sans clavier ni geste à connaître :
  l'arène, ses deux cercles, les douze salles, les trois haltes, la porte
  « boss », le boss, jusqu'à « Run finie » ou à sa chute ;
- il quitte par la pause, puis relance : le jeu s'ouvre droit sur l'arène, son
  réglage gardé.

Il dit si c'est habillé, calibré, et si ça tient sur le Deck : tout lisible
dans l'écran, et les images par seconde de l'affichage de performance.

## Les ennemis

Cinq types d'ennemis, qui ne se jouent pas pareil : le **contact**, le
**tireur** et le **lourd**, ceux de l'arène, puis le **rôdeur** et le
**mortier**, ceux des Orgues, le second lieu. Leur code vit dans
`unity/Assets/Larsen/Ennemis/` ; c'est le même pour les cinq, et seuls leurs
réglages les distinguent. Chaque type a son asset, et le catalogue
(`CatalogueDesEnnemis.asset`) les rassemble : une salle demande ses ennemis par
leur nom. Le rôdeur et le mortier existent en données : aucune salle de la run
du jeu ne les demande encore.

| type | ce qui le distingue | comment y répondre |
|---|---|---|
| contact | il vient au corps à corps, vif ; un disque près de lui, annoncé un seul temps ; il peut frapper sur chaque temps | parer, dasher, ou sortir du disque |
| tireur | il s'arrête loin ; un couloir droit vers le héros ; son tir part sur le contretemps et frappe sur le temps qui suit | faire un pas de côté, ou le parer : sur le temps, le tir lui est renvoyé |
| lourd | lent, large et solide ; un grand disque, annoncé quatre temps ; il frappe un temps sur deux, et fait deux fois plus mal | sortir du disque, ou parer au bon moment : sa longue annonce laisse le temps de parer trop tôt |
| rôdeur | petit et vif ; un petit disque près de lui, annoncé un seul temps ; il peut frapper sur chaque temps, mais n'a que peu de vie | parer sur le temps, ou le frapper avant qu'il n'arrive : son annonce, aussi courte que celle du pillard, ne laisse guère le temps de sortir du disque |
| mortier | lent ; il s'arrête loin et pilonne : son disque tombe sept mètres devant lui, annoncé trois temps, au temps 2 de chaque cycle de quatre | sortir du disque, ou venir au contact : collé à lui, on est à l'abri, et on le fait taire |

**Le temps de leurs coups se lit sur l'horloge audio**, comme le jugement d'un
geste : chaque attaque s'annonce un nombre entier de temps à l'avance et frappe
sur un temps de la carte. Seuls leur marche et le déplacement qu'un coup du
héros leur donne comptent en secondes de jeu.

**Le motif.** Chaque type a son motif rythmique, écrit en temps du morceau : un
cycle de `periodeDuMotif` temps, et les temps de ce cycle où son coup peut
frapper (`tempsDuMotif`). Le temps k de la carte est du motif quand k modulo la
période est l'un de ces temps.

- Le contact : période 1, temps 0. Il peut frapper sur chaque temps.
- Le lourd : période 2, temps 0. Il frappe un temps sur deux, les temps pairs.
- Le tireur : période 2, temps 1. Son tir frappe sur l'autre temps, les temps
  impairs : le lourd et le tireur ne frappent jamais ensemble. Son tir part de
  lui `avanceDuDepart` d'un temps avant de frapper : une moitié, donc **sur le
  contretemps**.
- Le rôdeur : période 1, temps 0. Il peut frapper sur chaque temps, comme le
  contact.
- Le mortier : période 4, temps 2. Il frappe au temps 2 de chaque cycle de
  quatre (les temps 2, 6, 10…), un temps pair : il peut tomber avec le lourd,
  jamais avec le tir.
- Une attaque décidée frappe sur le premier temps de son motif qui laisse à
  l'annonce ses `tempsDAnnonce` temps entiers ; l'annonce commence ce nombre de
  temps avant la frappe.
- Un motif faux (une période sous 1, aucun temps, un temps hors du cycle) ne
  frappe jamais : l'ennemi approche mais n'attaque pas, et le catalogue le dit
  dans ses fautes.

**Tout coup frappe sur un temps entier.** Le jugement d'un geste ne connaît que
les temps entiers : un coup qui frapperait sur le contretemps ne pourrait pas
être renvoyé par une parade « sur le temps ». C'est donc le *départ* du tir qui
tombe sur le contretemps, vu et entendu, et sa frappe sur le temps qui suit.

**Ce qu'il fait, état par état**

- **Attente.** Son état de départ : il reste à sa place, ne marche pas, ne
  décide aucune attaque, n'a pas de zone. Il s'éveille quand le héros est à
  moins de `porteeDEveil` de lui (de centre à centre), ou dès qu'un coup le
  touche, et approche au même pas : posé à portée de frappe, il s'éveille et
  décide dans le même pas. Éveillé, il ne se rendort pas, même après sa chute
  et son retour. La
  musique, l'éclat de l'anneau, le jugement, le combo et son érosion jouent normalement
  pendant qu'il attend : le joueur lit, puis essaie ses gestes sur le
  mannequin, et décide du moment où le combat commence en allant à l'ennemi.
- **La sortie de la neige.** Un type qui a une marque (`tempsDeLaMarque`,
  `tempsDeLaSortie` et `rayonDeLaMarque` réglés : le pillard seul) sort de la
  neige quand une salle le fait entrer, que sa vague parte par ses temps ou par
  les ennemis restants. Du temps de l'horloge audio où il entre jusqu'à
  `tempsDeLaMarque` temps plus loin, seule sa marque se voit : un disque plat de
  `rayonDeLaMarque`, au sol sous sa place, dans la matière froide de l'anneau
  (`matiereDeLaMarque` du catalogue), jamais la couleur du danger ; son corps
  est caché. Puis, pendant `tempsDeLaSortie` temps, son corps monte du sol, sa
  racine allant d'une hauteur de corps sous sa place jusqu'à elle, et la marque
  s'efface à la fin. Les deux bornes sont des temps de l'horloge audio. Tout ce
  temps, il est éveillé mais ne marche pas, ne décide aucune attaque, n'a pas
  de zone, ne se laisse pas toucher (le coup du héros, le renvoi, le coup fort
  ne lui font rien) et son corps n'arrête personne ; il a son repère au bord de
  l'écran comme un ennemi debout. La pause n'arrête pas sa sortie, lue sur
  l'horloge audio comme une récupération. Sortie finie, il est à sa place et
  approche au pas qui suit. À 120 battements par minute, le pillard est dehors
  1 s après son entrée. Un type sans marque, ou un ennemi entré sans morceau qui
  joue, s'éveille tout de suite, comme avant. Le corps du pillard ne fait
  aucun geste propre en sortant : il monte au repos.
- **Approche.** Il marche droit sur le héros, à sa vitesse, jusqu'à la portée de
  déclenchement (de centre à centre), sans la dépasser.
- **À plusieurs.** Un type qui règle `ecartAutourDuHeros` et `annoncesEnsemble`
  (le pillard seul) ne fait pas la queue : dans une salle, ses ennemis forment
  une meute (`MeuteDesEnnemis`, une par type et par salle, vidée à la remise).
  - *Les places.* Elles sont sur un anneau autour du héros, de rayon
    `porteeDeDeclenchement`, à angles égaux ; leur nombre est le plus grand qui
    garde deux places voisines à au moins `ecartAutourDuHeros` l'une de l'autre,
    soit ⌊π / asin(écart / 2 r)⌋ : 8 places pour le pillard (2,5 m, 1,8 m), à
    1,91 m l'une de l'autre. Les places suivent le héros ; leur angle est fixe.
  - *Prendre une place.* Le premier ennemi qui en prend une fixe l'angle de
    l'anneau dans son axe vers le héros : seul, il marche droit sur lui, comme
    avant. Les suivants prennent la place libre la plus proche d'eux. Chacun
    garde la sienne jusqu'à sa chute. Sans place libre, il attend sur un anneau
    plus large (la portée plus l'écart), dans son axe, et prend une place dès
    qu'une se libère.
  - *Y aller.* Il va vers sa place autour du héros sans le traverser : sa
    distance au héros va vers la portée pendant que son angle va vers celui de
    sa place, par le plus court, dans la même part de chaque pas.
  - *Annoncer.* Il ne décide son attaque qu'arrivé à sa place, au pas qui l'y
    amène, et tant que moins de `annoncesEnsemble` ennemis de sa meute sont en
    annonce : deux pillards au plus annoncent en même temps. Son coup, lui, ne
    change pas : il frappe sur un temps de son motif, lu sur l'horloge audio.
  - *Tourner.* Refusé, il tourne : quand la place suivante est libre, il la
    prend en gardant la sienne, y passe à `vitesseEnTournant`, et rend
    l'ancienne en y arrivant ; il peut alors annoncer. Distancé de plus d'un
    écart de sa place par un héros qui fuit, il passe à sa vitesse d'approche.
  - Sans meute (un type qui ne la règle pas, ou un ennemi hors d'une salle),
    rien ne change.
- **Annonce.** À portée, il décide son attaque, au pas même qui l'y amène :
  un corps ne fait pas un déplacement plus court que son plus petit pas, et
  l'ennemi resterait sinon planté à un cheveu de sa portée devant un héros
  immobile. Elle frappe sur le premier
  temps de son motif, au plus tôt `tempsDAnnonce` temps après le prochain temps
  de l'horloge (ou le temps même, si l'échantillon en cours tombe dessus), et
  commence `tempsDAnnonce` temps avant sa frappe. Une carte à liste de temps
  qui finit avant la frappe ne lance aucune attaque. L'ennemi reste planté pendant
  l'annonce. La pause ouverte pendant l'annonce l'abandonne (état suspendu,
  plus bas).
- **La zone.** Sa forme est celle du type (`formeDeLaZone`), fixée au moment de
  la décision ; elle ne bouge plus ensuite.
  - *Un disque* (le contact, le lourd, le rôdeur, le mortier), de rayon
    `rayonDeLaZone`, dont le centre est posé `avanceeDeLaZone` devant l'ennemi,
    vers le héros. Il touche un corps à moins d'un rayon de zone plus un rayon
    de corps de son centre. Le disque du mortier est posé à 7 m de lui, de 2 m
    de rayon : il tombe sur un héros à sa portée de déclenchement (8 m), et un
    héros collé à lui, à moins de 4,5 m, est hors du disque.
  - *Un couloir* (le tireur), qui part `avanceeDeLaZone` devant l'ennemi, vers
    le héros, long de `longueurDeLaZone` et large de `largeurDeLaZone`. Il
    touche un corps qui chevauche son rectangle : un pas de côté en sort.

  La zone se voit à partir de l'instant du temps du début, se remplit en ligne
  droite et est pleine sur le temps de la frappe : le disque depuis son centre,
  le couloir depuis l'ennemi vers son bout. Avant le début et après la
  résolution, elle ne se voit pas.
  Elle se dessine au sol, à `hauteurDeLaZone` : un contour fixe, large de
  `epaisseurDuContour`, et un remplissage. Le disque est fait de
  `segmentsDeLaZone` pans ; le couloir, d'un cadre et d'un rectangle qui
  s'allonge.
- **Le tir.** Un coup dont l'`avanceDuDepart` n'est pas nulle est un tir : il
  part de l'ennemi cette part de temps avant sa frappe. Un trait, un disque de
  rayon `rayonDuTrait`, court alors le long du couloir, de l'ennemi à son bout,
  et y arrive sur le temps de la frappe ; il ne se voit qu'entre le départ et
  la frappe. Le trait ne change pas ce que le coup touche : tout le couloir
  frappe sur son temps.
- **La note.** L'ennemi fait entendre la note de son type (`frequenceDuSon`,
  son partiel, sa durée, son volume) à l'image où sa zone apparaît, et de
  nouveau à celle où son tir part : grave pour le lourd, aiguë pour le tireur,
  entre les deux pour le rôdeur (392 Hz) et le mortier (110 Hz). Aucune note
  n'est portée par deux types, ni par un type et une attaque du premier boss ou
  du sonneur : on sait ainsi lequel attaque sans le regarder. Le rôdeur devait
  sonner à 330 Hz, que le battant du sonneur porte déjà : il passe à 392 Hz, à
  revoir à l'oreille une fois les Orgues jouées.

  La zone et le trait ne lisent que ce que l'automate de l'ennemi a lu sur
  l'horloge audio : des images qui passent sans que l'horloge bouge ne les
  changent pas. Leur matière, `Rendu/Danger.mat` (non éclairée, transparente,
  un vert spectral), porte la couleur du danger. Le corps de l'ennemi,
  `Rendu/Ennemi.mat`, est d'un bleu sombre : il n'est pas une attaque.
- **La résolution.** Le coup se résout à l'instant de la frappe plus un retard :
  la fin de la fenêtre où un geste du joueur, corrigé de son décalage calibré,
  est encore sur le temps de la frappe. Ce retard n'est jamais négatif, donc le
  coup ne se résout jamais avant son temps. Ce que le coup fait au héros est
  écrit dans « La défense » plus bas.
- **Récupération.** Après le coup, jusqu'au temps de la frappe plus
  `tempsDeRecuperation`, puis il approche de nouveau.
- **Étourdi.** Quand son coup lui est renvoyé : son attaque est perdue, et il
  reste planté jusqu'au dernier temps atteint plus `tempsDEtourdissement`.
- **Repoussé.** Un coup du héros (l'attaque, « Les impacts ») le repousse de
  la part du recul de sa ligne fois `distanceDuRecul`, en `dureeDuRecul`, dans
  le sens du coup : au sol, du héros vers lui, à l'image du coup. Sur le
  pillard (0,5 m), le premier coup de la suite le repousse de 0,5 m, le
  deuxième de 0,6 m, le coup de dash de 0,8 m ; le troisième, un coup fort, le
  projette (plus bas). Son état ne change pas. Il ne bouge pas s'il est sans
  recul (`sansRecul`, le lourd et le mortier), ni en annonce : il reste planté,
  sa zone ne bouge pas, et son coup frappe sur son temps.
- **La perte d'élan.** Son recul fini, debout, il a perdu son élan : il ne
  marche ni ne décide d'attaque pendant `dureeDeLaPerteDElan` (0,25 s, sous
  `dureeMaximaleDeLaPerteDElan`, 0,5 s), en secondes de jeu comptées de la fin
  du recul, puis repart. En annonce, rien ne change : ni recul, ni perte
  d'élan. Un type sans recul ne perd pas son élan. Un nouveau coup remplace la
  perte d'élan en cours par son recul.
- **Projeté.** Un coup fort (la spéciale, l'ultime) le projette de
  `distanceDuCoupFort` en `dureeDuCoupFort` et le met à terre, même en
  annonce : son annonce est abandonnée, sa zone s'efface, et aucun coup ne se
  résout. S'il reste debout au coup fort (`resteDeboutAuCoupFort`, le lourd et
  le mortier), il recule de `distanceDuCoupFort` en `dureeDuCoupFort` sans
  changer d'état, et garde son annonce : sa zone reste où elle était, et son
  coup frappe sur son temps. Sans morceau qui joue, il est projeté sans aller à
  terre.
- **Le déplacement d'un coup** compte en secondes de jeu, comme sa marche, d'un
  pas constant, et se fait par son corps : il s'arrête contre un bord, sans
  jamais le traverser. Il commence à la fin de l'arrêt du coup (« Un coup
  porté »). Tant qu'il dure, l'ennemi ne marche pas et ne décide aucune
  attaque. Un nouveau coup remplace le déplacement en cours. Le tempo
  n'y change rien : un coup hors du temps repousse et projette comme un coup sur
  le temps.
- **À terre.** Projeté, il ne marche ni ne décide ; un coup le blesse sans le
  déplacer. Au dernier temps atteint, à l'image du coup fort, plus `tempsATerre`
  (sur l'horloge audio, comme l'étourdissement), il se relève et approche : sa
  prochaine attaque s'annonce en entier. La pause n'arrête pas ce temps.

**Ce que le propriétaire essaie manette en main** des coups qui repoussent,
dans le build figé (une sensation ne se prouve pas par une commande) :

- salle des pillards : frapper un pillard qui approche, le suivre, recommencer ;
  sentir s'il glisse assez pour que le coup porte, sans sortir de portée à
  chaque fois ;
- frapper un pillard qui a armé son coup : il ne bouge plus, son disque non
  plus ; puis la spéciale : il vole, son disque s'éteint, il reste à terre deux
  temps et revient ;
- salle des porte-boucliers : frapper, il ne bouge pas ; la spéciale le fait
  reculer d'un pas, et son grand disque continue de se remplir ;
- sentir la différence entre toucher le pillard et toucher le porte-bouclier ;
- abattre le dernier ennemi d'une vague : le pillard glisse dans le sens du
  coup et éclate, l'archer et le porte-bouclier basculent et restent à terre,
  et la vague suivante n'attend pas ;
- dire ce qui repousse trop, pas assez, ou casse la pression (un pillard
  projeté trop loin qui laisse souffler, un relevé trop long). Chaque chiffre
  du tableau des réglages des ennemis (« Encaisser les coups ») se retouche en
  mode direct dans la journée.
- **Tombé.** Ses points de vie à zéro, il ne marche ni ne frappe. Le coup du
  héros ne le touche plus, sa zone s'efface à l'image du coup, et le héros
  traverse son corps. Il glisse dans le sens du coup qui l'a abattu, comme un
  coup le déplace, après l'arrêt du coup : de `distanceDuCoupFort` pour un coup
  fort, de la part du recul de la ligne fois `distanceDuRecul` pour un coup
  (sans bouger s'il est sans recul), sans bouger pour un coup renvoyé. Sa glissade finie, son corps ne touche plus rien.
  **Le pillard éclate** (`eclateEnTombant` ; « non » pour les autres types est
  une valeur réglée) : à la fin de sa glissade, ou dès la fin de l'arrêt du
  coup quand rien ne le déplace, son corps s'efface et `eclatsDeLEclatement`
  éclats froids (20, sous `eclatsMaximauxDeLEclatement`, 32) partent du milieu
  de son corps dans le sens du coup qui l'a abattu, dans
  `ouvertureDesEclatsDeLEclatement` de part et d'autre, éteints en
  `dureeDesEclatsDeLEclatement` (0,4 s), sous la taille maximale d'un éclat et
  l'opacité maximale des traces du héros ; il ne reste plus couché, et la
  salle retire son corps à l'image suivante. Il compte tombé à l'image du coup,
  comme avant : ni la vague suivante ni la porte ne l'attendent.
  **Sa chute se fait entendre** : `sonDeLEnnemiTombe` (banque `ennemi_tombe`,
  livrée, volume 0,9 ; repli `impact` à 0,6 pour un son qu'on refait, « Les sons
  des coups ») part une fois par
  image, à l'image de l'éclatement pour un type qui éclate, à l'image du coup
  pour un autre ; deux pillards qui éclatent à la même image n'en font partir
  qu'un. Un type réglé « non » reste couché comme suit. Il
  reste à terre, basculé dans le sens du coup (« Les corps »), jusqu'au dernier
  temps atteint à l'image du coup plus `tempsDuCorpsATerre`, sur l'horloge
  audio, puis disparaît ; sans morceau qui joue, il disparaît tout de suite. Au
  dernier temps atteint plus `tempsAvantLeRetour`, il revient, la vie pleine
  (une salle, elle, retire son corps : « Les salles »). Un coup reçu ne coupe
  pas son annonce.
- **Endurci.** Un ennemi part avec les points de vie de son réglage. Dans une run
  qui a pris la contrainte « ennemis endurcis » (« Les contraintes »), la salle
  l'endurcit à son entrée (`ControleDeLEnnemi.Endurcir`) : sa vie de départ, et
  celle de son retour, valent celle du réglage fois le facteur, arrondie au point
  supérieur par le cœur. Sur les données du jeu, au facteur 1,5 : le contact
  60 → 90 points, le tireur 30 → 45, le lourd 120 → 180, le rôdeur 30 → 45, le
  mortier 40 → 60. Ses coups, ses temps et
  ses annonces ne changent pas. Le mannequin et les ennemis hors d'une run ne
  sont jamais endurcis.
- **Suspendu.** Tant que la pause est ouverte (`CombatSuspendu` du héros),
  l'ennemi ne marche pas et ne décide aucune attaque. Une attaque annoncée est
  abandonnée : sa zone disparaît et aucun coup ne se résout. La récupération,
  l'étourdissement et la chute continuent de s'écouler sur l'horloge audio. À la
  reprise, il reprend son approche, et sa prochaine attaque s'annonce de
  nouveau en entier : elle commence au prochain temps et frappe `tempsDAnnonce`
  temps plus loin. Aucun coup ne frappe donc moins de `tempsDAnnonce` temps (2)
  après la reprise, ni plus d'un temps après cette borne.

**Sans morceau qui joue**, l'ennemi approche mais ne frappe pas : rien de ce qui
se compte en temps ne s'écoule.

**La même défense face aux trois.** Le tir se pare, se renvoie, se traverse et
s'évite comme un coup (« La défense »). Aucun type n'a de coup qui retire son
effet à un geste hors du temps : la parade bloque le lourd comme le contact.

**La silhouette.** Six silhouettes qu'on ne confond pas, même en ombre : les
cinq types et le boss (« Les réglages du boss en scène »), et le sonneur, le
boss des Orgues, ne se confond avec aucune d'elles. Elles sont faites
de formes simples que les réglages de chaque type décrivent (`silhouette` : une
forme, sa place, sa taille, sa rotation), toutes à la matière froide du corps.

- Le contact : une capsule, et un mufle devant.
- Le tireur : un fût mince et haut, une tête ronde, et un long canon devant.
- Le lourd : un bloc large et bas, une tête, et deux gros bras.
- Le rôdeur : le plus petit (1,4 m) ; un buste couché vers l'avant, une tête
  basse, et deux longues lames tendues devant, écartées.
- Le mortier : deux patins écartés reliés par un essieu, un fût court levé vers
  le ciel et penché vers l'avant, et une gueule évasée au bout. Vu d'en haut, son
  milieu reste vide : il ne se confond pas avec le sonneur, rond et large.
- Le boss : deux fois plus large que le lourd, un fût bas, des épaules en
  ellipse, une petite tête en losange et deux poings ronds posés bas.

Le corps qui arrête et qui se touche est à part : un cylindre de
`rayonDuCorps` et de `hauteurDuCorps`. Les formes de la silhouette n'ont pas
de collision.

**Le catalogue** (`CatalogueDesEnnemis`) fabrique un ennemi d'un type : son
corps, sa silhouette, son contrôle relié au héros et au morceau, et sa zone du
danger, posée à part au sol, qui part avec lui. Chaque type a son nom à
l'écran (`nomALEcran` : « le pillard », « l'archer de tertre », « le porte-bouclier »,
« le rôdeur », « le mortier »), que son coup donne au héros qu'il touche :
l'écran de mort le dit. Deux types n'ont jamais le même nom. Le Studio habille
chaque type sous `ennemi:<type>` (`ennemi:rodeur`, `ennemi:mortier` pour ceux
des Orgues), sauf un type qui mène un corps à squelette : le pillard porte le
corps de Meshy, l'archer et le porte-bouclier leur corps d'essai (« Les ennemis
sur leur squelette »), qui cache leurs formes simples, et leurs anciens modèles du Studio
sont sortis du build. Fabriqué, il attend à sa
place comme tout ennemi ; à qui le pose de l'éveiller. Un type inconnu est une
erreur, et `Fautes` dit ce qui manque à un catalogue incomplet.

**Dans l'arène.** La scène ne pose aucun ennemi : ils n'entrent que par les
vagues de la salle (« Les salles »), préparés par le catalogue avant le combat
et posés à leur entrée, éveillés, tournés vers le héros. Un ennemi se tourne vers le héros tant qu'il
approche et au moment où il décide son attaque, puis garde ce regard pendant
l'annonce. Sa zone est un objet à part, posé au sol, qui part avec lui. Tombé
dans une salle, il n'y revient pas : la salle le retire. L'arène porte aussi la
relance, l'écran de mort et la jauge de vie. Le boss n'y entre que par son
cercle (« Le boss en scène ») : la scène porte son contrôle et sa barre, jamais
son corps.

### Les réglages des ennemis

Ces chiffres vivent dans `unity/Assets/Larsen/Ennemis/`, un asset par type :
`ReglagesDeLEnnemi.asset` (le contact), `ReglagesDuTireur.asset`,
`ReglagesDuLourd.asset`, `ReglagesDuRodeur.asset` et `ReglagesDuMortier.asset`.
Un test garde chaque colonne de ce tableau égale à son asset. Un champ à 0 est
sans objet pour le type : un couloir n'a pas de rayon, un disque n'a ni
longueur ni largeur, un coup qui n'est pas un tir ne part pas en avance et n'a
pas de trait. Ils sont à revoir manette en main ; pour le rôdeur et le mortier,
une fois les Orgues jouées : leur annonce (un temps, 0,6 s à 100 battements par
minute, aussi courte que celle du pillard, pour le rôdeur), et les champs que leur fiche ne
donnait pas, repris du contact pour le rôdeur et du lourd pour le mortier
(l'éveil, l'étourdissement, le retour, l'éclair, la zone au sol, le partiel, la
durée et le volume de la note).

| réglage | champ | contact | tireur | lourd | rôdeur | mortier |
|---|---|---|---|---|---|---|
| portée d'éveil | `porteeDEveil` | 4 m | 4 m | 4 m | 4 m | 4 m |
| marque au sol avant la sortie | `tempsDeLaMarque` | 1 temps | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| sortie du sol | `tempsDeLaSortie` | 1 temps | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| rayon de la marque | `rayonDeLaMarque` | 1,2 m | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| vitesse d'approche | `vitesseDApproche` | 5,5 m/s | 2,5 m/s | 1,8 m/s | 5 m/s | 2 m/s |
| portée de déclenchement | `porteeDeDeclenchement` | 2,5 m | 9 m | 3 m | 2 m | 8 m |
| écart entre deux places autour du héros | `ecartAutourDuHeros` | 1,8 m | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| annonces ensemble, au plus | `annoncesEnsemble` | 2 | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| vitesse en tournant | `vitesseEnTournant` | 1,5 m/s | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| durée de l'annonce | `tempsDAnnonce` | 1 temps | 2 temps | 4 temps | 1 temps | 3 temps |
| période du motif | `periodeDuMotif` | 1 temps | 2 temps | 2 temps | 1 temps | 4 temps |
| temps du motif | `tempsDuMotif[0]` | 0 | 1 | 0 | 0 | 2 |
| avance du départ du coup | `avanceDuDepart` | 0 (sans objet) | 0,5 d'un temps | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| rayon de la zone | `rayonDeLaZone` | 1,6 m | 0 (sans objet) | 2,8 m | 1,2 m | 2 m |
| avancée de la zone | `avanceeDeLaZone` | 1,2 m | 0,6 m | 1,6 m | 1 m | 7 m |
| longueur de la zone | `longueurDeLaZone` | 0 (sans objet) | 12 m | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| largeur de la zone | `largeurDeLaZone` | 0 (sans objet) | 1,2 m | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| dégâts du coup | `degatsDuCoup` | 1 de vie | 1 de vie | 2 de vie | 1 de vie | 1 de vie |
| récupération | `tempsDeRecuperation` | 1 temps | 2 temps | 4 temps | 2 temps | 4 temps |
| points de vie | `pointsDeVie` | 60 points | 30 points | 120 points | 30 points | 40 points |
| dégâts d'un coup renvoyé | `degatsDuRenvoi` | 20 points | 20 points | 40 points | 20 points | 20 points |
| étourdissement | `tempsDEtourdissement` | 2 temps | 2 temps | 4 temps | 2 temps | 4 temps |
| retour après la chute | `tempsAvantLeRetour` | 4 temps | 4 temps | 4 temps | 4 temps | 4 temps |
| durée de l'éclair | `dureeDeLEclair` | 0,15 s | 0,15 s | 0,15 s | 0,15 s | 0,15 s |
| sans recul | `sansRecul` | non | non | oui | non | oui |
| recul d'un coup | `distanceDuRecul` | 0,5 m | 0,7 m | 0 (sans objet) | 0,5 m | 0 (sans objet) |
| durée du recul | `dureeDuRecul` | 0,1 s | 0,1 s | 0 (sans objet) | 0,1 s | 0 (sans objet) |
| debout au coup fort | `resteDeboutAuCoupFort` | non | non | oui | non | oui |
| distance du coup fort | `distanceDuCoupFort` | 2,5 m | 3 m | 0,6 m | 2,5 m | 0,6 m |
| durée du coup fort | `dureeDuCoupFort` | 0,25 s | 0,25 s | 0,15 s | 0,25 s | 0,15 s |
| à terre après un coup fort | `tempsATerre` | 2 temps | 2 temps | 0 (sans objet) | 2 temps | 0 (sans objet) |
| corps à terre après la chute | `tempsDuCorpsATerre` | 3 temps | 3 temps | 3 temps | 2 temps | 2 temps |
| perte d'élan après un recul | `dureeDeLaPerteDElan` | 0,25 s | 0,25 s | 0 (sans objet) | 0,25 s | 0 (sans objet) |
| perte d'élan maximale | `dureeMaximaleDeLaPerteDElan` | 0,5 s | 0,5 s | 0 (sans objet) | 0,5 s | 0 (sans objet) |
| éclate en tombant | `eclateEnTombant` | oui | non | non | non | non |
| éclats de l'éclatement | `eclatsDeLEclatement` | 20 | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| éclats maximaux de l'éclatement | `eclatsMaximauxDeLEclatement` | 32 | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| durée des éclats de l'éclatement | `dureeDesEclatsDeLEclatement` | 0,4 s | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| vitesse des éclats de l'éclatement | `vitesseDesEclatsDeLEclatement` | 5 m/s | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| ouverture des éclats de l'éclatement | `ouvertureDesEclatsDeLEclatement` | 60 ° | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| taille des éclats de l'éclatement | `tailleDesEclatsDeLEclatement` | 0,2 m | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| hauteur de la zone | `hauteurDeLaZone` | 0,03 m | 0,03 m | 0,03 m | 0,03 m | 0,03 m |
| épaisseur du contour | `epaisseurDuContour` | 0,06 m | 0,06 m | 0,08 m | 0,06 m | 0,08 m |
| segments de la zone | `segmentsDeLaZone` | 48 | 24 | 64 | 48 | 64 |
| rayon du trait du tir | `rayonDuTrait` | 0 (sans objet) | 0,45 m | 0 (sans objet) | 0 (sans objet) | 0 (sans objet) |
| rayon du corps | `rayonDuCorps` | 0,5 m | 0,3 m | 0,9 m | 0,4 m | 0,6 m |
| hauteur du corps | `hauteurDuCorps` | 2 m | 2,6 m | 1,8 m | 1,4 m | 1,6 m |
| note | `frequenceDuSon` | 220 Hz | 880 Hz | 82 Hz | 392 Hz | 110 Hz |
| partiel de la note | `rapportDuPartielDuSon` | 2 × la note | 1,5 × la note | 2 × la note | 2 × la note | 2 × la note |
| durée de la note | `dureeDuSon` | 0,12 s | 0,06 s | 0,3 s | 0,12 s | 0,3 s |
| volume de la note | `volumeDuSon` | 0,25 | 0,2 | 0,4 | 0,25 | 0,4 |

Les distances et les durées du recul et du coup fort se comptent en secondes de
jeu, comme la marche ; le temps à terre et le corps à terre, en temps du
morceau, sur l'horloge audio, comme l'étourdissement. « Sans recul » et
« debout au coup fort » sont des valeurs réglées, pas des oublis. Le corps à
terre du contact, du tireur et du lourd est de 3 temps : tué à la fin d'un temps,
leur corps reste encore 2 temps, 1 s au tempo le plus rapide des deux lieux, la
durée de la chute de leur corps à squelette (« Les ennemis sur leur
squelette »). Un champ sans objet est à 0. Le mannequin et le boss n'ont pas ces réglages et ne bougent pas
sous les coups. Ces chiffres sont à revoir manette en main.

La forme de la zone (`formeDeLaZone`) est un disque pour le contact, le lourd,
le rôdeur et le mortier, un couloir pour le tireur. Le temps du motif est le
rang du temps dans son cycle : 0 pour le contact et le rôdeur (tous les temps)
et le lourd (les temps pairs), 1 pour le tireur (les temps impairs), 2 pour le
mortier (le troisième temps de chaque cycle de quatre).

**Mêlée et distance.** Un ennemi de mêlée frappe autour de lui : sa zone touche
son propre corps (le contact, le lourd, le rôdeur). Le tireur, dont le couloir
part devant lui, et le mortier, dont le disque tombe loin devant, frappent à
distance : collé à eux, on est hors de leur zone.

### Ses preuves

`EnnemiTests`, dans les tests EditMode `Larsen.Tests`, joués par le passage du
PC :

- Le morceau joue sur une horloge audio simulée, qui avance par tampons de 256
  ou 512 échantillons, à 48 000 ou 44 100 Hz, et se lit à des images de 7 à
  33 ms. Le héros se tient à portée, et l'ennemi enchaîne 200 attaques.
- Pour chacune, on vérifie trois choses. Elle commence sur un temps de la carte.
  Elle frappe exactement `tempsDAnnonce` temps plus loin. Sa zone apparaît,
  puis est pleine, au plus une image et un tampon après le temps du début, puis
  après celui de la frappe, et jamais avant.
- Le contrôle échoue sur un relevé vide. Il voit aussi deux ennemis fautifs :
  celui qui montre sa zone à l'image de sa décision, et celui qui frappe un temps
  trop tôt.
- Un `tempsDAnnonce` changé dans le réglage change l'annonce. Sans morceau,
  aucune frappe.
- L'attente : le héros immobile à deux fois et demie la portée d'éveil, sur
  60 s d'horloge audio, l'ennemi ne marche pas, ne décide aucune attaque et ne
  montre aucune zone ; un relevé sans image échoue. Le même montage avec une
  `porteeDEveil` plus grande que la distance éveille l'ennemi, qui marche et
  attaque : la preuve peut échouer, et la borne vient de la donnée. Le héros
  passé sous la portée l'éveille, et il annonce son coup en entier ; un coup
  reçu l'éveille ; suspendu, il ne s'éveille pas ; revenu de sa chute, il
  n'attend plus.
- La sortie de la neige (rouge d'abord) : le pillard livré, entré au milieu du
  temps 4, relevé tous les vingtièmes de temps jusqu'à la fin de sa sortie, le
  héros tour à tour à portée et loin : il ne marche pas, ne frappe pas, ne
  décide aucune attaque, n'a pas de zone, et un coup fort de toute sa vie ne lui
  retire rien ni ne le déplace ; sa marque finit sur le temps de la grille, et la
  part de sa sortie suit l'horloge audio. Il approche au pas qui suit la fin de
  sa sortie. La pause n'arrête pas sa sortie ; un type sans marque, ou sans
  morceau qui joue, s'éveille tout de suite.

Les cinq types, dans les tests EditMode `Larsen.Tests` :

- `TroisEnnemisTests` : sur la même horloge audio simulée, **chaque type
  enchaîne 200 attaques**, aux quatre réglages de l'horloge. Chacune frappe sur
  un temps de son motif, `tempsDAnnonce` temps après son début ; sa zone
  apparaît au plus une image et un tampon après son temps, jamais avant ; le
  tir du tireur part sur le contretemps, et se voit parti au plus une image et
  un tampon après. **Un motif vide ne lance aucune attaque : son relevé est
  vide, donc fautif.** Le relevé d'un type jugé sur le motif d'un autre est vu
  fautif, comme un tir jugé sans avance ou avec un quart de temps. Un motif
  changé dans la donnée déplace les frappes. Le couloir : ce qu'il touche
  devant le tireur, dans sa largeur, en biais ; le trait de son départ à sa
  frappe. Le catalogue : ses cinq types, ses fautes quand il est incomplet,
  un ennemi complet fabriqué pour chaque type (corps, silhouette sans
  collision, contrôle, zone à part), un type inconnu refusé ; la matière de la
  marque est celle de l'anneau, et une sortie de la neige sans rayon, une marque
  sans matière ou à la matière du danger sont des fautes. Chaque asset est
  entièrement réglé, sauf les champs sans objet pour sa zone, et la marque et la
  sortie d'un type qui apparaît d'un coup. Aucun réglage
  d'ennemi ne retire son effet à un geste hors du temps.
- `TirDuTireurTests`, en scène, sur une horloge audio posée : le couloir se
  dessine vers le héros et se remplit depuis le tireur, à ses mesures ; le
  trait ne se voit qu'entre le départ du tir et sa frappe, et n'avance pas
  sans que l'horloge bouge ; le tir touche, se renvoie par une parade sur le
  temps (le tireur perd `degatsDuRenvoi`, à distance), se bloque hors du
  temps, s'évite d'un dash de côté ; le coup du lourd se bloque hors du temps
  et se renvoie sur le temps comme tout coup ; chaque type fait entendre sa
  note à son annonce, le tireur une seconde fois à son tir ; la zone d'un
  ennemi fabriqué part avec lui.
- `SilhouettesTests` : chaque type et le boss sont fabriqués, et leur silhouette
  est dessinée sur une grille de 144 × 144 cases de 5 cm, vue de face, de côté et
  d'en haut (l'ombre d'un soleil haut). La grille, assez grande pour le boss, a
  gardé la case de 5 cm et le quadrillage d'avant : les mesures entre les trois
  types n'ont pas bougé. Deux silhouettes se recouvrent de la part de leur
  surface commune dans leur surface réunie. **Aucune des quinze paires des six
  silhouettes ne dépasse 60 %, sous aucune vue** ; la plus proche, le contact
  et le lourd vus de côté, est vers 45 %, puis le lourd et le mortier vus d'en
  haut et le contact et le mortier vus de côté, vers 43 %. `SonneurTests` compare
  de même le sonneur à chaque type du catalogue et au premier boss : avec le
  mortier, vu d'en haut, il reste vers 32 %. Celles du
  boss, bien plus grand, sont plus basses : le test les imprime. Une silhouette
  se recouvre elle-même à 100 %, un tireur aux formes du contact est vu confondu
  avec lui, et un boss aux formes du lourd aussi : le contrôle sait échouer. Le
  corps du boss est deux fois plus large que celui du lourd.
- `EnnemisDesOrguesTests` : le catalogue livré est sans faute avec ses cinq
  types, et les réglages des corps ont leurs gestes ; le rôdeur peut frapper sur
  chaque temps, le mortier frappe aux temps 2 et 6 de huit temps lus, et une
  attaque décidée au départ du morceau frappe au temps 6, annoncée au temps 3 ;
  aucun type ne s'annonce avant le rôdeur, qui s'annonce plus vite que le tireur,
  le lourd et le mortier et les dépasse à l'approche, et le pillard, aussi bref à
  s'annoncer, est plus vif que lui ; le disque du mortier est posé à son avancée, touche un héros à
  sa portée de déclenchement, et ne touche pas un héros collé à lui, devant ou
  au flanc, alors que celui du rôdeur touche un héros collé ; aucune note n'est
  portée par deux types ou par un type et une attaque du boss, et aucun nom à
  l'écran par deux types ou par un type et le boss ; la pose armée de chaque
  type quitte le repos et tient sous `debordMaximal`, son vacillement aussi,
  dans les deux sens.
- `PillardsAPlusieursTests` (rouge d'abord) : la première salle de la run, celle
  que le fichier de run du jeu déclare, jouée en entier aux mesures de l'arène,
  le héros soigné à chaque image et un pillard sorti de la neige abattu tous les
  quatre temps, d'abord héros immobile dans le cercle, puis héros en fuite par
  bonds sur un cercle de 4 m à 3 m/s, un temps de course puis deux d'arrêt : à chaque image, jamais plus de pillards en annonce
  que `annoncesEnsemble`, et deux pillards à leur place (à 5 cm près) écartés
  d'au moins `ecartAutourDuHeros`, à 1 mm près ; chaque coup frappe sur un temps
  de son motif, jamais avant sa frappe. La limite levée dans une copie de la
  donnée, la même salle voit trois annonces ensemble. Un relevé sans annonce,
  sans paire en place, sans coup, sans trois pillards en vie ensemble, ou dont
  la salle ne va pas au bout, est une faute. Les places : 8 à 2,5 m, voisines
  à l'écart, et une de plus ne le garderait pas ; le pas autour du héros ne le
  traverse pas et arrive au but.
- `ArretPartageTests` (rouge d'abord) : en scène, le héros frappe un pillard ;
  pendant l'arrêt du pillard, sa position est la même à chaque image, à 30, 60
  et 144 images par seconde, puis il recule dans le sens du coup ; une pression
  acceptée lève l'arrêt du héros, pas celui du pillard ; deux coups de suite ne
  s'additionnent pas ; un pillard touché en annonce frappe au même échantillon
  que son jumeau non touché, sa zone remplie de même, et un pillard projeté
  d'un coup fort est vu différent. `EnnemiTests` : après son recul, le pillard
  ne marche pas avant la fin de sa perte d'élan, puis repart, à 30, 60 et 144
  images par seconde ; une perte réglée au-delà du plafond est ramenée ; en
  annonce, ni recul ni perte d'élan ; le porte-bouclier ne perd pas son élan.
  `ImpactsTests` : chaque coup de la suite et le coup de dash donnent au corps
  touché la part et l'arrêt de leur ligne, sous leurs plafonds, et le pillard
  recule de cette part fois son recul ; une part réglée au-delà du plafond
  arrive ramenée. `ImpactsTests.ChaqueCoupClaqueDeSaBanqueQuandElleEstLivreeSinonDeSonRepli` :
  chaque ligne d'impact joue sa banque livrée, sinon son repli ;
  `ImpactsTests.ChaqueCoupClaqueDeSaBanqueDuCatalogueLivreSansAucunRepli` : avec
  le catalogue livré, chaque coup claque de sa banque et aucun son ne joue un
  repli ; `ImpactsTests.UnRepliFauxDansLeTableauEstVu` : un repli changé dans le
  tableau « Les impacts » est vu.
- `SonsDesEnnemisTests` : un pillard touché sans tomber fait partir
  `ennemi_touche` une fois ; un coup qui en touche trois n'en fait partir qu'un ;
  le mannequin n'en fait jamais partir ; un pillard abattu fait partir la chute à
  l'image de son éclatement, une fois ; deux pillards qui éclatent à la même image
  n'en font partir qu'une ; l'archer, qui n'éclate pas, la fait partir à l'image du
  coup ; avec le catalogue livré, le pillard touché joue `ennemi_touche` et celui
  qui éclate `ennemi_tombe`, sans repli et sans rien dire au journal ; avec une
  copie du catalogue sans les cinq banques du combat, la chute joue `impact` à 0,6,
  et le toucher reste muet et se dit une fois au journal.
- `ReglesDuHerosTests` : les cinq colonnes du tableau ci-dessus, chacune
  contre son asset ; une colonne lue pour un autre type est vue (le tireur pour
  le lourd, le rôdeur pour le contact, le mortier pour le lourd).

La capture `-larsenScenario ennemis`, regardée à l'œil : les trois côte à côte,
puis chacun pendant son annonce (le disque du contact, le grand disque du
lourd, le couloir du tireur avec son trait à mi-course).

La capture `-larsenScenario orgues` montre, après la lumière des Orgues
(« L'ambiance »), les cinq types fabriqués par le catalogue :

- « 4-cinq-silhouettes » : le contact, le tireur et le lourd en rang au fond, qui
  attendent ; devant eux, le héros, le rôdeur à sa gauche et le mortier à sa
  droite, posé à sa portée. Le mortier décide d'abord, le rôdeur un temps après
  le début de son annonce : leurs deux annonces ont le même milieu, et la photo
  les prend à mi-annonce, les deux zones à moitié remplies, le héros dans les
  deux.
- « 5-disque-du-mortier » : le mortier seul, toujours à mi-annonce, son disque
  posé 7 m devant lui, sur le héros.

Chaque photo échoue si une zone ne se voit pas, n'a pas la couleur du danger ou
n'est pas à moitié, si le héros n'est pas dedans, si le disque du mortier n'est
pas à son avancée ou touche son corps, si un ennemi du rang s'est éveillé, si
une silhouette n'a pas ses formes, ou si un sujet sort de l'image.

`AreneTests` vérifie que la scène ne pose aucun ennemi ni aucune zone du danger :
ils n'entrent que par les vagues de la salle (« Les salles »). Il vérifie aussi
qu'elle ne pose ni corps ni zone du boss. Elle porte son contrôle, relié au
catalogue, au fichier de boss du jeu, au morceau du boss, au héros, au morceau, à
la salle et à la run, ainsi que sa barre, et les écrans et la relance le
connaissent. Son cercle est le miroir exact du cercle de départ, et le boss arrive
au nord, dans l'arène, loin du cercle. Le héros part hors des deux cercles, et
frapper le mannequin n'y fait pas entrer. Aucune entrée ne met un ennemi de
mêlée (« Mêlée et distance ») à portée de frappe d'un héros resté dans le
cercle ; le tireur et le mortier, qui frappent à distance, n'y comptent pas.

La capture `-larsenScenario ennemi` (scénario « zone ») fige l'horloge audio à
mi-annonce et photographie un ennemi de contact, fabriqué par le catalogue à portée
du héros, avec sa zone à moitié remplie et le héros dedans. Le scénario échoue si la zone n'est pas visible, si son remplissage
n'est pas à la moitié du rayon, ou si le héros n'est pas dedans. Les captures
`heros` et `geste-sur-le-temps` mettent l'ennemi et sa zone de côté.

`PauseDuCombatTests` :

- 30 s de pause ouverte, l'ennemi à portée et sa zone sur le héros : aucun coup
  ne se résout, le héros garde ses 5 points de vie et reste debout,
  la zone est cachée. Le même montage, pause fermée, touche le
  héros.
- L'ennemi ne marche pas pendant la pause, et reprend après.
- 50 reprises, à des instants répartis de la décision à la résolution : chaque
  coup suivant frappe entre `tempsDAnnonce` et `tempsDAnnonce` + 1 temps après la
  reprise. Un `tempsDAnnonce` changé dans la donnée déplace la borne, et un
  relevé vide échoue.
- La reprise par Espace, bouton sud ou clic ne fait ni dash ni attaque.

La capture `-larsenScenario pause` montre la pause ouverte pendant que l'ennemi
annonçait un coup sur le héros, le combo à 3 gardé (le scénario échoue si la zone
reste visible ou si la phrase ne dit pas « Combo : 3, qui commence à retomber
dans 2 temps. »), puis le calibrage en
cours, la mesure refusée, la page « Commandes et règles », la confirmation de
« Quitter le jeu » et le retard réglé à la main.

`CouleurDuDangerTests` garde la règle « la couleur du danger ne sert qu'aux
attaques ennemies ».

- **La famille du danger.** Elle se dérive de `Danger.mat`, un vert spectral. Une
  couleur en fait partie quand sa teinte est à 0,08 au plus de celle de la
  matière (environ 29°), avec une saturation d'au moins 0,45 et une valeur d'au
  moins 0,25. La braise, le rouge et l'orange n'en sont pas : ils restent permis
  hors des attaques. Une couleur d'alpha nul ne se voit pas, et n'en fait pas
  partie.
- **Ce que le test parcourt** : chaque matière sous `Assets/Larsen`, sauf
  `Danger.mat` (leur couleur, et leur émission quand elle est active) ; chaque
  champ de couleur des réglages ; et, dans l'arène, ses rendus, ses lumières, le
  fond de ses caméras, ses éléments d'interface et son ambiance. Il lit aussi la
  jauge de vie fabriquée, pleine et entamée. Les réglages du boss en font partie ;
  la barre du boss fabriquée, pleine et entamée, est jugée par la même fonction
  dans `PlaceDeLaBarreDuBossTests`.
- **Il échoue** si une seule de ces couleurs est de la famille, ou s'il en a lu
  moins de dix. Il échoue aussi si un objet de l'arène porte `Danger.mat` sans
  être la zone d'un ennemi ou celle d'un coup du boss. Le corps et le cercle du
  boss ne la portent pas (`BossEnSceneTests`).
- **Il sait échouer** : une palette où un effet du joueur est vert donne une
  faute ; une palette froide et une palette de braise (braise, rouge, orange, or)
  n'en donnent aucune ; une palette vide échoue. Toute couleur forgée pour être
  vue fautive est tirée de la matière du danger.

`ZoneDuDangerTests` : cachée avant l'annonce et entre la décision et le temps
du début, la zone est vide au temps du début, à moitié à mi-annonce, pleine au
temps de la frappe, puis cachée après le coup. Cent images sans que l'horloge
audio bouge ne la changent pas. Ses maillages ont les rayons des réglages (un
rayon doublé les double), leurs normales vont vers le haut, et ils ne sont
fabriqués qu'une fois. La matière du danger est transparente et verte (le vert
domine, teinte entre 90° et 180°), le corps de l'ennemi froid et sombre, plus
bleu que vert.

## Les corps

Le héros, les ennemis et le boss jouent leurs gestes sur leur corps : on lit ce
qu'ils font sans regarder le sol. Le code vit dans
`unity/Assets/Larsen/Corps/`, et tout y est une pose du corps entier, sauf pour
le héros qui mène un squelette.

**Le héros à squelette.** Le héros du build porte un corps à squelette (« Les
modèles », « Le héros sur son squelette ») : ses gestes sont les animations de
ce corps, menées par son automate, et les poses du corps entier du héros ne
jouent plus. Elles restent dans le code, avec leurs tests, pour un héros sans
squelette : sans corps, ou avec un corps fautif, le héros garde l'habit et les
poses que décrit cette section. Les ennemis d'un type qui a un corps à squelette
(le pillard, l'archer, le porte-bouclier) mènent aussi le leur (« Les ennemis
sur leur squelette ») ; le rôdeur, le mortier, le boss et le mannequin gardent
leurs poses, comme un ennemi dont le corps est fautif.

**Ce qui bouge est l'habit, jamais le corps qui touche.**

- L'habit est le modèle du Studio (`ModeleStudio`) s'il est là, sinon les formes
  simples du corps : les enfants de la racine dont le nom commence par
  `Silhouette`. Il se relit quand le modèle apparaît, change ou part, et ce qu'il
  quitte retrouve sa place de repos.
- Le `CharacterController`, les portées, les zones et les distances ne bougent
  pas : une pose ne déplace ni ne tourne la racine du corps, seuls les enfants
  de l'habit changent de place.
- L'habit n'a pas de squelette. Une pose est donc un mouvement du corps entier
  autour de ses pieds (le bas du `CharacterController`), en six champs :
  - `avancee` (m) : l'habit avance devant le corps, ou recule si c'est négatif ;
  - `elevation` (m) : il monte, ou s'enfonce ;
  - `inclinaison` (°) : il penche en avant, ou en arrière ;
  - `roulis` (°) : il roule sur le côté ;
  - `rotation` (°) : il tourne sur lui-même, autour de l'axe du corps ;
  - `ecrasement` (part de la hauteur) : il s'écrase, ou s'étire s'il est négatif,
    à volume gardé : la hauteur se multiplie par 1 moins l'écrasement, la
    largeur par sa racine inverse.

  Chaque partie de l'habit est écrasée, penchée, roulée et tournée autour des
  pieds, puis déplacée. La pose nulle est le repos. Sans réglages des corps,
  l'habit reste au repos.
- Les gestes posent l'habit le jeu lancé, à chaque image, après que l'image a
  joué.

**L'habit du héros en formes simples.** La capsule du héros est sur sa racine
même, avec son `CharacterController`. Au premier passage, elle est copiée en un
enfant, « Silhouette du héros » : sa visière passe dessous, l'éclat d'impact
n'en est pas, et le rendu de la racine s'éteint. Cette silhouette se cache sous
le modèle du Studio, et sous le corps à squelette quand il mène : l'habit ne se
pose alors plus. La hiérarchie des ennemis et du boss ne change pas : leurs
formes simples sont déjà des enfants de leur racine.

**Le héros sans squelette lit son automate.** L'état du héros et le temps passé dedans, en
secondes de jeu, donnent son geste et sa part : l'arrêt sur image les fige, donc
la pose aussi. **Une action part toujours quand le bouton est pressé** : la pose
suit l'automate, elle ne retarde rien et ne change rien à ce qu'il fait. Libre,
le héros est au repos. Ce que `PoseDuCorps.PartDuHeros` fait, geste par geste :

- **L'attaque, la spéciale et l'ultime.** À la pression, la pose monte en ligne
  droite vers son plein, en la `duree` de son geste, à travers l'élan puis le
  coup : aux réglages livrés, cette durée est celle de l'élan, et la pose est
  donc pleine quand le coup part. Pendant la récupération, elle redescend en
  ligne droite, de la pose où le coup l'a laissée jusqu'au repos, en la durée de
  la récupération.
  - L'attaque **se fend** : le héros avance et penche en avant. Son geste est
    celui de l'arme figée à la pression (« Le héros », « L'arme portée change
    l'attaque ») : le geste `attaque` sans arme ou pour un genre sans geste, le
    geste qui porte le nom du genre sinon, et ses phases durent ce que dit
    l'arme. Dans le jeu, aucune arme ne nomme de genre : chacune prend le geste
    `attaque`. Les deux gestes de genre qui suivent sont gelés hors du build,
    avec les genres (« Les genres d'arme »).
  - L'estoc **se fend loin** (`estoc`) : il avance plus loin, à peine penché, en
    la durée de son élan.
  - La masse **se dresse puis s'abat** (`masse`, dont la pose pleine est celle
    qui s'abat : il avance, s'enfonce, penche en avant et s'écrase). Pendant
    l'élan, la pose monte en ligne droite vers l'**opposé** de ce plein, en la
    `duree` de son geste : le héros recule, monte, se cambre et s'étire, et
    l'élan se voit. Pendant le coup, elle passe en ligne droite de là jusqu'au
    plein, en la durée du coup : il s'abat. Pendant la récupération, elle
    redescend jusqu'au repos, en la durée de la récupération. Le plein et son
    opposé tiennent tous deux sous `debordMaximal`.
  - La spéciale **tourne** : il tourne sur lui-même, un peu penché.
  - L'ultime **se dresse** : il monte, se cambre et s'étire.
- **Le dash** **se couche dans sa course** : le héros avance, penche en avant et
  s'écrase. La pose monte en la `duree` de son geste depuis le départ du dash et
  redescend de même avant sa fin ; un dash plus court que deux fois cette durée
  n'atteint pas son plein.
- **La parade** **se ramasse derrière sa garde** : le héros recule un peu,
  penche et s'écrase. La pose monte en la `duree` de son geste à la pression et
  y reste tant que la parade bloque ; pendant la récupération de la parade, elle
  redescend en ligne droite jusqu'au repos.
- **Un geste coupé par un autre** laisse la place à la pose du nouvel état, qui
  monte depuis le repos.
- **Le coup reçu** **fait reculer** le héros : il recule et se renverse en
  arrière. C'est une bosse de la `duree` de son geste, de 0 au coup à son plein
  à mi-chemin, puis de nouveau 0 ; elle s'ajoute à la pose du geste en cours. Son
  temps est en secondes de jeu et ne passe pas pendant l'arrêt sur image.
- **La chute** **effondre** le héros : il penche et s'écrase. La pose monte en la
  `duree` de son geste depuis la chute, remplace toute autre pose et le coup
  reçu, et **reste pleine jusqu'à la relance**. La relance (le héros relevé, ses
  compteurs remis à zéro) rend le repos.

**Les ennemis et le boss lisent leur annonce sur l'horloge audio**, jamais sur
les images.

- La pose armée de leur type (`armee`) va de 0 au début de l'annonce à son plein
  à l'échantillon de la frappe, en ligne droite, comme la zone se remplit
  (`PartRemplie`).
- Le tireur **recule en entier dès que son tir part**, sur le contretemps : son
  `recul` s'ajoute à la pose armée à l'échantillon du départ du tir, pas avant.
  Les autres types n'ont pas de recul.
- Après la frappe, la pose, recul compris, se détend jusqu'au repos en
  `tempsDeDetente` temps, comptés depuis le temps de la frappe sur la carte des
  temps.
- Un ennemi n'a de pose que pendant son annonce, sa récupération, son
  étourdissement, et tombé ou à terre. Attente, approche, ou sans morceau qui
  joue : il est au repos.
- **Tombé ou à terre**, l'ennemi **bascule dans le sens du coup** : la pose
  `chuteDeLEnnemi`, réglée pour une chute droit devant lui (il penche et
  s'écrase), tourne vers le sens du dernier coup qui l'a touché, vu de son corps
  (penchée devant, derrière ou sur le côté). Elle monte en ligne droite de 0, à
  la première image où il est tombé ou à terre, à son plein en
  `tempsDeLaChuteDeLEnnemi` temps, et y reste. Relevé, il reprend sa pose ;
  tombé, son corps est retiré à pleine pose (« Les ennemis »). Sans coup qui
  l'ait touché, il tombe en arrière.
- Le boss suit le plus avancé de ses coups annoncés, d'après ses zones : sa
  pose est celle de ce coup, détente comprise. Un coup abandonné avant sa frappe
  (part vidée, renvoi, suspension) rend le repos. Hors du combat et vaincu, il
  est au repos.
- **Étourdi**, l'ennemi ou le boss **vacille** : la pose `vacillement` va et
  vient en `tempsDuVacillement` temps, de 0 au début de l'étourdissement à son
  plein au quart de la période, à son opposé aux trois quarts. Le boss étourdi
  est celui dont la fin de l'étourdissement est devant le temps en cours.
- L'inclinaison du boss qui chancelle (18°, `inclinaisonDuChancellement`) s'y
  ajoute sans changer : elle est posée sur la racine du corps, la pose sur
  l'habit.
- Des images qui passent sans que l'horloge bouge ne changent pas la pose.

**Le débord et son plafond.** Le débord d'une pose est la plus grande distance
dont elle fait sortir du cylindre du corps (son rayon, du sol à sa hauteur) un
point de son enveloppe : à côté, sous le sol ou au-dessus de la tête. L'enveloppe,
ce sont les pieds, la taille et la tête, chacun au centre et aux quatre points
de son cercle. Tourner sur soi ne déborde donc pas.

- **Aucune pose ne déborde de plus que `debordMaximal`.** Toute pose passe par
  la borne avant de poser l'habit. Une pose qui dépasse est ramenée vers le
  repos par `iterationsDeLaBorne` dichotomies sur sa part, et garde sa forme en
  plus petit ; une pose qui tient n'est pas touchée.
- Les gestes livrés tiennent tous sous le plafond : la borne ne les rogne pas.

**La lisibilité et le tempo.**

- **Aucune pose ne prend la couleur du danger.** Les matières ne changent pas :
  seules les places changent.
- **Aucune pose ne couvre une zone.** L'habit reste à son corps, sous le plafond
  du débord, et les zones, posées à part au sol, ne bougent pas.
- **Aucune pose ne retire son effet à un geste hors du temps.** La pose ne change
  rien à ce que le geste fait, ni à ce que l'ennemi ou le boss font : le combat
  est le même avec et sans elle.

### Les réglages des corps

Ces chiffres vivent dans `unity/Assets/Larsen/Corps/Resources/ReglagesDesCorps.asset`.
Ils sont à revoir manette en main, et un test garde ces tableaux égaux à
l'asset : chaque valeur a sa case, et chaque champ de l'asset a la sienne. Les
unités : mètres, degrés, part de la hauteur pour `ecrasement` (négatif, il
étire), secondes de jeu pour la durée d'un geste du héros, temps du morceau pour
la détente et le vacillement des ennemis et du boss, et pour la chute d'un
ennemi.

Les gestes du héros : la pose à son plein, et la durée de sa montée (pour le
coup reçu, celle de toute la bosse).

| geste | champ | `avancee` | `elevation` | `inclinaison` | `roulis` | `rotation` | `ecrasement` | `duree` |
|---|---|---|---|---|---|---|---|---|
| il se fend | `attaque` | 0,25 m | 0 m | 12 ° | 0 ° | 0 ° | 0,08 | 0,08 s |
| il se fend loin, à l'estoc | `estoc` | 0,35 m | 0 m | 10 ° | 0 ° | 0 ° | 0,1 | 0,04 s |
| il s'abat, à la masse (dressé : l'opposé) | `masse` | 0,15 m | -0,05 m | 16 ° | 0 ° | 0 ° | 0,12 | 0,26 s |
| il se couche dans sa course | `dash` | 0,1 m | 0 m | 20 ° | 0 ° | 0 ° | 0,15 | 0,06 s |
| il se ramasse derrière sa garde | `parade` | -0,08 m | 0 m | 6 ° | 0 ° | 0 ° | 0,15 | 0,06 s |
| il tourne | `speciale` | 0 m | 0 m | 8 ° | 0 ° | -120 ° | 0,1 | 0,25 s |
| il se dresse | `ultime` | 0 m | 0,15 m | -8 ° | 0 ° | 0 ° | -0,15 | 0,2 s |
| il recule, touché | `coupRecu` | -0,25 m | 0 m | -12 ° | 0 ° | 0 ° | 0 | 0,2 s |
| il s'effondre, tombé | `chute` | 0 m | 0 m | 25 ° | 0 ° | 0 ° | 0,45 | 0,4 s |

Les poses des ennemis et du boss, par type : la pose armée, pleine à la frappe ;
le recul du tir (sans objet, donc à 0, pour qui ne tire pas) ; le vacillement de
l'étourdi, à son plein.

| pose | champ | `avancee` | `elevation` | `inclinaison` | `roulis` | `rotation` | `ecrasement` |
|---|---|---|---|---|---|---|---|
| contact, armé | `contact.armee` | 0,3 m | 0 m | 12 ° | 0 ° | 0 ° | 0,1 |
| contact, recul | `contact.recul` | 0 m | 0 m | 0 ° | 0 ° | 0 ° | 0 |
| contact, vacillement | `contact.vacillement` | 0 m | 0 m | 0 ° | 10 ° | 0 ° | 0 |
| tireur, armé | `tireur.armee` | 0 m | 0 m | 6 ° | 0 ° | 0 ° | 0,12 |
| tireur, recul | `tireur.recul` | -0,3 m | 0 m | -10 ° | 0 ° | 0 ° | 0 |
| tireur, vacillement | `tireur.vacillement` | 0 m | 0 m | 0 ° | 10 ° | 0 ° | 0 |
| lourd, armé | `lourd.armee` | 0 m | 0,15 m | -18 ° | 0 ° | 0 ° | -0,1 |
| lourd, recul | `lourd.recul` | 0 m | 0 m | 0 ° | 0 ° | 0 ° | 0 |
| lourd, vacillement | `lourd.vacillement` | 0 m | 0 m | 0 ° | 8 ° | 0 ° | 0 |
| rôdeur, armé : il se ramasse en avant | `rodeur.armee` | 0,2 m | 0 m | 18 ° | 0 ° | 0 ° | 0,15 |
| rôdeur, recul | `rodeur.recul` | 0 m | 0 m | 0 ° | 0 ° | 0 ° | 0 |
| rôdeur, vacillement | `rodeur.vacillement` | 0 m | 0 m | 0 ° | 12 ° | 0 ° | 0 |
| mortier, armé : il s'écrase et se cabre | `mortier.armee` | -0,1 m | 0 m | -10 ° | 0 ° | 0 ° | 0,12 |
| mortier, recul | `mortier.recul` | 0 m | 0 m | 0 ° | 0 ° | 0 ° | 0 |
| mortier, vacillement | `mortier.vacillement` | 0 m | 0 m | 0 ° | 6 ° | 0 ° | 0 |
| boss, armé | `boss.armee` | 0 m | 0,2 m | -6 ° | 0 ° | 0 ° | -0,08 |
| boss, recul | `boss.recul` | 0 m | 0 m | 0 ° | 0 ° | 0 ° | 0 |
| boss, vacillement | `boss.vacillement` | 0 m | 0 m | 0 ° | 6 ° | 0 ° | 0 |
| sonneur, armé | `sonneur.armee` | 0 m | 0,15 m | -6 ° | 0 ° | 0 ° | -0,06 |
| sonneur, recul | `sonneur.recul` | 0 m | 0 m | 0 ° | 0 ° | 0 ° | 0 |
| sonneur, vacillement | `sonneur.vacillement` | 0 m | 0 m | 0 ° | 5 ° | 0 ° | 0 |
| un ennemi tombé ou à terre, droit devant | `chuteDeLEnnemi` | 0 m | 0 m | 30 ° | 0 ° | 0 ° | 0,5 |

Les durées des ennemis et du boss, et la borne.

| réglage | champ | valeur |
|---|---|---|
| détente du contact | `contact.tempsDeDetente` | 0,5 temps |
| période du vacillement du contact | `contact.tempsDuVacillement` | 1 temps |
| détente du tireur | `tireur.tempsDeDetente` | 0,5 temps |
| période du vacillement du tireur | `tireur.tempsDuVacillement` | 1 temps |
| détente du lourd | `lourd.tempsDeDetente` | 1 temps |
| période du vacillement du lourd | `lourd.tempsDuVacillement` | 1 temps |
| détente du rôdeur | `rodeur.tempsDeDetente` | 0,5 temps |
| période du vacillement du rôdeur | `rodeur.tempsDuVacillement` | 1 temps |
| détente du mortier | `mortier.tempsDeDetente` | 1 temps |
| période du vacillement du mortier | `mortier.tempsDuVacillement` | 1 temps |
| détente du boss | `boss.tempsDeDetente` | 1 temps |
| période du vacillement du boss | `boss.tempsDuVacillement` | 1 temps |
| détente du sonneur | `sonneur.tempsDeDetente` | 1 temps |
| période du vacillement du sonneur | `sonneur.tempsDuVacillement` | 1 temps |
| bascule d'un ennemi tombé ou à terre | `tempsDeLaChuteDeLEnnemi` | 0,5 temps |
| plafond du débord | `debordMaximal` | 0,8 m |
| dichotomies de la borne | `iterationsDeLaBorne` | 24 |

### Ses preuves

Dans les tests EditMode `Larsen.Tests`, joués par le passage du PC :

- `PosesDuCorpsTests`, sans scène ni image. Les réglages livrés sont complets
  (chaque type du catalogue et le boss ont leurs gestes) et rangés dans
  `Resources` où le jeu les lit ; des réglages incomplets sont dits. La pose
  nulle est le repos. **Chaque geste, à son plein, quitte le repos et tient sous
  `debordMaximal`**, et l'opposé de la masse aussi. Les coups du héros montent
  pendant l'élan, sont pleins au coup et rendent le repos au bout de la
  récupération ; sur le fichier à genres (`ObjetsAGenres.txt`), l'estoc de même,
  aux durées de son genre ; la masse est
  dressée (à l'opposé de son plein) à la fin de son élan, abattue (à son plein)
  à la fin de son coup, au repos au bout de sa récupération, et chaque arme
  prend son geste (un genre sans geste prend celui de l'attaque) ; un genre du
  butin sans geste est une faute ; le dash plonge et
  ressort ; la parade se cale et se relâche ; le coup reçu est une bosse et la
  chute reste. **L'annonce de chaque type et du boss va de 0 au début à son plein
  à l'échantillon même de la frappe, et pas à celui d'avant**, puis se détend
  jusqu'au repos ; le recul du tireur part à l'échantillon du départ de son tir.
  **Le relevé compte ses annonces : un relevé vide échoue.** Une pose démesurée
  déborde sans la borne, et la borne la ramène sous le plafond sans la réduire au
  repos ni changer sa forme. Le vacillement va et vient sur sa période.
- `GestesDuHerosTests`, sur un héros sans squelette, avec les formes simples puis
  avec l'ancien modèle du Studio (`heros-guerrier`, chargé par son chemin) : chacune des
  cinq actions, le coup reçu et la chute quittent le repos, l'habit qu'on voit
  bouge, et le repos revient ; la chute dure jusqu'à la relance ; l'arrêt sur
  image fige la pose ; un geste démesuré ne déborde pas au-delà du plafond ; la
  pose ne déplace jamais le corps.
- `GestesDesEnnemisTests`, sur l'habit (sans corps à squelette), à 30, 60 et
  144 images par seconde, avec les formes simples puis avec un modèle : à
  mi-annonce la pose est à la moitié et l'habit
  bouge ; à la première image qui a joué l'échantillon de la frappe, elle est
  pleine à une image près. L'ennemi qui n'attaque pas donne un relevé vide, qui
  échoue, et un relevé plein une image trop tard est vu. L'étourdi vacille sans
  déborder. Pour le boss (`DuBoss`) : sa pose est pleine à la frappe, il vacille
  étourdi, et son chancellement penche pareil, la racine tournant pareil, avec
  et sans les poses.
- `GestesSansEffetTests` : le même combat joué deux fois, avec les mêmes
  pressions du héros, sans actualiser les gestes puis en les actualisant, dans
  une salle du jeu (sans arme, puis avec la lance à bobine, puis avec la masse
  de ferraille, ces deux armes portant leur genre sur le fichier à genres) et
  contre le boss. Les positions, les vies, les coups portés
  et reçus, et le récit des issues sont égaux ; le contrôle garde que l'habit a
  vraiment quitté son repos et que des coups se sont résolus ; les ennemis y
  gardent leur habit. Le même combat se joue aussi avec le héros et les ennemis
  à squelette (« Le héros sur son squelette », « Les ennemis sur leur
  squelette »).
- `ReglagesDuHerosTests.LeCodeDuHerosNEcritAucunChiffreDeReglage` couvre le
  dossier `Corps` : aucun chiffre de réglage n'est écrit dans son code.
- `ReglagesDesCorpsTests` : **les tableaux ci-dessus sont égaux à l'asset**, case
  par case. Un champ de l'asset sans ligne ni colonne, une ligne qui parle d'un
  champ qui n'existe pas, une valeur qui diffère et un tableau lu vide échouent.
  **Aucun champ qui doit être positif n'est à 0** (`debordMaximal`,
  `iterationsDeLaBorne`, chaque `duree`, chaque `tempsDeDetente` et chaque
  `tempsDuVacillement`) ; dans une pose, 0 est une valeur réglée. Le contrôle sait
  échouer : il voit une valeur changée dans le tableau, une valeur changée dans
  l'asset, une ligne ou une case en moins, une ligne en trop, un tableau mal
  formé. Les gestes de genre sont jugés devant le fichier d'objets à genres
  (`ObjetsAGenres.txt`), gardé hors du build.

### Ce que le propriétaire essaie manette en main

Une sensation ne se prouve pas par une commande :

- Sur le mannequin, ses cinq gestes : l'attaque se fend, le dash se couche, la
  parade se ramasse derrière sa garde, la spéciale tourne, l'ultime se dresse.
  Qu'on lise chacun sur le corps du héros, sans que la pose retarde ou gêne le
  geste.
- Le coup du lourd lu sur son corps, sans regarder le sol : qu'on le voie se
  dresser pendant ses quatre temps, et qu'on sache à son corps quand il va
  frapper.
- Le tireur qui se ramasse, puis recule d'un coup quand son tir part sur le
  contretemps.
- Un coup reçu qui fait reculer le héros, et la chute qui l'effondre jusqu'à la
  relance.
- L'ennemi et le boss étourdis qui vacillent, et le boss qui chancelle en
  penchant.
- Que l'habit ne cache jamais une zone ni ne déborde de son corps au point de
  tromper la portée d'un coup.

## Les modèles

Le chemin par lequel un personnage à squelette entre dans le jeu : Brandr
d'abord, puis chaque guerrier mort. Le héros du build passe par lui : il porte
le dossier que nomme `heros`, aujourd'hui Brandr, le guerrier de Meshy, sa lame
d'essai posée dans sa main droite (« Les gestes d'un héros », « Le héros sur son
squelette »). Le corps d'essai `heros-essai` reste dans le dépôt, hors du build :
il juge le chemin. Les trois types d'ennemis qui ont un dossier nommé y passent
aussi : le pillard mène le corps de Meshy (`pillard`), l'archer et le
porte-bouclier leur corps d'essai (« Les gestes d'un ennemi », « Les ennemis sur
leur squelette »). Le pillard d'essai reste dans le dépôt, hors du build, comme
`heros-essai` : les réglages ne le nomment plus, et il sert de source aux copies
qui éprouvent le contrôle. Le rôdeur, le
mortier, le boss et le mannequin gardent leur habit et leurs poses (« Les
corps »).

### Le dépôt

Un personnage est un dossier `unity/Assets/Larsen/Modeles/<nom>/` :

- son corps, `<nom>.fbx`, avec son squelette ;
- une animation par fichier, `<nom>@<geste>.fbx` (le geste en minuscules,
  chiffres, tirets et tirets bas) ;
- un fichier de provenance, `provenance.txt`, une ligne `clé : valeur` par
  chose dite (`#` ouvre un commentaire) : `outil` (l'outil qui l'a créé),
  `formule` (la formule sous laquelle il a été créé) et `date` (AAAA-MM-JJ).

Un dossier sans provenance, ou dont la provenance ne dit pas l'outil, la
formule ou la date, est refusé : les droits d'un modèle tiennent à la formule
payante sous laquelle il a été créé. Un dossier sans son corps est refusé,
comme un fichier FBX qui ne suit pas `<nom>@<geste>.fbx`.

L'import (`ImportDesModeles`) ne touche que les fichiers posés directement dans
le dossier d'un personnage. Les modèles du Studio, et l'ancien modèle du héros
(`heros-guerrier`, sorti du build), gardent leur import.

### Le squelette

Tout fichier du dossier est importé avec un squelette humanoïde, sans caméra ni
lumière. Le corps tire son avatar de son propre squelette ; chaque animation
reprend l'avatar du corps de son dossier (`ImportDesModeles`). Un fichier qui
n'a que le squelette en tirerait un avatar qui ne s'accorde pas à celui du
corps : rejouée sur le corps, l'animation tournerait la main de travers sur son
avant-bras, et la lame qu'elle tient ne pointerait plus où l'animation la met.
Un modèle est refusé, avec son nom et sa raison :

- **aucun squelette** : ni rendu pesé sur des os, ni os dans ce que son import
  décrit. Rien d'autre n'est alors jugé ;
- **un os exigé manque** : chaque os qu'Unity exige d'un humanoïde
  (`HumanTrait.RequiredBone`) que l'avatar ne relie pas à un os du modèle est
  nommé (« il manque les os exigés d'un humanoïde : LeftLowerLeg ») ;
- **un avatar qui n'est pas un humanoïde valide**, ou pas d'avatar du tout ;
- **une animation qui ne porte pas l'avatar de son corps** (« son avatar n'est
  pas celui du corps (heros-essai.fbx) ») ;
- **un corps sans rendu pesé** sur son squelette ;
- **un rendu qui ne porte pas la matière à contours**, nommé avec sa matière.

L'ancien modèle du héros (`unity/Assets/Larsen/Assets/3d/heros/heros-guerrier.fbx`,
fait par script, sans os, sorti du build) est le cas rouge : passé par le
contrôle d'un corps, il est refusé, « heros-guerrier : refusé, aucun
squelette ».

Le relevé se lit sur le PC :

```powershell
& $unity -batchmode -projectPath unity -executeMethod Larsen.ControleDesModeles.Controler -larsenReleve $releve -logFile $journal
```

Il écrit, dans l'ordre :

- une ligne par dossier de `Modeles/`, dans l'ordre de leur nom (« temoin :
  accepté », « pillard : accepté ») ;
- sous la ligne d'un dossier, ses notes « sans objet », une ligne chacune : une
  règle qui ne s'applique pas n'est pas un refus, mais le relevé la dit
  (« heros-essai, sans objet : « ultime » touche tout autour du héros : la
  direction de la lame au début de son coup est sans objet ») ;
- une ligne de refus pour chaque dossier nommé qui manque : celui du héros (le
  champ `heros`) comme celui de chaque type d'ennemi (le champ `ennemis`), dans
  l'ordre des réglages (« heros-essai : refusé, aucun dossier », « pillard :
  refusé, aucun dossier »). Des réglages qui ne nomment pas le dossier du héros
  le disent aussi (« heros : refusé, les réglages des modèles (…) ne nomment pas
  son dossier ») ;
- la ligne de l'ancien modèle du héros, passé par le contrôle d'un corps
  (« heros-guerrier : refusé, aucun squelette »).

Il sort 0 quand tous les dossiers sont acceptés et que chaque dossier nommé est
là, 1 sinon (ou sans aucun dossier), 2 s'il n'a pas pu écrire le relevé.

### Le témoin

Le chemin se prouve sur un corps témoin, `Modeles/temoin/`, fabriqué par
script avec Blender sur le PC :

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --factory-startup --python unity\Assets\Larsen\Modeles\temoin\recette.py
```

La recette (`recette.py`) fabrique un squelette humanoïde en T aux noms d'os de
Mixamo, un corps lissé fait de volumes simples (chacun pesé à un seul os), une
matière « Temoin » d'un bleu d'acier, et une marche sur place d'une seconde dont
la dernière clé est la première. Elle écrit `temoin.fbx` (le corps et son
squelette) et `temoin@marche.fbx` (le squelette et la marche), sans os de bout.
Sa provenance dit Blender, aucune formule (un logiciel libre) et sa date.

Le témoin n'entre jamais dans le build : un test vérifie que, de `Modeles/`, le
build n'emporte que le dossier que nomme `heros` (« Le héros sur son
squelette »).

### Un personnage de Meshy

Le corps d'essai `Modeles/brandr-essai/` vient de Meshy, avec son squelette
(`mixamo`) et ses neuf gestes de la bibliothèque d'animations de Meshy
(`outils/assets/gestes_meshy.toml`). Le Studio le livre sous le slot
`modele:<nom>`, son corps tel que Meshy l'a riggé, et `IntegrationStudio`
fait ce que ses fichiers ne disent pas :

- **sa texture** : le corps embarque la texture que Meshy a peinte, que
  l'import ne retrouve pas seul. Elle est extraite dans `<nom>/Textures/`, et
  la matière à contours la reprend par son nom ;
- **son calage**, s'il n'en a pas, mesuré sur ses animations jouées sur son
  corps (`MesureDuCalage`, seuils dans `Modeles/ReglagesDeLaMesure.asset`) :
  les mètres d'un cycle par le chemin du bassin et le glissement d'un pied
  posé ; le coup, les images autour du pic de vitesse de la pointe de l'arme
  (de la main droite sans arme) qui en gardent au moins `partDuPicDuCoup` ;
  la garde, les images où la main la plus haute dépasse `partDeLaGarde` de sa
  course au-dessus du bassin. Le fichier mesuré le dit sur sa quatrième
  ligne ; un calage déjà là n'est jamais réécrit ;
- **la ligne de chaque geste facultatif** d'un héros (« Les gestes d'un
  héros ») présent dans le dossier et que le calage ne dit pas : elle s'ajoute
  en fin de fichier, sans réécrire une ligne déjà là, et l'intégration rejouée
  n'écrit rien. Elle se mesure sur la lame tenue, avec les durées du coup que le
  geste joue (`ReglagesDuHeros.asset`) : le début du coup est la première image
  de la fenêtre autour du pic où la lame (du poignet à la pointe) entre dans la
  part de disque du coup ; la fin, celle de la fenêtre, au moins une image après ;
  le `depuis`, la pose la plus armée (la lame la plus loin du regard), la plus
  tardive à égalité, parmi celles d'où l'élan joue l'animation à
  `vitesseMaximaleDeLElan` fois sa vitesse au plus, avec un millième de seconde de
  marge pour l'arrondi. Un dossier neuf mesure ces lignes avec les autres. Sur une
  copie de Brandr dont l'attaque est recopiée en `attaque-2`, la mesure écrit
  `attaque-2 : une fois ; coup 0,583 0,717 ; depuis 0,5`, près du calage retouché
  de son attaque (0,6 et 0,51).

La capture `studio-personnage` (`-larsenModele <nom>`) le pose dans l'arène,
jouant son coup au milieu de son repère, puis le montre frappé, dans l'éclair
du coup reçu (« Le rendu à contours »). Elle échoue si son corps n'a pas
d'avatar humanoïde valide, si une matière n'est pas celle du rendu à
contours, ou si une matière reste blanche sans texture
(`PersonnageEnScene.Fautes`). Il n'entre pas au catalogue des assets : rien ne
le porte tant que `ReglagesDesModeles` ne nomme pas son dossier.

**Brandr en jeu.** `Modeles/brandr/` est le héros du build : `heros` le nomme.
Le Studio l'a livré le 14 décembre 2026 (provenance : Meshy, formule Pro) : un
seul maillage remaillé de Meshy, une matière, « Material_0 », d'un ton blanc
que sa texture peinte (`Textures/Material_0_baseColor.jpg`, la fourrure blanche,
la tunique bleue) colore, et le squelette `mixamo` sans os des doigts. Sa main
droite est vide : il tient la lame d'essai comme une pièce à part (« Les gestes
d'un héros »). Ses neuf gestes viennent de la bibliothèque de Meshy, à 30 images
par seconde ; leur calage a été mesuré sur la main, puis retouché sur la lame
tenue (« Les gestes d'un héros »). Il n'a pas ses trois gestes facultatifs
(`attaque-2`, `attaque-3`, `coup-de-dash`) : ils viendront d'une seconde demande
au Studio, qui part de la table de `outils/assets/gestes_meshy.toml`. D'ici là,
les trois coups et le coup de dash jouent `attaque`, chacun à sa durée ; le jour
où ils sont livrés dans `Modeles/brandr/`, le jeu les prend sans code.

### Les gestes d'un héros

Le dossier du personnage que le héros porte a neuf animations, une par
fichier `<nom>@<geste>.fbx` : `repos`, `course`, `attaque`, `speciale`,
`ultime`, `dash`, `parade`, `coup-recu`, `chute`. Chacune se joue sur place : la
racine ne se déplace pas.

Un fichier de calage, `calage.txt`, dit ce que le fichier d'une animation ne dit
pas. Il s'écrit comme `provenance.txt` : une ligne `geste : valeur` par geste,
`#` ouvre un commentaire. La valeur dit `boucle` ou `une fois`, puis, séparés par
`;`, `cycle <mètres> m`, `coup <début> <fin>`, `garde <levée> <relâchée>` ou
`portion <début> <fin>`, en secondes de l'animation, avec la virgule ou le point
pour les décimales :

- `repos` et `course` bouclent, et eux seuls ;
- `course` dit les mètres parcourus en un cycle ;
- `attaque`, `speciale` et `ultime` disent leur coup, `parade` sa garde ;
  aucun autre geste n'a de repère ;
- `attaque`, `speciale` et `ultime` peuvent dire d'où part leur élan,
  `depuis <instant>` : l'élan joue l'animation de cet instant jusqu'au début du
  coup, au lieu de son début (« Le héros sur son squelette »). Sans `depuis`,
  l'élan part de 0. Une animation de bibliothèque arme son geste longtemps (le
  coup de l'attaque de Brandr commence à 0,6 s, quand l'élan du jeu dure
  0,06 s) : son élan se joue de là où l'arme est déjà armée ;
- `dash` et `coup-recu`, joués d'un seul tenant en une durée de jeu et sans
  repère, peuvent dire la portion de leur clip qu'ils jouent, `portion <début>
  <fin>` ; sur tout autre geste, c'est une faute. Sans portion, le geste joue son
  clip entier. Le dash joue sa portion en `dureeDuDash`, le coup reçu en
  `dureeDuCoupRecu` (« Le héros sur son squelette »). Une portion tient dans son
  animation, et sa fin vient après son début. Joué en sa durée de jeu, un tel
  geste ne va jamais au-delà de `vitesseMaximaleDUnGeste` (2,5) fois sa vitesse :
  un clip de 1,833 s joué en 0,14 s irait à 13 fois, et c'est la portion qui le
  ramène sous le plafond. `attaque-2`, `attaque-3` et `coup-de-dash` (ci-dessous)
  sont des coups calés sur leurs repères : la règle de l'élan les juge, et ils
  n'ont pas de portion.

**Les trois gestes facultatifs.** Le dossier d'un héros peut porter, en plus de
ses neuf gestes exigés, `attaque-2`, `attaque-3` et `coup-de-dash`. Le premier
coup de la suite joue `attaque` ; le deuxième joue `attaque-2`, le troisième
`attaque-3`, le coup de dash `coup-de-dash`, quand le corps les joue ; sinon chacun
joue `attaque`. Le rang du coup et le coup de dash se lisent sur l'attaque figée à
la pression (`AttaqueDuHeros`), le geste qui le joue sur `CalageDesGestes.GesteDuCoup`.
Un geste facultatif est joué quand son animation est là et que le calage dit son
coup par son début et sa fin.

- **Leur calage** s'écrit comme celui de `attaque` : `une fois ; coup <début>
  <fin> ; depuis <instant>`, le `depuis` facultatif. Ses règles sont celles de
  `attaque`, jugées avec les durées de leur coup dans `ReglagesDuHeros.asset` (le
  deuxième coup, le troisième, le coup de dash) : l'élan sous
  `vitesseMaximaleDeLElan`, la lame dans la part de disque du coup (60°) à sa
  première image, l'arme devant le corps, une animation qui n'est pas immobile.
- **Absent, il n'est pas une faute** : le dossier est jugé sur ses neuf gestes, et
  une ligne de calage d'un geste facultatif sans animation n'est pas lue.
- **Présent et fautif**, il fait refuser le dossier par le contrôle des modèles,
  qui sort 1, chaque faute le nommant (« « attaque-3 », le coup 3 de la suite :
  l'élan joue l'animation de 0 s à 0,4 s en 0,12 s… », « « attaque-3 » : au repère
  du coup (0,08 s), la lame pointe à … du regard »). Le corps du héros au build
  l'écarte, le dit au journal (« MODELES : le corps du héros « … » : « attaque-3 »
  est écarté, le coup qu'il joue garde « attaque » : … ») et ne fait pas échouer
  le build : ce coup joue `attaque`.
- **La table du Studio** (`outils/assets/gestes_meshy.toml`) donne leurs clips de
  la bibliothèque de Meshy, après les neuf : `attaque-2`, `Left_Slash` (97) ;
  `attaque-3`, `Charged_Axe_Chop` (237) ; `coup-de-dash`, `Thrust_Slash` (240).
  Choisis sur les aperçus de Meshy, aucun n'est un geste à l'épée sur place ; leur
  note dit ce qu'ils tiennent mal. Un test refuse une table qui nomme un geste que
  le jeu ne connaît pas, ou qui ne les range pas après les neuf, dans leur ordre.

Le champ `heros` de `unity/Assets/Larsen/Modeles/ReglagesDesModeles.asset` nomme
ce dossier ; il vaut « brandr ». Un autre dossier, comme le témoin, n'a pas
à porter ces gestes. Le dossier nommé par `heros` est refusé :

- **un geste manque**, chacun nommé (« il manque les gestes du héros :
  parade ») ;
- **pas de calage** (« aucun calage (calage.txt) : les boucles, la course et les
  repères des coups ne sont pas dits ») ;
- **le calage ne dit pas un geste** (« le calage ne dit rien de « parade » »),
  le dit deux fois, ou a une partie illisible ;
- **une boucle mal dite** (« repos » doit boucler, « attaque » ne boucle pas),
  le cycle de `course` absent, un repère manquant ou en trop ;
- **un repère sort de son animation**, ou une fin ne vient pas après son début ;
- **un `depuis` mal placé** : sur un geste qui n'a pas de coup (« « dash » n'a
  pas d'élan à caler, le calage lui donne « depuis » »), dit deux fois, ou hors
  de 0 au début de son coup (« l'élan de « attaque » part de 0,1 s : il faut
  entre 0 et le début de son coup (0,08 s) ») ;
- **un élan joué trop vite** : avec les durées de `ReglagesDuHeros.asset`,
  l'élan d'un coup, joué de son départ au début du coup, irait à plus de
  `vitesseMaximaleDeLElan` fois la vitesse de l'animation ; chaque coup est
  nommé, ceux de la suite et le coup de dash comptés un à un (« « attaque », le
  coup de dash : l'élan joue l'animation de 0 s à 0,08 s en 0,01 s, à 8 fois sa
  vitesse, au-delà de 2,5 fois : un « depuis » plus tard le ramène sous le
  plafond ») ;
- **une portion mal dite** : sur un geste qui n'en joue pas (« « chute » ne se
  joue pas d'un seul tenant, le calage lui donne « portion » »), dont la fin ne
  vient pas après le début, ou qui sort de son animation ;
- **un geste d'un seul tenant joué trop vite** : le dash, ou le coup reçu, joue sa
  portion (son clip entier sans elle) en sa durée de jeu à plus de
  `vitesseMaximaleDUnGeste` fois sa vitesse ; chacun est nommé (« dash : 1,833 s
  joués en 0,14 s, 13,1 fois sa vitesse, au-delà de 2,5 fois : une « portion »
  plus courte au calage le ramène sous le plafond ») ;
- **une boucle saute** au-delà de `margeDuSautDePose` (« Le saut de pose »), ou
  **une animation est immobile**. Une animation qui ne boucle pas n'a que son
  mouvement à prouver : aucun os ne tourne d'une pose à la suivante, et elle est
  refusée ;
- **l'arme n'est pas devant le corps** au repère d'un coup, ou le corps ne tient
  rien dans sa main droite (« Les gestes d'un ennemi », qui dit la règle pour le
  héros comme pour l'ennemi) ; et la lame ne pointe pas dans la part de disque du
  coup de l'attaque ou de la spéciale (« Le héros sur son squelette ») ;
- **un geste facultatif présent est fautif** (« Les trois gestes facultatifs »).

Si le dossier nommé par `heros` manque, le relevé du contrôle le dit (« Le
squelette ») et sort 1.

**L'arme tenue.** Un corps peut tenir son arme comme une pièce à part : un
personnage de Meshy est un seul maillage, sa main droite vide. Un corps tient
son arme quand le plus loin des sommets pesés surtout sur sa main droite dépasse
de la main plus loin que son avant-bras n'est long : la main elle-même, pesée sur
son os, est plus courte ; une lame est plus longue. Sinon, le jeu y pose une pièce
(`ArmeTenue`) : le modèle que le catalogue du Studio range sous
`arme:lame-de-brandr` s'il existe, sinon la lame d'essai. La pièce est un enfant
de l'os de la main droite, nommé « Arme tenue », et en suit chaque pose ; sa
poignée est à `priseDeLArme` de la main, dans les axes de l'os, elle est tournée
de `angleDeLArme` dans le repère de l'os, et mise à l'échelle pour que sa pointe
soit à `longueurDeLArme` mètres de sa poignée, quelle que soit l'échelle du corps
(« Le héros sur son squelette »). Elle n'a aucune collision et ne change aucune
portée : les coups touchent ce que l'automate dit. La pointe de l'arme se lit
alors sur elle : son sommet le plus loin de la main. La longueur ne dépasse pas
son plafond, `longueurMaximaleDeLArme` (1,3 m), et ce plafond ne dépasse pas la
portée du premier coup de la suite (1,8 m) : la lame ne passe jamais où le coup
ne touche pas. Un corps qui tient sa propre arme, comme le corps d'essai, ne
reçoit pas de pièce.

La lame d'essai (`Modeles/LameDEssai.prefab`, son maillage `LameDEssai.asset` et
sa matière `LameDEssai.mat`) est la lame du corps d'essai, sortie en modèle à
part par l'outil `LameDEssai` : les triangles de sa matière « Lame », la poignée
à l'origine, la lame sur l'axe avant, un acier clair sur le rendu à contours.
Elle est posée à la racine de `Modeles/`, hors du dossier d'un personnage :

```powershell
& $unity -batchmode -projectPath unity -executeMethod Larsen.LameDEssai.Commande -logFile $journal
```

Le contrôle d'un héros qui ne tient rien le juge avec sa pièce. Le corps du
héros au build (`CorpsDuHerosAuBuild`) nomme la pièce, et refuse une main droite
vide sans pièce (« le corps ne tient aucune arme dans sa main droite, et aucune
pièce ne lui est posée »), un élan au-delà de son plafond et une arme plus
longue que la portée du premier coup : la commande sort alors 1. La capture
d'un personnage (`studio-personnage`) et la mesure du calage posent la pièce
au dossier du héros.

Le corps d'essai, `Modeles/heros-essai/`, est fabriqué par sa recette Blender,
sur le PC :

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --factory-startup --python unity\Assets\Larsen\Modeles\heros-essai\recette.py
```

Elle fabrique le squelette du témoin, des volumes simples, une lame d'environ
0,9 m pesée tout entière sur la main droite, et deux matières : « HerosEssai »,
un bleu d'acier sombre, et « Lame », un acier clair. Aucune ne prend la couleur
du danger. Rejouée, elle réécrit les mêmes octets. Sa provenance dit Blender,
aucune formule et sa date.

Les animations sont écrites à 60 images par seconde, aux durées de
`ReglagesDuHeros.asset` arrondies à l'image : `repos` 120 images (2 s),
`course` 30 (0,5 s, pour 3,5 m), `attaque` 24 (0,4 s), `speciale` 43
(≈ 0,717 s), `ultime` 37 (≈ 0,617 s), `dash` 11 (≈ 0,183 s), `parade` 39
(0,65 s), `coup-recu` 12 (0,2 s), `chute` 24 (0,4 s, sa dernière pose se tient).
Il porte aussi les trois gestes facultatifs, aux durées de leur coup :
`attaque-2` 20 images (≈ 0,333 s), un revers armé à sa gauche qui balaie vers sa
droite, la lame à 38° à gauche du regard au début du coup ; `attaque-3` 31
(≈ 0,517 s), un coup lourd d'une main, la lame levée derrière la tête pendant
l'élan, basculée devant lui au début du coup (23° à droite, encore haute) puis
abattue jusqu'aux genoux ; `coup-de-dash` 19 (≈ 0,317 s), une fente sur la jambe
avant, la lame droit devant (16° à droite au début du coup).
Ce sont des chiffres de départ, et les animations sont faites par script : elles
prouvent le chemin et le calage, pas le niveau d'un jeu vendu. Le corps d'essai
n'est plus le héros du build : Brandr a pris sa place en changeant `heros`, sans
code, et le build n'emporte plus rien de `heros-essai/`. Il reste le banc du
chemin : l'import, la copie d'un dossier, la lecture du calage, sa lame et les
gestes facultatifs se jugent sur lui (son calage : l'attaque 0,08 à 0,18 s, la
spéciale 0,25 à 0,37 s, l'ultime 0,2 à 0,32 s, la parade 0,06 à 0,4 s, la course
3,5 m, `attaque-2` 0,06 à 0,14 s, `attaque-3` 0,12 à 0,22 s, `coup-de-dash` 0,04 à
0,12 s, aucun `depuis`).

**Le corps de Brandr** (`Modeles/brandr/`, « Brandr en jeu ») joue les neuf
gestes de la bibliothèque de Meshy, à 30 images par seconde : `repos` 1,667 s,
`course` 0,533 s (pour 3,559 m), `attaque` 1,5 s, `speciale` 2,2 s, `ultime`
2,5 s, `dash` 1,833 s, `parade` 1,833 s, `coup-recu` 1,633 s, `chute` 2,5 s.
Leur calage a été mesuré sur la main nue (`MesureDuCalage`), puis retouché sur la
lame tenue :

- **le début du coup** de l'attaque et de la spéciale est l'instant où la lame
  tenue entre dans la part de disque du coup, dans la fenêtre que la mesure a
  trouvée sur la main (0,467 à 0,667 s pour l'attaque, 1,083 à 1,3 s pour la
  spéciale). Mesurée sur la main, la fenêtre s'ouvrait quand la lame était encore
  armée derrière Brandr : l'attaque commence à 0,6 s, la lame à 22° à droite du
  regard ; la spéciale à 1,183 s, la lame à 57° à gauche. L'ultime garde son début
  mesuré, 0,733 s, la lame devant lui ;
- **le `depuis`** de chaque coup part d'une pose d'armé, l'élan sous sa vitesse
  maximale avec l'élan le plus court du geste : l'attaque à 0,51 s, la lame armée
  derrière lui (le coup de dash y joue 0,09 s d'animation en 0,04 s, 2,25 fois sa
  vitesse) ; la spéciale à 0,967 s, la main au plus loin derrière lui (0,86 fois) ;
  l'ultime à 0,4 s, le bras qui monte (1,67 fois) ;
- **la portion** du dash et du coup reçu est la part du clip que leur durée de
  jeu permet sous `vitesseMaximaleDUnGeste`. `MesureDuCalage` la mesure : une
  fenêtre longue de `vitesseMaximaleDUnGeste` fois la durée de jeu, écrite au
  millième sans dépasser le plafond. Pour le dash, c'est la fenêtre où le bassin
  parcourt le plus de chemin ; pour le coup reçu, la fenêtre centrée sur l'image
  où le bassin recule le plus vite. Une animation qui tient entière sous le
  plafond n'en reçoit pas. Le dash de Brandr joue `portion 0,817 1,166`, soit
  0,349 s de clip en 0,14 s, 2,49 fois sa vitesse ; avant, ses 1,833 s se
  jouaient en 0,14 s, 13,1 fois. Son coup reçu joue `portion 0,117 0,866`, soit
  0,749 s en 0,3 s ; avant, ses 1,633 s se jouaient par-dessus tout geste, avec
  la secousse que le clip porte en son début.

Le calage livré de Brandr, que ce tableau garde égal à `calage.txt`. Pour la
parade, « début » et « fin » sont l'instant où la garde est levée et celui où
elle se relâche ; « depuis » est l'instant d'où part l'élan du coup, « — » quand
le calage ne dit pas de départ (l'élan part alors de 0) ; « portion » est la
part du clip que joue un geste d'un seul tenant, de son début à sa fin, « — »
quand le geste joue son clip entier.

| geste | nom | boucle | cycle | début | fin | depuis | portion |
|---|---|---|---|---|---|---|---|
| repos | `repos` | oui | — | — | — | — | — |
| course | `course` | oui | 3,559 m | — | — | — | — |
| attaque | `attaque` | non | — | 0,6 s | 0,667 s | 0,51 s | — |
| spéciale | `speciale` | non | — | 1,183 s | 1,3 s | 0,967 s | — |
| ultime | `ultime` | non | — | 0,733 s | 1,083 s | 0,4 s | — |
| dash | `dash` | non | — | — | — | — | 0,817 à 1,166 s |
| parade | `parade` | non | — | 0,35 s | 0,683 s | — | — |
| coup reçu | `coup-recu` | non | — | — | — | — | 0,117 à 0,866 s |
| chute | `chute` | non | — | — | — | — | — |

**Sa lame.** Brandr tient la lame d'essai (« L'arme tenue ») d'une prise de
poing : la poignée à 9 cm de l'os de la main le long de l'avant-bras
(`priseDeLArme`, (0 ; 0,09 ; 0)), la lame sortant du poing côté pouce, à angle
droit de l'avant-bras, la garde dans le sens de l'avant-bras (`angleDeLArme`,
(−3,15 ; −35,3 ; −5,73)). Au repos, elle pointe en avant, basse, à 40° à droite du
regard ; en parade, elle est levée en travers devant lui. Aucune matière de
Brandr ni de sa lame n'est de la famille du danger : ni le ton de sa matière, ni
le ton moyen que sa texture peint, ni l'acier clair de la lame.

### Les gestes d'un ennemi

Chaque type d'ennemi qui a un corps à squelette porte un dossier de `Modeles/`
et sept animations, une par fichier `<nom>@<geste>.fbx` : `repos`, `marche`,
`annonce`, `coup-recu`, `projection`, `chute`, `etourdi`. Chacune se joue sur
place : la racine ne se déplace pas, le bassin ne bouge que sur la verticale.

Le calage (`calage.txt`) s'écrit comme celui du héros (« Les gestes d'un
héros ») : une ligne `geste : valeur` par geste, `boucle` ou `une fois`, puis,
séparés par `;`, `cycle <mètres> m`, `coup <instant>` ou `portion <début>
<fin>`, en secondes de l'animation, avec la virgule ou le point pour les
décimales :

- `repos`, `marche` et `etourdi` bouclent, et eux seuls ;
- `marche` dit les mètres parcourus en un cycle ;
- `annonce` est le seul geste à repère : `coup <instant>`, un seul instant, celui
  où l'arme touche, ou, pour un tir, celui où le tir part. Aucun autre geste n'a
  de repère ;
- `coup-recu`, joué d'un seul tenant en `dureeDuCoupRecuDUnEnnemi`, peut dire la
  portion de son clip qu'il joue, comme celui du héros (« Les gestes d'un
  héros ») ; sur tout autre geste, c'est une faute. Sans portion, il joue son clip
  entier ; avec ou sans elle, il ne va jamais au-delà de `vitesseMaximaleDUnGeste`
  fois sa vitesse, et le contrôle des modèles, comme celui d'avant build, refuse
  un calage qui le dépasserait. La mesure du calage la pose, d'une fenêtre centrée
  sur l'image où le bassin recule le plus vite. Le pillard de Meshy joue
  `coup-recu : une fois ; portion 0,117 0,866` : 0,749 s de clip en 0,3 s. Les
  corps d'essai, dont le coup reçu dure 0,3 s, n'ont pas de portion.

Le champ `ennemis` de `unity/Assets/Larsen/Modeles/ReglagesDesModeles.asset`
nomme, pour chaque type d'ennemi du catalogue, le dossier qui porte son corps :

- `contact` : `pillard`, le pillard de Meshy ;
- `tireur` : `archer-essai` ;
- `lourd` : `porte-bouclier-essai`.

Un dossier que ce champ ne nomme pas (le pillard d'essai, `pillard-essai`) reste
dans `Modeles/` : le contrôle ne le juge pas comme un ennemi de lui-même, le build
ne l'emporte pas, et il n'est jugé que pour le type qu'on lui donne.

Un type sans dossier nommé (le rôdeur, le mortier) n'en exige pas. Un type vide,
un dossier vide ou un type nommé deux fois rend les réglages faux : le contrôle
ne mesure plus le mouvement des gestes, et chaque dossier qui porte des gestes
est refusé (« les réglages des modèles (…) manquent ou sont faux : le mouvement
des gestes ne se mesure pas »). Le dossier que `heros` nomme est jugé comme celui
d'un héros ; un autre dossier, comme le témoin, n'a pas à porter ces gestes.

Un dossier nommé pour un type d'ennemi est refusé, outre les refus de « Le
dépôt » et de « Le squelette », comme celui du héros :

- **un geste manque**, chacun nommé (« il manque les gestes de l'ennemi :
  annonce ») ;
- **pas de calage** (« aucun calage (calage.txt) : les boucles, la marche et
  l'instant du coup de l'annonce ne sont pas dits ») ;
- **un calage faux** : un geste qu'il ne dit pas, dit deux fois, ou qui a une
  partie illisible ; une boucle mal dite (« « etourdi » doit boucler, le calage
  dit « une fois » ») ; les mètres de `marche` absents ; un repère manquant ou en
  trop (« « chute » n'a pas de repère, le calage lui donne « coup » ») ; le coup
  de `annonce` dit par un début et une fin (« le coup de « annonce » se dit d'un
  seul instant, le calage lui donne un début et une fin ») ;
- **un repère hors de son animation** (« le coup de « annonce » (1,2 s) sort de
  son animation (0 à 1 s) ») ;
- **une portion mal dite** (sur un geste autre que `coup-recu`, sortie de son
  animation, ou dont la fin ne vient pas après le début) ou **un coup reçu joué
  trop vite**, comme pour le héros ;
- **une boucle saute** au-delà de `margeDuSautDePose` (« Le saut de pose »), ou
  **une animation est immobile**, comme pour le héros ;
- **l'arme n'est pas devant le corps** (ci-dessous).

**L'arme devant le corps**, pour le héros comme pour l'ennemi. Au repère du coup
(le début du coup de l'attaque, de la spéciale et de l'ultime pour le héros,
l'instant de l'annonce pour l'ennemi), la pointe de l'arme que tient la main
droite est devant le corps : au-delà du plan qui passe par le bassin, du côté de
l'avant du modèle. La pointe est le sommet pesé surtout sur la main droite qui en
est le plus loin, à la pose de liaison ; elle suit la main dans chaque pose. Un
corps qui ne tient rien dans sa main droite est refusé (« le corps ne tient
aucune arme dans sa main droite : l'arme au repère du coup ne se juge pas »),
comme une arme derrière lui (« « annonce » : au repère du coup (0,6 s), l'arme
est derrière le corps »). Le héros y ajoute la lame sur la cible (« Le héros sur
son squelette »). L'ultime touche tout autour : la règle de la part de disque y
est sans objet, et le relevé le dit (« Le squelette »).

Les trois corps d'essai sont fabriqués par leur recette Blender, sur le PC :

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --factory-startup --python unity\Assets\Larsen\Modeles\pillard-essai\recette.py
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --factory-startup --python unity\Assets\Larsen\Modeles\archer-essai\recette.py
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --factory-startup --python unity\Assets\Larsen\Modeles\porte-bouclier-essai\recette.py
```

Ce que les trois partagent vit dans un module commun,
`unity/Assets/Larsen/Modeles/guerriers_essai.py`, posé à côté des dossiers et non
dedans : le contrôle des modèles ne prend pour un personnage que les dossiers de
`Modeles/`. Le module fait le squelette humanoïde en T du témoin, mis à la taille
du guerrier ; son corps, fait des volumes du témoin amincis ou épaissis, chacun
pesé à un seul os, et son arme, pesée à la main qui la tient ; les poses, les
gestes cuits et les fichiers. Chaque recette ne donne que ses proportions, son
arme, ses tons et ses poses clés. Rejouée, une recette réécrit les mêmes octets :
elle se relance dans un Blender dont le hachage de Python est fixe, les volumes
sont écrits sommet par sommet, et l'en-tête de chaque fichier FBX porte la date
de la provenance, non celle de l'export. Chaque provenance dit Blender, aucune
formule (un logiciel libre) et sa date.

- **Les tailles** sont la `hauteurDuCorps` de leur type : le pillard 2 m (contact),
  l'archer 2,6 m (tireur), le porte-bouclier 1,8 m (lourd). Le corps à sa pose de
  liaison les tient à 5 cm près.
- **Les proportions**, relatives à celles du témoin (largeur, épaisseur, puis
  l'épaisseur des membres et du torse) : le pillard, maigre et courbé, 0,85, 0,85
  et 0,7 ; l'archer, haut et étroit, 0,72, 0,8 et 0,75 ; le porte-bouclier, large
  et bas, 1,45, 1,25 et 1,35.
- **Les armes.** Le pillard tient une lame courte au poing droit. L'archer tient
  son arc de la main droite, celle dont l'arme est jugée : la poignée au poing, les
  branches vers le haut et le bas, la corde tendue de l'une à l'autre, et un
  carquois au dos. Sa main gauche tient une flèche : encochée et tendue vers
  l'arc pendant l'annonce, puis, au départ du tir, la corde est vide et la main
  part au carquois, où elle tient la flèche suivante, pointe en haut. Une animation
  d'humanoïde ne cache pas un morceau du corps : la flèche qui vole est celle du
  tir du jeu, pas celle du corps. Le porte-bouclier tient une hache courte au poing droit et son
  bouclier au poing gauche.
- **Deux matières**, les mêmes pour les trois, en linéaire : « OsPale » pour le corps
  (0,6 ; 0,62 ; 0,64) et « Fer » pour l'arme (0,16 ; 0,17 ; 0,2). Aucune n'a la
  couleur du danger, ni le nom ou le ton d'une matière du héros.

**Les durées** viennent des réglages livrés du jeu, lus dans leurs fichiers :

- l'annonce dure `tempsDAnnonce` temps de son type (`Ennemis/`), au tempo du
  morceau du lieu (`Musique/ReglagesDuTemps.asset`, 120, un temps de 0,5 s) : 1 s
  pour l'archer (2 temps), 2 s pour le porte-bouclier (4 temps). Le corps livré
  du pillard a été écrit quand son annonce durait 2 temps (1 s) ; elle en dure
  maintenant 1 (0,5 s), et le jeu joue son geste sur l'annonce réelle, comme pour
  tout type. L'arme touche à la fin de l'annonce, sauf pour l'archer ;
- le tir de l'archer part `avanceDuDepart` (un demi-temps, 0,25 s) avant la
  frappe, donc à 0,75 s de son annonce de 1 s ;
- l'étourdi boucle sur le `tempsDuVacillement` de son type
  (`Corps/Resources/ReglagesDesCorps.asset`), 1 temps, 0,5 s ;
- la marche dure deux temps, 1 s, et avance de son cycle de calage : 3,5 m, 2,5 m,
  1,8 m ; le jeu la joue à la vitesse de son type (`vitesseDApproche`), donc plus
  vite que son cycle pour le pillard (5,5 m/s) ;
- le repos (2 s), le coup reçu (0,3 s), la projection (1,2 s) et la chute (1 s, sa
  dernière pose se tient) n'ont aucun réglage : ce sont des chiffres de départ,
  à revoir manette en main.

Tout est écrit à 60 images par seconde, arrondi à l'image. Le calage livré, que ce
tableau garde égal aux trois `calage.txt` : pour chaque corps, si le geste boucle,
ses mètres par cycle, l'instant du coup de l'annonce, sa durée en secondes et en
images.

| geste | nom | `pillard-essai` | `archer-essai` | `porte-bouclier-essai` |
|---|---|---|---|---|
| repos | `repos` | boucle ; 2 s (120 images) | boucle ; 2 s (120 images) | boucle ; 2 s (120 images) |
| marche | `marche` | boucle ; cycle 3,5 m ; 1 s (60 images) | boucle ; cycle 2,5 m ; 1 s (60 images) | boucle ; cycle 1,8 m ; 1 s (60 images) |
| annonce | `annonce` | une fois ; coup 1 s ; 1 s (60 images) | une fois ; coup 0,75 s ; 1 s (60 images) | une fois ; coup 2 s ; 2 s (120 images) |
| coup reçu | `coup-recu` | une fois ; 0,3 s (18 images) | une fois ; 0,3 s (18 images) | une fois ; 0,3 s (18 images) |
| projection | `projection` | une fois ; 1,2 s (72 images) | une fois ; 1,2 s (72 images) | une fois ; 1,2 s (72 images) |
| chute | `chute` | une fois ; 1 s (60 images) | une fois ; 1 s (60 images) | une fois ; 1 s (60 images) |
| étourdi | `etourdi` | boucle ; 0,5 s (30 images) | boucle ; 0,5 s (30 images) | boucle ; 0,5 s (30 images) |

Le relevé du contrôle (« Le squelette ») écrit une ligne par dossier, donc une
pour chacun des trois (« pillard-essai : accepté »), une pour le pillard de Meshy
(« pillard : accepté »), et une ligne de refus par dossier nommé qui manque
(« pillard : refusé, aucun dossier »), avec la sortie 1. Le pillard d'essai,
que les réglages ne nomment plus, n'a pas de ligne de refus s'il manque.

De `Modeles/`, le build emporte le dossier du héros et les trois dossiers que les
réglages nomment (le pillard de Meshy, l'archer et le porte-bouclier d'essai),
entiers ; jamais le témoin, ni le pillard d'essai. Ces corps mènent leurs
ennemis en salle (« Les ennemis sur leur squelette »).

**Ses preuves.** Dans les tests EditMode `Larsen.Tests` :

- `ModelesTests` : une copie du pillard sans son annonce est refusée, et le geste
  est nommé ; une copie sans provenance est refusée ; un coup calé à 0,6 s, quand
  le bras est encore levé derrière le corps, est refusé, l'arme derrière le corps
  étant la seule faute ; la marche du pillard, entière, passe sous la marge du
  saut, et coupée à mi-cycle, saute et est vue. Le pillard de Meshy, l'archer et
  le porte-bouclier d'essai, que les réglages nomment, sont jugés comme des
  ennemis et acceptés ; le pillard d'essai, qu'ils ne nomment plus, n'est pas
  jugé comme un ennemi de lui-même, et contrôlé comme un ennemi pour le type
  contact, il est accepté ; sans type donné, sa montée est sautée, et le verdict
  le dit, quand celle du pillard de Meshy se juge. Les réglages nomment
  contact → pillard, tireur → archer-essai, lourd → porte-bouclier-essai, et pas
  le rôdeur, le mortier ni le pillard d'essai ; un type vide, un dossier vide ou
  un type nommé deux fois est dit ; un dossier nommé absent sort en refus, et
  l'absence du pillard d'essai n'en fait aucun.
  Chaque calage faux est vu, avec son message : un coup hors de son animation, un
  coup dit par un début et une fin ou pas dit, une boucle mal dite, des mètres de
  marche absents, un repère en trop, un geste que le calage ne dit pas ; un
  calage d'ennemi jugé comme celui d'un héros est refusé. Le build emporte entiers
  les trois dossiers nommés (le pillard de Meshy, l'archer et le porte-bouclier
  d'essai), et un geste ou un corps qui en manque est vu, nommé ; il n'emporte
  rien du pillard d'essai, et un fichier du pillard d'essai qui y entrerait sans
  être nommé est vu ;
- `SilhouettesTests` : les trois corps, au repos, dessinés sur la grille de 5 cm,
  de face, de côté et d'en haut, ne se recouvrent pas au-delà de 60 %, aucune
  paire ; le recouvrement relevé va de 18 à 31 %. Un pillard aux formes de
  l'archer est vu confondu avec lui. Le plancher d'une silhouette non vide est le
  quart de celui des formes simples du catalogue : un corps maigre en couvre
  moins. Chaque corps a la taille de son type, à 5 cm près. Aucune des matières
  des corps que les réglages nomment n'est une matière du héros, ni ne peint
  (sa texture et l'éclaircissement de son type compris) la couleur du danger ou
  le ton que peint une matière du héros, et le contrôle voit le danger, ces tons,
  une matière du héros reprise et un éclaircissement tiré vers le ton du héros
  quand on les lui donne. Les noms ne comptent pas : Meshy nomme « Material_0 »
  chaque matière blanche texturée, celle de Brandr comme celle du pillard ;
- la capture `-larsenScenario ennemis-essai`, regardée à l'œil, la caméra restant
  celle du jeu : les trois côte à côte au repos, de trois quarts, dans l'arène près
  du héros et du mannequin ; l'arme levée à la fin de l'annonce (0,75 s, 0,73 s,
  1,57 s) ; le coup abattu, ou la flèche partie (1 s, 1 s, 2 s) ; le corps
  renversé, à 0,34 s de la projection ; le corps à terre, à la dernière pose de la
  chute. Une zone du danger, posée à côté, reste ce qui se voit le mieux. Chaque
  photo échoue si une silhouette sort de l'image ou en chevauche une autre, ou si
  la pose ne dit pas ce que la photo annonce. La dernière photo du groupe,
  « f-lame-au-coup », reprend la lame du héros sur le mannequin, à la première
  image du coup de l'attaque (« La lame sur la cible ») : elle échoue si le héros
  n'est plus à la première image de son coup.

### La veilleuse de la halte

La veilleuse de feu, qui tient l'étal de la halte (« L'étal en scène »), est un
personnage de `Modeles/` : le champ `veilleuse` de
`unity/Assets/Larsen/Modeles/ReglagesDesModeles.asset` nomme son dossier,
`veilleuse-essai`. Un nom vide, ou le dossier du héros ou d'un ennemi, rend les
réglages faux.

Elle n'a qu'**un seul geste, `repos`, qui boucle**, sans cycle ni repère ; son
calage le dit (`repos : boucle`). Son dossier est refusé, outre les refus de
« Le dépôt » et de « Le squelette » (un corps sans squelette humanoïde est
refusé) :

- **le repos manque** (« il manque les gestes de la veilleuse : repos ») ;
- **un autre geste est là**, chacun nommé (« des gestes ne sont pas de la
  veilleuse, qui n'a que repos : marche ») : son jeu est exclusif ;
- **le calage est absent ou faux** (« « repos » doit boucler, le calage dit
  « une fois » ») ;
- **le repos saute** au-delà de `margeDuSautDePose`, ou est immobile (« Le saut
  de pose »).

Le relevé du contrôle écrit sa ligne de dossier (« veilleuse-essai : accepté »),
une ligne de refus si son dossier manque ou n'est pas nommé, et la ligne de la
veilleuse : « veilleuse : « veilleuse-essai », squelette humanoïde, un seul
geste, « repos », qui boucle sans saut de pose ».

`Modeles/CorpsDeLaVeilleuse.asset` porte au jeu son corps, son repos et son
calage. Il ne s'écrit pas à la main : l'éditeur le remplit depuis le dossier
nommé (`CorpsDeLaVeilleuseAuBuild`) après chaque import sous `Modeles/` et avant
chaque build, qu'une faute fait échouer ; sans écran,
`-executeMethod Larsen.CorpsDeLaVeilleuseAuBuild.Commande` sort 0 sans faute, 1
sinon. Changer `veilleuse` change son corps dans le build, sans code : le corps
de Meshy remplacera celui d'essai ainsi. Le build emporte son dossier entier.

Son corps d'essai est fabriqué par Blender, sur le PC, par le module commun des
guerriers d'essai, où un personnage déclare ses gestes, ceux qui bouclent et
ses durées :

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --factory-startup --python unity\Assets\Larsen\Modeles\veilleuse-essai\recette.py
```

Une femme debout, droite, les mains jointes devant elle, sans arme, de 1,75 m,
plus fine que les guerriers (0,78, 0,78 et 0,6), en longue robe. Deux matières
chaudes, en linéaire : « Peau » (0,62 ; 0,40 ; 0,25) et « Robe » (0,22 ; 0,045 ;
0,02) ; aucune n'a la couleur du danger. Son repos est une respiration de 2 s
(120 images), un chiffre de départ.

**Ses preuves.** `ModelesTests` : la veilleuse d'essai est nommée, jugée sur son
jeu et acceptée ; montée avec une marche en plus, sans repos, avec un repos calé
« une fois » ou avec le modèle du Studio sans squelette pour corps, elle est
refusée, la faute nommée ; son repos coupé à mi-souffle saute et est vu ; un
dossier absent ou non nommé sort en refus ; son corps au build suit le dossier,
et privé de son repos ou porté par un corps sans avatar humanoïde, il est vu.

### Le rendu à contours

Tout modèle passé par ce chemin reçoit le même rendu, le shader
`Larsen/AContours` (`unity/Assets/Larsen/Rendu/AContours.shader`) :

- **Deux tons en aplat.** Le ton du modèle (`_BaseColor` × sa texture) se peint
  tel quel là où la lumière principale arrive, et multiplié par `partDeLOmbre`
  là où elle n'arrive pas. La lumière se lit en demi-Lambert (N·L ramené entre 0
  et 1), multipliée par l'ombre portée de la lumière principale, et passe à
  l'ombre sous `seuilDeLOmbre`. Rien d'autre ne nuance le ton : ni la couleur de
  la lumière, ni l'éclairage ambiant, ni un reflet.
- **Une ombre franche.** Entre la lumière et l'ombre, il n'y a pas de dégradé :
  une seule frontière.
- **Un contour.** La coque du modèle, retournée et poussée le long de ses
  normales de `epaisseurDuContour` mètres, est peinte de `couleurDuContour`.
  0,03 m fait environ deux pixels à la caméra du jeu en 1600 × 900.
- **Ni les tons ni le contour ne prennent la couleur du danger.**
- **Un corps peut être éclairci.** Le ton (`_BaseColor` × sa texture) est mêlé à
  `_TonDEclaircissement` pour la part `_Eclaircissement`, avant l'éclair et
  l'ombre : les deux tons en aplat, l'ombre franche et le contour restent. Les
  deux se posent sur l'instance par un bloc de propriétés, la matière n'est pas
  touchée ; à une part de 0, le ton est celui de la matière. Leur valeur vient de
  la ligne du type dans les réglages des modèles (« Les ennemis sur leur
  squelette »).
- **L'éclair du coup reçu se peint, texture comprise.** Le corps touché (le
  héros, un ennemi, le boss, le mannequin) pose `_Eclair` sur ses rendus le
  temps de son éclair (`Larsen.EclairDuCoup`), et l'en retire après. Le shader
  mêle alors au ton, après la texture et l'éclaircissement et avant l'ombre,
  `couleurDeLEclair` pour `partDeLEclair` : un modèle texturé, dont la matière
  est blanche, s'éclaire comme un modèle uni, un corps éclairci aussi, et son
  côté à l'ombre garde `partDeLOmbre` de l'éclair. Le ton de la matière n'est
  pas touché. Une matière qui ignore `_Eclair` (les formes d'attente, en Lit)
  reçoit le même mélange dans son `_BaseColor`. L'éclair et l'éclaircissement
  vivent dans le même bloc : poser ou retirer l'un garde l'autre, et un rendu qui
  ne porte ni l'un ni l'autre n'a plus de bloc.
- **L'éclair ne prend pas la couleur du danger** : `couleurDeLEclair` est lue
  par le contrôle de la couleur du danger, comme le contour.

L'import d'un modèle (`ImportDesModeles`) charge ce shader par son chemin et en
dépend : le modèle se réimporte quand le shader change. Sur un projet neuf, un
modèle importé avant le shader le dit au journal et se réimporte à la fin du
même import, le shader prêt. Sans le fichier du shader, l'import du modèle
échoue : un modèle ne garde jamais une autre matière.

Les modèles du Studio (le décor, les objets, les armes, et les ennemis qu'il
habille) reçoivent le même shader, par leur intégration
(`Larsen.IntegrationStudio.Integrer`) : chaque matière du FBX est rangée en
`.mat` dans `Materiaux/`, à côté de lui, et bâtie sur `Larsen/AContours`. La
texture que le FBX embarque (celle que Meshy peint) est écrite dans
`Textures/`, à côté de lui, et en est le ton, que la matière ne teinte pas ;
sans texture, le ton est la couleur du FBX, telle qu'Unity la lit. Unity
reconnaît une image à son extension : une texture embarquée sans elle arrête
l'intégration, qui la nomme, plutôt que de laisser le modèle gris (l'export de
Blender, `outils/assets/blender_pipeline.py`, nomme chaque image avec
l'extension de son format). Une intégration refaite rebâtit chaque matière
d'après le FBX, dans le même fichier. Sans le shader, l'intégration échoue.
La capture `-larsenScenario studio-decor -larsenSlot <slot>` pose le modèle
d'un décor, d'un objet ou d'une arme du catalogue à côté du héros, pour
comparer les deux rendus.

Les chiffres sont communs à tout modèle et vivent dans
`unity/Assets/Larsen/Rendu/Resources/ReglagesDuRendu.asset`. `RenduAContours`
les pose en variables globales du shader : dans le jeu avant la première scène,
et dans l'éditeur après chaque rechargement du code. Ce sont des chiffres de
départ, à revoir avec la planche de style. Un test garde ce tableau égal à
l'asset : un nombre s'écrit à la française, une couleur `(r ; g ; b)`, opaque.

| réglage | champ | valeur |
|---|---|---|
| épaisseur du contour | `epaisseurDuContour` | 0,03 m |
| seuil de l'ombre | `seuilDeLOmbre` | 0,5 |
| part du ton que garde l'ombre | `partDeLOmbre` | 0,55 |
| couleur du contour, sombre et froide | `couleurDuContour` | (0,08 ; 0,1 ; 0,16) |
| couleur de l'éclair du coup reçu | `couleurDeLEclair` | (1 ; 1 ; 1) |
| part du ton que l'éclair remplace, au-dessus de 0 et jusqu'à 1 | `partDeLEclair` | 1 |

### L'animation

Un modèle joue une animation par son lecteur (`LecteurDuModele`), qui ne lit
aucune horloge : ni le temps des images, ni l'horloge du système, ni celle de
l'audio. On lui donne l'instant, en secondes depuis le début de l'animation,
et il pose le squelette à cet instant. Une boucle se lit modulo sa durée ; une
animation qui ne boucle pas s'arrête à sa première et à sa dernière image. La
racine ne bouge pas : l'animation pose le corps, elle ne le déplace pas.

Le même instant donne donc la même pose à 30, 60 et 144 images par seconde.
C'est celui qui mène le lecteur qui choisit l'instant, sans que le lecteur
retarde rien : l'horloge audio mène les témoins de la mesure de la cadence,
l'automate du héros mène son squelette (« Le héros sur son squelette »).

Chaque animation d'un dossier de `Modeles/` est importée sur place : la hauteur,
l'orientation et la place du corps restent dans la pose, prises de l'animation
d'origine (`ImportDesModeles`). Sans cela, Unity en tire un mouvement de la
racine que le lecteur ne joue pas : une chute flotterait à hauteur d'homme, un
tour sur soi-même ne tournerait pas. Deux tests le gardent sur le corps d'essai :
la chute finit le bassin à moins de 0,3 m du sol, et le coup de la spéciale fait
tourner le bassin d'au moins 300°.

### Le saut de pose

Une boucle ne saute pas quand elle repart. L'animation est lue à
`imagesParSecondeDeLaMesure` images par seconde, de son début jusqu'avant sa
fin. Pour chaque image, on relève la rotation locale de chaque os humain, et
l'écart entre deux images est le plus grand angle dont un os a tourné. La
référence est le plus grand écart entre deux images voisines de l'animation ;
le saut est l'écart entre sa dernière image et sa première. Une boucle est
refusée :

- si son saut dépasse `margeDuSautDePose` fois sa référence : la référence
  vient de l'animation elle-même, une animation vive a droit à un saut plus
  grand ;
- si sa référence est nulle : une animation immobile ne prouve rien ;
- si la suite a moins de deux images.

La marge était de 1,5 fois la référence. La course de Brandr, une boucle de la
bibliothèque de Meshy, saute de 38,1° quand elle repart, pour une référence de
24,6° (1,55 fois) : la marge est passée à 1,6. Les boucles coupées que les tests
font voir sautent bien au-delà.

Ces chiffres vivent dans `unity/Assets/Larsen/Modeles/ReglagesDesModeles.asset`,
et un test garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| marge du saut de pose | `margeDuSautDePose` | 1,6 fois la référence |
| cadence de la mesure | `imagesParSecondeDeLaMesure` | 60 images par seconde |

Le même asset porte aussi `heros`, le nom du dossier du héros (« Les gestes d'un
héros ») : un texte, qui n'est pas dans ce tableau ; et les fondus du héros, la
vitesse maximale de l'élan et l'arme tenue, dans celui de « Le héros sur son
squelette ».

### Le héros sur son squelette

Le héros mène son squelette par ses neuf gestes : l'automate mène, l'animation
suit. Ces chiffres vivent dans
`unity/Assets/Larsen/Modeles/ReglagesDesModeles.asset`, et un test garde ce
tableau égal à l'asset. Ce sont des chiffres de départ, à revoir manette en
main.

| réglage | champ | valeur |
|---|---|---|
| fondu vers une action | `fonduVersUnGeste` | 0,04 s |
| fondu vers le repos ou la course | `fonduVersLeRepos` | 0,1 s |
| marge du saut de pose d'un fondu | `margeDuFondu` | 26,25 fois la référence |
| réduction minimale du saut d'une coupe sèche qui se voit par son fondu, du héros comme d'un ennemi, au-dessus de 1 | `reductionDuFondu` | 1,5 fois |
| vitesse maximale de l'élan d'un coup, au moins 1 | `vitesseMaximaleDeLElan` | 2,5 fois sa vitesse |
| vitesse maximale d'un geste joué d'un seul tenant (le dash, le coup reçu), au moins 1 | `vitesseMaximaleDUnGeste` | 2,5 fois sa vitesse |
| durée du coup reçu du héros, au plus `dureeMaximaleDuCoupRecu` | `dureeDuCoupRecu` | 0,3 s |
| plafond de la durée du coup reçu, du héros comme d'un ennemi | `dureeMaximaleDuCoupRecu` | 0,5 s |
| longueur de l'arme tenue, de sa poignée à sa pointe | `longueurDeLArme` | 1 m |
| plafond de la longueur de l'arme tenue | `longueurMaximaleDeLArme` | 1,3 m |
| prise de l'arme tenue, en mètres dans le repère de la main droite | `priseDeLArme` | (0 ; 0,09 ; 0) |
| angle de l'arme tenue, en degrés dans le repère de la main droite | `angleDeLArme` | (-3,15 ; -35,3 ; -5,73) |

La longueur, le plafond, la prise et l'angle disent l'arme qu'un corps tient
comme une pièce à part, posée sur l'os de sa main droite : la prise et l'angle
sont réglés sur la main de Brandr (« Les gestes d'un héros », « Sa lame ») ; le
corps d'essai tient sa lame dans son propre maillage et ne les lit pas.

- **L'automate mène, l'animation suit** (`AnimationDuHeros`). L'état du héros et
  le temps passé dedans, en secondes de jeu, donnent l'instant de l'animation.
  Rien ne lit les images ni l'horloge du système : le même état donne la même
  pose à 30, 60 et 144 images par seconde. L'arrêt sur image ne fait rien passer
  et fige le squelette. L'animation ne rend rien à l'automate.
- **Le calage.** Pour l'attaque, la spéciale et l'ultime, l'élan joue
  l'animation de son départ (le `depuis` du calage, ou 0) jusqu'au début du coup
  du calage, en la durée de l'élan ; le coup joue du début à la fin du coup, en
  la durée du coup ; la récupération joue le reste, en sa durée. Les durées sont
  celles de l'attaque figée à la pression : les genres gelés jouent `attaque` à
  leurs durées. Un coup de la suite ou le coup de dash qui joue son geste
  facultatif (« Les gestes d'un héros ») est calé sur la ligne de ce geste, de la
  même façon. Changer une durée dans `ReglagesDuHeros.asset` change la vitesse
  de l'animation, jamais l'inverse : à la première image du coup, l'animation est
  au début du coup de son calage, à une image près.
- **Le plafond de l'élan.** L'élan n'est jamais joué à plus de
  `vitesseMaximaleDeLElan` fois la vitesse de l'animation : un élan trop court
  pour son départ (une durée raccourcie au banc, l'estoc) part plus tard dans
  l'animation, au plus tard au début du coup. Un élan nul part donc du début du
  coup. Avec les durées livrées, aucun élan n'atteint le plafond : le contrôle
  des modèles refuse un calage dont un coup le dépasserait (« Les gestes d'un
  héros »). Sur Brandr, le plus vif est le coup de dash, 2,25 fois la vitesse de
  son animation (de 0,51 à 0,6 s en 0,04 s) ; ses élans partaient de 0, et il
  jouait 0,467 s d'animation en 0,06 s, près de huit fois sa vitesse.
- **Le plafond d'un geste d'un seul tenant.** Le dash et le coup reçu jouent leur
  portion (« Les gestes d'un héros » : celle du calage, ou leur clip entier) en
  leur durée de jeu, `dureeDuDash` et `dureeDuCoupRecu`, jamais à plus de
  `vitesseMaximaleDUnGeste` fois sa vitesse : le contrôle des modèles refuse un
  calage qui les jouerait plus vite, et le contrôle d'avant build aussi. Sans ce
  plafond, un clip de 1,833 s joué en 0,14 s est une saccade, pas un geste.
  **Ce qui reste hors du plafond** : il ne juge que le dash et le coup reçu. Ces
  phases de Brandr jouent encore leur clip au-delà de 2,5 fois sa vitesse,
  et le lot qui suit, « Brandr se remet à sa vitesse », les reprend :
  - la récupération du coup 1 de la suite : 0,833 s de clip en 0,18 s, 4,6 fois ;
  - celle du coup 2 et du coup de dash : 4,2 fois ; celle du coup 3 : 2,8 fois ;
  - la tenue de la garde de la parade : 0,333 s en 0,05 s, 6,7 fois ; sa
    récupération : 4,6 fois ;
  - le coup de l'ultime : 0,35 s en 0,12 s, 2,9 fois ; sa récupération : 4,7 fois ;
  - la récupération de la spéciale : 2,57 fois.
- **La lame sur la cible.** À la première image du coup de l'attaque et de la
  spéciale, celle où le coup peut toucher, la lame pointe dans la part de disque
  que le coup touche : vue du poignet, la pointe de l'arme fait au sol avec le
  regard du héros un angle d'au plus le demi-angle du coup de
  `ReglagesDuHeros.asset` (`demiAngleDuCoup`, 60°, ou celui de l'arme figée à la
  pression ; `demiAngleDeLaSpeciale`, 100°). La règle vaut pour chacun des trois
  coups de la suite et pour le coup de dash : `attaque` est jugé sur la plus
  étroite de leurs parts de disque, chaque geste facultatif sur celle du coup
  qu'il joue. La pointe
  est celle de l'arme tenue comme une pièce à part, son sommet le plus loin de la
  main ; pour un corps qui tient sa propre arme, le sommet le plus éloigné de la
  main droite parmi ceux qui sont pesés surtout sur elle, à la pose de liaison.
  L'ultime touche tout autour du héros : la règle y est sans objet, et le
  contrôle des modèles le dit. Pour les trois coups, au début du coup, la pointe
  de l'arme est devant le corps : au-delà du plan qui passe par le bassin, du côté
  de l'avant du modèle (« Les gestes d'un ennemi » donne la même règle à
  l'annonce). Sur Brandr, la lame est à 22° à droite du regard au début du coup
  de l'attaque, et à 57° à gauche au début du coup de la spéciale ; l'élan part
  de la lame armée derrière lui, et le coup balaie de droite à gauche. L'ultime
  lève le bras pendant l'élan ; au début du coup, la lame est devant lui.
- **Les autres gestes.**
  - Libre, le héros court si le stick pousse et qu'il a parcouru une distance à
    cette image : la course avance son cycle de la distance parcourue, sur les
    mètres par cycle du calage. Stick lâché, ou bloqué, il passe au repos, qui
    boucle en secondes de jeu.
  - Le dash joue sa portion en `dureeDuDash`.
  - La parade lève sa garde à la vitesse de l'animation, en la durée de la parade
    au plus, joue la portion de garde du calage jusqu'à la fin du blocage, puis
    la relâche en la durée de sa récupération.
  - Le coup reçu se superpose au geste en cours pendant `dureeDuCoupRecu` (0,3 s),
    sans changer ce geste : il joue sa portion sur cette durée, et son poids
    monte et redescend en `fonduVersLeRepos`, jusqu'à 0 à la fin de la durée. Une
    montée plus courte (`fonduVersUnGeste`) laissait passer à pleine force une
    secousse que son clip porte en son début. Un coup reçu pendant un autre
    repart du poids où l'autre en était. Il s'efface devant le dash : son poids
    est réduit de la part du dash dans les places, car mêlée à la roulade,
    presque à l'opposé, sa pose faisait tourner un os de 115° en une image.
    Touché en pleine roulade, Brandr finit sa roulade puis accuse le coup en se
    relevant. Les deux durées de coup reçu, celle du héros et celle d'un ennemi,
    ont un plafond commun, `dureeMaximaleDuCoupRecu` (0,5 s). Rien de cela ne
    touche l'automate : le fondu ne retarde aucune action.
  - La chute joue une fois et tient sa dernière pose jusqu'à la relance, qui
    rend le repos sans fondu.
- **Les fondus.** Passer d'un geste à un autre (un autre geste, ou un nouveau
  coup) est un fondu qui commence à l'image de la pression : les places en cours
  se figent à leur instant, et le nouveau geste monte de 0 à 1 en
  `fonduVersUnGeste` vers une action (l'attaque, la spéciale, l'ultime, le dash,
  la parade, la chute), en `fonduVersLeRepos` vers le repos ou la course. L'âge
  du fondu compte dès l'image de la pression. Un fondu enchaîné sur un autre
  garde ses places figées, quatre au plus en tout. Le fondu ne retarde rien :
  l'automate a déjà changé d'état, et les fenêtres de coup ne bougent pas. Le
  dash et la parade coupent donc n'importe quelle animation à l'image où ils
  sont pressés.
- **Le lecteur** (`LecteurDuSquelette`, le même pour les ennemis) lit chaque
  place seule, à son instant : la
  rotation locale de chaque os humain et la place du bassin. Il les mêle à leurs
  poids, os par os, chaque rotation ramenée du côté de celle de la place la plus
  ancienne, et le bassin en moyenne. Le mélangeur d'Unity, qui mêle sans ramener
  du même côté, faisait partir le corps de travers dans les fondus de la
  spéciale, qui fait un tour entier sur elle-même. Son graphe est en mise à jour
  manuelle : il ne lit aucune horloge.
- **Sans saut de pose.** Pendant un passage, aucun os ne tourne en une image de
  plus que `margeDuFondu` fois la référence. La référence est le plus grand
  écart entre deux images voisines des deux animations, lu à
  `imagesParSecondeDeLaMesure`. La marge est réglée sur le corps de Brandr : avec
  les fondus livrés, le pire passage est « Libre → Parade », à 26,247 fois la
  référence (28° en une image, sur une référence de 1,07°) ; la marge est
  26,25. Le repos et la parade de Brandr sont presque immobiles (leur plus grand
  écart d'une image à l'autre est de 0,48° et 1,07°) : le fondu de 0,04 s entre
  ces deux poses éloignées tourne un os de 28° en une image, quand la même coupe,
  sèche, le tourne de 66°. La marge sur le corps d'essai était de 1,5 (son pire
  passage fondu, 1,46 fois).
- **Le fondu sépare la coupe sèche, passage par passage.** Une marge unique ne le
  prouve pas : 46 coupes sèches de Brandr font moins d'une fois la référence, et
  une marge vaut au moins 1. Chaque passage est joué avec les fondus livrés puis
  avec des fondus de 0 s, lu sur les mêmes images. Sur chaque passage où la coupe
  sèche se voit (son saut au-delà d'une fois la référence), le fondu réduit son
  saut d'au moins `reductionDuFondu` (1,5 fois). Les autres passages sont
  coïncidants et ne sont pas jugés : la coupe y reste sous la référence, ou le
  fondu n'y change aucune pose. Le rouge d'abord : la coupe sèche, jugée contre
  elle-même, fait refuser chaque passage jugé. Brandr a 129 passages jugés sur
  190, ce qui compte les passages du coup reçu (au milieu de chaque état, au
  repos, en course).
- **Le corps.** Le héros porte le dossier que nomme `heros`. L'éditeur en remplit
  `unity/Assets/Larsen/Modeles/CorpsDuHeros.asset` (`CorpsDuHerosAuBuild`) : le
  nom du dossier, son corps, l'animation de chacun des neuf gestes et de chaque
  geste facultatif sans faute, et son calage, chacun de son fichier, et l'arme
  tenue quand le corps ne tient rien dans sa main droite (aujourd'hui
  `LameDEssai.prefab`). Un geste facultatif fautif est écarté et dit au journal,
  sans faire échouer le build. L'asset ne s'écrit pas à la main ; il se remplit avant
  chaque build, après chaque import sous `Modeles/`, et par la commande :

  ```powershell
  & $unity -batchmode -projectPath unity -executeMethod Larsen.CorpsDuHerosAuBuild.Commande -logFile $journal
  ```

  qui sort 0 si le corps est sans faute, 1 sinon. Un corps sans nom, sans corps
  à squelette humanoïde, privé d'un geste ou de son calage, ou dont le calage est
  faux (« Les gestes d'un héros »), fait échouer le build. Changer `heros`
  change donc le corps du build, sans code.

  Le héros de la scène du build (`GestesDuHeros`) porte cet asset et les réglages
  des modèles. Au premier passage, le corps s'instancie sous la racine, sans
  collision, ramené à la hauteur du `CharacterController` (mesurée sur sa pose de
  liaison), le bas de son corps aux pieds du corps qui touche. La silhouette de
  la capsule et sa visière se cachent ; l'éclat d'impact reste dehors. Les bornes
  de ses rendus suivent la pose. Il remplace la capsule et le modèle du Studio
  (`heros-guerrier`, sans os), qui sortent du build : le Studio n'habille plus un
  héros qui mène un squelette. De `Modeles/`, le build emporte ce dossier, ceux
  des ennemis (« Les ennemis sur leur squelette »), la pièce que le héros tient
  (la lame d'essai, son maillage et sa matière) et les assets qui les nomment ;
  jamais le témoin, ni le corps d'essai. Un corps fautif est dit
  au journal, et le héros garde alors son habit et ses poses (« Les corps »).
- **Ce qui ne change pas.** La racine ne se déplace jamais par l'animation : le
  `CharacterController`, les portées et les zones restent ceux de l'automate. Les
  durées, les fenêtres de coup, le tableau des cinq actions et les lignes
  d'impact ne changent pas. L'éclair blanc du coup reçu se peint sur le corps,
  comme sur les autres corps ; l'éclat d'impact et les effets au sol sont les
  mêmes. Le combat est le même avec et sans le squelette. Aucune animation ne
  prend la couleur du danger (la matière de Brandr, sa texture comprise, et
  l'acier clair de sa lame) ni ne couvre une zone.

**Ses preuves.** Dans les tests EditMode `Larsen.Tests`, joués par le passage du
PC :

- `AnimationDuHerosTests` : à la première image du coup de l'attaque, de la
  spéciale et de l'ultime, à 30, 60 et 144 images par seconde, l'animation est au
  début du coup de son calage, à une image près ; un relevé en retard est vu, un
  relevé vide échoue. L'élan part de son départ, ou plus tard quand il irait
  au-delà de son plafond, jamais avant 0 ni après le début du coup. À la
  première image du coup de l'attaque et de la spéciale, aux trois cadences,
  sur le héros monté comme dans l'arène, la lame pointe dans
  la part de disque du coup ; rejoué sur l'animation d'avant la retouche (la lame
  à 165° et 134° du regard), le test échoue ; une lame derrière, ou dressée, est
  vue, un relevé vide échoue, et pour l'ultime la règle se dit sans objet. Une
  durée doublée sur une copie des réglages double la
  durée jouée, et les fenêtres de coup restent celles des réglages. Le héros
  parcourt un sixième de seconde au repos, puis le premier coup de la suite, le
  deuxième, le coup de dash (le dash, coupé par l'attaque à l'image même où il
  part), puis la course ; à chaque sixième de seconde, la pose est relevée
  hors de tout fondu et elle est la même à 30, 60 et 144 images par seconde. Sur
  des héros montés comme dans l'arène, avec le corps livré : pour chaque action
  que le tableau des cinq actions permet depuis chaque état, et pour le dash et
  la parade au milieu de l'élan puis du coup des trois coups, la pose de l'image
  de la pression a quitté l'animation coupée et s'est rapprochée du nouveau
  geste ; ces départs se prouvent aux trois cadences, aucun n'est sauté ; quand
  aucune image de la cadence ne tombe dans l'état hors du fondu (l'élan du
  premier coup, plus court que le fondu vers un geste plus une image à 30 images
  par seconde), les héros y sont menés à pas fin, et l'image de la pression garde
  la durée d'une image de la cadence ; un lecteur qui finit l'animation coupée,
  ou qui fige, est vu sur un départ pressé depuis le coup à 60 images par seconde
  et depuis l'élan du premier coup à 30. Sur le corps d'essai, à la première image
  du deuxième coup, du troisième et du coup de dash, aux trois cadences,
  l'animation joue `attaque-2`, `attaque-3` et `coup-de-dash`, au début du coup de
  leur calage à une image près ; un relevé qui dit `attaque` pour ces coups est vu,
  un relevé vide échoue. Sur Brandr, les quatre coups jouent `attaque`, à chaque
  image de leur élan, de leur coup et de leur récupération, à l'instant que donne
  le calage de `attaque`. L'arrêt sur image fige le squelette ;
  la chute tient jusqu'à la relance, où le héros est debout ; le coup reçu ne
  change ni l'état ni le geste ; la racine et le `CharacterController` ne bougent
  jamais ; le corps est ramené à la hauteur du `CharacterController`, aux pieds.
- `EnchainementsTests` : chaque passage que le tableau des cinq actions permet,
  le repos et la course l'un vers l'autre, chaque état vers la chute, coupés au
  début, au milieu et à la fin de l'état, et la fin naturelle de chaque geste :
  le plus grand tour d'un os en une image tient sous la marge du fondu. Une liste
  vide échoue. `UnPassageSecEstVu` joue chaque passage avec les fondus livrés puis
  avec des fondus de 0 seconde, sur les mêmes images : chaque passage où la coupe
  sèche se voit (au-delà d'une fois la référence) voit son saut réduit d'au moins
  `reductionDuFondu` par le fondu ; les passages coïncidants sont écrits et ne
  sont pas jugés ; jugée contre elle-même, la coupe sèche fait refuser chaque
  passage jugé, chacun nommé (`PassagesJuges`, `FautesDeLaReduction`) ; une
  réduction qui ne juge aucun passage échoue. Sur le corps d'essai, le passage
  vers chacun des trois gestes facultatifs, et depuis chacun le dash et la parade,
  au milieu de l'élan puis du coup, tiennent sous la marge livrée (le pire, 1,08
  fois sa référence). Ses animations sont si vives (une image de `attaque-3`
  tourne un os de 173°) qu'une coupe sèche n'y dépasse pas une image de
  l'animation : avec des fondus de 0 seconde, le contrôle juge ces passages à la
  marge de leur pire passage fondu, et en refuse, chacun nommé (3 sur 15, jusqu'à
  1,31 fois).
- `GestesSansEffetTests` : le même combat joué sans gestes et avec le héros à
  squelette (et, dans la salle, les ennemis à squelette), dans une salle du jeu (sans arme et avec les deux armes à genre du
  fichier à genres) et contre le boss, rend les mêmes positions, les mêmes vies,
  les mêmes coups portés et reçus et le même récit ; le squelette a tourné et son
  lecteur a joué plusieurs gestes.
- `LeHerosObeitTests` et `CinqActionsTests` se jouent aussi sur le héros à
  squelette : aucune règle de l'automate ne change.
- `ModelesTests` : de `Modeles/`, le build emporte le dossier nommé par
  `heros` et les trois dossiers nommés par `ennemis`, entiers, et les trois
  assets qui les nomment ; un héros ou un ennemi nommé sans un de ses gestes, ou
  le témoin dans le build, est vu. Pour les ennemis, ce qu'il prouve de neuf est
  dans « Les gestes d'un ennemi » et « Les ennemis sur leur squelette ». Brandr
  est accepté comme héros ; le build emporte `brandr` et la lame d'essai, et rien
  de `heros-essai/` ; le calage de Brandr privé de ses `depuis` est refusé, le
  coup de dash nommé ; le coup de son attaque calé au départ de son élan, la lame
  encore armée, est vu. Les gestes facultatifs : le corps d'essai porte les trois,
  sans faute, et son corps composé les joue ; Brandr n'en porte aucun ; un dossier
  sans eux est accepté ; une copie du corps d'essai dont `attaque-3` a un élan
  au-delà du plafond, ou une lame hors de la part de disque, est refusée, chaque
  faute nommant `attaque-3`, et le corps que le build en compose l'écarte, le dit,
  reste sans faute, et joue `attaque`, `attaque-2`, `attaque` aux trois coups ; une
  copie de Brandr à laquelle on ajoute `attaque-2` reçoit sa ligne de calage, les
  neuf lignes d'avant identiques, et l'intégration rejouée ne réécrit rien.
- `SilhouettesTests` : aucune matière de Brandr ni de sa lame n'est de la famille
  du danger, ni par son ton, ni par le ton moyen que sa texture peint ; une
  matière au ton du danger est vue. Les matières des ennemis ne sont pas celles
  du héros livré et ne peignent pas leur ton (« Les gestes d'un ennemi »).
- `CorpsDuHerosAuBuild.Commande` sort 1 sans la lame en main (« le corps ne tient
  aucune arme dans sa main droite, et aucune pièce ne lui est posée »), 0 avec.

La capture `-larsenScenario heros-anime`, regardée à l'œil : la course ; Brandr
au repos, la lame dans la main droite, de près et de trois quarts (la première
photo : la capture échoue si la main ne tient rien) ; la lame
sur le mannequin au milieu du coup (sa première image se photographie dans le
groupe « ennemis-essai », « f-lame-au-coup ») ; la spéciale ; l'ultime ; le dash qui coupe une
attaque ; la garde devant un coup annoncé, la zone du danger restant ce qui se
voit le mieux ; le coup reçu, éclairé en blanc ; la chute ; Brandr relevé au
milieu de quatre pillards en attente, sur leur vrai corps, caméra du jeu reculée
(on dit si on le distingue d'un coup d'œil) ; puis, le héros portant le corps
d'essai le temps de quatre photos, face au mannequin et de trois quarts, la
première image du coup 1, du coup 2, du coup 3 et du coup de dash : quatre poses
qui se distinguent à l'œil (chaque photo échoue si le lecteur ne joue pas
`attaque`, `attaque-2`, `attaque-3` ou `coup-de-dash`). Tout autre scénario du
groupe rend d'abord au héros son corps livré. La mesure de la
cadence (« La cadence des modèles ») se joue avec le héros mené par son lecteur
parmi les corps.

**Ce que le propriétaire essaie manette en main**, cinq minutes dans le build
figé, sans geste à connaître : courir en cercle et s'arrêter net ; enchaîner les
coups puis dasher au milieu de chacun ; parer en plein élan ; frapper le
mannequin jusqu'à ne plus y penser ; entrer dans le cercle et nettoyer la
première salle. Il dit quelle animation traîne, saute, ou ment sur l'instant du
coup : chaque calage (`calage.txt`) et chaque fondu se retouche en mode direct
dans la journée. À regarder d'abord : frapper le mannequin et dire si la lame
ment encore sur l'instant du coup ; elle doit le traverser à l'image où le coup
claque (« La lame sur la cible »). Une fois les gestes facultatifs de Brandr
livrés : presser l'attaque trois fois devant le mannequin (la lame part de droite
à gauche, revient de gauche à droite, puis s'abat), puis dasher et frapper (il se
fend) ; dire quel geste traîne, saute ou ment sur l'instant du coup, et si le
dash ou la parade coupent chacun d'eux tout de suite.

**À revoir à la démo** : les trois clips de la table (`Left_Slash`,
`Charged_Axe_Chop`, `Thrust_Slash`) ont été choisis sur les aperçus de Meshy, et
aucun n'est un geste à l'épée sur place ; le calage mesuré d'un geste facultatif
prend la première image où la lame entre dans la part de disque, et le `depuis`
la pose la plus armée sous le plafond ; une ligne de calage d'un geste facultatif
sans son animation n'est pas lue ; sur le corps d'essai, le test des passages secs
des gestes facultatifs juge à la marge du pire passage fondu, pas à la marge livrée.

### Les ennemis sur leur squelette

Le pillard (`contact`) mène le pillard de Meshy (`Modeles/pillard`), l'archer
(`tireur`) et le porte-bouclier (`lourd`) leur corps d'essai, par leurs sept
gestes (« Les gestes d'un ennemi ») : l'automate mène, l'animation suit, comme
pour le héros. Le pillard d'essai reste dans `Modeles/`, mais les réglages ne le
nomment plus : le build ne l'emporte pas. Le rôdeur et le mortier,
qui n'ont pas de dossier nommé, gardent leur habit et leurs poses (« Les
corps »). Les fondus des ennemis vivent dans
`unity/Assets/Larsen/Modeles/ReglagesDesModeles.asset`, et un test garde ce
tableau égal à l'asset. Ce sont des chiffres de départ, à revoir manette en
main.

| réglage | champ | valeur |
|---|---|---|
| fondu d'un ennemi vers un geste | `fonduDUnEnnemiVersUnGeste` | 0,1 s |
| fondu d'un ennemi vers une boucle | `fonduDUnEnnemiVersUneBoucle` | 0,25 s |
| marge du saut de pose d'un fondu d'ennemi | `margeDuFonduDUnEnnemi` | 1,61 fois la référence |
| vitesse maximale de la montée de l'annonce, au moins 1 | `vitesseMaximaleDeLAnnonce` | 2,5 fois sa vitesse |
| durée du coup reçu d'un ennemi, au plus `dureeMaximaleDuCoupRecu` | `dureeDuCoupRecuDUnEnnemi` | 0,3 s |
| plafond de la part d'éclaircissement d'un corps, au-dessus de 0 et au plus 1 | `partMaximaleDEclaircissement` | 0,6 |

- **Le corps éclairci.** Chaque type reçoit, dans sa ligne de `ennemis`, un
  éclaircissement de son corps : une part (`partDEclaircissement`), de 0 à
  `partMaximaleDEclaircissement`, et un ton froid (`tonDEclaircissement`), un os
  pâle ou un gris bleuté, vers lequel le ton de son corps est tiré dans cette part
  (« Le rendu à contours »). Le corps posé le reçoit par un bloc de propriétés
  sur chacun de ses rendus (`EclaircissementDuCorps`), sans dupliquer sa matière ;
  la pièce qu'il tient garde son ton. L'éclair du coup reçu se peint par-dessus,
  et l'éclaircissement reste quand l'éclair s'éteint. Une part négative ou
  au-dessus du plafond est une faute des réglages, et un ton de la famille du
  danger (jugé contre `Rendu/Danger.mat`, comme l'image : « La lisibilité du
  danger ») une faute du contrôle des modèles : chacune fait sortir le contrôle
  en 1 et échouer le build. Une part de 0 laisse le corps tel qu'il est livré.
  Un test garde ce tableau égal à l'asset, ligne par ligne :

  | type | corps | part de l'éclaircissement | ton de l'éclaircissement |
  |---|---|---|---|
  | `contact` | le pillard | 0,4 | (0,86 ; 0,84 ; 0,78) |
  | `tireur` | l'archer | 0 | (0,7 ; 0,75 ; 0,82) |
  | `lourd` | le porte-bouclier | 0 | (0,7 ; 0,75 ; 0,82) |

- **L'automate mène, l'animation suit** (`AnimationDeLEnnemi`). L'état de
  l'automate, l'horloge du morceau et la distance que son corps a parcourue
  donnent le geste et l'instant de son animation. Le temps se lit sur
  l'horloge audio : des images qui passent sans que l'horloge bouge ne changent
  pas la pose, sauf la marche, qui suit la distance, et le changement d'état,
  que l'automate décide en secondes de jeu. Le même état donne la même pose à
  30, 60 et 144 images par seconde. L'animation ne rend rien à l'automate.
- **Le geste de chaque état.** En attente, `repos`, qui boucle ; en approche,
  `marche`, qui avance son cycle de la distance parcourue sur les mètres par
  cycle du calage, sauf quand un coup le repousse ; en annonce et en
  récupération, `annonce` ; étourdi, `etourdi`, qui boucle depuis le début de
  l'étourdissement ; à terre après un coup fort, `projection`, joué jusqu'à
  l'instant où il se relève, debout à la fin ; tombé, `chute`, joué une fois,
  qui tient sa dernière pose.
- **L'annonce se lit sur l'attaque.** L'animation reste à son départ (le
  `depuis` de son calage, ou son début sans lui) jusqu'au temps du début de
  l'annonce, puis va de ce départ à son repère de coup (le seul instant de son
  calage), en ligne droite, jusqu'à l'échantillon du départ du coup : la
  frappe, ou, pour l'archer, le départ du tir, `avanceDuDepart` plus tôt. À la
  première image qui a joué cet échantillon, l'animation est à son repère, à
  une image près : l'arme touche, ou la flèche part, quand la zone est pleine.
  Après le départ, le reste de l'animation se joue en `tempsDeDetente` temps du
  morceau, puis tient sa dernière pose jusqu'à la fin de la récupération. Le
  repère du pillard et du porte-bouclier est à la fin de leur annonce : ils
  n'ont rien à jouer après la frappe. Celui de l'archer est à 0,75 s : le reste
  (la main qui part au carquois) se joue depuis le départ du tir.
- **La montée de l'annonce a un plafond.** De son départ à son repère, pendant
  sa durée (`tempsDAnnonce` temps avant la frappe, moins `avanceDuDepart` d'un
  temps pour un tir, au tempo le plus rapide des morceaux où l'ennemi se bat),
  elle ne joue jamais l'animation à plus de `vitesseMaximaleDeLAnnonce` fois sa
  vitesse. Une annonce trop courte pour son animation part plus tard, d'une
  pose où l'arme est déjà levée : la mesure du calage écrit ce `depuis` sur la
  ligne de l'annonce, l'image où la pointe de l'arme est la plus haute parmi
  celles d'où la montée tient sous le plafond. Le contrôle des modèles juge
  l'annonce de chaque dossier d'ennemi pour chaque type qui le porte, avec le
  catalogue des ennemis livré ; un dossier que les réglages ne nomment pas (le
  pillard d'essai) se juge pour le type qu'on lui donne. Le pillard de Meshy
  (`Modeles/pillard`, que le type contact nomme) monte de 1,184 s (l'arme au plus haut) à son coup (1,517 s) en un
  temps à 120, 0,5 s, à 0,67 fois sa vitesse ; sans son `depuis`, il jouerait
  1,517 s en 0,5 s, à 3,03 fois sa vitesse, et il est refusé.
- **La marche joue à la vitesse du corps.** La marche avance son cycle de la
  distance parcourue : à la vitesse d'approche de son type (`vitesseDApproche`,
  « Les ennemis »), elle joue son animation à la vitesse d'approche fois sa
  durée sur ses mètres par cycle, et jamais à plus de `vitesseMaximaleDeLElan`
  fois sa vitesse. Le contrôle des modèles la juge pour chaque type qui porte le
  dossier, comme l'annonce ; une marche sans cycle au calage est refusée. Sur
  les corps livrés : le pillard de Meshy à 5,5 m/s joue sa marche à 0,74 fois sa
  vitesse, l'archer à 2,5 m/s et le porte-bouclier à 1,8 m/s à 1 fois. La
  marche lente que Meshy a livrée au pillard (2,033 m en 5,5 s) jouerait à
  5,5 m/s à 14,88 fois sa vitesse : elle est refusée. Sa marche est donc une
  course sur place, la course 658 que Meshy a rendue pour Brandr (qui la joue à
  1,12 fois la sienne à 7,5 m/s), reportée sur le corps du pillard par son
  avatar : 3,98 m par cycle sur ce corps, en 0,53 s, elle joue à 5,5 m/s à
  0,74 fois sa vitesse.
- **L'arme qu'un ennemi tient comme une pièce à part.** Un corps livré sans
  arme dans sa main droite (le pillard de Meshy, un seul maillage) reçoit la
  pièce que les réglages des modèles nomment pour son type (`ennemis` : `arme`,
  la clé du catalogue du Studio), posée sur l'os de sa main droite comme celle
  du héros (`ArmeTenue`) : sans collision, elle ne change aucune portée, et suit
  chaque pose. Tant que le Studio n'a pas livré la pièce de cette clé, c'est la
  lame d'essai. Un corps qui tient déjà son arme (les corps d'essai) n'en reçoit
  pas, et un type qui ne nomme pas d'arme non plus. Le contrôle des modèles et
  la mesure du calage jugent l'ennemi avec la pièce en main : au repère de son
  coup, c'est la pointe de la lame qui doit être devant le corps, et le « depuis »
  de l'annonce se lit sur elle. Le type contact nomme `arme:lame-du-pillard`,
  longue de 0,6 m (`longueurDeLArme`), sa poignée à 0,09 m de la main le long
  des doigts (`priseDeLArme`), tournée de -90° autour de l'axe x de l'os
  (`angleDeLArme`). La lame du pillard, liée à son poing, prolonge l'axe de ses doigts : levée
  au-dessus de sa tête pendant la montée de l'annonce, elle pointe sur le héros
  à l'image où le disque est plein. Tenue, sa pointe est à 0,69 m de la main
  (la main nue s'arrête à 0,25 m). Le « depuis » de l'annonce, remesuré sur
  elle, reste à 1,184 s.
- **La chute tient dans le temps à terre, ou s'éclate avant sa fin.** Le
  catalogue livré dit si un type éclate en tombant (`eclateEnTombant`, « Les
  ennemis »). La chute se joue toujours à sa vitesse, sans être accélérée.
  - Un type dont le corps reste à terre (l'archer, le porte-bouclier) y reste
    jusqu'au dernier temps atteint à l'image du coup plus `tempsDuCorpsATerre` :
    au moins `tempsDuCorpsATerre - 1` temps. La chute y tient en entier au tempo
    le plus rapide des morceaux où ces ennemis se battent (120, celui du premier
    lieu) : 3 temps, dont le corps reste ainsi entre 1 et 1,5 s. Avec 2 temps, le
    corps disparaissait en pleine chute.
  - Un type qui éclate en tombant (le pillard) disparaît à son éclatement, à la
    fin de sa glissade, ou de l'arrêt du coup quand rien ne le déplace : son
    `tempsDuCorpsATerre` ne compte pas pour lui, et son corps ne tient jamais sa
    dernière pose. L'éclatement vient au plus tard `arretSurImageMaximal` (0,12 s,
    l'arrêt de l'ultime) plus `dureeDuCoupFort` (0,25 s) après le début de la
    chute, à une image près, soit 0,37 s. La chute du pillard de Meshy
    (`pillard@chute.fbx`) dure 2,967 s : elle n'est jamais coupée, et le pillard
    éclate bien avant sa fin.
- **Le coup reçu** (des points de vie qui baissent sans qu'il tombe) est une
  couche par-dessus le geste en cours. Il dure `dureeDuCoupRecuDUnEnnemi` (0,3 s du
  morceau), sur l'horloge audio, et joue sa portion (« Les gestes d'un ennemi »)
  sur cette durée : son poids monte en `fonduDUnEnnemiVersUnGeste` et redescend
  en `fonduDUnEnnemiVersUneBoucle`, jusqu'à 0 à sa fin. Pendant l'annonce, il
  finit au plus tard au départ du coup : à cet échantillon (le disque vert plein),
  son poids est 0 et la pose est celle de l'annonce, l'arme à son repère de coup,
  si bien que l'attaque se lit sur le corps. La durée du coup reçu d'un ennemi et
  celle du héros ont un plafond commun, `dureeMaximaleDuCoupRecu` (0,5 s). Il ne
  change ni l'état ni le geste, et le fondu ne retarde aucune action.
- **Les fondus.** Un nouveau geste (un autre geste, ou une nouvelle attaque)
  fige les places en cours à leur instant, et le nouveau monte de 0 à 1 en
  `fonduDUnEnnemiVersUneBoucle` vers une boucle (le repos, la marche,
  l'étourdi), en `fonduDUnEnnemiVersUnGeste` vers l'annonce, la projection ou
  la chute. Le fondu commence à l'image du changement d'état ; il ne retarde
  rien : l'automate a déjà changé d'état, et la zone du danger ne bouge pas. Le
  lecteur est celui du héros (`LecteurDuSquelette`). La relance d'un ennemi rend
  le geste de l'état sans fondu.
- **Sans saut de pose.** Comme pour le héros (« Le héros sur son squelette »),
  aucun os ne tourne en une image de plus que `margeDuFonduDUnEnnemi` fois la
  référence pendant un passage. Les ennemis ont leur propre marge, celle que le
  héros avait sur son corps d'essai : réglée sur Brandr, la marge du héros ne
  sépare plus un fondu d'une coupe sèche chez les ennemis. Les fondus des ennemis sont plus longs que ceux du héros :
  la marche et l'étourdi du corps d'essai bougent peu d'une image à l'autre, et
  leur référence est petite. Avec les fondus du héros, quitter la marche vers
  l'étourdi faisait 4,5 fois la référence sur le pillard d'essai, 9 fois sur le
  porte-bouclier ; la plus courte durée qui tient tous les passages est de
  0,13 s vers une boucle sur le pillard d'essai, de 0,25 s sur le porte-bouclier, et de
  0,1 s vers un geste (la projection, depuis la fin de la marche). Un ennemi
  frappé est un ennemi qui vacille, pas un coup du joueur : un fondu plus lent
  n'y retarde aucune action. La marge était de 1,5 fois la référence. Le
  pillard de Meshy, joué sur le type contact avec sa course, tient chaque
  passage depuis sa course ; le pire est la projection prise à la fin d'une
  annonce, d'une récupération ou d'un étourdi, qui fait tourner un os de 41,6°
  en une image pour une référence de 25,88° (1,608 fois) : la marge
  `margeDuFonduDUnEnnemi` est 1,61 (le pire fondu du pillard : 1,608), la plus
  serrée qui tient ces passages. Sur le
  pillard de Meshy, le fondu sépare la coupe sèche passage par passage, comme pour
  le héros : chaque passage est joué avec les fondus livrés puis avec des fondus
  de 0 s, lu sur les mêmes images ; sur chaque passage où la coupe sèche se voit
  (au-delà d'une fois la référence), le fondu réduit son saut d'au moins
  `reductionDuFondu` (1,5 fois) ; les autres passages sont coïncidants et ne sont
  pas jugés. Le pillard a 46 passages jugés sur 47, ceux du coup reçu compris
  (en approche, en annonce, en récupération, étourdi). Le rouge : la coupe sèche,
  jugée contre elle-même, fait refuser chaque passage jugé. Une marge unique ne le
  prouverait pas : une marge vaut au moins 1. L'archer et le porte-bouclier
  d'essai, absents de la première salle, gardent la preuve d'avant : avec des
  fondus de 0 seconde, des passages secs sont refusés.
- **Le corps.** L'éditeur remplit `unity/Assets/Larsen/Modeles/CorpsDesEnnemis.asset`
  (`CorpsDesEnnemisAuBuild`) : pour chaque type que `ennemis` nomme, le nom du
  dossier, son corps, l'animation de chacun des sept gestes, son calage et, pour
  un corps qui ne tient rien, la pièce que ses réglages nomment (le contact : le
  pillard de Meshy). Le build emporte ces dossiers entiers, jamais le
  pillard d'essai, que les réglages ne nomment plus. L'asset
  ne s'écrit pas à la main ; il se remplit avant chaque build, après chaque
  import sous `Modeles/`, et par la commande :

  ```powershell
  & $unity -batchmode -projectPath unity -executeMethod Larsen.CorpsDesEnnemisAuBuild.Commande -logFile $journal
  ```

  qui sort 0 si les corps sont sans faute, 1 sinon. Un type que les réglages ne
  nomment pas, un corps sans squelette humanoïde, privé d'un geste ou de son
  calage, ou dont le calage est faux, fait échouer le build, chaque faute
  précédée de son type. Changer un dossier dans `ennemis` change donc le corps
  du build, sans code.

  Le catalogue des ennemis porte cet asset et les réglages des modèles, et les
  donne aux gestes de chaque ennemi qu'il fabrique (`GestesDeLEnnemi`). Au
  premier passage, le corps s'instancie sous la racine, sans collision, ramené
  à la hauteur du `CharacterController`, les pieds au bas du corps qui touche ;
  les formes simples se cachent. Le Studio ne l'habille plus : les modèles du
  Studio des trois types sont sortis du build. Un corps fautif est dit au
  journal, une fois, et l'ennemi garde alors son habit et ses poses.
- **Ce qui ne change pas.** La racine ne se déplace jamais par l'animation : le
  `CharacterController`, les portées, la zone du danger et ses temps restent ceux
  de l'automate. L'éclair blanc du coup reçu se peint sur le corps. Le combat est
  le même avec et sans les squelettes. Aucune matière d'un corps n'a la couleur
  du danger, et aucun corps ne couvre une zone : la zone reste ce qui se voit le
  mieux.

**Ses preuves.** Dans les tests EditMode `Larsen.Tests` :

- `GestesDesEnnemisTests`, pour chacun des trois types, sur l'ennemi monté par
  le catalogue livré, à 30, 60 et 144 images par seconde : à la première image
  qui a joué l'échantillon du départ du coup, l'animation de l'annonce est à son
  repère, à une image près ; un lecteur qui a une image de retard est vu ;
  l'ennemi qui n'attaque pas donne un relevé vide, qui échoue. Une image où
  l'horloge ne bouge pas, hors de la marche et d'un changement d'état, ne change
  ni le geste ni la pose. Étourdi, il joue `etourdi`. Les types qui ont un corps
  à squelette sont des types du catalogue. La chute de chaque type qui reste à
  terre tient dans son temps à terre au tempo le plus rapide des deux lieux ; avec
  un temps de moins, chaque chute serait coupée, et c'est vu. Celle d'un type qui
  éclate en tombant (le pillard) dure plus que l'instant où il éclate au plus tard
  (`arretSurImageMaximal` plus `dureeDuCoupFort`) : il ne tient jamais sa dernière
  pose, et une chute plus courte est vue.
- `EnchainementsDesEnnemisTests`, pour chacun des trois types : chaque état
  d'où l'automate peut partir (l'approche vers l'annonce ; l'approche,
  l'annonce et la récupération vers l'étourdi, la projection et la chute ;
  l'étourdi vers la projection et la chute ; à terre vers la chute), coupé au
  début, au milieu et à la fin, et la fin naturelle de l'annonce, de la
  récupération, de l'étourdi et de la projection : le plus grand tour d'un os en
  une image tient sous la marge du fondu. Une liste de passages vide échoue. Le
  contact joue ses passages sur le pillard de Meshy, son corps livré, avec un coup
  reçu dans chaque état debout : `UnPassageSecEstVu` y joue chaque passage
  avec les fondus livrés puis avec des fondus de 0 seconde, sur les mêmes images,
  et juge la réduction du saut de chaque passage où la coupe sèche se voit (les
  autres sont écrits comme coïncidants), le rouge d'abord : la coupe sèche, jugée
  contre elle-même, fait refuser chaque passage jugé, chacun nommé. L'archer et le
  porte-bouclier d'essai gardent la preuve d'avant : avec des fondus de 0 seconde,
  des passages sont refusés, chacun nommé.
- `GestesSansEffetTests` : le même combat dans une salle du jeu, joué sans
  gestes puis avec le héros et les ennemis à squelette, rend les mêmes
  positions, les mêmes vies, les mêmes coups et le même récit ; les squelettes
  des ennemis ont tourné et ont joué plusieurs gestes.
- `ModelesTests` : `CorpsDesEnnemis.asset` suit les dossiers nommés, et le
  remplir de nouveau ne change rien ; le build emporte les trois dossiers
  entiers (le pillard de Meshy, l'archer et le porte-bouclier d'essai), et rien du
  pillard d'essai.
- `CadenceDesModelesTests` : les types qui ont un corps à squelette sont ceux du
  catalogue livré, les gestes des ennemis de la mesure de la cadence se jugent
  comme ceux du héros, et ses ennemis sont ceux que fait entrer la salle dont le
  décor est posé.
- L'éclaircissement : `AnimationDuModeleTests` garde son tableau égal à l'asset,
  ligne par ligne, et voit une part négative, une part au-dessus du plafond, un
  plafond hors de ]0 ; 1] et un ton de la famille du danger ; `GestesDesEnnemisTests`
  voit chaque corps posé recevoir la part et le ton de son type, sur ses rendus et
  jamais sur la lame, et l'éclair le laisser en place ; `ModelesTests` voit les
  fautes des corps des ennemis, donc le build, échouer sur un ton du danger ou une
  part au-delà du plafond ; `CouleurDuDangerTests` lit chaque ton dans le parcours
  de l'écran ; `RenduAContoursTests` juge le mélange sur une photo.

La capture `-larsenScenario ennemis-animes`, regardée à l'œil : le pillard,
l'archer et le porte-bouclier à la fin de leur annonce, l'arme armée juste avant
le coup, leur zone presque pleine (l'archer, la corde tendue, juste avant son
départ) ; l'archer dont le tir vient de
partir, la main au carquois ; le porte-bouclier dont la hache est tombée ; le
pillard projeté par un coup fort, puis étourdi ; un corps à terre ; une vague de
six autour du héros, à divers moments de leur marche.

La capture `-larsenScenario corps-du-pillard`, regardée à l'œil, montre le
pillard de Meshy tel que le catalogue livré le donne au type contact, éclairci :
« a-court » (sa course, à 0,74 fois sa vitesse), « b-mi-annonce », « c-frappe »
(au repère de son coup), « d-touche » (la couche du coup reçu, et l'éclair blanc
posé par-dessus son éclaircissement), « e-renverse » et « f-debut-de-chute ».
Chaque photo échoue si le contact ne porte pas le dossier `pillard`, si un rendu
de son corps n'a pas la part et le ton d'éclaircissement livrés, si la lame en a
un, ou si « d-touche » n'a pas l'éclair sur chaque rendu de son corps. La photo
« a-serie-1-salle-1 » du groupe « lieu », où la première salle ne pose que ce
qu'elle fait entrer, un pillard, échoue si un ennemi posé porte un corps d'essai
ou si le pillard ne porte pas le corps de Meshy que les réglages nomment.

**Ce que le propriétaire essaie manette en main**, dans le build figé : entrer
dans la première salle et laisser chaque type approcher et frapper, puis parer
et esquiver en ne regardant que les corps ; étourdir un ennemi, le projeter
d'un coup fort, l'achever. Il dit quel geste ment sur l'instant du coup, lequel
glisse, et quel fondu traîne ou saute : chaque calage (`calage.txt`) et chaque
fondu se retouche en mode direct dans la journée.

### La cadence des modèles

Le seuil de la finition (« L'affichage, la manette et l'écran du Deck »,
`imagesParSecondeAuMoins` et `partDesImagesTenues`) se mesure avec autant de
corps à squelette que la run peut en mettre à l'écran :

```powershell
& $unity -batchmode -projectPath unity -executeMethod Larsen.MesureDeLaCadence.Mesurer -larsenReleve $releve -logFile $journal
```

- **Le nombre de corps** se lit dans les douze fichiers de
  `unity/Assets/Larsen/Salles/Run/` : pour chaque salle, le plus grand nombre
  d'ennemis en vie ensemble, plus le héros. Une vague qui part par ses temps
  (`apres`) peut partir tous les ennemis d'avant encore en vie : elle s'y
  ajoute. Une vague qui ne part que par `restants` part quand il en reste au
  plus ce nombre. Aujourd'hui, chaque vague de la run a `apres` : la salle la
  plus chargée, la première salle et ses dix pillards, en met 10, et la mesure
  pose 11 corps : le héros et 10 ennemis.
- **La scène.** La première scène du build s'ouvre en jeu, sans
  synchronisation verticale ni plafond d'images. Le héros de la scène est l'un
  des corps, sur son squelette, mené par son lecteur à fondus (« Le héros sur
  son squelette ») ; les autres sont des ennemis du jeu, fabriqués par le
  catalogue des ennemis de la salle, chacun à son tour des types que fait entrer
  la salle dont le décor est posé (`TypesDeLaSalle`, lus dans son fichier, un par
  ennemi, ceux qui mènent un corps à squelette ; aujourd'hui la première salle,
  donc des pillards de Meshy) : une salle sans aucun de ces types fait échouer la
  mesure, « la salle … ne fait entrer aucun type à corps à squelette ». Ils sont
  posés sur un arc à 4,5 m du héros, du côté où la caméra
  voit le sol le plus loin (de 40° de sa droite à 40° de sa gauche ; de 30°, le
  dernier des dix ennemis, repoussé par un coup, sortait de l'image), tous dans
  son champ, leur place suivant le héros que ses dashs déplacent, sur leur vrai corps et leur vrai lecteur (« Les ennemis
  sur leur squelette »), avec leur zone au sol. La caméra du jeu rend dans une
  image de 1600 × 900.
- **Les ennemis jouent leurs gestes.** À chaque image, la mesure mène leur
  automate sur l'horloge audio, vers le héros, et leur corps suit son pas : ils
  marchent, annoncent et frappent, mais aucun de leurs coups n'est résolu, rien
  ne touche le héros. Les coups du héros les touchent comme en jeu ; un ennemi
  repoussé au-delà de l'arc, sa glissade finie, y est ramené.
- **Les ennemis entrent par vagues, comme dans une salle.** Avant la chauffe, la
  mesure prépare ses dix ennemis (`CatalogueDesEnnemis.Preparer`, comme une
  salle prépare ses vagues, « La salle en scène »), qui entrent depuis la
  réserve (`ControleDeLEnnemi.Entrer`). Un ennemi tombé, son temps à terre
  passé, attend, couché ou éclaté, que les tombés soient autant que la plus
  grande vague des salles de la run (4, lue dans leurs fichiers :
  `PlusGrandeVague`) ; ils rentrent alors tous dans la même image par le chemin
  d'un ennemi préparé (`Reserver`, puis `Entrer`) : frais, à leur place,
  tournés vers le héros, ils sortent de la neige, marque comprise. Rien n'est
  fabriqué ni détruit, et la scène n'a jamais plus d'ennemis que les dix d'une
  salle. Un ennemi rentré sans squelette fait échouer la mesure.
- **Le héros joue ses gestes.** À chaque temps du morceau de la scène, lu sur
  son horloge audio, il presse une action par sa vraie commande, dans l'ordre
  attaque, spéciale, dash, parade, ultime (chargé à plein avant), en boucle :
  ses fondus jouent pendant le relevé. Il reste où il est, sans stick ; le
  cercle de départ de la salle se retire pour qu'aucun ennemi n'entre.
- **Le décor est posé.** Avant la chauffe, le poseur de la scène reçoit la salle
  du décor la plus chargée (celle qui a un enclos d'abord, puis le plus de
  places, puis le plus de feux, puis la première de la donnée ; aujourd'hui la
  première salle, `serie-1-salle-1`) et la pose tout de suite, ses feux et leurs
  lumières, ses murets et le sol de son enclos compris (« Le décor des salles »).
  La mesure échoue sans poseur, sans décor ou sans feu posé, sans muret pour une
  salle à enclos, ou si ce décor n'est plus posé à la fin. Le relevé dit les
  décors, les feux et les murets posés.
- **La neige tombe.** Avant la chauffe, la scène porte une seule neige
  (`NeigeQuiTombe`), appliquée (elle l'est au réveil de la scène en jeu), dont
  les flocons sont vivants. Sans neige, avec deux, sans flocons ou sans flocon
  vivant, la mesure ne commence pas (2). À la fin du relevé, la neige est
  toujours là et ses flocons sont encore vivants, sinon la mesure échoue : ses
  particules comptent dans ce que la caméra rend.
- **Les chiffres des dégâts s'écrivent.** Avant la chauffe, les préférences que le
  morceau de la scène a lues affichent les chiffres des dégâts, en mémoire et sans
  rien enregistrer, quoi que le joueur ait choisi (« Les chiffres des dégâts ») ; la
  fenêtre et le retard du jugement restent les siens, et les gestes du héros sont
  jugés comme avant que les chiffres existent. Les
  coups du héros sur les ennemis en écrivent ; le relevé compte ceux que le héros
  a écrits (la différence de `ChiffresALEcran.Poses` entre le début et la fin du
  relevé) et le plus de chiffres montrés ensemble à une image. La mesure échoue
  si le héros n'a écrit aucun chiffre : leurs textes ne comptaient pas dans ce que
  la caméra rend.
- **Le jugement.** Après 2 s de chauffe, la durée de chaque image est relevée
  pendant 10 s. Au moins `partDesImagesTenues` des images doivent durer au plus
  1 / `imagesParSecondeAuMoins` seconde. Un échantillon vide échoue, comme une
  horloge audio qui n'a pas avancé de la moitié de la mesure (les corps
  n'étaient pas animés), un ennemi ou le héros hors du champ, un ennemi ou le
  héros sans squelette, un héros touché, un héros ou des ennemis qui n'ont pas
  joué au moins deux gestes différents (le repos ne compte pas), un héros qui
  n'a écrit aucun chiffre des dégâts, ou une salle qui se lance. La mesure ne
  commence pas (2) quand le héros de la scène ne porte pas le dossier que
  `ReglagesDesModeles.heros` nomme (le nom de son corps diffère, ou l'un des noms
  est vide), ou ne mène pas son squelette, ou quand son corps doit recevoir une
  lame et que sa main droite ne la tient pas ; ni quand le temps du jeu ne va pas
  à sa vitesse (`Time.timeScale` différent de 1 : « le temps du jeu va à 0,3 fois
  sa vitesse ») : un ralenti de fin de salle resté dans le réglage du projet
  (`ProjectSettings/TimeManager.asset`) faisait mesurer un combat au ralenti, et
  un test exige que ce réglage livré vaille 1.
- **Le relevé des images longues.** Chaque image du relevé garde sa durée, ce
  que le profileur (`ProfilerRecorder`) en relève (le temps du fil principal, de
  la boucle du jeu et de chacun de ses sous-systèmes, des scripts du jeu, la
  mémoire allouée), le pas de la mesure chronométré, et ses événements :
  ramassage de mémoire, ennemi fabriqué, corps à squelette posé, marque
  fabriquée, éclatement, texte de chiffre fabriqué, chiffre écrit, maillage
  d'effet refait, action du héros acceptée. Le relevé est réservé avant la
  chauffe et la mesure n'alloue rien à chaque image. `JugerLesImagesLongues`
  dit chaque image au-delà de 1 / `imagesParSecondeAuMoins` seconde avec ses
  causes, ou « cause inconnue » quand rien n'y est relevé, jamais rien ; un
  relevé vide, ou un seuil qui n'est pas au-dessus de 0, est une faute. Le
  rendu du moteur n'a pas de marqueur qui rende une valeur dans l'éditeur : il
  est compté dans le temps hors de la boucle du jeu.
- **Le relevé** dit le nombre de corps, les ennemis fabriqués (leur nombre par
  type, le dossier que porte chaque type et la salle dont ils viennent :
  « ennemis fabriqués : 10 × contact (pillard), d'après serie-1-salle-1 »), le
  corps de chaque type, le héros (« héros : brandr, lame
  tenue » : le dossier qu'il porte, et sa lame quand la main droite de son corps
  posé tient la pièce que le jeu lui pose, « son arme » quand le corps tient la
  sienne), le décor posé (ses décors, ses feux et
  le nom de sa salle), la neige (ses flocons vivants au début et à la fin), les
  chiffres des dégâts (écrits, montrés ensemble au plus), la durée, les images, la part tenue, les gestes que le héros a joués (leurs noms, les pressions acceptées), les corps et
  les gestes des ennemis (dont les tombés rentrés par la réserve et les vagues entrées), le
  seuil, les images longues comptées par cause (dans les longues, puis dans
  toutes), la durée moyenne et la plus longue des images de chaque cause, les
  dix images les plus longues (au-delà du seuil ou non) avec leurs trois
  sous-systèmes les plus lourds, ce que le profileur a relevé, et le verdict. La mesure sort 0 si le seuil est tenu, 1 s'il ne l'est
  pas, 2 si elle n'a pas pu commencer. `-larsenAffichage <chemin d'un asset>`
  la fait juger sur d'autres réglages de l'affichage : avec un seuil de
  10 000 images par seconde, elle échoue.

La mesure est prise dans l'éditeur, qui coûte plus que le jeu construit : un
seuil tenu dans l'éditeur l'est dans le build. C'est à revoir sur le Deck,
l'affichage de performance ouvert. Avec le décor du boss (dix décors et deux
feux), neuf ennemis et 480 flocons, le PC tenait de 208 à 221 images par seconde
en moyenne, la plus longue sous 15 ms, toutes sous 1/60 s.

**L'état de la preuve.** Avec le décor de la première salle (12 décors, 3
feux, ses murets), dix ennemis (4 pillards, 3 archers, 3 porte-boucliers) sur
leurs corps de Meshy et 480 flocons, sur ce PC, aucun autre Unity ni Blender
ouvert. La mesure se joue maintenant sur les pillards de Meshy de la première
salle, et son relevé est celui de la preuve de l'étape ; les chiffres qui suivent
sont ceux d'avant, pris avec les trois types à tour de rôle :

- **Avant le lot, la preuve ne se mettait plus en défaut.** Un relevé
  précédent, de 120 à 130 images par seconde et 97,5 à 98,7 % des images sous
  1/60 s, avait été pris avec l'archer et le pillard sur leurs corps d'essai,
  et sans doute sur une machine chargée : il ne se reproduit pas. Trois
  mesures de master donnent 216, 215 et 215 images par seconde en moyenne, la
  plus longue à 12,7, 11,2 et 13 ms, toutes les images sous 1/60 s.
- **Le relevé « avant »**, la mesure instrumentée faisant entrer ses vagues de
  4 comme le jeu, en les fabriquant en pleine salle : 220, 218 et 222 images
  par seconde, la plus longue à 23,5, 13,7 et 14,4 ms, au plus une image sur
  environ 2 200 au-delà de 1/60 s. Il désigne la fabrication d'une vague : une
  image où des ennemis sont fabriqués dure 11,8 ms en moyenne (14 ms au plus),
  contre 4,4 ms pour une image sans cause, avec 180 à 270 Ko alloués ; le
  surcoût est dans les LateUpdate des scripts, là où leur corps à squelette se
  pose. La seule image au-delà de 1/60 s des trois mesures est une vague
  tombée avec un dash (23,5 ms). Aucun ramassage de mémoire n'a eu lieu, et le
  texte d'un chiffre fabriqué (une image par mesure, 9,7 à 12,2 ms) n'a fait
  aucune image longue.
- **Les causes retirées** : la salle prépare ses ennemis avant le combat, et
  une vague n'en fabrique plus aucun (« La salle en scène ») ; la note d'un
  ennemi se synthétise à sa mise en réserve, plus à sa première annonce. Le
  héros fabrique à son éveil la toile de ses chiffres et ses
  `chiffresMaximaux` textes, et demande les glyphes des chiffres à chaque
  taille d'un coup (« Les chiffres des dégâts ») : une première série de
  mesures, où les ennemis seuls étaient préparés, montrait encore le premier
  chiffre écrit, son texte fabriqué, à 36,9 ms. Dans la mesure, un tombé rentre
  par le chemin d'un ennemi préparé, et la scène garde ses dix ennemis, autant
  que la salle en prépare : la série d'avant ajoutait 72 préparés éteints,
  et tournait de 196 à 212 images par seconde.
- **Le relevé « après »**, trois mesures de suite dans la même session, la
  machine libre : 224, 228 et 218 images par seconde en moyenne, la plus
  longue à 20,6, 9,4 et 13,3 ms, 99,9, 100 et 100 % des images sous 1/60 s,
  verdict tenu ; avec un seuil de 10 000 images par seconde, la mesure échoue.
  Aucune image ne porte plus de cause de fabrique : ni ennemi, ni corps, ni
  marque, ni texte de chiffre.
- **Ce qui reste** : deux images d'une seule des trois mesures passent 1/60 s
  (20,6 et 16,9 ms), chacune à un chiffre écrit, donc à un coup qui touche ;
  la plus longue l'est dans les Update des scripts du jeu (16,3 ms), sans rien
  fabriquer. La première image où un chiffre s'écrit alloue encore 131 Ko, sans
  passer 1/60 s. La run charge sa première salle à l'image où le héros entre
  dans le cercle (`Charger`) : sa réserve se remplit dans cette image, avant
  que la première vague entre ; les salles suivantes se préparent au plus noir
  du passage (`Charger` puis `Lancer`).

### Ses preuves

- Les tests EditMode `Larsen.Tests` :
  - `ModelesTests` : le chemin d'import, et le contrôle d'un dossier.
    `heros-guerrier.fbx` est refusé, « aucun squelette ». Un squelette privé
    d'un os exigé est refusé et l'os est nommé. Une copie du témoin sans
    provenance est refusée. Le témoin est accepté. Tout dossier de `Modeles/`
    passe, et le build n'en emporte que le dossier nommé par `heros`. Le corps du héros
    porte le dossier nommé par `heros`, ses neuf gestes et son calage, chacun de
    son fichier ; un corps resté sur un autre dossier, privé d'un geste ou de son
    calage, est vu ; le remplir quand il est à jour ne réécrit rien. Un `depuis`
    se lit, tient et s'écrit comme il a été lu ; un `depuis` sur un geste sans
    coup, hors de 0 au début du coup ou dit deux fois est vu. L'élan de chaque
    coup du corps d'essai tient sous `vitesseMaximaleDeLElan` avec les durées
    livrées ; à la vitesse du plus vif, le coup de dash, rien n'est refusé, et
    juste en dessous, lui seul l'est ; un élan raccourci sans départ est refusé
    et nommé, un départ plus tard le ramène sous le plafond ; un calage absent,
    sans coup, ou des réglages absents ne prouvent rien. Pour les ennemis, le
    pillard de Meshy, l'archer et le porte-bouclier d'essai sont acceptés comme
    dossiers d'ennemi, sept gestes et calage compris, et le pillard d'essai l'est
    quand on le contrôle pour le type contact ; les réglages nomment un dossier
    par type et le relevé refuse un dossier nommé absent ; une copie du pillard
    d'essai sans son annonce ou sans provenance est refusée ; un coup d'annonce
    calé quand l'arme est encore derrière le corps, une marche coupée à mi-cycle
    et chaque calage d'ennemi faux sont vus ; le build emporte les trois dossiers
    nommés et rien du pillard d'essai (« Les gestes d'un ennemi ») ;
  - `RenduAContoursTests` : le tableau du rendu, la couleur du danger,
    l'éclair. La photo d'une sphère en deux tons et un contour, qu'un rendu Lit
    ou un contour d'épaisseur nulle ne tiennent pas. La photo des deux boules
    du témoin du Studio, la texturée et l'unie, portées par un héros qui reçoit
    un coup : chacune monte en clarté avec le bloc que le coup lui laisse. Le
    bloc de l'éclair, sur une matière à contours et sur une matière Lit, puis
    retiré. Chaque rendu d'un modèle accepté porte la matière à contours ;
  - `AnimationDuModeleTests` : deux instants, deux poses. La même pose à 30, 60
    et 144 images par seconde. Le saut de la boucle du témoin sous sa marge, et
    une boucle tronquée vue. Les tableaux « Le saut de pose » et « Le héros sur
    son squelette » égaux à l'asset, une case changée dans l'un ou l'autre vue ;
    un fondu nul, une marge du fondu sous 1 dits ; une vitesse maximale de
    l'élan sous 1, une arme tenue sans longueur ou plus longue que son plafond
    dites ;
  - `CadenceDesModelesTests` : le nombre de corps lu dans les salles, le
    jugement des durées d'images, celui des gestes du héros (aucun geste, ou
    un seul, ne prouve rien) et celui des chiffres des dégâts (aucun chiffre
    écrit ne prouve rien), la ligne du héros du relevé (un corps qui ne porte
    pas le dossier nommé, ou un nom vide, n'a pas de ligne ; le corps et les
    réglages livrés donnent « héros : brandr, lame tenue ») ; un temps du jeu à
    0,3 refusé et nommé, à 1 accepté, et le réglage livré du projet
    (`ProjectSettings/TimeManager.asset`, lu sur le disque) à 1. Le jugement
    des images longues : une image au-delà du seuil sans cause relevée est dite
    « cause inconnue », une image tenue (la borne comprise) n'est pas listée,
    deux causes d'une même image sont dites toutes les deux et chaque événement
    relevé est une cause, un relevé vide ou un seuil de 0 échoue ; les causes se
    comptent dans les images longues et dans toutes, et la durée des images de
    chaque cause se lit. La plus grande vague de la run se lit dans les fichiers
    des salles. Les ennemis de la mesure sont ceux que fait entrer la salle dont
    le décor est posé : les types de la première salle, lus dans son fichier et
    le catalogue livrés, sont dix pillards (`contact`) ; une salle forgée rend
    ses types dans l'ordre de son fichier, sans ceux qui n'ont pas de corps à
    squelette ; une salle sans aucun de ces types (un rodeur seul) est refusée,
    et celle qui en a un ne l'est pas ; la ligne « ennemis fabriqués » dit leur
    nombre, leur dossier et leur salle ;
  - pour le héros sur son squelette, ses preuves sont dans « Le héros sur son
    squelette ».
- Le relevé du contrôle (`Larsen.ControleDesModeles.Controler`) et celui de la
  mesure (`Larsen.MesureDeLaCadence.Mesurer`), avec les réglages livrés, trois
  fois de suite dans la même session, puis avec un seuil de 10 000.
- La capture `-larsenScenario modele`, regardée à l'œil :
  - le témoin à côté du mannequin, vu par la caméra du jeu, à deux instants de
    sa marche : deux poses différentes, le même contour ;
  - de près : deux tons, une ombre franche, un contour net ;
  - éclairé en blanc, comme les autres corps touchés ;
  - à côté d'une zone du danger, qui reste ce qui se voit le mieux.

### Ce que le propriétaire regarde

Le héros du build passe par ce chemin : il se joue manette en main (« Le héros
sur son squelette ») et se regarde sur les photos du groupe « heros-anime » ; le
rendu se regarde aussi sur celles du groupe « modele ». Le pillard de Meshy se
joue dans la première salle, manette en main (« Les ennemis sur leur
squelette »). L'archer et le porte-bouclier d'essai ne se jouent pas encore : ils
se regardent, avec le pillard de Meshy, sur les photos du groupe « ennemis-essai »
(« Les gestes d'un ennemi »), qui pose le dossier que les réglages nomment pour
chaque type, et où l'on dit s'ils se reconnaissent à la distance de la caméra du
jeu : l'arme levée, le coup abattu, le corps renversé, le corps à terre. Que le
contour se lise à
la distance de la caméra du jeu sans épaissir la silhouette. Que la zone du danger reste ce qui se voit le
mieux à côté d'un corps à contours. Les chiffres du rendu sont un point de
départ, à revoir avec la planche de style.

## La défense

**Quand.** Le coup de l'ennemi se résout à la fin de la fenêtre du joueur sur le
temps de la frappe : l'instant de la frappe, plus le décalage calibré et la
demi-fenêtre du joueur (90 ms au départ), jamais avant l'instant de la frappe.
Une parade ou un dash pressé jusque-là, et jugé sur le temps de la frappe,
compte donc. À chaque image, le héros passe avant l'ennemi : une pression de
l'image où le coup se résout est jugée avant lui.

**La pause.** Pendant la pause, aucun coup ne se résout, donc le héros n'en
reçoit aucun (« Les ennemis », état suspendu).

**L'issue**, dans cet ordre, à l'instant de la résolution :

| issue | quand | ce qui se passe |
|---|---|---|
| renvoyé | la dernière parade a été pressée sur le temps de la frappe | le héros ne perd rien ; l'ennemi perd `degatsDuRenvoi`, s'éclaire et reste étourdi |
| traversé | le dernier dash a été pressé sur le temps de la frappe | personne ne perd rien, même si le corps du héros est resté dans la zone |
| bloqué | le héros est en parade (pas dans sa récupération), pressée hors du temps | personne ne perd rien |
| évité | le corps du héros ne touche pas la zone | personne ne perd rien |
| touché | sinon | le héros perd `degatsDuCoup` |

« Sur le temps de la frappe » veut dire : jugé sur le temps, et rapporté à ce
temps-là (« Le jugement du temps »).

**Le retour de la défense.** Un coup bloqué, un coup renvoyé et un coup reçu ne
se confondent ni à l'œil ni à l'oreille : chacun a sa ligne d'impact
(« Le héros », « Les impacts »). Bloqué, l'image s'arrête à peine, la caméra
bouge à peine, et un petit éclat s'allume au bord du héros, du côté de
l'ennemi. Renvoyé, l'image s'arrête plus longtemps, la caméra secoue plus
fort, et l'éclat saute au bord de l'ennemi, du côté du héros ; au boss, le
renvoi ne rend son retour que si le combat le reprend. Reçu, rien ne
s'arrête : la caméra secoue plus fort que pour les coups du héros, et le
héros s'éclaire en blanc. Traversé ou évité, le coup ne rend rien. Chaque
ennemi et le boss annoncent au héros le coup bloqué ou renvoyé
(`ControleDuHeros.Defendre`).

**Le tempo récompense et ne punit jamais.** Hors du temps, la parade bloque
toute sa durée et le dash emporte le corps sur toute sa distance. Il leur manque
seulement le renvoi et la traversée. Une parade de 0,4 s pressée jusqu'à 310 ms
avant la frappe bloque encore à la résolution. Un geste pressé après la
résolution arrive trop tard : le coup est déjà parti.

**L'ennemi touché.** Le coup du héros le blesse de ses dégâts, bonus du temps
compris, et l'éclaire en blanc pendant `dureeDeLEclair`. Encore debout, il fait
partir `sonDeLEnnemiTouche` (banque `ennemi_touche`, livrée, volume 0,38, sans
repli : il reste muet si cette banque est vidée), une fois par coup quel que
soit le nombre d'ennemis touchés ; le mannequin et le boss n'en font pas partir.
À zéro, il tombe : son corps disparaît, le coup du héros ne le touche plus et le
héros passe à travers ; sa chute se fait entendre, à son éclatement pour un type
qui éclate (`sonDeLEnnemiTombe`, « Les ennemis », « Tombé »). Il revient ensuite
à sa place de départ (« Les ennemis »).

**La chute du héros.** À zéro point de vie, le héros tombe : le combat est
suspendu, aucun ennemi ne marche ni ne résout un coup, et ses pressions ne font
rien. L'écran de mort s'ouvre, et un geste relance la run (« La mort et la
relance »).

### Ses preuves

`DefenseTests`, dans les tests EditMode `Larsen.Tests`. Un joueur scripté pare
ou dashe à un écart connu du temps de la frappe, posé à l'échantillon près, image
par image (4 ms). L'ennemi est à portée, et sa zone couvre le héros :

- à 0 ms et aux deux bornes de la demi-fenêtre, la parade renvoie (l'ennemi perd
  les dégâts du renvoi, le héros rien), et un dash court, qui laisse le corps
  dans la zone, traverse sans dégât ;
- un échantillon avant la borne en avance, et au demi-temps, la parade bloque
  sans renvoyer, et le dash entier sort de la zone et évite le coup, sur toute
  sa distance ;
- hors du temps, le dash court qui laisse le corps dans la zone est touché ; une
  parade ou un dash pressé 60 ms après la fin de la fenêtre arrive après le coup ;
- un décalage calibré de +30 ms fait renvoyer une parade 105 ms en retard, et
  sortir de la fenêtre une parade 75 ms en avance, qui ne fait plus que bloquer ;
- à zéro point de vie, la chute est annoncée une seule fois, et le héros retient
  le nom à l'écran de l'ennemi qui l'a fait tomber (un coup sans auteur n'en
  nomme aucun, un coup sur le héros tombé ne le change pas) ; tombé, le héros
  suspend le combat même si la pause se referme, l'ennemi ne résout plus rien,
  et aucune pression ne part ;
- le coup du héros sur le temps blesse l'ennemi de ses dégâts avec le bonus ;
  tombé, l'ennemi ne se touche plus, son corps reste à terre son temps,
  traversé par le héros, puis disparaît, et il revient à sa place ;
- l'ennemi marche sur le héros sans traverser un bord, et s'arrête à sa portée.

## Le boss

Le boss a quatre phases, une par section de son morceau (couplet, refrain,
pont, final), et trois attaques (une frappe, une salve, une onde). Chaque coup
est écrit d'avance sur les temps. Sa vie est coupée en parts, une par phase :
vider une part fait passer le morceau à la section suivante, et le boss à la
phase suivante. Le code vit dans le cœur, en C# sans Unity
(`coeur/Larsen.Coeur/PlanDuBoss.cs`, `BossRefuse.cs`, `CombatDuBoss.cs`,
`RecitDuBoss.cs`, `JoueurDuBoss.cs`, `EpreuveDuBoss.cs`), et tous les chiffres
dans un fichier de boss. Il se joue dans l'arène, par un second cercle (« Le boss
en scène ») : la scène joue ce que le cœur décide, sur son morceau en sections
(« Le morceau du boss »), et la forme de ses attaques vit dans ses réglages
(« Les réglages du boss en scène »). La run du jeu y mène : sa troisième halte n'a
qu'une porte, vers lui (« La run en scène »).

### Le fichier de boss

Un fichier texte UTF-8 (avec ou sans marque d'ordre des octets, fins de ligne
Windows ou Linux), **une attaque, une phase ou un réglage par ligne**, dans
l'ordre qu'on veut ; seules les phases gardent l'ordre du fichier, celui où
elles se jouent, et la dernière est le final. `#` ouvre un commentaire jusqu'à
la fin de la ligne. Les lignes vides sont ignorées. Les mots s'écrivent en
minuscules, sans accent ; les nombres sont des entiers.

```
attaque <nom> annonce <temps>
phase <section> vie <points> cycle <temps> : <attaque>@<temps du cycle> …
renvoi <points>
etourdissement <temps>
```

| ligne | unité | sens |
|---|---|---|
| `attaque` | temps, un entier ≥ 1 | une attaque que le jeu dessine sous ce nom, et les temps entiers dont elle s'annonce avant de frapper |
| `phase` | points ≥ 1, temps ≥ 1, puis des coups | une phase : la section du morceau qui la fait entendre, sa part de vie, son cycle, et sa partition |
| `renvoi` | points, un entier ≥ 0 | les points qu'un coup renvoyé retire au boss |
| `etourdissement` | temps, un entier ≥ 0 | les temps dont un coup renvoyé étourdit le boss |

**Un coup** s'écrit `<attaque>@<temps du cycle>`. **Le temps du cycle se compte
depuis 0** : 0 est le premier temps de la mesure où la section commence, et un
cycle de 8 temps va de 0 à 7. Une attaque peut être déclarée après la phase qui
la joue. Un nom (d'attaque ou de section) s'écrit en lettres, chiffres, tirets
et tirets bas.

Le fichier d'essai, `coeur/boss/essai.txt`, sert aux tests et au relevé ; ses
chiffres sont dans « Les chiffres du boss ».

### Un fichier refusé

Un fichier faux est refusé à la lecture, avec sa raison et sa ligne (-1 quand
aucune ligne n'est en cause). Il n'est jamais corrigé en silence. Sont refusés :

- un fichier introuvable ; un fichier vide (ni attaque, ni phase, ni réglage) ;
  un fichier sans phase ;
- une clé inconnue, majuscule comprise, ou une ligne sans clé ;
- une attaque qui ne s'écrit pas `attaque <nom> annonce <temps>`, mal nommée,
  déclarée deux fois, à l'annonce sous 1 ou illisible ;
- une phase sans « : », sans section, à la section mal écrite ou nommée deux
  fois, sans `vie` ou sans `cycle`, qui les donne deux fois ou sans valeur, avec
  un autre mot avant « : », à la vie sous 1, au cycle sous 1, à un nombre
  illisible (des lettres, un décimal) ;
- **une phase sans aucun coup** : sa partition ne frapperait jamais ;
- un coup mal écrit (sans `@`, sans attaque, sans temps, deux `@`, un nom mal
  écrit, un temps illisible), un temps hors du cycle (sous 0, ou au moins le
  cycle), **le même coup écrit deux fois** dans une phase ;
- un coup dont l'attaque n'est déclarée par aucune ligne `attaque` (le refus
  donne la ligne du coup) ;
- `renvoi` ou `etourdissement` manquant, donné deux fois, négatif, illisible,
  sans valeur ou avec une valeur de trop ;
- quand le jeu donne ses listes : **une section que le morceau n'a pas**, et une
  attaque qu'il ne sait pas dessiner. Sans liste, ces noms ne sont pas jugés.

### Le combat

Le jeu mène le combat du cœur (`CombatDuBoss`) par temps entiers, lus sur
l'horloge audio, jamais sur les images ni sur l'horloge du système. À chaque
image, il lui donne le temps en cours, la section que le morceau fait entendre,
et le premier temps de la mesure où elle a commencé (`Avancer`). Le cœur traite
dans l'ordre chaque temps depuis le dernier appel : le combat ne dépend pas de
la cadence des images, et un temps qui recule est une erreur. Le jeu lui dit
aussi les coups du héros (`Blesser`), les renvois (`Renvoyer`), la pause et le
héros tombé (`Suspendre`, `Reprendre`). Il lit en retour les coups annoncés, la
phase, la part, la section demandée, et la chute. Le cœur écrit le récit du
combat : chaque événement avec son temps.

1. **La phase est la section que le morceau fait entendre.** Le boss entre dans
   la première phase quand sa section s'entend. Le cycle d'une phase se compte
   depuis le premier temps de la mesure où sa section commence ; une section qui
   tourne et reprend ne remet pas le cycle à zéro.
2. **Tout coup frappe sur un temps entier**, le temps de sa partition, et
   **s'annonce ses `annonce` temps entiers avant**. Une attaque ne part que si
   toute son annonce tient dans la phase. Une annonce ne commence jamais avant
   l'entrée de la phase, avant la fin d'un étourdissement, ni avant le temps qui
   suit une reprise. Aucun coup ne frappe donc moins de `annonce` temps après un
   changement de phase, la fin d'un étourdissement ou une reprise. Plusieurs
   coups peuvent être annoncés en même temps.
3. **Les dégâts ne mordent que sur la part de la phase entendue** : un coup de
   trop ne déborde jamais sur la part suivante. La part vidée, le boss
   **chancelle** : ses attaques annoncées sont abandonnées, il n'en lance plus,
   il ne perd plus rien, ne reçoit plus de renvoi, et la section suivante est
   demandée **une seule fois**. Il reprend quand elle s'entend, au premier temps
   de sa mesure ; une autre section ne change rien. **Aucune phase n'est
   sautée**, quel que soit le coup. Au final, la part vidée, **il tombe
   aussitôt** ; il ne tombe qu'au final.
4. **Une section tourne tant que sa part n'est pas vidée** : sans part vidée,
   rien n'est demandé.
5. **Un coup renvoyé** lui retire `renvoi` points, sur la part entendue comme
   tout dégât, abandonne ses attaques annoncées, et l'étourdit `etourdissement`
   temps : la prochaine annonce commence au plus tôt au temps du renvoi plus
   l'étourdissement. Un renvoi qui vide la part le fait chanceler, sans
   étourdissement.
6. **Le combat suspendu** (la pause, le héros tombé) : comme pour les ennemis,
   les attaques annoncées sont abandonnées, aucune ne s'annonce, et la suivante
   s'annonce en entier, au plus tôt au temps qui suit la reprise.
7. **Le tempo ne punit jamais** : une attaque n'a qu'un nom et une annonce ;
   aucune ne retire son effet à un geste hors du temps.

**Sous la contrainte `vie-des-ennemis`** (« Les contraintes », section « La
run »). Le combat prend un facteur de vie, 1 ou plus (`CombatDuBoss`, `Verifier`
de l'épreuve, `JoueurDuBoss.Jouer`) ; sans lui, il vaut 1 et rien ne change. Un
facteur sous 1 est refusé. Chaque phase part avec sa vie fois le facteur,
arrondie au point supérieur : la vie restante, la part et le récit disent cette
vie endurcie, et `VieDeLaPhase` donne celle de chaque phase au départ. Le boss
d'essai à 1,5 : 375, 450, 300 et 525 points, 1 650 en tout au lieu de 1 100.
Le renvoi, l'étourdissement, les annonces et le cycle ne changent pas : un
renvoi retire toujours `renvoi` points. L'épreuve juge les points d'une phase
contre la vie endurcie : un récit joué au facteur 1,5 est fautif jugé au facteur 1.

**Ce qui est à revoir à la démo.** La fiche laissait trois lectures ouvertes,
prises ainsi : le temps du cycle compte depuis 0 ; la borne d'un étourdissement
part de sa fin ; après une reprise, l'annonce commence au plus tôt au temps qui
suit. Deux refus s'ajoutent à ceux de la fiche : une phase sans coup, et le même
coup écrit deux fois.

### Les chiffres du boss

Ces chiffres vivent dans `coeur/boss/essai.txt`, le fichier d'essai, et un test
garde ce tableau égal au fichier. Ils sont à revoir manette en main : 1 100
points en tout, contre 10 à 15 par coup du héros.

| réglage | clé | valeur |
|---|---|---|
| annonce de la frappe | `attaque frappe` | 2 temps |
| annonce de la salve | `attaque salve` | 2 temps |
| annonce de l'onde | `attaque onde` | 4 temps |
| points d'un coup renvoyé | `renvoi` | 40 points |
| étourdissement d'un coup renvoyé | `etourdissement` | 2 temps |
| vie du couplet | `couplet vie` | 250 points |
| cycle du couplet | `couplet cycle` | 8 temps |
| partition du couplet | `couplet coups` | `frappe@3 frappe@7` |
| vie du refrain | `refrain vie` | 300 points |
| cycle du refrain | `refrain cycle` | 8 temps |
| partition du refrain | `refrain coups` | `frappe@1 salve@3 frappe@5 onde@7` |
| vie du pont | `pont vie` | 200 points |
| cycle du pont | `pont cycle` | 4 temps |
| partition du pont | `pont coups` | `salve@1 salve@3` |
| vie du final | `final vie` | 350 points |
| cycle du final | `final cycle` | 8 temps |
| partition du final | `final coups` | `frappe@1 salve@2 frappe@3 onde@5 salve@6 frappe@7` |

Les phases se jouent dans l'ordre du tableau : couplet, refrain, pont, final.

Le jeu lit son propre fichier, `unity/Assets/Larsen/Boss/BossDuJeu.txt`, que le
build embarque : un test le garde égal au fichier d'essai, lu par le cœur avec
les sections du morceau du boss et les attaques que le boss sait dessiner.

### Les réglages du boss en scène

Le boss est un type du catalogue des ennemis (`CatalogueDesEnnemis.boss`), à
part des trois autres : aucune salle ne le demande, et la liste des types
qu'une salle peut nommer ne le contient pas. Les boss des autres lieux le sont de
même (`CatalogueDesEnnemis.autresBoss` : le sonneur). Son nom au catalogue est « boss »,
celui par lequel le Studio l'habillera ; son nom à l'écran, « le boss ». Le
catalogue fabrique son corps : un cylindre de `rayonDuCorps` et de
`hauteurDuCorps` (deux fois le rayon du lourd), et sa silhouette, faite de
formes simples à la matière froide du corps, sans collision : un large fût
bas, des épaules en ellipse plus larges que lui, une petite tête en losange,
et deux poings ronds posés bas, de part et d'autre. Ce qui frappe sur les
temps (les phases, les coups, l'annonce, le renvoi, l'étourdissement) vit dans
le fichier de boss ; la forme de chaque attaque, sous son nom, vit ici.

Ces chiffres vivent dans `unity/Assets/Larsen/Boss/ReglagesDuBoss.asset`, et un
test garde ce tableau égal à l'asset. Un champ à 0 est sans objet pour sa forme :
un couloir n'a pas de rayon, un disque n'a ni longueur ni largeur, un coup qui
ne part pas en avance n'a pas de trait ; une avancée de 0 centre la zone sur le
boss. Les rayons des disques sont ceux de la fiche, « un disque de 2,6 m » et
« un disque de 5 m » lus comme des rayons, comme le `rayonDeLaZone` des
ennemis : c'est à revoir à la démo, avec tous ces chiffres, manette en main.

| réglage | champ | valeur |
|---|---|---|
| nom au catalogue | `type` | `boss` |
| nom à l'écran | `nomALEcran` | `le boss` |
| vitesse de marche | `vitesseDeMarche` | 2 m/s |
| nom de la première attaque | `attaques[0].nom` | `frappe` |
| forme de la frappe | `attaques[0].formeDeLaZone` | `disque` |
| rayon de la frappe | `attaques[0].rayonDeLaZone` | 2,6 m |
| avancée de la frappe | `attaques[0].avanceeDeLaZone` | 2,4 m devant le boss |
| longueur de la frappe | `attaques[0].longueurDeLaZone` | 0 (sans objet) |
| largeur de la frappe | `attaques[0].largeurDeLaZone` | 0 (sans objet) |
| avance du départ de la frappe | `attaques[0].avanceDuDepart` | 0 (sans objet) |
| dégâts de la frappe | `attaques[0].degatsDuCoup` | 1 de vie |
| note de la frappe | `attaques[0].frequenceDuSon` | 147 Hz |
| partiel de la note de la frappe | `attaques[0].rapportDuPartielDuSon` | 2 × la note |
| durée de la note de la frappe | `attaques[0].dureeDuSon` | 0,18 s |
| volume de la note de la frappe | `attaques[0].volumeDuSon` | 0,35 |
| nom de la deuxième attaque | `attaques[1].nom` | `salve` |
| forme de la salve | `attaques[1].formeDeLaZone` | `couloir` |
| rayon de la salve | `attaques[1].rayonDeLaZone` | 0 (sans objet) |
| avancée de la salve | `attaques[1].avanceeDeLaZone` | 1,8 m devant le boss, le bord de son corps |
| longueur de la salve | `attaques[1].longueurDeLaZone` | 14 m |
| largeur de la salve | `attaques[1].largeurDeLaZone` | 1,6 m |
| avance du départ de la salve | `attaques[1].avanceDuDepart` | 0,5 d'un temps : le contretemps |
| dégâts de la salve | `attaques[1].degatsDuCoup` | 1 de vie |
| note de la salve | `attaques[1].frequenceDuSon` | 1175 Hz |
| partiel de la note de la salve | `attaques[1].rapportDuPartielDuSon` | 1,5 × la note |
| durée de la note de la salve | `attaques[1].dureeDuSon` | 0,07 s |
| volume de la note de la salve | `attaques[1].volumeDuSon` | 0,2 |
| nom de la troisième attaque | `attaques[2].nom` | `onde` |
| forme de l'onde | `attaques[2].formeDeLaZone` | `disque` |
| rayon de l'onde | `attaques[2].rayonDeLaZone` | 5 m |
| avancée de l'onde | `attaques[2].avanceeDeLaZone` | 0 : centrée sur le boss |
| longueur de l'onde | `attaques[2].longueurDeLaZone` | 0 (sans objet) |
| largeur de l'onde | `attaques[2].largeurDeLaZone` | 0 (sans objet) |
| avance du départ de l'onde | `attaques[2].avanceDuDepart` | 0 (sans objet) |
| dégâts de l'onde | `attaques[2].degatsDuCoup` | 2 de vie |
| note de l'onde | `attaques[2].frequenceDuSon` | 49 Hz |
| partiel de la note de l'onde | `attaques[2].rapportDuPartielDuSon` | 3 × la note |
| durée de la note de l'onde | `attaques[2].dureeDuSon` | 0,5 s |
| volume de la note de l'onde | `attaques[2].volumeDuSon` | 0,45 |
| durée de l'éclair | `dureeDeLEclair` | 0,15 s |
| inclinaison du chancellement | `inclinaisonDuChancellement` | 18 degrés |
| temps pour pencher | `tempsDeLInclinaison` | 0,5 d'un temps |
| hauteur des zones | `hauteurDeLaZone` | 0,03 m |
| épaisseur du contour des zones | `epaisseurDuContour` | 0,1 m |
| segments d'une zone | `segmentsDeLaZone` | 72 |
| rayon du trait de la salve | `rayonDuTrait` | 0,6 m |
| rayon du corps | `rayonDuCorps` | 1,8 m |
| hauteur du corps | `hauteurDuCorps` | 3,6 m |
| largeur de la barre | `largeurDeLaBarre` | 440 pixels |
| hauteur de la barre | `hauteurDeLaBarre` | 18 pixels |
| du bas de l'écran à la barre | `margeDeLaBarre` | 24 pixels |
| écart entre deux parts de la barre | `ecartEntreLesParts` | 6 pixels |

Les notes des trois attaques ne sont pas celles des ennemis (220, 880 et 82 Hz) :
une frappe grave et courte, une salve aiguë et sèche, une onde très grave et
longue. Les couleurs de la barre sont froides, jamais celle du danger.

### Le relevé

```
dotnet run --project coeur/Larsen.Coeur.Releve -- boss [boss [temps par mesure]]
```

Par défaut `boss/essai.txt` du dossier `coeur/`, et 4 temps par mesure. Il fait
jouer le combat par **un banc du cœur** (`JoueurDuBoss`), sans hasard :

- **le morceau simulé** joue les sections dans l'ordre du plan ; une section
  reprend toutes les 5 mesures tant que rien n'est demandé, et une section
  demandée s'entend au premier début de mesure strictement après la demande ;
- **le joueur simulé** blesse de 12 points à chaque temps, renvoie une frappe
  sur quatre, et ouvre une pause de 3 temps quand la phase a duré 6 temps, puis
  tous les 37 temps ; pendant la pause, il ne fait rien.

Le relevé imprime le plan (les attaques et leur annonce, le renvoi,
l'étourdissement, chaque phase avec sa vie, son cycle et sa partition), puis le
récit tel que le cœur l'écrit, temps par temps : chaque phase entrée et la
mesure où elle commence, chaque attaque qui s'annonce avec le temps où elle
frappera, chaque frappe et chaque abandon, les dégâts et ce qui reste de la
part, les renvois, les étourdissements, les pauses, le temps où chaque part se
vide, la section demandée, et le temps où le boss tombe. Il finit par les fautes
de l'épreuve. Deux lancers impriment le même combat. Avec le fichier d'essai, les
phases entrent aux temps 0, 24, 52 et 72, et le boss tombe au temps 97.

| code | sens |
|---|---|
| 0 | le combat est joué et l'épreuve ne relève aucune faute |
| 1 | l'épreuve relève au moins une faute, listée |
| 2 | le fichier est refusé, un argument est illisible ou de trop, ou le boss ne tombe pas |

### Ses preuves

L'épreuve (`EpreuveDuBoss`) juge un récit contre le plan, qui seul donne la
référence. Elle compte une faute pour : une frappe hors de la partition de sa
phase ; une annonce qui n'a pas ses temps entiers ; un coup qui frappe sans avoir
été annoncé ; un coup qui frappe moins de son annonce après l'entrée de sa
phase, la fin d'un étourdissement ou une reprise ; une annonce pendant la
suspension ou le chancellement ; des coups gardés après une part vidée, une
suspension ou un étourdissement ; une phase sautée ou hors d'ordre ; une part
vidée qui ne demande pas la section suivante, ou la demande deux fois ; des
dégâts qui mordent pendant que le boss chancelle, ou qui ne suivent pas la
part ; une chute ailleurs qu'au final ; une phase passée sans aucun coup
frappé ; un événement après la chute. Un récit vide n'est jamais accepté.

```
dotnet test coeur/Larsen.Coeur.sln --filter Boss
dotnet test coeur/Larsen.Coeur.sln --filter BossRefuse
dotnet run --project coeur/Larsen.Coeur.Releve -- boss
```

`BossTests` :

- **deux cents cycles de chaque phase** : le joueur ne blesse pas avant deux
  cents cycles, renvoie et fait ses pauses (le renvoi mis à 0 dans ce test, pour
  que la part tienne) ; l'épreuve ne trouve aucune faute, chaque frappe est sur
  sa partition et s'annonce ses temps entiers avant, comptée à part de
  l'épreuve, et chaque phase voit plus de dix étourdissements et dix reprises ;
- le combat de démonstration bat le boss sans faute, les quatre phases dans
  l'ordre et 1 100 points mordus ; deux combats se racontent pareil ;
- **sous des coups de 10 000 points**, chaque coup ne vide que sa part, la
  section suivante est demandée une seule fois, rien ne mord avant qu'elle
  s'entende, au début de la mesure qui suit, les quatre phases passent dans
  l'ordre, et le boss ne tombe qu'au final ;
- **rouge d'abord** : des récits faussés un à un sont vus (une frappe décalée
  d'un temps, une annonce raccourcie, un coup trop tôt après une entrée de
  phase, un étourdissement ou une reprise, une phase sautée, deux demandes, une
  demande absente, un dégât pendant que le boss chancelle, une chute avant le
  final, une phase sans coup, un récit vide) ;
- chaque règle sur une situation posée à la main : l'entrée de la première
  phase, le cycle depuis la mesure et qui ne repart pas quand la section
  reprend, la cadence des appels sans effet, plusieurs coups annoncés ensemble,
  la part qui ne déborde pas, la demande unique, la section qui n'est pas la
  demandée sans effet, la chute au final, le renvoi et son étourdissement, la
  pause et la reprise, le temps qui recule refusé, l'attaque qui ne porte que
  son nom et son annonce ;
- le fichier d'essai se lit, et le tableau des chiffres ci-dessus lui est égal ;
  un tableau qui dit autre chose est vu.

`BossRefuseTests` : chaque refus, avec sa raison et sa ligne, sur un fichier
valide faussé d'une seule ligne ; le même fichier non faussé se lit.

`ProjetSansUnityTests` : chaque fichier du boss a son `.meta`, et le cœur ne lit
ni Unity ni l'horloge du système.

### Le boss en scène

`ControleDuBoss` (`unity/Assets/Larsen/Boss/`) joue dans l'arène ce que le cœur
décide (`CombatDuBoss`, sur le plan du fichier de boss du jeu). Il ne décide ni une
attaque, ni un temps, ni une phase.

- **Un boss par lieu.** La scène relie le premier boss (`fichier`, `morceau`, le
  boss du catalogue, de type `boss`) et le boss de chaque autre lieu (`autresBoss` :
  son fichier, son morceau, son type parmi les autres boss du catalogue,
  `CatalogueDesEnnemis.autresBoss`). Aujourd'hui, le sonneur des Orgues
  (`BossDesOrgues.txt`, `MorceauDuSonneur.asset`, type `sonneur`), relié à la
  scène mais que le fichier de run du jeu ne nomme pas. Le boss joué est
  celui que nomme le lieu choisi de la run, par le nom de son fichier ; le premier
  sans run lue. Une fois engagé, il le reste jusqu'à la remise : son fichier, ses
  réglages, son plan, son morceau, sa barre, ses notes et son nom à l'écran sont ceux
  qu'on lit. Le cercle « boss » engage celui du lieu choisi ; la porte de la run,
  celui du lieu de la run. Le catalogue ne porte jamais deux fois un type, ni entre
  deux boss, ni entre un boss et un ennemi.

- **Le cercle du boss.** Un second cercle au sol, en (−3,5 ; −3,5) : le miroir du
  cercle de départ de la salle (3,5 ; −3,5), à sa mesure (`rayonDuDepart`,
  `epaisseurDuCercle`, `segmentsDuCercle`, `hauteurDuCercle`) et à sa matière
  froide. Le mot « boss » se tient au-dessus, comme un mot de porte (« Les mots
  des portes ») : même fond, mêmes tailles, placé hors de l'interface. Il évite
  aussi le panneau des commandes entier tant que celui-ci se montre, comme le nom
  du mannequin, et plus seulement sa rangée repliée ; sans place, il se cache. Le cercle
  et son mot se voient tant que la run n'est pas partie (sans run lue, tant que la
  salle attend), que le héros est debout et qu'aucun combat n'est engagé.
- **L'entrée.** Le héros qui entre dans le cercle, à plat, engage le combat avec le
  boss du lieu choisi :
  - le morceau de ce boss remplace celui du lieu (« Le changement de morceau ») ;
  - le corps du boss est posé à son arrivée, au nord, en (0 ; 6,5), tourné vers
    le héros ;
  - le cercle de départ de la salle est retiré : il ne se voit plus et n'ouvre
    plus la salle, jusqu'à la remise de la salle ;
  - le mannequin se retire avec son nom (« Le héros ») ; la remise du boss le rend.
  La porte du boss de la run fait de même.
  
  Si le morceau ne peut pas changer, rien ne se passe. Le morceau du boss suit
  l'intensité du combat (« L'intensité et les couches »).
- **Le plan.** Le fichier de chaque boss relié (`unity/Assets/Larsen/Boss/BossDuJeu.txt`,
  `BossDesOrgues.txt`) est lu une fois par le cœur, avec les sections de son morceau
  et les attaques que ses réglages savent dessiner. Le premier refusé est dit au
  journal (`BOSS : …`), et le cercle ne se montre jamais ; le boss d'un autre lieu
  refusé est dit de même, et le fichier de run qui le nomme est refusé
  (`RUN : …`, « La run en scène »).
- **La lecture du temps.** À chaque image, et avant tout appel au cœur (le coup
  du héros, le renvoi compris), la scène donne au cœur trois choses lues sur
  l'horloge audio : le temps en cours, la section que le morceau fait entendre (le
  dernier changement du plan des sections déjà entendu), et le premier temps de la
  mesure où elle a commencé. Le cœur voit donc la nouvelle section avant de traiter
  le temps où elle s'entend. Un coup du héros porté à l'image même du changement
  mord sur la part de la nouvelle phase.
- **Le répit.** Le cœur est suspendu dès sa première lecture. Il reprend au temps
  `tempsAvantLePremierCoup` − 1 − la plus courte annonce du plan, soit 12 − 1 − 2 =
  9 : la première annonce commence au plus tôt au temps 10, et aucun coup ne frappe
  avant le temps 12, la borne des salles (« Les réglages de la salle »). Ce chiffre
  se tire des réglages de la salle et du plan, jamais du code. Avec le fichier du
  jeu, le premier coup est la frappe du temps 15. La pause et le héros tombé
  suspendent aussi le cœur, et le rendent à la reprise.
- **Les zones.** Chaque coup que le cœur annonce a sa zone (`ZoneDuBoss`), à la
  matière du danger, posée à la première image qui voit l'annonce.
  - La frappe et la salve visent alors le héros (du boss vers lui) ; l'onde,
    d'avancée nulle, est centrée sur le boss. Plus rien ne bouge ensuite.
  - Sa forme est celle de l'attaque dans les réglages : un disque qui se remplit
    depuis son centre, ou un couloir qui se remplit depuis le boss. Elle se voit
    dès l'instant du début de l'annonce et est pleine à la frappe.
  - Le trait de la salve part du boss sur le contretemps (`avanceDuDepart` 0,5) et
    court le long du couloir jusqu'à la frappe.
  - Sa note sonne quand elle apparaît, et de nouveau quand le trait part.
  - Plusieurs zones se voient ensemble quand les annonces se chevauchent.
  - Un coup que le cœur abandonne (part vidée, renvoi, suspension) efface sa zone.
- **La défense.** Elle est la même que face aux ennemis (« La défense »). Un coup
  frappé se résout à sa frappe plus le retard de résolution des ennemis (le
  décalage calibré et la demi-fenêtre), par `Defense.Juger` :
  - **renvoyé** : le cœur retire `renvoi` (40 points) à la part entendue et étourdit
    le boss `etourdissement` temps (2), et le corps s'éclaire ;
  - **traversé, bloqué ou évité** : personne ne perd rien ;
  - **touché** : le héros perd les dégâts de l'attaque (`degatsDuCoup` : 1 pour
    la frappe et la salve, 2 pour l'onde), une seule fois, et retient « le boss »
    comme dernier coup. Chaque zone se résout une fois : deux zones qui couvrent
    le héros ensemble comptent chacune une fois, jamais plus. Le héros immobile,
    avec sa vie livrée (5), perd donc un carré à chaque frappe de la première
    phase, aux temps 15, 19, 23, 27 et 31 du morceau du boss (une frappe tous les
    4 temps, 1,6 s à 150 battements par minute), et tombe à la cinquième.
  
  Si le combat est suspendu à l'instant de la résolution, le coup est perdu. Aucune
  attaque ne retire son effet à un geste hors du temps.
- **La marche.** Le boss marche droit sur le héros à `vitesseDeMarche` (2 m/s), en
  secondes de jeu, jusqu'au contact des deux corps. Il marche tant qu'aucune
  attaque n'est annoncée ou en attente de sa résolution, qu'il n'est ni étourdi ni
  chancelant, et que le combat n'est pas suspendu. Son corps ne traverse pas les
  bords. Au pont, ses salves s'annoncent sans trou : la partition `salve@1
  salve@3`, sur un cycle de 4 et une annonce de 2, fait commencer chaque annonce à
  la frappe de la précédente. Il ne marche donc plus, et tire.
- **Les phases.** La part vidée, la section suivante est demandée au morceau une
  seule fois (« Le plan des sections »). Elle s'entend au premier début de mesure
  après la lecture plus la marge, et la phase entre à cet échantillon même.
  Pendant ce temps, le boss **chancelle**, et cela se voit sans le son : ses zones
  s'effacent, son corps penche de `inclinaisonDuChancellement` (18°) en
  `tempsDeLInclinaison` d'un temps (0,5), lus sur l'horloge audio, et la part vidée
  s'éteint sur la barre. La suivante s'allume à l'entrée de sa phase, et le boss se
  redresse. Aucune phase n'est sautée, et il ne tombe qu'au final.
- **Endurci.** Le boss engagé par la porte de la run sous « ennemis endurcis »
  (« Les contraintes ») part avec chaque phase endurcie du facteur de la run
  (`ControleDuBoss.Engager(facteurDeVie)`, `CombatDuBoss`) : 250 / 300 / 200 / 350
  → 375 / 450 / 300 / 525 points pour le premier boss, 300 / 350 / 250 / 400 →
  450 / 525 / 375 / 600 pour le sonneur. Le boss engagé par son cercle, sans run,
  garde toujours la vie du plan. Ses coups, ses temps, ses annonces et son répit ne
  changent pas.
- **La barre** (`BarreDuBoss`). Quatre parts côte à côte en bas au milieu de
  l'écran, chacune à la mesure de sa vie :
  - leurs largeurs se partagent `largeurDeLaBarre` moins les écarts ;
  - la part entendue est allumée et se vide depuis la droite de ce qu'elle perd,
    rapporté à la vie de sa phase au départ du combat (`CombatDuBoss.VieDeLaPhase`) :
    une phase endurcie part pleine et est à moitié vide à mi-vie ;
  - les autres sont éteintes, dans les couleurs froides des réglages ;
  - la barre ne se voit que pendant le combat ;
  - son rectangle (`BarreDuBoss.Rectangle`) se calcule de ses réglages, et la salle
    le déclare aux repères au bord et aux mots pendant le combat ;
  - le boss hors de l'écran a son repère au bord.
- **Les écrans pendant le combat.** Le bandeau dit « Boss » seul, et le panneau
  des commandes se replie en sa rangée, comme pendant une run (« Les légendes
  de l'arène »). Le héros tombé, l'écran de mort dit « Au boss » à la place de la
  salle (« La mort et la relance »).
- **La chute.** La dernière part vidée, le boss tombe :
  - ses zones s'effacent, son corps disparaît et ne se touche plus ;
  - la barre, le bandeau et le panneau se taisent ;
  - l'écran de fin s'ouvre en « Boss vaincu » (« L'écran de fin »), sur la durée du
    combat : les échantillons du morceau du boss joués depuis l'entrée, sans ceux
    passés combat suspendu, jusqu'à la chute.
- **La relance** (« Repartir », ou la relance après une mort). Elle remet le boss
  avant la salle : son corps et ses zones sont retirés, le morceau du lieu choisi
  revient (celui des salles à la fonderie, celui des Orgues aux Orgues), plus aucun
  boss n'est engagé, et son cercle se revoit, vers le boss du lieu. La salle rend alors son cercle de départ. Les deux cercles et le
  morceau du lieu sont là en moins de cinq secondes, changement de morceau
  compris.
- **L'habillage.** Le Studio habille chaque boss par son nom au catalogue
  (`HabilleurStudio`), comme un ennemi : le premier sous `ennemi:boss`, le sonneur
  sous `ennemi:sonneur` ; ses formes simples s'éteignent sous le modèle. Aujourd'hui `assets/catalogue.json` est vide, et il reste fait de formes
  simples.

**À revoir à la démo.** Plusieurs choix ont été pris pour que le combat se joue,
et sont à revoir manette en main :
- **les disques lus comme des rayons** : « un disque de 2,6 m » et « un disque de
  5 m » sont pris comme des rayons, comme le `rayonDeLaZone` des ennemis ;
- **tous les chiffres** du corps, des zones, des notes, de la marche, du
  chancellement et de la barre (« Les réglages du boss en scène ») ;
- **la salve**, qui part du bord du corps (1,8 m devant le boss) ;
- **le répit**, qui fait tomber le premier coup au temps 15 et non au temps 11 : la
  frappe du temps 11 aurait demandé une annonce au temps 9, avant la fin du répit ;
- **les dégâts** : la frappe et la salve retirent un carré, l'onde deux, comme le
  lourd parmi les ennemis. Un héros immobile tombe en cinq frappes, 6,4 s après
  la première ; la phrase de la Vie dit « chaque coup reçu éteint des carrés » ;
- **le mot « boss » dans une petite fenêtre** : il évite le panneau des commandes
  entier, prouvé aux quatre tailles d'écran (de 1280 × 720 à 1920 × 1080). Dans
  une fenêtre plus petite, le panneau prend plus de place et le mot se cache plus
  souvent, là où il se montrait avant.

### Les preuves du boss en scène

Les tests EditMode `Larsen.Tests`, joués par le passage du PC. Ils se jouent dans
l'arène du boss montée loin de l'arène (`BossEnSceneEnEssai`) : un vrai héros, le
morceau sur une horloge audio qui avance par tampons entiers ou se pose à
l'échantillon près, le combo, la salle, la run du jeu, le boss livré.

- `BossEnSceneTests` :
  - **deux cents attaques dans chaque phase**, à 48 000 Hz par tampons de 256 et à
    44 100 Hz par tampons de 512, lues à des images irrégulières de 7 à 33 ms. On
    atteint chaque phase en vidant d'un coup la part d'avant. Chaque attaque frappe
    sur un temps de la partition de sa phase, compté depuis la mesure où sa section
    a commencé, et s'annonce ses temps entiers. Sa zone apparaît au plus une image
    et un tampon après le début de l'annonce, jamais avant, et elle est pleine à la
    frappe. Chaque phase joue chacune de ses attaques, et l'épreuve du cœur ne
    trouve aucune faute dans le récit ;
  - un relevé vide, une frappe décalée d'un temps, une annonce raccourcie, une zone
    vue trop tôt ou trop tard, une zone vide à la frappe sont vus ;
  - **le répit** : aucun coup avant le temps 12, et le premier tombe dans le cycle
    qui suit ; la même scène avec un répit de trois temps dans la donnée frappe trop
    tôt, et le contrôle le voit ;
  - la frappe et la salve visent le héros au début de l'annonce, puis ne bougent
    plus quand il bouge, et le trait de la salve sonne ; l'onde est centrée sur le
    boss ;
  - le cercle du boss se voit au rayon et à la matière du cercle de départ. Y entrer
    le cache, change de morceau et retire le cercle de départ, qui n'ouvre plus la
    salle ni ne lance la run, jusqu'à la remise de la salle. La run partie cache le
    cercle du boss, qui ne lance plus rien ;
  - le morceau du boss suit l'intensité du combat : à l'entrée du boss puis à sa
    première phase, le plan ne veut que les couches que l'intensité ouvre (ou la
    première si le héros est tombé), alors que l'intensité montée avant l'entrée
    en ouvre plus d'une, et le contrôle sait échouer ;
  - seules les zones portent la matière du danger : ni le corps, ni le cercle ;
  - le boss marche à sa vitesse et s'arrête au contact, aux peaux des deux corps
    près.
- `CoupsDuBossTests`, le héros immobile dans la zone :
  - avec sa vie livrée, à 48 000 et 44 100 Hz, par tampons de 256, 512 et 1 024,
    à des images de 7 à 33 ms, et avec une image de 2 s qui couvre une frappe et
    sa résolution : après chaque coup « touché », la vie baisse exactement des
    dégâts de son attaque ; le héros compte autant de coups reçus que de coups
    touchés et ne perd rien d'autre ; les carrés tombent aux frappes que le plan
    donne après le répit (la fin du répit, la partition de la première phase,
    les annonces et les dégâts, jamais un chiffre du test), jusqu'à la chute ;
  - l'onde touchée retire ses dégâts une fois ; au final, deux zones qui couvrent
    le héros ensemble se résolvent chacune une fois ;
  - un relevé sans coup touché, un coup compté deux fois, une frappe qui retire
    deux carrés, un coup reçu en trop et un carré décalé d'un temps sont vus.
- `PhasesDuBossTests` :
  - une part vidée demande la section suivante une seule fois, quels que soient les
    coups suivants ;
  - la phase change à la première image dont l'échantillon atteint le changement du
    plan des sections, et jamais avant. Le premier échantillon de la mesure
    d'entrée lui est égal, à 0 échantillon d'écart, pour chaque phase, à trois
    réglages de l'horloge ;
  - un coup du héros porté à l'image du changement, avant celle du boss, mord sur
    la nouvelle part ;
  - sous des coups qui vident chaque part, aucune phase n'est sautée et le boss ne
    tombe qu'au final ;
  - un combat joué, pause comprise, se raconte sans faute pour l'épreuve du cœur. La
    pause efface les zones et ne compte pas dans la durée. Le chancellement efface
    les zones et penche le corps de son angle. Tombé, le boss disparaît, et la durée
    s'arrête ;
  - la remise retire le boss et revient au morceau des salles.
- `DefenseTests.FaceAuBoss` : sur une horloge posée à l'échantillon près, pour la
  frappe, la salve et l'onde, le héros posé dans la zone :
  - la parade sur le temps renvoie : le boss perd 40 points, est étourdi jusqu'à la
    frappe plus 2 temps, et s'éclaire ;
  - la parade au demi-temps bloque, sans blesser ni étourdir ;
  - un dash court sur le temps traverse sans faire sortir le corps de la zone.
  
  Le boss passe après le héros à chaque image.
- `SilhouettesTests`, `TroisEnnemisTests`, `ReglesDuHerosTests` (« Les réglages du
  boss en scène »).
- `PlaceDeLaBarreDuBossTests` :
  - à 1280 × 720 et à 1600 × 900, la barre ne coupe aucun rectangle de l'interface
    et ne sort pas de l'écran. Une barre posée sur la Vie, hors de l'écran, ou jugée
    contre une liste vide est vue fautive ;
  - avec le boss, la liste des rectangles de l'interface est celle d'avant plus la
    barre ;
  - en combat, la barre :
    - est cachée avant l'entrée ;
    - a ses parts à la mesure des vies du plan ;
    - n'allume que la part entendue et la vide des coups ;
    - éteint la part au chancellement et allume la suivante à l'entrée de sa phase ;
    - se cache à la chute et à la remise ;
    - ses couleurs, pleine et entamée, ne sont pas de la famille du danger ;
  - le corps est repéré au bord ;
  - le mot « boss » a sa place depuis la place de départ du héros, et ne se voit que
    tant que le cercle se voit ;
  - le héros promené sur tout le sol de l'arène de départ, la caméra posée comme
    celle de la scène, aux quatre tailles d'écran (1280 × 720, 1600 × 900,
    1920 × 1080, 1280 × 800) : le mot « boss » ne coupe jamais le panneau des
    commandes entier ; la liste d'avant, qui ne portait que la rangée repliée, l'y pose à
    chaque taille ;
  - l'écran de fin s'ouvre en « Boss vaincu » et passe par la relance.
- `MannequinFaceAuBossTests`, dans la scène de la run (sur le fichier de run
  complet, dont la fonderie est celle du jeu) avec un mannequin relié au
  boss : il est là avant le combat ; à l'instant où le boss entre, par le cercle
  comme par la porte, à la fonderie comme aux Orgues, il ne se voit plus, ne se
  touche plus, et son nom non plus ; la relance le rend, son nom réécrit ; en
  salle, il reste. Rouge d'abord : un boss sans mannequin relié le laisse avec son
  nom, et le contrôle le voit.
- `BandeauDeLAreneTests`, `PanneauDesCommandesTests`, `RelanceTests`,
  `PlaceDesEcransDeLaRunTests`, `CouleurDuDangerTests`, `AreneTests`,
  `IntegrationStudioTests` : chacun dans sa section.
- `CaptureTests` : le groupe « boss » joue ses huit scénarios dans l'ordre où ils
  s'enchaînent, et le groupe « sonneur » ses six.

La capture `-larsenScenario boss`, regardée à l'œil : huit photos.
- « a-cercle » : les deux cercles et le mot « boss ».
- « a-mot-pres-du-panneau » : le héros vers la droite de l'arène, le mot « boss »
  entier à côté du panneau des commandes.
- « b-couplet » : une frappe à mi-annonce, la barre et le bandeau « Boss ».
- « c-refrain » : une onde à mi-annonce.
- « d-chancelle » : le boss penché, sans zone, la part du refrain éteinte.
- « e-pont » : une salve et son trait.
- « f-final » : deux zones ensemble.
- « g-vaincu » : « Boss vaincu », la durée du combat et le meilleur combo.

Chaque photo échoue si ce qu'elle montre n'est pas vrai. Le mannequin n'est jamais
caché à la main : il est sur les deux premières photos, et dès « b-couplet », chaque
photo échoue s'il se voit, ou son nom. Le chancellement est
photographié à la fin du refrain : après le final, le boss tombe.

La capture `-larsenScenario sonneur`, regardée à l'œil : six photos, jouées dans la
scène du jeu, les Orgues choisies par la run, le sonneur engagé par le cercle « boss ».
Le fichier du joueur y est un fichier neuf, hors du dépôt, que la dernière photo
supprime : aucune sauvegarde n'est écrite ni lue.
- « a-cercle » : sous la lumière des Orgues, le cercle « boss » et son mot, le héros à
  sa place de départ ; le mannequin est encore là.
- « b-battant » : le sonneur face au héros, un battant à mi-annonce (un disque de 2,2 m
  posé 5 m devant lui, sur le héros), la barre et le bandeau « Boss ».
- « c-glas » : un glas à mi-annonce, un grand disque centré sur le sonneur.
- « d-volee » : le refrain, une volée et son trait, la lumière à la teinte du refrain.
- « e-chancelle » : le sonneur penché, sans zone, la part du refrain éteinte.
- « f-vaincu » : « Boss vaincu », la durée du combat et le meilleur combo.

Chaque photo échoue si ce qu'elle montre n'est pas vrai. « a-cercle » échoue si le boss
choisi n'est pas celui des Orgues (`BossDesOrgues`), si l'ambiance ou la lumière n'est
pas celle des Orgues ou son fondu pas fini, ou si le héros, le cercle ou le mot sort de
l'image. Dès « b-battant », chaque photo échoue si le mannequin se voit, ou son nom, si
le boss engagé n'est pas le sonneur, ou si le sonneur, le héros ou le centre de la zone
sort de l'image. Chaque zone photographiée (battant, glas, volée) échoue si elle n'a pas
la forme de ses réglages : sa forme, son rayon ou sa longueur et sa largeur, son centre
à son avancée devant le sonneur vers le héros (le glas est centré sur lui), son trait.
« d-volee » échoue si la lumière n'a pas la teinte du refrain, son fondu fini. Le
chancellement est photographié à la fin du refrain, comme pour le premier boss.
`CaptureTests` garde l'ordre du groupe « sonneur ».

### Le sonneur

Le boss des Orgues, « le sonneur », est au bout de leur run et derrière le cercle
« boss » quand les Orgues sont choisies : le catalogue des ennemis le porte parmi ses
autres boss, la scène le relie au contrôle du boss, et le fichier de run complet,
gardé hors du build, le nomme aux Orgues (« Le boss en scène », « Le fichier de run
du jeu »). Le fichier de run du jeu n'a que la fonderie : dans le build, le sonneur
ne se joue pas, et son code reste, avec ses tests, joués sur le fichier complet.
Son combat est celui du cœur, sans règle nouvelle. Son fichier de boss est
`unity/Assets/Larsen/Boss/BossDesOrgues.txt`, au même format que celui du premier
boss et lu par le même cœur, avec les sections de son morceau et les attaques de ses
réglages. Ses réglages en scène sont `unity/Assets/Larsen/Boss/ReglagesDuSonneur.asset`,
du type des réglages du boss ; son morceau est `MorceauDuSonneur.asset` (« Le morceau
du sonneur »).

Il a quatre phases, une par section de son morceau, et 1 300 points de vie contre
1 100 pour le premier boss. Ses trois attaques ne sont pas celles du premier boss, et
elles jouent « dedans, dehors » :

- le **glas** frappe large autour de lui (un disque de 4,5 m centré sur lui, 2 de vie)
  et oblige à sortir ;
- le **battant** tombe loin devant lui (un disque de 2,2 m posé 5 m devant, son bord
  proche à 2,8 m du centre, au-delà du corps de 1,5 m) et ramène au contact, où il ne
  touche pas ;
- la **volée** balaie un large couloir (16 m sur 3 m depuis le bord de son corps, trait
  au contretemps).

Chaque attaque a sa note, qu'aucun ennemi ni le premier boss ne porte : 330, 988 et
73 Hz, au partiel de cloche. Sa silhouette est haute et étroite, en formes simples :
une longue robe en cylindre, un buste plus étroit, une tête en cloche avec sa lèvre,
un battant pendu devant ; on ne la confond ni avec le premier boss ni avec un
ennemi. Son type au catalogue sera `sonneur`, celui par lequel le Studio l'habillera
(`ennemi:sonneur`) ; son nom à l'écran, « le sonneur ». Les couleurs de sa barre sont
froides (sarcelle), jamais celle du danger. Aucune attaque ne retire son effet à un
geste hors du temps ; tout coup frappe sur un temps entier et s'annonce ses temps
entiers avant : le battant et la volée deux temps, le glas quatre.

**À revoir manette en main**, maintenant que le sonneur se joue dans l'arène : tous
ses chiffres ; le jeu « dedans, dehors » du glas et du battant ; le tempo de 125 ; le
nom ; ses poses (« Les réglages des corps »), des valeurs de départ.

**À revoir à la démo** : le mannequin, qui reste dans les salles de la run et ne se
retire que face au boss ; la run des Orgues, plus longue en secondes que celle de la
fonderie puisque leur temps est plus long.

**Ce que le propriétaire essaie manette en main.** À la borne, il choisit les Orgues,
entre dans le cercle « boss » et affronte le sonneur : le mannequin et son nom
disparaissent, rien ne le frappe avant douze temps. Puis, d'un trait, il entre dans le
cercle de la run, joue les douze salles et leurs haltes, passe la porte « boss » et
bat le sonneur au bout. Il dit si le tempo plus lent change sa façon de frapper, si
les phases s'entendent, si le glas et le battant le font bouger dedans puis dehors, et
si la run paraît trop longue à ce tempo.

Ses preuves :

- `dotnet run --project coeur/Larsen.Coeur.Releve -- boss unity/Assets/Larsen/Boss/BossDesOrgues.txt`
  sort 0 : les quatre phases entrent aux temps 0, 28, 56 et 80, chaque section est
  demandée une fois, le boss tombe au temps 106, aucune faute ; le même fichier avec
  un coup hors de son cycle sort 2.
- Les tests EditMode `SonneurTests` : le fichier lu avec les sections et les attaques,
  un glas renommé ou un morceau sans pont refusé à sa ligne ; les réglages sans faute,
  la forme de chaque attaque ; les notes ; les couleurs ; la silhouette, chacun avec
  son rouge.
- `MorceauDuSonneurTests`, et `ReglesDuSonneurTests` pour les trois tableaux
  ci-dessous.
- `SonneurEnSceneTests` (avec sa variante `Endurci`), le sonneur joué en scène aux
  Orgues, sur le fichier de run complet gardé hors du build, son combat celui du
  cœur sans règle nouvelle. Chaque contrôle a son rouge :
  - son plan est accepté avec les sections de son morceau et les attaques de ses
    réglages ;
  - un héros immobile n'est frappé qu'à la première frappe que le plan permet après
    le répit, tirée de `FinDuRepit`, de la partition du couplet et des annonces,
    jamais avant 12 temps ; un répit de trois temps dans la donnée frappe trop tôt,
    et le contrôle le voit ;
  - chaque zone (battant, volée et son trait, glas centré sur lui) a la forme de ses
    réglages ;
  - les quatre phases passent dans l'ordre, chaque section suivante demandée une
    seule fois, et il ne tombe qu'au final ;
  - engagé par la porte sous « ennemis endurcis », chaque part vaut sa vie fois le
    facteur de la run, et la barre suit ces vies ;
  - le coup reçu retient « le sonneur », et l'écran de mort dit « Au boss » ;
  - l'ambiance est celle du boss des Orgues, à la teinte de la section entendue.
- `AmbianceDesOrguesTests` : une teinte par section du morceau du sonneur, le
  compte lu dans son asset.

### Les chiffres du sonneur

Ces chiffres vivent dans `unity/Assets/Larsen/Boss/BossDesOrgues.txt`, et un test
garde ce tableau égal au fichier.

| réglage | clé | valeur |
|---|---|---|
| annonce du battant | `attaque battant` | 2 temps |
| annonce de la volée | `attaque volee` | 2 temps |
| annonce du glas | `attaque glas` | 4 temps |
| points d'un coup renvoyé | `renvoi` | 40 points |
| étourdissement d'un coup renvoyé | `etourdissement` | 2 temps |
| vie du couplet | `couplet vie` | 300 points |
| cycle du couplet | `couplet cycle` | 8 temps |
| partition du couplet | `couplet coups` | `battant@3 glas@7` |
| vie du refrain | `refrain vie` | 350 points |
| cycle du refrain | `refrain cycle` | 8 temps |
| partition du refrain | `refrain coups` | `battant@1 volee@3 battant@5 glas@7` |
| vie du pont | `pont vie` | 250 points |
| cycle du pont | `pont cycle` | 4 temps |
| partition du pont | `pont coups` | `volee@1 battant@3` |
| vie du final | `final vie` | 400 points |
| cycle du final | `final cycle` | 8 temps |
| partition du final | `final coups` | `battant@1 volee@2 battant@3 glas@5 volee@6 battant@7` |

Les phases se jouent dans l'ordre du tableau : couplet, refrain, pont, final.

### Les réglages du sonneur en scène

Ces chiffres vivent dans `unity/Assets/Larsen/Boss/ReglagesDuSonneur.asset`, et un
test garde ce tableau égal à l'asset. Un champ à 0 est sans objet pour sa forme : un
couloir n'a pas de rayon, un disque n'a ni longueur ni largeur, un coup qui ne part
pas en avance n'a pas de trait ; une avancée de 0 centre la zone sur le boss. Les
chiffres de l'éclair, des zones et de la barre sont ceux du premier boss ; le trait
de la volée et le corps sont ceux du sonneur, plus haut et plus étroit.

| réglage | champ | valeur |
|---|---|---|
| nom au catalogue | `type` | `sonneur` |
| nom à l'écran | `nomALEcran` | `le sonneur` |
| vitesse de marche | `vitesseDeMarche` | 1,6 m/s |
| nom de la première attaque | `attaques[0].nom` | `battant` |
| forme du battant | `attaques[0].formeDeLaZone` | `disque` |
| rayon du battant | `attaques[0].rayonDeLaZone` | 2,2 m |
| avancée du battant | `attaques[0].avanceeDeLaZone` | 5 m devant le sonneur |
| longueur du battant | `attaques[0].longueurDeLaZone` | 0 (sans objet) |
| largeur du battant | `attaques[0].largeurDeLaZone` | 0 (sans objet) |
| avance du départ du battant | `attaques[0].avanceDuDepart` | 0 (sans objet) |
| dégâts du battant | `attaques[0].degatsDuCoup` | 1 de vie |
| note du battant | `attaques[0].frequenceDuSon` | 330 Hz |
| partiel de la note du battant | `attaques[0].rapportDuPartielDuSon` | 2,76 × la note |
| durée de la note du battant | `attaques[0].dureeDuSon` | 0,3 s |
| volume de la note du battant | `attaques[0].volumeDuSon` | 0,3 |
| nom de la deuxième attaque | `attaques[1].nom` | `volee` |
| forme de la volée | `attaques[1].formeDeLaZone` | `couloir` |
| rayon de la volée | `attaques[1].rayonDeLaZone` | 0 (sans objet) |
| avancée de la volée | `attaques[1].avanceeDeLaZone` | 1,5 m devant le sonneur, le bord de son corps |
| longueur de la volée | `attaques[1].longueurDeLaZone` | 16 m |
| largeur de la volée | `attaques[1].largeurDeLaZone` | 3 m |
| avance du départ de la volée | `attaques[1].avanceDuDepart` | 0,5 d'un temps : le contretemps |
| dégâts de la volée | `attaques[1].degatsDuCoup` | 1 de vie |
| note de la volée | `attaques[1].frequenceDuSon` | 988 Hz |
| partiel de la note de la volée | `attaques[1].rapportDuPartielDuSon` | 2,4 × la note |
| durée de la note de la volée | `attaques[1].dureeDuSon` | 0,09 s |
| volume de la note de la volée | `attaques[1].volumeDuSon` | 0,2 |
| nom de la troisième attaque | `attaques[2].nom` | `glas` |
| forme du glas | `attaques[2].formeDeLaZone` | `disque` |
| rayon du glas | `attaques[2].rayonDeLaZone` | 4,5 m |
| avancée du glas | `attaques[2].avanceeDeLaZone` | 0 : centré sur le sonneur |
| longueur du glas | `attaques[2].longueurDeLaZone` | 0 (sans objet) |
| largeur du glas | `attaques[2].largeurDeLaZone` | 0 (sans objet) |
| avance du départ du glas | `attaques[2].avanceDuDepart` | 0 (sans objet) |
| dégâts du glas | `attaques[2].degatsDuCoup` | 2 de vie |
| note du glas | `attaques[2].frequenceDuSon` | 73 Hz |
| partiel de la note du glas | `attaques[2].rapportDuPartielDuSon` | 2,76 × la note |
| durée de la note du glas | `attaques[2].dureeDuSon` | 0,9 s |
| volume de la note du glas | `attaques[2].volumeDuSon` | 0,45 |
| durée de l'éclair | `dureeDeLEclair` | 0,15 s |
| inclinaison du chancellement | `inclinaisonDuChancellement` | 18 degrés |
| temps pour pencher | `tempsDeLInclinaison` | 0,5 d'un temps |
| hauteur des zones | `hauteurDeLaZone` | 0,03 m |
| épaisseur du contour des zones | `epaisseurDuContour` | 0,1 m |
| segments d'une zone | `segmentsDeLaZone` | 72 |
| rayon du trait de la volée | `rayonDuTrait` | 1,1 m |
| rayon du corps | `rayonDuCorps` | 1,5 m |
| hauteur du corps | `hauteurDuCorps` | 4,2 m |
| largeur de la barre | `largeurDeLaBarre` | 440 pixels |
| hauteur de la barre | `hauteurDeLaBarre` | 18 pixels |
| du bas de l'écran à la barre | `margeDeLaBarre` | 24 pixels |
| écart entre deux parts de la barre | `ecartEntreLesParts` | 6 pixels |

Les notes des trois attaques ne sont ni celles des ennemis (220, 880 et 82 Hz) ni
celles du premier boss (147, 1175 et 49 Hz).

### Ce que le propriétaire essaie manette en main

- Entrer dans le cercle « boss » et le battre.
- Entrer dans le cercle « boss » et ne plus bouger : à chaque disque qui se
  remplit puis frappe, un carré s'éteint, un seul ; cinq frappes, quatre temps
  l'une après l'autre, font tomber le héros. L'écran dit « Tombé », « Au boss »,
  et le bouton « » Repartir ».
- Marcher vers la droite de l'arène avant la run : le mot « boss » reste entier à
  côté du panneau des commandes, ou se cache, sans jamais passer dessous.
- Sentir chaque phase arriver avec la musique, et savoir, au son et à la zone,
  laquelle de ses attaques vient.
- Que chaque coup du boss se voie venir assez tôt pour être paré sur le temps,
  qu'une onde de quatre temps se distingue d'une frappe de deux, et que la salve
  se lise à son trait.
- Que le passage d'une section à l'autre se sente comme un palier du combat, et
  que le chancellement laisse respirer sans ennuyer.
- Que 1 100 points se vident en un combat qui tient dans le morceau sans traîner.
- Tomber, et se retrouver devant les deux cercles, le morceau du lieu revenu,
  en moins de cinq secondes.

## Le combo

Le combo compte les gestes justes de suite. Le tempo récompense : un geste hors du temps ne retire rien. Le
combo n'ouvre aucune couche du morceau : l'intensité du combat les pilote (« L'intensité et les couches »).
Ce que le combo devient reste au propriétaire.

**Le combo**

- Il monte d'un par geste pressé sur le temps : l'attaque, le dash ou la
  parade, quand l'action est acceptée et jugée sur le temps (« Le jugement du
  temps »).
- Il ne dépasse pas `comboMaximal`. Au maximum, un geste juste ne fait plus
  monter le combo, mais repousse toujours l'érosion.
- Un geste hors du temps ne change rien : il n'ajoute ni ne retire, et ne
  repousse pas l'érosion.
- Un coup reçu retire `chuteSurUnCoup`, sans descendre sous zéro. Il ne change
  pas le délai de l'érosion.
- **L'érosion se lit en temps du morceau.** Soit R l'indice du temps du dernier
  geste juste. Quand le morceau atteint le temps T sur l'horloge audio,
  l'érosion totale depuis R vaut max(0, T − R − `tempsAvantLErosion`) ×
  `erosionParTemps`, sans que le combo descende sous zéro.
  - Elle dépend du temps atteint, jamais du nombre d'images : le compte est le
    même quelle que soit leur cadence.
  - **Un geste juste se compte au temps atteint à son échantillon.** L'érosion
    due à ce temps passe d'abord, puis le geste ajoute un : le combo ne dépend
    pas de ce qu'une image a lu ou non avant la pression, ni de l'ordre des
    objets à l'image. Pressé juste avant le premier temps érodé (rapporté à ce
    temps, pas encore atteint), il ne doit pas l'érosion de ce temps et gagne
    un ; pressé juste après, il la doit, puis gagne un. Autour de ce temps,
    deux gestes justes ne valent donc pas tout à fait pareil : c'est à revoir
    manette en main.
  - Une lecture qui recule ne rend rien.
  - Sans morceau qui joue, aucun geste n'est jugé, donc rien ne monte ; avant le
    premier échantillon du morceau, rien ne s'érode.
  - Le morceau se recale sur la musique entendue avant que le combo lise son
    temps, quel que soit l'ordre des objets à l'image.
  - **Le combat suspendu ne coûte rien.** Les temps du morceau qui passent
    tant que le combat du héros est suspendu (la pause ouverte, le héros tombé)
    ne comptent pas dans l'érosion : `ComboDuHeros` les retire des temps qu'il
    donne au cœur. À la reprise, le combo vaut ce qu'il valait, et le délai de
    l'érosion reprend où il en était, au temps près (la suspension se lit à
    l'image). Une pause plus longue qu'une demi-boucle, qui laisse l'horloge en
    avance de boucles entières, ne coûte donc rien non plus.
  - **La halte ne coûte rien non plus.** Les temps passés à la halte d'une run
    (« La run en scène ») ne comptent pas dans l'érosion, comme sous la pause :
    `ComboDuHeros` lit la run et les retire de même. Un geste sur le temps n'y
    fait pas monter le combo, puisque ses temps ne comptent pas. La porte
    passée, l'érosion reprend au plus noir de son passage (« La run en scène »),
    sur le délai qui restait, au temps près. Le morceau ne s'arrête pas.
  - **Le morceau qui change** (le boss, le retour au lieu) : le combo garde sa
    valeur, et le délai de l'érosion repart entier du temps 0 du nouveau
    morceau.
  - **Limite connue** : la perte de focus de la fenêtre arrête le jeu sans
    suspendre le combat ; ses temps comptent encore dans l'érosion.
- Des règles sont refusées à la construction : une chute, un délai, un pas
  d'érosion ou un maximum inférieur à 1.
- Le code vit dans le cœur (`Combo`, `ReglesDuCombo`) et dans `ComboDuHeros`.

**Le compteur**

- Un petit nombre au-dessus de la tête du héros, sur une toile fabriquée au
  démarrage.
- Caché tant que le combo vaut 0, et caché aussi quand le héros est derrière la
  caméra.
- Il se pose au point d'écran du héros, `hauteurDuCompteur` au-dessus de son
  pivot, plus `decalageDuCompteur` pixels.
- Sa couleur, `couleurDuCompteur`, est un blanc bleuté, froid, jamais celle du
  danger.
- Le nombre porte son mot : « combo », sur la même ligne, juste après le nombre,
  à la largeur du nombre écrit plus `ecartDuMotCombo` pixels. Il se décale donc
  quand le nombre prend un chiffre de plus. Il est de la taille
  `tailleDuMotCombo` et de la couleur froide `couleurDuMotCombo`. Il se cache
  avec le nombre : à combo nul, et quand le héros est derrière la caméra.

**La rangée fixe du combo**

- Une troisième rangée dans le coin haut gauche, sous la Vie et l'Ultime, sur
  la toile du compteur. Elle est toujours là, même à combo nul : « Combo 0 ».
- Elle commence à `margeDeLaJauge` (des réglages du héros), `ecartSousLUltime`
  pixels sous le bas de la jauge de l'ultime. Elle tient sur une ligne de
  `hauteurDeLaRangeeDuCombo` pixels de haut. Le rectangle de chacun de ses
  éléments se calcule des réglages, jamais du texte mesuré, et aucun ne passe
  sur un autre qui se montre avec lui.
- La ligne dit, de gauche à droite :
  - « Combo n », dans `largeurDuTexteDuCombo` pixels ;
  - à combo non nul, tant qu'il reste des temps avant l'érosion : « · retombe
    dans » (dans `largeurDuMotRetombe` pixels), les marques, puis « temps »
    (dans `largeurDuMotTemps` pixels), chaque mot à `ecartDesMotsDuDelai`
    pixels des marques. Il y a `tempsAvantLErosion` marques carrées, une par
    temps du délai de l'érosion. Autant sont allumées qu'il reste de temps
    avant que l'érosion retire son premier pas, comme le cœur les compte
    (`Combo`), au dernier temps de combat que le combo du héros a lu. Toutes
    s'allument sur un geste juste ; une s'éteint à chaque temps sans geste
    juste. Le combat suspendu ne les fait pas bouger. Exemple : « Combo 1 ·
    retombe dans ■■■■ temps » ;
  - à combo non nul, les marques toutes éteintes : « · retombe : −e par
    temps », e étant `erosionParTemps`, dans `largeurDeLErosion` pixels, à la
    place des marques et de leurs mots, qui se cachent. Le combo descend alors
    d'`erosionParTemps` par temps ;
  - à combo nul : rien d'autre que « Combo 0 », ni mot ni marque, puisqu'il
    n'y a rien à perdre.
- La rangée ne parle d'aucune couche : le combo n'en ouvre pas.
- Aucune règle du combo ne change : la rangée montre ce que le combo fait déjà.
- Ses couleurs (`couleurDuTexteDuCombo`, `couleurDesMotsDuDelai`,
  `couleurDUneMarqueAllumee`, `couleurDUneMarqueEteinte`) sont froides, jamais
  celle du danger. Les mots du délai et de l'érosion sont de la taille
  `tailleDesMotsDuDelai`.

## L'intensité et les couches

L'intensité dit combien le combat chauffe ; plus elle monte, plus le morceau
ouvre de couches : la basse entre, puis les guitares, puis les chœurs. Quand le
combat se calme, elles ressortent une à une. Elle ne lit ni le tempo ni ce que
le héros porte : sur le temps ou hors du temps, un coup compte pareil, et un
objet équipé ne change rien à ce qu'on entend.

**L'intensité**

- Un compte de 0 à `intensiteMaximale`, tenu dans le cœur (`Intensite`,
  `ReglesDeLIntensite`) et lu sur l'horloge audio ; `ComboDuHeros` le porte en
  scène.
- Il monte, sans dépasser `intensiteMaximale` :
  - de `parCibleTouchee` par cible qu'un coup du héros touche (l'attaque, la
    spéciale, l'ultime) : un coup qui touche trois ennemis compte trois fois ;
  - de `parCoupBloque` par coup ennemi bloqué ;
  - de `parCoupRenvoye` par coup ennemi renvoyé ;
  - de `parEnnemiTombe` par ennemi abattu, d'un coup porté ou renvoyé ; le boss
    vaincu compte comme un ennemi tombé ;
  - de `parCoupRecu` par coup que le héros reçoit.
- **Le mannequin ne compte pas** : le frapper n'ouvre aucune couche.
- **Le tempo n'y entre pas** : un coup pressé hors du temps compte comme un
  coup sur le temps.
- Les événements viennent du héros (`ControleDuHeros`) : chaque cible touchée
  (`UneCibleEstTouchee`), chaque cible qu'un coup porté ou renvoyé vient de
  rendre intouchable (`UneCibleEstAbattue`), chaque coup bloqué ou renvoyé
  (`UnImpactEstRendu`), chaque coup reçu (`UnCoupEstRecu`).
- **La retombée se lit en temps du morceau.** Soit R l'indice du temps du
  dernier événement. Quand le morceau atteint le temps T, la retombée totale
  depuis R vaut max(0, T − R − `tempsAvantLaRetombee`) × `retombeeParTemps`,
  sans que l'intensité descende sous zéro.
  - Elle dépend du temps atteint, jamais du nombre d'images.
  - Un événement se compte au temps atteint à son échantillon : la retombée
    due à ce temps passe d'abord, puis son gain s'ajoute, et le délai repart de
    ce temps. Un événement rapporté à un temps plus ancien que le dernier ne
    recule pas le délai.
  - Une lecture répétée ou qui recule ne retire rien.
  - Sans morceau qui joue, ou avant son premier échantillon, aucun événement
    ne se compte.
- Depuis le maximum, sans rien de plus, il ne reste que la première couche
  après `tempsAvantLaRetombee` + ⌈(`intensiteMaximale` − `seuils[1]` + 1) /
  `retombeeParTemps`⌉ temps : 15 avec les réglages livrés. Elle s'entend au
  premier début de mesure qui suit.
- **La pause la fige.** Les temps passés combat suspendu (la pause ouverte, le
  héros tombé) ne comptent pas, comme pour le combo.
- **À la halte, elle retombe d'elle-même** : ses temps comptent, au contraire
  du combo.
- **Le héros tombé ramène la première couche**, quelle que soit l'intensité.
- **La salle nettoyée la ramène à 0**, à l'image du nettoyage, quand un ennemi
  est tombé depuis son ouverture (pas la halte : « Les salles », « La salle en
  scène »). Les couches sortent au premier début de mesure qui suit, par la
  règle des couches : le morceau retombe à sa première couche à la mesure
  suivante, sans attendre la retombée.
- **La relance la remet à 0** (« La mort et la relance »).
- **Le morceau qui change** (le boss, le retour au lieu) : l'intensité garde
  sa valeur, et le délai de la retombée repart entier du temps 0 du nouveau
  morceau. Le morceau du boss suit la même intensité.
- **Le butin ne touche pas la musique** : ce que le héros porte, équipe,
  achète ou garde ne change ni l'intensité ni les couches.

**Les seuils**

- Les couches ouvertes valent le nombre de seuils que l'intensité atteint
  (seuil ≤ intensité), bornées aux couches du morceau. Les quatre couches du
  morceau sont toujours disponibles.
- Le premier seuil vaut 0 : la première couche joue toujours. Les couches
  s'ouvrent donc dans l'ordre et se referment dans l'ordre inverse.
- Des règles sont refusées à la construction : des seuils absents, vides, dont
  le premier n'est pas 0, ou qui ne montent pas strictement ; un maximum sous
  le dernier seuil, dont la couche ne s'ouvrirait jamais ; un gain négatif ; un
  délai ou une retombée inférieurs à 1.

**Le changement d'état au début de la mesure suivante**

- Une mesure fait `tempsParMesure` temps, et la première commence au temps 0. Le
  premier échantillon d'une mesure est le premier dont l'instant atteint son
  premier temps, comme l'horloge le compte.
- Quand les couches que l'intensité ouvre diffèrent de celles que le plan
  attend, le jeu les demande au plan (`CouchesDuMorceau.Vouloir`), avec
  l'échantillon qu'il lit sur l'horloge audio.
- Elles s'entendent au premier début de mesure **strictement après l'échantillon
  lu plus la marge**. La marge vaut `tamponsDAvance` tampons de mixage de la
  sortie d'Unity : c'est ce que le fil audio a pu déjà mixer.
- Une demande plus récente remplace un changement qui n'a pas encore pu être
  mixé. Une demande qui revient aux couches entendues l'annule.
- Ce qui a pu être mixé n'est jamais réécrit, même quand la lecture recule (un
  recalage de l'horloge).
- **Limite connue** : après un recalage qui recule (la reprise d'une pause), le
  plan garde le point le plus loin que le fil audio a pu mixer avant lui. Les
  demandes attendent le premier début de mesure après ce point, jusqu'à une
  demi-boucle plus tard (2 s avec la boucle de 8 temps), et sur la zone
  rejouée les gains suivent les changements déjà écrits. La correction viendra
  avec l'écran de pause.
- Sur une carte à liste de temps qui finit, rien ne se programme après sa
  dernière mesure.

**Le gain d'une couche**

- Chaque couche joue sur sa propre source. Son gain vaut 1 ouverte et 0 fermée.
- Il passe de l'un à l'autre en ligne droite sur `rampeDesCouches` secondes,
  arrondies en échantillons. La rampe part du premier échantillon de la mesure :
  le gain change dès cet échantillon, et pas avant.
- Il s'applique dans le fil audio (`OnAudioFilterRead`), trame par trame, chaque
  canal d'une trame par le même gain.
- Le premier échantillon d'un tampon vaut arrondi((dspTime − départ) ×
  fréquence), comme l'horloge du morceau.
- Le plan, la couche et le départ se transmettent d'un seul coup, au départ du
  morceau et à chaque recalage.
- **Limite connue** : à la reprise d'une pause, jusqu'au recalage de l'image
  suivante, les gains lisent encore l'ancien départ.

**Les quatre couches et leurs pistes**

| couche | ce qu'on entend | piste |
|---|---|---|
| 1 | les tambours et les chants | `percussions` |
| 2 | la basse | `basse` |
| 3 | les guitares | `reste` |
| 4 | les chœurs | `voix` |

- Le format est celui du dossier d'un morceau découpé (« Un morceau ») : quatre
  pistes de même longueur et de même fréquence, et leur carte.
- Un morceau déposé entre dans le projet par la commande d'éditeur de « Le
  morceau déposé », plus bas, et la donnée des salles le nomme. Ses quatre
  pistes jouent alors chacune sur sa source, **en stéréo, à leur fréquence**,
  telles que la découpe les a écrites. Elles sont coupées à la boucle du
  morceau (`BoucleDuMorceau`).
- Le chargeur refuse un morceau déposé, avec sa raison, dans ces cas :
  - une piste absente ;
  - des pistes de fréquences différentes, ou de longueurs différentes ;
  - une carte absente, refusée par le cœur (« La carte des temps »), ou qui
    liste ses temps : un morceau déposé est à tempo constant ;
  - une boucle sans mesure, ou un premier temps négatif ;
  - une boucle qui finit après la fin du morceau.
- Un morceau refusé, ou sans les réglages des couches, est dit au journal, et
  la synthèse joue à sa place.
- Sans morceau déposé, les quatre pistes sont de synthèse : quatre pistes mono
  à la fréquence de la sortie, et leur carte (`PistesDuMorceau`).
- La synthèse (`CouchesDeSynthese`) :
  - percussions : les tambours du morceau de synthèse, inchangés, plus un chant
    grave (onde triangle) sur le premier temps de chaque mesure ;
  - basse : une dent de scie sur chaque croche ;
  - guitares : un accord de dents de scie sur chaque temps, saturé puis écrêté ;
  - chœurs : une nappe de sinusoïdes par mesure, sous une arche nulle au début et
    à la fin.
- Une fondamentale par mesure, reprises en boucle. Une note sonne à la
  fondamentale fois son rapport.
- Chaque note commence sur un échantillon entier et tient dans sa place (la
  croche, le temps, la mesure, la boucle) : la boucle tourne sans couture.
- La somme des volumes (les trois tambours plus les quatre instruments) ne
  dépasse pas 1, ce qui borne la crête du mélange. Elle vaut 0,98 aujourd'hui.
- Une recette est refusée dans ces cas :
  - une boucle qui n'est pas un nombre entier de mesures ;
  - un temps d'un nombre impair d'échantillons ;
  - un nombre de fondamentales qui ne divise pas celui des mesures ;
  - une fréquence qui n'est pas sous la moitié de celle de la sortie ;
  - une note plus longue que sa place ;
  - un volume négatif ;
  - une saturation sous 1 ;
  - une somme des volumes au-delà de 1.
- Des couches refusées sont dites au journal, et le morceau joue ses tambours
  seuls : l'intensité monte et retombe, mais ne demande aucune couche.

**Le même échantillon**

- De synthèse, les quatre clips ont la longueur de la boucle des tambours (8
  temps, deux mesures).
- D'un morceau déposé, les quatre clips sont sa boucle :
  - Elle commence au **premier temps de la boucle**, le temps `premierTemps` de
    la carte (0 : le premier temps mesuré), à la trame où il tombe, arrondie
    vers le bas.
  - Elle dure `mesures` mesures de `tempsParMesure` temps (« Les réglages des
    couches »), comptés sur la carte. Sa longueur est arrondie à la trame, à
    la fréquence des pistes.
  - Le tempo et le décalage ne viennent que de `carte.txt` ; aucun chiffre du
    morceau n'est recopié dans le jeu.
  - L'horloge suit la carte de la boucle : le temps 0 est son premier temps.
    Elle a le tempo de la carte, et un décalage de moins d'une trame, celui de
    l'arrondi.
  - La boucle fait un nombre entier de mesures. À chaque tour, le temps que
    l'horloge annonce reste donc celui qu'on entend.
- Ils partent par le même `PlayScheduled(départ)` et ne s'arrêtent jamais : une
  couche se ferme par son gain, jamais en coupant sa source.
- Les tambours restent sur la source du morceau, sur laquelle l'horloge se
  recale. Les trois autres couches ont chacune un objet enfant, fabriqué au
  départ.
- Face au boss, son morceau de synthèse prend la place du morceau déposé. Au
  retour, le morceau déposé repart **au début de sa boucle**, `delaiDuDepart`
  plus loin, sur une horloge neuve, sur les couches que l'intensité voulait.

### Le morceau déposé

Le propriétaire produit le morceau du lieu. Il le dépose et le découpe sur le PC
(« Un morceau »), dans `musique/morceaux/<nom>/`. Une commande d'éditeur le fait
ensuite entrer dans le jeu. Le dossier contient `percussions.wav`, `basse.wav`,
`reste.wav`, `voix.wav` et `carte.txt`.

```powershell
# faire entrer un morceau découpé ; un nom seul se cherche dans musique/morceaux/
& $unity -batchmode -projectPath unity -executeMethod Larsen.MorceauxDeposes.Importer -larsenMorceau <nom|dossier> [-larsenPremierTemps <k>] [-larsenMesures <n>] -logFile $journal
# relever un dossier découpé, ou, sans -larsenMorceau, le morceau que jouent les salles
& $unity -batchmode -projectPath unity -executeMethod Larsen.MorceauxDeposes.Relever [-larsenMorceau <nom|dossier>] -logFile $journal
```

| code | ce qu'il dit |
|---|---|
| 0 | le morceau est accepté, ou aucun n'est déposé |
| 1 | le morceau est refusé ; le relevé dit pourquoi |
| 2 | un argument est faux : un dossier qui n'existe pas, un nombre qui n'est pas entier |

**L'import**

1. Le dossier est vérifié **avant toute copie**, par la vérification du jeu
   (« Les quatre couches et leurs pistes »). Elle est nourrie des en-têtes des
   WAV (PCM 16 bits ou flottant 32 bits) et du texte de la carte. Un WAV
   illisible est refusé avec sa raison. Un refus ne laisse rien dans le
   projet.
2. Accepté, le dossier est copié sous `unity/Assets/Larsen/Musique/Morceaux/<nom>/`.
   Un import précédent du même nom est remplacé en entier. Les `.wav` y vivent
   en LFS, comme ceux de `musique/`.
3. Chaque piste est réglée pour être jouée telle qu'elle est déposée :
   - sa fréquence gardée ;
   - ses canaux gardés, sans passer en mono ;
   - en PCM ;
   - décompressée au chargement, puisque le jeu y lit sa boucle ;
   - chargée avec la scène.
4. La donnée du morceau, `MorceauDepose.asset`, s'écrit à côté des pistes. Elle
   porte :
   - le nom ;
   - le premier temps de la boucle : 0, ou `-larsenPremierTemps` ;
   - le nombre de mesures : autant de mesures entières que le morceau en tient
     après ce temps, ou `-larsenMesures` ;
   - les quatre clips ;
   - la carte.
5. Les clips importés sont vérifiés de nouveau : canaux, longueur, fréquence et
   boucle doivent être ceux des en-têtes. Sinon le dossier est retiré, et le
   morceau refusé.
6. La donnée des salles, `unity/Assets/Larsen/Musique/Resources/MorceauDesSalles.asset`,
   nomme enfin le morceau (son champ `morceau`), et la commande imprime le
   relevé.

Le build suivant joue ce morceau dans les salles. On change la boucle en
retouchant `premierTemps` ou `mesures` dans la donnée du morceau.

**Le relevé**

- Il imprime une ligne par chose :
  - `morceau` : le nom ;
  - `dossier` ;
  - `tempo` : en battements par minute, avec l'instant du premier temps ;
  - `boucle` : le premier temps, les mesures et leurs temps, la durée en
    secondes, les trames ;
  - une ligne par piste : fréquence, canaux, trames et durée, ou « absente ».
- Il finit par « accepté », ou par « refusé : <raison> ».
- Sans `-larsenMorceau`, il relève le morceau que nomme la donnée des salles.
  Si elle est vide, il n'imprime que « aucun morceau déposé : la synthèse
  joue », et sort 0.

**La donnée des salles**

- Le jeu la lit dans `Resources` au démarrage du morceau (`Start` de
  `HorlogeDuMorceau`) : la scène n'en porte rien. Elle est livrée vide.
- Vide, la synthèse joue, et le journal le dit une fois : « MORCEAU : aucun
  morceau déposé : la synthèse joue ».

**À revoir le jour du dépôt** : le premier temps de la boucle, 0 au départ. Le
premier temps mesuré n'est pas toujours le premier temps d'une mesure.

### Les réglages des couches

Ces chiffres, ceux du combo, de son compteur, de l'intensité et des couches,
vivent dans `unity/Assets/Larsen/Musique/ReglagesDesCouches.asset`, et un test
garde ce tableau égal à l'asset. Ils sont à revoir manette en main, et se
retouchent en mode direct.

| réglage | champ | valeur |
|---|---|---|
| chute du combo sur un coup reçu | `chuteSurUnCoup` | 8 de combo |
| délai de l'érosion | `tempsAvantLErosion` | 4 temps |
| érosion par temps | `erosionParTemps` | 1 de combo par temps |
| combo le plus haut | `comboMaximal` | 24 de combo |
| intensité qui ouvre la couche 1 | `seuils[0]` | 0 d'intensité |
| intensité qui ouvre la couche 2 | `seuils[1]` | 4 d'intensité |
| intensité qui ouvre la couche 3 | `seuils[2]` | 10 d'intensité |
| intensité qui ouvre la couche 4 | `seuils[3]` | 18 d'intensité |
| intensité la plus haute | `intensiteMaximale` | 24 d'intensité |
| par cible touchée | `parCibleTouchee` | 1 d'intensité |
| par coup bloqué | `parCoupBloque` | 1 d'intensité |
| par coup renvoyé | `parCoupRenvoye` | 2 d'intensité |
| par ennemi tombé | `parEnnemiTombe` | 2 d'intensité |
| par coup reçu | `parCoupRecu` | 1 d'intensité |
| délai de la retombée | `tempsAvantLaRetombee` | 4 temps |
| retombée par temps | `retombeeParTemps` | 2 d'intensité par temps |
| taille du compteur | `tailleDuCompteur` | 28 points |
| hauteur du compteur | `hauteurDuCompteur` | 1,3 m au-dessus du pivot du héros |
| décalage du compteur, à droite | `decalageDuCompteur.x` | 24 pixels |
| décalage du compteur, en haut | `decalageDuCompteur.y` | 8 pixels |
| taille du mot « combo » | `tailleDuMotCombo` | 22 points |
| écart entre le nombre et le mot « combo » | `ecartDuMotCombo` | 8 pixels |
| taille de « Combo n » sur la rangée fixe | `tailleDuTexteDuCombo` | 18 points |
| largeur réservée à « Combo n » | `largeurDuTexteDuCombo` | 96 pixels |
| hauteur de la rangée fixe | `hauteurDeLaRangeeDuCombo` | 24 pixels |
| écart sous la jauge de l'ultime | `ecartSousLUltime` | 12 pixels |
| côté d'une marque du délai | `tailleDUneMarqueDuCombo` | 14 pixels |
| écart entre deux marques du délai | `ecartEntreLesMarquesDuCombo` | 6 pixels |
| taille des mots du délai et de l'érosion | `tailleDesMotsDuDelai` | 14 points |
| largeur réservée à « · retombe dans » | `largeurDuMotRetombe` | 110 pixels |
| largeur réservée à « temps » | `largeurDuMotTemps` | 48 pixels |
| largeur réservée à « · retombe : −e par temps » | `largeurDeLErosion` | 180 pixels |
| écart entre un mot du délai et les marques | `ecartDesMotsDuDelai` | 6 pixels |
| temps d'une mesure | `tempsParMesure` | 4 temps |
| rampe du gain | `rampeDesCouches` | 0,01 s |
| avance du fil audio | `tamponsDAvance` | 2 tampons de mixage |
| fondamentale de la mesure 1 | `fondamentales[0]` | 55 Hz |
| fondamentale de la mesure 2 | `fondamentales[1]` | 43,654 Hz |
| rapport du chant | `rapportDuChant` | 2 × la fondamentale |
| durée du chant | `dureeDuChant` | 0,9 s |
| volume du chant | `volumeDuChant` | 0,08 |
| rapport de la basse | `rapportDeLaBasse` | 1 × la fondamentale |
| durée de la basse | `dureeDeLaBasse` | 0,2 s |
| volume de la basse | `volumeDeLaBasse` | 0,16 |
| rapport des guitares | `rapportDesGuitares` | 2 × la fondamentale |
| première note de l'accord | `rapportsDeLAccord[0]` | 1 × la note des guitares |
| deuxième note de l'accord | `rapportsDeLAccord[1]` | 1,5 × la note des guitares |
| troisième note de l'accord | `rapportsDeLAccord[2]` | 2 × la note des guitares |
| durée des guitares | `dureeDesGuitares` | 0,4 s |
| saturation des guitares | `saturationDesGuitares` | 4 × avant l'écrêtage |
| volume des guitares | `volumeDesGuitares` | 0,12 |
| première note des chœurs | `rapportsDesChoeurs[0]` | 4 × la fondamentale |
| deuxième note des chœurs | `rapportsDesChoeurs[1]` | 4,757 × la fondamentale |
| troisième note des chœurs | `rapportsDesChoeurs[2]` | 6 × la fondamentale |
| durée des chœurs | `dureeDesChoeurs` | 1,9 s |
| volume des chœurs | `volumeDesChoeurs` | 0,12 |

### Ses preuves

- `dotnet test coeur/Larsen.Coeur.sln --filter Combo` : la montée, le hors-temps
  sans effet, la chute avec plancher, l'érosion après le délai au même compte
  quel que soit le découpage des lectures, le maximum que le combo ne dépasse
  pas, les règles refusées ; après le délai, un geste juste donne le même combo
  qu'une lecture du même temps l'ait précédé ou non, et il se compte au temps
  atteint à son échantillon. Les temps qui restent avant l'érosion : le délai
  entier après un geste juste, même au maximum, un de moins à chaque temps, 0
  pendant l'érosion et à combo nul ; un coup reçu qui laisse un combo ne les
  change pas, un geste hors du temps ne les rend pas. Le morceau neuf : la
  valeur reste et le délai repart entier.
- `dotnet test coeur/Larsen.Coeur.sln --filter Intensite` : chaque événement
  monte de son propre gain, jamais au-delà du maximum ; un gain nul ne fait
  rien monter ; la retombée n'attend que son délai, puis retire son pas par
  temps, sans descendre sous zéro ; une lecture répétée ou qui recule ne
  retire rien ; un événement repousse la retombée, et paie d'abord celle de son
  temps ; le même combat lu à chaque temps, chaque temps trois fois, par sauts
  ou au hasard avec des retours en arrière donne la même intensité que celle
  d'un modèle qui avance temps par temps, et ce contrôle échoue sur un combat
  sans événement ; les couches s'ouvrent une à une à leur seuil et se
  referment dans l'ordre inverse ; depuis le maximum, la première couche seule
  revient au 15e temps ; les couches sont bornées à celles du morceau ; le
  morceau neuf fait repartir le délai ; un cas par refus.
- `dotnet test coeur/Larsen.Coeur.sln --filter CouchesDuMorceau` : dix mille
  demandes au hasard, en tampons de 128 à 1 024 échantillons, sur cinq minutes à
  120 et 128 battements par minute. Chaque changement s'entend au premier
  échantillon d'une mesure, calculé en décimal depuis le tempo, et ce qui a été
  mixé est ce que le plan dit à la fin. Un plan qui applique tout de suite, et
  un plan sans marge, sont vus ; un relevé sans changement échoue.
- `dotnet test coeur/Larsen.Coeur.sln --filter CouchesDeSynthese` : même
  longueur, même fréquence et nombre entier de mesures, à 48 000 et 44 100 Hz ;
  percussions identiques aux tambours sans chant ; fabrication déterministe ;
  aucune couche muette ; une crête du mélange qui ne dépasse pas 1 ; un cas par
  refus.
- Les tests EditMode `Larsen.Tests`, joués par le passage du PC :
  - `IntensiteEnSceneTests`, par un vrai héros dans la salle d'essai : des coups
    tous pressés hors du temps ouvrent les quatre couches ; chaque changement
    de gain tombe au premier échantillon d'une mesure ; le héros immobile, il
    ne reste que la première couche dans le délai tiré de l'asset (15 temps
    depuis le maximum, plus une mesure) ; vingt coups sur le mannequin
    n'ouvrent rien ; un légendaire équipé ne change ni le plan des couches ni
    l'intensité ; 60 s de pause ne changent rien ; le héros tombé, la première
    couche seule ; la salle nettoyée au maximum, l'intensité à 0 à l'image du
    nettoyage et la première couche seule au début de la mesure suivante ;
  - `CouchesEnSceneTests` : cinq minutes à 48 000 et 44 100 Hz, en tampons de
    256, 512 et 1 024, avec une pause rattrapée. Le joueur scripté fait monter
    et retomber l'intensité à travers les quatre seuils. À la fin, les quatre
    sources jouent le même échantillon, à écart nul, et c'est celui que le gain
    de chacune calcule. Chaque changement de gain tombe au premier échantillon
    d'une mesure. Une couche partie une image plus tard et un clip plus long
    d'un échantillon sont vus ;
  - `ComboDuHerosTests` : le combo, par un vrai héros ; combat suspendu 60 s
    d'horloge audio, le combo ne bouge pas, puis l'érosion reprend après le
    reste de son délai, alors que le même temps passé sans suspension vide le
    combo ; il fait recaler le morceau avant de lire son temps ; une pression
    juste 20 ms après le premier temps érodé donne le même combo, qu'une image
    du combo ait lu ce temps avant elle ou non ; `HalteTests` (« La run »)
    prouve que le combo ne perd rien pendant 32 temps à la halte et reprend son
    érosion à la porte ;
  - `CompteurDuComboTests` : le compteur et son mot « combo », qui le suit, se
    décale avec lui et se cache avec lui ; la rangée fixe se voit à combo nul ;
    après k temps sans geste juste il reste `tempsAvantLErosion` − k marques ;
    la ligne, lue de gauche à droite, dit « Combo 0 » seul à combo nul,
    « Combo 1 · retombe dans ■■■■ temps » après un geste juste, un carré de
    moins par temps, « Combo 1 · retombe : −1 par temps » les carrés éteints,
    puis « Combo 0 » ; aucun texte de la rangée ne nomme une couche ; les mots
    du délai portent leur réglage et une couleur froide ; combat suspendu 60 s
    d'horloge audio, le nombre et les marques sont les mêmes à la reprise ; à
    1280 × 720, 1600 × 900, 1920 × 1080 et 1280 × 800, la rangée agrandie ne
    couvre ni le héros, ni le disque de sol, ni la Vie, ni l'Ultime, ni le
    bandeau, et une rangée posée sur l'Ultime est vue fautive ;
  - `AreneTests` : le combo et le compteur de l'arène ;
  - `CouleurDuDangerTests` : la couleur du compteur et celle de son mot ;
  - `ReglesDuHerosTests` : le tableau ci-dessus, une ligne par case des
    tableaux et par moitié du décalage.
- La capture `-larsenScenario combo-et-couches` : douze gestes pile sur le
  temps, contre le mannequin. Le compteur dit 12 au-dessus du héros ; le plan ne
  veut que la première couche, puisque le mannequin ne fait pas monter
  l'intensité (la photo échoue sinon). Deux photos, dans l'ordre :
  - « compteur » : l'horloge avance d'un temps. La rangée fixe sous la jauge de
    l'ultime dit « Combo 12 · retombe dans », montre des marques allumées et une
    éteinte (le cœur les compte), puis « temps » ; l'érosion est cachée, et
    aucune phrase ne parle d'une couche. Elle échoue si les mots du délai ou une
    marque manquent, si l'érosion se voit, ou si un texte de la rangée nomme une
    couche ;
  - « retombe » : l'horloge avance de `tempsAvantLErosion` temps après le dernier
    geste. La ligne dit « Combo 12 · retombe : −1 par temps », sans marque ni mot
    du délai. Elle échoue si le combo n'est plus 12, si le cœur compte encore des
    temps avant l'érosion, si l'érosion ne se voit pas ou dit autre chose, ou si
    une marque ou un mot du délai se voit encore.

### Ce que le propriétaire essaie manette en main

Nettoyer les trois premières salles sans viser le temps, et dire si la musique
monte trop tôt, trop tard, ou retombe trop lentement. Devant le mannequin, le
morceau reste à sa base ; dans le cercle, la basse entre aux premiers coups
échangés, puis les guitares et les chœurs en pleine vague, chaque entrée au
début d'une mesure ; le dernier ennemi tombé, il ne reste que la base en quatre
mesures environ. Chaque chiffre se retouche en mode direct, dans
`ReglagesDesCouches.asset`.

**Les preuves du morceau déposé.** Elles se jouent sur un morceau d'essai fabriqué
par le calcul (`MorceauDEssai`, dans `Editor/`), au format d'un morceau découpé :
100 battements par minute, 44 100 Hz, stéréo, 16 mesures de 4 temps. Un temps
fait 26 460 trames. La boucle tient entre un temps de silence avant elle et un
après, et chaque piste a son contenu : un clic au début de chaque temps sur
`percussions`. Aucun vrai morceau n'est livré. Les tests EditMode `Larsen.Tests`
sont joués par le passage du PC.

- `MorceauDEssaiTests` :
  - les pistes écrites puis relues (`FichierWav`) à un pas de 16 bits près ;
  - le flottant 32 bits, nu ou sous l'en-tête étendu, relu à l'identique ;
  - quatre WAV refusés avec leur raison : tronqué, pas un RIFF, absent, en 24
    bits ;
  - les quatre pistes de même longueur, nulles hors de la boucle, différentes
    l'une de l'autre et d'un canal à l'autre ;
  - le clic sur la première trame de chaque temps, la trame d'avant nulle ;
  - la carte à 100 battements par minute et 0,6 s ;
  - les trois copies fautives (une piste retirée, une piste plus courte d'un
    temps, une carte sans tempo), chacune avec son défaut.
- `MorceauDeposeTests`, sur une sortie simulée à 48 000 Hz, en tampons de 256,
  lue à des images de 7 à 33 ms :
  - **vingt minutes de boucle** : l'écart entre le temps que l'horloge annonce,
    ramené dans la boucle, et le temps entendu à la position de la source, au
    vrai tempo de l'essai, ne dépasse jamais **10 ms**, et l'horloge ne se recale
    jamais ;
  - les quatre sources jouent le même échantillon à chaque image, sur des clips
    stéréo à 44 100 Hz qui sont la boucle de leur piste ;
  - deux fautes sont vues : une boucle coupée **un demi-temps** trop longue, et
    une carte au tempo faussé de **0,5 battement par minute** (100,5) sortent
    des 10 ms en 80 s ;
  - **une annonce d'ennemi de 1 temps dure 0,6 s** d'horloge audio, à une image
    et un tampon près, et son coup tombe sur un temps qu'on entend ;
  - un geste sur les temps 0, 1, 7, 63, 64 et 70 est sur le temps, et un geste
    à un demi-temps de chacun ne l'est pas ;
  - le boss engagé puis quitté, le morceau déposé repart au début de sa boucle,
    `delaiDuDepart` plus loin, et tient de nouveau les 10 ms ;
  - sans morceau nommé, la synthèse joue, avant comme après le boss, et la
    phrase du journal se lit une seule fois ;
  - sept refus, chacun avec sa raison, la synthèse jouant à leur place : une
    piste absente, une piste plus courte, une fréquence différente, une carte
    sans tempo, une carte qui liste ses temps, une boucle de 17 mesures, une
    boucle sans mesure ;
  - sans les réglages des couches, le morceau est dit et la synthèse joue ;
  - la vérification seule, sur les en-têtes : la boucle part à la trame 26 460
    et en dure 1 693 440.
- `MorceauxDeposesTests`, l'essai écrit hors du projet puis importé sous
  `Tests/MorceauDEssaiImporte/`, effacé avant et après chaque cas :
  - importé, l'essai a ses clips à 44 100 Hz en stéréo, en PCM, décompressés au
    chargement ;
  - sa donnée est au premier temps 0, avec 16 mesures, et la donnée des salles
    d'essai le nomme ; celle de `Resources` n'est pas touchée ;
  - joué par l'horloge, il tient les 10 ms sur 45 s, soit plus d'une boucle ;
  - une piste retirée, une piste plus courte, une carte sans tempo et une
    boucle de 17 mesures sont refusées avec leur raison, et rien n'entre dans
    le projet ;
  - le relevé de l'essai sort 0 et dit le nom, « 100 battements par minute »,
    « depuis le temps 0, 16 mesures de 4 temps, 38.400 s », chaque piste
    (« 44100 Hz, 2 canaux, 1746360 trames ») et « accepté ». Celui de la copie
    sans `voix.wav` sort 1 et finit par « refusé : la piste « voix » est
    absente ». Une donnée vide sort 0 et dit « aucun morceau déposé : la
    synthèse joue ».
- `ReglagesDuHerosTests` : le code de `Musique/`, chargeur compris, n'écrit
  aucun chiffre de réglage. `HorlogeDuMorceauTests` : il ne lit ni les images,
  ni l'horloge du système.
- Le relevé, sur le PC : `Larsen.MorceauxDeposes.Relever` sans argument sort 0
  et écrit « aucun morceau déposé : la synthèse joue » tant que la donnée est
  vide ; sur un morceau fautif, il sort 1.
- La capture `-larsenScenario morceau-depose`, deux photos :
  - « 1-releves » : le relevé de l'essai, « accepté », et celui de sa copie
    sans `voix.wav`, « refusé : la piste « voix » est absente », côte à côte ;
  - « 2-anneau-sur-l-essai » : l'arène joue l'essai en mémoire, et l'anneau,
    battement affiché, bat sur ses temps sous la ligne « l'arène joue le morceau d'essai : 100
    battements par minute, temps n ».

**Ce que le propriétaire essaie manette en main, le jour du dépôt.**

1. Déposer le morceau du champ de tertres dans `musique/depot/`.
2. Le découper (`py -m outils.decouper`).
3. Lancer `Larsen.MorceauxDeposes.Importer -larsenMorceau <nom>`, et lire son
   relevé.
4. Refaire un build, puis entrer dans le cercle.
5. Nettoyer une salle sur le vrai morceau.

Il dit si les ennemis frappent bien sur ce qu'on entend, si la boucle tourne
sans saut à la fin de ses mesures, et si les couches s'ouvrent sur le temps.

## Le morceau du boss

Le morceau que joue le boss : de synthèse, en quatre sections de quatre mesures, à
150 battements par minute. Le jeu sait passer du morceau des salles à celui du
boss et en revenir sans perdre le temps. C'est le boss qui le demande : le héros
qui entre dans son cercle fait passer au morceau du boss, chaque part vidée
demande la section suivante, et la relance ramène le morceau du lieu choisi,
celui des salles quand le lieu n'a pas le sien (« Le boss en scène », « Les
lieux en scène »).

### Le morceau en sections

- **De synthèse** : le chargeur d'un morceau déposé (« Le morceau déposé »)
  ne sert qu'aux salles, et le morceau du boss n'a pas encore de vrai morceau.
  Le cœur le fabrique
  (`MorceauEnSections`) à la fréquence de la sortie, depuis sa recette
  (`ReglagesDuMorceauEnSections`, l'asset `MorceauDuBoss.asset`).
- **Quatre sections**, « couplet », « refrain », « pont » et « final », dans cet
  ordre ; le jeu les nomme par leur rang (0 à 3). Chacune est une boucle de
  `mesuresParSection` mesures (4) de `tempsParMesure` temps (4), et toutes ont la
  même longueur et la même carte des temps.
- **Ses quatre couches** sont celles du format des pistes (« L'intensité et les
  couches ») : percussions (les tambours et le chant), basse, guitares, chœurs.
  Le chant, la basse, les guitares et les chœurs sonnent comme dans le morceau
  des salles, sur la fondamentale de la mesure ; leur timbre est commun aux
  quatre sections.
- **Chaque section a ses tambours et ses fondamentales.** Chaque tambour (grosse
  caisse, caisse claire, charleston) suit un motif d'une mesure écrit en
  croches, `x` une frappe, `.` un silence, repris à chaque mesure ; les
  fondamentales, une par mesure, sont reprises en boucle sur la section. Deux
  sections n'ont jamais les mêmes trois motifs : une section se reconnaît aux
  tambours seuls, même quand l'intensité ne laisse que la première couche.
- **150 battements par minute** : un temps de 0,4 s, une croche de 0,2 s, une
  mesure de 1,6 s, une section de 6,4 s. Un temps y fait un nombre pair
  d'échantillons, 17 640 à 44 100 par seconde et 19 200 à 48 000, ce que la
  synthèse exige : chaque croche, donc chaque coup, tombe sur un échantillon
  entier.
- **Chaque coup tient avant la frappe suivante du même tambour**, celle de la
  mesure suivante et celle du début de la boucle comprises : ce qui dépasse la
  fin d'une section reprend à son début, et la boucle tourne sans couture. La
  somme des volumes (les trois tambours et les quatre instruments) ne dépasse
  pas 1 : elle vaut 0,92 aujourd'hui.
- **Une recette est refusée**, avec sa raison, dans ces cas : un tempo qui n'est
  pas fini et positif ; un temps qui ne fait pas un nombre entier et pair
  d'échantillons ; une mesure sans temps ou une section sans mesure ; une graine
  nulle ; un morceau sans section ; une section absente, sans nom, ou de même nom
  qu'une autre ; un motif qui ne fait pas une mesure de croches (deux par
  temps), qui porte une autre lettre que `x` et `.`, ou qui n'a aucune frappe ; un coup plus long
  que l'écart le plus court entre deux frappes de son tambour ; deux sections aux
  mêmes tambours, même avec d'autres fondamentales ; des fondamentales qui ne
  divisent pas les mesures de la section ; et les refus des instruments (« L'intensité
  et les couches ») : une fréquence au-delà de la moitié de la sortie, une
  note plus longue que sa place, un volume négatif, une saturation sous 1, une
  somme des volumes au-delà de 1.
- Tous ces chiffres vivent dans l'asset (« Les réglages du morceau du boss »),
  aucun dans le code.

### Le plan des sections

- **Le plan des sections vit dans le cœur** (`SectionsDuMorceau`), au modèle du
  plan des couches, dont il partage la mécanique (`PlanALaMesure`) : une seule
  section s'entend à la fois, et elle ne change qu'au premier échantillon d'une
  mesure. Le morceau part sur sa première section.
- **Le jeu demande une section** (`DemanderLaSection`) avec l'échantillon s qu'il
  lit sur l'horloge audio, recalée d'abord. Elle s'entend au premier début de
  mesure **strictement après s plus la marge** (`tamponsDAvance` tampons de
  mixage, « L'intensité et les couches ») : 1,6 s d'attente au plus, marge en sus.
- Une demande plus récente remplace celle qui n'a pas encore pu être mixée ;
  une demande qui revient à la section entendue l'annule. Ce qui a pu être mixé
  n'est jamais réécrit, même quand la lecture recule.
- **Toutes les sources partent du même `PlayScheduled` et ne s'arrêtent
  jamais**. Le morceau joue une source par section et par couche, seize en tout :
  la source du morceau joue les percussions de la première section, sur
  laquelle l'horloge se recale ; chaque autre a un objet enfant nommé « <section>
  <piste> », fabriqué au premier passage au boss et repris aux suivants.
- **Une section se tait par son gain, comme une couche.** Le gain d'une source
  vaut celui de sa couche fois celui de sa section : elle s'entend quand sa
  couche est ouverte et que sa section est celle du plan. Le passage d'une
  section à l'autre suit la même rampe que les couches (`rampeDesCouches`,
  0,01 s), qui part du premier échantillon de la mesure : la section quittée
  descend pendant que la demandée monte, et leurs gains font 1 ensemble.
- L'horloge ne bouge donc pas d'une section à l'autre : les temps continuent.
- **Limite connue** : une section s'entend là où en est sa boucle, pas
  forcément à sa première mesure.

### Le changement de morceau

- **`HorlogeDuMorceau` quitte un morceau pour un autre et y revient**
  (`ChangerDeMorceau`, `RevenirAuMorceauDesSalles`). Le morceau quitté se tait.
  Le nouveau part `delaiDuDepart` plus loin (0,2 s) sur une horloge neuve, avec
  une carte neuve, dont les temps repartent de zéro. Le nouveau plan des couches
  part sur les couches voulues de l'ancien.
- Un changement que le cœur refuse (une recette fausse), ou qui manque des
  réglages des couches (leur marge et leur rampe servent aux sections), est dit
  au journal (`MORCEAU : …`), et le morceau en cours continue.
- **Aucun geste n'est jugé avant le premier échantillon du nouveau morceau** :
  il part avec son effet normal, sans malus (« Le jugement du temps »).
- **Le combo garde sa valeur et son meilleur, l'intensité sa valeur, l'ultime sa
  charge** ; le délai de l'érosion et celui de la retombée repartent entiers
  depuis le premier temps du nouveau morceau (`Combo.RepartirDe`,
  `Intensite.RepartirDe`).
- **Tout ce qui retenait un temps de l'ancien morceau l'oublie**, à la première
  lecture qui voit le changement (`NumeroDuMorceau`) : le dernier geste juste du
  combo et le dernier événement de l'intensité, avec leurs temps de combat, la parade et le dash
  mémorisés (« Le héros »), les temps de combat et le dernier temps lu de la
  salle (« La salle en scène »). Une première lecture n'oublie rien, et l'ordre
  des objets à l'image ne compte pas.
- **La durée d'une run**, comptée en échantillons joués, ne perd ni ne gagne rien
  au changement (« La run en scène ») : les échantillons des morceaux quittés,
  comptés à l'instant du changement, s'ajoutent à ceux du morceau en cours.
- **Limites connues, à revoir** : une salle en plein combat au moment du
  changement garde les temps de ses vagues sur l'ancien morceau, qui ne valent
  rien sur le nouveau ; un coup d'ennemi en cours garde aussi le temps de sa
  frappe sur l'ancien morceau. En jeu, le changement ne se fait qu'à l'entrée
  dans le cercle du boss et au choix du lieu (« Les lieux en scène »), la salle en
  attente et sans ennemi, et le retour qu'à la relance, après la remise du boss
  (« Le boss en scène ») : aucune vague ni aucun coup en cours ne traverse le
  changement.
- **Le retour au morceau des salles** le fait repartir `delaiDuDepart` plus loin,
  sur une horloge neuve : la relance après le boss, qui le demande, compte ce délai
  dans ses cinq secondes (« La mort et la relance »).
- **Le morceau du lieu.** Le lieu choisi fait jouer son morceau, en sections, ou
  celui des salles quand il n'en a pas (`ChoisirLeMorceauDuLieu`). Au lancement, le
  morceau du lieu est le premier programmé : choisi après le départ du morceau
  mais avant son premier échantillon, le morceau repart dessus, sans changement de
  morceau. Une fois qu'un morceau a fait entendre un échantillon, le choix passe
  par le changement de morceau : le nouveau part `delaiDuDepart` plus loin, sur
  une horloge neuve, le combo gardé, rien de jugé avant son premier échantillon.
  **Après le boss, le morceau revient à celui du lieu**
  (`RevenirAuMorceauDuLieu`), et non plus toujours à celui des salles. Pendant le
  combat du boss, le morceau du boss n'est pas touché. Un fichier de run sans
  lieu laisse le morceau tel quel.

### Les réglages du morceau du boss

Ces chiffres vivent dans `unity/Assets/Larsen/Musique/MorceauDuBoss.asset`,
et un test garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| tempo du morceau | `tempo` | 150 battements par minute |
| temps d'une mesure | `tempsParMesure` | 4 temps |
| mesures d'une section | `mesuresParSection` | 4 mesures |
| graine du bruit de la caisse claire et du charleston | `graineDuBruit` | 6271 |
| durée de la grosse caisse | `dureeDeLaGrosseCaisse` | 0,18 s |
| fréquence de départ de la grosse caisse | `frequenceDeDepartDeLaGrosseCaisse` | 150 Hz |
| fréquence d'arrivée de la grosse caisse | `frequenceDArriveeDeLaGrosseCaisse` | 45 Hz |
| volume de la grosse caisse | `volumeDeLaGrosseCaisse` | 0,28 |
| durée de la caisse claire | `dureeDeLaCaisseClaire` | 0,15 s |
| volume de la caisse claire | `volumeDeLaCaisseClaire` | 0,13 |
| durée du charleston | `dureeDuCharleston` | 0,04 s |
| volume du charleston | `volumeDuCharleston` | 0,06 |
| rapport du chant | `rapportDuChant` | 2 × la fondamentale |
| durée du chant | `dureeDuChant` | 0,9 s |
| volume du chant | `volumeDuChant` | 0,07 |
| rapport de la basse | `rapportDeLaBasse` | 1 × la fondamentale |
| durée de la basse | `dureeDeLaBasse` | 0,18 s |
| volume de la basse | `volumeDeLaBasse` | 0,15 |
| rapport des guitares | `rapportDesGuitares` | 2 × la fondamentale |
| première note de l'accord | `rapportsDeLAccord[0]` | 1 × la note des guitares |
| deuxième note de l'accord | `rapportsDeLAccord[1]` | 1,5 × la note des guitares |
| troisième note de l'accord | `rapportsDeLAccord[2]` | 2 × la note des guitares |
| durée des guitares | `dureeDesGuitares` | 0,35 s |
| saturation des guitares | `saturationDesGuitares` | 5 × avant l'écrêtage |
| volume des guitares | `volumeDesGuitares` | 0,13 |
| première note des chœurs | `rapportsDesChoeurs[0]` | 4 × la fondamentale |
| deuxième note des chœurs | `rapportsDesChoeurs[1]` | 4,757 × la fondamentale |
| troisième note des chœurs | `rapportsDesChoeurs[2]` | 6 × la fondamentale |
| durée des chœurs | `dureeDesChoeurs` | 1,5 s |
| volume des chœurs | `volumeDesChoeurs` | 0,1 |
| nom de la première section | `sections[0].nom` | `couplet` |
| motif de la grosse caisse du couplet | `sections[0].grosseCaisse` | `x...x...` |
| motif de la caisse claire du couplet | `sections[0].caisseClaire` | `..x...x.` |
| motif du charleston du couplet | `sections[0].charleston` | `x.x.x.x.` |
| fondamentale de la mesure 1 du couplet | `sections[0].fondamentales[0]` | 55 Hz |
| fondamentale de la mesure 2 du couplet | `sections[0].fondamentales[1]` | 43,654 Hz |
| fondamentale de la mesure 3 du couplet | `sections[0].fondamentales[2]` | 49 Hz |
| fondamentale de la mesure 4 du couplet | `sections[0].fondamentales[3]` | 41,203 Hz |
| nom de la deuxième section | `sections[1].nom` | `refrain` |
| motif de la grosse caisse du refrain | `sections[1].grosseCaisse` | `x.x.x.x.` |
| motif de la caisse claire du refrain | `sections[1].caisseClaire` | `..x...x.` |
| motif du charleston du refrain | `sections[1].charleston` | `xxxxxxxx` |
| fondamentale de la mesure 1 du refrain | `sections[1].fondamentales[0]` | 65,406 Hz |
| fondamentale de la mesure 2 du refrain | `sections[1].fondamentales[1]` | 49 Hz |
| fondamentale de la mesure 3 du refrain | `sections[1].fondamentales[2]` | 55 Hz |
| fondamentale de la mesure 4 du refrain | `sections[1].fondamentales[3]` | 61,735 Hz |
| nom de la troisième section | `sections[2].nom` | `pont` |
| motif de la grosse caisse du pont | `sections[2].grosseCaisse` | `x.......` |
| motif de la caisse claire du pont | `sections[2].caisseClaire` | `....x...` |
| motif du charleston du pont | `sections[2].charleston` | `..x...x.` |
| fondamentale de la mesure 1 du pont | `sections[2].fondamentales[0]` | 41,203 Hz |
| fondamentale de la mesure 2 du pont | `sections[2].fondamentales[1]` | 43,654 Hz |
| nom de la quatrième section | `sections[3].nom` | `final` |
| motif de la grosse caisse du final | `sections[3].grosseCaisse` | `x..x..x.` |
| motif de la caisse claire du final | `sections[3].caisseClaire` | `..x.x.xx` |
| motif du charleston du final | `sections[3].charleston` | `xxxxxxxx` |
| fondamentale de la mesure 1 du final | `sections[3].fondamentales[0]` | 55 Hz |
| fondamentale de la mesure 2 du final | `sections[3].fondamentales[1]` | 55 Hz |
| fondamentale de la mesure 3 du final | `sections[3].fondamentales[2]` | 65,406 Hz |
| fondamentale de la mesure 4 du final | `sections[3].fondamentales[3]` | 73,416 Hz |

Les fondamentales d'une section se reprennent en boucle : le pont, qui en a deux,
joue la première aux mesures 1 et 3, la seconde aux mesures 2 et 4.

### Le morceau des Orgues

Le morceau du second lieu, les Orgues, existe en données : `MorceauDesOrgues.asset`,
une recette que le cœur fabrique comme celle du boss (`MorceauEnSections`), et
que joue le lieu des Orgues, dès qu'il est choisi (« Les lieux en scène »).

- **100 battements par minute**, plus lent et plus lourd que le boss : un temps de
  0,6 s, soit 26 460 échantillons à 44 100 par seconde et 28 800 à 48 000, deux
  nombres pairs ; une croche de 0,3 s, une mesure de 2,4 s.
- **Une seule section**, « orgues », de 4 mesures de 4 temps : 9,6 s en boucle.
- **Ses quatre couches et ses timbres sont ceux du jeu**, plus graves : les
  tambours, le chant, la basse, les guitares et les chœurs, sur des fondamentales
  plus basses que celles du boss.
- **Ses tambours ne sont ni ceux du morceau des salles ni ceux d'une section du
  boss** : on la reconnaît aux tambours seuls.
- **La somme des volumes vaut 0,94** : les trois tambours et les quatre instruments
  ne dépassent pas 1.
- **À revoir manette en main** : le tempo de 100, qui doit sonner plus lent et plus
  lourd que celui du boss sans traîner.

Ces chiffres vivent dans `unity/Assets/Larsen/Musique/MorceauDesOrgues.asset`, et un
test garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| tempo du morceau | `tempo` | 100 battements par minute |
| temps d'une mesure | `tempsParMesure` | 4 temps |
| mesures d'une section | `mesuresParSection` | 4 mesures |
| graine du bruit de la caisse claire et du charleston | `graineDuBruit` | 4049 |
| durée de la grosse caisse | `dureeDeLaGrosseCaisse` | 0,3 s |
| fréquence de départ de la grosse caisse | `frequenceDeDepartDeLaGrosseCaisse` | 120 Hz |
| fréquence d'arrivée de la grosse caisse | `frequenceDArriveeDeLaGrosseCaisse` | 38 Hz |
| volume de la grosse caisse | `volumeDeLaGrosseCaisse` | 0,3 |
| durée de la caisse claire | `dureeDeLaCaisseClaire` | 0,25 s |
| volume de la caisse claire | `volumeDeLaCaisseClaire` | 0,12 |
| durée du charleston | `dureeDuCharleston` | 0,05 s |
| volume du charleston | `volumeDuCharleston` | 0,05 |
| rapport du chant | `rapportDuChant` | 2 × la fondamentale |
| durée du chant | `dureeDuChant` | 1,8 s |
| volume du chant | `volumeDuChant` | 0,08 |
| rapport de la basse | `rapportDeLaBasse` | 1 × la fondamentale |
| durée de la basse | `dureeDeLaBasse` | 0,28 s |
| volume de la basse | `volumeDeLaBasse` | 0,17 |
| rapport des guitares | `rapportDesGuitares` | 2 × la fondamentale |
| première note de l'accord | `rapportsDeLAccord[0]` | 1 × la note des guitares |
| deuxième note de l'accord | `rapportsDeLAccord[1]` | 1,189 × la note des guitares |
| troisième note de l'accord | `rapportsDeLAccord[2]` | 1,5 × la note des guitares |
| durée des guitares | `dureeDesGuitares` | 0,55 s |
| saturation des guitares | `saturationDesGuitares` | 6 × avant l'écrêtage |
| volume des guitares | `volumeDesGuitares` | 0,12 |
| première note des chœurs | `rapportsDesChoeurs[0]` | 4 × la fondamentale |
| deuxième note des chœurs | `rapportsDesChoeurs[1]` | 4,757 × la fondamentale |
| troisième note des chœurs | `rapportsDesChoeurs[2]` | 6 × la fondamentale |
| durée des chœurs | `dureeDesChoeurs` | 2,2 s |
| volume des chœurs | `volumeDesChoeurs` | 0,1 |
| nom de la section | `sections[0].nom` | `orgues` |
| motif de la grosse caisse des orgues | `sections[0].grosseCaisse` | `x.....x.` |
| motif de la caisse claire des orgues | `sections[0].caisseClaire` | `....x...` |
| motif du charleston des orgues | `sections[0].charleston` | `x.x.x.x.` |
| fondamentale de la mesure 1 des orgues | `sections[0].fondamentales[0]` | 36,708 Hz |
| fondamentale de la mesure 2 des orgues | `sections[0].fondamentales[1]` | 32,703 Hz |
| fondamentale de la mesure 3 des orgues | `sections[0].fondamentales[2]` | 41,203 Hz |
| fondamentale de la mesure 4 des orgues | `sections[0].fondamentales[3]` | 30,868 Hz |

### Le morceau du sonneur

Le morceau du sonneur, le boss des Orgues, est de synthèse comme celui du premier
boss : même format en sections, même cœur (`MorceauEnSections`), son asset
`MorceauDuSonneur.asset`. Il n'est pas encore demandé par le jeu : il le sera quand
le sonneur entrera dans l'arène.

- **125 battements par minute**, plus vif que les 120 du morceau des salles : un
  temps de 0,48 s, une croche de 0,24 s, une mesure de 1,92 s, une section de
  7,68 s. Un temps y fait un nombre pair d'échantillons, 21 168 à 44 100 par
  seconde et 23 040 à 48 000.
- **Quatre sections**, couplet, refrain, pont et final, de quatre mesures de
  quatre temps, avec les quatre couches et les timbres du morceau du premier boss :
  leurs durées tiennent à 125.
- **Chaque section se reconnaît aux tambours seuls.** Deux sections n'ont jamais les
  mêmes tambours, et aucune n'a ceux d'une section du premier boss.
- **Ses fondamentales sont en ré mineur.** La somme des volumes vaut 0,92, sous 1.

À revoir manette en main, une fois le sonneur joué dans l'arène : le tempo de 125.

### Les réglages du morceau du sonneur

Ces chiffres vivent dans `unity/Assets/Larsen/Musique/MorceauDuSonneur.asset`,
et un test garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| tempo du morceau | `tempo` | 125 battements par minute |
| temps d'une mesure | `tempsParMesure` | 4 temps |
| mesures d'une section | `mesuresParSection` | 4 mesures |
| graine du bruit de la caisse claire et du charleston | `graineDuBruit` | 7349 |
| durée de la grosse caisse | `dureeDeLaGrosseCaisse` | 0,18 s |
| fréquence de départ de la grosse caisse | `frequenceDeDepartDeLaGrosseCaisse` | 150 Hz |
| fréquence d'arrivée de la grosse caisse | `frequenceDArriveeDeLaGrosseCaisse` | 45 Hz |
| volume de la grosse caisse | `volumeDeLaGrosseCaisse` | 0,28 |
| durée de la caisse claire | `dureeDeLaCaisseClaire` | 0,15 s |
| volume de la caisse claire | `volumeDeLaCaisseClaire` | 0,13 |
| durée du charleston | `dureeDuCharleston` | 0,04 s |
| volume du charleston | `volumeDuCharleston` | 0,06 |
| rapport du chant | `rapportDuChant` | 2 × la fondamentale |
| durée du chant | `dureeDuChant` | 0,9 s |
| volume du chant | `volumeDuChant` | 0,07 |
| rapport de la basse | `rapportDeLaBasse` | 1 × la fondamentale |
| durée de la basse | `dureeDeLaBasse` | 0,18 s |
| volume de la basse | `volumeDeLaBasse` | 0,15 |
| rapport des guitares | `rapportDesGuitares` | 2 × la fondamentale |
| première note de l'accord | `rapportsDeLAccord[0]` | 1 × la note des guitares |
| deuxième note de l'accord | `rapportsDeLAccord[1]` | 1,5 × la note des guitares |
| troisième note de l'accord | `rapportsDeLAccord[2]` | 2 × la note des guitares |
| durée des guitares | `dureeDesGuitares` | 0,35 s |
| saturation des guitares | `saturationDesGuitares` | 5 × avant l'écrêtage |
| volume des guitares | `volumeDesGuitares` | 0,13 |
| première note des chœurs | `rapportsDesChoeurs[0]` | 4 × la fondamentale |
| deuxième note des chœurs | `rapportsDesChoeurs[1]` | 4,757 × la fondamentale |
| troisième note des chœurs | `rapportsDesChoeurs[2]` | 6 × la fondamentale |
| durée des chœurs | `dureeDesChoeurs` | 1,5 s |
| volume des chœurs | `volumeDesChoeurs` | 0,1 |
| nom de la première section | `sections[0].nom` | `couplet` |
| motif de la grosse caisse du couplet | `sections[0].grosseCaisse` | `x.....x.` |
| motif de la caisse claire du couplet | `sections[0].caisseClaire` | `....x...` |
| motif du charleston du couplet | `sections[0].charleston` | `.x.x.x.x` |
| fondamentale de la mesure 1 du couplet | `sections[0].fondamentales[0]` | 73,416 Hz |
| fondamentale de la mesure 2 du couplet | `sections[0].fondamentales[1]` | 58,27 Hz |
| fondamentale de la mesure 3 du couplet | `sections[0].fondamentales[2]` | 65,406 Hz |
| fondamentale de la mesure 4 du couplet | `sections[0].fondamentales[3]` | 55 Hz |
| nom de la deuxième section | `sections[1].nom` | `refrain` |
| motif de la grosse caisse du refrain | `sections[1].grosseCaisse` | `x..x.x..` |
| motif de la caisse claire du refrain | `sections[1].caisseClaire` | `..x...x.` |
| motif du charleston du refrain | `sections[1].charleston` | `x.xxx.xx` |
| fondamentale de la mesure 1 du refrain | `sections[1].fondamentales[0]` | 58,27 Hz |
| fondamentale de la mesure 2 du refrain | `sections[1].fondamentales[1]` | 65,406 Hz |
| fondamentale de la mesure 3 du refrain | `sections[1].fondamentales[2]` | 73,416 Hz |
| fondamentale de la mesure 4 du refrain | `sections[1].fondamentales[3]` | 69,296 Hz |
| nom de la troisième section | `sections[2].nom` | `pont` |
| motif de la grosse caisse du pont | `sections[2].grosseCaisse` | `x.x.....` |
| motif de la caisse claire du pont | `sections[2].caisseClaire` | `.......x` |
| motif du charleston du pont | `sections[2].charleston` | `x...x...` |
| fondamentale de la mesure 1 du pont | `sections[2].fondamentales[0]` | 49 Hz |
| fondamentale de la mesure 2 du pont | `sections[2].fondamentales[1]` | 58,27 Hz |
| nom de la quatrième section | `sections[3].nom` | `final` |
| motif de la grosse caisse du final | `sections[3].grosseCaisse` | `xx..x.x.` |
| motif de la caisse claire du final | `sections[3].caisseClaire` | `..x...xx` |
| motif du charleston du final | `sections[3].charleston` | `xxxxxxxx` |
| fondamentale de la mesure 1 du final | `sections[3].fondamentales[0]` | 73,416 Hz |
| fondamentale de la mesure 2 du final | `sections[3].fondamentales[1]` | 77,782 Hz |
| fondamentale de la mesure 3 du final | `sections[3].fondamentales[2]` | 73,416 Hz |
| fondamentale de la mesure 4 du final | `sections[3].fondamentales[3]` | 55 Hz |

Les fondamentales d'une section se reprennent en boucle : le pont, qui en a deux,
joue la première aux mesures 1 et 3, la seconde aux mesures 2 et 4.

### Ses preuves

- `dotnet test coeur/Larsen.Coeur.sln --filter MorceauEnSections` : à 44 100 et
  48 000 par seconde, chaque section fait un nombre entier de mesures sur quatre
  pistes de même longueur ; chaque coup de tambour tombe sur l'échantillon que sa
  croche donne, calculé en décimal depuis le tempo, à 0 échantillon d'écart ;
  chaque tambour seul est nul juste avant sa frappe, s'entend dès elle et se tait
  avant la frappe suivante, boucle comprise, et le coup qui déborde de la fin
  reprend au début ; la crête du mélange de chaque section ne dépasse pas 1 ;
  sans chant, les percussions de deux sections diffèrent deux à deux ; deux
  sections aux mêmes tambours, même avec d'autres fondamentales, et un morceau
  sans section sont refusés ; la fabrication est déterministe ; un cas par
  refus.
- `dotnet test coeur/Larsen.Coeur.sln --filter SectionsDuMorceau` : 5 000
  demandes au hasard, en tampons de 128 à 1 024 échantillons, à 150 battements
  par minute, à 44 100 et à 48 000. Chaque section demandée à l'échantillon s se
  programme au premier début de mesure strictement après s plus la marge,
  calculé en décimal, à 0 échantillon d'écart, et c'est elle qu'on entend là ;
  l'attente ne dépasse jamais une mesure plus la marge ; chaque changement
  entendu tombe au premier échantillon d'une mesure, et à chaque échantillon les
  gains des quatre sections font exactement 1 ; ce qui a été mixé est ce que le
  plan dit à la fin. Un plan qui applique tout de suite et un plan sans marge
  sont vus ; un relevé sans changement échoue. Des cas précis : la marge, le
  remplacement, l'annulation, ce qui est déjà mixé, la lecture qui recule, la
  rampe, les refus.
- `dotnet test coeur/Larsen.Coeur.sln --filter Combo` : `RepartirDe` garde la
  valeur et rend le délai entier, et le premier temps érodé du nouveau morceau
  retire un pas ; sans lui, mille temps du nouveau morceau n'éroderaient rien.
- `dotnet test coeur/Larsen.Coeur.sln --filter Intensite` : `RepartirDe` garde la
  valeur de l'intensité et rend le délai de la retombée entier ; le premier temps
  de retombée du nouveau morceau retire un pas.
- `dotnet test coeur/Larsen.Coeur.sln --filter CouchesDuMorceau` : le plan des
  couches, qui partage sa mécanique avec celui des sections, n'a pas changé.
- Les tests EditMode `Larsen.Tests`, joués par le passage du PC :
  - `SectionsEnSceneTests` : les seize sources ont la longueur d'une section,
    jouent chacune la piste de sa section et de sa couche, et partent au même
    départ ; un retour au boss reprend les mêmes sources ; le gain de chaque
    source, lu sur le plan et filtré sur un tampon, vaut 1 seulement quand sa
    couche est ouverte et sa section entendue, avant et après un changement de
    section et de couches ; pendant la rampe d'un changement de section, la
    section quittée et la section demandée font 1 ensemble ; une minute de
    demandes n'arrête ni ne reprogramme aucune source ; un morceau refusé, ou
    sans réglages des couches, laisse jouer le morceau en cours ; l'asset livré
    est entièrement réglé et se fabrique à 44 100 et à 48 000, ses sections
    différant deux à deux aux tambours seuls ;
  - `ChangementDeMorceauTests` : le morceau des salles se tait ; le boss part
    `delaiDuDepart` plus loin à 150 battements par minute, sur une horloge neuve,
    sa première section, sans geste jugé avant son premier échantillon ; les
    couches voulues passent d'un morceau à l'autre ; l'écart entre la musique
    entendue et l'horloge reste sous `ecartDeRecalage` sur les salles, sur le
    boss et après le retour, une pause rattrapée à chaque fois, et une horloge
    qui ne se recale pas est vue ; une section demandée s'entend pile au premier
    début de mesure après la lecture plus la marge ; les échantillons de tous les
    morceaux se comptent sans perte ni ajout. Par un vrai héros, dans la scène
    de la run (`ChangementDeMorceauTests+DansLaRun`) : un geste sur un temps du
    boss est sur le temps, un geste à 1,0 s du départ, sur un temps de l'ancien
    tempo, ne l'est pas, et un geste d'avant le premier échantillon n'est pas
    jugé et garde ses dégâts ; le combo garde sa valeur, ne doit rien pendant les
    `tempsAvantLErosion` premiers temps et perd un pas au suivant ; le meilleur
    et la charge de l'ultime restent ; une parade sur le temps 8 de l'ancien
    morceau ne renvoie pas un coup sur le temps 8 du boss ; une salle lancée
    juste après le changement s'ouvre sur le temps du boss qui suit sa lecture ;
    la durée de la run égale, à l'échantillon près, les échantillons joués par
    les deux morceaux, le changement tombant entre deux images ;
  - `ReglesDuHerosTests` : le tableau ci-dessus, une ligne par champ, par case
    et par texte de section ;
  - `MorceauDesOrguesTests` : le cœur fabrique la recette des Orgues à 44 100 et à
    48 000, à 26 460 puis 28 800 échantillons par temps, une section de 4 mesures
    de 4 temps, et le tempo de l'asset est 100 ; la même recette à 101 battements
    par minute est refusée à 48 000 ; ses tambours diffèrent de ceux de chaque
    section du boss, et de ceux du morceau des salles, lus dans le cœur et ramenés
    à des motifs d'une mesure (chaque motif des salles a au moins une frappe, et
    des Orgues aux tambours des salles ou du boss ont la même empreinte : le contrôle
    sait échouer ; la conversion des attaques en motifs est prouvée sur une petite
    liste faite à la main) ; le tableau « Le morceau des Orgues » est égal à
    l'asset, ligne par ligne, et lu face à l'asset du boss il donne des fautes.
- La capture `-larsenScenario changement-de-morceau` : douze gestes pile sur le
  temps du morceau des salles, puis le boss. Une photo, « combo-garde » : au
  premier temps du boss, la rangée fixe dit « Combo 12 · retombe dans », ses
  quatre marques allumées, puis « temps », et le compteur dit 12 au-dessus du
  héros. Elle échoue si le tempo lu n'est pas celui du boss, si le combo n'est
  plus 12, s'il manque une marque, ou si l'érosion se voit.

### Ce que le propriétaire essaie manette en main

En jouant le boss dans l'arène (« Le boss en scène ») : le passage d'une section
à l'autre s'entend net, sans claquement ni trou ; les
quatre sections ne se confondent pas, même aux tambours seuls ; le combo, l'intensité et
l'ultime traversent le changement de morceau sans rien perdre, et le morceau du
boss monte et retombe avec le combat comme celui des salles.

## Le mixage

Les coups doivent claquer au-dessus de la musique, à pleines couches, sans que
la musique ne s'efface. Le mixage fixe le niveau de chaque famille de sons, et
une commande d'éditeur mesure que chaque son de coup passe au-dessus du morceau.

**Les trois familles.** Chaque son du jeu appartient à une famille, et chaque
famille a son niveau dans `unity/Assets/Larsen/Musique/Resources/ReglagesDuMixage.asset`.

- La musique : les sources du morceau qui joue.
- Les coups : les banques du Studio `impact`, `parade`, `dash`, `coup_recu`,
  `ultime`, `geste_juste`, les cinq banques du combat (`lame`, `impact_lourd`,
  `coup_de_dash`, `ennemi_touche`, `ennemi_tombe`), et les notes d'annonce des
  ennemis et du boss.
- L'interface : le clic (`ui_clic`), et les notes du butin, de la bourse, des
  pierres et de la borne.

Le volume de chaque source est le niveau de sa famille. Le volume d'une ligne
d'impact le multiplie.

**Aucune source ne joue hors famille.** Toute source se fabrique ou se range par
`SourceDuMixage`, une famille par objet.

- Les sources du morceau se rangent quand il les programme.
- L'habilleur du Studio tient une réserve par famille : « Sons des coups » et
  « Sons de l'interface ».
- Les autres se rangent à leur première note.
- Sans les réglages livrés, une source garde son volume, et le journal le dit
  une fois.

**La crête.** Toutes couches ouvertes, la crête du morceau qui joue, à son
niveau, ne dépasse pas `creteMaximaleDeLaMusique` de la pleine échelle.

**La marge.**

- Chaque son de coup, au volume de chacun de ses usages, dépasse d'au moins
  `margeDesCoupsSurLaMusique` le niveau moyen de la mesure la plus forte du
  morceau, toutes couches ouvertes. Ses usages jugés sur la musique sont chaque
  ligne d'impact à son volume (les cinq de tête, chaque coup de la suite et le
  coup de dash), la chute de l'ennemi, et chaque geste pressé (dash, parade,
  ultime, geste sur le temps) à pleine échelle.
- Un sifflement et l'ennemi touché n'ont pas de marge sur la musique : ils
  sont jugés sur leur claquement. Leur variation la plus forte sonne au moins
  `ecartSousLeClaquement` sous la plus faible variation du claquement de leur
  coup, et, pour l'ennemi touché, sous le plus faible des claquements des coups
  portés. Le claquement reste ainsi ce qu'on entend le mieux ; sinon, c'est une
  faute.
- Le niveau d'un son est la valeur efficace de ses `dureeDuNiveau` premières
  secondes, soit 100 millisecondes, tous canaux confondus. Il se lit dans le
  clip importé, tel qu'il sonne.
- La mesure la plus forte se coupe aux débuts de mesure de la carte des temps.
- La hauteur d'une ligne n'entre pas dans la mesure.

**Le morceau mesuré.** La marge se mesure sur le morceau que le jeu joue : le
morceau déposé, coupé à sa boucle, ou sinon la synthèse. Un morceau déposé
refusé laisse jouer la synthèse, et c'est elle qui se mesure.

**Les notes d'annonce** des ennemis restent de synthèse tant que le Studio n'a
pas livré les leurs. Le relevé les imprime « non jugée ».

**Un geste ne sonne qu'une fois** : l'ultime n'a que sa banque (« Le héros »).

**Les cinq banques du combat jouent leurs clips.** Le Studio a livré `lame`,
`impact_lourd`, `coup_de_dash`, `ennemi_touche` et `ennemi_tombe` : le relevé
livré n'imprime aucune ligne « attend le Studio », et aucun de leurs usages ne
joue un repli. Leur volume et leur hauteur, dans `ReglagesDuHeros.asset`, sont
réglés sur ces clips (« Les sons du combat mesurés »). Aucune règle du mixage
n'a changé : seul le volume de l'ennemi touché a baissé, de 0,6 à 0,38, parce
que ses variations sonnaient à moins de 6 dB de leur claquement.

**Une banque vide se mesure sur son repli.** Les replis restent dans la donnée,
pour un son qu'on refait. Le relevé mesure chaque usage sur la banque qui joue
vraiment : la sienne, ou, tant qu'elle n'a aucun clip, son repli. Une banque vide
qui a un repli s'imprime « attend le Studio, joue <repli> », sans faute. Une
banque vide sans repli s'imprime « attend le Studio, muet » : c'est une faute
pour un son jugé sur la musique, pas pour un sifflement ni pour l'ennemi touché.

**Le relevé**, une commande d'éditeur sur le PC.

```powershell
& $unity -batchmode -projectPath unity -executeMethod Larsen.Mixage.Relever -logFile $journal
```

| code | ce qu'il dit |
|---|---|
| 0 | le mixage est accepté |
| 1 | sous la marge : un son de coup sous la marge, une crête au-delà du maximum, une banque de coups sans clip, ou un morceau qui ne se mesure pas |
| 2 | une donnée livrée manque |

Le code 1 couvre aussi un sifflement ou l'ennemi touché trop près de son
claquement, et un son de coup muet, sans clip ni repli.

- Il imprime une ligne par chose :
  - `morceau` : le morceau mesuré, et sa remarque éventuelle (un morceau déposé
    refusé) ;
  - `crête` : celle du morceau à pleines couches, avec le maximum ;
  - `mesure` : la plus forte, et son niveau en dB ;
  - `marge voulue` : en dB ;
  - une ligne par son : la banque de la ligne, l'usage, le clip, le niveau en
    dB, la marge en dB (ou, pour un sifflement et l'ennemi touché, l'écart sous
    son claquement), « non jugée » pour une annonce, et « attend le Studio »
    quand la banque est vide.
- Il finit par « accepté », ou par « sous la marge : n faute(s) », suivi d'une
  faute par ligne.

### Les réglages du mixage

Ces chiffres vivent dans `unity/Assets/Larsen/Musique/Resources/ReglagesDuMixage.asset`,
et un test garde ce tableau égal à l'asset. Chaque niveau se retouche à
l'oreille, en mode direct, dans la journée.

| réglage | champ | valeur |
|---|---|---|
| niveau de la musique | `niveauDeLaMusique` | 0,6 de la pleine échelle |
| niveau des coups | `niveauDesCoups` | 1 de la pleine échelle |
| niveau de l'interface | `niveauDeLInterface` | 1 de la pleine échelle |
| crête maximale de la musique | `creteMaximaleDeLaMusique` | 0,5 de la pleine échelle |
| marge des coups sur la musique | `margeDesCoupsSurLaMusique` | 6 dB |
| écart sous le claquement | `ecartSousLeClaquement` | 6 dB : un sifflement et l'ennemi touché sonnent au moins de tant sous le claquement de leur coup |
| durée du niveau d'un son | `dureeDuNiveau` | 0,1 s |

### Les sons du combat mesurés

Le relevé livré (`Larsen.Mixage.Relever`, sortie 0), sur la synthèse des salles
(le morceau du lieu n'est pas déposé) : sa crête est 0,395, pour 0,5 au plus ; sa
mesure la plus forte est la première, à -24,93 dB. Chaque ligne donne la plus
faible et la plus forte des quatre variations de la banque, à son volume. La
marge est celle du niveau sur la mesure la plus forte, 6 dB au moins ; l'écart est
celui du niveau sous la plus faible variation du claquement de son coup, 6 dB au
moins. Ces chiffres sont relevés, non gardés par un test : le relevé les rejoue.

| banque | son | volume | niveau | marge sur la musique, ou écart sous le claquement |
|---|---|---|---|---|
| `impact` | le premier coup (`suiteDeLAttaque[0].impact`) | 0,8 | -17,78 à -16,52 dB | marge 7,15 à 8,41 dB |
| `impact` | le deuxième coup (`suiteDeLAttaque[1].impact`) | 0,8 | -17,78 à -16,52 dB | marge 7,15 à 8,41 dB |
| `impact_lourd` | le troisième coup (`suiteDeLAttaque[2].impact`) | 1 | -14,97 à -12,98 dB | marge 9,96 à 11,95 dB |
| `coup_de_dash` | le coup de dash (`coupDeDash.impact`) | 0,9 | -14,49 à -12,88 dB | marge 10,44 à 12,05 dB |
| `impact_lourd` | la spéciale (`impactDeLaSpeciale`) | 1 | -14,97 à -12,98 dB | marge 9,96 à 11,95 dB |
| `ennemi_tombe` | la chute (`sonDeLEnnemiTombe`) | 0,9 | -15,75 à -13,75 dB | marge 9,18 à 11,18 dB |
| `lame` | le sifflement du premier coup (`suiteDeLAttaque[0].sifflement`) | 0,33 | -27,63 à -25,87 dB | écart 8,09 à 9,85 dB |
| `lame` | le sifflement du deuxième coup (`suiteDeLAttaque[1].sifflement`) | 0,33 | -27,63 à -25,87 dB | écart 8,09 à 9,85 dB |
| `lame` | le sifflement du troisième coup (`suiteDeLAttaque[2].sifflement`) | 0,42 | -25,53 à -23,78 dB | écart 8,81 à 10,57 dB |
| `lame` | le sifflement du coup de dash (`coupDeDash.sifflement`) | 0,37 | -26,63 à -24,88 dB | écart 10,38 à 12,14 dB |
| `lame` | le sifflement de la spéciale (`sifflementDeLaSpeciale`) | 0,42 | -25,53 à -23,78 dB | écart 8,81 à 10,57 dB |
| `ennemi_touche` | l'ennemi touché (`sonDeLEnnemiTouche`) | 0,38 | -26,32 à -24,41 dB | écart 6,63 à 8,54 dB, sous le premier coup |

- Le troisième coup et la spéciale claquent plus lourd que les deux premiers
  coups : leur variation la plus faible, -14,97 dB, est 1,55 dB au-dessus de la
  plus forte des deux premiers, -16,52 dB.
- Ce qui a changé dans les réglages : le volume de `sonDeLEnnemiTouche`, de 0,6
  à 0,38. À 0,6, ses variations sonnaient de 2,66 à 4,57 dB sous le premier coup,
  et le relevé sortait 1. Aucune autre ligne n'a bougé : ni volume, ni hauteur, ni
  repli.
- Les gestes pressés (dash, parade, ultime, geste juste), à pleine échelle, ont
  de 7,74 à 15,43 dB de marge : aucun n'est plus bas que le claquement le plus
  faible des coups.

### Ses preuves

- `dotnet test coeur/Larsen.Coeur.sln --filter NiveauxDuSon` : le niveau d'un
  sinus d'amplitude connue est cette amplitude sur racine de deux ; seules les
  premières secondes comptent, un son plus court se mesure entier, et les canaux
  entrelacés comptent tous ; un son vide ou muet est à -inf dB et un niveau mal
  demandé est refusé. La crête est celle de la somme des pistes, fois le gain, et
  une crête sans échantillon est refusée. La mesure la plus forte se trouve
  parmi trois, se coupe aux temps de la carte (ni ce qui joue avant le premier
  temps, ni la mesure coupée par la fin), se compte en trames en stéréo ; un
  morceau sans mesure entière, vide ou muet est refusé. Les décibels et le
  rapport sont inverses ; la marge est l'écart en dB des niveaux portés par leurs
  gains ; un son affaibli de 12 dB perd 12 dB de marge ; une musique montée
  passe au-dessus du coup ; un coup muet n'a aucune marge ; une musique muette
  est refusée.
- Les tests EditMode `MixageTests`, joués par le passage du PC :
  - `ChaqueSonDeCoupLivreDepasseLaMusiqueDeLaMarge` : chaque usage jugé sur la
    musique est mesuré sur la banque qui joue vraiment (la sienne, ou son repli
    tant qu'elle est vide), chaque variation de chaque usage l'est une fois,
    aucune ne passe sous la marge, et le relevé sort 0 ;
  - `LaCreteDuMorceauAPleinesCouchesTientSousLeMaximum` : le morceau mesuré a
    ses quatre couches, n'est pas muet, sa crête tient sous le maximum, et le
    relevé dit cette crête ;
  - `ChaqueBanqueQueNommeUneLigneDImpactASesClips` : chaque ligne d'impact des
    réglages du héros joue sa banque, si elle a ses clips, sinon son repli, qui
    a les siens, et le relevé mesure chaque ligne sur ce qui joue ;
  - `LesCinqBanquesDuCombatJouentLeursClipsSansAttendreLeStudio` : avec le
    catalogue livré, aucun usage des cinq banques du combat n'attend le Studio ni
    ne joue un repli, chacune a ses sons mesurés, et le relevé n'imprime aucune
    ligne « attend le Studio » ; rouge d'abord, un catalogue copié sans l'une des
    cinq banques la fait voir et la nomme ;
  - `UnCatalogueSansLesCinqBanquesFaitJouerLesReplisSansFaute` : une copie du
    catalogue sans les cinq banques du combat imprime « attend le Studio, joue
    <repli> » pour chaque sifflement, sans faute : les replis restent dans la
    donnée ;
  - `UnSifflementMonteAuNiveauDeSonClaquementEstVu` : un sifflement monté au
    niveau de son claquement passe sous l'écart voulu, est vu, et le relevé sort
    1 ;
  - `UneBanqueVideSansRepliSurUnClaquementEstUneFaute` : une banque vide sans
    repli sur une ligne d'impact est vue comme une faute, et le relevé sort 1 ;
  - `UneBanqueVideEchoue` : une banque de coups sans clip est vue, et le relevé
    sort 1 ;
  - `LaPlusFaibleVariationAffaiblieDeDouzeDecibelsEstVue` : la plus faible
    variation, affaiblie de 12 dB, perd 12 dB de marge, est vue sous la marge, et
    le relevé sort 1 ;
  - `UneMusiqueMonteeAuDessusDesCoupsEstVue` : une musique montée de 3 dB
    au-dessus du coup le plus faible donne une marge de -3 dB, est vue, et le
    relevé sort 1 ;
  - `UneCreteTropHauteEstVue` : une crête au-delà du maximum est vue, sans
    changer les marges ;
  - `UnMorceauMuetEstVu` : un morceau muet est vu, et le relevé sort 1 ;
  - `ApresUneSalleJoueeChaqueSourceEstRangeeDansSaFamille` : après une salle
    jouée par un héros scripté, chaque source audio de la scène est rangée dans
    sa famille, au niveau de sa famille, les quatre couches du morceau sur leurs
    sources ;
  - `UneSourcePoseeSansFamilleOuAUnAutreVolumeEstVue` : une source posée sans
    famille, ou à un autre volume que sa famille, est vue ;
  - `LeTableauDesReglagesDuMixageEstEgalALAsset` : le tableau ci-dessus dit,
    champ par champ, la valeur de l'asset, et aucune ligne ne parle d'un champ
    qui n'existe pas ;
  - `UnTableauDuMixageFauxDonneDesFautes` : le même contrôle, face à un asset
    dont la marge est augmentée de 1, donne des fautes.
- `ImpactsTests.LUltimeLanceDansLeVideNeFaitPartirQuUnSonCeluiDeSaBanque` :
  l'ultime lancé dans le vide, hors du temps, ne fait partir que le son de sa
  banque, dans la famille des coups, et le héros ne porte aucune source audio
  qui en ferait partir un second.
- Le relevé sort 1 sous la marge : c'est ce que prouvent les tests qui dégradent
  le mixage livré.

### Ce que le propriétaire essaie manette en main

Dans le build figé, il entre dans le cercle et nettoie d'un trait les trois
premières salles, les yeux sur le combat.

- Il entend la musique monter quand ça chauffe et retomber sur le seuil.
- À pleines couches, chaque coup claque au-dessus d'elle, et le coup qu'il reçoit
  ne se confond avec aucun autre.
- Son coup placé sur le temps fait son éclat et son seul son du temps, avec le
  sifflement de son coup.
- Il martèle l'attaque dans le vide, puis sur le mannequin : un sifflement par
  coup qui part, celui de la lame, puis le claquement ; le troisième coup claque
  plus lourd que les deux premiers, et le coup de dash a son estoc. À pleines
  couches, le claquement reste au-dessus du sifflement et du morceau.
- Dans le cercle, chaque pillard touché craque, et celui qu'il abat éclate à
  l'image où il éclate. Il pare, il prend un coup : chacun a son son.
- Il joue sur son morceau s'il est déposé ; sinon sur la synthèse, et l'étape
  attend son morceau.
- Il lit le relevé.
- Il dit quel son est trop fort, trop faible ou manque. Chaque niveau se
  retouche en mode direct dans la journée.

## L'ambiance

L'arène est une nuit de neige : un sol de neige bleue, des murets de pierre sombre,
une lumière froide, et la braise des feux funéraires pour seule chaleur. Au-delà
des murets, un champ de neige continue la salle jusqu'à se perdre dans une brume
froide (« Le lointain »). La première salle est un enclos funéraire : des murets
de pierres sèches sur ses bords, et un sol de neige tassée et de dalles gelées,
plus sombre que le champ (« Le décor des salles »). La lumière et la lueur des feux battent
doucement avec le morceau, plus fort sur le premier temps de la mesure : on peut
suivre le temps sans le son, par la lumière (« tout signal du temps existe aussi
sans le son », règle 7). Les zones du danger restent ce qui se voit le mieux.

### Les trois ambiances

- **Trois ambiances** : la salle, la halte et le boss. Chacune a la couleur et
  l'intensité de la lumière principale, la couleur de l'éclairage ambiant (uni) et
  la lueur du décor, que portent les feux funéraires du décor des salles (« Le
  décor des salles ») : l'émission de leurs rendus et la couleur de leurs
  lumières, dont l'intensité reste celle du décor. Les bords de l'arène ne
  luisent pas (`Rendu/Decor.mat` n'a pas d'émission).
- **Le lieu** : le boss tant que son combat est là (engagé par son cercle ou par
  la porte de la run, puis vaincu, jusqu'à la remise) ; sinon la halte quand la
  run y est ; sinon la salle. Un boss vaincu garde donc son ambiance jusqu'à la
  relance : à revoir à la démo.
- **Ces trois ambiances sont celles du lieu choisi.** Quand la run lit un fichier à
  lieux, les réglages sont ceux de la place du lieu choisi (« Les lieux en
  scène ») : ceux de l'arène à la fonderie, ceux des Orgues aux Orgues. À la
  première lecture, ils sont posés sans fondu ; quand le lieu change, la nouvelle
  ambiance arrive par le fondu, depuis ce qui se voyait. Un fichier de run sans
  lieu laisse les réglages de la scène.
- **Au boss, la couleur de la lumière est la teinte de la section que le morceau
  fait entendre** (couplet, refrain, pont, final), lue sur le plan des sections à
  l'échantillon joué, jamais la section seulement demandée ; la première avant le
  premier échantillon.
- **Le passage d'un lieu ou d'une teinte à l'autre est un fondu** : couleurs et
  intensité passent en `dureeDuFondu`, compté sur l'horloge audio, jamais sur les
  images. Un fondu interrompu repart de ce qui se voyait.
- **La relance rend l'ambiance de la salle du lieu choisi tout de suite**, sans
  fondu.
- **La salle et le boss sont froids, la braise des feux est leur seule chaleur** :
  en salle, une lumière de lune bleue et des feux d'une braise sombre ; au boss,
  une lumière plus dense, quatre teintes froides qui se distinguent et une braise
  plus sombre encore ; à la halte, une lumière chaude et des feux plus vifs. Aucune couleur n'est
  dans la famille de la couleur du danger, au repos comme au sommet du battement.

### Le battement

- **Il se lit sur l'horloge audio**, à l'échantillon joué, sans le décalage calibré
  du joueur : comme l'anneau, il bat sur ce que le morceau joue.
- **Il a la forme du battement de l'anneau** : sommet pile sur le temps, retour au
  repos en `dureeDuBattement` d'un temps (une part du temps, en carré décroissant).
- **Le premier temps de la mesure porte `accentDeLaMesure` en plus** : l'amplitude y
  vaut `amplitudeDuBattement` × (1 + `accentDeLaMesure`). Les temps se comptent
  depuis le premier du morceau qui joue, avec les temps par mesure de ce morceau :
  ceux des couches pour le morceau des salles, ceux du morceau en sections au boss
  et aux Orgues.
- **Il fait monter de sa part** l'intensité de la lumière, l'éclairage ambiant et
  la lueur des feux (leur émission et la couleur de leur lumière) : ×(1 + battement).
- **Rien ne bat sans morceau**, ni avant le premier échantillon d'un morceau.
- **Il ne garde rien d'une image à l'autre** : il suit le changement de morceau dès
  le premier temps du nouveau, à son tempo (120 puis 150 battements par minute, ou
  100 aux Orgues).

### Le plafond

- **L'amplitude lue ne dépasse jamais `amplitudeMaximale`**, premier temps de la
  mesure compris. L'asset est refusé si l'amplitude accentuée la dépasse.
- Aucun bonus n'est sans plafond (règle 4).

### La lisibilité du danger

- **Dans chaque ambiance et chaque teinte de section, au creux comme au sommet du
  battement, le rapport de contraste entre la zone du danger et le sol éclairé reste
  au moins `contrasteMinimalDuDanger`.**
- Le rapport est celui des luminances relatives (WCAG) : (la plus claire + 0,05) ÷
  (la plus sombre + 0,05).
- **Le sol** (`Rendu/Sol.mat`, neige bleue de nuit (0,42 ; 0,48 ; 0,6), Lit
  opaque) vaut sa couleur fois l'éclairage ambiant plus la lumière (couleur ×
  intensité × cosinus de son angle au sol, lu sur la lumière de la scène).
- **Le sol de l'enclos** de la première salle (`Rendu/SolDeLEnclos.mat`, Lit
  opaque, sa couleur de base blanche, sa texture `Rendu/DallesGelees.png` : des
  dalles d'ardoise (0,22 ; 0,26 ; 0,34) en aplats sur une neige tassée
  (0,345 ; 0,39 ; 0,5), sans vert) se juge de la même façon, à ses deux texels
  extrêmes, et le plus faible des deux compte : le plus clair, la neige tassée,
  est le pire cas d'une zone plus claire que le sol, comme celle du danger ; le
  plus sombre, la dalle, serait celui d'une zone plus sombre.
- **La zone** (`Rendu/Danger.mat`, le vert spectral, Unlit transparente) vaut sa
  couleur posée à son alpha sur ce sol : la lumière ne change pas la zone, elle
  change le sol. Le reflet spéculaire est négligé.
- **C'est ce contraste qui borne la clarté de la neige** : le sol éclairé garde une
  luminance relative d'environ 0,13 au plus, au sommet de chaque ambiance. Une neige
  blanche serait refusée.
- Aujourd'hui, le rapport va de 4,86 (la salle, au sommet) à 6,86 (le boss au pont,
  au creux) sur la neige du champ, et de 5,87 (la salle, au sommet) à 7,68 (le boss
  au pont, au creux) sur le sol de l'enclos, plus sombre.
- **Au boss, le refrain et le final ne sont pas plus clairs que le couplet** : le
  refrain, (0,22 ; 0,55 ; 0,8), est un bleu de glace et non plus un cyan, que la neige
  éclairée faisait virer à la famille du danger ; le final, (0,56 ; 0,58 ; 0,66), est
  un argent froid. Plus claires, elles éclairaient le sol au point que le héros ne
  s'en détachait plus sur l'image (« Les corps se détachent du sol »).
- **Près de chaque feu, au sommet du battement, le contraste tient encore**
  `contrasteMinimalDuDanger` : au point du sol jouable le plus proche de chaque feu
  de chaque salle (le sol de son enclos pour la première salle), le sol reçoit en
  plus la lumière de tous les feux de la salle,
  de la lueur de son ambiance montée du plafond du battement (au boss, à chaque
  teinte de section). La lumière d'un feu se compte comme le pipeline la rend :
  intensité ÷ d², fois la fenêtre de sa portée (1 − (d² ÷ r²)²)², fois le cosinus
  de son angle au sol.
- **Les corps se détachent du sol** : sur l'image rendue, le héros et chaque ennemi
  ont avec le sol qui les entoure un rapport de contraste d'au moins
  `contrasteMinimalDesCorps`, mesuré comme celui d'une zone, par
  `LisibiliteDuLieu` (`unity/Assets/Larsen/Editor/`) : la luminance moyenne de
  l'intérieur du corps contre celle d'un anneau de sol autour de lui. Un corps ne
  se voit jamais autant que la zone du danger posée à côté de lui : son contraste
  reste sous celui de sa zone (`LisibiliteDuLieu.FautesDuCorpsSousSaZone`).
- **Le pillard de Meshy entre éclairci.** Sur sa texture livrée, sombre, son
  corps se perd dans la neige de nuit : au centre de la première salle, décor et
  feux posés, il tient 1,69 de contraste au creux du battement et 1,33 au sommet,
  sous le minimum (2), et il est refusé. Il est donc éclairci (« Les ennemis sur
  leur squelette », « Le corps éclairci ») : son ton est tiré pour une part de
  0,4 vers un os pâle (0,86 ; 0,84 ; 0,78). Il tient alors 4,00 au creux et 3,16
  au sommet, sa zone 7,79 et 6,20 : la zone reste ce qui se voit le mieux. La
  part se cherche par pas de 0,05, et la part livrée est la plus petite de ces
  pas qui tient le minimum dans chaque décor du lieu, au centre (« La mesure sur
  l'image ») : 0,15 suffisait à la première salle (2,02 au sommet), dont le sol
  d'enclos est sombre, mais pas à la neige plus claire des autres salles, de la
  halte et du boss, où le pillard ne tenait que 1,32 à 1,66. Le pas de 0,35
  échoue (déjà à 0,36, le pillard ne tient que 1,95 au boss sous sa première
  teinte) ; celui de 0,4 tient, le plus faible à 2,07, au même endroit. Une
  sonde plus fine donne 2,01 à 0,38 : ce n'est qu'une indication, trop près du
  minimum pour une mesure qui varie de quelques centièmes d'un passage à
  l'autre, et la recherche s'en tient au pas de 0,05. Le jour où le Studio livre une
  texture claire du pillard, la part repasse à 0 dans la donnée, et la même
  mesure juge la texture.

#### La mesure sur l'image

La lisibilité se mesure aussi sur l'image que le joueur voit, décor par décor : les
douze salles de la run (la première est aussi le départ), la halte et le boss, chacun au sommet du
battement, neige et feux compris.

- **Ce qui est posé** : le décor de la salle, le héros sur son squelette, et un
  ennemi de chaque type que les douze fichiers de la run font entrer (aujourd'hui
  `contact`, `lourd` et `tireur`), chacun à mi-annonce de son coup avec sa zone,
  autour du héros, sur le sol et dans l'image (`CiblesDuLieu`).
- **La prise de vue** (`LisibiliteDuLieu.Photographier`) rend la photo telle que le
  joueur la voit (en 1600 × 900, sRGB), puis la scène en masques : un aplat sans
  lumière par chose (le sol, le décor, le champ de neige, chaque cible), et les
  cibles seules. Les bords ne sont ni le sol ni le décor : ils cachent comme ils
  cachent. Les murets d'un enclos sont du décor au centre : aucun pixel de muret
  ne recouvre une cible. Aux coins, où le héros se tient sur le bord et où une
  zone peut déborder dessus, ils sont ce que le bord était ; leur géométrie se
  juge à part : du côté de la caméra, un muret ne sort pas de la boîte du corps
  du bord qu'il habille, et ne cache donc aucun point du sol jouable que ce bord
  ne cachait déjà (« Le décor des salles »). La neige,
  les traînées et les particules sont éteintes le temps des masques ; tout est rendu
  tel quel après. Les toiles d'interface ne sont pas dans l'image mesurée.
- **Le contraste** d'une cible est la luminance moyenne de son intérieur (ses pixels à
  plus d'1 pixel de son bord) contre celle de l'anneau de sol qui l'entoure (le sol à
  plus de 3 pixels de tout ce qui n'est pas du sol, et à au plus 9 pixels de la
  cible). Une cible sans pixel, ou sans sol autour d'elle, n'a pas de contraste (-1).
- **La règle**, pour chaque décor :
  - chaque zone a des pixels dans l'image, et un contraste d'au moins
    `contrasteMinimalDuDanger` (3) ;
  - le héros et chaque ennemi ont un contraste d'au moins `contrasteMinimalDesCorps`
    (2) ;
  - aucun pixel de décor ne recouvre la silhouette d'une cible, le héros posé au centre
    et aux quatre coins du sol ;
  - aucun pixel de la photo, à plus de 3 pixels d'une zone, n'est de la famille du
    danger (la neige, les feux, le décor, la lumière sur la neige) ;
  - dans une salle qui a un enclos, au centre : l'écart de clarté du sol sur le
    champ, la luminance moyenne des pixels du sol contre celle des pixels du champ
    de neige, chacun à plus de 3 pixels de ce qui n'est pas lui, au rapport de
    contraste, vaut au moins `contrasteDuSol` (« Le décor des salles »). Sans
    pixel du sol ou du champ, l'écart n'est pas mesuré, et c'est une faute.
- **Où se juge quoi** : au centre du sol, tout. Aux quatre coins, où la caméra voit peu
  de sol et où le héros se tient sur le muret, un type d'ennemi à la fois, sa zone
  pouvant couvrir le héros et déborder d'un mètre sur les bords : le recouvrement et la
  famille du danger seulement.
- **L'ambiance** est figée au plafond du battement (`amplitudeMaximale`) sur le lieu du
  décor (`AmbianceDeLArene.Figer`), et au boss sous chacune de ses quatre teintes.
- **Aujourd'hui**, au centre, sous la caméra du jeu : les zones vont de 4,20 (le boss
  au couplet) à 6,22 (la salle du départ), et le corps le plus faible de chaque décor
  est le pillard de Meshy éclairci, de 2,07 (le boss au couplet) à 3,16 (la salle du
  départ, sur le sol sombre de son enclos), 2,12 dans les autres salles et 2,61 à la
  halte. Aucun pixel de décor sur une cible, aucun pixel de la famille hors des zones.
- **La capture du lieu** mesure de la même façon chacune de ses quatorze photos, sous la
  vraie ambiance du jeu au premier temps d'une mesure. Chaque salle de la run y pose un
  ennemi de chaque type que son fichier fait entrer (la première, un pillard seul : aucun
  corps d'essai), la halte et le boss un de chaque type de la run. Les zones y vont de
  4,70 (une salle) à 6,64 (la salle du départ), les corps de 2,40 (le pillard, à la halte)
  à 3,26 (le pillard, dans la salle du départ) ; ailleurs, le plus faible est le pillard
  (2,48 à 2,87) ou le héros (2,86 à 2,88). Ces chiffres bougent de quelques centièmes d'un
  passage à l'autre.
- La mesure dans l'éditeur éteint les autres scènes ouvertes : celle du lanceur des
  tests porte sa propre lumière, qui n'est pas celle du jeu.

### Ce que l'ambiance ne change pas

- **Aucune règle du jeu** : ni collision, ni sol, ni distance, ni matière partagée
  (la lueur des feux passe par un bloc de propriétés).
- Elle ne touche que la lumière principale, l'éclairage ambiant, l'émission des
  rendus des feux et la couleur de leurs lumières.
- Le champ de neige et la brume du lointain, comme la neige qui tombe, n'ont aucune
  collision et ne touchent à aucune règle : ils ne font qu'habiller l'image.

### Le lointain

- **Le champ de neige** (« Champ de neige », une racine de la scène, ni le sol ni
  un bord) porte la matière du sol, `Rendu/Sol.mat`, même quand le sol de la salle
  prend celle de son enclos, sans collisionneur ni ombre portée, 5 cm sous
  le sol : un plan de 260 m de côté qui couvre tout ce que la caméra peut voir
  avant la fin de la brume, où que soit le héros sur le sol.
- **La brume** est linéaire, de la couleur (0,09 ; 0,12 ; 0,2), de 42 m à 90 m de
  profondeur de vue. Elle commence au-delà de la plus grande profondeur d'un point
  du sol ou des bords vue de la caméra (40,4 m, le héros à un coin du sol et la
  caméra à l'écart où la scène l'a posée) : elle ne voile jamais une zone.
- **Le fond de la caméra** est uni, de la couleur de la brume, et son plan lointain
  (200 m) est au-delà de la fin de la brume : le bord du champ ne se voit jamais.
- La caméra regarde le sol de haut : l'image la plus profonde qu'elle montre en jeu
  s'arrête vers 30 m, avant le début de la brume. En jeu, on voit donc le champ de
  neige au-delà des murets ; la brume ne se voit que dans une vue plus large. À revoir
  à la démo.
- Ces chiffres vivent dans la scène (`Scenes/Arene.unity`). `LointainDeLAreneTests`
  les garde : le champ couvre le lointain sans collision, la brume commence après
  l'arène (un départ forgé à 20 m est refusé), le fond est la couleur de la brume.

### La neige

- **Une neige légère tombe sur l'arène** (`NeigeQuiTombe`, la racine « Neige » de la
  scène) : des flocons qui naissent sur un carré de `coteDuVolume` de côté, à
  `hauteurDeChute` au-dessus du sol, et tombent droit à `vitesseDeChute` jusqu'au
  sol, où ils meurent. Le carré couvre la salle et le bord du champ ; il ne suit pas
  la caméra.
- **Sa densité, la taille et l'opacité d'un flocon ont chacune leur plafond** dans
  la donnée, et les réglages sont refusés au-dessus : des réglages en faute
  n'allument aucune neige. Le plafond de l'opacité reste sous l'alpha de la zone du
  danger (0,6) : un flocon n'est jamais plus opaque qu'une attaque.
- **Elle est déjà là au lancement** : le système est préchauffé d'une chute entière.
- **Elle ne touche à rien** : ni collision, ni ombre, ni lumière. Ce n'est pas un
  signal du temps : elle ne lit pas l'horloge et ne bat pas.
- Les flocons portent `Rendu/Neige.mat` (des particules non éclairées,
  transparentes, froides), en disques aux bords doux.
- À essayer manette en main : dans une salle pleine, la neige qui tombe ne gêne
  jamais la lecture des zones.

Ces chiffres vivent dans `unity/Assets/Larsen/Ambiance/ReglagesDeLaNeige.asset`, et
`NeigeQuiTombeTests` garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| densité | `densite` | 60 flocons/s |
| plafond de la densité | `densiteMaximale` | 150 flocons/s |
| taille d'un flocon | `taille` | 0,07 m |
| plafond de la taille | `tailleMaximale` | 0,15 m |
| opacité d'un flocon | `opacite` | 0,45 |
| plafond de l'opacité | `opaciteMaximale` | 0,5 |
| vitesse de chute | `vitesseDeChute` | 1 m/s |
| couleur d'un flocon | `couleur` | (0,85 ; 0,9 ; 1) |
| côté du volume | `coteDuVolume` | 50 m |
| hauteur de chute | `hauteurDeChute` | 8 m |

### Les réglages de l'ambiance

Ces chiffres vivent dans `unity/Assets/Larsen/Ambiance/ReglagesDeLAmbiance.asset`,
et un test garde ce tableau égal à l'asset. Ce sont des valeurs de départ, à revoir
manette en main.

| réglage | champ | valeur |
|---|---|---|
| couleur de la lumière de la salle | `salle.couleurDeLaLumiere` | (0,55 ; 0,68 ; 0,95) |
| intensité de la lumière de la salle | `salle.intensiteDeLaLumiere` | 0,7 |
| couleur de l'éclairage ambiant de la salle | `salle.couleurAmbiante` | (0,05 ; 0,07 ; 0,12) |
| lueur du décor de la salle | `salle.lueurDuDecor` | (0,5 ; 0,18 ; 0,05) |
| couleur de la lumière de la halte | `halte.couleurDeLaLumiere` | (0,95 ; 0,7 ; 0,5) |
| intensité de la lumière de la halte | `halte.intensiteDeLaLumiere` | 0,55 |
| couleur de l'éclairage ambiant de la halte | `halte.couleurAmbiante` | (0,09 ; 0,075 ; 0,08) |
| lueur du décor de la halte | `halte.lueurDuDecor` | (0,9 ; 0,38 ; 0,1) |
| couleur de la lumière du boss | `boss.couleurDeLaLumiere` | (0,5 ; 0,5 ; 0,95) |
| intensité de la lumière du boss | `boss.intensiteDeLaLumiere` | 0,85 |
| couleur de l'éclairage ambiant du boss | `boss.couleurAmbiante` | (0,03 ; 0,04 ; 0,09) |
| lueur du décor du boss | `boss.lueurDuDecor` | (0,42 ; 0,13 ; 0,06) |
| teinte de la lumière au couplet | `teintesDesSections[0]` | (0,4 ; 0,55 ; 0,95) |
| teinte de la lumière au refrain | `teintesDesSections[1]` | (0,22 ; 0,55 ; 0,8) |
| teinte de la lumière au pont | `teintesDesSections[2]` | (0,55 ; 0,45 ; 0,9) |
| teinte de la lumière au final | `teintesDesSections[3]` | (0,56 ; 0,58 ; 0,66) |
| durée du fondu | `dureeDuFondu` | 0,8 s |
| amplitude du battement | `amplitudeDuBattement` | 0,35 |
| durée du battement | `dureeDuBattement` | 0,45 temps |
| accent du premier temps de la mesure | `accentDeLaMesure` | 0,5 |
| amplitude maximale | `amplitudeMaximale` | 0,6 |
| contraste minimal du danger | `contrasteMinimalDuDanger` | 3 |
| contraste minimal des corps | `contrasteMinimalDesCorps` | 2 |

### L'ambiance des Orgues

L'ambiance du second lieu existe en données : `unity/Assets/Larsen/Ambiance/AmbianceDesOrgues.asset`,
du type de celle de l'arène (`ReglagesDeLAmbiance`). Le lieu des Orgues la pose dès
qu'il est choisi, en fondu (`dureeDuFondu`, compté sur l'horloge audio) depuis ce
qui se voyait, et sans fondu au lancement quand c'est le lieu enregistré (« Les
lieux en scène »).

- **Vert-de-gris et cuivre pâle.** Les lumières et les quatre teintes de section sont
  un vert bleuté pâle, comme une patine de cuivre : la halte est plus douce (moins
  intense, moins saturée), le boss plus dense (plus intense, éclairage ambiant plus
  sombre), et les quatre teintes se distinguent l'une de l'autre. La lueur du décor
  est un cuivre pâle, désaturé et sombre ; les éclairages ambiants sont sombres et
  froids.
- **Toutes froides, jamais dans la famille du danger**, au repos comme au sommet du
  battement. Le vert-de-gris est voisin du vert spectral du danger : les lumières
  et les teintes restent sous la saturation 0,45, ou ont une teinte plus bleue
  que la famille (la lumière du boss, (0,34 ; 0,62 ; 0,66), et la teinte du
  refrain, au ras de la famille).
- **Le battement, le fondu, le plafond et le contraste minimal sont ceux de l'arène** :
  `dureeDuFondu` 0,8 s, `amplitudeDuBattement` 0,35, `dureeDuBattement` 0,45 temps,
  `accentDeLaMesure` 0,5, `amplitudeMaximale` 0,6 (l'amplitude accentuée, 0,525, reste
  sous le plafond), `contrasteMinimalDuDanger` 3 et `contrasteMinimalDesCorps` 2.
- **Le contraste du danger**, sur la neige et la lumière de l'arène, va de 3,52 (le boss
  à la teinte du final, au sommet) à 6,12 (le boss à la teinte du pont, au creux) : tous
  les cas tiennent au-dessus du minimum de 3.
- À revoir manette en main, une fois le lieu joué : le vert-de-gris, le cuivre et la
  densité du boss, qui sont des valeurs de départ.

| réglage | champ | valeur |
|---|---|---|
| couleur de la lumière de la salle | `salle.couleurDeLaLumiere` | (0,48 ; 0,78 ; 0,7) |
| intensité de la lumière de la salle | `salle.intensiteDeLaLumiere` | 0,7 |
| couleur de l'éclairage ambiant de la salle | `salle.couleurAmbiante` | (0,04 ; 0,07 ; 0,07) |
| lueur du décor de la salle | `salle.lueurDuDecor` | (0,19 ; 0,145 ; 0,12) |
| couleur de la lumière de la halte | `halte.couleurDeLaLumiere` | (0,6 ; 0,8 ; 0,74) |
| intensité de la lumière de la halte | `halte.intensiteDeLaLumiere` | 0,55 |
| couleur de l'éclairage ambiant de la halte | `halte.couleurAmbiante` | (0,07 ; 0,09 ; 0,09) |
| lueur du décor de la halte | `halte.lueurDuDecor` | (0,17 ; 0,135 ; 0,115) |
| couleur de la lumière du boss | `boss.couleurDeLaLumiere` | (0,34 ; 0,62 ; 0,66) |
| intensité de la lumière du boss | `boss.intensiteDeLaLumiere` | 0,85 |
| couleur de l'éclairage ambiant du boss | `boss.couleurAmbiante` | (0,025 ; 0,05 ; 0,055) |
| lueur du décor du boss | `boss.lueurDuDecor` | (0,2 ; 0,15 ; 0,12) |
| teinte de la lumière au couplet | `teintesDesSections[0]` | (0,4 ; 0,72 ; 0,62) |
| teinte de la lumière au refrain | `teintesDesSections[1]` | (0,3 ; 0,8 ; 0,74) |
| teinte de la lumière au pont | `teintesDesSections[2]` | (0,45 ; 0,65 ; 0,74) |
| teinte de la lumière au final | `teintesDesSections[3]` | (0,72 ; 0,88 ; 0,8) |
| durée du fondu | `dureeDuFondu` | 0,8 s |
| amplitude du battement | `amplitudeDuBattement` | 0,35 |
| durée du battement | `dureeDuBattement` | 0,45 temps |
| accent du premier temps de la mesure | `accentDeLaMesure` | 0,5 |
| amplitude maximale | `amplitudeMaximale` | 0,6 |
| contraste minimal du danger | `contrasteMinimalDuDanger` | 3 |
| contraste minimal des corps | `contrasteMinimalDesCorps` | 2 |

### Ses preuves

- Les tests EditMode `Larsen.Tests`, joués par le passage du PC :
  - `ReglagesDeLAmbianceTests` : l'asset livré est entièrement réglé ; il a une
    teinte par section du morceau du boss ; l'amplitude accentuée est sous le
    plafond ; chaque faute est refusée par une phrase qui nomme son champ ; aucune
    couleur n'est dans la famille du danger ;
  - `BattementDeLAmbianceTests` : à 30, 60 et 144 images par seconde sur l'horloge
    simulée, le sommet tombe sur chaque temps à une image près, le temps vrai
    calculé en décimal depuis le tempo ; rien ne bat avant le premier échantillon ;
    le battement suit le boss dès son premier temps, et jugé au tempo des salles il
    ne tomberait plus ; aux Orgues choisis, il suit leur morceau dès son premier
    temps, à 100 battements par minute ; un relevé sans aucun temps échoue, et un battement en retard
    de deux images est vu ; l'amplitude ne dépasse jamais le plafond sur une
    minute, et un plafond abaissé est atteint sans être dépassé ;
  - `AmbianceDeLAreneTests` : la salle en combat, la halte à la halte, le boss dès
    l'entrée par le cercle ou par la porte ; la teinte de la section entendue, et
    pas celle de la section demandée ; la part du fondu égale au temps audio passé
    sur sa durée ; la relance rend la salle, et ni collision ni place ne bouge ; la
    scène pose l'ambiance reliée au jeu, déjà au repos de la salle ;
  - `CouleurDuDangerTests` : les couleurs des trois ambiances et des teintes
    entrent dans le parcours de l'écran, au repos et au sommet, et aucune n'est dans
    la famille du danger ; la matière du sol de l'enclos, chaque couleur de sa
    texture fois sa couleur de base, et `Lieu/Muret.mat` non plus, et une matière
    d'enclos forgée verte est vue par sa couleur de base et par ses texels ;
  - `ContrasteDuDangerTests` : le contraste de chaque ambiance et de chaque teinte,
    au creux et au sommet, sur la neige du champ et sur le sol de l'enclos (à ses
    deux texels extrêmes, lus dans le fichier de sa texture, le plus faible
    comptant : le plus clair avec la zone livrée, le plus sombre avec une zone
    forgée noire) ; près des feux de la
    première salle, sur le sol de son enclos ; une ambiance forgée trop proche du
    danger est refusée, une neige forgée blanche aussi, et un sol d'enclos forgé
    blanc (son texel le plus clair porté au blanc, puis sans texture) aussi ;
  - `LointainDeLAreneTests` : le champ de neige, sans collisionneur, sous le sol,
    couvre ce que la caméra voit avant la fin de la brume ; la brume, linéaire,
    commence après la plus grande profondeur de l'arène ; le fond de la caméra est
    la couleur de la brume et son plan lointain est au-delà de sa fin ;
  - `NeigeQuiTombeTests` : les réglages de la neige sont entièrement réglés, chaque
    refus nomme son champ (un plafond dépassé, un zéro, un NaN) ; le plafond de
    l'opacité est sous l'alpha du danger ; la scène porte une seule neige, reliée
    aux réglages livrés, sans collisionneur ; `Appliquer` donne aux flocons la
    densité, la taille, l'opacité, la couleur et la chute des réglages, sans
    collision ni ombre, et des réglages au-dessus d'un plafond n'allument rien ; le
    tableau « La neige » est égal à l'asset ;
  - `ReglesDeLAmbianceTests` : le tableau « Les réglages de l'ambiance », égal à
    l'asset, une ligne par valeur ;
  - `AmbianceDesOrguesTests` : l'asset des Orgues est entièrement réglé et a ses quatre
    teintes ; aucune de ses couleurs n'est dans la famille du danger, au repos et au
    sommet du battement ; le contraste de chaque ambiance et de chaque teinte tient au
    creux et au sommet, tous les cas étant jugés ; une ambiance forgée trop proche du
    danger est refusée ; le tableau « L'ambiance des Orgues » est égal à l'asset, une
    ligne par valeur, et il n'est pas celui de l'arène. `CouleurDuDangerTests`
    parcourt aussi l'ambiance des Orgues ;
  - `LisibiliteDuLieuTests` (« La mesure sur l'image ») : sur des images forgées, le
    rapport est celui de WCAG, chaque code d'un masque se relit, le contraste d'une
    zone et d'un corps forgés est celui qu'on calcule à la main, une zone sans pixel
    n'a pas de contraste (-1) et sa faute la nomme, un corps terne, un décor sur une
    silhouette et un pixel vert hors des zones sont vus, un échantillon vide ou sans
    un décor attendu échoue ; l'écart de clarté d'un sol forgé sur un champ forgé est
    celui qu'on calcule à la main, et jugé, un écart sous son minimum, un sol de la
    clarté du champ et une image sans champ sont vus ; un corps sous le minimum, un
    corps qui se voit autant ou mieux que sa zone, un corps ou une zone non mesurés
    sont vus (`FautesDuCorpsSousSaZone`). Au centre de la salle du départ, au creux
    et au sommet du battement, le pillard de Meshy éclairci tient le minimum des
    corps sous le contraste de sa zone ; monté par une copie en mémoire du catalogue
    dont la part du contact est à 0, il est vu sous le minimum aux deux battements.
    Sur la première scène, chaque décor de la donnée tient la
    règle, au centre et aux quatre coins ; rouge d'abord, un tertre forgé haut devant
    le héros, un feu forgé vert et une neige forgée opaque sont vus, chacun par sa
    faute ; le tertre forgé est posé sans modèle au catalogue, en butte qui monte
    au haut de sa boîte, et sa hauteur rendue est mesurée d'abord (« l'essai ne
    prouve rien » sous 6 m) ; la première salle, au centre, tient `contrasteDuSol` sur le champ, et
    son sol forgé dans la matière du champ est vu ; ses murets y sont du décor, et
    un muret sud forgé à 6 m devant le héros, à 2,5 m du bord, le recouvre sur
    l'image, quand les murets livrés ne le recouvrent pas ; le muret forgé est
    posé sans modèle au catalogue (une copie de celui de la scène sans
    `decor:muret`), en pavé qui remplit sa boîte, et sa hauteur rendue est
    mesurée d'abord : sous 6 m, l'essai échoue (« l'essai ne prouve rien »), les
    murets livrés restant jugés avec le vrai catalogue ;
  - `AmbianceDeLAreneTests` : figée, l'ambiance est au repos du lieu et de la teinte
    imposés, au battement imposé borné à 0 et au plafond ; libérée, elle suit le jeu ;
  - `ReglagesDeLAmbianceTests` : `contrasteMinimalDesCorps` à 1, à 0 ou sans nombre est
    refusé, le champ nommé.
- La capture `-larsenScenario lieu` : quatorze photos, `a-serie-1-salle-1` à
  `l-serie-3-salle-4` (chaque fichier de la run chargé par la salle), `m-halte` (la run
  menée jusqu'à sa halte, l'étal, son feu et la veilleuse là) et `n-boss` (le boss
  engagé, ses zones visibles lues comme des zones du danger). Chacune montre de trois
  quarts la moitié nord-est du sol et le décor au-delà, le héros et un ennemi de chaque
  type que la salle fait entrer (de chaque type de la run à la halte et au boss) à
  mi-annonce avec sa zone, au premier temps d'une mesure, le fondu fini. Chacune
  mesure sa vue (« La mesure sur l'image ») et échoue sur la moindre faute ; elle
  échoue aussi si le décor ou l'ambiance n'est pas celle du lieu, ou si le battement
  n'est pas au sommet. `a-serie-1-salle-1` échoue aussi si ses murets ne sont pas
  posés, si un bord reste allumé, si son sol n'a pas la matière de l'enclos, ou si
  l'écart de clarté de son sol sur le champ est sous `contrasteDuSol`, si un ennemi
  posé porte un corps d'essai, ou si son pillard ne porte pas le corps de Meshy ; une autre
  photo, si des murets y sont posés. La ligne de chaque photo dit l'écart de clarté
  du sol sur le champ. Chacune écrit sa ligne dans `lieu--lisibilite.txt`, dans le
  dossier des captures : le décor, la zone et le corps au plus faible contraste, leur
  luminance et celle de leur sol, les pixels comptés. C'est la planche que le
  propriétaire lit avec les photos.
- La capture `-larsenScenario ambiance` : six photos, `1-salle-creux`,
  `2-salle-sommet`, `3-halte`, `4-boss-couplet`, `5-boss-refrain` et `6-champ-et-neige`,
  avec un témoin de la zone du danger posé dans chacune. Chacune échoue si l'ambiance
  lue n'est pas celle attendue, si la scène n'a pas exactement une neige, si elle ne
  montre aucun flocon, ou si le témoin ne porte pas la matière du danger du catalogue.
  La sixième reprend la scène de la cinquième, vue de plus haut et de plus loin, dans
  la même direction : elle échoue si la brume n'est pas allumée et linéaire, si le
  champ de neige manque, est éteint ou ne porte pas la matière du sol, si le haut de
  l'image n'est pas plus profond, le long de l'axe de la caméra, que le début de la
  brume, ou si le témoin, les quatre coins du sol et deux rendus du décor ne sont pas
  dans l'image.
- La capture `-larsenScenario orgues` rejoue ses trois premières photos sous la
  lumière des Orgues : `1-lumiere-creux`, `2-lumiere-sommet` et `3-halte`. Le temps
  de la capture seulement, l'ambiance de l'arène prend `AmbianceDesOrgues.asset` ;
  la scène enregistrée et le contrôle ne changent pas. Chacune échoue si l'ambiance
  lue n'est pas celle des Orgues, ou si la lumière n'a pas la couleur des Orgues
  pour son lieu, son fondu fini. Ses deux dernières photos montrent les ennemis
  des Orgues (« Les ennemis »).

### Ce que le propriétaire essaie manette en main

Couper le son et suivre le temps du pied à la lumière, dans une salle et au boss.
Dire si l'arène a l'ambiance voulue : une nuit de neige, froide, la braise pour
seule chaleur. Voir la halte se réchauffer d'un regard. Dans une salle pleine, lire
les zones vertes sans chercher. Au boss, voir la teinte changer quand le refrain éclate. Vérifier
que le battement reste doux et que les zones du danger se voient toujours le mieux.
Ces sensations ne se prouvent pas par une commande.

## Les chiffres des dégâts

Ce que font les coups se lit d'un coup d'œil : chaque coup que le héros porte
écrit un instant ses dégâts à côté de la cible touchée, chaque coup qu'il reçoit
écrit ce qu'il lui coûte à côté de lui. Les chiffres montrent ce que le combat
fait déjà : ils ne changent ni un dégât, ni une vie, ni un geste. Leur code est
`ChiffresDesDegats` (le composant et sa toile) et `ChiffresALEcran` (le modèle,
sans scène).

**Un coup porté.** À l'image où une cible encaisse un coup du héros (un pillard,
le mannequin, le boss : toute cible), un chiffre s'écrit, égal aux dégâts qu'elle
reçoit, bonus du temps et du butin compris, arrondi à l'entier comme
`Mathf.RoundToInt` (22,5 s'écrit « 22 »). Un coup qui touche plusieurs cibles en
écrit un sur chacune. Sa taille et sa teinte viennent de la donnée du coup
(`echelleDuChiffre` et `chiffreDore` de chaque coup de la suite et du coup de dash,
`echelleDuChiffreDeLaSpeciale`, `chiffreDeLaSpecialeDore`,
`echelleDuChiffreDeLUltime`, `chiffreDeLUltimeDore`), chacune sous son plafond :

| coup | taille | teinte |
|---|---|---|
| premier et deuxième coups de la suite, spéciale | 22 points | blanc chaud |
| troisième coup de la suite, ultime | 1,5 fois : 33 points | or |
| coup de dash | 1,25 fois : 28 points | or |

Avec les réglages livrés, la suite sur le mannequin hors du temps écrit « 15 »,
« 15 », « 30 » ; le coup de dash « 20 » ; sur le temps, « 22 », « 22 », « 45 » et
« 30 ». Un coup dont la donnée n'a pas d'échelle de chiffre est déclaré au
démarrage (`ReglagesDuHeros.FautesDesChiffres`, « HÉROS : … » au journal) et
n'écrit rien : son style ne se devine pas. Le coup reste jouable. Le coup
qu'une parade renvoie blesse l'ennemi sans être un coup du héros : il n'écrit
rien (à revoir à la démo).

**Un coup reçu.** À l'image où le héros perd de la vie, « −N » s'écrit à côté de
lui, en rouge clair, N étant les points de vie vraiment perdus fois
`valeurDUnPointDeVie` (10) : un coup de pillard écrit « −10 », un coup de lourd
« −20 », et le dernier coup n'écrit que ce qu'il restait (« −10 » pour un coup de
lourd sur le dernier carré). La règle reste en points entiers : cinq points de
vie, 1 ou 2 par coup, et le héros encaisse autant de coups qu'avant (cinq coups
de pillard, trois de lourd). Un coup paré (bloqué ou renvoyé) ou traversé d'un
dash n'écrit rien.

**Le mouvement.** Un chiffre part de `hauteurDuChiffre` (0,4 m) au-dessus de la
tête de ce qui est touché, le haut de son corps, et reste à ce point du monde
même si la cible recule. Il monte de `monteeDuChiffre` (0,8 m) en
`dureeDuChiffre` (0,6 s, plafond `dureeMaximaleDuChiffre`, 1 s), en ligne droite,
en secondes de jeu : le ralenti de fin de salle le ralentit. Il est plein la
première moitié de sa durée, s'efface en ligne droite sur
la seconde, puis disparaît. Deux chiffres vivants de suite sur la même cible
s'écartent de côté, sans hasard : le premier au milieu, puis
`decalageDeCoteDuChiffre` (28 pixels) à droite, autant à gauche, deux pas à
droite… ; le premier passé, le suivant repart du milieu. Au plus
`chiffresMaximaux` (24) chiffres vivent ensemble : au-delà, le plus ancien cède
sa place. Chacun a un contour sombre de `epaisseurDuContourDuChiffre` (2 pixels).

**La lisibilité.** Aucune teinte de chiffre n'est de la famille du danger
(« Les règles qui ne se négocient pas »). À chaque image, le rectangle d'un
chiffre ne coupe ni la zone à l'écran d'une attaque qui n'est pas tombée (le
contour de chaque zone visible d'un ennemi ou du boss, projeté sur l'écran), ni
un rectangle de l'interface (les jauges, la rangée du combo, les cases, la
bourse, le bandeau, la rangée repliée du panneau, la barre du boss, chacun de la
fonction de son écran ; le panneau des commandes entier quand il se montre ; la
carte du butin quand elle se montre). Sinon il va à la place libre la plus
proche, à `deplacementMaximalDuChiffre` (80 pixels) au plus ; s'il n'y en a pas,
il ne s'écrit pas à cette image, et vit sans se voir. Un chiffre loin hors de
l'écran ne s'écrit pas non plus.

**La toile.** Elle est fabriquée à l'éveil du héros, par script, dans sa scène,
jamais posée dans la scène, avec ses `chiffresMaximaux` textes, et les glyphes
des chiffres sont demandés à la police à chaque taille qu'un coup peut prendre :
écrire un chiffre en combat ne fabrique ni texte ni glyphe. Elle passe sous la
pause et ne reçoit aucune entrée. Le héros relevé efface ses chiffres.

**Le réglage de la pause.** « Chiffres des dégâts » (affichés au départ, « Le
jugement du temps ») : ◄ les cache, ► les affiche, valider les bascule, et le choix
s'enregistre dans `temps.json` sous `chiffresCaches`. Cachés, aucun chiffre n'est
posé, et ceux qui vivent s'effacent à l'image suivante.

Les chiffres vivent dans `ReglagesDuHeros.asset`, sous l'en-tête « Les chiffres
des dégâts » (leur tableau est celui des réglages du héros, avec leurs plafonds),
et le banc de réglage en montre trois : la durée, la montée, la taille.

### Ses preuves

- Des tests EditMode (`Larsen.Tests`), `ChiffresDesDegatsTests` :
  - un vrai héros frappe un pillard puis le mannequin, sur le temps et hors du
    temps : chaque coup de la suite, le coup de dash, la spéciale et l'ultime
    écrivent les dégâts que les données leur donnent, à leur taille et dans leur
    teinte, sur la cible touchée ; « 15 », « 15 », « 30 » doré et « 20 » doré sur
    le mannequin ; un relevé vide, un chiffre ou une teinte faux, un jugement
    manqué sont vus ;
  - un coup reçu écrit les points perdus fois 10, lus dans les dégâts du pillard
    et du lourd, en rouge clair, au-dessus du héros ; le héros tombe en cinq coups
    de pillard et trois de lourd ; le vrai coup d'un pillard reçu écrit « −10 »,
    paré sur le temps, paré hors du temps ou traversé, il n'écrit rien ;
  - la première salle jouée en entier avec ses dix pillards, aux quatre tailles
    d'écran : à chaque image, aucun chiffre écrit ne coupe une zone en attente,
    projetée de son disque, ni un rectangle de l'interface ; jamais plus de 24 ; la
    preuve échoue si aucun chiffre ne s'écrit près d'une zone, si aucun coup reçu
    ne s'écrit, ou si aucun chiffre, à sa place voulue, n'aurait coupé une zone ou
    l'interface ; un chiffre forgé sur une zone ou sur l'interface est vu ;
  - à 30, 60 et 144 images par seconde, un chiffre vit avant sa durée et a
    disparu après ; il monte en ligne droite et s'efface sur la seconde moitié ;
    le décalage de côté et le plus ancien qui cède sa place ; la place voulue, la
    plus proche à 80 pixels au plus, ou aucune ;
  - cachés dans les préférences, aucun chiffre n'est posé, et ceux qui vivent
    s'effacent ; la toile, fabriquée avec le héros avant tout coup, sous la pause,
    sans entrée ; un chiffre libre s'écrit au point projeté au-dessus de la tête ;
  - préparés, les 24 textes sont là avant tout coup, et les glyphes des chiffres
    à chaque taille d'un coup (celles de la suite, du dash, de la spéciale, de
    l'ultime et d'un coup reçu) ; écrire 25 chiffres ne fabrique aucun texte
    (rouge d'abord : sans préparation, aucun texte n'est là) ;
  - cachés par la ligne « Chiffres des dégâts » de la pause elle-même (et non en
    écrivant la préférence), ni le coup porté sur le mannequin ni le coup reçu ne
    posent de chiffre ; la même ligne remise sur « affichés », le même coup en
    pose un (la preuve sait échouer).
- `MannequinTests` : le nom avant le premier coup, tu au premier coup, rien
  au-delà ; ce que le mannequin retient de chaque coup et la charge de l'ultime
  lisent le même jugement ; son chiffre dit les dégâts reçus.
- La capture `-larsenScenario mannequin` (« b-chiffre-hors-du-temps ») : le nom
  tu, le chiffre « 15 » au-dessus du mannequin, hors de l'interface.
- La capture `-larsenScenario chiffres`, regardée à l'œil, quatre photos, le temps
  du jeu arrêté (un chiffre y reste plein) :
  - « a-trois-coups-sur-le-mannequin » : la caméra approchée, le héros qui a porté
    les trois coups de la suite hors du temps, le nom du mannequin tu, et les trois
    chiffres vivants ensemble au-dessus de lui, chacun un peu plus monté que le
    suivant : « 15 », « 15 », puis « 30 » plus gros et doré, hors du panneau des
    commandes et du reste de l'interface ;
  - « b-coup-recu-sur-le-heros » : le coup d'un pillard reçu, « −10 » en rouge clair
    près du héros, hors de l'interface, la jauge de vie avec un carré éteint ;
  - « c-pillards-et-leurs-zones » : la première salle lancée, quatre pillards autour
    du héros (la salle en compte dix en trois vagues, jamais plus de quatre
    ensemble), deux zones du danger visibles au sol ; un chiffre sur chaque pillard
    qui lui trouve une place, dont un « 30 » doré, et « −10 » au-dessus du héros :
    aucun ne coupe une zone ni l'interface ;
  - « d-pause-sur-les-chiffres » : la pause ouverte sur sa ligne « Chiffres des
    dégâts : affichés », choisie, sur des préférences neuves.
  Chaque scénario échoue s'il ne voit pas ce qu'il montre : un chiffre manquant, au
  mauvais texte, à la mauvaise taille ou teinte, hors de la photo, sur une zone qui
  se voit ou sur un rectangle de l'interface ; un chiffre qui ne trouve aucune place ;
  une cible hors de la photo ; moins de deux zones visibles ou de deux chiffres
  montrés ; aucun chiffre doré montré ; une pause qui n'est pas sur la ligne des
  chiffres, ou qui ne les dit pas affichés.

### Ce que le propriétaire essaie manette en main

Il nettoie la salle et dit si les chiffres se lisent d'un coup d'œil sans gêner la
lecture des attaques, si le troisième coup et le coup de dash se reconnaissent à
leur chiffre, et si « −10 » se voit sans masquer Brandr. Il cache les chiffres dans
la pause et reprend : plus un chiffre.

## Les légendes de l'arène

L'arène dit au joueur ce qu'il peut faire et ce qu'il regarde, sans qu'il ait rien
à deviner. Elle affiche ce que le jeu fait déjà : rien de ce qu'un geste fait ne
change, aucune liaison non plus.

**Ce que le panneau affiche.** Un panneau sombre et plein, dans le coin bas gauche
de l'écran, en icônes et sans aucune phrase : une rangée par enchaînement de l'arme
portée, ses boutons, une pointe, puis le coup qu'ils donnent.

- La suite : autant d'appuis d'attaque que la suite de l'arme a de coups (trois
  aujourd'hui ; une arme qui n'enchaîne pas en montre un), puis les trois coups, le
  dernier plus gros ;
- le dash puis l'attaque, puis le coup de dash ;
- la parade ; la spéciale ; l'ultime ;
- puis marcher, dasher, équiper (l'objet du seuil, « Le butin ») et la pause, qui ne
  donnent pas de coup, deux par ligne.

Les boutons sont dessinés par le jeu : le losange des quatre boutons, celui qu'on
presse allumé avec son signe (une lettre sur une manette Xbox ou un Steam Deck, une
forme sur une manette PlayStation), un bouton de tranche, une gâchette, un stick,
Start ; au clavier, une touche et son nom, la souris et son bouton allumé. Ce sont
ceux du dernier appareil qui a donné une entrée (« L'appareil du joueur », plus
bas). Les pictogrammes des coups sont dessinés par le jeu aussi, originaux, en
teinte froide. Ce que le temps donne à chaque geste a quitté le panneau : les règles
se disent à la pause.

**Ce que dit la pause.** La page « Commandes et règles » de la pause (« Le jugement du
temps ») montre à gauche le panneau entier en icônes, les mêmes rangées que celui de
l'arène, avec les boutons de l'appareil du joueur, refaites à chaque ouverture : une
liaison changée s'y voit, et aucune ligne en texte ne les double. Les cinq phrases de
règles sont à droite, refaites de même :

- la zone qui se remplit sous l'ennemi annonce son coup, qui tombe quand elle est
  pleine ;
- hors du temps, rien n'est perdu ;
- la vie : chaque coup reçu éteint des carrés (les dégâts de son attaque : 1 pour
  la plupart des coups, 2 pour le lourd et l'onde du boss) ; au dernier, le héros
  tombe : un geste relance la run, la vie pleine. La phrase ne dit « un carré »
  que si tous les dégâts du catalogue et du boss valent 1
  (`LegendesDesCommandesTests` lit les dégâts livrés et le prouve) ; ces dégâts
  sont à revoir à la démo ;
- le combo : +1 par geste sur le temps, −`chuteSurUnCoup` par coup reçu ; sans geste
  juste, les carrés à côté du combo, ceux de la rangée fixe du coin haut gauche,
  s'éteignent, un par temps : les `tempsAvantLErosion` éteints, −`erosionParTemps` par
  temps. Avec les réglages livrés : « Combo : +1 par geste sur le temps, −8 par coup
  reçu. Sans geste juste, les carrés à côté du combo s'éteignent, un par temps ; les 4
  éteints, −1 par temps. » La phrase ne parle ni du morceau ni d'aucune couche : le
  combo n'en ouvre pas, et ce que le héros porte ne la change pas, ni sa hauteur.
  Chaque chiffre se lit dans `ReglagesDesCouches` : elle change avec eux, et la page
  ne la porte pas sans ces réglages (quatre phrases) ;
- l'ultime : chaque geste sur le temps ajoute `chargeParGesteJuste` à sa jauge ;
  pleine (`chargeMaximaleDeLUltime`), il peut partir, et elle se vide. Ses chiffres
  se lisent dans les réglages du héros.

**Où il s'arrête.** Entier, le panneau fait 296 pixels de haut depuis la marge
avec les réglages livrés (20 de rembourrage, sept lignes d'icônes de 36, six espaces
de 4), sous sa hauteur maximale de 312 ; replié, 44 (une icône de 36 et 4 de
rembourrage en haut et en bas), sa hauteur maximale. Les deux font 380 pixels de
large, et leurs icônes tiennent dedans dans chaque famille de boutons. Son
rectangle ne coupe ni les cases de l'équipement, ni la rangée du combo, ni les
jauges de la Vie et de l'Ultime, aux quatre tailles d'écran (1280 × 720,
1600 × 900, 1920 × 1080 et 1280 × 800). Sur un écran de 720 de haut, il s'arrête
sous les trois cases, qui se voient avant le cercle.

Le panneau se cache tant qu'un écran a pris la main (la pause ouverte) : tout est
alors caché. **Il ne se montre entier qu'avant le départ de la run** (« La run en
scène ») : dès que le héros entre dans le cercle de la première salle, il se replie
en une seule rangée d'icônes, sur son petit fond plein au coin bas gauche : les coups
de la suite, le coup de dash, la parade, la spéciale, l'ultime, puis le bouton de la
pause, tiré de ses liaisons (une liaison changée change le bouton). La rangée
repliée reste, salle nettoyée et halte comprises, jusqu'à la relance après une
mort : la run n'est plus partie, le panneau revient entier. La run finie, l'écran
de fin a la parole : tout est caché. La rangée repliée reste hors du disque de sol
comme le panneau. Un panneau sans run reliée (une scène d'essai qui joue une salle
seule) garde la règle de la salle : il se replie pendant le combat et revient entier
salle nettoyée. **Le combat du boss compte comme une run partie** : le panneau se
replie dès l'entrée dans le cercle du boss, et revient entier à la relance. Le boss
tombé, l'écran « Boss vaincu » a la parole : tout est caché.

**L'allumage.** À l'image où le héros lance un coup, le pictogramme de ce coup
s'allume en doré (`couleurDeLAllumage`), entier comme replié, pendant
`dureeDeLAllumage` (0,35 s de jeu, plafond `dureeMaximaleDeLAllumage`, 0,6 s), et lui
seul : le coup de la suite qui part (celui de son rang, figé à la pression), le coup
de dash, la parade, la spéciale, l'ultime. Un coup suivant prend sa place ; un dash,
qui n'est pas un coup, n'allume rien.

**Ce que le bandeau affiche.** Où l'on en est, sans phrase de règle : les règles
se disent à la pause. Une phrase courte sur un fond plein, dans le coin haut droit
de l'écran, qui commence par une majuscule :

- dans une run, le rang de la salle sur le nombre de salles de la run, puis,
  séparé par un point médian, l'état de la salle :
  - tant qu'elle attend, le rang seul : « Salle 1 sur 12 » ;
  - la salle lancée, avant sa première vague : « Salle 3 sur 12 · vague 1 dans
    8 temps », le nombre étant les temps de combat qui restent avant la première
    vague, un de moins à chaque temps ; la pause ne le fait pas avancer ;
  - pendant le combat : « Salle 3 sur 12 · vague 2 sur 3 », la dernière vague
    entrée, sur leur nombre ;
  - la salle nettoyée : « Salle 3 sur 12 · nettoyée » ;
  - à la halte, un seul mot : « Halte » ;
- sans run reliée, l'état de la salle seul (« Vague 1 dans 8 temps », « Vague 2
  sur 3 », « Nettoyée »), et rien tant que la salle attend ;
- pendant le combat du boss, un seul mot : « Boss », quel que soit l'état de la
  salle ;
- sans salle, avec une salle ou une run que le cœur refuse, tant qu'un écran a
  pris la main, quand le héros est tombé (l'écran de mort le dit), la run finie
  (l'écran de fin le dit) et le boss tombé (l'écran « Boss vaincu » le dit), il est
  caché.

Le milieu de l'écran reste libre : c'est là que le combat se joue. Le bandeau a
le fond et la couleur de texte du panneau, ne reçoit aucune entrée, passe sous
la toile de la pause, et son rectangle se calcule de ses réglages : il reste
hors du héros, du disque de sol de la borne (plus bas), de la jauge de vie et
du cercle de départ de la salle, qui se voit en entier depuis la place de
départ du héros.

Les carrés du haut de l'écran portent le mot « Vie », et le nombre au-dessus du
héros le mot « combo » (« Le héros », « Le combo »).

**D'où vient chaque rangée.** Jamais d'une icône posée à la main : de ce que le jeu
lie vraiment (`LegendesDesCommandes.Rangees` et `RangeeRepliee`).

- Chaque action publique des entrées du héros (marche, attaque, dash, parade,
  spéciale, ultime, équiper), lue par réflexion, et l'ouverture de la pause ont leur
  rangée. Une action ajoutée plus tard sans icône fait échouer le panneau et ses
  tests : elle ne reste jamais sans légende.
- Un bouton est la première liaison de l'action dans la famille de l'appareil : la
  manette, ou le clavier et la souris. Une action sans liaison de la famille, une
  liaison sans dessin, ou une icône dont le dessin manque est une erreur, jamais une
  case vide.
- Le nombre d'appuis de la suite suit l'arme portée : un genre d'arme a un seul coup.
- Les rangées se dérivent de nouveau à chaque fois que le panneau se montre, entier
  ou replié, et quand l'appareil du joueur ou l'arme portée changent pendant qu'il se
  montre : une liaison changée sous la pause se lit à sa fermeture.

**L'appareil du joueur** (`AppareilDuJoueur`). Le dernier appareil qui a donné une
entrée : un bouton, une touche, un clic, ou un stick poussé au-delà du seuil d'appui
du paquet Input System. La souris qui bouge, la molette et ce qui ne fait que bruire
ne comptent pas. Avant toute entrée, la manette branchée, sinon le clavier. Une
manette PlayStation (DualShock ou DualSense) a ses formes, toute autre manette ses
lettres.

**Les boutons et leurs signes.**

| action | manette à lettres | PlayStation | clavier ou souris |
|---|---|---|---|
| frapper | X, le bouton de gauche du losange | le carré | la souris, bouton gauche |
| dasher | A, le bouton du bas | la croix | Espace |
| parer | LB, la tranche gauche | L1 | la souris, bouton droit |
| spéciale | Y, le bouton du haut | le triangle | E |
| ultime | RB, la tranche droite | R1 | R |
| équiper | B, le bouton de droite | le rond | F |
| marcher | LS, le stick gauche | L | ZQSD (sur un AZERTY) |
| pause | Start | Options | Échap |

- Une touche de lettre porte le nom que lui donne la disposition du clavier du
  joueur : les touches de la marche sont placées comme sur un QWERTY et se lisent à
  leur place (`<Keyboard>/w`), donc la touche dit ZQSD sur un AZERTY, WASD sur un
  QWERTY. Les autres touches ont un nom français fixe : Espace, Échap, Entrée, Tab,
  les flèches.
- Un signe garde la taille du texte du panneau (`tailleDuTexteDuPanneau`, 14 points,
  au-dessus de la taille minimale du texte au Steam Deck) : un signe trop long pour
  sa boîte (« Espace », « Options ») élargit son bouton, jamais ne rapetisse. Il est
  de `couleurDesSignes`, et de la couleur du fond du panneau sur la partie allumée.

**Les dessins** (`DessinDesIcones`). Les boutons, la touche, la souris, les formes et
les pictogrammes sont une donnée, `Ecrans/DessinsDesIcones.txt` (`dessinsDesIcones`
des réglages du héros) : des disques, des anneaux, des traits, des pavés arrondis et
des polygones en coordonnées de 0 à 1, dont certains creusent ce qui est peint avant
eux, et dont l'étiquette dit la partie qui s'allume ou qui porte le signe. Le jeu les
trace une fois, à `resolutionDesIcones` (64) pixels de côté, les bords adoucis. Un
texte qui ne se lit pas est refusé en nommant sa ligne.

**La lisibilité du combat.**

- Le panneau est opaque : le jeu ne se voit pas à travers. Son fond et son texte sont
  dans des couleurs froides, hors de la famille du danger, que la sixième règle
  (« Les règles qui ne se négocient pas ») réserve aux attaques ennemies. Il passe
  sous la toile de la pause.
- Il ne reçoit aucune entrée, et ne couvre jamais le héros ni le sol autour de lui :
  aucune zone qui peut encore le toucher ne passe dessous.
- **La borne.** Une zone dont le coup peut encore toucher le héros a son centre à
  moins de `rayonDeLaZone` + rayon du héros de lui, et se dessine jusqu'à un
  `rayonDeLaZone` plus loin. Le panneau reste donc hors du disque de sol, centré sur
  le héros, de rayon 2 × `rayonDeLaZone` + rayon du héros : 2 × 1,6 + 0,5 = 3,7 m
  aujourd'hui. La borne se tire des réglages de l'ennemi et du corps du héros ; si la
  zone grandit, elle grandit avec.
- **Ce que la caméra en fait.** La caméra suit le héros à 21 m avec un champ de 30° :
  le héros se voit dans le tiers central de l'écran, et le disque tient à peu près
  entre le tiers et les deux tiers de sa largeur. Les coins sont libres, c'est là
  que vit le panneau.
- Le rectangle du panneau se calcule de ses réglages et de ses rangées : sa marge au
  coin, sa largeur, le rembourrage, et une hauteur d'une icône par ligne et des
  espaces. Il ne se mesure jamais à l'écran, et ses icônes tiennent dedans.
- **Ce qu'il ne couvre pas.** Son rectangle s'arrête sous les cases de l'équipement
  et ne coupe ni la rangée du combo, ni les jauges, aux quatre tailles d'écran :
  un panneau rallongé jusqu'aux cases est vu fautif.

### Les réglages du panneau

Ces chiffres vivent dans `unity/Assets/Larsen/Heros/ReglagesDuHeros.asset`, sous
l'en-tête « Le panneau des commandes », avec ceux du mot « Vie » ; un test garde ce
tableau égal à l'asset. Ils sont à revoir manette en main.

| réglage | champ | valeur |
|---|---|---|
| marge du panneau des commandes | `margeDuPanneau` | 16 pixels du coin bas gauche |
| largeur du panneau des commandes | `largeurDuPanneau` | 380 pixels |
| rembourrage du panneau entier | `rembourrageDuPanneau` | 10 pixels |
| taille d'un signe sur un bouton | `tailleDuTexteDuPanneau` | 14 points |
| rangées de la phrase de la zone | `rangeesDeLaPhraseDeLaZone` | 2 rangées |
| rangées de la phrase du hors-temps | `rangeesDeLaPhraseHorsDuTemps` | 2 rangées |
| rangées de la phrase de la vie | `rangeesDeLaPhraseDeLaVie` | 2 rangées |
| rangées de la phrase du combo | `rangeesDeLaPhraseDuCombo` | 4 rangées |
| rangées de la phrase de l'ultime | `rangeesDeLaPhraseDeLUltime` | 2 rangées |
| côté d'une icône du panneau | `tailleDUneIcone` | 36 pixels, la hauteur d'une ligne d'icônes |
| côté d'une icône du panneau replié | `tailleDUneIconeRepliee` | 36 pixels |
| rembourrage du panneau replié | `rembourrageDuPanneauReplie` | 4 pixels autour de ses icônes |
| écart entre deux icônes | `ecartEntreLesIcones` | 4 pixels |
| espace entre deux rangées d'icônes | `espaceEntreLesRangeesDIcones` | 4 pixels |
| hauteur maximale du panneau entier | `hauteurMaximaleDuPanneau` | 312 pixels |
| hauteur maximale du panneau replié | `hauteurMaximaleDuPanneauReplie` | 44 pixels |
| durée de l'allumage d'une icône | `dureeDeLAllumage` | 0,35 s de jeu |
| durée maximale de l'allumage | `dureeMaximaleDeLAllumage` | 0,6 s, plafond de l'allumage |
| résolution des icônes | `resolutionDesIcones` | 64 pixels de côté par texture |

Les cinq lignes des phrases sont les rangées que la page « Commandes et
règles » de la pause réserve à ses phrases : le panneau ne les lit plus, sa hauteur
ne dépend que de ses lignes.

Les couleurs, `couleurDuFondDuPanneau` (un bleu nuit opaque) et
`couleurDuTexteDuPanneau` (un blanc bleuté), sont froides et jamais celle du danger.
De même pour les icônes : `couleurDesPictogrammes` (un bleu clair),
`couleurDesBoutons` (un bleu ardoise), `couleurDuBoutonAllume` (un blanc bleuté) et
`couleurDesSignes` (un blanc bleuté) ; `couleurDeLAllumage` est l'or du héros
(1 ; 0,8 ; 0,3).

### Ses preuves

- Des tests EditMode (`Larsen.Tests`) :
  - `LegendesDesCommandesTests`, les rangées : de la suite (trois appuis, trois
    coups) à la pause, chaque action du héros avec sa rangée ; une arme qui n'enchaîne
    pas montre un seul appui et un seul coup, entier comme replié ; chaque bouton dans
    chaque famille (lettres, formes, touches et souris, ZQSD et WASD) ; changer une
    liaison change son icône et rien d'autre ; une liaison sans icône, une action sans
    liaison de la famille, un dessin manquant, un quatrième coup sans pictogramme
    échouent ; les dessins livrés se lisent et portent leurs étiquettes, un dessin se
    trace de ses couleurs et un texte fautif est refusé en nommant sa ligne ;
    l'appareil du joueur (`InputTestFixture`) : sans manette le clavier, une manette
    branchée prend la main, une DualShock donne ses formes, le dernier appareil
    utilisé change les boutons, un stick à peine poussé et la souris qui bouge ne
    changent rien, et le panneau montré prend les boutons d'une touche pressée ;
  - `LegendesDesCommandesTests`, les touches courtes et les phrases de règles : les
    touches de chaque action du héros et de la pause, de la manette et du clavier
    (« B | F » pour équiper, ZQSD et WASD, les flèches) ; une liaison changée change
    le texte ; une liaison sans nom français, une action sans manette ou sans clavier
    échouent ; aucune des cinq phrases de la page ne dit
    « anneau » ; la phrase de la vie dit que chaque coup éteint des carrés (et jamais
    « un carré » tant qu'un dégât livré diffère de 1), le dernier coup et la relance ;
    la phrase du combo dit les chiffres des réglages des couches, change avec eux, ne
    nomme aucune couche ni le morceau, et échoue sans ces réglages ; la phrase de
    l'ultime suit la charge du réglage ;
  - `PanneauDesCommandesTests` : la toile, fabriquée une fois, sous celle de la pause,
    sans entrée ; les rangées des légendes posées en icônes dans chaque famille (une
    icône par bouton, par pointe et par coup, chacune sa texture, son signe et sa
    forme) ; aucune phrase (les seuls textes sont des signes d'un mot) ; les boutons de
    la famille ; une arme qui n'enchaîne pas (la masse de ferraille) montre un seul
    coup dès que le panneau la voit ; les boutons se dérivent de nouveau quand le
    panneau se remontre (une liaison changée sous la pause), et quand l'appareil
    change pendant qu'il se montre ; une liaison de la pause changée change la rangée
    repliée ; un signe trop long élargit son bouton sans rapetisser ; l'allumage :
    rien avant le premier coup, puis chaque coup (les trois de la suite, le coup de
    dash, la parade, la spéciale, l'ultime) allume son pictogramme, lui seul, entier
    et replié, pendant sa durée, et plus rien après ; un dash n'allume rien ; le fond
    opaque, les couleurs des icônes et des signes ; le rectangle égal à la formule des
    réglages sur sept lignes ; les rectangles entier et replié tiennent 380 × 312 et
    380 × 44, leurs icônes dedans, dans chaque famille (un panneau trop haut, une
    icône hors du panneau, un panneau sans icône sont vus) ; le haut du panneau est
    sous les cases à 720 de haut ; le panneau se cache tant qu'un écran a pris la
    main ; ce qui se voit se décide en une fonction pure ; sans héros, sans réglage ou
    sans dessins, il ne fabrique rien ; avec une run, entier avant le départ, replié
    une fois partie, caché sous la pause et la run finie, entier après la mort ;
    face au boss, replié pendant le combat, caché le boss tombé, entier après la
    remise ; et la géométrie : à 1280 × 720, 1600 × 900, 1920 × 1080 et 1280 × 800
    (Steam Deck), avec la caméra de la scène, ni le héros ni aucun de 32 points du
    cercle de rayon 2 × `rayonDeLaZone` + rayon du héros autour de lui ne tombent sous
    le panneau, ni sous la rangée repliée ; un panneau ou une rangée agrandis jusqu'au
    centre sont vus fautifs, et un `rayonDeLaZone` doublé dans la donnée déplace la
    borne et fait couvrir le disque ; aux mêmes quatre tailles, le rectangle ne coupe
    ni les cases, ni la rangée du combo, ni la Vie, ni l'Ultime ;
  - `BandeauDeLAreneTests` : la phrase exacte de chaque état de la salle, dans une
    run (le rang, le point médian, l'état, « Halte ») et sans run (l'état seul, la
    majuscule, rien en attente) ; rien sans salle, avec une salle éteinte ou
    refusée, sous la pause, quand le héros est tombé, ni la run finie ; la toile,
    fabriquée une fois, sans entrée ; le rectangle égal à la formule des réglages ;
    chaque phrase tient dans ses rangées, jusqu'à la plus longue, « Salle 12 sur
    12 · vague 1 dans 64 temps » (un bandeau six fois plus étroit est vu fautif) ; aux quatre résolutions, il ne couvre ni le héros, ni le disque de la
    borne, ni la jauge, ni le cercle de départ, qui tient à l'écran (un bandeau
    douze fois plus haut, ou étendu à tout l'écran, est vu fautif) ;
  - `JaugeDeVieTests`, `CompteurDuComboTests` : les mots « Vie » et « combo » ;
  - `CouleurDuDangerTests` : les couleurs du panneau fabriqué dans chaque famille (le
    fond, chaque icône, chaque couleur de sa texture, chaque signe, le pictogramme
    allumé), celles des chiffres des dégâts et des deux mots ; un allumage ou un
    chiffre forgé dans la famille du danger est vu ;
  - `AreneTests` : l'arène porte un seul panneau, relié au héros et à ses réglages, un
    seul bandeau, relié au héros ; l'un et l'autre suivent la salle et la run de la
    scène ; et aucune toile n'est posée dans la scène ;
  - `BandeauDeLAreneTests` face au boss : « Boss » seul pendant le combat, quel que
    soit l'état de la salle (la phrase tient dans le bandeau) ; caché sous la pause
    et le boss tombé ; après la remise, la phrase d'avant l'entrée ;
  - `SalleEnSceneTests` : sans run, le bandeau suit la salle de l'attente à la porte
    ouverte, et pendant le combat le panneau se replie en sa rangée d'icônes
    (fond et icônes du panneau entier éteints, rangée repliée allumée), puis revient
    entier la salle nettoyée ;
  - `RunEnSceneTests` : sur la run du jeu, le bandeau dit « Salle 1 sur 12 », le
    compte, la vague, « Salle n sur 12 · nettoyée » et « Halte », et le panneau se
    replie dès le départ ;
  - `ReglesDuHerosTests` : les deux tableaux de réglages du panneau (celui de
    « Le héros » et celui-ci).
- La capture `-larsenScenario mannequin`, regardée à l'œil : le héros placé là où
  le texte du mannequin, au point du monde, passerait sous le panneau des commandes,
  le nom « Mannequin : frappez-le pour essayer vos gestes » entier à côté du panneau ;
  puis le coup hors du temps, le nom tu et le chiffre « 15 » entier au-dessus du
  mannequin ; puis la salle lancée, le panneau replié, le héros au
  même endroit : le nom reste à son point, au-dessus du mannequin, et ne monte pas sur
  la ligne « Vie ». Chaque scénario échoue si le rectangle du texte sort de la photo ou
  coupe un rectangle de l'interface ; le dernier, aussi si le panneau reste entier, si
  la rangée repliée ne se voit pas, si le texte n'est pas à son point du monde ou touche la
  ligne « Vie ».
- La capture `-larsenScenario legendes`, regardée à l'œil, cinq photos avec la caméra
  de jeu à sa distance de jeu :
  - « arene-au-depart-a-la-manette » : l'arène au départ, sans ennemi, le cercle de
    départ à droite du héros, le bandeau qui dit « Salle 1 sur 12 », le mannequin
    qui porte son nom ; le panneau entier posé en icônes, sans aucune phrase, aux
    boutons de la manette à lettres (A, B, X, Y, LB, RB, Start), aucun pictogramme
    allumé, arrêté sous les trois cases de l'équipement, hors du disque de danger
    et du cercle de départ ; « Vie » et les cinq carrés lisibles, la rangée fixe du
    combo à « Combo 0 » sans marque allumée ;
  - « arene-au-depart-au-clavier » : la même arène après une touche : les mêmes
    rangées, les boutons devenus les touches et la souris (WASD, Espace, E, R, F,
    Échap, la souris pour l'attaque et la parade), au même endroit ;
  - « arene-au-depart-mannequin » : le héros qui a frappé le mannequin d'un coup
    hors du temps, son nom tu et le chiffre « 15 » écrit au-dessus de lui, le
    pictogramme du premier coup allumé dans le panneau ;
  - « ennemi-a-portee » : la salle lancée, un ennemi à portée qui annonce son coup
    sur le héros, le panneau replié en une rangée d'icônes, le bandeau qui dit
    « Salle 1 sur 12 · vague 1 dans N temps », combo affiché (le nombre flottant et
    la rangée « Combo 6 » aux marques allumées), la zone entière visible et rien qui
    passe sur le héros ;
  - « salle-en-combat-coup-allume » : la salle en combat sans l'ennemi, seule la
    rangée repliée au coin bas gauche ; le héros lance un vrai coup, le temps du jeu
    arrêté, et le pictogramme de ce coup, lui seul, est de l'or de l'allumage.
  Chaque scénario échoue s'il ne voit pas ce qu'il montre : un panneau non
  fabriqué, sans toutes ses icônes, qui porte une phrase, dont les boutons ne sont
  pas ceux de la famille voulue (manette à lettres, clavier et souris), une icône
  hors du panneau, un panneau qui monte jusqu'aux cases ou coupe un autre
  rectangle de l'interface, qui couvre le héros, le disque de danger ou le cercle de
  départ ; le dernier, aussi si la rangée repliée n'a pas toutes ses icônes dans la
  photo, si un pictogramme reste allumé avant le coup, si l'icône allumée n'est pas
  celle du coup lancé ou s'il y en a plusieurs. La chute se photographie avec la
  mort (`-larsenScenario mort`).

### Ce que le propriétaire essaie manette en main

Il lance le build sans rien savoir et lit le panneau à l'écran, sans être frappé :
la salle attend. Il touche le clavier, puis reprend la manette, et dit si les
boutons suivent. Il essaie ses gestes sur le mannequin, retrouve le coup de dash
dans le panneau sans lire un mot, entre dans le cercle, puis joue la salle d'un
trait. Il dit si l'icône qui s'allume quand un coup part l'aide ou le distrait, si
le panneau replié lui suffit pendant le combat, si le bandeau lui suffit sans phrase
de règle, et s'ils le gênent : leur taille, leur place, la lisibilité des icônes et
des signes au canapé comme sur un Steam Deck. Dans la pause, il mesure le retard du
son à l'oreille, dit si le témoin bat bien avec le son une fois la mesure faite, et
le retouche à la main.

## Les salles

Une salle se décrit en données : la suite de ses vagues, qui les compose, et ce
qui fait partir chacune. Le code vit dans le cœur, en C# sans Unity
(`coeur/Larsen.Coeur/Salle.cs`, `DeroulementDeLaSalle.cs`) : il décide quelles
vagues partent, et sur quel temps. Unity joue ce qu'il décide (« La salle en
scène ») : il fabrique les ennemis, ouvre les portes, et ne décide aucun instant.
Dans l'arène, la salle est jouée par la run (« La run en scène ») : elle charge
chaque salle de la run sur place, l'une après l'autre.

### Le fichier d'une salle

Un fichier texte UTF-8 (avec ou sans marque d'ordre des octets, fins de ligne
Windows ou Linux), **une vague par ligne**, dans l'ordre où elles partent. `#`
ouvre un commentaire jusqu'à la fin de la ligne. Les lignes vides sont
ignorées. Les mots s'écrivent en minuscules.

```
vague [apres <temps>] [restants <ennemis>] : <type>[@<entrée>] …
```

| mot | unité | sens |
|---|---|---|
| `apres` | temps du morceau, un entier ≥ 0 | la vague part ce nombre de temps après le départ de la précédente ; pour la première, après l'ouverture de la salle |
| `restants` | ennemis, un entier ≥ 0 | la vague part dès qu'il reste au plus ce nombre d'ennemis en vie |
| `<type>` | un nom | le type d'un ennemi de la vague ; un type se répète autant de fois qu'il a d'ennemis |
| `@<entrée>` | un nom, facultatif | l'entrée de la salle par laquelle cet ennemi arrive ; sans elle, le jeu choisit |

Une vague donne `apres`, `restants` ou les deux, dans l'ordre qu'on veut : avec
les deux, elle part **à la première des deux** qui arrive. Les deux-points
séparent ce qui la fait partir de ses ennemis ; ils peuvent se coller aux mots.
Un nom s'écrit en lettres, chiffres, tirets et tirets bas.

La salle d'essai, `coeur/salles/essai.txt`, sert aux tests et au relevé :

```
vague apres 4 : contact contact
vague apres 16 restants 1 : contact tireur
vague apres 16 restants 0 : lourd tireur contact
```

Sa première vague part 4 temps après l'ouverture. La deuxième part 16 temps
après la première, ou dès qu'il reste un ennemi au plus. La troisième part 16
temps après la deuxième, ou dès qu'il n'en reste aucun.

### Une salle refusée

Une salle fausse est refusée à la lecture, avec sa raison et sa ligne (-1 quand
aucune ligne n'est en cause). Elle n'est jamais corrigée en silence. Une vague
se nomme par son rang parmi les vagues, à partir de 1. Sont refusés :

- un fichier introuvable ;
- une salle vide : un texte vide, ou qui n'a que des commentaires et des lignes
  vides ;
- **une vague qui ne peut jamais partir** : elle n'a ni `apres` ni `restants`.
  Le message la nomme : « la vague 2 ne peut jamais partir : elle n'a ni apres
  (un nombre de temps) ni restants (un nombre d'ennemis) » ;
- une ligne qui ne commence pas par `vague`, majuscule comprise ;
- une vague sans « : », ou sans ennemi après ;
- un déclencheur inconnu, donné deux fois, ou sans valeur ;
- une valeur qui n'est pas un entier positif ou nul : négative, décimale, écrite
  en lettres, avec un signe, ou trop grande ;
- un ennemi mal écrit : un type vide, une entrée vide, deux `@`, un autre
  signe ;
- un type d'ennemi que le jeu ne connaît pas, ou une entrée que la salle n'a
  pas, **quand le jeu donne ses listes** à la lecture. Sans liste, les noms ne
  sont pas jugés : le cœur ne sait pas ce que le jeu connaît.

### Le déroulement

Le temps d'une salle se compte en temps du morceau, lus sur l'horloge audio :
jamais en images, jamais sur l'horloge du système.

- **La salle s'ouvre sur un temps**, une seule fois. Avant, rien ne part.
- **Une vague part sur un temps.** Ses temps (`apres`) se comptent depuis le
  départ de la vague précédente, ou depuis l'ouverture pour la première.
- **Partie par ses temps, elle garde le temps où elle devait partir**, même si
  le jeu le lit en retard (une image longue) : le délai de la suivante se
  compte depuis lui. Une lecture très en retard fait partir d'un coup toutes
  les vagues dues, chacune à son temps.
- **Partie par les ennemis restants, elle part au temps lu.**
- **Les ennemis d'une vague qui part comptent aussitôt** parmi les restants :
  la vague suivante ne part pas dans la même lecture, sauf si son seuil
  `restants` est au moins le nombre d'ennemis alors en vie. Les deux partent
  alors ensemble.
- Relire le même temps, ou un temps plus ancien, ne fait rien partir de plus.
- **La salle est finie** quand elle est ouverte, que toutes ses vagues sont
  parties et qu'il ne reste aucun ennemi.

**Au plus tard.** Si aucun ennemi ne tombe, une vague part au bout de ses
temps : c'est le plus tard qu'elle puisse partir. Une vague qui n'a que
`restants` ne part alors jamais seule, ni celles qui la suivent. Dans la salle
d'essai, les vagues partent au plus tard aux temps 4, 20 et 36 après
l'ouverture : à 120 battements par minute, 2 s, 10 s et 18 s.

**Sous la contrainte `delai-des-vagues`** (« Les contraintes », section « La
run »). Le délai `apres` de chaque vague sauf la première est multiplié par le
facteur, arrondi au temps supérieur, jamais sous 1 ; un délai de 0 reste 0. Le
déroulement (`DeroulementDeLaSalle`) et le relevé au plus tard
(`DepartsAuPlusTard`) prennent le facteur ; sans lui, il vaut 1 et rien ne
change. Un facteur hors de 0 exclu à 1 inclus est refusé dès la construction.

- **La première vague garde son délai** : la contrainte presse l'attente entre
  les vagues, pas l'entrée dans la salle.
- **`restants` ne change pas** : une vague qui part sur ses ennemis restants part
  pareil, avec ou sans facteur.
- **Dans la salle d'essai à 0,5**, les vagues partent au plus tard aux temps 4,
  12 et 20 au lieu de 4, 20 et 36.

### La salle en scène

`ControleDeLaSalle` (`unity/Assets/Larsen/Salles/`) lit le fichier de la salle
et demande au déroulement, à chaque image, quelles vagues partent au temps de
combat atteint.

- **En attente, rien n'entre.** La scène ne pose aucun ennemi. Le joueur lit,
  essaie ses gestes sur le mannequin, et **lance la salle en entrant dans le
  cercle de départ** (`rayonDuDepart`, à plat, de centre à centre). La salle
  s'ouvre sur le temps suivant du morceau : les temps de la première vague se
  comptent depuis lui. Le cercle, dessiné au sol dans la couleur froide de
  l'anneau, s'efface à l'image où la salle se lance. Sans morceau qui joue,
  rien ne se lance.
- **En combat, chaque vague entre sur le temps que sa donnée dit**, à l'image
  qui voit ce temps atteint, jamais avant. Ses ennemis sont ceux que la salle a
  préparés (« La réserve », plus bas) : chacun entre comme un ennemi neuf à
  l'entrée qu'il nomme, sinon à la suivante à tour de rôle ; éveillé, tourné
  vers le héros. Le pillard y sort de
  la neige (« Les ennemis », « La sortie de la neige ») : sa marque, puis sa
  sortie, avant de se toucher et de marcher ; une vague partie par les ennemis
  restants s'annonce de même, par ses marques. Les entrées allumées restent
  celles d'une vague due par ses temps (« Les entrées allumées »). Deux ennemis d'une
  vague qui partagent une entrée s'écartent de `ecartALEntree`. Les types du
  fichier sont ceux du catalogue, ses entrées celles de la scène, par leur
  nom : le cœur refuse un nom que l'un ou l'autre ne connaît pas.
- **La réserve : une vague ne fabrique rien.** Dès que son fichier est lu, et à
  chaque remise (la relance), la salle prépare d'avance autant d'ennemis de
  chaque type que ses vagues en font entrer (`CatalogueDesEnnemis.Preparer`) :
  fabriqués, leur corps à squelette posé, le disque de leur marque et leur note
  faits, ils attendent éteints sous la salle avec leur zone, ni cibles ni dans les
  recherches de la scène. Une vague prend ses ennemis dans cette réserve : chacun
  entre (`ControleDeLEnnemi.Entrer`) comme un ennemi qu'on vient de fabriquer,
  à la même entrée, au même écart, tourné vers le héros, endurci, dans sa meute,
  sort de la neige, et sa chute le retire comme avant ; s'il en manque, le
  catalogue le fabrique. La marque est un disque fabriqué une fois et gardé
  caché hors de la sortie. Une salle qui lit un autre fichier remplit sa réserve
  pour ce fichier, en reprenant les préparés d'un même type : la première salle
  de la run, à l'image où le héros entre dans le cercle, les suivantes au plus
  noir du passage (`Charger`, puis `Lancer`). La halte ne prépare rien et vide
  la réserve de la salle d'avant.
- **Un ennemi tombé ne revient pas** : il ne compte plus parmi les restants à
  l'image où il tombe. Les vagues qui partent par les restants, la porte et le
  butin ne l'attendent donc pas d'une image. Son corps reste à terre, intouchable
  et traversé par le héros (« Les ennemis »), et la salle le retire, sa zone
  avec lui, à la première image où son temps à terre est passé
  (`tempsDuCorpsATerre`, sur l'horloge audio), jamais avant l'image qui suit le
  coup. Sans morceau qui joue, elle le retire à l'image suivante. Remise,
  rechargée ou lancée, elle retire tous les corps tout de suite.
- **Le temps de la salle est un temps de combat** : les temps du morceau, sans
  ceux passés combat suspendu (la pause ouverte, le héros tombé). Aucune vague
  n'entre pendant une pause, et la pause ne mange pas le délai d'une vague. Le
  combo compte ses temps de la même façon (`TempsDeCombat`).
- **Le combo, l'intensité et les couches du morceau continuent d'une vague à
  l'autre** : l'entrée d'une vague ne les touche pas.
- **Nettoyée** (toutes les vagues parties, plus aucun ennemi), **la porte
  s'ouvre** : elle n'arrête plus personne, et elle s'efface en
  `tempsDOuvertureDeLaPorte` temps du morceau, lus sur l'horloge audio, en
  s'enfonçant dans le sol ; ses rendus s'éteignent à la fin. Son corps s'ouvre à
  l'image du nettoyage, sans attendre l'effet : le héros qui la passe à
  mi-effacement sort de la salle. Sans morceau qui joue, elle s'efface d'un coup.
  Une porte déjà ouverte ne repart pas ; une porte refermée (la salle remise à
  son départ) revient entière, à sa place. Tant qu'un ennemi vit ou qu'une vague
  n'est pas partie, elle reste fermée. **La salle a deux
  portes** (`porte`, puis `secondePorte`) : la première s'ouvre toujours, la
  seconde seulement quand la run propose deux portes (`OuvrirLesPortes`). Une
  porte ouverte se repère au bord de l'écran ; fermée, plus. À la même image,
  l'objet que la run donne est posé sur le seuil, devant le milieu des deux
  portes, dans la salle (« Le butin », « Le seuil ») ; rien n'y est posé avant.
  Le héros qui franchit une porte ouverte (au-delà de sa face extérieure, dans
  sa largeur) sort de la salle, une fois, et la salle dit laquelle
  (`PorteFranchie`, 0 ou 1) : la run mène alors à la salle suivante, à la halte
  ou à la fin (« La run en scène »). Sans run, la scène se recharge.
- **La fin de salle** (`FinDeSalle`, que la salle ajoute à son objet en jeu)
  part à l'image du nettoyage, avant que la salle le signale, quand un ennemi de
  la salle est tombé depuis son ouverture, quel que soit le coup qui abat le
  dernier, porté ou renvoyé. Elle ne part jamais tant qu'un ennemi vit (un
  pillard encore dans la neige compte) ou qu'une vague reste à partir : aucun
  ennemi n'a d'attaque à tenir sur le temps. Un ultime qui vide une vague alors
  qu'une autre reste ne ralentit rien. La halte, nettoyée d'avance sans que
  personne tombe, ne ralentit rien.
  - **Le ralenti.** Le temps du jeu (`Time.timeScale`) passe à
    `facteurDuRalenti` (jamais sous `facteurMinimalDuRalenti`, jamais au-delà
    de 1) pendant `dureeDuRalenti` secondes réelles (au plus
    `dureeMaximaleDuRalenti`), puis revient à 1 en ligne droite pendant les
    `dureeDuRetourDuRalenti` dernières secondes de cette durée (au plus la
    durée). La durée se lit sur l'horloge audio, en échantillons joués depuis
    le nettoyage, jamais sur les images ni sur l'horloge du système ; une
    lecture qui recule ne la fait pas revenir en arrière. Le ralenti ralentit
    l'image, jamais l'horloge audio : le morceau, les temps de combat et le
    jugement d'un geste ne changent pas.
  - **La caméra.** Son écart au héros passe en ligne droite de 1 à
    `approcheDeLaCamera` (jamais sous `approcheMinimaleDeLaCamera`, jamais
    au-delà de 1) pendant un retour, tient, puis revient à 1 pendant le
    dernier retour, dans l'axe de son écart. La fin de salle la pose avant que
    `CameraDuHeros` la suive : la caméra lit ce nouvel écart là où on la pose,
    et le tremblement d'un coup s'y ajoute. Le ralenti levé, elle retrouve son
    écart.
  - **Ce qui le lève.** Une action part toujours à l'image où son bouton est
    pressé. Le dash lève le ralenti dans l'appel où il part ; les autres
    actions ne le lèvent pas. La pause et la chute le lèvent à l'image où le
    combat est suspendu. Il se lève aussi :
    - quand le morceau change ;
    - quand la salle est remise : la relance, « rejouer » du banc, une autre
      salle chargée, la halte ;
    - quand le héros franchit la porte, juste avant la sortie de la salle ;
    - quand la fin de salle s'éteint ou disparaît : le rechargement de la
      scène.

    Le ralenti levé, le temps du jeu redevient entier.
  - **Un temps tenu par un autre.** Le ralenti ne part que si le temps du jeu
    est entier : quand un autre le tient (une capture qui fige l'image), ni le
    temps ni la caméra ne sont touchés. Un temps qui ne vaut plus ce que le
    ralenti a posé est tenu par un autre : le ralenti se lève sans le récrire.
- **La salle suivante d'une run** se charge sur place au plus noir du passage de
  la porte (`Charger` : le cœur relit l'autre fichier, sans recharger la scène) et
  s'ouvre aussitôt, sans cercle (`Lancer`), sur le temps qui suit le changement :
  la salle lit le temps de combat de cette image (`LireLeTemps`) avant d'être
  lancée, quel que soit l'ordre où elle et la run jouent leur image. Les temps de
  sa première vague se comptent depuis lui : le répit de
  `tempsAvantLePremierCoup` tient comme par le cercle. **Quand le jeu change de morceau**
  (« Le morceau du boss »), la salle oublie ses temps de combat et son dernier
  temps lu, dès qu'elle voit le changement, avant même le premier échantillon du
  nouveau morceau et au moment où elle est lancée : une salle lancée après le
  changement s'ouvre sur le temps du nouveau morceau qui suit sa première lecture,
  et non des centaines de temps plus tard. **La halte** (`OuvrirLaHalte`) est la
  salle remise à son départ, sans ennemi ni cercle, nettoyée d'avance, ses portes
  ouvertes comme la run les propose ; la run y rend la vie, et le marchand y pose
  son étal (« La run en scène »). La première salle de la run, elle, attend
  dans son cercle : la run y charge sa première salle à l'image où le héros y
  entre (`AvantDOuvrir`), et une run refusée ne la laisse pas s'ouvrir.
- **Une salle refusée** par le cœur est dite au journal (`SALLE : …`, avec sa
  raison et sa ligne), ne se lance jamais, et le bandeau ne promet rien d'elle.
- **Les ennemis ne l'attendent pas.** Chaque ennemi d'une vague entre éveillé
  et marche sur le héros ; le pillard, dès la fin de sa sortie de la neige.
- **Le compte.** En combat, la salle dit les temps de combat qui restent avant
  la vague due par ses temps (`TempsAvantLaProchaineVague`, lu sur le temps dû
  que le cœur donne, `DeroulementDeLaSalle.TempsDuProchainDepart`). Il part du
  délai de la vague à l'image qui lance la salle, perd un par temps, et la pause
  ne le fait pas avancer. Le bandeau le dit tant que la première vague n'est pas
  entrée (« vague 1 dans 8 temps »).
- **Les entrées allumées.** Pendant les `tempsDAllumageDesEntrees` derniers
  temps d'une vague due par ses temps, le disque de chacune de ses entrées prend
  la couleur froide de l'anneau ; il s'éteint quand elle entre, et à la relance.
  Sur la salle livrée, ce sont les huit temps de son délai : les entrées de la
  première vague s'allument à l'image qui lance la salle et restent allumées
  tout le compte.
  Une vague partie par les ennemis restants entre sans compte, sans allumer ses
  entrées.
- **Les repères au bord de l'écran** (`ReperesAuBord`, que la salle ajoute à son
  objet en jeu). Un point se voit s'il tombe à l'écran, devant la caméra, hors
  des rectangles de l'interface : la jauge de vie, la jauge de l'ultime, la
  rangée du combo, les cases de l'équipement, le compteur de la bourse, le
  bandeau et la rangée repliée du panneau, chacun calculé de ses réglages par la
  fonction de son écran (`JaugeDeVie.Rectangle`, `JaugeDeLUltime.Rectangle`,
  `CompteurDuCombo.RectangleDeLaRangee`, `EmplacementsDuHeros.Rectangle`,
  `BourseDuHeros.Rectangle`, `BandeauDeLArene.Rectangle`,
  `PanneauDesCommandes.RectangleDuRappel`), jamais d'un chiffre recopié ;
  pendant le combat du boss, sa barre aussi (`BarreDuBoss.Rectangle`, que le boss
  donne à la salle par `ControleDeLaSalle.BarreDuBoss`), et le boss hors de
  l'écran a son repère, comme un ennemi, jusqu'à sa chute. Les
  cases n'y sont que si la salle est reliée à son butin du seuil
  (`ControleDeLaSalle.seuil` : ses réglages et le nombre d'emplacements de son
  équipement) ; sans lui, ou sans les couches du morceau, la salle ne leur
  laisse aucune place. Le compteur de la bourse y est avec les cases, quand la
  run a donné ses réglages à la salle (`ControleDeLaSalle.ReglagesDeLaRun`).
  Chaque ennemi en vie, chaque entrée allumée, l'objet du seuil et chaque porte
  ouverte qui ne se voit pas, hors de l'écran ou caché sous l'interface, a son
  repère : un losange
  sur la droite qui va du milieu de l'écran vers lui, arrêté au premier bord
  rencontré, celui de l'écran ou celui d'un rectangle de l'interface, à
  `margeDesReperesAuBord` plus la moitié d'un repère de lui ; il ne couvre donc
  jamais l'interface, et sa pointe est tournée vers le point. Un point derrière
  la caméra se repère du côté où il est. Rien pour ce qui se voit, pour un
  ennemi tombé, sous la pause, sous l'écran de mort, ni sous l'écran de fin : la
  run finie, ses portes ne se repèrent plus. Leur toile passe au-dessus
  du jeu et du bandeau, sous la pause, ne reçoit aucune entrée, et leur couleur
  est froide (`couleurDesReperesAuBord`), jamais celle du danger. Depuis le
  cercle, avec la caméra de la scène, l'entrée `nord-est` se voit en haut à
  gauche de l'écran, tout contre les jauges sans passer dessous, et la
  `nord-ouest` est au-delà du bord gauche : pendant le compte, elle seule a son
  repère. Le héros qui se place pour que le disque nord-est passe sous les
  jauges lui voit un repère au bord de l'interface.
- **Le répit.** Un héros qui lance la salle livrée et reste immobile dans le
  cercle n'est pas touché avant `tempsAvantLePremierCoup` temps après
  l'ouverture. Mesuré en jouant la salle livrée aux mesures de la scène : son
  premier coup se résout 15,2 temps après l'ouverture (7,6 s à 120 battements par
  minute). Le pillard de `nord-est` entre au temps 8, sort de la neige jusqu'au
  temps 10, est à portée 3,1 temps plus tard (11,07 m du cercle, 2,5 m de portée,
  5,5 m/s), annonce au temps 14 et frappe au temps 15. La première salle de la run, la
  salle des pillards, a son propre répit, plus court :
  `tempsAvantLePremierCoupDeLaPremiereSalle` (« Les douze salles de la run »).
- **Les contraintes de la run** (`ControleDeLaSalle.Contraintes`, que la run
  donne avant de charger chaque salle, et retire à sa clôture) : sous « vagues
  pressées », le délai `apres` de chaque vague sauf la première est pressé par le
  cœur (×0,5, arrondi au temps supérieur, jamais sous 1) ; la deuxième vague de
  `serie-3-salle-4` part 6 temps après la première au lieu de 12. `restants` ne
  change pas, et la première vague garde son délai : le répit tient sur les
  douze salles, aucun coup sur un héros immobile avant
  `tempsAvantLePremierCoup` temps. Sous « ennemis endurcis », chaque ennemi entre
  endurci (« Les ennemis »). Sans run, la salle n'a aucune contrainte.

Le bandeau dit la salle de la run, le compte et la vague où l'on en est, et le
panneau des commandes laisse l'écran au jeu dès le départ de la run (« Les
légendes de l'arène »).

**Dans l'arène.** Un carré de 20 m de côté. Le héros part de (0 ; −2), le
mannequin est en (0 ; 1,5), le cercle de départ en (3,5 ; −3,5) : à droite du
héros à l'écran, visible en entier. Les quatre entrées, `nord-est`,
`nord-ouest`, `sud-est` et `sud-ouest`, sont à 7 m du centre sur chaque axe,
marquées d'un disque au sol sans collision. Le bord nord porte deux portes de
3 m, symétriques de part et d'autre du milieu, la première à l'ouest (centrée
en x = −3), la seconde à l'est (x = 3) ; d'ouest en est, un pan de 5,75 m, la
porte, un pan de 3 m, la seconde porte, un pan de 5,75 m, sans jour. Le seuil
est à 2 m devant le milieu des deux portes, dans la salle. Des tests gardent ces
distances : le héros part hors du cercle ; frapper le mannequin, de l'attaque ou
de la spéciale, ne fait pas entrer dans le cercle ; aucune entrée ne pose un
ennemi dans un mur, ni un ennemi de mêlée à portée de frappe d'un héros resté
dans le cercle. Un ennemi de mêlée est celui dont la zone touche son propre
corps (« Les ennemis », « Mêlée et distance ») : le contact, le lourd et le
rôdeur, dont la plus longue portée de déclenchement est celle du lourd, 3 m. Le
tireur et le mortier frappent à distance : l'entrée `sud-est` est à 3,45 m du
bord du cercle, sous la portée du mortier (8 m), et ce sont les fichiers de
salle qui gardent le répit (« Le répit »).

### La salle du jeu

`unity/Assets/Larsen/Salles/SalleDuJeu.txt`, que le build embarque. Elle sert
aux essais d'une seule salle : c'est le fichier de départ de la salle de
l'arène, que la run remplace par sa première salle au cercle, et celui des tests
et des captures qui débranchent la run pour jouer une salle seule.

```
vague apres 8 : contact@nord-est contact@nord-ouest
vague apres 32 restants 1 : tireur@sud-est contact@sud-ouest
vague apres 32 restants 1 : lourd@nord-est tireur@nord-ouest contact@sud-est
```

Trois vagues, sept ennemis, les trois types. La première entre huit temps
après l'ouverture (4 s à 120 battements par minute) : deux ennemis de contact,
de face. La deuxième entre dès
qu'il n'en reste qu'un, donc avant que la première soit finie, et amène le
tireur ; la troisième, de même, amène le lourd. Un joueur qui ne tue personne
voit quand même la vague suivante entrer au bout de 32 temps (16 s à 120
battements par minute) : la salle ne s'arrête pas sur un joueur qui fuit. Ces
chiffres sont à revoir manette en main.

### Les douze salles de la run

`unity/Assets/Larsen/Salles/Run/` : douze fichiers de salle, au format de « Le
fichier d'une salle », trois séries de quatre, nommés par leur série
(`serie-1-salle-1.txt` à `serie-3-salle-4.txt`). Ils sont enchaînés par la run
du jeu (« La run en scène ») : le fichier de run du jeu les nomme par leur
fichier, et chaque série joue ses quatre salles dans l'ordre que le cœur tire
pour la graine de la run. Les types sont ceux de l'arène, pris au catalogue
(contact, tireur, lourd), les entrées celles de l'arène : chaque ennemi nomme la
sienne.

- **La première salle, celle des pillards.** `serie-1-salle-1.txt` ouvre toute
  run (« La run », « La première salle ») et sort des bornes de sa série : 3
  vagues, 10 pillards (3, 3, puis 4), le seul contact. La première vague part 2
  temps après l'ouverture et n'entre que par le nord ; avec la marque et la
  sortie de la neige du pillard (1 temps chacune), elle est dehors 4 temps après
  l'ouverture, 2 s à 120 battements par minute ; la salle s'ouvre sur le temps
  qui suit l'entrée dans le cercle, donc la vague est dehors 2 à 2,5 s après
  cette entrée. Les deux suivantes partent dès
  qu'il ne reste qu'un pillard, au plus tard 16 temps après la précédente. Son
  répit est le sien, `tempsAvantLePremierCoupDeLaPremiereSalle` (6 temps) : le
  joueur n'attend pas.
- **Série 1, elle présente.** 2 vagues, 3 à 5 ennemis, hors la première salle.
  Le contact d'abord, le tireur puis le lourd, chacun seul dans sa salle (salles
  1 à 3) ; la salle 4 garde un seul type, le contact, en plus grand nombre.
- **Série 2, elle mêle.** 3 vagues, 5 à 7 ennemis, deux types mêlés dans chaque
  salle.
- **Série 3, elle presse.** 3 ou 4 vagues, 7 à 9 ennemis, les trois types, des
  délais plus courts.
- **Chaque vague a `apres`** : aucune salle ne s'arrête sur un joueur qui fuit.
  La première vague part 8 temps après l'ouverture (4 s à 120 battements par
  minute), sauf dans la première salle ; la dernière part au plus tard 64 temps après l'ouverture (32 s à 120
  battements par minute). Une vague peut aussi partir par `restants`, plus tôt.
- **Le répit.** Un héros immobile à sa place de départ, comme dans le cercle, n'est
  pas touché avant `tempsAvantLePremierCoup` temps après l'ouverture (« Les
  réglages de la salle »), ni avant `tempsAvantLePremierCoupDeLaPremiereSalle`
  dans la première salle : mesuré, son premier coup se résout 9,2 temps après
  l'ouverture (4,6 s), dans le cercle comme à la place de départ (le pillard de
  `nord-est` dehors au temps 4, à portée 3,1 temps plus tard, annonce au temps 8,
  frappe au temps 9) ; sa première vague est dehors 2 s après l'ouverture ; la
  même salle, sa première vague par le sud et partie un temps plus tôt, frappe
  5,2 temps après l'ouverture, sous le plancher. La première vague n'entre donc que par les entrées du
  nord : celles du sud, plus proches du cercle, servent aux vagues suivantes.

Le tableau dit, pour chaque salle, ce que le cœur lit dans son fichier : ses
vagues, ses ennemis, ses types, et le temps où chaque vague part au plus tard,
compté depuis l'ouverture. Un test le garde égal aux fichiers.

| série | rang | fichier | vagues | ennemis | types | départs au plus tard (temps) |
|---|---|---|---|---|---|---|
| 1 | 1 | serie-1-salle-1.txt | 3 | 10 | contact | 2, 18, 34 |
| 1 | 2 | serie-1-salle-2.txt | 2 | 3 | tireur | 8, 32 |
| 1 | 3 | serie-1-salle-3.txt | 2 | 3 | lourd | 8, 40 |
| 1 | 4 | serie-1-salle-4.txt | 2 | 5 | contact | 8, 32 |
| 2 | 1 | serie-2-salle-1.txt | 3 | 6 | contact, tireur | 8, 32, 56 |
| 2 | 2 | serie-2-salle-2.txt | 3 | 7 | contact, lourd | 8, 32, 60 |
| 2 | 3 | serie-2-salle-3.txt | 3 | 6 | lourd, tireur | 8, 32, 60 |
| 2 | 4 | serie-2-salle-4.txt | 3 | 7 | contact, tireur | 8, 28, 52 |
| 3 | 1 | serie-3-salle-1.txt | 3 | 8 | contact, lourd, tireur | 8, 24, 40 |
| 3 | 2 | serie-3-salle-2.txt | 4 | 9 | contact, lourd, tireur | 8, 22, 36, 50 |
| 3 | 3 | serie-3-salle-3.txt | 3 | 7 | contact, lourd, tireur | 8, 28, 44 |
| 3 | 4 | serie-3-salle-4.txt | 4 | 9 | contact, lourd, tireur | 8, 20, 32, 44 |

Ces chiffres sont un point de départ, à revoir manette en main : la difficulté de
chaque série, le choix de la salle 4 de la série 1, et le temps de 64.

### Les douze salles des Orgues

`unity/Assets/Larsen/Salles/Orgues/` : les douze salles du second lieu, les
Orgues, au format de « Le fichier d'une salle », trois séries de quatre, nommées
par leur série (`orgues-1-1.txt` à `orgues-3-4.txt`). Elles existent en données :
le fichier de run complet, gardé hors du build, les nomme, mais le fichier de run
du jeu non, et le build ne les joue pas. Elles
présentent le rôdeur et le mortier (« Les ennemis »), puis les mêlent aux types
de l'arène ; les entrées sont celles de l'arène, et chaque ennemi nomme la sienne.

- **Série 1, elle présente.** 2 vagues, 4 à 6 ennemis. Le rôdeur seul, le mortier
  seul, les deux, puis les rôdeurs en nombre, sans autre type (salles 1 à 4).
- **Série 2, elle mêle.** 3 vagues, 6 à 8 ennemis. Chaque salle mêle au moins un
  type des Orgues à au moins un lourd ou un tireur.
- **Série 3, elle presse.** 3 ou 4 vagues, 8 à 10 ennemis. Le rôdeur et le
  mortier y sont ; le plus long délai d'une vague après la première (16 temps)
  est plus court que le plus court de la série 2 (20 temps).
- **Chaque vague a `apres`.** La première vague part 8 temps après l'ouverture ;
  la dernière part au plus tard 64 temps après l'ouverture (38,4 s à 100
  battements par minute).
- **La première vague n'entre que par le nord.** Le rôdeur y entre par
  `nord-ouest`, et jamais un mortier par `sud-est`.
- **Le répit tient au tempo des Orgues.** À 100 battements par minute, un héros
  immobile dans le cercle de départ ou à sa place de départ n'est pas touché avant
  `tempsAvantLePremierCoup` temps (12) après l'ouverture. Le temps y est plus long
  (0,6 s), et le rôdeur, à 5 m/s, fait 3 m par temps. Depuis `nord-ouest`, à
  11,4 m de la place de départ, il est à portée 3,1 temps après son entrée au
  temps 8 et frappe au temps 13 ; à 14,85 m du cercle, il frappe au temps 14.
  Depuis `nord-est`, à 11,07 m du cercle, il serait à portée dès le temps 11 et
  frapperait au temps 12, au ras du plancher : il n'y entre donc pas dans une
  première vague. Le mortier, à portée de 8 m, entre par le nord : depuis
  `sud-est`, à 4,95 m du cercle, il annoncerait son coup dès son entrée et
  pourrait frapper dès le temps 11. Depuis le nord, il ne frappe pas avant le temps 14, au
  premier temps de son motif qui laisse ses trois temps d'annonce.

Le tableau dit, pour chaque salle, ce que le cœur lit dans son fichier : ses
vagues, ses ennemis, ses types, et le temps où chaque vague part au plus tard,
compté depuis l'ouverture. Un test le garde égal aux fichiers.

| série | rang | fichier | vagues | ennemis | types | départs au plus tard (temps) |
|---|---|---|---|---|---|---|
| 1 | 1 | orgues-1-1.txt | 2 | 4 | rodeur | 8, 32 |
| 1 | 2 | orgues-1-2.txt | 2 | 4 | mortier | 8, 32 |
| 1 | 3 | orgues-1-3.txt | 2 | 5 | mortier, rodeur | 8, 32 |
| 1 | 4 | orgues-1-4.txt | 2 | 6 | rodeur | 8, 28 |
| 2 | 1 | orgues-2-1.txt | 3 | 6 | lourd, rodeur | 8, 32, 56 |
| 2 | 2 | orgues-2-2.txt | 3 | 7 | mortier, tireur | 8, 32, 60 |
| 2 | 3 | orgues-2-3.txt | 3 | 6 | lourd, mortier | 8, 32, 60 |
| 2 | 4 | orgues-2-4.txt | 3 | 8 | lourd, mortier, rodeur, tireur | 8, 28, 52 |
| 3 | 1 | orgues-3-1.txt | 3 | 8 | lourd, mortier, rodeur, tireur | 8, 24, 40 |
| 3 | 2 | orgues-3-2.txt | 4 | 9 | lourd, mortier, rodeur, tireur | 8, 22, 36, 50 |
| 3 | 3 | orgues-3-3.txt | 3 | 9 | contact, lourd, mortier, rodeur, tireur | 8, 24, 40 |
| 3 | 4 | orgues-3-4.txt | 4 | 10 | lourd, mortier, rodeur, tireur | 8, 20, 32, 44 |

À revoir manette en main, une fois le lieu joué : tous ces chiffres, la
difficulté de chaque série, et le choix des entrées de la première vague. Deux
lectures de la règle sont aussi à revoir : la série 2 « mêle » quand chaque
salle a au moins un type des Orgues et au moins un lourd ou un tireur (le
contact n'y est pas, il arrive en série 3) ; la série 3 a « des délais plus
courts » quand son plus long délai après la première vague est sous le plus
court de la série 2.

### Les réglages de la salle

Ces chiffres vivent dans `unity/Assets/Larsen/Salles/ReglagesDeLaSalle.asset` ;
un test garde ce tableau égal à l'asset. Ce que la salle joue vit dans son
fichier.

| réglage | champ | valeur |
|---|---|---|
| rayon du cercle de départ | `rayonDuDepart` | 1,5 m |
| largeur du trait du cercle | `epaisseurDuCercle` | 0,12 m |
| pans du cercle | `segmentsDuCercle` | 48 |
| hauteur du cercle | `hauteurDuCercle` | 0,02 m au-dessus du sol |
| rayon du repère d'une entrée | `rayonDUneEntree` | 0,9 m |
| épaisseur du repère d'une entrée | `epaisseurDUneEntree` | 0,04 m |
| écart entre deux ennemis d'une même entrée | `ecartALEntree` | 2,2 m |
| temps où s'allument les entrées d'une vague due | `tempsDAllumageDesEntrees` | 8 temps |
| longueur d'un repère au bord de l'écran | `tailleDUnRepereAuBord` | 30 px |
| épaisseur d'un repère au bord de l'écran | `largeurDUnRepereAuBord` | 18 px |
| marge des repères au bord de l'écran | `margeDesReperesAuBord` | 12 px |
| de l'ouverture au premier coup sur un héros immobile, au moins | `tempsAvantLePremierCoup` | 12 temps |
| de l'ouverture de la première salle de la run au premier coup sur un héros immobile, au moins | `tempsAvantLePremierCoupDeLaPremiereSalle` | 6 temps |
| effacement de la porte nettoyée, en s'enfonçant dans le sol | `tempsDOuvertureDeLaPorte` | 1 temps |
| facteur du temps du jeu pendant le ralenti de fin de salle | `facteurDuRalenti` | 0,3 |
| plancher du facteur du ralenti | `facteurMinimalDuRalenti` | 0,1 |
| durée du ralenti de fin de salle, retour compris | `dureeDuRalenti` | 0,5 s réelles |
| plafond de la durée du ralenti | `dureeMaximaleDuRalenti` | 0,8 s réelles |
| retour du temps du jeu à 1, à la fin du ralenti | `dureeDuRetourDuRalenti` | 0,15 s réelles |
| écart de la caméra au héros pendant le ralenti, en part de son écart | `approcheDeLaCamera` | 0,85 |
| plancher de l'approche de la caméra | `approcheMinimaleDeLaCamera` | 0,6 |
| sortie de la neige de l'objet du seuil | `tempsDApparitionDeLaRecompense` | 1 temps |
| plafond de la sortie de l'objet | `tempsMaximalDApparitionDeLaRecompense` | 2 temps |

### Ses preuves

Le cœur :

```
dotnet test coeur/Larsen.Coeur.sln --filter Salle
dotnet test coeur/Larsen.Coeur.sln --filter SalleRefusee
dotnet run --project coeur/Larsen.Coeur.Releve -- salle [salle [carte]]
```

- `Salle` : la salle d'essai rend ses trois vagues dans l'ordre ; sans ennemi
  tombé, elles partent aux temps attendus (ouverture au temps 8 : 12, 28, 44),
  et leurs instants sont ceux de la carte d'essai ; avec des ennemis tombés,
  elles partent plus tôt, au temps où il en reste assez peu. Un relevé vide
  échoue, et un déroulement faux d'un seul temps, d'une vague de trop ou de
  moins, ou ouvert un temps plus tard, est vu. Le déroulement : rien avant
  l'ouverture, une seule ouverture, une vague ne part qu'une fois, une lecture
  en retard garde le temps dû, un temps qui recule ne change rien, la fin de
  la salle. Le format : l'entrée d'un ennemi, les commentaires, les fins de
  ligne Windows, les listes de types et d'entrées. Le temps dû de la prochaine
  vague : -1 avant l'ouverture, après la dernière vague et pour une vague qui
  n'a que `restants` ; compté depuis le temps dû de la précédente, même lue en
  retard, ou depuis le temps lu d'un départ par les ennemis restants.
- `SalleRefusee` : un cas par refus, avec sa raison et sa ligne ; la vague qui
  ne peut jamais partir est nommée par son rang.
- La console imprime le relevé d'une salle : ses vagues, ce qui fait partir
  chacune, ses ennemis, le temps où elle part au plus tard et son instant sur
  la carte. Par défaut, la salle d'essai sur la carte d'essai. Elle sort 0, ou
  2 quand la salle ou la carte est refusée.

Dans Unity, les tests EditMode `Larsen.Tests` :

- `VagueSansFabriqueTests`, sur la salle du départ jouée aux mesures de la
  première scène (`SalleLivreeEnEssai`) :
  - rouge d'abord : de l'ouverture au nettoyage, chaque ennemi abattu dès sa
    sortie de la neige et son corps actualisé à chaque image, aucun ennemi n'est
    fabriqué (`CatalogueDesEnnemis.EnnemisFabriques`), aucun corps à squelette
    posé (`GestesDeLEnnemi.CorpsPoses`) ni aucun disque de marque fabriqué
    (`ControleDeLEnnemi.MarquesFabriquees`) ; avant la réserve, la salle en
    fabriquait dix. L'essai ne prouve rien si toutes les vagues ne sont pas
    parties, si un ennemi du fichier n'est pas entré, si un ennemi n'avait pas
    son corps à sa sortie, ou si aucune marque ne s'est vue ;
  - avant l'ouverture, la réserve tient autant d'ennemis préparés de chaque type
    que les vagues en font entrer, éteints, avec leur zone éteinte, aucun n'étant
    une cible ni dans les recherches de la scène, chacun avec son corps ;
  - la halte ouverte, la réserve est vide et aucun préparé ne reste sous la
    salle ;
  - l'ennemi préparé qui entre avec une vague, sous la contrainte de vie du
    fichier de run du jeu, est comparé, image après image jusqu'à la fin de sa
    sortie, à un ennemi fabriqué neuf au même endroit, endurci et dans la même
    meute : sa place, son regard, sa vie, son état, sa marque, son corps
    physique, sa zone, son geste et la pose de son squelette ; il a quitté la
    réserve, et sa chute le retire des vivants.
  Les comptes d'ennemis de `SalleEnSceneTests`, `RelanceTests` et
  `PillardEclateTests` ne comptent que les ennemis hors de la réserve.
- `SalleEnSceneTests` joue une salle loin de l'arène, sur une horloge audio
  posée par le test, image par image, avec un fichier écrit par le test :
  - tant que le héros n'entre pas dans le cercle, sur 120 temps, rien n'entre ;
    entré, la salle s'ouvre sur le temps suivant ; le rayon du cercle vient de
    la donnée ; sans morceau, rien ne se lance ;
  - chaque vague entre sur le temps que la donnée dit, jamais avant, au plus
    une image après ; un délai changé dans le fichier déplace la vague ; ses
    ennemis sont ceux de la donnée, à leurs entrées, éveillés, tournés vers le
    héros, avec leur zone ; sans entrée nommée, ils prennent les entrées à tour
    de rôle ;
  - une vague entre plus tôt dès qu'il reste assez peu d'ennemis, au temps où
    le jeu le voit, et pas avant ;
  - le pillard d'une vague sort de la neige (rouge d'abord) : à chaque demi-pas
    d'image de son entrée à la fin de sa sortie, il ne se touche pas, son corps
    n'arrête rien, il n'a pas de zone, et sa marque, dans la matière froide du
    catalogue, est au sol sous son entrée ; son corps est caché pendant la marque,
    puis monte du sol pendant la sortie ; sorti, il se touche, son corps arrête,
    il est à sa place et sa marque est retirée. La vague suivante, partie par les
    ennemis restants, sort de la neige pareil ; un tireur entre d'un coup, sans
    marque. Les ennemis que les tests frappent le sont une fois sortis de la
    neige ;
  - un ennemi tombé ne revient pas, même après ses temps de retour ; son corps
    reste à terre, intouchable et traversé par le héros, jusqu'à son temps à
    terre, puis part avec sa zone ;
  - la porte ne s'ouvre pas tant qu'un ennemi vit, ni tant qu'une vague n'est
    pas partie ; elle s'ouvre quand le dernier tombe, son corps à cette image,
    puis s'efface en `tempsDOuvertureDeLaPorte` temps lus sur l'horloge audio ;
    la franchir sort de la salle une seule fois, et ni la porte fermée, ni le pas
    de la porte, ni le
    mur à côté ne font sortir ; une salle remise ne garde aucune porte repérée ;
  - pendant une pause de quarante temps, aucune vague n'entre, et la vague
    entre ensuite après le reste de son délai (le même montage sans pause la
    voit entrer) ; le héros tombé arrête la salle ;
  - le combo monté, l'intensité (au-delà du troisième seuil) et les couches
    voulues sont les mêmes avant et après l'entrée d'une vague ;
  - un fichier refusé (type inconnu, entrée inconnue, vague qui ne peut jamais
    partir, aucune vague) ne lance jamais la salle et dit sa raison ;
  - le cercle a le rayon qui lance la salle, n'est pas de la couleur du danger,
    et s'efface à l'image où elle se lance ;
  - la salle du jeu est acceptée avec les types du catalogue et les entrées de
    la scène, a trois ou quatre vagues, mêle les trois ennemis, et chacune
    après la première entre avant que la précédente soit finie ;
  - le compte part du délai de la vague et perd un par temps de combat ; une
    pause de quarante temps ne le fait pas avancer ; les entrées de la vague due
    s'allument sur ses derniers temps et pas avant, s'éteignent à son entrée et
    à la relance ; une vague partie par les ennemis restants n'en allume
    aucune ; le bandeau dit le compte à chaque temps (« Vague 1 dans N temps »,
    sans run), se tait sous la pause, le redit à la reprise, et se tait de
    nouveau à la relance, la salle attendant ;
  - sur la salle livrée, les entrées que nomme sa première vague sont
    allumées, avec la matière du cercle et elles seules, de l'image qui lance la
    salle jusqu'à l'image avant son entrée (au moins seize images par temps du
    compte), le bandeau dit le compte à chacune, et à
    l'entrée de la vague plus aucune n'est allumée (avec quatre temps
    d'allumage, aucune entrée n'est allumée à huit temps du départ).
- `PremierCoupTests` joue la salle livrée aux mesures de la scène (le cercle,
  les entrées, le mannequin sur le chemin), seize images par temps, le héros
  immobile dans le cercle : du temps d'ouverture au premier coup résolu, au
  moins `tempsAvantLePremierCoup`. Un relevé sans coup échoue, et le même
  fichier avec `apres 4` tombe sous le plancher (11,2 temps).
- `ReperesAuBordTests` joue la même salle, avec la caméra de la scène qui suit
  le héros, à 1280 × 720, 1600 × 900, 1920 × 1080 et 1280 × 800 : chaque entrée
  allumée et chaque ennemi en vie qui ne se voit pas, hors de l'écran ou sous
  l'interface, a son repère au premier bord rencontré, sans couvrir l'interface,
  du côté où il est, la pointe vers lui ; rien de ce qui se voit n'en a. Les
  rectangles de l'interface sont ceux de la fonction de chaque écran, les cases
  de l'équipement y entrent quand les réglages du butin et les emplacements sont
  donnés et pas sinon (un point sous elles est repéré dès que la salle a son
  butin du seuil, et son repère ne les couvre pas), le compteur de la bourse
  juste après elles quand les réglages de la run sont donnés aussi (un point sous
  lui est repéré dès que la salle les porte), et celui de chaque jauge
  borde exactement ce qu'elle fabrique. Un point du sol vu au
  milieu de chaque rectangle est repéré, un point de l'écran libre ne l'est pas
  (la règle d'avant, qui ne regardait que l'écran, échoue ici). Depuis le
  cercle, à chaque image du compte, chaque entrée allumée se voit ou est
  repérée, et l'échantillon doit montrer les deux ; le héros placé pour que
  l'entrée nord-est passe sous la jauge de vie la voit repérée à chaque image
  d'un temps (la règle d'avant échoue aussi). De l'entrée de la première vague à
  son premier coup, chaque ennemi se voit ou est repéré à chaque image, et
  l'échantillon doit montrer les deux ; un ennemi tombé, la pause et l'écran de
  mort n'ont aucun repère ; la toile est sous la pause, sans entrée, à la
  couleur et à la taille des réglages.
- `SallesDeLaRunTests` juge le dossier des douze salles de la run : douze
  fichiers aux noms attendus, chacun accepté par le cœur avec les types du
  catalogue et les entrées de la scène, chaque vague avec `apres`, chaque ennemi
  avec son entrée ; un dossier vide ou absent, onze ou treize fichiers, un type
  ou une entrée inconnus, une vague sans `apres` sont vus. Les bornes de chaque
  série sont lues dans les fichiers (vagues, ennemis, types, première vague à 8,
  dernière au plus tard à 64) et chaque borne dépassée est vue ; la première salle
  de la run, celle que le fichier de run du jeu déclare, a les siennes (3 vagues,
  10 pillards, première vague à 2 et par le nord), et chacune dépassée dans une
  copie est vue. Aux mesures de
  l'arène, le héros immobile dans le cercle comme à sa place de départ n'est
  touché qu'après `tempsAvantLePremierCoup` temps (la première salle, qu'après
  `tempsAvantLePremierCoupDeLaPremiereSalle`) ; le même fichier, sauf la première
  salle, sa première vague avancée juste au-delà de la marge mesurée (de floor(écart − plancher) + 1
  temps, puis d'un temps de plus tant qu'il passe, jusqu'à `apres 0`), tombe sous
  ce plancher, salle par salle ; une salle qui n'y tombe jamais est une faute.
  Le tableau des douze salles est égal à ce que le cœur lit dans les fichiers ; un tableau sans ligne, ou une cellule fausse d'un seul
  chiffre, est vu. Ces contrôles sont ceux d'un dossier de douze salles
  (`DouzeSalles`), que les salles des Orgues partagent.
- `PremiereSalleTests` (rouge d'abord) : la première salle de la run compte trois
  vagues de 3, 3 et 4 pillards, lus dans son fichier, et les suivantes partent dès
  qu'il reste un pillard ; sa première vague est dehors au plus tard 2 s après
  l'ouverture, calculé du tempo livré puis relevé en la jouant. Jouée en entier,
  le héros soigné et un pillard abattu tous les deux temps, chaque vague après la
  première part par les ennemis restants, quand il n'en reste qu'un ; aucun
  pillard ne marche, ne frappe ni n'est touché pendant sa marque et sa sortie, et
  la marque n'a jamais la matière ni la couleur du danger. Un héros immobile,
  dans le cercle comme à sa place de départ, n'est pas touché avant
  `tempsAvantLePremierCoupDeLaPremiereSalle` temps ; la même salle, sa première
  vague par le sud et partie un temps plus tôt, frappe sous ce plancher.
- `FinDeSalleTests` (rouge d'abord) joue la première salle livrée de la même
  façon, le héros soigné et un pillard abattu tous les deux temps.
  - Le temps du jeu reste entier à chaque pillard abattu sauf le dernier, et
    pendant que la dernière vague est encore dans la neige. Il passe au facteur
    à l'image du dernier, abattu d'un coup porté comme d'un renvoi.
  - Un ultime qui vide la première vague ne ralentit rien, et la deuxième
    arrive. La halte ne ralentit jamais.
  - Le ralenti suit sa règle image après image sur l'horloge audio, puis rend
    le temps entier.
  - Un facteur, une durée, un retour, une approche ou une sortie de la
    récompense réglés hors de leur borne y sont ramenés.
  - Une attaque pressée part à son image sans lever le ralenti ; le dash le
    lève à son image.
  - La pause, la chute, la relance, « rejouer », la porte franchie, la remise,
    la halte et la disparition du composant rendent le temps entier, et il le
    reste aux images suivantes.
  - Pendant le ralenti, l'horloge du morceau, les temps de combat de la salle
    et le jugement d'une parade sont ceux du même essai dont le facteur vaut 1.
  - La caméra s'approche dans l'axe de son écart sans passer sous son approche,
    l'atteint, puis retrouve son écart et sa place.

  Le temps du jeu étant global dans l'éditeur, chaque test du projet le rend
  entier en commençant et en finissant (`TempsDuJeuRendu`).
- `SallesDesOrguesTests` juge de même le dossier des douze salles des Orgues :
  douze fichiers aux noms attendus, chacun accepté par le cœur avec les types
  du catalogue et les entrées de la scène ; onze fichiers, un fichier mal nommé,
  un type inconnu, une vague sans `apres` et un ennemi sans entrée sont vus. Les
  bornes de chaque série sont lues dans les fichiers : vagues et ennemis, les
  types que chaque série veut (le rôdeur seul, le mortier seul, les deux, les
  rôdeurs seuls ; un type des Orgues et un lourd ou un tireur ; le rôdeur et le
  mortier), la première vague à 8 et par le nord, la dernière au plus tard à
  64, et les délais de la série 3 plus courts que le plus court de la série 2.
  Chaque borne dépassée dans un fichier copié est vue, et une série 3 aussi lente
  que la série 2 aussi ; sans série 2, la règle des délais échoue. Le tableau est
  égal aux fichiers, et une cellule fausse est vue. Le répit se joue au tempo lu
  dans `MorceauDesOrgues.asset` (100, qui n'est pas celui des salles) : le héros
  immobile, dans le cercle comme à sa place de départ, n'est touché qu'après
  `tempsAvantLePremierCoup` temps, et chaque salle, sa première vague avancée
  au-delà de sa marge, tombe sous ce plancher ; aucune salle n'en est dispensée.
- `EnnemiTests` : l'ennemi décide son attaque au pas même qui l'amène à sa
  portée, même quand le reste est plus court que le plus petit pas d'un corps.
- `AreneTests` : la scène ne pose aucun ennemi ; sa salle est reliée à son
  fichier (la salle du jeu), au catalogue, au morceau, au héros et à ses deux
  portes ; d'ouest en est, un pan, la porte, un pan, la seconde porte, un pan,
  sans jour ni chevauchement, les portes de même largeur, symétriques, fermées
  au départ, qui arrêtent le héros et se franchissent vers l'extérieur ; le
  seuil est à sa distance du milieu des portes, dans la salle ; le héros part
  hors du cercle et frappe le mannequin sans y entrer ; les entrées sont dans
  l'arène et loin du cercle.
- `ReglesDuHerosTests` : le tableau des réglages de la salle est égal à
  l'asset.
- `CouleurDuDangerTests` : les repères au bord et leur réglage de couleur ne
  sont pas de la famille du danger.

La capture `-larsenScenario salle` joue la salle du jeu seule, la run débranchée
de la salle, du bandeau et du panneau. Regardée à l'œil : l'arène entière au
départ (le cercle, les quatre entrées, les deux portes fermées, le mannequin qui
porte son nom, aucun ennemi, le bandeau caché) ; avec la caméra de jeu, le
mannequin après un vrai coup hors du temps, son nom tu et le chiffre « 15 »
écrit en entier au-dessus de lui, hors de l'interface ;
depuis le cercle, au milieu du premier temps du compte (le bandeau dit
« Vague 1 dans 8 temps », les deux entrées de
la première vague déjà allumées, le repère de l'entrée nord-ouest au bord
gauche) ; au même instant, le héros déplacé dans l'arène pour que l'entrée
nord-est passe sous les jauges du coin haut gauche, son repère au bord de
l'interface, la pointe vers elle, aucun losange sur l'interface (sur la photo,
la capture confie l'interface à la caméra, et le disque allumé s'y dessine
par-dessus les marques : en jeu, l'interface passe par-dessus le jeu) ; la
première vague entrée, le héros revenu dans le cercle (un ennemi rapproché,
visible, sans repère ; l'autre repéré au bord) ; le milieu de la deuxième vague,
où aucun ennemi n'est caché sous l'interface (un ennemi de contact
annonce son coup sur le héros, le tireur son tir depuis son entrée, un
troisième approche, le bandeau dit « Vague 2 sur 3 ») ; puis la salle
nettoyée, la porte ouverte dans le bord nord, le bandeau qui dit « Nettoyée ».
La capture `-larsenScenario salles-de-la-run` joue de même la quatrième salle de
chaque série, seule, la run débranchée.

### Ce que le propriétaire essaie manette en main

Il lit le panneau, essaie ses gestes sur le mannequin et regarde ce qui s'y
écrit, entre dans le cercle quand il est prêt et nettoie la salle d'un trait.
Il dit si le cercle se comprend sans phrase qui l'explique ; si huit temps avant la
première vague, le compte au bandeau, les entrées allumées pendant tout ce
compte et les repères au bord de l'écran lui laissent voir venir les ennemis, ou
s'ils gênent. Pendant le
compte, l'entrée nord-est se voit en haut de l'écran depuis le cercle : seule la
nord-ouest a son repère, au bord gauche ; il n'y en a pas un second à chercher.
Il dit si les vagues suivantes arrivent trop tôt (dès qu'il ne reste qu'un
ennemi) ; si le tireur, qui tire de 9 m, tire de
trop loin pour qu'on le voie à l'écran ; si sept ennemis font une salle trop
courte ; si les portes ouvertes se trouvent sans lire ; si le panneau des
commandes lui manque une fois la run partie.

**La salle des pillards, dans le build figé.** Il entre dans le cercle et ne
doit jamais attendre : deux secondes après l'ouverture (2 à 2,5 s après son
entrée dans le cercle, la salle s'ouvrant sur le temps qui suit), trois pillards
sont sortis de la neige et courent. Il dit si les pillards pressent sans qu'il cesse de lire leurs
attaques (deux au plus annoncent ensemble, les autres tournent autour de lui) ;
si les marques froides se lisent comme une sortie à venir ; si la salle dure ce
qu'il faut ; si 5,5 m/s, l'annonce d'un temps, l'écart de 1,8 m autour de lui et
la vitesse de 1,5 m/s de ceux qui tournent font la bonne pression. Le corps du
pillard est celui de Meshy, qui monte du sol sans geste propre, et dont la
marche, une course sur place, joue à 5,5 m/s à 0,74 fois sa vitesse (« Les ennemis
sur leur squelette »).

## La mort et la relance

Mourir ne coûte qu'un geste : la run repart de sa première salle en moins de
cinq secondes, et le morceau ne s'arrête pas.

**L'écran de mort** (`EcranDeMort`) s'ouvre à l'image où le héros tombe, sur
une toile fabriquée à la première chute, sous celle de la pause et au-dessus du
reste. Il est sobre, dans les tailles et les couleurs de la pause :

- « Tombé » ;
- « Salle 6 sur 12 », la salle de la run où le héros est tombé, lue à
  l'ouverture ; la ligne manque sans run reliée. Tombé pendant le combat du boss,
  elle dit « Au boss », run ou non ;
- « Dernier coup reçu : le tireur. », le nom à l'écran de l'ennemi qui a porté
  le coup fatal (« Les ennemis ») ; « Dernier coup reçu : le boss. » au boss ; la
  ligne manque si personne ne l'a dit ;
- « Meilleur combo : 12 », le plus haut que le combo soit monté pendant la
  run ;
- la rangée des objets que le héros porte (`RangeeDesObjetsGardes`), quand la
  run en laisse garder un (« L'objet gardé ») : une place par objet, trois au
  plus, de gauche à droite dans l'ordre des emplacements, chacune une case de
  `coteDUneCaseGardee` à la couleur de la rareté de l'objet, son nom dessous sur
  `rangeesDuNomGarde` rangées ; un cadre de `epaisseurDuCadreDuChoix`, à la
  couleur `couleurDuCadreDuChoix`, entoure l'objet choisi, dont le nom prend la
  couleur du choix. La run choisit le plus rare à l'ouverture. Sous elle,
  « Répertoire : 10 sur 15 » (les objets que le joueur connaît, rencontres de la
  run comprises, sur ceux du butin), puis, avec deux objets au moins, ce qui
  change le choix, tiré des liaisons (« croix, ←, Q, →, D ou stick gauche :
  changer l'objet gardé »). Sans objet porté, avec un fichier de run sans ligne
  `garde`, ou face au boss affronté par son cercle sans run, ni rangée ni ces
  lignes : l'écran est celui d'une run sans objet gardé ;
- un seul bouton, déjà choisi : « » Relancer la run », sauf quand le héros tombe
  face au boss affronté par son cercle, sans run : il dit alors « » Repartir »,
  comme l'écran « Boss vaincu ». Le geste et son délai restent les mêmes ;
- ce qui relance, tiré des liaisons : le bouton du bas, Espace, Entrée, ou un
  clic (« … : relancer » ; « … : repartir » quand le bouton dit « » Repartir »).

Le bandeau et le panneau des commandes se taisent sous lui.

**Un seul geste relance**, une seule fois. Il n'est lu qu'une fois passé
`delaiAvantLaRelance` (0,6 s) : la pression d'un combat qui finit ne relance
pas la run avant que le joueur ait vu ce qui l'a fait tomber. Le bouton est
éteint pendant ce délai, et s'allume quand le geste est lu. Les boutons qui
relancent sont aussi ceux du dash et de l'attaque : l'écran passe après le
héros à chaque image, le héros lit donc la pression alors qu'il est encore
tombé, et ne fait aucun geste en se relevant, ni tant que le bouton reste tenu.
La pause ouverte par-dessus l'écran de mort prend la main : il ne lit rien, et
attend ensuite que ses boutons soient relâchés, pour que la pression qui ferme
la pause ne relance pas la run.

**Gauche et droite changent l'objet gardé** : la croix, le stick gauche (au seuil
du stick des réglages du temps), les flèches, Q et D, lus à leur place sur le
clavier. Ils agissent dès l'ouverture, sans attendre `delaiAvantLaRelance` :
seule la validation attend le délai. Le choix fait le tour de la rangée, et la
run l'enregistre à chaque changement (« Le fichier du joueur ») ; quitter le jeu
depuis l'écran garde l'objet choisi. Valider relance comme sans rangée, au même
délai, et la relance ne rend que l'objet choisi. La pause ouverte, rien n'est lu.

**La relance se fait sur place** (`Relance`) : la scène ne se recharge pas, il
n'y a aucun chargement. Elle remet à leur état de départ :

- la run : elle est close (`ControleDeLaRun.Abandonner`, qui appelle
  `Run.Mourir` : la bourse et ce que le héros porte se vident, puis `Run.Garder`
  avec l'objet choisi) ; la suivante attend le cercle de la première salle, et
  partira sur une graine neuve, les échantillons joués à l'entrée dans le cercle,
  de l'état du joueur que la run close laisse (« La run en scène ») ;
- la salle : en attente, plus aucun ennemi ni zone, aucune vague partie, les
  portes fermées, le cercle de départ visible ; son fichier n'est pas relu, la
  run chargera sa première salle au cercle ;
- le héros : à la place où la scène l'a posé, la vie pleine, libre, l'ultime
  vide, aucun coup en cours ;
- le combo : zéro, son meilleur aussi, et l'intensité du combat à zéro : le
  morceau ne veut que sa première couche ;
- l'équipement : **la mort fait perdre ce que le héros porte, sauf l'objet
  gardé**. Les emplacements se vident, puis l'objet choisi revient dans sa case
  (`EquipementDuHeros.PorterLesGardes`), sans rien faire entendre. Sans objet
  porté à la chute, ou avec un fichier de run sans ligne `garde`, rien ne
  revient. La première salle de la run suivante redonnera un objet au moins rare
  (« La run ») ;
- la bourse : vide, le compteur à « 0 cuivre » ;
- le seuil : l'objet qui y restait disparaît ;
- le boss, remis avant la salle : son corps et ses zones retirés, le morceau du
  lieu choisi revenu s'il avait été quitté, son cercle de nouveau visible quand
  le lieu a un boss ; la salle remise rend son cercle de départ (« Le boss en
  scène », « Les lieux en scène »). Le lieu choisi reste, et avec lui son
  morceau et son ambiance.

**Cinq secondes au plus**, de la chute au premier geste possible, pour un
joueur qui valide dès que l'écran le lit : le délai avant la relance, plus la
relance elle-même, clôture de la run, enregistrement du fichier du joueur et
objet gardé rendu compris, qui se compte en millisecondes.
Après une mort au boss s'y ajoute le départ du morceau du lieu,
`delaiDuDepart` (0,2 s) : 0,6 + 0,2 s, et la relance. `Relance` mesure ce que
chacune a coûté, en temps réel.

**Le morceau ne s'arrête pas.** À la chute, il retombe à sa première couche,
quelle que soit l'intensité, au début de la mesure qui suit : la mort s'entend.
La relance remet l'intensité à zéro, mais ne fait pas repartir le morceau de
son début : il faudrait un silence jusqu'à la mesure suivante, pendant lequel
aucun geste ne pourrait être jugé. Le
premier geste du héros relevé se juge sur la même horloge. **Au boss, c'est
autre chose** : la relance quitte le morceau du boss pour celui du lieu choisi
(celui des salles à la fonderie), qui repart sur une horloge neuve (« Le changement de morceau ») ; avant son premier
échantillon, aucun geste n'est jugé, et chacun garde son effet.

**Tomber au boss de la run.** Le héros qui tombe face au boss que la run a
engagé par sa porte clôt la run comme une chute en salle (`Run.Mourir`) : l'écran
de mort dit « Au boss » à la place du rang de la salle, et la relance vide la
bourse et les cases (sauf celle de l'objet gardé), retire le boss, rend le cercle
de départ de la première salle et revient au morceau du lieu choisi. De la chute au
premier geste devant la
première salle, il faut moins de cinq secondes, le départ du morceau du lieu
compris.

**La porte franchie n'est pas une relance** : elle mène à la salle suivante de
la run, sur place, par le passage du voile (« La run en scène »), et **le héros
garde tout** : sa vie, la charge de son ultime, son combo, ce qu'il porte et sa
bourse. Seul l'objet laissé sur le seuil disparaît. La porte du boss ne fait pas
autrement : elle garde tout, et ne relance rien. **La relance ne passe pas par le
voile** : un passage en cours est oublié, et le voile levé à l'image même.

**À la chute du boss de la run**, l'écran de fin (« La run en scène ») ramène à
la première salle par la même relance : la run finie est close sans rien perdre
de plus, et la suivante part du cercle, la bourse vide et les cases aussi, sauf
celle de l'objet gardé, sur le morceau du lieu choisi.

**L'objet gardé.** Le fichier de run du jeu a sa ligne `garde 1` : à la fin d'une
run (le héros tombé en salle ou au boss, ou la run finie), le héros garde un des
objets qu'il porte (« La mort », « La run en scène »). La run note la fin à
l'image où elle arrive : le plus rare est choisi, à rareté égale celui du premier
emplacement, et le choix s'enregistre dans le fichier du joueur (« Le fichier du
joueur ») ; il s'enregistre de nouveau à chaque changement, et quitter le jeu à
cet instant garde l'objet choisi. La relance le fait garder par le cœur, et la run
suivante part en le portant.

### Ses preuves

Les tests EditMode `Larsen.Tests` :

- `RelanceTests`, sur une salle jouée loin de l'arène par une run de deux salles
  au même fichier, horloge audio posée par le test, clavier, souris et manette
  simulés par le paquet Input System :
  - un relevé de la run (partie, salle, bourse, objets portés, durée), de la
    salle, du héros, du combo (son intensité comprise) et des couches est pris au départ, au milieu du
    combat, puis après la mort et la relance : au milieu du combat, chacun des
    cinq a quitté son état de départ ; après la relance, chacun y est revenu ;
  - la salle relancée ne repart pas seule, et se rejoue comme la première
    fois : mêmes vagues aux mêmes temps, mêmes ennemis aux mêmes entrées ;
  - de la chute au premier geste possible, le joueur pressant à chaque image :
    cinq secondes au plus, ce que la relance a coûté compris, clôture de la run
    comprise ; avec un délai de
    six secondes dans la donnée, la mesure dépasse la borne : la preuve peut
    échouer ; le délai livré est réglé, sous la moitié de la borne ;
  - l'écran ne s'ouvre pas sur un héros debout, s'ouvre à l'image de la chute,
    dit la salle de la run (« Salle 1 sur 2 »), qui a porté le dernier coup et
    le meilleur combo, porte « » Relancer la run », nomme ses touches, et reste
    sous la pause ; sans auteur, il ne nomme personne ; sans run, il ne dit pas
    de salle ;
  - pendant le délai, le geste ne relance rien et le bouton est éteint ; le
    délai passé, un geste relance une fois, et le bouton tenu ou repressé ne
    relance plus ; une seconde mort rouvre l'écran avec son délai ;
  - par les vraies entrées : le bouton du bas, Espace, Entrée et le clic
    relancent, et aucun ne fait dasher ni frapper le héros relevé, à l'image de
    la pression comme tant qu'il reste tenu ; l'écran passe après le héros, la
    pause avant ;
  - la pause ouverte sur l'écran de mort ne relance rien, la pression qui la
    referme non plus, tant qu'elle reste tenue ;
  - à la chute, le morceau veut sa première couche alors que l'intensité en
    ouvre encore d'autres, la retombée est datée au début d'une mesure à venir,
    le morceau n'est pas reparti de son début, la relance remet l'intensité à
    zéro, et le premier geste du héros relevé est jugé sur le temps ;
  - une salle remise en plein combat ne garde ni ennemi, ni zone, ni vague en
    attente.
- `RelanceTests.FaceAuBoss`, dans l'arène du boss montée loin de l'arène :
  - le héros, à une seule vie, tombe d'un vrai coup du boss : l'écran dit « Au
    boss » et « Dernier coup reçu : le boss. », son bouton dit « » Repartir »
    (aucune run partie) et le geste relance quand même ; tombé dans une salle de
    la run, sans boss, il dit la salle comme avant ;
  - la relance après une mort au boss ramène les deux cercles, le héros à sa
    place la vie pleine, le combo à zéro et le morceau des salles
    (`ReglagesEnSections` nul, `NumeroDuMorceau` augmenté), et
    `DureeDeLaDerniereRelance` + `delaiAvantLaRelance` + `delaiDuDepart` reste sous
    5 s ;
  - la même scène avec une relance qui ne connaît pas le boss est vue fautive : le
    boss reste, son morceau joue.
- `RelanceTests.AuBossDeLaRun`, dans la scène de la run montée loin de l'arène
  (`DeLaChuteAuBossAuPremierGestePossibleDevantLaPremiereSalleMoinsDeCinqSecondes`) :
  le héros joue les douze salles et les trois haltes, passe la porte du boss et
  tombe d'un vrai coup du boss ; l'écran de mort dit « Au boss » à la place de la
  salle et garde « » Relancer la run » (la run est partie) ; le joueur validant
  à chaque image, la relance revient au morceau des salles (`ReglagesEnSections`
  nul, `NumeroDuMorceau` augmenté), clôt la run,
  ramène la salle 1 en attente avec son cercle, et le temps de la chute au
  premier geste, plus `delaiDuDepart`, reste sous cinq secondes, la rangée des
  objets portés ouverte pendant toute la mesure.
- `RelanceTests.AvecLaRangeeDesObjetsGardes`, dans la scène de la run du jeu
  (`garde 1`) : rouge d'abord, le héros tombé en salle avec un commun, un rare et
  un légendaire, la rangée des trois objets ouverte, le joueur validant à chaque
  image, la chute au premier geste possible reste sous cinq secondes, ce que la
  relance a coûté compris, et la relance ne rend que le légendaire ; avec un
  délai de six secondes dans la donnée, la mesure dépasse la borne.
- `RunEnSceneTests` : la porte franchie garde la vie, l'ultime, le combo,
  l'équipement et la bourse, sans relance ; la mort ramène la salle 1 en attente,
  la bourse vide et les cases aussi, sauf celle du plus rare des objets portés,
  et la run suivante part sur une graine neuve en le portant (« La run en
  scène ») ; la porte du boss garde l'intensité, et le plan du morceau du boss
  part sur les couches voulues de l'ancien, puis suit l'intensité du combat ;
  `TomberAuBossVideLaBourseEtLesCasesEtLaRunSuivantePartSurLeMorceauDesSalles` :
  rouge d'abord, le héros tombé face au boss de la run, la run du cœur meurt (bourse
  et équipement vidés, le récit dit la mort et le boss affronté) et garde le plus
  rare des objets portés, la relance vide la bourse et les cases sauf la sienne,
  retire le boss, rend les deux cercles et revient au morceau des salles, et la
  run suivante part du cercle de la première salle sur une graine neuve et sur ce
  morceau.
- `ObjetGardeTests`, sur la même scène de la run : rouge d'abord, tombé avec un
  commun, un rare et un légendaire, le héros se voit proposer les trois dans
  l'ordre des emplacements et la run choisit le légendaire à l'image de la chute,
  enregistré tout de suite ; le choix fait le tour de la rangée dans les deux
  sens, refuse un objet non porté, et chaque changement s'enregistre ; après la
  relance, seule la case du rare choisi est pleine, la bourse est à 0, et l'objet
  rendu ne fait rien entendre : le plan des couches ne date aucun changement et ne
  veut que la première couche ; à rareté égale, l'objet du premier emplacement est
  choisi ; la run suivante part en adoptant l'objet gardé sans rien faire entendre
  non plus, et sa première salle donne un objet au moins rare qui n'est pas lui ; sans objet
  porté, rien n'est choisi ni gardé. L'écran de mort, rouge d'abord, montre les
  trois objets dans des cases à la couleur de leur rareté, leurs noms, le cadre
  sur le légendaire, « Répertoire : 9 sur 15 » et la ligne des touches ; la croix
  à droite, avant le délai et sans relancer, entoure le premier objet (la rangée
  fait le tour) et le fichier du joueur le garde aussitôt, la croix à gauche
  revient ; le délai passé, le bouton du bas relance et seul l'objet choisi
  revient. Sans objet porté, l'écran n'a ni rangée ni ligne, et la croix ne
  choisit rien ; face au boss affronté par son cercle sans run, ni rangée, et la
  relance rend l'objet gardé de la run d'avant. L'écran de fin montre la rangée,
  et sa droite change l'objet gardé. Sur cinquante runs du cœur jouées au bout,
  chacune partie avec un objet de départ gardé, aucun seuil ni aucun étal ne le
  pose ; un échantillon sans seuil échoue, et un gardé qu'un seuil a posé est vu.
- `ButinSurLeSeuilTests` : la porte franchie mène à la salle suivante et garde
  l'équipement et le combo ; la mort puis la relance le vident, remettent
  l'intensité à zéro (le morceau ne veut que sa première couche), l'objet laissé
  disparaît et la run est close (sa run d'essai n'a pas de ligne `garde`).
- `DefenseTests` : le coup d'un ennemi donne son nom à l'écran au héros qu'il
  fait tomber.
- `AreneTests` : l'arène porte une seule relance, reliée au héros, à la salle,
  au combo, à la run et au boss, et un seul écran de mort, relié à eux, à la
  relance, à la run, au boss et aux réglages du butin livrés, comme l'écran de
  fin.

La capture `-larsenScenario mort`, regardée à l'œil : l'écran de mort sur la
première salle de la run en combat (« Salle 1 sur 12 », le dernier coup, le
meilleur combo, le bouton « » Relancer la run » allumé, le rappel de la pause
seul en bas à gauche), puis la run relancée d'un geste : l'arène au départ, le
bandeau qui dit « Salle 1 sur 12 », le panneau des commandes entier ; enfin
(« c-au-boss ») le héros tombé face au boss engagé par son cercle, sans run : « Tombé »,
« Au boss », et le bouton « » Repartir » allumé.

### Ce que le propriétaire essaie manette en main

Il se laisse tomber en salle 6, lit l'écran, relance, et se retrouve devant le
cercle de la salle 1, la bourse vide, les cases aussi sauf celle de l'objet gardé ;
il recommence trois fois de suite.
Il dit si 0,6 s avant que le geste soit lu, c'est trop long quand on veut
repartir, ou trop court pour lire ce qui l'a fait tomber ; si relancer par le
bouton du dash lui a fait faire un geste en se relevant ; si le morceau qui
retombe à sa première couche sans s'arrêter lui convient, ou s'il attendait un
vrai redémarrage ; si l'écran sombre cache trop l'endroit où il est tombé. Il se
laisse aussi tomber au boss de la fonderie, par son cercle ou au bout de la run, lit « Au boss »,
relance, et se retrouve devant les deux cercles, le morceau du lieu revenu, la
bourse vide, les cases aussi sauf celle de l'objet gardé.

## Le banc de réglage

Le banc de réglage est un outil du propriétaire, pas du jeu : il sert à changer
en jouant les chiffres de la main, des coups, de leur recul, de la fin de salle et des chiffres des dégâts,
à les sentir tout de suite, puis à les garder dans un fichier. Il ne décide d'aucune règle. Son code est
`BancDeReglage`, ses chiffres `ChiffresDuBanc`, ses touches `EntreesDuBanc`.

**Ce que c'est.** Le champ `allume` de `ReglagesDuBanc.asset` l'allume. Éteint
(ou sans cet asset), la touche ne fait rien, aucune de ses entrées n'est
active, aucun fichier n'est lu et aucune toile n'existe. Il est allumé dans le
build livré.

**Ce qu'il montre.** Un panneau étroit au bord droit de l'écran, sous le
bandeau de l'arène :

- un titre, « Banc de réglage · 7 sur 59 » (la ligne choisie sur le nombre de
  lignes), qui ajoute « · écrit » après une écriture, tant qu'aucun chiffre n'a
  changé depuis ;
- 12 rangées (`rangeesMontrees`), qui suivent la ligne choisie : la fenêtre en
  garde 6 au-dessus d'elle (`rangeesAuDessusDuChoix`), sans sortir de la liste. Chaque rangée dit
  « nom : livré → mien », la virgule pour décimale, par exemple « dash, durée :
  0,14 → 0,13 ». La ligne choisie est en gras, et le chiffre qui diffère du
  livré prend sa couleur (`couleurDuChiffreChange`) ;
- la ligne des touches, tirée des liaisons telles qu'elles valent.

Sa toile passe sous celle de la pause et de l'écran de mort, et au-dessus du
bandeau. Il ne suspend rien et ne coupe aucune entrée du héros : on se bat
panneau ouvert. Son rectangle se calcule des réglages du banc, de ceux du
bandeau et de la taille de l'écran, jamais du texte mesuré.

**Les liaisons.** La manette et le clavier sont actifs ensemble.

| geste | manette | clavier |
|---|---|---|
| ouvrir ou fermer | Select | F1 |
| choisir | croix haut et bas | Page↑ et Page↓ |
| changer d'un cran | croix gauche et droite | « - » et « = », lues à leur place |
| rejouer | clic du stick droit | F5 |
| écrire | clic du stick gauche | F6 |

La croix fait le tour de la liste. Écrire et rejouer ne se font que panneau
ouvert : un clic de stick en plein combat ne fait rien. Aucune liaison du banc ne
sert au combat, ni à équiper, ni aux touches de clavier de la pause, et aucune
ne sert à deux gestes du banc. La croix sert aussi à la pause et à l'écran de
mort, mais jamais en même temps : le banc ne lit rien tant que le combat est
suspendu (la pause, la chute, l'écran de fin), et ces écrans ne lisent rien tant
qu'il ne l'est pas.

**Les bornes.** Un chiffre ne sort jamais de [minimum ; maximum] de sa ligne, ni
du plafond que sa donnée porte pour lui : le maximum de la ligne est ramené sous
ce plafond. Un minimum est toujours plus que 0, car 0 veut dire « non réglé ».
Un cran ajoute ou retire le pas de la ligne, compté en décimal : dix crans de
0,01 font 0,1, et le chiffre revenu au livré lui est égal. Le facteur du ralenti
et l'approche de la caméra portent dans leur donnée un plancher, pas un plafond :
leur minimum est ce plancher (0,1 et 0,6) et leur maximum 1, sans champ de
plafond.

Le chiffre est écrit dans la donnée même (`ReglagesDuHeros`,
`ReglagesDeLEnnemi`, `ReglagesDeLaSalle`). Le geste suivant du héros ou de
l'ennemi le lit ; un coup déjà parti garde les siens, figés à sa pression. Ce qui
se lit à chaque image (la course, la durée d'un dash en cours, les reculs) change
à l'image suivante. La fin de salle lit les siens au nettoyage : un chiffre
changé vaut pour la fin de salle suivante, pas pour celle qui court. Une
ligne mal réglée (champ ou plafond inconnu, pas ou minimum qui n'est pas plus que
0, maximum sous le minimum ou au-dessus du plafond, livré hors de ses bornes,
ligne en double) est dite au journal (« BANC : … ») au branchement ; une ligne
dont le champ est inconnu, ou dont le pas n'est pas plus que 0, ne se change pas.

**Rejouer** (`Relance.Rejouer`). La relance sur place (« La mort et la
relance »), puis la première salle ouverte sur le temps qui suit, sans repasser
par le cercle. La run en cours est close comme à une mort, et une run neuve part
(`ControleDeLaRun.PartirSansLeCercle`). Les chiffres changés restent.

**Le fichier.** `chiffres-du-banc.txt` (`nomDuFichier`) à côté de `Larsen.exe` ;
dans l'éditeur, `unity/Temp/`. Il porte une ligne `asset.champ = valeur` par
chiffre qui diffère du livré, dans l'ordre de la liste, la valeur en culture
invariante (point décimal) et telle qu'elle se relit à l'identique, par exemple :

```
ReglagesDuHeros.dureeDuDash = 0.13
ReglagesDeLaSalle.dureeDuRalenti = 0.6
```

Au lancement, le banc allumé le relit et l'applique. Une ligne illisible, un
champ que la liste ne montre pas ou une valeur hors de ses bornes est dite au
journal (« BANC : … ») et ignorée. Le banc détruit rend les chiffres livrés à
leurs données : l'éditeur ne garde rien de ce qu'on a changé.

**Le fichier n'est pas la donnée.** Un agent en mode direct reporte ce fichier
dans les données (`ReglagesDuHeros.asset`, `ReglagesDeLEnnemi.asset`,
`ReglagesDeLaSalle.asset`). Le banc
ne change jamais un chiffre livré.

### La liste du banc

Les 59 lignes de `ReglagesDuBanc.asset`, dans l'ordre de l'écran. Le livré est
lu dans l'asset du héros, du pillard ou de la salle ; le plafond est le champ de la
même donnée qui borne la ligne, avec sa valeur livrée. Ni dégâts ni vie. Les
chiffres entiers (les comptes d'éclats, l'apparition de la récompense) n'ont pas
de ligne.

| nom à l'écran | champ | livré | pas | bornes | plafond |
|---|---|---|---|---|---|
| course, vitesse | `ReglagesDuHeros.vitesseDeMarche` | 7,5 | 0,25 | 4 à 12 | — |
| course, départ | `ReglagesDuHeros.dureeDeLaMontee` | 0,05 | 0,01 | 0,01 à 0,1 | `dureeMaximaleDeLaMonteeEtDeLArret` (0,1) |
| course, arrêt | `ReglagesDuHeros.dureeDeLArret` | 0,04 | 0,01 | 0,01 à 0,1 | `dureeMaximaleDeLaMonteeEtDeLArret` (0,1) |
| dash, distance | `ReglagesDuHeros.distanceDuDash` | 3,6 | 0,1 | 1,5 à 7 | — |
| dash, durée | `ReglagesDuHeros.dureeDuDash` | 0,14 | 0,01 | 0,06 à 0,4 | — |
| appui gardé, fenêtre | `ReglagesDuHeros.fenetreDeLAppuiGarde` | 0,2 | 0,02 | 0,02 à 0,3 | `fenetreMaximaleDeLAppuiGarde` (0,3) |
| coup 1, élan | `ReglagesDuHeros.suiteDeLAttaque[0].elan` | 0,06 | 0,01 | 0,01 à 0,4 | — |
| coup 1, coup | `ReglagesDuHeros.suiteDeLAttaque[0].coup` | 0,08 | 0,01 | 0,02 à 0,3 | — |
| coup 1, récupération | `ReglagesDuHeros.suiteDeLAttaque[0].recuperation` | 0,18 | 0,01 | 0,05 à 0,6 | — |
| coup 1, avancée | `ReglagesDuHeros.suiteDeLAttaque[0].avancee` | 0,5 | 0,1 | 0,1 à 1,5 | `avanceeMaximale` (1,5) |
| coup 2, élan | `ReglagesDuHeros.suiteDeLAttaque[1].elan` | 0,06 | 0,01 | 0,01 à 0,4 | — |
| coup 2, coup | `ReglagesDuHeros.suiteDeLAttaque[1].coup` | 0,08 | 0,01 | 0,02 à 0,3 | — |
| coup 2, récupération | `ReglagesDuHeros.suiteDeLAttaque[1].recuperation` | 0,2 | 0,01 | 0,05 à 0,6 | — |
| coup 2, avancée | `ReglagesDuHeros.suiteDeLAttaque[1].avancee` | 0,5 | 0,1 | 0,1 à 1,5 | `avanceeMaximale` (1,5) |
| coup 3, élan | `ReglagesDuHeros.suiteDeLAttaque[2].elan` | 0,12 | 0,01 | 0,01 à 0,4 | — |
| coup 3, coup | `ReglagesDuHeros.suiteDeLAttaque[2].coup` | 0,1 | 0,01 | 0,02 à 0,3 | — |
| coup 3, récupération | `ReglagesDuHeros.suiteDeLAttaque[2].recuperation` | 0,3 | 0,01 | 0,05 à 0,6 | — |
| coup 3, avancée | `ReglagesDuHeros.suiteDeLAttaque[2].avancee` | 0,9 | 0,1 | 0,1 à 1,5 | `avanceeMaximale` (1,5) |
| coup de dash, élan | `ReglagesDuHeros.coupDeDash.elan` | 0,04 | 0,01 | 0,01 à 0,4 | — |
| coup de dash, coup | `ReglagesDuHeros.coupDeDash.coup` | 0,08 | 0,01 | 0,02 à 0,3 | — |
| coup de dash, récupération | `ReglagesDuHeros.coupDeDash.recuperation` | 0,2 | 0,01 | 0,05 à 0,6 | — |
| coup de dash, avancée | `ReglagesDuHeros.coupDeDash.avancee` | 1,2 | 0,1 | 0,1 à 1,5 | `avanceeMaximale` (1,5) |
| suite, délai | `ReglagesDuHeros.delaiDeLaSuite` | 0,35 | 0,05 | 0,05 à 1 | — |
| impact coup 1, arrêt | `ReglagesDuHeros.suiteDeLAttaque[0].impact.arret` | 0,05 | 0,01 | 0,01 à 0,12 | `arretSurImageMaximal` (0,12) |
| impact coup 1, secousse | `ReglagesDuHeros.suiteDeLAttaque[0].impact.amplitudeDeLaSecousse` | 0,08 | 0,01 | 0,01 à 0,3 | `amplitudeMaximaleDuTremblement` (0,3) |
| impact coup 2, arrêt | `ReglagesDuHeros.suiteDeLAttaque[1].impact.arret` | 0,05 | 0,01 | 0,01 à 0,12 | `arretSurImageMaximal` (0,12) |
| impact coup 2, secousse | `ReglagesDuHeros.suiteDeLAttaque[1].impact.amplitudeDeLaSecousse` | 0,08 | 0,01 | 0,01 à 0,3 | `amplitudeMaximaleDuTremblement` (0,3) |
| impact coup 3, arrêt | `ReglagesDuHeros.suiteDeLAttaque[2].impact.arret` | 0,08 | 0,01 | 0,01 à 0,12 | `arretSurImageMaximal` (0,12) |
| impact coup 3, secousse | `ReglagesDuHeros.suiteDeLAttaque[2].impact.amplitudeDeLaSecousse` | 0,16 | 0,01 | 0,01 à 0,3 | `amplitudeMaximaleDuTremblement` (0,3) |
| impact coup de dash, arrêt | `ReglagesDuHeros.coupDeDash.impact.arret` | 0,06 | 0,01 | 0,01 à 0,12 | `arretSurImageMaximal` (0,12) |
| impact coup de dash, secousse | `ReglagesDuHeros.coupDeDash.impact.amplitudeDeLaSecousse` | 0,1 | 0,01 | 0,01 à 0,3 | `amplitudeMaximaleDuTremblement` (0,3) |
| impact spéciale, arrêt | `ReglagesDuHeros.impactDeLaSpeciale.arret` | 0,09 | 0,01 | 0,01 à 0,12 | `arretSurImageMaximal` (0,12) |
| impact spéciale, secousse | `ReglagesDuHeros.impactDeLaSpeciale.amplitudeDeLaSecousse` | 0,18 | 0,01 | 0,01 à 0,3 | `amplitudeMaximaleDuTremblement` (0,3) |
| impact ultime, arrêt | `ReglagesDuHeros.impactDeLUltime.arret` | 0,12 | 0,01 | 0,01 à 0,12 | `arretSurImageMaximal` (0,12) |
| impact ultime, secousse | `ReglagesDuHeros.impactDeLUltime.amplitudeDeLaSecousse` | 0,3 | 0,01 | 0,01 à 0,3 | `amplitudeMaximaleDuTremblement` (0,3) |
| impact bloqué, arrêt | `ReglagesDuHeros.impactDuCoupBloque.arret` | 0,03 | 0,01 | 0,01 à 0,12 | `arretSurImageMaximal` (0,12) |
| impact bloqué, secousse | `ReglagesDuHeros.impactDuCoupBloque.amplitudeDeLaSecousse` | 0,05 | 0,01 | 0,01 à 0,3 | `amplitudeMaximaleDuTremblement` (0,3) |
| impact renvoyé, arrêt | `ReglagesDuHeros.impactDuCoupRenvoye.arret` | 0,1 | 0,01 | 0,01 à 0,12 | `arretSurImageMaximal` (0,12) |
| impact renvoyé, secousse | `ReglagesDuHeros.impactDuCoupRenvoye.amplitudeDeLaSecousse` | 0,2 | 0,01 | 0,01 à 0,3 | `amplitudeMaximaleDuTremblement` (0,3) |
| impact reçu, secousse | `ReglagesDuHeros.impactDuCoupRecu.amplitudeDeLaSecousse` | 0,25 | 0,01 | 0,01 à 0,3 | `amplitudeMaximaleDuTremblement` (0,3) |
| aimantation, portée | `ReglagesDuHeros.porteeDeLAimantation` | 3,5 | 0,25 | 0,5 à 8 | — |
| aimantation, angle | `ReglagesDuHeros.angleDAimantation` | 35 | 5 | 5 à 45 | `angleMaximalDAimantation` (45) |
| pillard, recul | `ReglagesDeLEnnemi.distanceDuRecul` | 0,5 | 0,1 | 0,1 à 3 | — |
| pillard, durée du recul | `ReglagesDeLEnnemi.dureeDuRecul` | 0,1 | 0,02 | 0,02 à 0,5 | — |
| pillard, coup fort | `ReglagesDeLEnnemi.distanceDuCoupFort` | 2,5 | 0,25 | 0,25 à 6 | — |
| pillard, durée du coup fort | `ReglagesDeLEnnemi.dureeDuCoupFort` | 0,25 | 0,05 | 0,05 à 1 | — |
| coup 1, recul | `ReglagesDuHeros.suiteDeLAttaque[0].impact.partDuRecul` | 1 | 0,1 | 0,1 à 2 | `partMaximaleDuRecul` (2) |
| coup 2, recul | `ReglagesDuHeros.suiteDeLAttaque[1].impact.partDuRecul` | 1,2 | 0,1 | 0,1 à 2 | `partMaximaleDuRecul` (2) |
| coup de dash, recul | `ReglagesDuHeros.coupDeDash.impact.partDuRecul` | 1,6 | 0,1 | 0,1 à 2 | `partMaximaleDuRecul` (2) |
| pillard, perte d'élan | `ReglagesDeLEnnemi.dureeDeLaPerteDElan` | 0,25 | 0,05 | 0,05 à 0,5 | `dureeMaximaleDeLaPerteDElan` (0,5) |
| traînée de lame, durée | `ReglagesDuHeros.dureeDeLaTraineeDeLame` | 0,12 | 0,01 | 0,02 à 0,4 | — |
| éclats, durée | `ReglagesDuHeros.dureeDesEclats` | 0,25 | 0,05 | 0,05 à 1 | — |
| pillard, éclatement, durée | `ReglagesDeLEnnemi.dureeDesEclatsDeLEclatement` | 0,4 | 0,05 | 0,05 à 1 | — |
| ralenti, facteur | `ReglagesDeLaSalle.facteurDuRalenti` | 0,3 | 0,05 | 0,1 à 1 | — |
| ralenti, durée | `ReglagesDeLaSalle.dureeDuRalenti` | 0,5 | 0,05 | 0,1 à 0,8 | `dureeMaximaleDuRalenti` (0,8) |
| caméra, approche | `ReglagesDeLaSalle.approcheDeLaCamera` | 0,85 | 0,05 | 0,6 à 1 | — |
| chiffres, durée | `ReglagesDuHeros.dureeDuChiffre` | 0,6 | 0,05 | 0,2 à 1 | `dureeMaximaleDuChiffre` (1) |
| chiffres, montée | `ReglagesDuHeros.monteeDuChiffre` | 0,8 | 0,1 | 0,2 à 1,5 | `monteeMaximaleDuChiffre` (1,5) |
| chiffres, taille | `ReglagesDuHeros.tailleDuChiffre` | 22 | 1 | 14 à 36 | `tailleMaximaleDuChiffre` (36) |

### La mise en page

Les tailles et les marges sont en pixels de référence de la toile ; les
couleurs sont froides, jamais celle du danger.

| réglage | champ | valeur |
|---|---|---|
| marge au bord droit | `margeDuBanc` | 16 |
| largeur du panneau | `largeurDuBanc` | 340 |
| rembourrage | `rembourrageDuBanc` | 10 |
| rangées de lignes montrées | `rangeesMontrees` | 12 |
| rangées montrées au-dessus de la ligne choisie | `rangeesAuDessusDuChoix` | 6 |
| rangées de la ligne des touches | `rangeesDeLAide` | 3 |
| taille du texte, en points | `tailleDuTexte` | 14 |
| hauteur d'une rangée | `hauteurDUneRangee` | 18 |
| écart sous le bandeau | `ecartSousLeBandeau` | 8 |
| fond | `couleurDuFond` | 0,09 ; 0,12 ; 0,18, opacité 0,92 |
| texte | `couleurDuTexte` | 0,82 ; 0,9 ; 1 |
| ligne choisie | `couleurDeLaLigneChoisie` | 0,93 ; 0,97 ; 1 |
| chiffre changé | `couleurDuChiffreChange` | 0,55 ; 0,85 ; 1 |

### À revoir à la démo

- Les liaisons choisies : Select et F1 pour ouvrir, la croix pour choisir et
  changer, les clics des sticks pour rejouer et écrire.
- Rejouer clôt la run comme une mort (la bourse et les cases se vident, sauf
  l'objet gardé ; le fichier du joueur enregistre la fin), et la run neuve part
  sur une graine neuve.
- Les pas et les bornes de chaque ligne.
- Une durée de dash changée pendant un dash vaut pour lui dès l'image suivante.
- Le panneau ouvert peut recouvrir un repère au bord droit de l'écran.
- Les dix lignes du recul des coups (pas de 0,1), de la perte d'élan du pillard
  (0,05), de la traînée de lame (0,01), des éclats et de l'éclatement (0,05), du
  facteur et de la durée du ralenti (0,05) et de l'approche de la caméra (0,05),
  leurs pas et leurs bornes.
- L'apparition de la récompense est un entier de temps (1 ou 2) : hors du banc,
  elle se règle dans `ReglagesDeLaSalle.asset`, en mode direct. Les comptes
  d'éclats, des entiers, restent hors du banc aussi, et le retour du ralenti n'a
  pas de ligne.
- Les trois lignes des chiffres des dégâts (la durée, pas de 0,05 ; la montée,
  0,1 ; la taille, 1 point), leurs bornes, et la taille réglée en nombre décimal
  pour que le banc reste fermé aux entiers.

### Ses preuves

Les tests EditMode de `Larsen.Tests` :

- `BancDeReglageTests`. Les données et le fichier : une liste vide, un champ ou
  un plafond inconnu, un pas ou un minimum fautif, un maximum au-dessus du
  plafond et un livré hors de ses bornes sont vus ; un cran change le chiffre
  dans la donnée même, y compris dans une structure ; un chiffre poussé au-delà
  de sa borne ou de son plafond y reste ; écrire puis relire rend les mêmes
  chiffres ; seuls les chiffres qui diffèrent du livré sont écrits ; une ligne
  illisible, inconnue ou hors bornes est ignorée et dite au journal ; rendre les
  livrés remet les données. La liste livrée : chaque ligne nomme un champ qui
  existe, sous le plafond de sa donnée, et la liste ne montre ni dégâts ni vie ;
  elle compte 56 clés, dont les dix du coup et de la salle (décimales, réglées,
  sous leurs plafonds), l'apparition de la récompense, un entier, n'en est pas, et
  une ligne retirée de la liste est vue. Le fichier écrit puis relu rend les mêmes
  chiffres, `ReglagesDeLaSalle` compris. Le tableau de « La liste du banc » est égal
  à l'asset, ligne par ligne.
  `Ecran` : éteint, aucune toile et le fichier n'est pas lu ; ouvert, les cinq
  actions partent dans l'image sans suspendre le combat ; la croix change un
  chiffre que seul le coup suivant lit ; le recul suivant du pillard lit le
  chiffre changé ; combat suspendu, le banc ne lit rien ; écrire pose le fichier,
  et panneau fermé il n'écrit rien ; le rectangle tient dans l'écran sous le
  bandeau ; un cran sur la part du recul du deuxième coup change le recul suivant
  du pillard ; le banc détruit rend les chiffres livrés aux trois données.
  `FinDeSalleChangee` : un cran sur « ralenti, durée » change la durée de la fin de
  salle suivante, lue sur l'horloge audio. `RejouerLaSalle` : panneau
  fermé, F5 ne fait rien ; ouvert, le héros est à sa place, la vie pleine et
  libre, une run neuve est partie, la salle est rouverte sur le temps qui suit
  sans le cercle, et le chiffre changé est resté.
- `AreneTests` : le banc de la scène est relié au héros, à la relance et aux
  réglages livrés, allumés.
- `ManetteSeuleTests` : chaque geste du banc a une liaison de manette, et ses
  sept actions appartiennent chacune à un geste.
- `EntreesTests` : aucune liaison du banc ne sert au combat, aucune touche de
  clavier du banc ne sert à la pause, aucune liaison ne sert à deux actions du
  banc, et une liaison posée sur le dash est vue.

Puis la capture, regardée à l'œil : `-larsenScenario banc`, « a-ouvert » (le
combat de la première salle à côté du panneau ouvert), « b-ligne-changee »
(la ligne « dash, durée » raccourcie d'un cran, dans la couleur du chiffre
changé) et « c-lignes-du-coup-et-de-la-salle » (le panneau sur les lignes du
recul, du ralenti et de la caméra, la ligne « ralenti, durée » allongée d'un
cran, dans la couleur du chiffre changé).

### Ce que le propriétaire essaie manette en main

Dans le build figé :

- nettoyer la première salle d'un trait sans s'arrêter de bouger ;
- marteler l'attaque ;
- enchaîner les trois coups, puis dasher au milieu du troisième ;
- frapper au sortir du dash ;
- parer en plein élan ;
- ouvrir le banc, raccourcir le dash et allonger la fenêtre de l'appui gardé,
  rejouer la salle d'une touche, comparer ;
- allonger le ralenti de la fin de salle et réduire le recul du deuxième coup,
  rejouer la salle d'une touche, comparer ;
- écrire, voir le fichier à côté de `Larsen.exe`, fermer, relancer et retrouver
  ses chiffres ;
- dire ce qui manque encore à la sensation.

## Le butin

Le butin pose ce que le héros peut porter : des objets, chacun à son
emplacement, avec sa rareté et au plus un effet plafonné sur un geste. Ce qu'il
porte change ses gestes, et ne touche pas la musique : les couches du morceau
suivent l'intensité du combat, pas l'équipement. Le code vit dans le cœur, en C#
sans Unity (`coeur/Larsen.Coeur/Butin.cs`, `GenreDArme.cs`, `Equipement.cs`,
`Tirage.cs`, `GenerateurAGraine.cs`, `MesureDuTirage.cs`, `MesureDesArmes.cs`), et tous les chiffres
dans un fichier d'objets. Le seuil des salles le fait jouer (« Le seuil »,
`unity/Assets/Larsen/Butin/`) : l'objet que la run donne, posé devant les portes
de la salle nettoyée et le bouton qui l'équipe. Les effets sont calculés et
bornés par le cœur, et le héros les lit
(`unity/Assets/Larsen/Heros/EffetsDuButin.cs`, « Le héros », « Ce que le héros
porte ») : sur le seuil, on choisit entre des objets qui renforcent chacun un
geste.

### Le fichier d'objets

Un fichier texte UTF-8 (avec ou sans marque d'ordre des octets, fins de ligne
Windows ou Linux), **un réglage ou un objet par ligne**, dans l'ordre qu'on
veut. `#` ouvre un commentaire jusqu'à la fin de la ligne. Les lignes vides
sont ignorées. Les mots s'écrivent en minuscules, sans accent. Les nombres
s'écrivent en chiffres, avec un point décimal, quelle que soit la langue de la
machine.

```
emplacements <nom> …
poids <rareté> <n>
plafond <effet> <valeur>
depart <nom> …
genre <nom> : <donnée> <valeur> …
objet <nom> : <emplacement> <rareté> [<effet> <valeur>] [genre <nom>]
```

| ligne | unité | sens |
|---|---|---|
| `emplacements` | des noms | les emplacements des objets ; un objet par emplacement |
| `poids` | un entier ≥ 0, une ligne par rareté | le poids de la rareté au tirage |
| `plafond` | l'unité de l'effet, ≥ 0, une ligne par effet | le plus que la somme de l'effet sur les objets portés peut valoir |
| `depart` | des noms, une ligne au plus, facultative | les objets connus dès la première run ; sans la ligne, tout le butin est connu |
| `genre` | une ligne par genre, facultative | un genre d'arme et les sept données de son attaque (« Les genres d'arme ») |
| `objet` | | un objet : son nom, son emplacement, sa rareté, au plus un effet avec sa valeur (≥ 0), et au plus un genre, avant ou après l'effet |

Les raretés s'écrivent `commun`, `rare`, `legendaire` ; les effets `degats`,
`dash`, `ultime`. Un nom (d'objet, d'emplacement, de genre) s'écrit en lettres,
chiffres, tirets et tirets bas.

Le fichier d'essai, `coeur/objets/essai.txt`, sert aux tests et au relevé :
trois emplacements (`arme`, `armure`, `talisman`) et quinze objets, sept
communs, cinq rares et trois légendaires, un légendaire par emplacement. Un
objet par emplacement suffit à dépasser chaque plafond d'effet : 9 points de
dégâts, 2 m de dash, 4 crans d'ultime. Sa ligne `depart` nomme neuf objets, un commun, un
rare et un légendaire par emplacement ; les six autres, `tambour-de-poing`,
`lame-de-cable`, `plastron-de-tole`, `dent-de-loup`, `rune-felee` et
`os-grave`, sont à rencontrer. La ligne `depart` se juge une fois les objets
lus : elle peut les précéder ; la liste lue suit l'ordre des objets du butin,
pas celui de la ligne.

Il déclare aussi trois genres d'arme, l'estoc, la taille et la masse (« Les
genres d'arme ») : ses cinq armes en nomment chacune un, et chaque genre est
porté par au moins un objet de départ.

### Un fichier refusé

Un fichier faux est refusé à la lecture, avec sa raison et sa ligne (-1 quand
aucune ligne n'est en cause). Il n'est jamais corrigé en silence. Sont refusés :

- un fichier introuvable ; un fichier vide (ni réglage ni objet) ; un fichier
  sans objet ;
- une clé inconnue, majuscule comprise, ou une ligne sans clé ;
- un réglage manquant (`emplacements`, le poids
  de chaque rareté, le plafond de chaque effet), donné deux fois, sans valeur ou
  avec une valeur de trop ;
- une ligne `emplacements` vide, un emplacement nommé deux fois ou mal écrit ;
- un emplacement ou une rareté inconnus ;
- un nom d'objet en double, mal écrit, absent ou en deux mots ; un objet sans
  « : » ;
- une ligne `couches-sans-objet` ou `apercu`, ou le mot `couches` n'importe où
  après le « : » d'un objet : le butin ne touche plus la musique, et le refus le
  dit avec sa ligne ;
- un effet inconnu, deux effets sur un objet, un effet sans valeur ;
- une valeur d'effet négative (aucun malus) ou illisible (une virgule, un
  signe plus, un point sans chiffre devant, des lettres) ;
- un effet ou un plafond `ultime` qui n'est pas un nombre entier de crans ;
- un poids négatif ou qui n'est pas un entier ; des poids tous nuls ;
- un plafond d'effet négatif ou illisible ;
- une ligne `depart` donnée deux fois (le refus donne la ligne de la première),
  vide (elle ne nomme aucun objet), qui nomme un objet que le fichier ne porte
  pas (inconnu), ou qui nomme deux fois le même objet ;
- un genre déclaré deux fois (le refus donne la ligne de la première) ; une
  ligne `genre` sans « : », sans nom, au nom mal écrit ou en deux mots ;
- une donnée de genre inconnue, manquante, donnée deux fois, sans valeur,
  illisible (une virgule, un signe plus, un point sans chiffre devant, des
  lettres, un nombre trop grand), nulle ou négative ; un demi-angle au-delà de
  180 ; un `enchaine` qui n'est ni `oui` ni `non` (majuscule comprise) ;
- un objet qui nomme un genre que le fichier ne déclare pas, qui nomme deux
  genres (ou deux fois le même), ou dont le mot `genre` est sans nom ;
- des objets de deux emplacements qui nomment un genre : le refus tombe sur la
  ligne du premier objet, dans l'ordre du fichier, dont l'emplacement diffère
  de celui du premier objet à genre, et donne la ligne de celui-ci.

### Le fichier du jeu

`unity/Assets/Larsen/Butin/ObjetsDuJeu.txt` : le fichier que le jeu lit et que
le build embarque, au même format que le fichier d'essai. Ses réglages sont
les mêmes : des poids de 60 / 30 / 10, des plafonds de 5 points de dégâts,
1,5 m de dash et 3 crans d'ultime.
Trois emplacements, quinze objets : neuf de départ, que nomme sa ligne
`depart`, et six à rencontrer. Chaque emplacement a cinq objets : deux
communs, deux rares et un légendaire. **La rareté dit ce que l'objet vaut** :
chaque commun porte un effet léger (+2 points de dégâts, +0,5 m de dash ou −1
cran d'ultime) ; chaque rare un effet net (+4 points, +1 m ou −2 crans) ;
chaque légendaire le plafond de son effet à lui seul (+5 points, +1,5 m ou −3
crans). Pour chaque effet, la valeur d'un commun est sous celle d'un rare,
elle-même sous celle du légendaire. Chaque effet est porté par deux communs et
deux rares et par un légendaire ; un emplacement ne porte jamais deux fois le
même à la même rareté, et chaque objet à rencontrer apporte à son emplacement un
effet que ses objets de départ n'ont pas. Le fichier ne déclare aucun genre
d'arme, et aucun objet n'en nomme : les cinq armes frappent avec l'attaque de
`ReglagesDuHeros.asset` (« Le héros », « L'arme portée change l'attaque »).
Un test garde le tableau des objets égal au fichier.

Le fichier d'objets à genres, `unity/Assets/Larsen/Butin/ObjetsAGenres.txt`,
est gardé hors du build : les mêmes quinze objets, le même départ, les mêmes
poids et les mêmes plafonds, et donc le même tirage, objet pour objet, plus deux
genres d'arme, l'estoc et la masse (voir « Les genres d'arme ») : l'estoc y est
porté par la lance à bobine et le pic à ressort, la masse par la masse de
ferraille. Ses effets gardent les valeurs d'avant (un commun +4 points, +1 m ou
−2 crans, un rare +2 points, +0,5 m ou −1 cran, un légendaire aucun effet) : le
tirage ne lit pas les effets, et la masse y garde son 22 + 4. Les tests de
l'estoc et de la masse se jouent sur lui, et un test garde le tableau des genres
égal à ce fichier.

| objet | emplacement | rareté | effet | au départ | genre |
|---|---|---|---|---|---|
| `masse-de-ferraille` | arme | commun | `degats` 2 | oui | aucun |
| `pic-a-ressort` | arme | commun | `dash` 0,5 | non | aucun |
| `lance-a-bobine` | arme | rare | `degats` 4 | oui | aucun |
| `faux-a-cable` | arme | rare | `ultime` 2 | non | aucun |
| `hache-du-grand-ampli` | arme | légendaire | `degats` 5 | oui | aucun |
| `gilet-de-cuir-brut` | armure | commun | `dash` 0,5 | oui | aucun |
| `cape-de-suie` | armure | commun | `ultime` 1 | non | aucun |
| `broigne-a-fusibles` | armure | rare | `dash` 1 | oui | aucun |
| `peau-a-clous` | armure | rare | `degats` 4 | non | aucun |
| `harnois-des-tempetes` | armure | légendaire | `dash` 1,5 | oui | aucun |
| `perle-de-verre` | talisman | commun | `ultime` 1 | oui | aucun |
| `croc-de-fonte` | talisman | commun | `degats` 2 | non | aucun |
| `amulette-a-diode` | talisman | rare | `ultime` 2 | oui | aucun |
| `aile-de-tole` | talisman | rare | `dash` 1 | non | aucun |
| `oeil-du-haut-parleur` | talisman | légendaire | `ultime` 3 | oui | aucun |

Les deux genres du fichier d'objets à genres :

| genre | élan | coup | récupération | portée | demi-angle | dégâts | enchaîne |
|---|---|---|---|---|---|---|---|
| `estoc` | 0,04 s | 0,06 s | 0,09 s | 3 m | 12° | 6 points | oui |
| `masse` | 0,26 s | 0,12 s | 0,38 s | 2,2 m | 80° | 22 points | non |

### Les emplacements et les raretés

- **Les emplacements sont nommés dans le fichier** ; celui d'essai en a trois.
  Un objet par emplacement : **équiper remplace** l'objet de l'emplacement et
  **rend l'ancien** (rien s'il était vide). Un objet d'un autre butin est
  refusé.
- **Trois raretés** : commun, rare, légendaire.

### Les effets

Un objet porte **au plus un effet** parmi trois :

| effet | unité | ce qu'il ajoute |
|---|---|---|
| `degats` | points | au coup de l'attaque |
| `dash` | mètres | à la distance du dash |
| `ultime` | crans, un entier | en moins sur la charge qu'il faut à l'ultime |

La somme de chaque effet sur les objets portés est **bornée par son plafond**,
lu dans le fichier. Un équipement vide donne 0 à chaque effet. **Aucun malus** :
une valeur négative est refusée. Dans le fichier du jeu, la valeur d'un effet
monte avec la rareté : un commun aide un peu, un rare nettement, un légendaire
porte à lui seul le plafond (« Le fichier du jeu »).

**Le héros les lit** (`EffetsDuButin`) : le héros en scène est relié à
l'équipement de la scène, et pose ses effets avant chaque pression et chaque pas
de temps ; un objet équipé au seuil compte dès le geste suivant. Les dégâts
s'ajoutent au coup de l'attaque avant le bonus du temps, les mètres au dash dans
la même durée, et les crans se retirent de la charge qu'il faut à l'ultime, que
la jauge compte (« Le héros », « Ce que le héros porte »). Sans équipement
relié, ou le fichier refusé, rien ne s'ajoute.

### Les genres d'arme

Un genre d'arme dit comment une arme frappe : les sept données de son attaque.
Le fichier d'objets déclare ses genres, un par ligne, et un objet peut en nommer
un (`genre <nom>`, avant ou après son effet). **Les genres sont gelés hors du
build** : le code, le format et la mesure ci-dessous restent, avec leurs tests,
mais le fichier d'objets du jeu n'en déclare aucun. Les genres de l'estoc et de la
masse vivent dans le fichier d'objets à genres, `ObjetsAGenres.txt` (« Le fichier
du jeu »), que le jeu ne lit pas.

```
genre taille : elan 0.08 coup 0.10 recuperation 0.22 portee 1.8 demi-angle 60 degats 10 enchaine oui
```

| donnée | unité | sens |
|---|---|---|
| `elan` | secondes de jeu, > 0 | l'élan avant le coup |
| `coup` | secondes de jeu, > 0 | le coup, pendant lequel il touche |
| `recuperation` | secondes de jeu, > 0 | la récupération après le coup |
| `portee` | mètres, > 0 | jusqu'où le coup porte |
| `demi-angle` | degrés, de 0 exclu à 180 compris | la moitié de l'arc que le coup balaie |
| `degats` | points, > 0 | ce que vaut un coup |
| `enchaine` | `oui` ou `non` | oui : une attaque coupe la récupération de la précédente ; non : elle attend sa fin |

- **Les sept données sont obligatoires**, chacune une fois, dans l'ordre qu'on
  veut. Les nombres se lisent en décimal exact, sans arrondi : élan, coup et
  récupération font le coup entier, et 0,08 + 0,10 + 0,22 vaut 0,40 tout rond.
- **Un seul emplacement porte des genres** : le héros n'en porte jamais deux.
  Un objet de cet emplacement peut n'en nommer aucun. Un genre qu'aucun objet
  ne nomme reste déclaré, sans emplacement.
- **L'équipement rend le genre porté** : celui de l'objet porté qui en nomme
  un, ou aucun (rien porté, une arme sans genre, ou l'arme retirée).
- **Un fichier sans ligne `genre` se lit comme avant**, objet pour objet et
  tirage pour tirage : il n'a aucun genre, et aucun objet n'en porte.
- **Le fichier du jeu ne déclare aucun genre**, et aucun de ses objets n'en
  nomme : les cinq armes frappent avec l'attaque de `ReglagesDuHeros.asset`
  (« Le héros », « L'arme portée change l'attaque »). Le fichier à genres
  déclare deux genres, l'estoc et la masse (« Le fichier du jeu ») ; la taille
  n'y est pas déclarée non plus, une arme sans genre frappe comme elle.
- Le genre ne change ni le jugement du temps, ni son bonus, ni l'absence de
  malus.

**Le rythme d'un genre** à un tempo est le nombre de croches que tient son coup
entier (élan + coup + récupération) : le plus petit n tel que la durée ne
dépasse pas n demi-temps (n × 30 / tempo secondes), **borne comprise**, calculé
en décimal exact. 1 est la croche, 2 le temps, 4 deux temps. À 150, un demi-temps
dure 0,20 s : un coup de 0,40 s tient pile deux croches et garde ce rythme, un
coup de 0,4001 s passe à trois.

**La cadence d'un genre** est le temps entre deux attaques au plus vite :
élan + coup s'il enchaîne, le coup entier sinon. Ses coups par seconde au plus
vite valent 1 / la cadence.

**Un genre en domine un autre** s'il est au moins aussi bon sur les quatre
critères (dégâts par coup, coups par seconde au plus vite, portée, demi-angle)
et meilleur sur l'un. À égalité sur les quatre, aucun ne domine.

**La mesure des armes** (`MesureDesArmes`) reçoit des genres et des tempos, en
battements par minute : par défaut **120 et 150**, ceux des salles et du boss.
Elle refuse une liste de tempos vide, un tempo nul, négatif ou donné deux fois.
Elle **échoue** :

- si la liste de genres est vide (un relevé vide ne prouve rien) ;
- si deux genres ont le même rythme à un tempo (la paire est nommée, avec le
  tempo) ;
- si le rythme d'un genre change d'un tempo à l'autre ;
- si un genre en domine un autre (le dominant et le dominé sont nommés).

Elle ne touche pas au temps : le jugement, la fenêtre, le bonus et l'absence de
malus restent ceux du « Jugement du temps ». Avec le fichier d'essai, l'estoc
(0,19 s) tient une croche à 120 et à 150, la taille (0,40 s) un temps, la masse
(0,76 s) deux temps, et aucun genre n'en domine un autre : la mesure passe.

Le fichier d'essai déclare trois genres. Ces chiffres vivent dans
`coeur/objets/essai.txt`, un test garde ce tableau égal au fichier, et ils sont
**à revoir manette en main**. La taille reprend les chiffres de l'attaque du
héros d'aujourd'hui.

| genre | élan | coup | récupération | portée | demi-angle | dégâts | enchaîne | portée par |
|---|---|---|---|---|---|---|---|---|
| `estoc` | 0,04 s | 0,06 s | 0,09 s | 3 m | 12° | 6 points | oui | `fendoir-hurlant`, `lame-de-cable` |
| `taille` | 0,08 s | 0,10 s | 0,22 s | 1,8 m | 60° | 10 points | oui | `hache-rouillee` |
| `masse` | 0,26 s | 0,12 s | 0,38 s | 2,2 m | 80° | 22 points | non | `marteau-ampli`, `tambour-de-poing` |

### Le tirage

- **Une rareté selon ses poids**, des entiers : chaque rareté sort en
  proportion de son poids sur la somme des poids. Une rareté de poids nul ne
  sort jamais du tirage de la rareté.
- **Puis un objet de cette rareté qui n'est pas porté**, chacun aussi probable.
  S'il n'en reste aucun, l'objet vient de la rareté d'en dessous.
- **Le premier tirage d'une tentative est au moins rare** : un commun tiré
  devient rare, et ce tirage ne descend pas sous rare. Le légendaire garde son
  poids. Ce plancher ne vaut que pour le premier tirage, qu'il rende un objet
  ou non. Un tirage peut reprendre une tentative commencée, sur une graine
  neuve : il n'a alors pas de plancher, même pour son premier objet.
- **Une absence se déclare** : quand aucun objet libre n'a la rareté tirée ni
  une rareté d'en dessous permise, le tirage ne rend rien. Il ne prend jamais
  un objet d'une rareté au-dessus.
- **Le hasard sort d'un générateur écrit dans le cœur**, SplitMix64, à graine
  donnée : des opérations entières sur 64 bits, la même suite sous dotnet comme
  sous Unity. Un entier sous n se tire sans biais, en rejetant les tirages qui
  tombent sous le reste de 2^64 par n. Jamais l'horloge du système, jamais le
  générateur de la plateforme : le contrôle `ProjetSansUnity` refuse les deux
  dans les sources du cœur.

**Le tirage d'un emplacement** est celui des portes et des étals de la run
(« La run ») : il ne prend que les objets de cet emplacement qui ne sont ni
portés ni réservés (l'objet posé sur le seuil, ceux de l'étal). Sa rareté suit
les poids des seules raretés qui y ont encore un tel objet : une rareté épuisée
laisse sa part aux autres selon leurs poids, sans repli vers celle d'en
dessous. Avec le légendaire de l'arme porté, le commun sort à 60 / 90 et le
rare à 30 / 90 ; avec les deux communs de l'arme réservés, le rare sort à
30 / 40 et le légendaire à 10 / 40. Une rareté de poids nul ne sort jamais.
Sans objet libre d'une rareté de poids non nul, l'emplacement n'est pas
tirable et le tirage ne rend rien. Il n'a pas de plancher, et compte comme un
tirage de la tentative : le plancher « au moins rare » ne revient pas après
lui. Savoir si un emplacement est tirable ne consomme pas le hasard.
`Equipement` sait aussi retirer l'objet d'un emplacement et le rendre : la
reprise d'un achat à l'étal s'en sert, et le seuil quand le héros reprend rien.

**Dans le jeu, c'est la run qui tire** (« La run en scène ») : une seule
tentative par run, sur la graine de la run ; le premier objet, celui de sa
première salle, a le plancher « au moins rare », et chaque objet promis par une
porte est le tirage de son emplacement.

**Les poids de la run.** Une run qui a pris des contraintes tire avec les poids
de leur nombre (« Les contraintes ») au lieu de ceux du fichier d'objets : tous
ses tirages, le premier objet, les portes et les étals. Le plancher « au moins
rare », le tirage d'un emplacement, le répertoire, les réserves, les prix et les
plafonds des effets ne changent pas : seule la part de chaque rareté bouge. Sous
trois contraintes, le premier objet est légendaire 25 fois sur 100 au lieu de
10. Une rareté de poids nul à ces poids ne sort jamais, et un emplacement n'est
tirable que s'il a un objet libre d'une rareté de poids non nul à ces poids.
Sans contrainte, ce sont les poids du fichier d'objets, et le tirage ne change
pas, objet pour objet.

**Le tirage dans un répertoire.** Chaque tirage peut recevoir un répertoire
(« Le répertoire ») : seuls ses objets sont libres, comme si les autres
n'existaient pas, y compris pour les parts des raretés. Si l'arme du répertoire
n'a qu'un commun et un légendaire, le commun sort à 60 / 70 et le légendaire à
10 / 70, et aucun rare ne sort. Un emplacement sans objet libre du répertoire
n'est pas tirable. La run tire **le premier objet et chaque objet promis par une
porte dans le répertoire de son départ**, sans les objets gardés ; **l'étal tire
dans tout le butin**, sans les objets gardés, avec les mêmes poids. Sans
répertoire, ou avec un répertoire qui est tout le butin (un fichier sans ligne
`depart`), le tirage ne change pas, objet pour objet.

### Le répertoire

Le répertoire est l'ensemble des objets que le seuil peut donner. Le code vit
dans le cœur (`coeur/Larsen.Coeur/EtatDuJoueur.cs`, `Run.cs`, `SuiteDeRuns.cs`).

- **Au départ de la première run**, c'est la ligne `depart` du fichier d'objets ;
  sans elle, tout le butin est connu. Le fichier du jeu a sa ligne `depart` :
  neuf objets de départ, six à rencontrer.
- **Le seuil ne donne que du répertoire** : le premier objet de la run (au moins
  rare) et l'objet promis par une porte se tirent parmi les objets du répertoire
  ni portés, ni réservés, ni gardés. Une porte ne promet un emplacement que s'il
  y reste un tel objet.
- **L'étal tire dans tout le butin**, connu ou non, avec les poids d'aujourd'hui.
  **Un objet dressé à l'étal est rencontré** : il rejoint le répertoire, acheté
  ou non. Le récit de la run le dit « (nouveau) » sur la ligne de l'étal.
- **Le répertoire d'une run est celui de son départ** : ce qu'elle rencontre ne
  compte que pour les suivantes. La même graine, le même répertoire, le même objet
  gardé et les mêmes choix redonnent la même run.
- **Le répertoire ne perd jamais un objet** : celui de la run suivante est
  exactement celui du départ plus les rencontres. Un objet rencontré devient
  donnable par un seuil et par une porte dès la run suivante.
- **Un répertoire sans objet au moins rare libre** n'est pas refusé à la lecture.
  Le premier seuil de la run ne pose alors rien, et l'épreuve compte la promesse
  « au moins rare » non tenue comme une faute de la run. Cela arrive avec une
  ligne `depart` sans rare ni légendaire, ou dès la deuxième run quand le seul
  objet rare ou légendaire du répertoire est celui que le héros garde. Le
  fichier d'essai a six rares et légendaires de départ, deux par emplacement :
  cela ne lui arrive pas.

**L'état d'un joueur** est son répertoire et les objets qu'il garde (« La
mort »). Le cœur l'écrit et le relit comme un texte UTF-8, une ligne par objet
connu, dans l'ordre du butin : `connu <nom>`, ou `garde <nom>` pour un objet
gardé, qui est aussi connu. La lecture suit les conventions des autres fichiers
(marque d'ordre des octets, fins de ligne Windows, commentaires, lignes vides,
ordre libre). Un texte illisible est déclaré avec sa raison et sa ligne, jamais
corrigé en silence. Sont refusés : un texte vide ; une clé inconnue, majuscule
comprise ; une ligne sans nom ou avec deux noms ; un nom que le butin ne connaît
pas ; un nom donné deux fois ; deux objets gardés du même emplacement.

L'état compte aussi les victoires du joueur et porte les contraintes qu'il a
prises pour sa prochaine run (« Les contraintes »). Il s'écrit après les objets :
`victoires <n>`, absente quand le joueur n'a aucune victoire et écrite seulement
au-dessus de 0 ; puis `contrainte <nom>`, une ligne par contrainte prise, dans
l'ordre où elles sont prises. Un état écrit avant ces lignes se relit tel quel :
0 victoire, aucune contrainte, et il se réécrit octet pour octet. Sont refusés,
avec leur ligne : des victoires sans valeur ou avec deux valeurs ; des victoires
illisibles (lettres, décimal, signe plus : seuls les chiffres, avec au plus un
signe moins, se lisent) ; des victoires négatives ; des victoires données deux
fois ; une contrainte sans nom ou avec deux noms ; une contrainte au nom mal
écrit (lettres, chiffres, tirets et tirets bas) ; une contrainte donnée deux
fois ; un texte sans aucun objet connu, même avec des victoires. Une contrainte
prise sans victoire est refusée à la ligne de la première : on ne prend une
contrainte qu'après le premier boss vaincu. La lecture ne juge pas les noms de
contrainte ; donnée avec le fichier de run, elle refuse en plus, avec sa ligne,
une contrainte que ce fichier ne déclare pas, et dit celles qu'il déclare.

L'état porte aussi le lieu choisi pour la prochaine run (« Le déroulé »). Il
s'écrit après les contraintes : `lieu <nom>`, seulement quand un lieu est choisi.
Sans elle, la run part dans le premier lieu du fichier de run, et un état écrit
avant cette ligne se relit et se réécrit octet pour octet. **Choisir un lieu ne
demande aucune victoire.** Sont refusés, avec leur ligne : un lieu sans nom ou
avec deux noms ; un lieu mal écrit (lettres, chiffres, tirets et tirets bas) ; un
lieu donné deux fois (le refus donne la ligne de la première). Donné avec le
fichier de run, l'état refuse en plus un lieu que ce fichier ne déclare pas, et
dit ceux qu'il déclare.

**L'état que laisse une run** : le boss vaincu ajoute une victoire ; la mort, en
salle ou au boss, n'en ajoute pas, ni une fin sans boss. Les contraintes prises
restent dans l'état suivant : le choix tient jusqu'à ce qu'on le change. **Le lieu
choisi reste aussi**, à la mort comme à la victoire. Une run refuse un état qui
porte une contrainte ou un lieu que son fichier de run ne déclare pas.

Le fichier d'essai garde ses quinze objets : neuf de départ, un de chaque rareté
par emplacement, et six à rencontrer.

| objet | emplacement | rareté | au départ |
|---|---|---|---|
| `hache-rouillee` | arme | commun | oui |
| `tambour-de-poing` | arme | commun | non |
| `marteau-ampli` | arme | rare | oui |
| `lame-de-cable` | arme | rare | non |
| `fendoir-hurlant` | arme | légendaire | oui |
| `cotte-de-fil` | armure | commun | oui |
| `plastron-de-tole` | armure | commun | non |
| `cuirasse-a-rivets` | armure | rare | oui |
| `armure-des-choeurs` | armure | légendaire | oui |
| `jeton-de-cuivre` | talisman | commun | oui |
| `dent-de-loup` | talisman | commun | non |
| `rune-felee` | talisman | commun | non |
| `corne-de-signal` | talisman | rare | oui |
| `os-grave` | talisman | rare | non |
| `crane-a-lampes` | talisman | légendaire | oui |

Un test garde ce tableau égal au fichier d'essai.

**À revoir à la démo** :

- un objet gardé ne se tire jamais de sa run, même quand le héros l'a laissé sur
  un seuil pour un autre objet : il ne revient ni par une porte ni à un étal
  avant la run suivante ;
- sans choix, et quand le fichier laisse garder plus d'un objet, la run garde
  les plus rares, et à rareté égale ceux des premiers emplacements ;
- « répertoire complet à la run k » désigne la première run qui finit en
  connaissant tout le butin, c'est-à-dire avec son répertoire au départ plus ses
  rencontres ;
- le joueur simulé de la suite tombe une fois sur huit dans chaque salle et
  face au boss : assez pour que dix runs comptent des chutes, des victoires et
  des haltes ;
- une ligne `depart` sans objet au moins rare est acceptée, et c'est la run qui
  compte la faute au premier seuil. L'autre lecture la refuserait à la lecture du
  fichier. Le fichier du jeu a trois rares et trois légendaires de départ : sa
  première run tient toujours la promesse.

### Le fichier du joueur

Le jeu enregistre l'état du joueur (« Le répertoire ») dans le fichier du joueur
(`FichierDuJoueur`, `unity/Assets/Larsen/Run/`), au format que le cœur écrit.

- **Où.** Dans le jeu construit, `joueur.txt` dans le dossier de données du
  joueur, à côté de `temps.json` ; dans l'éditeur en jeu (la capture comprise),
  `joueur.txt` dans le dossier `Temp` du projet, qu'Unity vide à chaque
  lancement ; hors du jeu (les tests EditMode), nulle part. L'éditeur, la capture
  et les tests ne touchent donc jamais le fichier du joueur de la machine ; un
  test ou un scénario donne le sien (`ControleDeLaRun.UtiliserLeFichierDuJoueur`).
- **La lecture**, une fois, quand la run se prépare (au lancement de la scène) :
  l'objet gardé est porté tout de suite, avant le cercle, dans sa case, sans
  rien faire entendre. **Absent, vide ou abîmé**, c'est un départ : les neuf
  objets de départ, rien de gardé, et le journal le dit (`SAUVEGARDE : …`). Une
  ligne qui nomme un objet que le butin ne connaît plus est ignorée, et le journal
  la nomme ; un objet gardé au-delà de ce que le fichier de run laisse garder
  reste connu sans être gardé, et le journal le dit ; **une contrainte que le
  fichier de run ne déclare plus est ignorée**, et le journal la nomme, comme un
  objet disparu. **La ligne `lieu <nom>` dit le lieu choisi** : absente ou abîmée,
  c'est le premier lieu du fichier de run ; **un lieu que le fichier de run ne
  déclare plus est ignoré**, et le journal le nomme (`SAUVEGARDE : …`), comme une
  contrainte disparue : la run part du premier lieu, et le reste du fichier se lit.
  Le fichier de run du jeu ne nommant plus que la fonderie, un joueur qui avait
  choisi les Orgues (`lieu orgues`) a sa ligne ignorée et dite au journal
  (`SAUVEGARDE : … il est ignoré, la run part du premier lieu`) : il repart à la
  fonderie dès la première note, avec son objet gardé, et son répertoire, ses
  victoires et ses contraintes se relisent tels quels.
  Le reste se juge par le cœur, avec le fichier de run, sans rien
  corriger en silence. **Un fichier d'avant les victoires et les contraintes**
  (sans ligne `victoires` ni `contrainte`) se lit tel quel : son répertoire et
  son objet gardé restent, 0 victoire, aucune contrainte, le premier lieu.
- **L'écriture**, à chaque rencontre, à chaque choix et à chaque contrainte : à
  l'image où la run entre dans une halte (le répertoire du départ grandi des
  objets que l'étal fait rencontrer, avec l'objet gardé du départ : quitter en
  pleine run garde celui d'avant), à l'image où la fin de la run est notée (le
  choix d'office), à chaque changement du choix, à la relance (l'état de la run
  suivante), à chaque contrainte prise ou laissée avant le cercle, et à chaque
  changement de lieu à la borne (« Les lieux en scène »). Tout ce qui
  s'écrit pendant une run ou à sa fin garde les victoires, les contraintes et le
  lieu du départ ; **la victoire s'écrit à l'image où le boss de la run tombe**, avant la
  relance : quitter le jeu sur l'écran de fin la garde. Le dossier se crée s'il
  manque ; un fichier qui ne s'écrit pas est dit au journal, et le jeu continue.

### Le répertoire en scène

- **La run part de l'état du joueur** (`ControleDeLaRun`) : son répertoire borne
  ce que les seuils donnent et ce que les portes promettent, et elle porte l'objet
  gardé.
- **À l'étal, un objet que le joueur n'a jamais vu est « nouveau »** : ni dans le
  répertoire du départ, ni rencontré à une halte d'avant de la même run. Il rejoint
  le répertoire à l'image où l'étal est dressé (le compte du répertoire le compte
  dès cette image), et sa carte le dit au bout de sa première ligne (« La carte,
  les cases et la pause »). À la run suivante, il est connu : sa carte ne le dit
  plus, et un seuil ou une porte peut le donner.

**À revoir à la démo** :

- la rangée des objets gardés fait le tour : la droite depuis le dernier objet
  revient au premier, la gauche depuis le premier va au dernier ; l'autre lecture
  s'arrêterait aux bouts ;
- quitter le jeu en pleine run garde l'objet gardé de la run d'avant : le fichier
  enregistré à la halte porte les rencontres et le gardé du départ ; seuls la fin
  notée et ses choix enregistrent un nouvel objet gardé ;
- seuls les objets hors du départ du butin peuvent dire « nouveau » à l'étal, et
  c'est eux que le contrôle de largeur de la carte juge avec la marque ;
- une rencontre faite à une halte n'est plus « nouveau » à une halte suivante de
  la même run, même si la run ne la compte qu'à partir de la suivante pour ses
  seuils et ses portes ;
- la ligne qui dit les touches du choix (« … : changer l'objet gardé ») se montre
  sous la rangée dès qu'il y a deux objets ; la fiche ne la demandait pas.

### Ce que le propriétaire essaie : l'objet gardé et le répertoire

Dans le build figé, à la manette seule, sans clavier : il joue une run jusqu'à une
halte au moins ; il y trouve, sur l'étal, un objet dont la carte dit « nouveau ».
Il tombe ou il gagne ; l'écran montre ses objets, le plus rare entouré, et
« Répertoire : 10 sur 15 » ; il pousse la croix à droite, valide, et se retrouve
devant le cercle, l'objet choisi dans sa case, les autres vides, « 0 cuivre ». Il
ouvre la pause, « Répertoire » : les objets qu'il connaît nommés, les autres en
cases sombres. Il quitte par la pause, relance le jeu : l'objet est toujours dans
sa case avant le cercle, et le répertoire dans la pause. Il joue la run suivante
avec lui ; une porte finit par lui donner l'objet vu à l'étal, qui n'est plus
« nouveau ».

Il dit si choisir casse l'élan de la relance ; si repartir avec un objet change son
début de run ; si « nouveau » se remarque sans qu'il le cherche.

Le parcours de la démo : il équipe la lance à bobine puis un gilet ; à la première
halte, un objet inconnu sur l'étal dit « nouveau » ; il tombe en salle 6 ; l'écran
montre ses objets, la lance entourée (la plus rare), et « Répertoire : 10 sur
15 » ; à droite, le gilet est entouré ; il valide : la case de l'armure est pleine,
les autres vides, « 0 cuivre » ; la pause dit dix objets nommés et cinq cases
sombres ; quitté et relancé, le jeu lui rend le gilet dans sa case.

### Le seuil

Ce que le héros porte vit dans `EquipementDuHeros`, qui lit le fichier du jeu
(un fichier refusé est dit au journal, `BUTIN : …`, et rien ne se tire) ; le
seuil vit dans `ButinDuSeuil`. Au départ d'une run, `EquipementDuHeros` adopte
l'équipement de la run (`Adopter`), qui ne porte que l'objet gardé, ou rien : la
run tire ses objets et ses portes d'après lui, et le seuil y échange. Quand le
héros portait déjà les mêmes objets (l'objet gardé, rendu avant le cercle),
l'adoption ne retire rien et ne fait rien entendre.

- **La salle nettoyée pose un objet sur le seuil**, à l'image où ses portes
  s'ouvrent, et jamais avant : celui que la run donne (`Run.Nettoyer`, « La
  run »), l'objet que promettait la porte prise, ou au moins rare en première
  salle. Le seuil ne tire rien lui-même. Une salle « cuivre », ou une promesse
  qui ne se tire pas, ne pose rien.
- Il est posé au sol, à `distanceDuSeuil` (2 m) devant le milieu des deux portes
  (devant la porte, quand la salle n'en a qu'une), dans la salle.
  **L'objet montre le modèle que le Studio lui a fait**, rangé au catalogue
  sous `objet:<son nom>`, ou à défaut `arme:<son nom>` : le modèle garde ses
  proportions, ramené pour que sa plus grande dimension vaille `tailleDeLObjet`,
  le centre de ses bornes à `hauteurDeLObjet` du sol, posé sur un socle plat
  (`coteDuSocle` de côté, `epaisseurDuSocle` d'épaisseur, « Le décor du
  Studio ») teint de la couleur de sa rareté : la rareté se lit toujours. Sans
  modèle, il garde sa forme simple (un cube de `tailleDeLObjet`, son centre à
  `hauteurDeLObjet` du sol) de la couleur de sa rareté. Ni le modèle ni le
  socle n'ont de collision. Quand l'objet au sol change (l'échange), sa forme
  change avec lui. Hors de l'écran ou sous
  l'interface, un losange au bord pointe vers lui (« La salle en scène », les
  repères au bord de l'écran).
- **Sa forme sort de la neige.** L'objet est posé, repéré et équipable dès
  l'image du nettoyage, mais sa forme part entièrement sous le sol, son sommet au
  niveau du seuil (son centre à `tailleDeLObjet` ÷ 2 sous le seuil), et monte en
  ligne droite jusqu'à son centre, à `hauteurDeLObjet`, en
  `tempsDApparitionDeLaRecompense` temps (1 temps, « Les réglages de la salle »),
  comptés depuis le temps en cours sur la carte du morceau, comme l'effacement de
  la porte. La sortie se lit sur l'horloge audio, jamais sur les images : le
  ralenti de fin de salle, ou tout autre temps du jeu ralenti, ne la change pas.
  Un objet rendu au sol par un échange suit la même sortie, sans la recommencer.
  Sans morceau qui joue, ou avec 0 temps, la forme se montre sortie tout de
  suite. Elle ne bouge plus ensuite.
- **Le bouton d'équipement** est le bouton de droite de la manette (B) et F au
  clavier, lu à sa place. Il ne sert à aucune des cinq actions ni à la marche.
  Il part à l'image où il est pressé, n'est pas jugé sur le temps, et ne
  nourrit ni le combo ni l'ultime. Un bouton tenu n'échange qu'une fois. À la
  halte, le même bouton achète à l'étal et rend un achat (« L'étal en scène »).
- **À `rayonDuButin` (1,8 m) du seuil**, à plat, il échange ce qui est au sol
  avec ce que porte son emplacement : l'objet s'équipe, et l'ancien prend sa
  place au sol (rien, si l'emplacement était vide : la forme se cache). Le
  même bouton échange de nouveau, tant que le héros n'a pas passé la porte.
  Hors de portée, il ne fait rien ; entrées coupées (la pause) ou combat
  suspendu (la pause, le héros tombé), non plus. La pression de B qui ferme la
  pause n'équipe pas.
- **Une note sonne à la pression**, tout de suite, une note de synthèse
  (`SonDeReussite`, comme celle de l'ultime) à la fréquence de la rareté de
  l'objet équipé, ou de celui reposé au sol quand on reprend rien.
- **Équiper, rendre ou reprendre ne fait rien entendre que la note** : ni
  l'intensité, ni les couches voulues, ni ce que le plan des couches a daté ne
  changent (« L'intensité et les couches »).
- **La porte franchie garde l'équipement ; la mort le vide** (« La mort et la
  relance »). Dans les deux cas, l'objet laissé sur le seuil disparaît : la run
  le retire quand une porte est passée, la relance quand le héros est tombé.

### La carte, les cases et la pause

Trois écrans disent le butin, tous sans entrée, en pixels d'écran depuis le coin
bas gauche ; leurs chiffres sont dans « Les réglages du seuil ». Les mots
viennent de `TextesDuButin` : le nom d'un objet est celui du fichier sans ses
tirets (« lance a bobine »), sa rareté s'écrit « commun », « rare »,
« légendaire », son effet « +4 dégâts », « +0,5 m de dash », « −2 crans
d'ultime » (le moins est le signe typographique U+2212, la virgule est
décimale) ou « aucun effet » pour un emplacement vide ; ce qu'un objet porte est
son effet seul, sans rien des couches ; son emplacement est suivi du nom du genre
d'arme pour un objet qui en a un (« arme · estoc »), et seul sinon (« arme »,
« armure »).

- **La carte** (`CarteDuButin`) est fixe, dans le coin bas droit, à
  `margeDeLaCarte` des bords, de `largeurDeLaCarte` × `hauteurDeLaCarte`, sur
  un fond plein ; le texte y est posé avec `margeDeLaCarte` de rembourrage, à
  `tailleDuTexteDeLaCarte`, et tient dans la place intérieure pour le plus long
  des noms. Elle se montre quand une place est posée sur le seuil et que le
  héros est à portée, et à la halte devant l'objet de l'étal à portée (« L'étal
  en scène »), avec une ligne de prix ; elle se cache sinon, les
  entrées du héros coupées (la pause) et le héros tombé (l'écran de mort). Le
  seuil passe avant l'étal, et l'un et l'autre avant les pierres. Elle se montre
  aussi devant une pierre des contraintes. Une ligne par rangée, sept au plus :
  - objet au sol : son nom et sa rareté (« lance a bobine · rare »),
    « emplacement : arme » (le genre d'arme au bout de cette ligne pour un objet
    qui en a un, « emplacement : arme · estoc », sans ligne de plus), son
    effet seul (« +4 dégâts » pour la lance à bobine, « +5 dégâts » pour la
    hache du grand ampli, légendaire), « à la
    place de : rien » (ou le nom de ce que porte l'emplacement), l'effet de ce
    que porte l'emplacement (« +2 dégâts » pour la masse de ferraille), absent
    devant un emplacement vide,
    puis « B | F : équiper », les touches tirées des liaisons du bouton ;
  - rien au sol (le héros y a laissé rien) : « rien », puis « emplacement :
    arme », « aucun effet », « à la place de : » ce que le héros porte, l'effet
    de ce qu'il porte, et les touches ;
  - devant un objet de l'étal de la halte, une ligne de prix s'insère sous la
    première : « 45 cuivre » pour un objet à vendre, « rend 45 cuivre » devant
    ce qu'un achat a laissé (un objet, ou « rien »). Le prix est lu dans le
    fichier de run ; la carte a sept lignes au plus ;
  - devant un objet de l'étal que le joueur n'a jamais vu (« Le répertoire en
    scène »), la première ligne finit par « · nouveau » (« faux a cable · rare ·
    nouveau »), sans ligne de plus ; le mot prend la couleur
    `couleurDeLaMarqueNouveau`, froide. L'ancien objet qu'un achat laisse sur
    l'étal ne le dit jamais ;
  - devant une pierre des contraintes (« Les contraintes en scène »), quand ni le
    seuil ni l'étal n'ont la parole, quatre lignes : le nom de la contrainte sans
    ses tirets, son effet chiffré lu dans le fichier de run (virgule décimale),
    le butin que les contraintes prises donnent, puis les touches du bouton
    d'équipement tirées de ses liaisons. Devant « coups lourds », sans
    contrainte prise : « coups lourds », « +1 point par coup reçu », « butin : 0
    sur 3 », « B | F : prendre ». Le bouton pressé, la carte se refait à l'image
    suivante, sans se cacher : « butin : 1 sur 3 » et « B | F : laisser ». L'effet
    s'écrit « vie des ennemis ×1,5 », « +1 point par coup reçu » (« +2 points »
    au pluriel), « la halte rend 2 points » (« 1 point » au singulier), « délai
    des vagues ×0,5 ». Le compte du butin est celui des contraintes prises,
    plafonné au nombre de lignes de butin du plan (trois dans le jeu), lu dans le
    plan : quatre prises disent « butin : 3 sur 3 ». Les mots viennent de
    `TextesDesContraintes`.
- **Les cases** (`EmplacementsDuHeros`) sont une case carrée par emplacement du
  butin, de gauche à droite, sous la rangée du combo : la première à la marge de
  la jauge (`margeDeLaJauge`), `ecartSousLaRangee` sous le bas de la rangée,
  chacune de `coteDUneCase` de côté et à `ecartEntreLesCases` de la suivante.
  Elles sont toujours là, comme la rangée du combo. Une case sans objet a la
  couleur `couleurDUneCaseVide` ; une case pleine, celle de la rareté de l'objet
  porté (`couleursDesRaretes`). La mort et la relance les vident, sauf celle de
  l'objet gardé, qui revient pleine.
- **La pause** dit chaque emplacement et ce qu'il porte, une rangée chacun, et
  sa ligne « Répertoire » ouvre une page : une rangée par emplacement, une case
  par objet du butin, à la couleur de sa rareté et son nom dessous quand le
  joueur le connaît, à la couleur de l'inconnu et sans nom sinon, puis le compte
  « 10 sur 15 » (« Le jugement du temps »). Sous les emplacements, une seule
  rangée dit les contraintes : « Contraintes : coups lourds, halte seche », leurs
  noms sans tirets dans l'ordre du fichier de run. Ce sont celles que le joueur a
  prises avant le cercle, puis celles de la run en cours. Sans contrainte, la
  rangée est absente (son objet éteint, le panneau ne lui réserve aucune place) ;
  avec elles, elle se réserve une rangée de phrase et tient sur cette seule
  rangée, même avec les quatre contraintes, aux quatre tailles d'écran. Une pause
  sans run reliée n'a pas cette rangée.

Carte et cases sont des toiles posées par-dessus le jeu, sous la pause et
l'écran de mort ; les couleurs sont froides, jamais celle du danger. La carte
et les cases ne couvrent ni le héros ni le disque de sol autour de lui, ni la
Vie, l'Ultime, la rangée du combo ou le bandeau, aux quatre tailles d'écran ;
les cases sont, pour les repères au bord, un rectangle de l'interface (« La
salle en scène »).

### Les réglages du butin

Ces chiffres vivent dans `coeur/objets/essai.txt`, le fichier d'essai, et un
test garde ce tableau égal au fichier. Le fichier du jeu (« Le fichier du jeu »)
porte les mêmes réglages.

| réglage | clé | valeur |
|---|---|---|
| poids du commun | `poids commun` | 60 |
| poids du rare | `poids rare` | 30 |
| poids du légendaire | `poids legendaire` | 10 |
| plafond des dégâts ajoutés | `plafond degats` | 5 points |
| plafond de la distance de dash ajoutée | `plafond dash` | 1,5 m |
| plafond des crans d'ultime en moins | `plafond ultime` | 3 crans |

**À revoir à la démo** :

- le plancher du premier tirage est lu comme un plancher : un commun tiré
  devient rare, et le légendaire garde ses 10 %. L'autre lecture referait le
  tirage entre rare et légendaire seuls, et donnerait 25 % de légendaires au
  premier tirage ;
- le premier tirage consomme le plancher même quand il ne rend rien. L'autre
  lecture garderait le plancher jusqu'au premier objet sorti ; quand tous les
  rares et les légendaires sont portés, plus rien ne sortirait ;
- reprendre rien sur le seuil (rendre l'objet qu'on vient d'équiper sur un
  emplacement vide) fait sonner la note de l'objet reposé au sol ; l'autre
  lecture ne ferait rien sonner ;
- la place où le héros a laissé rien garde la carte : à portée, elle dit
  « rien », « aucun effet » et ce qu'il porte, pour qu'il sache que le même
  bouton reprend l'ancien. L'autre lecture cacherait la carte tant que rien
  n'est au sol ;
- la relance après une mort remet le combo et l'intensité à zéro et le morceau
  retombe à sa première couche ; la porte franchie, qui garde le combo, ne
  remet pas non plus l'intensité à zéro : elle continue de retomber
  d'elle-même ;
- le nom d'un objet à l'écran est celui du fichier, ses tirets remplacés par
  des espaces et sans accent (« lance a bobine ») ; le panneau des commandes
  gagne la ligne « équiper : B (bouton de droite) | F » ;
- un légendaire renforce un geste du plafond de son effet, et sa carte le dit
  (« +5 dégâts » pour la hache du grand ampli, « +1,5 m de dash » pour le
  harnois des tempêtes, « −3 crans d'ultime » pour l'œil du haut-parleur) ;
  « aucun effet » ne se lit plus que devant un emplacement vide ;
- la carte écrit l'effet en mots courts (« +4 dégâts », « +0,5 m de dash »,
  « −2 crans d'ultime »), seul sur sa ligne, le nom et la rareté sur une autre :
  elle garde ainsi six lignes au plus (sept avec la ligne de prix de l'étal)
  dans ses 300 × 172 pixels, sans couvrir le héros ni le disque autour de lui
  sur l'écran du Steam Deck ;
- la phrase de l'ultime, à la page des règles de la pause, garde la charge du réglage
  (« Pleine (8) »), même quand un objet en retire ; la jauge, elle, compte ce
  qu'il faut ;
- le chiffre d'un coup arrondit toujours à l'entier : un coup de 19,5 s'écrit
  « 20 » ;
- l'effet de dash se fige à la pression : un objet équipé pendant le dash ne
  l'allonge pas ; l'effet de dégâts se lit au coup ;
- un effet ne fait jamais demander moins d'un cran à l'ultime ; avec les
  plafonds livrés (−3 crans sur 8), cela n'arrive pas.

### Les réglages du seuil

Ces chiffres vivent dans `unity/Assets/Larsen/Butin/ReglagesDuButin.asset`, et
un test garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| distance du seuil, devant la porte | `distanceDuSeuil` | 2 m |
| rayon du butin, de centre à centre | `rayonDuButin` | 1,8 m |
| côté de la forme posée au sol | `tailleDeLObjet` | 0,5 m |
| hauteur du centre de la forme | `hauteurDeLObjet` | 0,5 m |
| note du commun | `frequencesDesRaretes[0]` | 440 Hz |
| note du rare | `frequencesDesRaretes[1]` | 587,33 Hz |
| note du légendaire | `frequencesDesRaretes[2]` | 880 Hz |
| rapport du partiel de la note | `rapportDuPartielDeLaNote` | 1,5 × la note |
| durée de la note | `dureeDeLaNote` | 0,35 s |
| volume de la note | `volumeDeLaNote` | 0,5 de la pleine échelle |
| largeur de la carte | `largeurDeLaCarte` | 300 pixels |
| hauteur de la carte | `hauteurDeLaCarte` | 172 pixels |
| marge de la carte, du bord de l'écran | `margeDeLaCarte` | 16 pixels |
| taille du texte de la carte | `tailleDuTexteDeLaCarte` | 16 points |
| côté d'une case | `coteDUneCase` | 22 pixels |
| écart entre deux cases | `ecartEntreLesCases` | 6 pixels |
| écart entre la rangée du combo et les cases | `ecartSousLaRangee` | 8 pixels |
| côté de la case d'un objet gardé, sur l'écran de mort et l'écran de fin | `coteDUneCaseGardee` | 72 unités de la toile |
| largeur de la place d'un objet gardé, celle de son nom | `largeurDUnePlaceGardee` | 320 unités de la toile |
| écart entre deux places d'objets gardés | `ecartEntreLesPlacesGardees` | 40 unités de la toile |
| épaisseur du cadre autour de l'objet choisi | `epaisseurDuCadreDuChoix` | 6 unités de la toile |
| écart entre le bas du cadre et le nom de l'objet gardé | `ecartSousLaCaseGardee` | 10 unités de la toile |
| rangées de texte réservées au nom d'un objet gardé | `rangeesDuNomGarde` | 2 rangées |
| hauteur d'une rangée du nom d'un objet gardé | `hauteurDUneRangeeDuNomGarde` | 30 unités de la toile |
| rangées des emplacements dans la pause | `rangeesDesEmplacements` | 3 rangées |
| côté de la case d'un objet, sur la page du répertoire de la pause | `coteDUneCaseDuRepertoire` | 56 unités de la toile |
| largeur de la place d'un objet sur cette page, celle de son nom | `largeurDUnePlaceDuRepertoire` | 270 unités de la toile |
| écart entre deux places d'une rangée de cette page | `ecartEntreLesPlacesDuRepertoire` | 30 unités de la toile |
| écart entre le bas de la case et le nom, sur cette page | `ecartSousLaCaseDuRepertoire` | 8 unités de la toile |
| écart entre deux rangées d'emplacements de cette page | `ecartEntreLesRangeesDuRepertoire` | 20 unités de la toile |
| rangées de texte réservées au nom d'un objet sur cette page | `rangeesDuNomDuRepertoire` | 1 rangée |

Les couleurs des raretés, de la carte, de la marque « nouveau »
(`couleurDeLaMarqueNouveau`), des cases, du cadre du choix
(`couleurDuCadreDuChoix`) et de la case d'un objet inconnu
(`couleurDUnObjetInconnu`, sombre et froide, ni celle du panneau de la pause ni
celle d'une case vide) sont froides, jamais celle du danger. Les tailles de la
page du répertoire sont en unités de la toile ; sa hauteur de rangée et la
taille de ses textes sont celles de la page des commandes (`hauteurDUneRangeeDeLaPage`,
`tailleDuTexteDeLaPage`, « Les réglages du temps »). Cinq places de 270 avec des
écarts de 30 tiennent dans la page de 1640 moins ses marges de 40.

### Ses preuves

```
dotnet test coeur/Larsen.Coeur.sln --filter Butin
dotnet test coeur/Larsen.Coeur.sln --filter Genre
dotnet test coeur/Larsen.Coeur.sln --filter MesureDesArmes
dotnet test coeur/Larsen.Coeur.sln --filter Tirage
dotnet test coeur/Larsen.Coeur.sln --filter Intensite
dotnet test coeur/Larsen.Coeur.sln --filter Combo
dotnet test coeur/Larsen.Coeur.sln --filter Repertoire
dotnet test coeur/Larsen.Coeur.sln --filter EtatDuJoueur
dotnet test coeur/Larsen.Coeur.sln --filter ProjetSansUnity
dotnet run --project coeur/Larsen.Coeur.Releve -- butin [objets [graine [tirages]]]
dotnet run --project coeur/Larsen.Coeur.Releve -- armes [objets [tempo …]]
```

- `Butin` : la lecture du fichier d'essai et son format (marque d'ordre des
  octets, fins de ligne Windows, commentaires, ordre libre, point décimal sous
  une langue française) ; un cas par refus, avec sa raison et sa ligne ; équiper
  remplace et rend l'ancien ; les anciennes lignes de la musique, et le mot `couches`
  après le « : » d'un objet, sont refusés (« Un fichier refusé ») : « le butin
  ne touche plus la musique », avec sa ligne ; trois objets dont l'effet `degats` fait
  9 n'en donnent que 5 ; le dash et l'ultime bornés de même ; un équipement
  vide donne 0 à chaque effet ; le tableau ci-dessus égal au fichier ; le
  fichier d'essai lu sans aucune ligne `genre` ni mot `genre <nom>` donne les
  mêmes objets, ligne pour ligne, et les mêmes tirages sur les graines 1 à 200.
- `Genre` : un genre se lit avec ses sept données, dans l'ordre qu'on veut, et
  les décimales restent exactes (0,08 + 0,10 + 0,22 vaut 0,40 tout rond) ; un
  objet nomme son genre avant ou après son effet ; le format (marque d'ordre
  des octets, fins de ligne Windows, commentaires, point décimal sous une langue
  française) ; un demi-angle de 180 est accepté ; un fichier sans genre n'en a
  aucun, et aucun emplacement n'en porte ; un genre qu'aucun objet ne nomme reste
  déclaré, sans emplacement ; l'équipement rend le genre porté, ou aucun (rien
  porté, un autre emplacement, une arme sans genre) ; le tableau des genres égal
  au fichier d'essai, un tableau faussé vu, et chaque genre du fichier d'essai
  porté par un objet de départ. Un genre faux est refusé avec sa raison et sa
  ligne, un cas par refus de « Un fichier refusé ».
- `MesureDesArmes` : le rythme de chaque genre du fichier d'essai, à 120 et à
  150, est jugé contre un calcul par essais (n = 1, 2, … jusqu'à ce que n
  demi-temps tiennent la durée), et vaut une croche, un temps, deux temps ; une
  durée pile sur la borne garde son rythme (0,40 s à 150 : deux croches), un
  dix-millième de plus passe à la suivante ; le calcul tient aussi à des tempos
  qui ne divisent pas la minute (7, 97, 128,5) ; la cadence suit `enchaine`.
  Elle échoue, chaque cas dit pourquoi : une masse réglée aussi vite que la
  taille (la paire est nommée, tempo par tempo), un genre qui en domine un autre
  (même sur un seul critère, et pas à données égales), un rythme qui change d'un
  tempo à l'autre (et ne peut pas changer à un seul tempo), une liste de genres
  vide ; des tempos faux (aucun, nul, négatif, donné deux fois) sont refusés.
- `Tirage` : la suite de référence de SplitMix64 ; même graine, même suite,
  de nombres et d'objets ; sur 10 000 tirages par graine, pour cinq graines, la
  part de chaque rareté est à 2 points de son poids ; le premier tirage est au
  moins rare, sur cent graines, et seulement lui ; un tirage qui reprend une
  tentative commencée (le jeu tire chaque objet sur une graine neuve) suit les
  poids bruts dès son premier objet ; aucun objet porté ne sort ;
  les légendaires portés, leur part tombe sur le rare ; rien de libre au
  plancher, le premier tirage ne rend rien ; un relevé vide échoue ; des
  tirages à 40 / 40 / 20 mesurés contre les poids d'essai font échouer la
  mesure, comme un tirage qui ne peut pas sortir une rareté.
- `Intensite` et `Combo` : ce que prouvent « L'intensité et les couches » et
  « Le combo ». Ni l'un ni l'autre ne lit l'équipement : seule l'intensité
  ouvre les couches, et un objet n'en a plus.
- `Repertoire` (rouge d'abord) : sur 200 graines, la première run d'un joueur
  puis la suivante, partie de l'état qu'elle laisse, ne posent sur un seuil que
  des objets du répertoire de leur départ, sans les gardés, et chaque porte
  « objet » promet un emplacement qui en a encore un de libre. L'échantillon doit
  dresser des objets nouveaux à l'étal, prendre des portes « objet » et partir
  avec un objet gardé. Une run qui tire dans tout le butin, jugée contre le
  répertoire, est vue, ainsi qu'une porte qui promet un emplacement hors du
  répertoire. La seconde run pose sur un seuil des objets que la première a
  rencontrés, sinon le test échoue : un cœur qui tirerait toujours dans le départ
  du butin y est vu. Ce qu'une run rencontre ne lui est pas donné. Chaque objet dressé
  à un étal est connu à la run suivante, et le répertoire ne rétrécit jamais ;
  cent runs le rendent complet. Même graine, même répertoire, même gardé, mêmes
  choix : même run. Le tirage dans un répertoire ne rend que ses objets, et les
  raretés sans objet du répertoire n'ont pas de part (60 / 70 et 10 / 70 à deux
  points). Vingt suites de dix runs sont acceptées, et ces règles y sont aussi
  comptées. L'échantillon compte des chutes, des victoires, des rencontres, des
  seuils et des portes qui donnent un objet rencontré à une run d'avant, des
  suites complètes et une qui ne l'est pas. Même graine, même suite. Une suite
  faussée est vue : un répertoire qui perd un objet, un répertoire qui gagne un
  objet qu'aucun étal n'a dressé, un objet d'étal oublié, des rencontres
  oubliées, une première run hors du départ. Une suite sans objet
  donné échoue, comme une suite de zéro run. Le tableau du répertoire est égal au
  fichier d'essai, et un tableau faussé est vu. Le fichier d'essai lu sans genre
  joue les mêmes runs, ligne de récit pour ligne, sur 200 graines, et laisse le
  même répertoire à l'état suivant.
- `EtatDuJoueur` : un état écrit puis relu est le même (le départ, un état grandi,
  un état avec un objet gardé), aussi relu sur une autre lecture du butin ; le
  format (marque d'ordre des octets, fins de ligne Windows, commentaires, ordre
  libre) ; un cas par refus, avec sa ligne ; les refus du constructeur.
- `ProjetSansUnity` : ni Unity, ni horloge du système, ni hasard sans graine
  dans le cœur.
- Le relevé du butin imprime les objets lus, les tirages d'une graine par
  rareté avec la part de son poids et l'écart, et le plafond de trois
  équipements pris dans le fichier. Il rend 0 si les parts suivent les poids, 1 sinon ou si le relevé est
  vide, 2 si le fichier est refusé ou un argument illisible. Sur 20 tirages, la
  graine 1 tombe pile sur 60 / 30 / 10 ; la graine 2 en est loin.
- Le relevé des armes imprime le fichier lu, les tempos mesurés (120 et 150
  par défaut, ceux des salles et du boss ; chacun de ceux qu'on donne après le
  fichier, écrit avec un point), puis une ligne par genre, dans l'ordre du
  fichier : le coup entier, le rythme à chaque tempo, les dégâts, la portée et le
  demi-angle, avec une virgule décimale quelle que soit la langue de la machine.
  Sur le fichier d'essai :

  ```
  estoc : 0,19 s, une croche à 120 et à 150, 6 points, 3 m, 12°
  taille : 0,40 s, un temps à 120 et à 150, 10 points, 1,8 m, 60°
  masse : 0,76 s, deux temps à 120 et à 150, 22 points, 2,2 m, 80°

  trois rythmes différents, aucune arme ne domine
  ```

  Les rythmes et les fautes viennent de `MesureDesArmes` : le relevé ne calcule
  rien. Il rend 0 si la mesure est acceptée ; 1 si deux armes ont le même
  rythme, si une arme en domine une autre, si un rythme change d'un tempo à
  l'autre (chaque faute est dite), ou si le relevé est vide ; 2 si le fichier
  est refusé, si un argument est illisible ou si un tempo est donné deux fois.
  Sur le fichier à genres (`ObjetsAGenres.txt`), il dit l'estoc (une croche) et
  la masse (deux temps), « deux rythmes différents, aucune arme ne domine », et
  rend 0 ; la taille, qui n'y est pas déclarée, est mesurée avec eux par
  `ArmesDuHerosTests`. Sur le fichier du jeu, qui ne déclare aucun genre, le
  relevé est vide et rend 1. Une masse réglée
  aussi vite que la taille, dans une copie du fichier, lui fait dire « deux
  armes au même rythme : taille et masse, un temps à 120 » (et à 150) et rendre
  1.

Dans Unity, les tests EditMode `Larsen.Tests` :

- `ButinSurLeSeuilTests` :
  - le fichier du jeu, accepté par le cœur : 15 objets, dont 9 de départ (un de
    chaque rareté par emplacement) ; cinq objets par emplacement, deux communs,
    deux rares et un légendaire ; un effet léger sur chaque
    commun (+2 points, +0,5 m, −1 cran), un effet net sur chaque rare (+4
    points, +1 m, −2 crans), le plafond de son effet sur chaque légendaire (+5
    points, +1,5 m, −3 crans, un effet chacun) ; chaque effet porté
    par deux communs et deux rares, dont un commun et un rare du départ,
    jamais deux fois dans un emplacement à la même rareté, et chaque objet à
    rencontrer avec un effet que le départ de son emplacement n'a pas ; le
    tableau du fichier du jeu, avec ses colonnes « au départ » et « genre »
    (aucun genre : la colonne dit « aucun » partout), égal au fichier, et un
    effet changé, un objet retiré, un départ changé ou un genre donné à la lance
    à bobine dans le tableau vus fautifs ; la valeur d'un effet montant avec la
    rareté, rouge d'abord : pour chaque effet, un commun sous un rare, sous le
    légendaire, qui porte le plafond ; un rare sous un commun (la lance à bobine
    à 1 point), un légendaire sous son plafond ou sans effet, et un échantillon
    sans légendaire vus fautifs, la faute nommant l'objet ;
    `LeTableauDesGenresEstEgalAuFichierAGenres` : le tableau des deux genres égal
    au fichier à genres, un chiffre faussé dans ce tableau vu fautif, et le
    fichier du jeu sans aucun genre ;
    l'asset du seuil
    entièrement réglé ;
  - sur une salle d'une vague jouée par un vrai héros, horloge posée par le
    test, clavier et manette simulés : aucun objet pendant tout le combat ; à
    l'image du nettoyage, un seul, celui que la run du cœur donne à sa première
    salle pour la graine lue au cercle (la salle est jouée par une run de deux
    salles au même fichier), au moins rare, au sol à 2 m devant la porte, dans la
    salle, repéré au bord de l'écran, sa forme entièrement sous le sol, son sommet
    au seuil ; sortie à sa hauteur après `tempsDApparitionDeLaRecompense` temps ;
    rien de plus aux images suivantes ;
  - `LObjetDuSeuilSortDeLaNeigeEnSonTempsRalentiOuNon`, avec le ralenti de fin de
    salle parti (le temps du jeu inférieur à 1) puis avec le temps du jeu tenu
    par un autre (la fin de salle ne part pas) : à l'image du nettoyage, l'objet
    est posé, au sol, la porte ouverte, la forme visible, repérée, sous le sol ;
    à la moitié de la durée, à mi-chemin de ses deux centres ; au terme, à
    `hauteurDeLObjet`, sa part de sortie à 1 ; aux images suivantes, elle ne bouge
    plus ;
  - hors de portée (le rayon plus 0,1 m), ni B ni F ne font rien, ni note ; en
    deçà (le rayon moins 0,1 m), F équipe ;
  - à portée, B équipe, l'ancien prend la place au sol, une note de la rareté
    sonne, ni l'intensité ni ce que le plan des couches a daté ne changent ; tenu,
    il n'échange qu'une fois ; F échange de nouveau ; aucun geste jugé, ni combo
    ni ultime ; sur un emplacement vide, rien reste au sol et la forme se cache,
    puis la seconde pression reprend l'objet, sans rien dater non plus ;
  - le butin ne touche pas la musique, rouge d'abord : l'intensité montée au-delà
    du deuxième seuil, un légendaire puis un rare équipés en milieu de mesure ne
    changent ni l'intensité, ni les couches voulues, ni ce que le plan a daté ; à
    intensité nulle, un rare équipé puis l'équipement vidé ne font rien entendre
    sur les mesures qui suivent, et le morceau ne veut que sa première couche ;
  - la pression de B qui ferme la pause n'équipe pas, ni tenue ; relâché puis
    repressé, B équipe ;
  - la porte franchie garde l'équipement, la mort puis la relance le vident
    (« La mort et la relance ») ;
  - les mots du butin : le nom sans tirets, la rareté en français, les textes
    d'effet de chaque objet du fichier (« +2 dégâts » pour la masse de ferraille,
    « +0,5 m de dash », « −2 crans d'ultime », « +5 dégâts » pour la hache,
    « +1,5 m de dash » pour le harnois, « −3 crans d'ultime » pour l'œil), sans
    point ni trait d'union, ce
    qu'un objet porte, son effet seul (« +2 dégâts », « aucun effet » pour rien),
    sans le mot « couche », et le nom avec la
    rareté (« lance a bobine · rare ») ; `LEmplacementDitLeGenreDeLArmeAuBout`,
    sur le fichier à genres : l'emplacement avec le genre d'arme au bout
    (« arme · estoc » pour la lance à bobine et le pic à ressort, « arme ·
    masse » pour la masse de ferraille), et seul pour un objet sans genre
    (« arme » pour la hache du grand ampli et la faux à câble, « armure » pour
    le gilet de cuir brut) ;
  - la carte, cachée avant le nettoyage, hors de portée et quand le héros
    s'éloigne, se montre à portée et dit exactement ses cinq lignes devant un
    emplacement vide (l'effet seul de l'objet au sol, « à la place de : rien »,
    « B | F : équiper »), sans le mot « couche » ; après l'équipement sur un
    emplacement vide elle dit « rien », « aucun effet », « à la place de : » le
    nom de l'objet et la ligne de son effet, puis ses lignes à la reprise, et
    l'objet déjà porté se lit dans « à la place de », la ligne qui suit disant
    son effet seul ; cachée sous la pause, et le héros tombé alors
    que l'objet est posé et à portée ; sa toile et celle des cases sans entrée
    ni EventSystem, sous la pause et l'écran de mort, fabriquées une fois ; son
    texte, pour chaque objet du jeu au sol devant chacun du même emplacement,
    devant rien, et pour rien au sol, tient en hauteur et en largeur dans la
    place intérieure, aussi avec la ligne de prix au pire (« rend 90 cuivre »),
    et, pour chaque objet hors du départ, à vendre et marqué « nouveau », en sept
    lignes au plus ; sans prix, les lignes sont celles du seuil, et avec un prix
    la ligne de prix est la deuxième ; la carte et chaque case sont où leur
    fonction les pose (marge du bord, écart sous la rangée, écart entre cases) ;
    la carte d'une arme à genre, jugée sur le fichier à genres, dit
    « emplacement : arme · estoc » avec autant de lignes que celle d'une arme
    sans genre, et rien au sol dit « emplacement :
    arme » ; le texte avec le mot du genre tient, dans la même preuve de tenue ;
  - les cases, vides de la couleur d'une case vide au départ ; après
    l'équipement, la case de l'emplacement a la couleur de la rareté, les autres
    restent vides ; un commun d'un autre emplacement colore sa case de la
    couleur du commun ; après la mort et la relance, toutes vides (sa run d'essai
    n'a pas de ligne `garde`).
- `FichierDuJoueurTests`, sur la scène de la run, chaque test avec son fichier du
  joueur dans un dossier temporaire :
  - rouge d'abord, partie d'un fichier qui ne connaît que la hache du grand ampli,
    la run n'écrit rien avant la halte ; à l'image où l'étal est dressé, le
    fichier vaut l'état du cœur, et relu il connaît la hache et chaque rencontre,
    sans rien garder ;
  - à l'image de la chute, le fichier garde le plus rare des objets portés ; le
    choix changé, il garde le nouveau, tout de suite ; la relance le porte, et le
    fichier le garde toujours ;
  - un second lancement (un équipement, une run et des cases neufs sur le même
    fichier, écrit dans le désordre avec des fins de ligne Windows) retrouve le
    répertoire dans l'ordre du butin et l'objet gardé porté dans sa case, avant
    tout cercle ;
  - un fichier absent, vide, d'une clé inconnue, d'une ligne sans nom ou d'un
    objet nommé deux fois est un départ (neuf objets, rien de gardé ni de porté),
    et le journal le dit (`SAUVEGARDE : …`) ; une ligne qui nomme un objet hors du
    butin est ignorée et nommée au journal ; un gardé de trop reste connu, dit au
    journal ; sans chemin, rien ne se lit ni ne s'écrit, et hors du jeu le chemin
    par défaut n'existe pas.
- `RepertoireEnSceneTests`, sur la scène de la run :
  - rouge d'abord, partie d'un fichier qui ne connaît que la hache, la run arrive
    à sa première halte avec la hache pour seul objet ; chaque place de l'étal
    montre un objet jamais vu, déjà dans le répertoire, dont la carte finit sa
    première ligne par « · nouveau », teint de la couleur de la marque, en sept
    lignes au plus ; acheté, l'objet laisse la hache sur l'étal, que la carte ne
    dit pas nouvelle ;
  - rouge d'abord, le héros tombé après cette halte, la run suivante part sur une
    graine dont l'étal remontre un objet vu à la run d'avant (cherchée par le
    cœur, entrée après entrée dans le cercle) : cet objet ne dit plus « nouveau »,
    et chaque place le dit si et seulement si son objet n'était pas connu au
    départ de la run ;
  - sur cinquante runs du cœur en suite, chacune partie de l'état que la
    précédente laisse, aucun seuil ne pose un objet hors du répertoire du départ
    de sa run, et des seuils posent des objets que seul un étal d'avant a fait
    rencontrer ; un échantillon sans objet posé échoue, et le même contrôle jugé
    contre le seul départ du butin voit ces objets.
- `PlaceDeLaCarteEtDesCasesTests` : à 1280 × 720, 1600 × 900, 1920 × 1080 et
  1280 × 800, avec la caméra et le héros de la première scène, la carte et les
  cases (sur le fichier du jeu) ne couvrent ni le héros ni le disque autour de lui, ni la Vie, l'Ultime,
  la rangée du combo ou le bandeau, ni l'écran qu'elles dépassent, ni l'une
  l'autre ; une carte posée sur l'Ultime, sur le héros, hors de l'écran ou sur
  les cases est vue fautive, et un disque sans point échoue. Aux mêmes quatre
  tailles, le rectangle de la carte est dans l'écran, et le texte de l'arme à
  genre au nom le plus long, devant l'objet de même emplacement au nom le plus
  long, avec le mot du genre au bout de sa ligne d'emplacement, tient dans la
  place intérieure ; ce texte se juge sur le fichier à genres (`ObjetsAGenres.txt`),
  gardé hors du build, et un fichier sans objet à genre échoue.
- `ReperesAuBordTests` : les cases sont dans les rectangles de l'interface quand
  les réglages du butin sont donnés, et pas sans eux, sans emplacement ni sans
  couches ; la salle reliée à son butin du seuil repère un point sous elles.
- `PageDuRepertoireTests` : la page de la ligne « Répertoire » de la pause (« Le
  jugement du temps ») : dix objets connus sur quinze, trois rangées de cinq cases
  à la couleur de la rareté avec leur nom, cinq cases à la couleur de l'inconnu sans
  nom, le compte « 10 sur 15 » qui suit la run à la halte, sa fermeture aux trois
  matériels, sans run ou sans réglages, et sa tenue à l'écran au pire des noms.
- `CouleurDuDangerTests` : les couleurs des réglages du butin, un tableau de
  couleurs lu élément par élément (les couleurs des raretés), une rareté
  de la couleur du danger vue, la couleur de la case d'un objet inconnu lue et
  jamais du danger, et la même case teinte de la couleur du danger vue.
- `EntreesTests` : équiper est au bouton de droite et à F, et à eux seuls ;
  aucune de ses liaisons ne sert aux cinq actions ni à la marche, et une
  liaison posée sur le dash est vue.
- `LegendesDesCommandesTests` : les touches courtes d'équiper (« B | F ») et de la
  carte, tirées des liaisons.
- `ReglesDuHerosTests` : le tableau des réglages du seuil est égal à l'asset.
- `AreneTests` : l'arène porte un seul équipement, lu du fichier du jeu, et un
  seul seuil, reliés au héros, à la salle et à sa porte, au morceau, au combo, à
  la relance, à la pause (dont la run, que sa page « Répertoire » lit), au panneau,
  aux cases et à la carte ; l'objet n'est pas
  posé dans la scène, il se pose au nettoyage ; les gestes du héros lisent cet
  équipement.
- `EffetsDuButinTests` (des objets d'essai ajoutés au texte du fichier du jeu,
  dont ils gardent les emplacements et les plafonds) :
  - chaque coup comparé est un premier coup de la suite : le héros laisse passer
    le délai de la suite, et la fenêtre du coup de dash après un dash ;
  - rouge d'abord, sans objet : le coup vaut 15 (22,5 sur le temps), le dash
    3,6 m, l'ultime demande 8 crans, la spéciale et l'ultime leurs dégâts ; de
    même sans équipement relié ;
  - +3 points : le mannequin encaisse 18 hors du temps, que son chiffre écrit
    « 18 », puis 27 sur le temps ; la spéciale et
    l'ultime ne changent pas ; l'effet ajoute autant hors du temps que sans
    morceau ;
  - +1 m : 4,6 m en 0,14 s, sur l'automate seul et sur le héros en scène ; un
    effet changé pendant le dash ne l'allonge pas ;
  - −2 crans : l'ultime est refusé à 5, part à 6, et la charge ne dépasse pas
    6 ; 6 crans restent 6 l'objet retiré, et l'ultime attend 8 ; 7 crans sans
    objet rendent l'ultime prêt dès que l'objet de −2 est porté, et restent 7 ;
  - la jauge : 8 crans sans objet ; 6 avec −2 crans, que six coups sur le temps
    allument un à un avant « prêt » ; l'objet retiré, 8 crans dont les 6 acquis
    allumés ; « prêt » suit le dernier cran montré, dans la place de la jauge ;
  - les plafonds : le fichier du jeu porte 5, 1,5 et 3 ; trois objets de +9
    points font un coup de 20, +2,5 m un dash de 5,1 m, −5 crans en laissent 5 ;
    le plafond des dégâts relevé à 20 donne 24, que le contrôle voit fautif ;
    sa ligne retirée fait refuser le fichier, et le coup reste 15 ;
  - les légendaires du jeu, sur les objets du fichier, rouge d'abord : la hache
    du grand ampli fait un coup de 20 (15 sans objet), le harnois des tempêtes
    un dash de 5,1 m (3,6 sans objet), l'œil du haut-parleur fait partir l'ultime
    à 5 crans, refusé à 4 ; la hache et le croc de fonte, 7 points bruts, font
    20 et pas 22.
- `ArmesDuHerosTests` (l'arme portée change l'attaque, « Le héros ») ; la règle
  est gelée hors du build, et ces tests, comme ceux qui suivent jusqu'à
  `CouleurDuDangerTests`, prennent leurs armes dans le fichier d'objets à genres,
  `ObjetsAGenres.txt`, que le jeu ne lit pas :
  - rouge d'abord, sur l'automate, aux tempos des salles (120) et du boss
    (150), sur 8 temps : l'estoc pressé à chaque croche porte 16 coups, la
    taille pressée à chaque temps 8, la masse pressée à chaque temps 4, une
    pression sur deux refusée sans rien changer ni rien mettre en attente ; un
    compte vide est une faute ;
  - la mesure des armes du cœur, nourrie de l'attaque de
    `ReglagesDuHeros.asset` (écrite en genre `taille`), des deux genres du
    fichier à genres et des tempos de `ReglagesDuTemps.asset` et de
    `MorceauDuBoss.asset`, trouve une croche, un temps et deux temps aux deux
    tempos, et aucune arme qui domine ; une masse réglée aussi vite que la
    taille fait échouer la mesure, la paire nommée à chaque tempo ;
  - en scène : sans arme, la hache, la faux, le pic, la lance et la masse portent
    leurs dégâts exacts hors du temps, × 1,5 sur le temps ; 26 et 39 pour la
    masse de ferraille, 8 et 12 pour la lance à bobine, le chiffre du coup sur
    le mannequin compris ; masse, peau à clous et croc de fonte font 22 + 5 ; un échange au
    seuil pendant l'élan ne change ni l'élan, ni la portée, ni les dégâts du
    coup parti, et la pression suivante prend l'arme portée ; sans genre, chaque
    chiffre et chaque phase est celui de l'asset ; avec un genre, chaque chiffre
    est celui du fichier ; un estoc au contretemps part entier, sans bonus ni
    charge ; un coup de masse de ferraille sur le temps retire 39 points au
    lourd du catalogue livré.
- `ComboDuHerosTests` (sur le fichier à genres) : à la masse, une masse, un dash et une masse sur trois
  temps de suite partent tous sur le temps et font monter le combo de trois ;
  la masse pressée sur le temps du dash est refusée sans toucher au combo.
- `CinqActionsTests` (les genres lus dans le fichier à genres) : le tableau des
  cinq actions (« Le héros ») joué case par case pour chaque arme (sans arme,
  l'estoc, la masse), la ligne de la masse
  comprise, et le tableau de ce document lu et comparé à l'automate (une masse
  qui enchaînerait dans le tableau, ou sa ligne retirée, sont vues) ; la masse
  reste plantée pendant sa récupération, même le stick tenu, quand l'estoc rend
  la main au mouvement.
- `EffetsDuHerosTests` (armes prises dans le fichier à genres) : au repos rien
  n'est allumé, l'attaque n'allume que sa trace ; pour chaque arme, la trace grandit image par image pendant l'élan, a
  la portée et le demi-angle de l'arme pendant le coup (son maillage aussi),
  regarde où le héros frappe, s'éteint à la récupération, et reste à chaque
  image sous la taille et l'opacité maximales ; d'un coup à l'autre, elle suit
  l'arme portée ; le dash qui coupe le coup l'éteint à l'image même.
- `CouleurDuDangerTests` (armes prises dans le fichier à genres) : la trace de
  chaque arme, pendant le coup, est froide,
  hors de la famille du danger, sous l'opacité maximale, et plus bas que la zone
  du danger de chaque type d'ennemi et du boss.
- `CaptureTests` : le groupe `butin` joue ses cinq scénarios dans l'ordre où ils
  s'enchaînent ; le groupe `repertoire` joue ses quatre scénarios (« a-etal-nouveau »,
  « b-mort-je-garde », « c-depart-case-pleine », « d-pause-repertoire ») dans
  l'ordre où ils s'enchaînent.

La capture `-larsenScenario butin`, regardée à l'œil, cinq photos dans
l'ordre :

- « a-seuil » : la première salle de la run lancée depuis le cercle et nettoyée,
  chaque ennemi tombant d'un coup qui lui retire toute sa vie : les portes
  ouvertes, et un seul objet, celui que la run donne, à 2 m devant le milieu des
  deux portes, dans la salle, de la couleur de sa rareté. Elle
  échoue si un objet est posé pendant le combat, si l'objet manque, est commun,
  n'est pas à sa place, ou si l'objet ou la porte ne se voient pas ;
- « b-carte » : le héros à portée, la carte du coin bas droit dit les cinq
  lignes de l'objet, dont son effet seul, « à la place de : rien » et
  « B | F : équiper » ; elle échoue
  si la carte se montre de loin, se tait à portée, dit autre chose, ou si le
  texte du mannequin passe sous elle ;
- « c-equipe » : l'objet équipé, sans que l'intensité ni le plan des couches
  bougent, puis le combo monté pile sur le temps : la case de l'emplacement a la
  couleur de la rareté, les deux autres restent vides, le compteur dit le combo,
  ni lui ni la carte ne nomment une couche, la carte dit que rien reste au sol.
  Elle échoue si l'équipement change l'intensité ou fait dater un changement de
  couches, ou si le compteur ou la carte nomme une couche ;
- « d-pause » : la pause écrit les trois emplacements et ce que le héros porte,
  et la carte se cache sous elle ;
- « e-effets » : la pause fermée, un objet est porté à l'emplacement du seuil et
  un autre est au sol ; la carte dit l'effet de celui du sol et, sous « à la
  place de », l'effet de celui qu'il remplacerait ; le commun qui
  retire des crans d'ultime est porté, et la jauge de l'ultime ne montre que le
  reste. Elle échoue si la carte dit autre chose, si l'une de ces deux lignes
  manque, ou si la jauge n'a pas la charge que l'objet fait demander ;
- « f-legendaire » : le légendaire de l'emplacement du seuil est au sol, le
  commun du même emplacement est porté ; la carte dit le nom du légendaire, puis
  son effet, le plafond de cet effet (« +5 dégâts » pour la hache du grand
  ampli), et, sous « à la place de », l'effet du commun (« +2 dégâts »). Porté un
  instant, le légendaire fait le coup de 15, le dash de 6 m ou l'ultime à 5 crans
  que son effet dit. Elle échoue si l'une de ces lignes manque ou si le geste
  n'est pas celui-là.

La capture `-larsenScenario repertoire`, regardée à l'œil, quatre photos dans
l'ordre, sur un fichier du joueur neuf (un dossier temporaire que la dernière
photo supprime) : le répertoire est celui du départ, les neuf objets de départ.
La graine de la run est celle de l'entrée dans le cercle sur l'horloge audio
figée ; avant d'entrer, le scénario l'attend hors du cercle, temps après temps
(quatre cents au plus), et joue pour chaque candidate la première série avec une
run du cœur à côté, par les gestes qu'il fera en scène : chaque salle nettoyée,
l'objet du seuil équipé, la porte du cuivre la première fois qu'elle est
proposée, puis celle d'un objet, sinon la première, et l'achat de l'objet nouveau
à la halte. La graine est bonne quand l'étal de la première halte dresse un seul
objet hors du répertoire du départ, que la bourse le paie et que le héros porte
au moins deux objets une fois acheté ; le répertoire compte alors « 10 sur 15 ».
Le scénario échoue, avec le compte des refus, si aucune graine ne convient, et si
l'étal ou ce que le héros porte diffèrent de ce que le cœur a joué :

- « a-etal-nouveau » : le héros, arrivé à la halte, devant l'objet nouveau de
  l'étal : la carte dit « nouveau » au bout de sa première ligne, teint de la
  couleur de la marque, la forme et la carte se voient sans que le héros cache la
  forme, les deux autres places ne sont pas nouvelles, et le répertoire de la run
  compte déjà l'objet. Elle échoue sans objet nouveau, sans la marque, ou si la
  forme ou la carte ne se voient pas ;
- « b-mort-je-garde » : l'objet nouveau acheté, la porte de la halte passée, le
  héros tombe d'un coup donné à la main dans la salle suivante. L'écran de mort
  montre la rangée des objets portés (au moins deux), chacun à la couleur de sa
  rareté avec son nom, le plus rare entouré (à rareté égale, le premier
  emplacement) ; droite, et le suivant est entouré, le fichier du joueur le garde.
  La ligne du répertoire dit « Répertoire : 10 sur 15 ». Le délai de l'écran n'est
  pas passé : le bouton est éteint, et le choix a déjà changé. L'écran est tenu à
  l'arrêt pendant la pose, pour que le délai ne passe pas avec le temps réel de la
  machine ;
- « c-depart-case-pleine » : le délai passé, le geste valide : le héros est
  devant son cercle, la salle attend. Seule la case de l'objet choisi est pleine,
  à la couleur de sa rareté, les deux autres ont celle d'une case vide ; le
  compteur dit « 0 cuivre » ; les cases et la bourse sont à l'écran ; le fichier
  du joueur garde l'objet choisi ;
- « d-pause-repertoire » : la pause ouverte, la ligne « Répertoire » validée : la
  page du répertoire montre dix objets nommés à la couleur de leur rareté, cinq
  cases de la couleur de l'inconnu sans nom, le compte « 10 sur 15 », sans faute de
  mise en page à 1600 × 900 ; la toile de la pause est à l'écran.

### Ce que le propriétaire essaie au seuil

Il nettoie la salle, s'approche de l'objet et équipe un objet rare sur le seuil :
il dit s'il choisit l'objet par son seul effet, sans rien entendre de plus que la
note, et si la carte suffit à choisir (« +4 dégâts », « à la place de : … »). Un
premier objet au moins rare lui fait-il plaisir sans rendre les suivants fades ?
Il rappuie pour reprendre l'ancien, passe la porte, puis se laisse tomber : il
dit si garder l'équipement à la porte et le perdre à la mort se comprend sans
lire.

D'un trait, dans le build figé : il nettoie la salle, équipe l'objet rare du
seuil au vol, passe la porte. À la salle suivante, la carte lui propose un
commun : il dit si +2 points ou +0,5 m de dash déforment le combat, et s'il voit
sans lire que la jauge de l'ultime a perdu un cran avec le talisman commun.
Il équipe ensuite un légendaire : la hache du grand ampli (le coup du mannequin
passe de 10 à 15), le harnois des tempêtes (le dash va 1,5 m plus loin, 6 m au
lieu de 4,5) ou l'œil du haut-parleur (l'ultime part à 5 crans au lieu de 8). Il
dit si un légendaire se sent, au geste et sur la carte, sans faire le travail à
sa place : il garde le rôle du temps, du dash et de la parade, et un commun ou
un rare lui laisse encore une raison d'être pris. La musique se juge à part : il
nettoie les trois premières salles sans viser le temps (« L'intensité et les
couches »).

## La run

Une run est une suite de séries de salles coupées de haltes. Après chaque
salle, des portes promettent la récompense de la salle suivante : un objet pour
un emplacement nommé, ou du cuivre. Le cuivre s'amasse dans une bourse, se
dépense à l'étal d'une halte, et se perd à la mort. Le code vit dans le cœur,
en C# sans Unity (`coeur/Larsen.Coeur/PlanDeRun.cs`, `RunRefusee.cs`, `Run.cs`,
`Bourse.cs`, `Etal.cs`, `RecitDeRun.cs`, `JoueurDeRun.cs`,
`EpreuveDeLaRun.cs`, `EtatDuJoueur.cs`, `SuiteDeRuns.cs`, `Contrainte.cs`) et dans
le relevé (`coeur/Larsen.Coeur.Releve/ReleveDeLaRun.cs`, `ReleveDeLaSuite.cs`), et
tous les chiffres dans un fichier de run. La scène joue
ce que le cœur décide (« La run en scène », `unity/Assets/Larsen/Run/`) : elle
charge les salles, ouvre les portes, pose les objets, montre l'étal et dit la bourse, et ne
décide ni une salle, ni une porte, ni un objet.

### Le fichier de run

Un fichier texte UTF-8 (avec ou sans marque d'ordre des octets, fins de ligne
Windows ou Linux), **une série ou un réglage par ligne**, dans l'ordre qu'on
veut ; seules les séries gardent l'ordre du fichier, celui où elles se jouent.
`#` ouvre un commentaire jusqu'à la fin de la ligne. Les lignes vides sont
ignorées. Les mots s'écrivent en minuscules, sans accent ; les nombres sont des
entiers, sauf les facteurs des contraintes, des décimaux écrits avec un point
(`1.5`, jamais `1,5`), calculés sans erreur d'arrondi : 250 points fois 1,5
font exactement 375.

```
lieu <nom>
serie <salles jouées> : <salle> …
premiere <salle>
gain salle <cuivre>
gain cuivre <cuivre>
prix <rareté> <cuivre>
boss <nom>
garde <n>
contrainte <nom> : <effet> <valeur>
butin <contraintes> : commun <poids> rare <poids> legendaire <poids>
```

| ligne | unité | sens |
|---|---|---|
| `lieu` | un nom, une ligne par lieu | ouvre un lieu : les lignes `serie`, `premiere` et `boss` qui suivent sont à lui, jusqu'au `lieu` suivant |
| `serie` | salles, un entier ≥ 1, au plus le nombre de salles listées ; puis des noms | une série : combien de salles elle joue, tirées sans remise dans sa liste |
| `premiere` | un nom de salle de la première série du lieu, une fois au plus par lieu | la salle qui ouvre toute run du lieu ; sans la ligne, la première salle se tire comme les autres |
| `gain salle` | cuivre, un entier ≥ 0 | le cuivre gagné par salle nettoyée |
| `gain cuivre` | cuivre, un entier ≥ 0 | le cuivre gagné en plus derrière une porte « cuivre » |
| `prix` | cuivre, un entier ≥ 0, une ligne par rareté | le prix à l'étal d'un objet de cette rareté |
| `boss` | un nom, une fois au plus par lieu | le boss que la run affronte après sa dernière série : la dernière série mène à une halte, puis une seule porte, vers lui |
| `garde` | objets, un entier ≥ 0, une ligne au plus | le nombre d'objets que le héros garde, parmi ceux qu'il porte, à la fin d'une run ; sans la ligne, 0 : la mort vide tout |
| `contrainte` | un nom, puis un effet et sa valeur (« Les contraintes ») | une contrainte que le joueur peut prendre : ce qu'elle durcit, et de combien |
| `butin` | un nombre de contraintes prises, puis un poids entier ≥ 0 par rareté, dans l'ordre qu'on veut | les poids des raretés d'une run qui a pris ce nombre de contraintes ; la première ligne dit 1, chacune la suivante, et la dernière fait plafond |

**La halte n'a pas de ligne** : il y en a une entre deux séries. Sans ligne
`boss`, la fin suit la dernière série ; avec elle, une halte de plus suit la
dernière série, puis le boss. Le nom du boss s'écrit comme un nom de salle :
en lettres, chiffres, tirets et tirets bas. Un nom de salle n'apparaît qu'une
fois dans tout le fichier : aucune salle ne revient dans une run. Un nom de lieu
s'écrit de même.

**La première salle.** La ligne `premiere <salle>` nomme la salle qui ouvre
toute run du lieu : l'une de sa première série, où que la ligne soit écrite
dans le lieu. **Sans elle, rien ne change**, graine pour graine. Le fichier de
run du jeu fait ouvrir chaque run par `serie-1-salle-1`, la salle des pillards
(« Les douze salles de la run ») ; les fichiers d'essai du cœur n'en ont pas.

**Les lieux.** Une run se joue dans un lieu. La ligne `lieu <nom>` en ouvre un :
les lignes `serie`, `premiere` et `boss` qui la suivent sont à ce lieu, jusqu'au
`lieu` suivant, et chaque lieu a donc ses séries, sa première salle, ses haltes
et son boss. **Les gains,
les prix, `garde`, les contraintes et les lignes `butin` restent communs à tous
les lieux**, où qu'ils soient écrits dans le fichier. Un lieu joue au moins une
série, et au plus un boss. **Un fichier sans ligne `lieu` se lit comme avant**,
run pour run et graine pour graine : un seul lieu, sans nom. Dans un fichier qui
a des lieux, aucune série, aucune première salle ni aucun boss ne vient avant
le premier.

Le fichier d'essai, `coeur/runs/essai.txt`, sert aux tests et au relevé :
trois séries de quatre salles, chacune tirée dans sa liste de six, puis le boss
`hurleur-de-fonte`, donc trois haltes (deux entre les séries, une avant le boss)
et douze salles, quatre contraintes et trois lignes de butin ; ses chiffres sont
dans « Les chiffres de la run ». Un fichier sans ligne `contrainte` ni `butin`
se lit comme avant, run pour run et graine pour graine.

Le fichier d'essai à lieux, `coeur/runs/essai-lieux.txt`, sert aux tests et au
relevé des lieux : le lieu `fonderie` reprend à l'identique les trois séries et
le boss `hurleur-de-fonte` de `essai.txt` ; le lieu `orgues` a trois séries de
quatre salles tirées dans six, et le boss `sonneur` ; le reste (gains, prix,
`garde`, contraintes, butin) est recopié de `essai.txt`. `essai.txt` ne change
pas.

### Un fichier refusé

Un fichier faux est refusé à la lecture, avec sa raison et sa ligne (-1 quand
aucune ligne n'est en cause). Il n'est jamais corrigé en silence. Sont refusés :

- un fichier introuvable ; un fichier vide (ni série ni réglage) ; un fichier
  sans série ;
- une clé inconnue, majuscule comprise (un fichier de run n'a que des lignes
  `lieu`, `serie`, `premiere`, `gain`, `prix`, `boss`, `garde`, `contrainte` et
  `butin`), ou une ligne sans clé ;
- un lieu sans nom ou avec deux noms, mal écrit, nommé deux fois (le refus donne
  la ligne du premier) ; un lieu sans série (le refus donne la ligne du lieu) ; une
  série, une première salle ou un boss avant le premier lieu d'un fichier qui en
  a (le refus donne la ligne de cette série, de cette première salle ou de ce
  boss) ; deux boss dans un lieu (le refus donne la ligne du premier) ;
- une première salle sans nom ou avec deux noms, mal écrite, déclarée deux fois
  dans un lieu (le refus donne la ligne de la seconde et nomme la première), ou
  qui n'est pas de la première série de son lieu : nommée dans une autre série,
  dans un autre lieu, ou nulle part (le refus donne la ligne de la déclaration et
  liste la première série) ;
- une série vide (aucune salle après « : »), sans « : », qui ne dit pas combien
  de salles elle joue, avec deux nombres, au nombre illisible (des lettres, un
  décimal), qui joue moins d'une salle, ou qui demande plus de salles qu'elle
  n'en liste ;
- une salle mal écrite, nommée deux fois (dans une série ou dans deux, lieux
  confondus : le refus donne la ligne de la première) ;
- une salle que le jeu ne connaît pas, quand il donne la liste de ses salles ;
- dans un fichier sans lieu, un boss donné deux fois (le refus donne la ligne du
  premier) ; un boss sans nom ou
  avec deux noms, mal écrit, ou que le jeu ne connaît pas quand il donne la
  liste de ses boss ;
- un gain ou un prix manquant, donné deux fois, négatif, illisible (des lettres,
  un décimal, une virgule, un signe plus), sans valeur ou avec une valeur de
  trop ; un gain autre que `salle` et `cuivre` ; le prix d'une rareté inconnue ;
- une ligne `garde` donnée deux fois (le refus donne la ligne de la première),
  sans valeur ou avec deux valeurs, négative, illisible (des lettres, un
  décimal, une virgule, un signe plus) ;
- une contrainte sans « : », sans nom ou avec deux noms, mal écrite, déclarée
  deux fois (le refus donne la ligne de la première), sans effet, sans valeur
  ou avec plus d'un effet ; un effet inconnu, majuscule comprise ; une valeur
  illisible (un facteur écrit avec une virgule ou un signe plus, des points
  décimaux ou en lettres) ; une valeur sans effet (un facteur 1, 0 point de
  plus) ou hors de ses bornes ; un effet déjà porté par une autre contrainte (le
  refus nomme les deux, avec la ligne de la première) ;
- une ligne `butin` sans « : », sans nombre ou avec deux, illisible ; des
  lignes de butin qui ne se suivent pas depuis 1 dans l'ordre du fichier (un
  saut, un doublon, un désordre) ; une rareté inconnue, donnée deux fois ou qui
  manque, un poids sans rareté, négatif ou illisible, des poids tous nuls ; une
  ligne qui n'est pas meilleure que la précédente : la part du commun doit y
  baisser strictement, celle du légendaire ne baisse pas (les parts se
  comparent en proportion, sans arrondi) ;
- des lignes `butin` dans un fichier sans contrainte (le refus donne la ligne
  de la première).

La première ligne de butin doit aussi être meilleure que les poids du fichier
d'objets, que la lecture du fichier de run ne connaît pas :
`PlanDeRun.VerifierLeButin` la refuse, avec sa ligne, quand on lui donne le
butin.

### Le déroulé

- **Le lieu.** La run part dans le lieu que l'état du joueur porte (« Le
  répertoire »), le premier du fichier sans choix. Elle tire ses salles dans les
  séries de ce lieu seulement, mène au boss de ce lieu, et le dit en tête de son
  récit (`lieu : <nom>`, seulement quand le lieu a un nom). Le lieu ne change pas
  en cours de run. Une run refuse un lieu que son fichier ne déclare pas. Dans le
  premier lieu, le hasard est celui du même fichier sans lieu : la run est, graine
  pour graine, la même.
- **Les séries se jouent dans l'ordre du fichier.** Les salles de chaque série
  sont tirées sans remise dans sa liste, au départ de la run.
- **La première salle déclarée ouvre la run.** La première série est tirée
  comme sans déclaration, le hasard consommé de même ; puis la salle déclarée
  change de place avec celle qui était en tête, ou la remplace si la série ne
  l'avait pas tirée (une série qui joue moins de salles qu'elle n'en liste). Les
  autres salles de la série restent tirées, et le reste de la run (les séries
  suivantes, les objets, les portes, les étals) est, graine pour graine, celui
  de la run sans déclaration. L'épreuve compte comme une faute une run qui ne
  s'ouvre pas sur la salle déclarée.
- **Une salle nettoyée paie** le gain de la salle, plus le gain du cuivre si sa
  porte promettait du cuivre, et **pose sur le seuil l'objet que sa porte
  promettait**, tiré à cet instant (« Le tirage d'un emplacement »). Sur le
  seuil, le même geste qu'au butin échange l'objet posé avec celui que porte
  son emplacement, et l'objet laissé disparaît quand la porte est passée.
- **La première salle de la run** donne un objet de tout emplacement, au moins
  rare, comme le premier tirage d'une tentative (« Le tirage »). La première
  salle d'une série suivante reçoit ce que promettait la porte de la halte.
- **Après chaque salle sauf la dernière de sa série, deux portes** aux
  récompenses différentes, tirées parmi le cuivre et un objet de chaque
  emplacement du butin (arme, armure, talisman). Elles sont tirées **sans
  poids** : chaque récompense possible a la même chance.
- **La dernière salle d'une série n'a qu'une porte, vers la halte ; la dernière
  de la run, vers la fin, ou vers la halte quand le fichier a une ligne
  `boss`.**
- **La halte** dresse un étal, puis rouvre deux portes vers la première salle
  de la série suivante.
- **Le boss.** Avec la ligne `boss`, la dernière série mène à une halte comme
  les autres (son étal, ses objets réservés), qui n'ouvre qu'une porte, vers le
  boss, sans récompense promise. La porte passée, la run est au boss ; le boss
  vaincu, elle est finie. **Le boss ne paie rien**, ni cuivre ni objet, et
  **n'est pas une salle** : la run garde ses salles. Sans la ligne `boss`, rien
  ne change : la run finit après sa dernière série. Pourquoi cette halte de
  plus : sans elle, le cuivre gagné dans la dernière série ne se dépenserait
  nulle part, alors que ses portes promettent encore « cuivre », et le héros
  arriverait au boss sans soin après la série la plus dure.
- Tout le hasard de la run sort d'un seul générateur à graine du cœur, dans
  l'ordre où elle le demande : les salles, puis les objets, les portes et les
  étals. La même graine, le même répertoire, le même objet gardé et les mêmes
  choix redonnent la même run. Le boss ne
  déplace pas le hasard : pour une même graine, les salles, les portes et les
  étals jusqu'à la dernière salle sont ceux d'une run sans boss, et l'étal de la
  halte d'avant le boss se tire après.

### Une porte ne promet que ce qu'elle peut tenir

- **Un emplacement n'est proposé que s'il a un objet du répertoire ni porté, ni
  réservé, ni gardé**, d'une rareté de poids non nul (« Le répertoire »). Les portes d'une salle sont tirées quand elle
  est nettoyée, l'objet du seuil encore au sol : **il est réservé**. À la halte,
  **les objets de l'étal sont réservés**. Ce que le héros fait ensuite (équiper
  l'objet du seuil, reprendre l'ancien, acheter, reprendre un achat) ne fait que
  libérer des objets : la porte tient toujours. Sans la réserve, un héros qui
  équipe le seul objet de son emplacement sur un emplacement vide rendrait
  vide la porte qui le promettait.
- **Le cuivre est toujours possible.** Quand il ne reste que lui, une seule
  porte, vers le cuivre.
- **L'objet promis se tire parmi les objets du répertoire non portés de
  l'emplacement**, la rareté selon les poids des raretés qui en ont encore un de
  libre. S'il ne se
  tire pas, rien n'est posé et le récit le dit : jamais un autre objet. C'est une
  faute de la run, que l'épreuve compte.

### La bourse

- **+`gain salle` par salle nettoyée, et +`gain cuivre` de plus derrière une
  porte « cuivre »** : 10, et 40 derrière une porte « cuivre », avec le fichier
  d'essai.
- **Elle ne descend jamais sous zéro** : une dépense qu'elle ne couvre pas est
  refusée et ne change rien.
- Elle est gardée de porte en porte et de halte en halte. **La mort la vide, avec
  l'équipement.**

### L'étal

- **L'étal tire dans tout le butin**, répertoire ou non, sans les objets gardés.
  **Un objet dressé est rencontré**, acheté ou non : il est connu dès la run
  suivante, pas dans celle-ci (« Le répertoire »).
- **Un objet par emplacement qui en a encore un de libre**, tiré dans cet
  emplacement (« Le tirage d'un emplacement »), au **prix de sa rareté** : trois
  objets avec le fichier d'essai. Quand le butin s'épuise, l'étal en a moins.
- **Acheter échange comme sur le seuil** : la bourse paie le prix, l'objet
  s'équipe, et l'ancien reste à l'étal (rien si l'emplacement était vide).
- **Sans assez de cuivre, l'achat est refusé** : ni la bourse, ni l'équipement,
  ni l'étal ne changent.
- **Reprendre l'ancien rend le prix payé** : l'ancien revient (ou l'emplacement
  se vide), et l'objet acheté redevient à vendre, au même prix. On peut le
  racheter. Un achat ne se reprend que tant que la halte dure.

### La mort

**Le héros tombé dans une salle ou face au boss vide sa bourse et son
équipement, et la run est close** : elle ne se reprend pas. Il ne tombe qu'en
salle ou au boss : le seuil et la halte n'ont pas de combat.

**L'objet gardé.** À la fin d'une run (la chute en salle ou au boss, le boss
vaincu, la fin sans boss), le héros garde au plus `garde` objets parmi ceux
qu'il porte ; le reste et la bourse se perdent. Sans ligne `garde`,
il n'en garde aucun.

- **Sans choix, c'est le plus rare**, et à rareté égale celui du premier
  emplacement du fichier.
- **Garder un objet qu'on ne porte pas, ou plus de `garde`, est refusé** et ne
  change rien (`Run.Garder`). Un choix vide ne garde rien.
- **La run suivante part en le portant**, sans rien faire entendre, et ses
  effets restent sous leurs plafonds. **Il ne se tire jamais de cette
  run**, ni sur un seuil ni à un étal, même laissé sur un seuil pour un autre
  objet.
- Le récit l'écrit : « porté au départ, gardé de la run d'avant : … » en tête de
  la run qui le porte, « gardé pour la run suivante : … » après la fin de celle
  qui le garde, et seulement quand il y en a un.

### Les contraintes

Une fois le premier boss vaincu, le joueur monte la difficulté en prenant des
contraintes, contre un meilleur butin. Chaque contrainte du fichier de run a un
nom et un seul effet chiffré, parmi quatre :

| effet | valeur | ce qu'il durcit |
|---|---|---|
| `vie-des-ennemis` | un facteur > 1 | la vie des ennemis des salles et de chaque phase du boss, multipliée puis arrondie au point supérieur |
| `degats-recus` | des points entiers ≥ 1 | ajoutés à chaque coup qui retire de la vie au héros ; un coup paré, renvoyé ou traversé ne coûte toujours rien |
| `soin-de-la-halte` | des points entiers ≥ 0 | ce que la halte rend, au lieu de la vie pleine |
| `delai-des-vagues` | un facteur entre 0 et 1, exclus | le délai `apres` de chaque vague sauf la première, multiplié puis arrondi au temps entier supérieur, jamais sous 1 ; `restants` ne change pas |

- **Les arrondis.** Avec 1,5, une phase de 250 points en vaut 375, et un ennemi
  de 7 points en vaut 11 (10,5 monte). Avec 0,5, un délai de 16 temps devient
  8, un délai de 5 devient 3 (2,5 monte), un délai de 1 reste 1. Un délai de 0
  reste 0 : une contrainte ne rallonge jamais une attente.
- **Sans contrainte**, les quatre chiffres ne changent rien : facteur 1, 0
  point, la vie pleine, facteur 1. Ils ne se calculent qu'à un endroit,
  `ChiffresDesContraintes`, et deux contraintes du même effet ne se prennent pas
  ensemble.
- **Le meilleur butin.** Une ligne `butin` par nombre de contraintes prises
  donne les poids des raretés de la run. Sans contrainte, ce sont les poids du
  fichier d'objets ; au-delà de la dernière ligne, rien ne s'ajoute : c'est le
  plafond. Avec le fichier d'essai : 60 / 30 / 10 sans contrainte, 45 / 40 / 15
  à une, 30 / 50 / 20 à deux, 15 / 60 / 25 à trois, et 15 / 60 / 25 encore à
  quatre. Chaque ligne fait baisser la part du commun et ne baisse jamais celle
  du légendaire.
- **Ce qu'aucune contrainte ne touche** : le jugement du temps, sa fenêtre, son
  bonus, l'absence de malus hors du temps, l'annonce d'un coup ennemi, la
  couleur du danger.

**La run sous contrainte** (`Run.cs`). L'état du joueur porte les contraintes
prises pour la prochaine run (« Le répertoire ») ; il faut une victoire pour en
prendre une. La run les prend à son départ, et elles ne changent plus jusqu'à sa
fin. Elle rend ses quatre chiffres (`Run.Chiffres` : sans contrainte, facteur 1,
0 point, la vie pleine, facteur 1) et ses poids (`Run.Poids`, « Les poids de la
run »), que son récit redit avec les victoires du joueur au départ. Une
contrainte que le fichier de run ne déclare pas est refusée au départ de la run,
comme une première ligne de butin qui ne paie pas mieux que le fichier d'objets.
L'épreuve de la run compte comme une faute une contrainte non déclarée ou donnée
deux fois, des poids qui ne sont pas ceux que le fichier donne pour le nombre de
contraintes, et une run sous contrainte qui ne dit pas ses poids.

**Dans une suite de runs**, le joueur simulé prend une contrainte de plus après
chaque boss vaincu, la suivante dans l'ordre du fichier, tant qu'il en reste, et
n'en rend jamais. L'épreuve de la suite compte en plus : une première run qui part
avec une victoire ou une contrainte, une contrainte portée avant la première
victoire, une contrainte perdue d'une run à la suivante, des victoires qui ne
montent pas d'une seule par boss vaincu.

**À revoir à la démo** :

- le joueur simulé prend les contraintes dans l'ordre du fichier, une par
  victoire : c'est un choix de la simulation, le joueur choisira les siennes ;
- un délai `apres 0` reste 0 sous `delai-des-vagues` : une contrainte ne
  rallonge jamais une attente ;
- les facteurs s'écrivent avec un point (`1.5`), comme une valeur décimale du
  fichier d'objets ;
- la première ligne de butin est jugée contre le fichier d'objets au départ de
  la run (et par le relevé), pas à la lecture du fichier de run, qui ne le
  connaît pas.

### Les lieux

**Le plan dit ses lieux**, dans l'ordre du fichier : pour chacun, son nom, ses
séries, son boss, ses salles jouées et ses haltes. Un fichier sans ligne `lieu`
en a un seul, sans nom. Le fichier de run du jeu ne nomme que la fonderie ; la
règle des lieux est jouée sur le fichier complet, à deux lieux, gardé hors du
build (« Le fichier de run du jeu »).

- **Le boss d'un lieu vaincu compte une victoire**, quel que soit le lieu.
- **Les contraintes prises valent dans tous les lieux** : le choix du lieu ne les
  change pas, ni le butin qu'elles paient.
- **Choisir un lieu ne demande aucune victoire** : l'état du joueur porte le lieu
  de la prochaine run (« Le répertoire »), et la run laisse ce choix tel quel, à
  la mort comme à la victoire.
- **L'épreuve de la run juge une run contre son lieu**, et compte en plus comme
  fautes : une salle ou un boss d'un autre lieu ; une run d'un fichier à lieux qui
  ne dit pas le sien ; un lieu que le fichier ne déclare pas (ces deux récits sont
  jugés contre le premier lieu).
- **Une suite où un lieu déclaré n'a porté aucune run ne prouve rien** et échoue :
  c'est une faute de l'épreuve de la suite (« Le relevé »).

**À revoir à la démo** :

- les deux lieux sont ouverts d'emblée : aucune victoire n'est demandée pour le
  second ;
- une victoire vaut pour tous les lieux : le boss de la fonderie ou celui des
  orgues compte de même, et les contraintes prises valent dans les deux ;
- les noms `fonderie`, `orgues` et `sonneur` sont ceux du fichier d'essai, à
  revoir avec les lieux du jeu ;
- le joueur simulé change de lieu à chaque run, à tour de rôle dans l'ordre du
  fichier : c'est un choix de la simulation, le joueur choisira le sien.

### Le relevé

```
dotnet run --project coeur/Larsen.Coeur.Releve -- run [run [objets [graine [lieu]]]]
```

Par défaut `runs/essai.txt`, `objets/essai.txt` du dossier `coeur/`, la
graine 1 et le premier lieu du fichier. Le lieu est un nom que le fichier de run
déclare : un autre nom (ou n'importe lequel, pour un fichier sans lieu) est refusé,
avec les lieux que le fichier déclare. Pour un fichier à lieux, l'en-tête dit
`lieu : <nom>` et donne les séries, les haltes et le boss de ce lieu. Il fait jouer la run par **un joueur simulé** du cœur (`JoueurDeRun`),
sur la graine de la run, ses bits inversés pour que ses choix ne suivent pas le
hasard de la run : il équipe ce que chaque salle donne (et une fois sur quatre
reprend l'ancien), prend une porte au hasard, tente à chaque halte d'acheter
chaque objet une fois sur deux et reprend un achat une fois sur quatre ; il ne
meurt jamais, et il bat toujours le boss. Le relevé imprime le plan, avec dans
l'en-tête le boss du plan (ou « aucun »), puis le récit tel que le cœur
l'écrit : les salles dans l'ordre, série par série, la promesse et ce qui a été
donné, le cuivre gagné et la bourse après chaque salle, les portes proposées et
celle qui a été prise, et à chaque halte l'étal avec ses prix, les achats et les
reprises. Avec un boss, il imprime aussi la halte d'avant le boss, avec son
étal, ses prix et sa seule porte, puis « boss : <nom> » et l'issue (« boss :
vaincu » et la fin). Il finit par les fautes de l'épreuve, qui compte en plus
une porte « boss » ailleurs qu'à la dernière halte, une récompense promise
derrière elle, une run à boss finie sans l'avoir passé, un boss qui paie. Deux
lancers de la même graine impriment la même run.

| code | sens |
|---|---|
| 0 | la run est jouée et l'épreuve ne relève aucune faute |
| 1 | l'épreuve relève au moins une faute, listée |
| 2 | un fichier (run ou objets) est refusé, un argument est illisible ou de trop, le lieu n'est pas déclaré par le fichier de run |

```
dotnet run --project coeur/Larsen.Coeur.Releve -- suite [run [objets [graine]]]
```

Le relevé d'une suite joue dix runs de suite (`SuiteDeRuns`). La première part de
l'état de départ du butin, et chacune passe à la suivante l'état qu'elle laisse :
son répertoire grandi de ses rencontres, et l'objet gardé sans choix. Chaque run
se joue sur une graine tirée de la graine de la suite (par défaut 1), par le
joueur simulé, qui tombe ici une fois sur huit dans chaque salle et face au boss.
Ses chutes sortent d'un second générateur, consommé seulement quand il tombe :
jusqu'à sa chute, il fait les choix d'un joueur qui ne tombe pas.

Quand le fichier de run a des lieux, le joueur simulé change de lieu à chaque
run, à tour de rôle dans l'ordre du fichier : la première run part sans lieu
choisi, donc dans le premier lieu, la deuxième dans le deuxième, et ainsi de
suite. Chaque run dit son lieu en tête de son récit.

Pour chaque run, le relevé imprime sa graine, « répertoire : x sur y » et ce que le
héros porte au départ, « victoires : n ; contraintes : … ; poids : a / b / c »
(ses victoires au départ, les contraintes qu'elle a prises, « aucune » sans
contrainte, et les poids de ses raretés), le récit tel que le cœur l'écrit
(« (nouveau) » à l'étal), les objets rencontrés, la fin et l'objet gardé. Le
joueur simulé prend une contrainte de plus après chaque boss vaincu (« Les
contraintes ») : les runs d'avant la première victoire n'en portent aucune. Il
finit par les objets connus à la fin, « répertoire complet à la run : k » (la
première run qui finit en connaissant tout le butin, -1 si aucune), « victoires à
la fin : n », « runs sous contrainte : k sur 10 » et, pour un fichier à lieux, « runs par lieu :
fonderie 5, orgues 5 », puis les fautes. L'épreuve de la suite
compte celles de chaque run, et en plus : une première run qui ne part pas du
départ du butin, un répertoire qui perd un objet ou en gagne un qu'aucun étal de
la run d'avant n'a dressé, un objet dressé à un étal inconnu à la run suivante,
une run qui ne part pas avec ce que la précédente a
gardé, une suite où aucun objet n'a été donné ; et pour les contraintes : une
première run qui part avec une victoire ou une contrainte, une contrainte portée
avant la première victoire, une contrainte perdue d'une run à la suivante, une
run dont les poids ne sont pas ceux de ses contraintes, des victoires qui ne
montent pas d'une seule par boss vaincu. Quand le fichier de run déclare des
contraintes, une suite où aucune run n'en a porté ne prouve rien et échoue : c'est
le cas de la graine 3, dont le joueur simulé ne bat aucun boss avant la dixième
run. De même, une suite où un lieu déclaré n'a porté aucune run échoue. Pour un
fichier sans lieu, les sorties ne changent pas. Deux lancers de la même graine impriment la même suite.

| code | sens |
|---|---|
| 0 | la suite est jouée et l'épreuve ne relève aucune faute |
| 1 | l'épreuve relève au moins une faute, listée, aucune run n'a été jouée, aucune run n'a porté de contrainte alors que le fichier en déclare, ou un lieu déclaré n'a porté aucune run |
| 2 | un fichier (run ou objets) est refusé, un argument est illisible ou de trop |

```
dotnet run --project coeur/Larsen.Coeur.Releve -- contraintes [run [objets [salle [boss [graine]]]]]
```

Le relevé des contraintes lit un fichier de run, un fichier d'objets, une salle
et un boss (par défaut `runs/essai.txt`, `objets/essai.txt`, `salles/essai.txt`,
`boss/essai.txt` du dossier `coeur/`, et la graine 1). Il imprime une ligne par
contrainte, ce qu'elle change, calculé par le cœur. Avec les fichiers d'essai :

```
ennemis-endurcis : vie des ennemis ×1,5 ; boss 1100 → 1650 points
coups-lourds : +1 point par coup reçu
halte-seche : la halte rend 2 points
vagues-pressees : délais ×0,5 ; salle d'essai, départs au plus tard 4, 20, 36 → 4, 12, 20
```

Puis le butin, de 0 contrainte au nombre de contraintes déclarées : les poids
d'une vraie run partie avec ce nombre de contraintes, « (plafond) » au-delà de la
dernière ligne de butin, et la part de chaque rareté mesurée sur 10 000 tirages
faits avec ces poids (« Le tirage », sa mesure et sa tolérance de 2 points). Avec
les fichiers d'essai : 60 / 30 / 10, 45 / 40 / 15, 30 / 50 / 20, 15 / 60 / 25 et
15 / 60 / 25 (plafond). Il échoue quand une contrainte ne change rien (la vie du
boss, un coup reçu, le soin de la halte, un départ de la salle), quand la part des
rares et légendaires ne monte pas strictement de 0 contrainte au plafond, quand
elle bouge au-delà (jusqu'à une contrainte de plus que celles du fichier), quand
une part mesurée s'écarte de plus de la tolérance, ou quand le fichier n'a aucune
contrainte : un relevé vide ne prouve rien. Une première ligne de butin qui ne
paie pas mieux que le fichier d'objets refuse le fichier de run.

| code | sens |
|---|---|
| 0 | chaque contrainte change quelque chose, le butin monte jusqu'au plafond puis ne bouge plus, chaque part mesurée tient |
| 1 | une de ces mesures échoue (dite), ou le fichier de run ne déclare aucune contrainte |
| 2 | un fichier (run, objets, salle ou boss) est refusé, avec sa raison et sa ligne ; un argument est illisible ou de trop |

### La run en scène

`ControleDeLaRun` (`unity/Assets/Larsen/Run/`) tient le `Run` du cœur et fait jouer
ses salles par la salle de l'arène (« Les salles », « La salle en scène »), sur
place, sans chargement.

- **Le plan.** Le fichier de run du jeu est lu une fois par le cœur, avec la
  liste des fichiers de salle que la scène lui donne, chacun nommé comme la salle
  que le fichier de run nomme. Un fichier refusé (sans série, une salle qu'aucun
  fichier ne porte, deux fichiers du même nom) est dit au journal (`RUN : …`, avec
  sa raison et sa ligne) : la run ne part jamais, la salle ne s'ouvre pas, et le
  bandeau ne promet rien. **Un lieu qui nomme un boss n'est accepté que si la
  scène relie un boss qui se joue, nommé comme son fichier de boss** (« Le boss en
  scène ») ; sinon le fichier est refusé de même (`RUN : …`, en nommant le lieu et
  son boss), pour que la run ne mène jamais à une porte que la scène ne sait pas
  jouer.
- **Le lieu.** `ControleDeLaRun.lieux` donne à chaque lieu du fichier sa place dans
  la scène : son nom, son morceau en sections (aucun : le morceau des salles) et
  son ambiance. Un fichier à lieux dont un lieu n'a pas de place, ou pas
  d'ambiance, ou dont deux places portent le même nom, est refusé (`RUN : …`),
  comme une salle qu'aucun fichier ne porte, qui reste refusée lieux confondus.
  La run part dans le lieu que l'état du joueur porte, le premier sans choix, et
  le cœur ne tire que les salles de ce lieu. Partie à la fonderie, elle est, graine
  pour graine, la run d'avant les lieux. Le bandeau dit « Salle n sur 12 » sur le
  lieu choisi. La relance garde le lieu : la run suivante part dans le même, et
  le cercle « boss » se revoit, vers le boss de ce lieu. Le fichier du jeu n'a
  qu'un lieu, la fonderie : la run du build part toujours à la fonderie, et la
  borne ne se dresse jamais. Le choix du lieu, sa borne, son morceau et sa
  lumière, et le changement de fichier de run hors d'une run
  (`ControleDeLaRun.UtiliserLeFichierDeRun`), sont dans « Les lieux en scène ».
- **Le départ.** La première salle attend dans son cercle, comme une salle seule.
  À l'image où le héros y entre, la run part : **sa graine est le nombre
  d'échantillons joués à cet instant sur l'horloge audio**, par tous les
  morceaux depuis son départ. Ce compte ne revient jamais en arrière, même quand
  le morceau du lieu repart après celui du boss : la run suivante part
  toujours sur une graine neuve. La salle charge la
  première salle que le cœur a tirée pour cette graine et s'ouvre sur le temps
  suivant. La run part de l'état du joueur (« Le fichier du joueur ») : ce que
  le héros porte est l'équipement de la run, qui ne porte que l'objet gardé, ou
  rien.
- **Le nettoyage.** À l'image où la salle est nettoyée, la run paie la bourse (le
  gain de la salle, plus celui du cuivre si sa porte promettait du cuivre), tire
  l'objet promis et le pose sur le seuil (« Le seuil »), tire les portes
  suivantes et les ouvre : deux, une seule vers la halte après la dernière salle
  d'une série, la douzième comprise (pour un lieu sans boss, une seule vers la fin
  après elle), une seule vers le cuivre quand il ne reste que lui.
- **La porte franchie lance le passage** (`PassageDUnePorte`). À l'image où le
  héros la franchit, les portes ne se repèrent plus au bord de l'écran et les
  mots des portes se taisent. Un voile couvre alors le jeu, sous l'interface, en
  `tempsDeFermeture` (0,5 temps). **La salle change au plus noir**, à l'image où la
  fermeture est atteinte, le voile entier : la run passe par cette porte, l'objet
  laissé sur le seuil disparaît, le héros est posé à sa place de départ, et la salle
  suivante se charge et s'ouvre, sans cercle, sur le temps qui suit cette image.
  Puis le voile se lève en `tempsDOuverture` (0,5 temps). Ces temps se comptent en
  temps de combat, sur l'horloge audio, sur tous les morceaux joués : **la pause
  les fige**, et le héros tombé aussi. **Aucune entrée n'est coupée** pendant le
  passage : le héros court, frappe et dashe. **Le héros garde tout** : sa vie, la
  charge de son ultime, son combo, ce qu'il porte et sa bourse. Le tirage ne
  change pas : graine pour graine, la run prend les mêmes salles, les mêmes portes
  et les mêmes objets. La relance oublie le passage en cours et lève le voile à
  l'image même. Le voile (`VoileDuPassage`) est une toile que la run ajoute en
  jeu, comme les repères au bord : il ne reçoit aucune entrée, et sa couleur
  (`couleurDuVoile`) n'est jamais de la famille du danger. La halte et la porte du
  boss passent par le même voile ; seule la porte de la fin, pour un lieu sans boss,
  finit la run à l'image même, sans voile. Une porte de la halte franchie pendant
  que le voile de l'entrée se lève relance le passage depuis l'opacité où il en
  est : le voile se referme sans sauter, et la salle change à son plus noir.
- **La halte** est une salle sans ennemi aux portes ouvertes, où la run entre et
  d'où elle sort au plus noir du passage : la salle remise à
  son départ, sans cercle, le héros à sa place de départ, et deux portes vers la
  première salle de la série suivante. **La troisième halte**, après la dernière
  série, est une halte comme les autres (la vie pleine, le combo qui ne fond pas,
  l'étal) et n'a qu'une porte, vers le boss. **Le héros y entre la vie pleine** : c'est
  le seul soin du jeu (« La vie ») ; sous « halte sèche », la halte ne lui rend
  que 2 points (`run.Chiffres.SoinDeLaHalte`), sans dépasser sa vie de départ.
  **Le combo n'y fond pas** : ses temps ne
  comptent pas dans l'érosion, comme sous la pause, et l'érosion reprend à la
  porte (« Le combo »). **L'intensité, elle, y retombe d'elle-même** : le
  morceau y revient vers sa première couche (« L'intensité et les couches »).
  Aucune vague n'y entre. Le morceau continue, et la halte n'est pas une pause :
  ses temps comptent dans la durée de la run. Le cœur y dresse son étal (ses objets sont réservés, et les portes ne
  promettent jamais leur emplacement), et le marchand le montre (« L'étal en
  scène »).
- **L'étal en scène** (`MarchandDeLaHalte`). À l'image où la run entre dans la
  halte, une place par objet de l'étal, dans l'ordre des emplacements, de gauche
  à droite : en rang, `distanceDeLEtal` devant la place de départ du héros, du
  côté des portes, à `ecartEntreLesObjetsDeLEtal` l'une de l'autre, sur un
  plateau froid posé au sol (`couleurDuPlateau`). Chaque objet est montré comme
  sur le seuil : son modèle du Studio sur son socle teint de sa rareté, ou la
  forme simple teinte de sa rareté s'il n'a pas de modèle. Une place achetée
  montre l'ancien objet que le héros y a laissé, avec son modèle s'il en a un,
  et rien s'il ne portait rien. La porte passée
  (ou la relance), l'étal se retire.
  - **La veilleuse de feu tient l'étal** (`VeilleuseDeLaHalte`). Avec l'étal, le
    marchand pose un feu funéraire, la clé `decor:feu-funeraire` du décor des
    salles (le modèle du Studio, ou sa forme simple, dans la boîte de son
    gabarit, sans ombre portée), à
    `reculDuFeu` derrière le milieu de l'étal, du côté des portes ; et la
    veilleuse, debout à `ecartDeLaVeilleuse` du feu, à gauche pour qui regarde
    les portes (la borne des lieux est à droite). Ni l'un ni l'autre n'a de
    collision ; ils se retirent avec l'étal. Les feux de la halte et le sien
    tiennent dans les lumières qu'un objet reçoit.
  - **Sa lumière** a la portée, la couleur et la hauteur d'un feu du décor,
    mais son intensité à elle, `intensiteDuFeuDeLaVeilleuse` : posé sur le sol
    jouable, au contraire des feux du décor, il éclaire juste assez pour un
    halo chaud, et la zone du danger tranche encore sous lui, au sommet du
    battement (« La lisibilité du danger »). Il ne bat pas avec la musique.
  - Posée, **elle regarde son feu**. Quand le héros est à moins de
    `distanceDuRegard` d'elle, à plat, **elle se tourne vers lui**, sinon vers
    son feu, d'au plus `vitesseDuRegard` degrés par seconde : à portée de
    n'importe quelle place de l'étal, elle lui fait face en moins d'une
    seconde. Elle joue son repos en boucle. Son regard et son repos avancent sur
    l'horloge audio, et ne bougent pas combat suspendu.
  - Elle ne parle pas, ne vend rien de plus, et ne change ni un prix ni un
    tirage. Ses couleurs sont chaudes, jamais de la famille du danger. Son
    corps est celui que nomme `ReglagesDesModeles.veilleuse` (« Les modèles ») ;
    sans corps sans faute, la halte le dit en erreur au journal, sans
    veilleuse, et l'étal reste jouable.
  - **La place la plus proche du héros**, à plat, à `rayonDuButin` au plus, est
    à portée. **Le bouton d'équipement** y achète l'objet à vendre, au prix de
    sa rareté lu dans le fichier de run, ou reprend l'achat qui y a été fait et
    rend le prix payé, tant que le héros n'a pas franchi une porte : dès l'image
    où le passage part, le bouton ne fait plus rien. Le cœur décide
    (`Run.Acheter`, `Run.Reprendre`), et le récit de la halte garde chaque
    achat et chaque reprise.
  - **Sans assez de cuivre, le bouton ne fait rien et ne coûte rien** : ni
    note, ni bourse, ni équipement, ni étal.
  - Un achat ou une reprise fait sonner tout de suite la note de la rareté,
    comme au seuil (celle de l'objet équipé, ou de celui revenu sur l'étal
    quand le héros reprend rien). Rien d'autre ne s'entend : un achat, refusé
    ou repris, ne change ni l'intensité ni les couches (« L'intensité et les
    couches »).
  - Le bouton n'est pas un geste : ni combo, ni ultime. Hors de portée, entrées
    coupées (la pause), combat suspendu ou héros tombé, il ne fait rien.
  - **Un objet jamais vu est « nouveau »** (`ControleDeLaRun.EstNouveau`) : à
    l'image où la run entre dans la halte, les objets de l'étal que la run du
    cœur ajoute à ses rencontres le sont, et le fichier du joueur enregistre le
    répertoire grandi (« Le répertoire en scène »).
- **La porte du boss** (la seule porte de la troisième halte) fait passer la run
  au boss, au plus noir de son passage. Le héros est posé à sa place de départ et
  **garde tout** : sa vie, la
  charge de son ultime, la valeur de son combo et celle de l'intensité, ce qu'il
  porte et sa bourse. La
  salle est remise : ses portes se ferment et ne sont plus repérées au bord de
  l'écran, son cercle de départ est retiré, et l'étal se retire. **Le boss du lieu
  de la run** est engagé comme par son cercle (`ControleDuBoss.Engager`) : le
  premier boss à la fonderie, le sonneur aux Orgues (que le fichier de run complet
  seul nomme). Le morceau change pour le sien,
  qui suit l'intensité du combat ; le voile reste au plus noir pendant le délai
  du départ de ce morceau, où rien ne joue, puis se lève sur ses temps. Le combat
  est celui du
  cercle « boss » (« Le boss en scène »), ses phases endurcies du facteur de vie de
  la run sous « ennemis endurcis ». Si le boss ne s'engage pas, la scène le dit au
  journal (`RUN : …`).
- **Le cercle « boss »** de l'arène reste, pour affronter sans la run le boss du
  lieu choisi, tant que la run n'est pas partie, **si ce lieu a un boss**
  (`ControleDuBoss.CercleOuvert`) : le premier boss à la fonderie, le sonneur aux
  Orgues.
- **La mort** clôt la run (« La mort et la relance »), au boss aussi
  (`Run.Mourir`) : la suivante repart du cercle de la première salle, la bourse
  vide et les cases aussi, sauf celle de l'objet gardé, sur une graine neuve.
  Elle n'ajoute aucune victoire, et les contraintes prises restent pour la
  suivante.
- **Les contraintes de la run.** La run part sous les contraintes que l'état du
  joueur porte (« Les contraintes ») et les garde jusqu'à sa fin. Ses quatre
  chiffres (`Run.Chiffres`) sont donnés à la salle et au héros à son départ, et
  retirés à sa clôture (la relance) comme quand le départ échoue : la salle
  presse ses vagues et endurcit ses ennemis (« La salle en scène »), le héros
  perd un point de plus par coup (« La vie »), la halte rend ce que la contrainte
  dit, et la porte du boss l'engage endurci (« Le boss en scène »). Le boss
  engagé par son cercle et le mannequin ne les ont jamais ;
  `ControleDeLaRun.Contraintes` les dit, dans l'ordre du fichier de run, et, hors
  d'une run, celles que l'état porte pour la suivante. Une fois le boss vaincu au
  bout d'une run, et tant que la run n'est pas partie
  (`PeutChoisirDesContraintes`), `Basculer` prend une contrainte du fichier de run
  ou la laisse : l'état garde ses contraintes dans l'ordre du fichier, et
  s'enregistre tout de suite. Sans victoire, pendant une run, ou pour un nom que
  le fichier ne déclare pas, rien ne change.
- **La fin d'une run** (le héros tombé, ou la run finie) est notée à l'image où
  elle arrive (`ControleDeLaRun.NoterLaFin`) : `ObjetsDeLaFin` sont les objets
  que le héros porte, dans l'ordre des emplacements (aucun quand le fichier de
  run ne laisse rien garder, ou sans run), le plus rare est choisi, à rareté
  égale celui du premier emplacement, et `ChangerLeChoix` fait le tour de la
  rangée ; chaque choix s'enregistre. La relance (`Abandonner`) le fait garder par
  le cœur (`Run.Garder`), et l'état qui en sort est celui de la run suivante.
- **La fin.** La run est finie à la chute du boss que la run a engagé
  (`Run.VaincreLeBoss`), le premier boss comme le sonneur ; pour un lieu sans boss,
  après la dernière porte : l'écran « Run finie » sans « Boss vaincu », et aucune
  victoire. Le boss vaincu ne donne rien de plus que l'écran de fin et **une
  victoire**, que l'état du joueur compte à l'image de sa chute : la fin y est
  notée, et le fichier du joueur l'enregistre avant la relance. Celui d'un boss
  engagé par son cercle ne finit aucune run et ne compte aucune victoire. À la fin, l'écran de fin
  s'ouvre (« L'écran de fin »), les portes ne se repèrent plus au bord de
  l'écran, le bandeau, le panneau des commandes et les mots des portes se
  taisent.
- **La durée** de la run se lit sur l'horloge audio : les échantillons joués de
  son départ à sa fin, sans ceux passés combat suspendu (la pause ouverte). Elle
  compte les passages des portes, la troisième halte et le combat du boss, jusqu'à sa chute, et ne court
  plus après la fin. Elle se compte sur tous les morceaux joués
  (`EchantillonsDeTousLesMorceaux`) : au changement de morceau (« Le morceau du
  boss »), elle ne perd ni ne gagne rien, et le délai du départ du morceau du
  boss, où rien ne joue, n'y entre pas.

### Le fichier de run du jeu

`unity/Assets/Larsen/Run/RunDuJeu.txt`, que le build embarque, au format du
fichier d'essai à lieux, dont il reprend les chiffres : **un seul lieu, la
fonderie**, de trois séries de quatre salles, 10 cuivre par salle nettoyée, 30
de plus derrière une porte « cuivre », et les prix 20, 45 et 90. Le héros garde
un objet de ceux qu'il porte à la fin d'une run (`garde 1`). Chaque série nomme
les quatre salles livrées de sa série (« Les douze salles de la run ») et les
joue toutes, dans l'ordre que le cœur tire pour la graine.

- **`lieu fonderie`** a les trois séries de `Salles/Run/`, la ligne
  `premiere serie-1-salle-1` et la ligne `boss BossDuJeu`. Toute run s'ouvre
  sur la salle des pillards, et les trois autres salles de la première série se
  tirent après elle. Le boss est nommé par son fichier
  (`unity/Assets/Larsen/Boss/BossDuJeu.txt`), comme une salle, et la run le joue
  après sa troisième halte. Trois haltes.
- **Le fichier complet**, à deux lieux, est gardé hors du build, sous
  `unity/Assets/Larsen/Run/RunDesDeuxLieux.txt` : aucune scène ne le référence, et
  il est égal à `coeur/runs/essai-lieux.txt`, à la ligne `premiere` près. Il a la fonderie, comme ci-dessus,
  puis **`lieu orgues`**, trois séries de quatre, `orgues-1-1` à `orgues-3-4`, les
  douze salles de `Salles/Orgues/`, et la ligne **`boss BossDesOrgues`** : le
  sonneur, nommé par son fichier (`unity/Assets/Larsen/Boss/BossDesOrgues.txt`).
  Comme à la fonderie, une halte de plus suit la dernière série, avec une seule
  porte, vers lui ; il ne paie rien. Trois haltes. Les gains, les prix, `garde 1`,
  les contraintes et les lignes de butin y sont communs aux deux lieux. Les tests
  des lieux, de la borne et du sonneur se jouent sur lui.

Avec un seul lieu, la borne des lieux ne se dresse jamais dans le build (« Les
lieux en scène »). La run de la fonderie est, graine pour graine, celle d'avant :
les mêmes objets sur les seuils, les mêmes étals, les mêmes portes, les mêmes
salles en séries 2 et 3 et le même boss ; seule la place des salles de la
première série change, `serie-1-salle-1` en tête.

Un test garde le fichier du jeu accepté avec les douze salles de la fonderie et le
premier boss de la scène, et le compare à la fonderie du fichier complet : mêmes
séries, mêmes salles dans le même ordre, même première salle (`serie-1-salle-1`),
même boss, trois haltes, et mêmes
chiffres (gains, prix, `garde`, contraintes et poids du butin). Un autre garde le
fichier complet accepté avec les vingt-quatre fichiers de salle et les deux boss
de la scène, et le compare à `coeur/runs/essai-lieux.txt` : les deux mêmes
lieux, dans le même ordre, chaque série jouant autant de salles que celle de
l'essai ; chaque lieu a son boss et trois haltes, comme le lieu d'essai ; le reste,
gains, prix, `garde`, contraintes et poids du butin, est égal à l'essai. Les noms
`BossDuJeu` et `BossDesOrgues` sont à revoir avec le propriétaire : le fichier
d'essai du cœur nomme ses boss `hurleur-de-fonte` et `sonneur`.

Les séries du tableau suivant sont celles du fichier complet : le fichier du jeu
n'a que les trois lignes de la fonderie.

| lieu | série | salles jouées | salles nommées |
|---|---|---|---|
| `fonderie` | 1 | 4 | `serie-1-salle-1` à `serie-1-salle-4` |
| `fonderie` | 2 | 4 | `serie-2-salle-1` à `serie-2-salle-4` |
| `fonderie` | 3 | 4 | `serie-3-salle-1` à `serie-3-salle-4` |
| `orgues` | 1 | 4 | `orgues-1-1` à `orgues-1-4` |
| `orgues` | 2 | 4 | `orgues-2-1` à `orgues-2-4` |
| `orgues` | 3 | 4 | `orgues-3-1` à `orgues-3-4` |

Il reprend aussi les quatre contraintes et les trois lignes de meilleur butin du
fichier d'essai (« Les contraintes »), aux mêmes chiffres et dans le même
ordre : c'est l'ordre où le joueur les trouve devant le cercle. Sa première
ligne de butin paie mieux que le fichier d'objets du jeu (60 / 30 / 10, comme
l'essai) : la scène le juge à la préparation de la run, et un fichier qui ne le
fait pas est refusé (`RUN : …`), pour que le cercle ne lance jamais une run que
le cœur refuserait. Un test garde ces deux tableaux égaux au fichier, et ses
contraintes et ses poids égaux à ceux de l'essai.

| ligne | effet | valeur |
|---|---|---|
| `contrainte ennemis-endurcis` | `vie-des-ennemis` | 1,5 |
| `contrainte coups-lourds` | `degats-recus` | 1 |
| `contrainte halte-seche` | `soin-de-la-halte` | 2 |
| `contrainte vagues-pressees` | `delai-des-vagues` | 0,5 |

| ligne | commun | rare | légendaire |
|---|---|---|---|
| `butin 1` | 45 | 40 | 15 |
| `butin 2` | 30 | 50 | 20 |
| `butin 3` | 15 | 60 | 25 |

### Les contraintes en scène

`PierresDesContraintes` (`unity/Assets/Larsen/Run/`) dresse devant le cercle une
pierre par contrainte du fichier de run du jeu, et le bouton d'équipement les
prend ou les laisse (« Les contraintes »).

- **Quand.** Les pierres n'existent que si l'état du joueur compte au moins une
  victoire (`ControleDeLaRun.PeutChoisirDesContraintes`). Elles se dressent tant
  que la run n'est pas partie et que le boss n'est pas engagé par son cercle,
  comme le cercle du boss se montre ; elles se retirent à l'image où la run part
  (`ControleDeLaRun.UneRunEstPartie`) et reviennent à la relance, allumées comme
  l'état le dit. Tant que le boss n'a jamais été battu au bout d'une run, rien ne
  change devant le cercle.
- **Où.** Une pierre par contrainte, dans l'ordre du fichier, de gauche à droite
  pour qui regarde les portes : en rang, `distanceDesPierres` derrière la place de
  départ du héros, à l'opposé des portes, à `ecartEntreLesPierres` l'une de
  l'autre, au sol du cercle de départ (`PierresDesContraintes.Places`). Dans
  l'arène, elles se tiennent entre le cercle de départ et le cercle du boss, sans
  couper ni l'un ni l'autre, même à l'œil (une pierre dressée devant un cercle
  le cacherait par son sommet), ni le mannequin, ni la place de départ, ni l'étal ; le
  héros à sa place de départ n'en a aucune à portée, il s'en approche.
- **Comment elles se voient.** Chaque pierre est une forme simple, sans collision
  ni ombre portée, de `largeurDUnePierre` le long du rang, `hauteurDUnePierre` de
  haut et `epaisseurDUnePierre` en travers : allumée (`couleurDUnePierreAllumee`)
  quand sa contrainte est prise, éteinte (`couleurDUnePierreEteinte`) sinon. Ses
  deux couleurs sont froides, jamais celle du danger. Depuis la place de départ,
  aux quatre tailles d'écran, chacune se voit en entier, sous aucun écran, sans
  couvrir le héros.
- **Le bouton.** La pierre la plus proche du héros, à plat, à `rayonDuButin` au
  plus (le rayon du seuil), est à portée. Le bouton d'équipement, le même qu'au
  seuil, pressé à cette image prend sa contrainte, ou la laisse si elle est prise
  (`ControleDeLaRun.Basculer`) : la pierre s'allume ou s'éteint, une note de
  synthèse sonne tout de suite (`frequenceDeLaNotePrise` à la prise,
  `frequenceDeLaNoteLaissee` à l'abandon), et le fichier du joueur l'enregistre.
  Hors de portée, entrées coupées (la pause), combat suspendu ou héros tombé, il
  ne fait rien. Ce n'est pas un geste : ni combo, ni ultime. Sans victoire, le
  bouton pressé là où se tiendrait une pierre ne fait rien.
- **La run** part avec les contraintes prises et les garde jusqu'à sa fin ; le
  choix reste d'une run à l'autre, et quand on quitte le jeu (« Le fichier du
  joueur »).
- **Ce qu'on en lit à l'écran.** Devant une pierre, la carte dit la contrainte,
  son effet et le butin qu'elle ajoute ; la pause dit, sur une rangée, les
  contraintes prises (« La carte, les cases et la pause »).

### Les lieux en scène

`BorneDesLieux` (`unity/Assets/Larsen/Run/`) dresse devant le cercle une borne qui
mène au lieu suivant du fichier de run, et le bouton d'équipement y change de lieu
(« Le fichier de run du jeu », « La run en scène »). Le lieu choisi s'entend et se
voit tout de suite : son morceau, son ambiance, ses salles. Les Orgues sont le
second lieu, à 100 battements par minute.

**Les lieux sont gelés hors du build.** Le fichier de run du jeu n'a qu'un lieu,
la fonderie : dans le build, la borne ne se dresse jamais, ni sa carte, et le
joueur ne change jamais de lieu. Le code des lieux, de la borne, des Orgues et du
sonneur reste, avec ses tests, joués sur le fichier complet gardé hors du build,
`RunDesDeuxLieux.txt` (« Le fichier de run du jeu »). Ce qui suit dit ce que ce
code fait quand le fichier de run a deux lieux.

- **Quand.** La borne se dresse tant que le joueur peut changer de lieu
  (`ControleDeLaRun.PeutChangerDeLieu`) : le fichier de run a au moins deux lieux
  (le fichier du jeu n'en a qu'un : elle ne se dresse alors ni au départ, ni à la
  relance, ni après le boss), la run n'est pas partie, aucun boss n'est engagé,
  vaincu compris jusqu'à sa remise. Elle se dresse avec ou sans victoire. Elle se
  retire à l'image où la run part ou où le boss s'engage, et revient à la relance.
- **Où.** À `distanceDeLaBorne` devant la place de départ du héros, vers les
  portes, et `decalageDeLaBorne` à droite pour qui regarde les portes, au sol du
  cercle de départ (`BorneDesLieux.Place`).
- **Comment elle se voit.** Un fût (`largeurDeLaBorne`, `hauteurDeLaBorne`) coiffé
  d'une tête (`largeurDeLaTete`, `hauteurDeLaTete`), sans collision ni ombre
  portée, dans deux couleurs froides, jamais celle du danger. Depuis la place de
  départ, aux quatre tailles d'écran, elle se voit en entier, sous aucun écran,
  sans couper ni couvrir à l'œil les deux cercles, sans couper les pierres, le
  mannequin ni l'étal. Le héros à sa place de départ ne l'a pas à portée, et
  aucune pierre n'est à moins de deux fois `rayonDuButin` d'elle : un même appui ne
  change pas de lieu et ne prend pas une contrainte à la fois.
- **Le bouton.** Le héros à plat à `rayonDuButin` au plus de la borne l'a à portée.
  Le bouton d'équipement, le même qu'au seuil, pressé à cette image passe au lieu
  suivant, à tour de rôle dans l'ordre du fichier (`ControleDeLaRun.ChangerDeLieu`) :
  une note de synthèse sonne tout de suite (`frequenceDeLaNoteDeLaBorne`), et le
  fichier du joueur enregistre le lieu (« Le fichier du joueur »). Hors de portée,
  sous la pause, combat suspendu ou héros tombé, il ne fait rien. Ce n'est pas un
  geste : ni combo, ni ultime.
- **Ce qu'on en lit à l'écran.** La carte, devant la borne, a deux lignes : le lieu
  où elle mène (« orgues ») et les touches (« B | F : changer de lieu »). Le seuil,
  l'étal et les pierres passent devant elle.
- **Le temps du lieu.** Le lieu choisi remplace le morceau par le changement de
  morceau (« Le changement de morceau ») : `delaiDuDepart` plus loin, sur une
  horloge neuve, le combo gardé, rien de jugé avant son premier échantillon. **Aux
  Orgues, tout ce qui se compte en temps** (vagues, annonces, répit, battement,
  battement de l'anneau affiché, érosion du combo) **se lit sur leur morceau**, à 100 battements par
  minute. Après le boss, le morceau revient à celui du lieu
  (`RevenirAuMorceauDuLieu`) ; pendant le combat du boss, il n'est pas touché. Au
  lancement, le lieu enregistré est là dès la première note : son morceau est le
  premier programmé. Un fichier de run sans lieu laisse le morceau tel quel.
- **La lumière du lieu.** L'ambiance du lieu choisi arrive en fondu, `dureeDuFondu`
  compté sur l'horloge audio, depuis ce qui se voyait (« L'ambiance »). Au
  lancement, elle est posée sans fondu.
- **Le boss du lieu.** Le cercle « boss » et la porte du boss de la run engagent le
  boss du lieu choisi : le premier boss à la fonderie, le sonneur aux Orgues, chacun
  avec son morceau (« Le boss en scène »).
- **La relance** rend le morceau et l'ambiance du lieu choisi, en moins de cinq
  secondes, changement de morceau compris (la relance, `delaiAvantLaRelance` et
  `delaiDuDepart`), et garde le lieu, après une chute dans une salle comme face au
  sonneur.
- **Les pierres des contraintes ne changent pas** : ce qui est pris vaut dans les
  deux lieux (« Les contraintes en scène »).
- **Changer de fichier hors d'une run.** Pour les captures et les essais du code
  gelé, `ControleDeLaRun.UtiliserLeFichierDeRun(TextAsset)` prend un autre fichier
  de run, et `EquipementDuHeros.UtiliserLeFichierDObjets(TextAsset)` un autre
  fichier d'objets. L'un et l'autre sont refusés pendant une run (ils rendent
  faux, et rien ne change) ; hors d'une run, la run se relit comme au lancement :
  le plan, l'état du joueur dans son fichier, l'objet gardé porté et le morceau du
  lieu, et `LeLieuAChange` le dit quand le lieu n'est plus celui d'avant. Un
  fichier refusé est dit au journal, et la run ne part plus. Un lieu que le
  fichier pris ne nomme pas est ignoré, comme dans « Le fichier du joueur ».

**Ce que le propriétaire essaie manette en main.** Dans le build, la borne ne se
dresse pas : le départ n'a ni borne ni carte de lieu, et la run se joue à la
fonderie. Les Orgues, la borne et le sonneur ne se montrent que par les captures
gelées, qui reprennent les fichiers complets : changer de lieu à la borne, frapper
le mannequin au nouveau tempo, entrer dans le cercle et jouer la première série
des Orgues, avec la question de savoir si le tempo plus lent se sent dès le
mannequin, si l'annonce d'un temps du rôdeur se lit, si le mortier pousse à venir
au contact et si la lumière laisse les zones lisibles.

**À revoir à la démo** :

- les deux lieux sont ouverts d'emblée : fermer les Orgues derrière le premier
  boss serait une règle de plus ;
- on choisit le lieu par une borne plutôt que par un cercle de plus ;
- les noms « fonderie » et « orgues » ;
- la place de la borne : à droite du héros, devant lui.

**Ses preuves.** Les tests EditMode `Larsen.Tests`, joués par le passage du PC :

- `LieuxEnSceneTests`, sur le fichier de run complet : changer de lieu passe au suivant à tour de rôle et
  l'enregistre ; le lieu ne change ni la run partie, ni le boss engagé ; partie aux
  Orgues, la run ne charge que leurs salles, sa troisième halte n'a qu'une porte,
  vers le boss, la franchir engage le sonneur et son morceau, et sa chute finit la
  run et compte une victoire, que le fichier du joueur enregistre avant la relance ;
  partie à la fonderie, elle est, graine pour graine, celle d'avant les lieux, et sa
  porte du boss engage toujours le premier boss ; un lieu qui ne peut pas se jouer
  est refusé et le cercle ne lance rien ; le fichier du joueur relu rend le lieu
  choisi, et un lieu inconnu est ignoré et dit au journal ; le cercle du boss engage
  le premier boss à la fonderie et le sonneur aux Orgues, et le sonneur vaincu par
  son cercle ne compte aucune victoire ; choisir les Orgues fait jouer leur morceau
  à 100 battements par minute ; une vague des Orgues entre sur le temps de sa
  donnée, compté sur leur morceau ; leur lumière arrive en fondu sur l'horloge
  audio ; au lancement, les Orgues sont là dès la première note, que la run soit lue
  avant ou non ; tombé aux Orgues, dans une salle ou face au sonneur, la relance
  rend leur morceau et leur ambiance, les deux cercles et la borne en moins de cinq
  secondes mesurées ;
- `BorneDesLieuxTests`, sur le fichier de run complet : la borne se dresse à sa place sans victoire, hors de portée
  du départ ; à portée, le bouton change de lieu, fait sonner sa note et
  l'enregistre ; il ne fait rien dans les autres cas ; la borne se retire boss
  engagé ou run partie et revient à la relance ; devant elle, la carte dit le lieu
  où elle mène et le change avec le bouton ; les entrées coupées la cachent ; la run
  partie, elle ne dit plus rien où se tenait la borne ;
- `MorceauDuLieuTests` : choisi avant le départ, le morceau du lieu part dès la
  première note ; choisi avant le premier échantillon, le morceau repart dessus ;
  choisi en cours, le morceau change et ses temps sont les siens ; après le boss, il
  revient à celui du lieu ; sans les couches, le morceau des salles part à la place
  du lieu ;
- `PlaceDesEcransDeLaRunTests` : la borne, lue sur `RunDesDeuxLieux.txt`, se voit
  en entier aux quatre tailles d'écran, sous aucun écran, sans couper ni couvrir les cercles, les pierres, le
  mannequin, la place de départ ni l'étal ; sa carte tient dans la carte au plus
  long nom de lieu ;
- `BattementDeLAmbianceTests` : aux Orgues choisis, le battement suit leur morceau
  dès son premier temps ;
- `RunEnSceneTests` :
  `LeFichierDeRunCompletReprendLesChiffresDEssaiEtNommeSesDeuxLieux`, le fichier
  complet égal à `essai-lieux.txt` ;
  `LeFichierDeRunDuJeuNAQueLaFonderieDuFichierComplet`, le fichier du jeu égal à la
  fonderie du fichier complet, mêmes séries, même boss, mêmes chiffres ;
  `LeTableauDesContraintesDuJeuEstEgalAuFichier`, les deux tableaux « contrainte »
  et « butin » égaux au fichier du jeu ; rouge d'abord,
  `UnLieuDontLeBossNEstPasRelieEstRefuse`, joué sur le fichier complet : un lieu
  qui nomme un boss que la scène ne relie pas est refusé (`RUN : …`).
- `TrancheDuJeuTests` : la borne ne se dresse pas dans le build (« Ses preuves »
  de « La run en scène »).

Les captures de ce code, `lieux`, `orgues` et `sonneur`, sont gelées : elles
reprennent les fichiers complets (`UtiliserLeFichierDeRun`,
`UtiliserLeFichierDObjets`) et se lisent comme avant.

La capture `-larsenScenario lieux`, regardée à l'œil : « 1-borne », le héros devant
la borne à la fonderie, sa carte « orgues » et ses touches ; « 2-arene-orgues »,
l'arène après le choix, le fondu fini sous la lumière des Orgues ; « 3-combat », la
première série des Orgues, un rôdeur et un mortier à mi-annonce, leurs zones du
danger les mieux vues ; « 4-halte », la halte des Orgues et son étal. Chaque photo
échoue si le lieu lu n'est pas celui attendu, si la lumière n'est pas celle des
Orgues ou si un sujet sort de l'image.

### La bourse à l'écran

`BourseDuHeros` écrit « 40 cuivre » à `ecartALaDroiteDesCases` à droite des cases
de l'équipement, à leur hauteur, sur `largeurDuCompteur`, à
`tailleDuTexteDuCompteur`, sur une toile sans entrée, sous la pause et l'écran de
mort, comme les cases. Il est toujours là : « 0 cuivre » avant la run et après la
mort. Il lit la bourse de la run à chaque image : **il monte d'un coup à l'image
où la salle est nettoyée**, et une note de synthèse sonne tout de suite
(`SonDeReussite`, à `frequenceDeLaNote`, comme la note du butin). Son rectangle
(`BourseDuHeros.Rectangle`) est, pour les repères au bord, un rectangle de
l'interface.

### Les mots des portes

`MotsDesPortes` écrit, au-dessus de chaque porte ouverte que la run propose, son
mot : « arme », « armure » ou « talisman » pour l'objet d'un emplacement,
« cuivre », « halte », « boss » (vers le boss), « fin » (sans boss dans le lieu).
La porte de gauche, à l'ouest, est la première que la run propose. Le mot est un
fond de `largeurDUnMot` × `hauteurDUnMot`,
centré sur le centre de la porte relevé de `hauteurDesMots` et projeté par la
caméra ; ramené dans l'écran à `margeDesMots`, et descendu sous chaque rectangle
de l'interface qu'il toucherait : ceux des repères au bord, plus le panneau des
commandes entier tant qu'il se montre (avant la run, quand seul le mot « boss »
se voit ; replié, il ne laisse que sa rangée). Sans place, il se cache, et sa porte garde son
losange au bord. Les mots se taisent en combat, sous la pause, le héros tombé et
la run finie. Leur toile ne reçoit aucune entrée, sous la pause et l'écran de
mort.

### L'écran de fin

`EcranDeFin` s'ouvre à l'image où la run est finie : la chute du boss que la run a
engagé, et non une porte (sans boss dans le lieu, la dernière porte). Il est sur le
modèle de l'écran de mort, dans les tailles et les couleurs de la pause :

- « Run finie » ;
- « Salles jouées : 12 », les salles du récit de la run ;
- « Boss vaincu », quand la run s'est finie sur un boss (le récit de la run le
  nomme, lu à l'ouverture) ; la ligne est cachée dans une run sans boss et en mode
  boss seul ;
- « Durée : 7 min 05 s », la durée de la run (« La run en scène »), de l'entrée
  dans le cercle à la chute du boss, en secondes entières arrondies vers le bas ;
- « Meilleur combo : 37 », le plus haut que le combo soit monté de toute la run :
  la porte ne le remet plus à zéro ;
- un seul bouton, déjà choisi : « » Repartir », et ce qui le presse, tiré des
  liaisons.

En mode run, sous le meilleur combo, la même rangée des objets portés que l'écran
de mort, avec la ligne du répertoire et celle des touches du choix, et les mêmes
gestes : gauche et droite changent l'objet gardé dès l'ouverture, et le choix
s'enregistre. Sans objet porté, ou en mode boss, ni rangée ni ces lignes.

Le geste n'est lu qu'après `delaiAvantLaRelance`, et passe par la relance (« La
mort et la relance ») : la première salle attend dans son cercle, la bourse vide,
les cases aussi sauf celle de l'objet gardé. Tant qu'il est ouvert, l'écran suspend le combat du héros et coupe ses
actions : le geste qui repart ne le fait ni dasher ni frapper. La pause ouverte
par-dessus prend la main.

**« Boss vaincu ».** Le même écran s'ouvre aussi à l'image où le boss tombe
(« Le boss en scène ») quand le héros l'a affronté par son cercle, sans run : le
mode boss, lu à l'ouverture :
- « Boss vaincu » ;
- pas de ligne des salles ;
- « Durée : 2 min 41 s », la durée du combat, lue sur l'horloge audio : les
  échantillons du morceau du boss joués depuis l'entrée dans le cercle, sans ceux
  passés combat suspendu, en secondes entières arrondies vers le bas ;
- « Meilleur combo : 37 » ;
- le même bouton, « » Repartir », au même délai, par la même relance : le boss
  remis, la salle en attente, les deux cercles, le morceau du lieu.

Il se ferme quand la run n'est plus finie, ou que le boss n'est plus tombé : c'est
la relance. Sans run finie ni boss tombé, rien ne l'ouvre. Ses lignes, avec ou sans
celle du boss, tiennent dans son panneau, aussi avec la rangée des objets
portés (`PlaceDesEcransDeLaRunTests`), et il
s'ouvre à la chute du boss et passe par la relance (`PlaceDeLaBarreDuBossTests`,
`RunEnSceneTests`).

### Les chiffres de la run

Ces chiffres vivent dans `coeur/runs/essai.txt`, le fichier d'essai, et un test
garde ce tableau égal au fichier. Ils sont à revoir manette en main.

| réglage | clé | valeur |
|---|---|---|
| salles jouées de la série 1 | `serie 1` | 4 salles, tirées dans une liste de 6 |
| salles jouées de la série 2 | `serie 2` | 4 salles, tirées dans une liste de 6 |
| salles jouées de la série 3 | `serie 3` | 4 salles, tirées dans une liste de 6 |
| cuivre par salle nettoyée | `gain salle` | 10 cuivre |
| cuivre en plus derrière une porte « cuivre » | `gain cuivre` | 30 cuivre |
| prix d'un commun | `prix commun` | 20 cuivre |
| prix d'un rare | `prix rare` | 45 cuivre |
| prix d'un légendaire | `prix legendaire` | 90 cuivre |
| boss de la run | `boss` | `hurleur-de-fonte` |
| objets gardés à la fin d'une run | `garde` | 1 objet |
| vie des ennemis, contrainte « ennemis endurcis » | `contrainte ennemis-endurcis` | 1,5, effet `vie-des-ennemis` |
| points en plus par coup reçu, contrainte « coups lourds » | `contrainte coups-lourds` | 1 point, effet `degats-recus` |
| soin de la halte, contrainte « halte sèche » | `contrainte halte-seche` | 2 points, effet `soin-de-la-halte` |
| délai des vagues, contrainte « vagues pressées » | `contrainte vagues-pressees` | 0,5, effet `delai-des-vagues` |
| poids commun / rare / légendaire à une contrainte prise | `butin 1` | 45 / 40 / 15 |
| poids commun / rare / légendaire à deux contraintes prises | `butin 2` | 30 / 50 / 20 |
| poids commun / rare / légendaire à trois contraintes prises et au-delà | `butin 3` | 15 / 60 / 25 |

Le nom du boss est à revoir avec ses phases. Sans contrainte prise, les poids
sont ceux du fichier d'objets : 60 / 30 / 10.

### Les réglages de la run en scène

Ces chiffres vivent dans `unity/Assets/Larsen/Run/ReglagesDeLaRun.asset`, et un
test garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| écart entre la dernière case et le compteur de la bourse | `ecartALaDroiteDesCases` | 12 pixels |
| largeur du compteur de la bourse | `largeurDuCompteur` | 110 pixels |
| taille du texte du compteur | `tailleDuTexteDuCompteur` | 16 points |
| note qui sonne quand la bourse gagne | `frequenceDeLaNote` | 659,25 Hz |
| rapport du partiel de la note | `rapportDuPartielDeLaNote` | 1,5 × la note |
| durée de la note | `dureeDeLaNote` | 0,3 s |
| volume de la note | `volumeDeLaNote` | 0,5 de la pleine échelle |
| taille du texte des mots au-dessus des portes | `tailleDuTexteDesMots` | 20 points |
| hauteur des mots au-dessus du centre de la porte | `hauteurDesMots` | 3,5 m |
| rembourrage d'un mot, dans son fond | `rembourrageDesMots` | 6 pixels |
| largeur du fond d'un mot | `largeurDUnMot` | 120 pixels |
| hauteur du fond d'un mot | `hauteurDUnMot` | 34 pixels |
| écart gardé entre un mot et l'interface ou le bord de l'écran | `margeDesMots` | 8 pixels |
| de la place de départ au milieu de l'étal, vers les portes | `distanceDeLEtal` | 6 m |
| écart entre deux objets de l'étal, de centre à centre | `ecartEntreLesObjetsDeLEtal` | 3 m |
| épaisseur du plateau de l'étal | `epaisseurDuPlateau` | 0,1 m |
| débord du plateau autour des objets | `debordDuPlateau` | 0,4 m |
| du milieu de l'étal au feu de la veilleuse, vers les portes | `reculDuFeu` | 2 m |
| du feu à la veilleuse, à gauche pour qui regarde les portes | `ecartDeLaVeilleuse` | 1,5 m |
| intensité de la lumière du feu de la veilleuse | `intensiteDuFeuDeLaVeilleuse` | 0,4 |
| vitesse à laquelle la veilleuse se tourne | `vitesseDuRegard` | 240 degrés par seconde |
| distance du héros, à plat, en deçà de laquelle la veilleuse le regarde | `distanceDuRegard` | 7 m |
| de la place de départ au milieu du rang des pierres, à l'opposé des portes | `distanceDesPierres` | 2 m |
| écart entre deux pierres, de centre à centre | `ecartEntreLesPierres` | 0,7 m |
| largeur d'une pierre, le long du rang | `largeurDUnePierre` | 0,35 m |
| hauteur d'une pierre | `hauteurDUnePierre` | 0,9 m |
| épaisseur d'une pierre, en travers du rang | `epaisseurDUnePierre` | 0,25 m |
| note qui sonne quand une contrainte est prise | `frequenceDeLaNotePrise` | 783,99 Hz |
| note qui sonne quand une contrainte est laissée | `frequenceDeLaNoteLaissee` | 392 Hz |
| rapport du partiel des notes des pierres | `rapportDuPartielDesPierres` | 1,5 × la note |
| durée d'une note des pierres | `dureeDeLaNoteDesPierres` | 0,3 s |
| volume d'une note des pierres | `volumeDeLaNoteDesPierres` | 0,5 de la pleine échelle |
| de la place de départ à la borne des lieux, vers les portes | `distanceDeLaBorne` | 2 m |
| de la place de départ à la borne des lieux, à droite pour qui regarde les portes | `decalageDeLaBorne` | 2,5 m |
| largeur du fût de la borne, de chaque côté | `largeurDeLaBorne` | 0,45 m |
| hauteur du fût de la borne | `hauteurDeLaBorne` | 1,3 m |
| largeur de la tête de la borne, de chaque côté | `largeurDeLaTete` | 0,7 m |
| hauteur de la tête de la borne | `hauteurDeLaTete` | 0,2 m |
| note qui sonne quand le lieu change | `frequenceDeLaNoteDeLaBorne` | 523,25 Hz |
| rapport du partiel de la note de la borne | `rapportDuPartielDeLaBorne` | 1,5 × la note |
| durée de la note de la borne | `dureeDeLaNoteDeLaBorne` | 0,3 s |
| volume de la note de la borne | `volumeDeLaNoteDeLaBorne` | 0,5 de la pleine échelle |
| de la porte franchie au plus noir du voile, où la salle change | `tempsDeFermeture` | 0,5 temps de combat |
| du plus noir au voile levé | `tempsDOuverture` | 0,5 temps de combat |

Les couleurs du compteur, des mots des portes, du plateau de l'étal, des
pierres, éteintes et allumées, de la borne des lieux, son fût et sa tête, et du
voile du passage, sont froides, jamais celle du danger ; celle du voile est
sombre et opaque.

### Ses preuves

```
dotnet test coeur/Larsen.Coeur.sln --filter Run
dotnet test coeur/Larsen.Coeur.sln --filter Bourse
dotnet test coeur/Larsen.Coeur.sln --filter RunRefusee
dotnet test coeur/Larsen.Coeur.sln --filter Tirage
dotnet test coeur/Larsen.Coeur.sln --filter Garde
dotnet test coeur/Larsen.Coeur.sln --filter ProjetSansUnity
dotnet run --project coeur/Larsen.Coeur.Releve -- run [run [objets [graine]]]
dotnet run --project coeur/Larsen.Coeur.Releve -- suite [run [objets [graine]]]
```

- `Run` : sur 1 000 graines, l'épreuve ne trouve aucune faute dans les runs du
  fichier d'essai ; les mêmes règles sont aussi comptées à côté d'elle : trois
  séries de quatre salles prises dans leurs listes, trois haltes dont la dernière
  n'ouvre que la porte du boss, jamais deux
  fois la même salle, deux portes différentes après chaque salle qui n'est pas
  la dernière de sa série et à chaque halte d'entre deux séries, chaque objet promis donné, de
  l'emplacement promis, pas déjà porté, un objet par emplacement à chaque étal ;
  l'échantillon a pris des portes « objet » et « cuivre », fait des achats, des
  reprises et laissé des objets sur le seuil, sinon il échoue. Même graine, même
  récit ; une autre graine, un autre. Sur 300 graines d'un butin d'un seul objet
  par emplacement, aucune porte ne promet l'emplacement de l'objet du seuil, des
  portes seules vers le cuivre et des étals incomplets apparaissent, et
  l'épreuve ne trouve aucune faute. L'épreuve voit un récit faussé : une salle
  qui revient, une salle hors de sa série, deux portes égales, une porte qui ne
  peut pas tenir, une promesse vide, un objet déjà porté donné, une halte
  manquante, une série trop courte, une dernière salle qui ne mène pas à la
  halte, une bourse qui ne suit pas les gains, une bourse sous zéro, un achat
  qui ne suit pas le prix, une mort qui ne vide pas la bourse, une run en cours.
  Un échantillon de zéro graine n'est jamais accepté. Le tableau ci-dessus égal
  au fichier. Le récit des fichiers d'essai sans `depart` ni `garde`, pour les
  graines 1 à 5, est comparé ligne à ligne à celui que le cœur écrivait avant
  eux, épinglé dans `coeur/Larsen.Coeur.Tests/Recits/`. Sur 300 graines, le
  joueur qui tombe fait les choix d'un joueur qui ne tombe pas jusqu'à sa chute,
  et l'échantillon compte des chutes en salle, au boss et des runs menées au bout.
  La première salle (rouge d'abord) : le fichier d'essai qui déclare
  `premiere forge-froide` s'ouvre sur elle pour 200 graines sur 200, chacune des
  cinq autres salles de la série vient en deuxième au fil des graines, l'échange
  et le remplacement sont tous deux essayés, et chaque récit passe l'épreuve ;
  graine pour graine, son récit est celui du fichier sans déclaration aux noms
  des salles de la première série près, et au moins un récit change. L'épreuve
  voit un récit qui ne s'ouvre pas sur la salle déclarée.
- `Garde` (rouge d'abord) : sans choix, la run finie garde le plus rare des
  objets portés, à rareté égale celui du premier emplacement, sur 200 graines
  dont certaines ont des égalités. Le héros tombé en salle garde le plus rare, et
  l'équipement et la bourse se vident. Un objet non porté, deux objets, le même
  deux fois, un objet d'une autre lecture sont refusés et ne changent rien ; un
  autre objet porté, ou rien, s'acceptent ; on ne garde qu'à la fin. Sur 200
  graines, la run suivante part en portant l'objet gardé, ne le pose sur aucun
  seuil ni aucun étal, même quand il a été laissé sur un seuil. Avec un gardé et
  deux autres objets de 3 points de dégâts (9 bruts), l'effet vaut le plafond de
  5 ; aucun effet ne dépasse son plafond sur cinquante runs jouées avec un gardé.
  Un état qui garde trop ou vient d'une autre lecture du butin est refusé. Sans
  ligne `garde`, la mort vide tout et rien n'est gardé. L'épreuve voit un gardé
  posé sur un seuil ou un étal, un gardé non porté, en trop, absent au départ, et
  des rencontres oubliées. Une run tombée qui dit, avec son gardé, que le héros
  portait un objet qu'aucune salle ni aucune halte ne lui a laissé est vue : ce
  qu'il portait à la fin se déduit de la dernière salle ou halte quittée. Dans vingt suites, chaque run part avec ce que la
  précédente a gardé, qu'elle ait fini ou soit tombée ; une run qui ne part pas
  avec son gardé est vue.
- `Bourse` : la bourse ne descend jamais sous zéro, sur mille opérations tirées
  par graine ; un achat sans assez de cuivre (le prix moins un) est refusé et ne
  change ni la bourse, ni l'équipement, ni l'étal ; reprendre l'ancien rend le
  prix ; acheter puis reprendre redonne l'état de départ ; la mort vide la
  bourse et l'équipement.
- `RunRefusee` : la lecture du fichier d'essai et du format ; un cas par refus,
  avec sa raison et sa ligne. La première salle se lit dans le lieu qui la
  déclare, où qu'elle y soit écrite ; une salle de la deuxième série, d'un autre
  lieu ou inconnue, une déclaration en double, sans nom, à deux noms, mal écrite
  ou avant le premier lieu est refusée.
- `Tirage` : le tirage d'un emplacement ne rend que ses objets ni portés ni
  réservés ; sur 10 000 tirages, la part de chaque rareté suit les poids des
  raretés restantes, à 2 points, quand le légendaire est porté et quand les
  communs sont réservés, et rend toujours un objet ; un emplacement épuisé n'est
  pas tirable ; une rareté de poids nul n'y sort jamais ; même graine, même suite.
- Le relevé : code 0 sur le fichier d'essai, 1 quand l'épreuve relève une faute
  (un butin sans rare, dont la première salle ne peut pas tenir sa promesse), 2
  sur un fichier refusé ; deux lancers de la même graine impriment la même run.
  Le fichier de run du jeu, avec les objets du jeu, se joue sans faute :
  `dotnet run --project coeur/Larsen.Coeur.Releve -- run
  unity/Assets/Larsen/Run/RunDuJeu.txt unity/Assets/Larsen/Butin/ObjetsDuJeu.txt`.
- Le relevé d'une suite : code 0 sur les fichiers d'essai, et deux lancers de la
  graine 1 impriment la même suite ; 1 sur un butin sans rare ni légendaire, dont
  la première salle ne tient pas sa promesse ; 2 sur un fichier refusé ou un
  argument de trop.

Dans Unity, les tests EditMode `Larsen.Tests` :

- `RunEnSceneTests`, une run jouée loin de l'arène, sur une horloge audio posée
  par le test, le fichier de run du jeu, les douze salles livrées et le boss du
  jeu, une salle à deux portes, le seuil, la relance, la bourse, les mots et
  l'écran de fin ; les ennemis abattus par le test, et chaque part du boss vidée
  d'un coup à l'image où sa phase entre :
  - `LeFichierDeRunCompletReprendLesChiffresDEssaiEtNommeSesDeuxLieux` : le
    fichier complet (`RunDesDeuxLieux.txt`, gardé hors du build) est accepté avec
    les vingt-quatre fichiers de salle et les deux boss, égal à `essai-lieux.txt`
    (les salles jouées par série, trois haltes par lieu, les gains, les prix, les
    quatre contraintes et les poids des trois lignes de butin), nomme chaque salle
    une fois et chaque boss par son fichier (`BossDuJeu` à la fonderie,
    `BossDesOrgues` aux Orgues) ;
  - `LeFichierDeRunDuJeuNAQueLaFonderieDuFichierComplet` : le fichier du jeu n'a
    pour seul lieu que la fonderie du fichier complet : mêmes séries, mêmes
    salles dans le même ordre, même boss, trois haltes, mêmes chiffres ;
    `LeTableauDesContraintesDuJeuEstEgalAuFichier` garde les
    tableaux de « Le fichier de run du jeu » égaux au fichier du jeu ;
  - `LeFichierDeRunDuJeuEstRefuseSansLeBossQuIlNomme` : sans boss relié, ou avec un
    premier boss dont le fichier porte un autre nom, le fichier du jeu est refusé et
    dit au journal (`RUN : …`), en nommant le boss qui manque ;
    `UnLieuDontLeBossNEstPasRelieEstRefuse`, joué sur le fichier complet : la scène
    sans le sonneur, les Orgues sont refusées en nommant le lieu et
    `BossDesOrgues`, et le même fichier avec le sonneur relié est accepté ;
  - un fichier sans salle, ou qui nomme une salle qu'aucun fichier ne porte, est
    refusé, et la run ne part pas ;
  - rouge d'abord, `LaRunDuJeuTraverseSesDouzeSallesSesTroisHaltesLeBossPuisFinit` :
    une run entière traverse ses douze salles et ses trois haltes
    dans l'ordre que le cœur tire pour la graine lue à l'entrée dans le cercle,
    chaque salle jouant les ennemis de son fichier, puis le boss, et finit à sa
    chute ; seule la troisième halte a la porte « boss », et rien qu'elle ; une run du cœur
    menée à côté sur la même graine, avec les mêmes choix, donne les mêmes
    salles, les mêmes portes, le même objet, la même bourse et le même récit ;
    deux portes ne promettent jamais la même chose ; la salle nettoyée donne ce
    que promettait la porte prise, l'objet de l'emplacement ou le cuivre en plus,
    à l'image du nettoyage ; la salle suivante s'ouvre sur le temps qui suit,
    sans cercle ; à chaque halte, le héros va devant chaque objet de l'étal, le
    moins cher d'abord, et fait le geste du bouton : l'achat a lieu si et seulement si
    la bourse couvre le prix du fichier, la run du cœur menée à côté fait le
    même, et la bourse, l'équipement et le récit restent les siens ;
    l'échantillon doit prendre une porte « cuivre », une porte « objet » et la
    seconde porte, et faire au moins un achat ; la run finit sur l'écran de fin ;
  - la porte franchie garde la vie, l'ultime, le combo, l'équipement et la
    bourse ; la mort ramène la salle 1 en attente, la bourse vide et les cases
    aussi, sauf celle du plus rare des objets portés, et la run suivante part sur
    une graine neuve en le portant ;
  - rouge d'abord, `LaPorteDuBossGardeLaVieLUltimeLeComboLEquipementEtLaBourseEtChangeDeMorceau` :
    après avoir acheté un objet au dernier étal et monté l'intensité jusqu'à la
    deuxième couche au moins, le héros passe la porte du boss : il est posé à sa place de départ et garde sa vie,
    l'ultime, la valeur du combo, l'intensité, son équipement et sa bourse, sans
    relance ; le morceau change pour celui du boss, dont le plan part sur les
    couches voulues de l'ancien puis suit l'intensité du combat ; la salle est remise (en attente,
    portes fermées et plus repérées au bord de l'écran, cercle de départ retiré),
    l'étal et les mots se retirent, le cercle du boss ne se voit pas, le boss est
    engagé et repéré, et le bandeau dit « Halte » puis « Boss » ;
  - rouge d'abord, `TomberAuBossVideLaBourseEtLesCasesEtLaRunSuivantePartSurLeMorceauDesSalles` :
    la chute au boss clôt la run et la relance revient au morceau des salles
    (« La mort et la relance ») ; la run suivante, partie au même temps du morceau
    des salles que la première, a une autre graine ;
  - rouge d'abord : la mort dans la cinquième salle après un achat à la halte
    vide la bourse et les cases, l'objet acheté compris, sauf l'objet gardé, le
    plus rare des objets portés : « 0 cuivre », sa case seule pleine, et plus
    d'étal ;
  - la durée est celle de l'horloge, au temps près, une pause de quarante temps
    retirée (la mesure qui garderait la pause est vue fausse), et ne court plus
    après la fin ; l'écran de fin l'écrit ;
  - rouge d'abord, `LaDureeDeLaRunEgaleLesEchantillonsJouesPausesRetireesDePartEtDAutreDuChangementDeMorceau` :
    la durée de la run égale, à l'échantillon près, les échantillons joués moins
    ceux passés combat suspendu, de part et d'autre du changement de morceau : une
    pause de quarante temps dans la première salle, une autre face au boss, et
    entre les deux le délai du départ du morceau du boss, où rien ne joue ; une
    mesure qui garderait ce délai, ou l'une des pauses, est vue fausse ;
  - le bandeau dit chaque phrase de la run, halte comprise ; le panneau ne garde
    que sa rangée repliée dès le départ ; le compteur de la bourse monte avec une note à
    chaque gain et revient à zéro à la mort ; les mots disent, à chaque salle
    nettoyée et à chaque halte, le mot de chaque porte proposée, « halte » compris,
    et « boss » seul à la troisième halte, jamais « fin »
    (`LesMotsDisentExactementLaPromesseDeChaquePorteALaSalleNettoyeeEtALaHalte`, qui
    passe par douze salles et trois haltes), et se taisent en combat, sous la
    pause, à la chute et à la fin ;
  - `LEcranDeFinSOuvreALaChuteDuBossEtSonGesteRameneLaPremiereSalleEnAttente` :
    l'écran de fin s'ouvre à la chute du boss, et ni avant, ni à une porte, ni
    pendant le combat ; il dit « Run finie », douze salles, la ligne « Boss
    vaincu » et le meilleur combo, et son geste, par les vraies entrées, repart
    sans faire dasher ni frapper le héros ; sous lui, plus aucune porte n'est
    repérée ; la relance ramène la première salle en attente, la bourse vide et
    les cases aussi, sauf celle du plus rare des objets portés à la fin, le
    morceau des salles, et une nouvelle run part sur une graine neuve ;
  - `LaDureeEcriteSurLEcranDeFinEstCelleDeLHorlogePauseRetiree` : la durée écrite
    est celle de l'horloge, de l'entrée dans le cercle à la chute du boss, sans le
    délai du départ du morceau du boss et avec une pause retirée ; la mesure qui
    garderait la pause est vue fausse.
- `TrancheDuJeuTests`, sur la même scène d'essai, reliée aux fichiers du jeu et
  comparée aux fichiers complets gardés hors du build (`RunDesDeuxLieux.txt`,
  `ObjetsAGenres.txt`) ; chaque contrôle a son rouge, qui le fait échouer sur les
  fichiers complets :
  - `LaBorneNeSeDresseNiAuDepartNiALaRelance` : la borne des lieux ne se dresse pas
    au départ, ni à la relance après une chute dans la première salle ; l'état du
    joueur est lu et la run n'est pas partie, pour que le refus ne vienne pas d'un
    état absent ; le joueur ne peut pas changer de lieu, et la run est à la
    fonderie ;
  - `LaRunJoueLaFonderiePuisLePremierBossEtLaBorneNeSeDressePasApresLui` : la run
    n'a qu'un lieu, charge ses douze salles de la fonderie, chacune une fois, dans
    l'ordre que le cœur a tiré ; sa troisième halte n'a que la porte du boss, qui
    engage le premier boss, ses réglages et son morceau ; sa chute finit la run et
    compte une victoire, et la borne ne se dresse pas à la relance ;
  - `LaRunDuJeuEstLaFonderieDuFichierCompletGrainePourGraine` : sur huit graines, la
    run du jeu et la fonderie du fichier complet (avec le butin à genres), menées
    avec les mêmes choix jusqu'au boss vaincu, ont les mêmes salles, les mêmes
    objets sur les seuils, les mêmes étals, les mêmes portes et le même boss ; le
    fichier complet a ses deux lieux, et la run passe par le boss et par des
    étals ;
  - `LeFichierDObjetsDuJeuTireLesMemesObjetsQueLeFichierAGenres` : mêmes emplacements,
    objets, raretés, effets, départ, poids et plafonds d'effet, puis 1 000
    tirages par emplacement identiques, objet pour objet ;
    `UnEchantillonVideOuUnPoidsChangeEstVu` : aucun tirage échoue, et un poids
    changé fait tirer d'autres objets, que la comparaison voit ;
  - `ChaqueArmePorteeDonneLAttaqueDuReglage` : le fichier du jeu n'a aucun genre, et
    chacune des cinq armes, portée, donne à l'attaque qui part les chiffres du
    premier coup de la suite lus dans `ReglagesDuHeros.asset` (élan, coup,
    récupération, portée, demi-angle, dégâts), sans genre, et elle enchaîne ;
    chaque arme frappe une fois que le délai de la suite est passé, pour que son
    attaque soit un premier coup et non le coup suivant de la suite ;
  - `UnFichierDuJoueurAuxOrguesSeReliALaFonderieAvecSonObjetGarde` : au lancement,
    un fichier du joueur qui avait choisi les Orgues et gardé la lance à bobine
    voit son lieu ignoré et dit au journal ; la run part à la fonderie, le morceau
    des salles joue dès la première note, sans changement de morceau, l'arme gardée
    est portée sans genre, et le répertoire, les victoires et les contraintes sont
    relus tels quels ;
  - `LeFichierDeRunChangeHorsDUneRunEtLaRunSeRelit` et
    `LeFichierDObjetsChangeHorsDUneRunEtLObjetGardeEstPorte` : pendant une run,
    ni l'un ni l'autre ne change ; hors d'une run, la run se relit sur le fichier
    complet (les deux lieux, le lieu du fichier du joueur, son morceau, la borne
    possible, l'objet gardé porté, le changement dit une fois), puis revient au
    fichier du jeu et ignore de nouveau les Orgues ; le butin à genres relu rend
    la lance à bobine avec son genre ;
  - `LesFichiersCompletsNeSontPasDansLeBuild` : aucune scène du build ne dépend des
    fichiers complets, alors qu'elles dépendent des deux fichiers du jeu ; ni l'un
    ni l'autre n'est dans un dossier `Resources`.
- `PassageDUnePorteTests`, sur la même scène d'essai : un relevé par image de
  l'instant de l'horloge audio, de la pause, de l'opacité du voile et du lieu de la
  run, jugé à part du jeu :
  - rouge d'abord, à 30, 60 et 144 images par seconde : la salle suivante est
    chargée à l'image du plus noir, `tempsDeFermeture` après la porte à une image
    près, et s'ouvre sur le temps qui suit ; le voile est levé `tempsDOuverture`
    plus tard, à une image près ; le juge voit la salle changée une image avant le
    noir ou trois images trop tard, et un relevé sans voile ou vide échoue ;
  - la pause ouverte en pleine fermeture fige l'opacité et la salle ; fermée, le
    passage reprend, la fermeture comptée sans elle ;
  - le dash part dans l'image où il est pressé, pendant la fermeture comme pendant
    l'ouverture, et les entrées ne sont jamais coupées ;
  - à chaque image du passage et le voile levé, le héros garde sa vie, la charge
    de son ultime, son combo, son équipement et sa bourse ;
  - la porte de la halte y entre au plus noir, où tombe le soin, jamais avant ; la
    sortie de la halte la quitte au plus noir ; la porte du boss l'engage au plus
    noir, et le voile reste entier jusqu'au premier échantillon de son morceau ;
  - une porte de la halte franchie pendant que le voile se lève relance le
    passage depuis son opacité, sans saut, et mène à la salle suivante ;
  - la relance en pleine fermeture, le héros tombé, lève le voile à l'image même ;
  - le passage compte dans la durée de la run.
- `RunEnSceneTests`, la run jouée de bout en bout : chacune des onze salles
  ouvertes par un passage fait partir sa première vague à l'ouverture plus son
  délai, comme par le cercle.
- `HalteTests`, sur la même scène d'essai, la première série jouée jusqu'à la
  porte de la halte, puis trente-deux temps d'horloge à la halte :
  - rouge d'abord : touché dans la dernière salle de la série, le héros entre
    dans la halte la vie pleine, au plus noir du passage, l'ultime et le compte des
    coups reçus inchangés ;
  - rouge d'abord : le combo monté avant la halte ne perd rien pendant ses
    trente-deux temps, ses temps avant l'érosion ne bougent pas, et un geste sur
    le temps n'y monte pas ; la porte passée, il tient tant qu'il reste des temps
    avant l'érosion, puis perd son premier pas au temps suivant ;
  - aucune vague ni aucun ennemi n'entre dans la halte, le combat n'y est pas
    suspendu, et ses temps comptent dans la durée de la run.
- `MarchandTests`, sur la même scène d'essai, la première série jouée puis la
  halte, la bourse posée au cuivre près :
  - rouge d'abord : l'étal montre les objets que le cœur a tirés, un par
    emplacement, dans leur ordre, aucun porté, au prix de leur rareté lu dans le
    fichier (20, 45, 90), teints de leur rareté, en rang à leur distance devant
    la place de départ, vers les portes, à leur écart, sur le plateau ; rien
    avant la halte, et rien à portée depuis la place de départ ;
  - rouge d'abord : un achat retire le prix du fichier de la bourse, équipe
    l'objet, laisse l'ancien sur l'étal, fait sonner la note de sa rareté et
    ne change ni l'intensité, ni ce que le plan des couches a daté, ni le combo,
    son érosion, ni l'ultime ; le compteur dit la bourse qui reste ;
  - rouge d'abord : au prix moins un, la bourse, l'équipement, l'étal, l'intensité
    et le plan des couches ne changent pas et rien ne sonne ; au prix exact,
    l'achat passe ;
  - rouge d'abord : le même bouton défait l'achat, rend le prix et l'ancien
    objet, remet l'objet à vendre au même prix, et on peut le racheter ;
  - le bouton d'équipement, par les vraies entrées, achète puis rend ; tenu, il
    ne refait rien ;
  - rouge d'abord : la porte passée, l'étal se retire, l'achat reste au héros,
    et ni le marchand ni la run ne le reprennent ; le récit de la halte garde
    l'achat à son prix ;
  - la carte du butin, cachée à la place de départ, se montre
    devant une place de l'étal avec le nom et la rareté de l'objet (marqué
    « nouveau » quand il n'a jamais été vu), puis
    « <prix du fichier> cuivre » ; après l'achat, elle dit l'ancien objet (ou
    « rien ») puis « rend <prix> cuivre » ; cachée entrées coupées, hors de
    portée et après la porte.
  - rouge d'abord : à intensité nulle, en milieu de mesure, l'achat ne fait dater
    aucun changement de couches, à la mesure qui suit comme sur les suivantes, et
    le morceau ne veut que sa première couche.
- `RelanceTests` : de la chute au premier geste possible, cinq secondes au plus,
  la clôture de la run comprise (« La mort et la relance »).
- `PlaceDesEcransDeLaRunTests` : à 1280 × 720, 1600 × 900, 1920 × 1080 et
  1280 × 800, avec la caméra et le héros de la scène, au seuil et à la place de
  départ, les mots des deux portes ne couvrent ni le héros ni le disque autour de
  lui, ni la Vie, l'Ultime, la rangée du combo, les cases, la bourse ou le
  bandeau, ni l'un l'autre, et ne sortent pas de l'écran ; un mot sur la Vie est
  vu fautif. Le mot de la porte du boss, seule porte de la troisième halte,
  trouve sa place (`LeMotDeLaPorteDuBossALaTroisiemeHalteALaPlaceEtNeCoupeAucunRectangleDeLInterface`),
  et `ChaquePorteDeLaRunADeuxMotsQuiLaDisent` garde « boss » pour la porte vers
  le boss. La barre du boss ne coupe aucun rectangle de l'interface de la run, la
  bourse et les cases comprises. L'écran de fin tient dans l'écran, et ses lignes
  dans son panneau : celles de la run, celles de la run finie sur un boss avec la
  ligne « Boss vaincu » de plus (le panneau grandit), puis celles du mode boss,
  sans la ligne des salles.
  L'étal de la halte, posé comme le marchand le pose, le héros à sa place de
  départ puis devant chaque objet, à portée : chaque forme projetée se voit dans
  l'écran, sous aucun écran (la Vie, l'Ultime, le bandeau, la rangée du combo,
  les cases, la bourse, la carte), et ne couvre pas le héros ; à la place de
  départ, ni le disque autour de lui (devant un objet, l'objet est à portée, donc
  dans ce disque : seuls le héros, ses pieds et sa tête comptent). Un objet posé
  sur la Vie, la carte, la bourse, le héros ou hors de l'écran est vu fautif.
- `PlaceDeLaBourseTests` : aux mêmes tailles, le compteur ne couvre ni le héros,
  ni les jauges, ni la rangée du combo, ni le bandeau, ni les cases ; posé sur la
  Vie, il est vu fautif.
- `ReglesDuHerosTests` : le tableau des réglages de la run en scène est égal à
  l'asset, et l'asset est entièrement réglé.
- `CouleurDuDangerTests` : les couleurs du compteur, des mots, du plateau de
  l'étal et de l'écran de fin ne sont pas de la famille du danger ; le parcours
  de l'écran lit le cadre du choix de la rangée (`couleurDuCadreDuChoix`) et la
  marque « nouveau » (`couleurDeLaMarqueNouveau`), et un cadre de la couleur du
  danger est vu.
- `AreneTests` : l'arène porte une seule run, reliée au fichier du jeu, qui n'a
  qu'un lieu, la fonderie (la borne ne s'y dresserait pas), aux douze
  salles, au boss de la scène (que le fichier de run nomme, par son fichier), à la
  salle, au héros, au morceau, à l'équipement, au seuil et à ses
  réglages ; la relance, le combo, le bandeau, le panneau, l'écran de mort, la
  bourse, les mots et l'écran de fin la lisent ; un seul marchand, relié à elle,
  au héros, à l'équipement, au seuil, à la salle, aux réglages livrés et à la
  matière du butin, sans rien de posé dans la scène. Le fichier de run complet se
  joue encore sur la scène : ses deux lieux y ont leur place, et le sonneur,
  toujours relié, est le boss des Orgues.
- `ContraintesEnSceneTests`, sur la même scène d'essai, chaque test avec son
  fichier du joueur dans un dossier temporaire (« Les contraintes en scène ») :
  - rouge d'abord : la victoire est dans l'état et le fichier à l'image où le boss
    de la run tombe, avant la relance ; ni la mort (en salle, au boss), ni le boss
    battu par son cercle n'en ajoutent ;
  - rouge d'abord : sans victoire, rien ne se prend ; avec une, prendre et laisser
    s'enregistrent tout de suite, dans l'ordre du fichier de run, et se relisent
    par une run neuve ; pendant la run, rien ne change ; la run part avec ses
    contraintes et les poids de leur nombre ; la mort et la halte les gardent ;
  - une contrainte que le fichier de run ne déclare plus est ignorée et dite au
    journal ; un fichier d'avant se lit tel quel, son répertoire et son gardé
    compris ;
  - rouge d'abord, chaque chiffre avec puis sans sa contrainte, sur les données
    du jeu : un contact 90 puis 60 points (tireur 45 puis 30, lourd 180 puis
    120) ; le boss engagé par la run 375 puis 250 en première phase, sa barre
    pleine puis à moitié vide à mi-vie, et 250 par son cercle même la contrainte
    prise ; un coup de contact 2 puis 1 point, de lourd 3 puis 2, rien pour un
    coup qui ne coûte rien ; un héros à 1 point qui entre à la halte en a 3 puis
    5 ; la deuxième vague de `serie-3-salle-4` part 6 puis 12 temps après la
    première ;
  - rouge d'abord, par la manette simulée : sans victoire, aucune pierre et le
    bouton ne fait rien ; avec une, une pierre par contrainte, dans l'ordre, hors
    de portée de la place de départ ; le bouton prend puis laisse la contrainte de
    la pierre à portée, l'allume puis l'éteint, sonne la note de la prise puis de
    l'abandon, sans combo ni ultime ; les pierres se retirent à l'image du départ
    et reviennent à la relance, allumées comme avant ;
  - la carte devant chaque pierre dit ses quatre lignes, puis « butin : 1 sur 3 »
    et « laisser » dès le bouton ; la pause n'a pas la rangée sans contrainte, et
    dit « Contraintes : coups lourds, halte seche » avant le cercle puis pendant
    la run ; la rangée des quatre contraintes tient sur une seule rangée aux
    quatre tailles d'écran.
- `SallesDeLaRunTests` : le répit de 12 temps tient sur les onze salles après la
  première, et celui de la première salle sur elle, avec la contrainte qui presse
  les vagues, lue dans le fichier de run du jeu.
- `PlaceDesEcransDeLaRunTests`, les pierres des contraintes : aux quatre tailles,
  depuis la place de départ, chaque pierre se voit en entier, sous aucun écran,
  sans couvrir le héros ni, à l'œil, les deux cercles ; au sol, aucune ne coupe
  les cercles, le mannequin, la place de départ ni l'étal, ni n'est à portée dès
  la place de départ ; une pierre posée sur l'un d'eux est vue fautive.
  `PlaceDeLaCarteEtDesCasesTests` : la carte d'une pierre tient pour le plus long
  nom et le plus long effet.
- `ManetteSeuleTests`, `CouleurDuDangerTests`, `AreneTests` : les pierres ont leur
  geste à la manette (l'action d'équipement même), leurs deux couleurs ne sont
  pas celle du danger, et l'arène en porte une seule rangée, reliée à la run, au
  héros, au seuil, à la salle, au boss, au morceau et à la carte.
- `CaptureTests` : le groupe `run` joue ses quatre scénarios dans l'ordre ; le
  groupe `halte` joue ses quatre scénarios dans l'ordre ; le groupe `contraintes`
  joue les trois siens dans l'ordre ; le groupe `tranche-resserree` joue
  « a-depart » puis « b-seuil-arme ». Les scénarios des groupes gelés (`lieux`,
  `orgues`, `sonneur`, `armes`) reprennent les fichiers complets en changeant de
  fichier hors d'une run (« Les lieux en scène »).

La capture `-larsenScenario tranche-resserree`, regardée à l'œil : la salle de
départ sans borne, puis l'arme d'une porte « arme » équipée, qui frappe en éventail
court, comme le héros sans arme.

La capture `-larsenScenario run`, regardée à l'œil, sept photos sur la run de la
scène, la graine tirée de l'horloge figée :

- « a-portes » : la première salle nettoyée, l'objet au moins rare entre les deux
  portes ouvertes, et au-dessus de chacune son mot, ceux des portes que la run
  propose ; le bandeau dit « Salle 1 sur 12 · nettoyée ». Elle échoue si l'objet
  manque ou n'est pas à sa place, si les mots ne sont pas ceux des portes, ou si
  un mot ou l'objet ne se voit pas ;
- « b-bourse » : une porte « cuivre » prise, la salle suivante nettoyée : le
  compteur a monté du gain de la salle et du cuivre, à l'image du nettoyage, une
  note a sonné ;
- « c-halte » : la halte, sans ennemi, ses deux portes ouvertes et leurs mots,
  le bandeau qui dit « Halte », aucun objet sur le seuil, l'étal du marchand posé ;
- « d-halte-du-boss » : la troisième halte, le héros à sa place de départ, la vie
  pleine, l'étal posé, une seule porte ouverte et son mot « boss », le bandeau qui
  dit « Halte » ; aucune porte « boss » ne s'est ouverte avant elle ;
- « e-boss » : la porte du boss passée, le héros a gardé sa vie, sa bourse et ce
  qu'il porte, les portes sont fermées, le morceau du boss joue ; le boss posé face
  au héros, sa première phase entrée, le bandeau qui dit « Boss », la barre en
  quatre parts, la première seule allumée ;
- « f-tombe-au-boss » : le héros, entamé à la main jusqu'à son dernier point de
  vie, tombe d'un vrai coup du boss ; l'écran de mort dit « Tombé », « Au boss » et
  le boss pour le dernier coup ;
- « g-run-finie » : le geste relance (la première salle en attente dans son
  cercle, la bourse vide, les cases aussi sauf celle de l'objet gardé, le morceau
  des salles revenu, le cercle du boss revu), puis une nouvelle run joue ses douze salles et ses trois haltes, passe la
  porte du boss, et le boss tombe, chaque part vidée à l'entrée de sa phase :
  l'écran de fin dit « Run finie », « Salles jouées : 12 », « Boss vaincu », la
  durée et le meilleur combo ; le bandeau, la barre et les mots se taisent.

La capture `-larsenScenario halte`, regardée à l'œil, quatre photos sur la halte
et son marchand : le héros nettoie la première série, équipe l'objet de chaque
seuil, prend la porte « cuivre » la première fois qu'elle est proposée, puis celle
d'un objet quand il y en a une, et arrive à la halte avec de quoi payer un rare
sans payer un légendaire :

- « a-etal » : la halte, sans ennemi, le bandeau qui dit « Halte », le héros à sa
  place de départ, la vie pleine ; l'étal posé sur son plateau, chaque place
  montrant l'objet à vendre de la couleur de sa rareté, sans que le héros le
  cache ; la carte cachée. Elle échoue si la bourse n'est pas entre le prix d'un
  rare et celui d'un légendaire, ou si une place est vide, d'une autre couleur ou
  cachée ;
- « b-carte » : le héros à côté de l'objet le moins cher que sa bourse paie, à
  portée : la carte dit le nom et la rareté de l'objet, puis son prix, celui du
  fichier de run (« 45 cuivre ») ; la forme et la carte se voient, le héros ne
  cache pas la forme ;
- « c-achat » : le bouton achète : la bourse a baissé du prix, l'objet est porté, sa
  case a pris la couleur de sa rareté, l'étal montre à sa place l'ancien objet,
  une note a sonné, le compteur dit la nouvelle bourse, la carte dit « rend 45
  cuivre » ;
- « d-refus » : les objets abordables achetés, un objet que la bourse ne paie plus
  devant le héros, la carte qui dit son prix : le bouton est refusé, et ni la
  bourse, ni ce que le héros porte, ni l'étal, ni les notes n'ont changé ;
- « f-legendaire » : le héros devant un légendaire de l'étal, la carte dit son
  nom et sa rareté, son prix (« 90 cuivre »), puis son effet, le plafond de cet
  effet. Elle échoue si l'étal de la run n'a aucun légendaire (elle n'en dresse
  pas à la main), si la carte ne dit pas l'effet, ou si son texte ne tient pas.

La capture `-larsenScenario contraintes`, regardée à l'œil, trois photos devant
le cercle, sur un fichier du joueur à elle qui porte une victoire :

- « a-pierres-eteintes » : le héros à sa place de départ, les quatre pierres
  éteintes, entières, entre le cercle de départ et le cercle du boss, sans les
  toucher. Elle échoue si les pierres ne sont pas dressées, pas quatre, ou pas
  éteintes ;
- « b-pierre-allumee-carte » : le bouton a pris « coups lourds » sur sa pierre,
  allumée ; la carte dit « coups lourds », « +1 point par coup reçu », « butin :
  1 sur 3 », « B | F : laisser » ;
- « c-pause-contraintes » : « halte seche » prise aussi, la pause ouverte dit
  « Contraintes : coups lourds, halte seche » sur une ligne.

### Ce que le propriétaire essaie manette en main

**Les contraintes**, dans le build figé, sans geste à connaître : il lance le jeu,
ne voit rien de neuf devant le cercle, joue une run jusqu'au boss et le bat
(« Run finie »). Il repart : entre les deux cercles, quatre pierres éteintes. Il
s'approche de la deuxième, lit sa carte, appuie sur le bouton d'équipement : la
pierre s'allume, une note sonne, la carte dit « butin : 1 sur 3 ». Il prend aussi
« halte seche », entre dans le cercle, se fait toucher par un pillard (deux
points perdus), entre à la halte (deux points rendus), regarde les cases de ses
seuils, ouvre la pause (« Contraintes : coups lourds, halte seche »). Il tombe,
retrouve ses pierres allumées, en éteint une, quitte par la pause, relance le
jeu : le choix est resté. Il dit si chaque contrainte change sa façon de jouer,
laquelle il ne prendrait jamais et laquelle est donnée, si le meilleur butin se
remarque sans le chercher, et si passer par les pierres casse l'élan de la
relance.

Il entre dans le cercle : « Salle 1 sur 12 ». Le dernier ennemi tombé, il lit les
mots au-dessus des deux portes, prend celle du cuivre et entend la note quand la
salle suivante est nettoyée. Il enchaîne les quatre salles d'une série sans
s'arrêter, passe la halte, se laisse tomber une fois en salle 6, puis va au bout
des douze salles. Il dit s'il sait à chaque porte ce qu'il choisit ; si garder son
combo d'une salle à l'autre lui donne envie de courir ; si la salle suivante qui
s'ouvre aussitôt lui laisse assez de répit ; si le compteur de cuivre se voit
quand il monte ; si les mots, à 3,5 m au-dessus des portes, se lisent et se
rattachent à leur porte ; si repartir de la salle 1 après une mort en salle 6
donne envie de recommencer.

À la halte, sans geste à connaître : il voit ses carrés de vie se rallumer tous,
s'approche des trois formes de l'étal, lit sur la carte ce que chacune est, ce
qu'elle remplacerait et son prix ; il achète, entend la note, et le morceau ne
change pas ; il rend l'achat et rachète ; devant un objet trop cher, il appuie
et rien ne se passe. Il dit si la halte le repose ou l'ennuie ; si l'étal, à 6 m de sa place, se trouve sans le chercher ; si la
ligne du prix se lit d'un coup d'œil ; si le refus muet est clair ou s'il
attendait un signe ; si un combo qui ne fond pas mais ne monte pas non plus à la
halte lui paraît juste. Il joue ensuite vingt minutes d'affilée, séries, portes,
haltes et marchand, et lit la durée de sa run sur l'écran de fin.

**Le critère de l'étape :** il lance le build, enchaîne les douze salles et les
trois haltes, passe la porte du boss à la troisième halte, et bat le boss d'un
trait ; ou, sans la run, il l'affronte par le cercle « boss ». Il dit si les
phases du boss suivent son morceau.

Il lance aussi le relevé d'une graine, puis d'une autre, et dit si douze salles
et trois haltes font une run de la bonne longueur ; si le cuivre gagné (10 par
salle, 40 derrière une porte « cuivre ») laisse un vrai choix à l'étal entre un
commun à 20, un rare à 45 et un légendaire à 90 ; si choisir entre un objet d'un
emplacement nommé et du cuivre est un choix qu'il a envie de faire.

**À revoir à la démo** :

- la graine tire l'ordre des quatre salles de chaque série : la série 1, écrite
  pour présenter le contact, puis le tireur, puis le lourd, ne les présente pas
  toujours dans cet ordre ; l'autre lecture fixerait l'ordre des salles d'une
  série ;
- la salle suivante s'ouvre sur le temps qui suit la porte, sans cercle : sa
  première vague entre huit temps plus tard ; l'autre lecture la ferait attendre
  dans son cercle comme la première ;
- le bandeau ne dit plus de règle (ni le cercle, ni les disques allumés, ni le
  losange) : les règles se disent à la pause ; il garde ses trois rangées
  réglées, larges pour une phrase aussi courte ;
- le panneau des commandes ne revient entier qu'après une mort, plus à chaque
  salle nettoyée ;
- la porte de gauche est la première que la run propose ; une porte seule (vers
  la halte, le boss, la fin ou le cuivre) est toujours celle de gauche ;
- les mots sont à 3,5 m au-dessus du centre des portes : à 2 m, au seuil, le mot
  de la porte ouest couvrait le disque autour du héros ;
- à la halte, un geste sur le temps ne fait pas monter le combo, puisque les
  temps de la halte ne comptent pas ; l'autre lecture le laisserait monter, sans
  érosion jusqu'à la porte ;
- l'étal est à 6 m devant la place de départ, vers les portes, ses objets à 3 m
  l'un de l'autre : plus près, il touchait le mannequin de l'arène ; il n'a pas
  de repère au bord de l'écran ;
- le bouton qui achète dit toujours « équiper » sur la carte, achat et reprise
  compris ;
- l'écran de fin compte les salles du récit, une durée arrondie à la seconde
  vers le bas, et repart par la relance après une mort : la run finie est close
  sans rien perdre de plus ;
- l'écran de fin couvre le héros, au milieu de l'image, comme l'écran de mort ;

- les portes sont tirées sans poids : le cuivre sort autant que chaque
  emplacement ; avec trois emplacements libres, une paire de portes sur deux
  propose du cuivre ;
- quand il ne reste que le cuivre, une seule porte, vers le cuivre ; l'autre
  lecture proposerait deux portes « cuivre » ;
- l'objet posé sur le seuil et les objets de l'étal sont réservés : une porte
  ne promet jamais leur emplacement s'ils en sont le dernier objet libre ;
- l'objet promis se tire quand la salle est nettoyée, pas quand la porte est
  choisie : la porte promet un emplacement, la rareté se découvre au seuil ;
- seule la première salle de la run a l'objet « au moins rare » ; la première
  salle des séries suivantes reçoit ce que la porte de la halte promettait ;
- le tirage d'un emplacement compte comme un tirage de la tentative : le
  plancher « au moins rare » ne revient pas après lui ;
- la halte n'a pas de ligne dans le fichier : une entre deux séries, et une de
  plus avant le boss quand le fichier en nomme un ;
- l'étal n'a un objet que pour un emplacement qui en a encore un de libre : il
  en a moins de trois quand le butin s'épuise ;
- un achat ne se reprend que tant que la halte dure ;
- la mort clôt la run, et le héros ne tombe qu'en salle ou au boss ; dans la
  scène, la run suivante part du cercle sur une graine neuve ;
- le relevé fait jouer un joueur simulé, sur la graine de la run aux bits
  inversés, qui ne meurt jamais : ses choix (équiper, reprendre, acheter) ne
  disent rien de ce qu'un joueur ferait ;
- « cuivre » est un nom de travail, et `BossDuJeu` le nom de travail du boss de
  la run (le fichier d'essai du cœur nomme le sien `hurleur-de-fonte`) ;
- les textes des effets des contraintes (« vie des ennemis ×1,5 », « +1 point
  par coup reçu », « la halte rend 2 points », « délai des vagues ×0,5 ») et
  leurs noms, ceux du fichier sans tirets, sans accent (« halte seche ») ;
- la rangée de la pause dit les contraintes dans l'ordre du fichier, pas dans
  celui où elles ont été prises ;
- les deux notes des pierres (783,99 Hz à la prise, 392 Hz à l'abandon) et leur
  place : en rang derrière la place de départ, entre les deux cercles, serrées
  (0,7 m) pour n'en couvrir aucun, même à l'œil ; aucune n'est à portée de la
  place de départ ;
- la victoire se compte à la chute du boss de la run, avant l'écran de fin ;
  quitter sur cet écran la garde.

## Le décor du Studio

Ce que le Studio modèle (les objets du butin, les portes, l'étal, le mannequin,
les piliers) se pose au lancement par `HabilleurStudio`
(`unity/Assets/Larsen/Studio/`), sans collision et sans changer une règle : le
décor est une peau, il ne bouge rien au jeu. Ce qui n'a pas encore son modèle
garde sa forme simple. Les chiffres vivent dans
`unity/Assets/Larsen/Studio/Resources/ReglagesDuDecor.asset`.

Le butin du seuil et de l'étal est dit dans « Le seuil » et « L'étal en
scène ». Le décor se lit au catalogue sous sept clés ; chaque modèle est
posé une fois, ramené pour tenir dans la boîte de sa cible en gardant ses
proportions, et posé au bas de cette boîte :

- **`decor:porte-arene`** habille les deux portes de la salle, dans la boîte de
  leur pan de mur. Fermée, la porte montre le modèle et son pan reste éteint ;
  ouverte, elle ne montre rien, comme aujourd'hui.
- **`decor:etal-marchand`** habille le plateau de l'étal, dans son emprise, sa
  hauteur bornée au bas des objets posés dessus (`hauteurDeLObjet` moins la
  moitié de `tailleDeLObjet`, 0,25 m) : il ne cache jamais un objet. Le plateau
  s'éteint, le modèle se retire avec lui, et un étal d'un autre nombre de
  places le fait reposer à sa nouvelle taille.
- **`decor:mannequin`** habille le mannequin, dans les bornes de sa forme simple,
  qui s'éteint. Il garde son nom au-dessus de lui, et son éclair blanc au coup
  reçu peint le modèle.
- **`decor:tertre`**, **`decor:feu-funeraire`** et **`decor:pilier-ampli`** (la
  pierre dressée) habillent les places du décor de chaque salle, autour du sol
  (« Le décor des salles »). Sans modèle, chacune garde une forme simple
  fabriquée par le code, dans la palette du lieu : une butte de neige, un foyer
  de braise, une pierre. Les trois ont leur modèle au catalogue.
- **`decor:muret`** habille les tronçons de muret de pierres sèches qui bordent
  l'enclos d'une salle (« Le décor des salles »). Il a son modèle, qui prend la
  hauteur et l'épaisseur de la boîte du tronçon en gardant leurs proportions
  entre elles, et se resserre ou s'allonge à la longueur du tronçon
  (`HabilleurStudio.RamenerALaLongueur`). Sans modèle, chaque tronçon est un
  pavé qui remplit sa boîte, dans `Lieu/Muret.mat`.

**Le décor ne change jamais le jeu** : aucun modèle n'a de collision, et les
portes, l'étal et le mannequin gardent leur corps d'origine. Une porte fermée
arrête le héros par son corps, qu'elle montre son pan ou son modèle.

**Le son de l'interface.** Choisir une autre ligne de la pause ou en valider
une, relancer depuis l'écran de mort ou l'écran de fin fait sonner `sfx:ui_clic`
(une variation du catalogue, tour à tour) à l'image du geste, s'il est au
catalogue ; sinon l'interface reste muette, comme aujourd'hui. Il ne change rien
à ce que l'écran fait.

**Une clé sans emploi se dit.** Au lancement, chaque clé du catalogue que rien
ne lit est écrite au journal (`STUDIO : clé sans emploi <clé>`). Une clé est lue
quand c'est un type du catalogue des ennemis, boss compris (`ennemi:<type>`), un
son que le jeu joue (`sfx:impact`, `sfx:parade`, `sfx:dash`,
`sfx:geste_juste`, `sfx:ultime`, `sfx:coup_recu`, `sfx:ui_clic`, et les cinq
sons du combat `sfx:lame`, `sfx:impact_lourd`, `sfx:coup_de_dash`,
`sfx:ennemi_touche`, `sfx:ennemi_tombe`), un objet du fichier d'objets
(`objet:<nom>` ou `arme:<nom>`), l'une des sept clés du décor, ou une pièce que
le jeu pose sur un corps : `arme:lame-de-brandr`, la lame que le héros tient
dans sa main droite quand son corps ne tient rien (« L'arme tenue »). La liste
des clés lues est celle de `HabilleurStudio`, et le contrôle des modèles y prend
la clé de la lame. Un test garde le catalogue livré sans clé sans emploi : un
asset livré n'attend pas en silence.

### Le décor des salles

Autour du sol de chaque salle, des tertres, des feux funéraires et des pierres
dressées posent le lieu : le Studio habille ce que le combat laisse nu, sans
rien ajouter au jeu. La première salle est un enclos funéraire : des murets de
pierres sèches sur ses quatre bords, et un sol à elle. Le décor est lu dans
`unity/Assets/Larsen/Lieu/DecorDesSalles.asset` et posé par `PoseurDuDecor`.

- **Un décor par salle.** Pour chacun des douze fichiers de `Salles/Run/`, pour
  la halte et le boss, l'asset porte une liste de places : la clé, x et z
  depuis le pivot de la salle, l'angle, la taille. Deux salles n'ont jamais le
  même arrangement, quel que soit l'ordre des places. Les places vivent dans
  l'asset ; elles ne sont pas dans le tableau plus bas.
- **Un seul endroit.** Le départ n'a pas de décor à lui : avant le cercle, c'est
  celui de la salle du départ (`salleDuDepart`), `serie-1-salle-1`, la première
  salle de toute run. Il est posé au lancement et à la relance ; entrer dans le
  cercle, qui charge cette salle, ne le retire ni ne le repose. La salle du
  départ doit être un fichier de la run.
- **La salle en cours** : `boss` tant que le combat du boss est là ; sinon
  `halte` à la halte ; sinon la salle du départ quand aucune run n'est partie
  (avant le cercle, après la relance) ; sinon le fichier que la salle a chargé.
- **La pose et le retrait.** Le décor est posé à l'image où la salle se charge,
  après la salle et la run et avant l'ambiance, et celui d'avant est retiré :
  il n'y a jamais qu'un décor à la fois. Chaque place se pose au sol de la
  salle, tournée de son angle, dans la boîte de sa clé (côté × hauteur ×
  épaisseur, fois la taille ; l'épaisseur d'une clé posée sur une place est
  son côté). Elle prend le modèle du catalogue du Studio ramené dans cette
  boîte, ou sinon sa forme simple : une butte de neige (un dôme dont la moitié
  basse est sous le sol), un foyer de braise, une pierre, dans `Lieu/Tertre.mat`,
  `Lieu/Braise.mat` et `Lieu/Pierre.mat`. Une salle sans décor se dit au journal
  (`DÉCOR : la salle n'a pas de décor : <nom>`), et rien ne se pose.
- **L'enclos.** Une salle qui a un enclos (aujourd'hui la seule première salle)
  porte en plus des murets et la matière de son sol :
  - **les murets** : des tronçons de `decor:muret`, un muret de pierres sèches
    (gabarit de 2,6 m de long, 0,45 m d'épaisseur et 0,6 m de haut à taille 1,
    les proportions du modèle de Meshy, 2,63 × 0,6 × 0,44 m),
    habillent les quatre bords du sol sur toute leur longueur, sauf devant les
    deux portes. L'enclos donne la taille des tronçons de chaque bord : 1 au sud
    et à l'ouest (0,6 m), 1,5 au nord et à l'est (0,9 m). Les tronçons ne sont
    pas des places : un muret posé sur une place est une faute, ils ne comptent
    pas dans `decorsParSalleAuPlus`, et ils ont leur plafond, `muretsAuPlus`.
    Du côté de la caméra (sud et ouest), un muret ne dépasse pas
    `hauteurDUnMuretCoteCameraAuPlus` ; ailleurs, `hauteurDUnMuretAuPlus`.
    L'asset est refusé si une taille de bord fait passer ses murets au-dessus.
    La hauteur et l'épaisseur d'un tronçon (le gabarit fois la taille du bord)
    sont celles de sa boîte ; le modèle en prend la hauteur et l'épaisseur, en
    gardant leurs proportions entre elles, et se resserre ou s'allonge à la
    longueur du tronçon. Sous Unity, les murets livrés de la salle du départ
    montent à la hauteur de leur boîte, 0,6 m au sud et à l'ouest et 0,9 m au
    nord et à l'est, à 5 cm près (le test le tient) : ils restent sous les
    plafonds de hauteur. Les tronçons d'un bord n'ayant pas la longueur du
    modèle, il s'y resserre : à 97 % au sud et à l'ouest, 87 % à l'est, 73 à
    76 % au nord. C'est à revoir à la démo.
    Chaque corps des bords de la scène (« Bords », hors des portes) se découpe
    le long de son grand axe en ⌈longueur ÷ (2,6 m × taille)⌉ tronçons égaux, qui
    le couvrent bout à bout ; le bord (nord, est, sud, ouest) se lit d'après le
    pivot de la salle. Chaque tronçon est posé au sol, sa face intérieure sur
    celle du corps, et s'épaissit vers l'extérieur ; il prend le modèle du
    catalogue dans sa boîte, ou sa forme simple. Aujourd'hui, 27 tronçons :
    huit au sud, huit à l'ouest, six à l'est, cinq au nord entre et autour
    des portes. Au-delà de `muretsAuPlus`, les suivants ne se posent pas et
    la salle se dit au journal
    (`DÉCOR : les murets dépassent muretsAuPlus, les suivants ne se posent pas : <nom>`).
    Les murets ont leur propre racine (« Murets de la salle <nom> »), à côté
    de celle des places. Tant que l'enclos est posé, la forme simple des bords
    est éteinte ; leur corps reste, et arrête le héros comme avant. Au
    retrait de l'enclos, les bords se rallument ;
  - **le sol** : le sol de la salle prend la matière de l'enclos (neige tassée
    et dalles gelées, `Rendu/SolDeLEnclos.mat`), distincte du champ de neige, le
    temps que son décor est posé ; il reprend la sienne au retrait. L'écart de
    clarté entre les deux, mesuré sur l'image, vaut au moins `contrasteDuSol`.
- **Chaque clé du décor a son modèle** au catalogue du Studio : le tertre, le
  feu, la pierre dressée et le muret.
- **Le décor ne change jamais le jeu.** Aucune place ni aucun muret n'a de
  collision, toute place est hors du rectangle du sol et de ses bords, et aucun
  décor ne passe entre la caméra et un point du sol jouable, où que soit le
  héros (aux quatre coins et au centre, sur une grille de 0,5 m). D'où les
  pierres et les feux au nord et à l'est, seulement des tertres bas au sud et à
  l'ouest, loin des bords, du côté de la caméra, et des murets bas de ce côté.
  Le rectangle du sol, les corps des bords, les portes, les entrées des
  ennemis, le cercle, la place de départ, le mannequin et la caméra ne bougent
  pas.
- **Le style, tant que la planche manque** : des aplats, des contours sombres,
  la palette froide (bleus de nuit, gris d'ardoise, neige), la braise pour
  seule chaleur. Aucun vert, aucune rune qui luit ; aucune couleur du décor, du
  sol ou de la lumière n'est de la famille du danger.
- **Le décor se mesure sur l'image** (« La mesure sur l'image », dans « La
  lisibilité du danger ») : dans chaque salle, à la halte et au boss, aucun pixel
  de décor ne recouvre le héros, un ennemi ou une zone, et aucune couleur du
  décor, de ses feux, de la neige ou de la lumière sur la neige n'est de la
  famille du danger.
- **La traversée.** La run jouée par ses portes, de la première salle au pied de
  la porte du boss, pose dans chaque salle le décor de son fichier, ses places
  dans l'ordre de la donnée ; chaque passage tient ses temps, la veilleuse ne se
  voit qu'aux haltes, et le répit de `tempsAvantLePremierCoup` temps tient dans
  chaque salle (celui de `tempsAvantLePremierCoupDeLaPremiereSalle` dans la première), le héros immobile à la place où le jeu le ramène après une porte.
- **Le plafond.** Une salle pose au plus `decorsParSalleAuPlus` décors,
  `feuxParSalleAuPlus` feux et `muretsAuPlus` tronçons de muret ; les suivants
  ne se posent pas. Le plafond des feux ne dépasse jamais les lumières qu'un
  objet reçoit dans le pipeline de rendu (4), pour que chaque feu éclaire le
  sol.
- **Les feux.** Trois au plus par salle, chacun avec sa lumière ponctuelle, sans
  ombre, à `porteeDUnFeu`, `intensiteDUnFeu` et `hauteurDeLaLumiereDUnFeu`.
  L'ambiance donne à leur rendu et à leur lumière la lueur du décor, qui bat
  avec le morceau, plafond compris (« L'ambiance ») ; près de chaque feu, le
  contraste du danger tient (« La lisibilité du danger »). Dans la première
  salle, ils brûlent juste hors des murets nord et est.
- **La porte.** La porte nettoyée s'efface en `tempsDOuvertureDeLaPorte` temps
  (« Les salles ») ; dans la première salle, elle s'ouvre dans le muret nord.

Ces chiffres vivent dans `unity/Assets/Larsen/Lieu/DecorDesSalles.asset`, et un
test garde ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| le plus de décors posés dans une salle | `decorsParSalleAuPlus` | 12 décors |
| le plus de feux posés dans une salle | `feuxParSalleAuPlus` | 3 feux |
| le plus de tronçons de muret posés dans une salle | `muretsAuPlus` | 48 tronçons |
| hauteur d'un muret au plus, du côté de la caméra (sud et ouest) | `hauteurDUnMuretCoteCameraAuPlus` | 0,6 m |
| hauteur d'un muret au plus, au nord et à l'est | `hauteurDUnMuretAuPlus` | 1,2 m |
| écart de clarté au moins entre le sol d'un enclos et le champ | `contrasteDuSol` | 1,25 |
| portée de la lumière d'un feu | `porteeDUnFeu` | 6 m |
| intensité de la lumière d'un feu | `intensiteDUnFeu` | 4 |
| hauteur de la lumière d'un feu au-dessus du sol | `hauteurDeLaLumiereDUnFeu` | 0,8 m |
| côté de la boîte d'un tertre, à taille 1 | `gabarits[decor:tertre].cote` | 3 m |
| hauteur de la boîte d'un tertre, à taille 1 | `gabarits[decor:tertre].hauteur` | 1 m |
| épaisseur de la boîte d'un tertre, à taille 1 | `gabarits[decor:tertre].epaisseur` | 3 m |
| côté de la boîte d'un feu funéraire, à taille 1 | `gabarits[decor:feu-funeraire].cote` | 1 m |
| hauteur de la boîte d'un feu funéraire, à taille 1 | `gabarits[decor:feu-funeraire].hauteur` | 0,3 m |
| épaisseur de la boîte d'un feu funéraire, à taille 1 | `gabarits[decor:feu-funeraire].epaisseur` | 1 m |
| côté de la boîte d'une pierre dressée, à taille 1 | `gabarits[decor:pilier-ampli].cote` | 1,2 m |
| hauteur de la boîte d'une pierre dressée, à taille 1 | `gabarits[decor:pilier-ampli].hauteur` | 4 m |
| épaisseur de la boîte d'une pierre dressée, à taille 1 | `gabarits[decor:pilier-ampli].epaisseur` | 1,2 m |
| longueur d'un tronçon de muret, à taille 1 | `gabarits[decor:muret].cote` | 2,6 m |
| hauteur d'un tronçon de muret, à taille 1 | `gabarits[decor:muret].hauteur` | 0,6 m |
| épaisseur d'un tronçon de muret, à taille 1 | `gabarits[decor:muret].epaisseur` | 0,45 m |

### Les réglages du décor

Ces chiffres vivent dans
`unity/Assets/Larsen/Studio/Resources/ReglagesDuDecor.asset`, et un test garde
ce tableau égal à l'asset.

| réglage | champ | valeur |
|---|---|---|
| côté du socle sous un objet du butin | `coteDuSocle` | 0,7 m |
| épaisseur du socle | `epaisseurDuSocle` | 0,08 m |

### Ses preuves

- `ButinDuStudioTests` (`unity/Assets/Larsen/Tests/`), sur la scène d'essai de
  la run, avec des modèles d'essai non cubiques :
  - rouge d'abord : chaque objet du fichier d'objets du jeu, rangé sous
    `objet:<nom>` ou `arme:<nom>`, se pose sur le seuil, sa plus grande
    dimension égale à `tailleDeLObjet`, son centre à `hauteurDeLObjet`, sur un
    socle de `coteDuSocle` × `epaisseurDuSocle` teint de sa rareté. Il n'a
    aucune collision, et le cube est éteint. Une liste d'objets vide est une
    faute, et un modèle déréglé est vu ;
  - sans modèle, la forme simple reste, teinte de sa rareté ;
  - l'échange au seuil montre le modèle de l'objet rendu, ou sa forme simple ;
    la relance ne laisse rien de visible ;
  - à la halte, chaque place de l'étal montre le modèle de son objet ou sa
    forme simple ; l'achat montre le modèle de l'objet laissé ; la porte passée
    ne laisse rien de visible.
- `DecorDuStudioTests`, sur la première scène du build :
  - les portes et le mannequin prennent leur modèle dans la boîte de leur forme
    simple, sans une collision de plus ni de moins ;
  - la porte ouverte n'a aucun rendu allumé, et refermée, elle montre son
    modèle ;
  - le mannequin touché a son modèle blanc, puis l'éclair passé reprend sa
    couleur ;
  - le décor des salles habille chaque place du modèle de sa clé, dans sa
    boîte, sans collision ; les clés vues, places et murets compris, sont les
    quatre clés du décor des salles ; sans modèle, chaque place montre sa forme
    simple, et les portes et le mannequin gardent la leur ;
  - rouge d'abord : avec un modèle non cubique sous `decor:muret`, chaque
    tronçon de muret de la salle du départ porte ce modèle dans sa boîte, dont
    il remplit la longueur et la hauteur, tourné avec lui, posé au sol, sans
    forme simple dessous ni collision ; sans
    modèle, chaque tronçon montre sa forme simple dans sa boîte, dans
    `Lieu/Muret.mat`.
- `EtalDuStudioTests` : le modèle de l'étal tient dans l'emprise du plateau,
  sous le bas des objets ; il suit la taille du plateau et se retire avec lui.
- `SonDeLInterfaceTests` : choisir une autre ligne puis valider sonne deux
  fois, et rechoisir la même ligne ne sonne pas. Chaque relance des écrans de
  mort et de fin sonne une fois. Sans `sfx:ui_clic`, rien ne sonne.
- `IntegrationStudioTests` : chaque clé du catalogue livré a un emploi, et le
  catalogue en a au moins une ; des clés inventées sont rendues sans emploi,
  à côté des clés lues du décor (le mannequin, le tertre, le feu, le muret),
  et la phrase se lit au journal. Un catalogue forgé qui range un modèle sous
  `arme:lame-de-brandr` n'a aucune clé sans emploi ; la même clé mal tapée
  (`arme:lame-de-brand`) est dite sans emploi. `LesCinqSonsDuCombatNeSontPasSansEmploi` :
  les clés `sfx:lame`, `sfx:impact_lourd`, `sfx:coup_de_dash`, `sfx:ennemi_touche`
  et `sfx:ennemi_tombe`, livrées, sont des sons que le jeu joue, jamais « sans
  emploi ». Rouge d'abord : le témoin du Studio
  (`Tests/TemoinDuStudio/`, fabriqué par Blender), intégré, porte sur chaque
  rendu une matière à contours rangée dans `Materiaux/`, sa texture embarquée
  pour ton sur sa boule peinte, et le ton du FBX sur sa boule unie ; intégré de
  nouveau, il repeint à contours une matière laissée sur un autre rendu, sans
  qu'elle change de fichier. Une texture embarquée sans extension d'image
  arrête l'intégration, qui la nomme et ne laisse rien derrière elle. Chaque
  modèle du catalogue livré se peint à contours.
- `DecorDesSallesTests` (`unity/Assets/Larsen/Tests/`) :
  - les données livrées n'ont aucune faute : chaque fichier de la run, la
    halte et le boss ont leur décor, et le départ n'en a plus à lui. La salle du
    départ est `serie-1-salle-1`, avec son enclos : la matière de son sol, des
    murets sur ses quatre bords, chacun sous la hauteur permise à son bord. Des
    données forgées sont vues : une salle sans décor, deux salles au même
    arrangement dans un autre ordre, une clé inconnue, une taille à 0, un
    plafond dépassé, un muret sud forgé à taille 2, un muret posé sur une
    place, une salle du départ inconnue ou non réglée, un plafond de murets,
    une hauteur de muret ou une épaisseur à 0, un écart de clarté du sol à 1,
    un enclos sur une salle sans décor, sans matière du sol, en double ou sans
    gabarit de muret ;
  - la salle la plus chargée, celle que la mesure de la cadence impose au
    poseur, a un enclos, puis le plus de places, puis le plus de feux, puis
    vient la première de la donnée ; une salle forgée qui a plus de places ne
    la dépasse pas tant qu'elle garde son enclos, et la dépasse sans lui ;
  - sur la scène d'essai de la run : la salle du départ avant le cercle ; à
    l'entrée dans le cercle, la première salle de la run est la salle du
    départ, et son décor reste celui posé avant, sans être reposé ; chaque
    salle chargée ensuite pose son décor à l'image où elle se charge et retire
    l'ancien (un seul décor dans la scène), la halte, le boss et la relance
    qui rend celui de la salle du départ ; chaque place au sol, à son angle, chaque feu
    avec sa lumière ; une salle sans décor se dit au journal ; une salle
    imposée garde son décor quand la run part dans le cercle ;
  - sur la même scène d'essai, avec les bords et le sol de la première scène
    copiés autour de sa salle : rouge d'abord, entrer dans le cercle garde la
    racine des places, celle des murets, chaque objet posé, chaque tronçon et
    la matière du sol, aucun détruit, et un poseur forcé à reposer la salle
    entre les deux relevés est vu ; avant le cercle, dans le cercle et après la
    relance, les murets couvrent les bords, les rendus des bords sont éteints
    et le sol a la matière de l'enclos ; la salle suivante rallume les bords et
    rend sa matière au sol ; un plafond de murets forgé à un de moins que le
    compte laisse un bord découvert, et la salle se dit au journal ;
  - sur la première scène du build, pour chaque salle : aucune collision, tout
    hors du sol et de ses bords, rien entre la caméra et un point du sol
    jouable où que soit le héros. Un tertre forgé sur le sol, puis un tertre
    forgé haut devant la caméra, sont vus ; ils sont posés sans modèle au
    catalogue, en butte qui monte au haut de sa boîte, et la hauteur rendue du
    tertre haut est mesurée avant que la vue soit jugée (« l'essai ne prouve
    rien » sous 6 m) ;
  - sur la première scène du build, la salle du départ : ses murets couvrent
    chaque bord sur toute sa longueur, bout à bout, la face intérieure sur
    celle du corps, sans mordre sur une porte, sans collision ; du côté de la
    caméra (lu sur l'écart de la caméra au héros), aucun ne monte au-dessus de
    `hauteurDUnMuretCoteCameraAuPlus` ; aucun ne passe entre la caméra et le
    centre du héros, posé en grille de 0,5 m sur le sol réduit aux faces
    intérieures des bords et à son rayon ; du côté de la caméra, le rendu de
    chaque muret tient dans la boîte du corps du bord qu'il habille, jusqu'à sa
    face intérieure. Les rendus des bords s'éteignent,
    leurs corps restent allumés, le sol prend la matière de l'enclos ; la
    halte les rend. Un muret sud forgé à 3 m est vu par la hauteur, par la
    boîte de son bord et par la vue. Il est forgé sans modèle au catalogue (une
    copie de celui de la scène sans `decor:muret`), donc en pavé qui remplit sa
    boîte, et sa hauteur rendue est mesurée avant que les contrôles soient
    jugés : sous la hauteur forgée, l'essai échoue (« l'essai ne prouve rien »).
    Les murets livrés, eux, sont jugés avec le vrai catalogue de la scène ;
  - sur la première scène du build, avec le vrai catalogue de la scène, chaque
    muret de la salle du départ porte le modèle du catalogue et monte, sur
    chaque bord, à 5 cm près de la hauteur que la donnée donne à ce bord (la
    hauteur du gabarit fois la taille du bord) ; le gabarit livré a les
    proportions du modèle à 5 % près (sa longueur et son épaisseur rapportées à
    sa hauteur), et un gabarit aux mesures d'avant, 2 × 0,5 × 0,6 m, est vu ;
    une donnée qui demande au sud des murets plus hauts de 0,3 m que ceux qui
    sont posés est vue, au sud seulement.
- `TraverseeDuLieuTests`, sur la scène d'essai de la run : la run part du cercle
  et va, par ses portes, jusqu'au pied de la porte du boss sans la passer. Dans
  chaque salle, le décor posé est celui du fichier chargé, ses places dans l'ordre
  de la donnée ; le héros, immobile à la place de départ de la première scène du
  build (là où le jeu le ramène après une porte), n'est pas touché avant
  `tempsAvantLePremierCoup` temps après l'ouverture (`tempsAvantLePremierCoupDeLaPremiereSalle`
  dans la première salle de la run, celle que son lieu déclare), puis la salle est nettoyée ;
  la veilleuse ne s'y voit pas. Elle se voit à chaque halte. Chaque passage, relevé
  image par image, est jugé par le juge de `PassageDUnePorteTests` sur
  `tempsDeFermeture` et `tempsDOuverture`. Les salles traversées sont autant que la
  run en compte, les haltes autant que le plan. Rouge d'abord : une traversée vide,
  un poseur à qui l'on impose une autre salle, et chaque faute posée dans une copie
  de la traversée jouée sont vus.
- `LisibiliteDuLieuTests` et la capture `-larsenScenario lieu` : le décor de chaque
  salle, de la halte et du boss, mesuré sur l'image (« La lisibilité du danger »).
- `ReglagesDuDecorTests` : chacun des deux tableaux (« Les réglages du décor »
  et « Le décor des salles », ce dernier avec le côté, la hauteur et
  l'épaisseur de chaque gabarit, muret compris, ses plafonds de murets et
  l'écart de clarté du sol) est égal à son asset, et une valeur fausse ou sans
  nombre, une ligne retirée ou de trop, une valeur d'asset changée ou une
  taille, une épaisseur, un plafond ou une lumière à 0 est vu.
- `CouleurDuDangerTests` : le socle de chaque rareté et les matières des
  modèles d'objets, d'armes et de décor du catalogue livré ne prennent jamais
  la couleur du danger ; un socle de la couleur du danger est vu. Le parcours
  du décor compte les salles posées et échoue s'il en a lu moins qu'il n'y en a
  d'attendues (les fichiers de la run, la halte et le boss), la
  salle manquante nommée ; un parcours privé d'une salle, ou vide, échoue. Il
  lit aussi la neige posée de la même scène : la matière du rendu de ses
  flocons et leur couleur de départ.
- La capture `-larsenScenario premiere-salle`, regardée à l'œil : « 0-avant-le-cercle »,
  la salle du départ avant le cercle, de trois quarts, ses murets sur les quatre
  bords, chaque tronçon à 5 cm près de la hauteur de sa boîte, ses pierres et
  ses feux dans l'image, les bords éteints et le sol de l'enclos (elle échoue
  sinon) ; « a-marques », « b-mi-sortie » et « c-a-plusieurs », le combat ;
  « d-porte-ouverte », la salle nettoyée, la porte ouverte dans le muret nord,
  dans le cadre de la première photo, le décor objet par objet le même qu'avant
  le cercle (elle échoue sinon) ; « e-le-long-du-muret-sud », Brandr à 1 m de
  la face intérieure du bord sud, près du milieu, deux pillards armés de part
  et d'autre de lui, leur zone au sol, par la caméra du jeu : elle échoue si un
  muret passe entre la caméra et le centre de Brandr, si un tronçon du sud
  s'écarte de plus de 5 cm de la hauteur de sa boîte ou la dépasse, ou si le
  bord sud n'a aucun tronçon.
- La capture `-larsenScenario studio-butin`, regardée à l'œil :
  - « a-seuil » : le gilet de cuir brut sur le seuil, devant les portes, sur
    son socle gris de commun ;
  - « b-etal » : le gilet sur l'étal, après l'achat d'une armure, à côté d'un
    objet sans modèle resté un cube teint.

### Ce que le propriétaire essaie manette en main

Il nettoie une salle et regarde ce qui l'attend sur le seuil. Quand c'est le
gilet de cuir brut, il voit un gilet à sangles de fer sur un socle gris ; les
objets que le Studio n'a pas encore modelés restent des cubes teints. Il
l'équipe, et la note sonne comme avant. À la halte, il regarde l'étal : les
objets qui ont leur modèle le montrent. Il dit si la rareté se lit encore d'un
coup d'œil sur le socle, si l'objet se reconnaît à sa taille, et si les
portes, le mannequin et les piliers livrés gênent la lecture du combat. Il
dit aussi si le clic de l'interface s'entend sans gêner le morceau, une fois
le son livré.
