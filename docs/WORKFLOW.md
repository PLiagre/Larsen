# La chaîne — l'étape, les rôles, le chemin d'un lot

La chaîne fait le travail d'une étape sans le propriétaire. Un pilote en
Python (`python3 -m atelier tour`, sur le VPS, presque chaque minute) relit
GitHub, fait avancer chaque lot d'un pas, et lance au plus un agent par
tour ; plusieurs tours tournent ensemble, un par lot en cours. Le PC Windows
fait tourner Unity quand il est allumé. Tout l'état vit sur GitHub : un tour
interrompu ne perd rien.

Elle vient de Forge, copiée puis adaptée. Ce qui change ici : **le testeur
ne juge que les écrans, et la suite s'ouvre sans attendre personne**, qu'il
ait joué ou non. Un combat en temps réel et le son ne se
jugent pas geste par geste ; le propriétaire les juge manette en main.

## L'étape

Une étape de [CAP.md](../CAP.md) se compte en jours. Elle a son issue
épinglée (« Palier n ») et son jalon.

| quand | qui | quoi |
|---|---|---|
| **l'ouverture** | la chaîne | ouvre l'étape proposée par le CTO au tour suivant, sans attendre le propriétaire : les lots sont ouverts, et la chaîne part dans la minute. Les lots que le CTO avait sortis de l'étape précédente sont fermés |
| **l'étape** | la chaîne | fait les lots, tous ceux qui sont prêts à la fois : deux sur le VPS, deux sur le PC. Un lot n'attend que ce qu'il écrit dans « Dépend de » |
| **chaque matin** | le lecteur | écrit le suivi quotidien sans terme technique (nouvelles fonctionnalités livrées, en préparation, retours du testeur, choix pris par le CTO depuis hier, avancement dans le temps de la feuille de route) et met à jour l'issue permanente « Suivi de la feuille de route » |
| **le dernier lot fermé** | le PC | fige un build de l'étape. Un lot que le CTO a reporté, laissé au propriétaire ou n'a pas pu débloquer, et les lots qui l'attendent, ne retiennent pas ce build : la note de démo les dit arrêtés |
| **le build figé** | le testeur | joue les écrans qui se jouent sans réflexes, s'il y en a, et pose son rapport sur l'issue. Il informe ; il ne décide de rien |
| **ensuite** | le CTO | une note d'une page sur l'issue : quoi essayer, ce qui marche, ce qui manque. Puis la suite proposée, sur la même issue : ce qui corrige si le testeur dit l'étape non tenue, l'étape suivante sinon. Après deux « non tenue » de suite, il tranche et passe à l'étape suivante, avec les défauts qui restent |
| **quand il veut** | le propriétaire | joue le build figé, manette en main. Ce qu'il écrit fait reproposer la suite, qui s'ouvre ensuite seule ; son « oui » l'ouvre tout de suite |

Pendant une étape, aucune question n'attend le propriétaire. Le CTO prend le
choix réversible, le note dans « à revoir à la démo », et le lot continue.
Seuls l'irréversible, l'argent et les droits lui arrivent tout de suite : le
lot est bloqué, et l'issue le dit. Une question ouverte de
[VISION.md](VISION.md) n'est pas un choix réversible : elle lui revient.

Une retouche sentie en jouant (une durée, une force, une fenêtre du temps)
ne passe pas par un lot : le propriétaire ouvre une session en mode direct,
et elle entre dans la journée ([AGENTS.md](../AGENTS.md), section 2).

## Les rôles

Leur modèle, leur effort et leur délai sont une ligne chacun dans
[`atelier.toml`](../atelier.toml) ; `python3 -m atelier agents` les affiche.

| rôle | modèle | quand il est appelé | ce qu'il rend |
|---|---|---|---|
| **le CTO** | Fable, lecture seule | une étape sans lot ouvert (sa note de démo, puis la suite) ; une parole du propriétaire sur l'issue de l'étape ; un lot bloqué ; un désaccord entre le chef et le relecteur ; un lot qui touche le cœur du jeu, à relire après le relecteur ; master rouge | des fiches ; une décision avec ses raisons et ses bornes ; un verdict ; la note de démo |
| **le chef de lot** | Opus | à la prise du lot, puis à chaque étape et à chaque correction, **dans la même session** | un plan en étapes, puis du code et un compte rendu par étape |
| **le développeur** | Sonnet | par le chef, dans sa session, pour une tâche bornée ; ou à la place du chef pour un lot simple | des fichiers, et un compte rendu d'une ligne au chef |
| **le relecteur** | Opus, autre session, lecture seule | quand la CI est verte, sur tout lot | un verdict structuré : `ACCEPTE` ou `CORRIGER`, ses constats, la promesse au joueur tenue ou non, les tests changés justifiés ou non |
| **le lecteur** | Haiku, lecture seule | une CI rouge ; chaque matin | le résumé d'un journal de CI ; le journal du matin |
| **le testeur** | Opus, sur le PC, par l'écran seul | une étape qui n'a plus de lot ouvert, quand son build est figé | un récit des écrans qu'il a pu jouer, prouvé par ses photos : ce qui fonctionne et ce qui ne fonctionne pas. Ce qui demande de se battre est « non joué » et ne compte ni pour ni contre ; ce que le joueur découvre en jouant n'est pas un défaut, et ne devient jamais un texte de plus à l'écran |

Le lecteur ne juge jamais. Le CTO ne code jamais. Le chef ne relit jamais son
propre lot. Le développeur ne décide jamais d'une règle du jeu. Le testeur
ne lit jamais le code.

## Le chemin d'un lot

```
 la fiche        le CTO écrit l'issue : ce que je joue de plus, ce que je vois
    │            à la démo, la règle du jeu, les preuves, la piste
    ▼
 le plan         le chef de lot ouvre sa session, lit la fiche et le code, et
    │            rend son plan en étapes ; le pilote ouvre la PR, le plan dedans
    ▼
 les étapes      la session est reprise pour chaque étape : le chef code le
    │            difficile, confie les tâches bornées au développeur, joue les
    │            tests de ce qu'il touche ; le pilote enregistre, pousse, coche
    ▼
 la CI           verte : relecture. Rouge : le lecteur résume le journal, la
    │            session du chef reprend avec ce résumé et corrige
    ▼
 la relecture    une autre session, en lecture seule, rend son verdict
    │            CORRIGER : la session du chef reprend avec les constats
    │            ACCEPTE d'un lot qui touche le cœur du jeu : le CTO le
    │            relit à son tour, avec la relecture du relecteur
    ▼
 la fusion       ACCEPTE et CI verte : la PR entre seule, l'issue est livrée
```

- **Un lot = une issue = une session = une PR.** L'issue porte l'étiquette
  `lot`, son état (`pret`, `en-cours`, `bloque`, `livre`), sa piste
  (`combat`, `musique`, `butin`, `interface`), `pc` s'il demande Unity, et le
  jalon GitHub de son étape.
- **Le plan vit dans la PR**, pas dans un fichier du dépôt.
- **Les tests avant la poussée.** Chaque étape joue les tests de ce qu'elle
  touche, jamais la suite entière. Unity ne tourne que sur le PC : pour un
  lot `pc`, le passage du PC joue ses tests EditMode et photographie son
  scénario de capture. Le relecteur n'a pas Unity : il reçoit le verdict du
  PC en entier, avec les tests déjà rouges avant le lot, et un test que le
  lot rend rouge est un constat bloquant.
- **Les tests changés se disent**, avec la règle du jeu qui a changé.
- **Le pilote fait les gestes** : commit, poussée, PR, commentaire,
  étiquette, fusion. Il retire tout changement d'un lot sur les chemins
  interdits.
- **Master rouge se répare seul.** Une CI rouge sur `master`, ou des tests
  EditMode rouges au dernier lot fusionné qu'Unity a regardé (la CI ne joue
  pas Unity), font écrire au CTO la fiche d'un lot de réparation, pris avant
  tout autre : une par rouge. Un travail que GitHub n'a pas démarré (un
  paiement tombé, une panne du service) n'est pas un rouge : il est rejoué
  tous les quarts d'heure, sans réparation, sans essai compté ni blocage.

## Les machines

- **Le VPS** (deux processeurs) : le pilote, les lots du cœur (C# sans
  Unity) et des outils en Python, deux à la fois au plus.
- **Le PC** : Unity, deux lots à la fois, chacun dans son chantier
  (`.atelier/chantiers/pc` et `pc-2`) et sur son runner (`pc-larsen`,
  `pc-larsen-2`). Chaque passage est envoyé par `workflow_dispatch`
  (`lot-pc.yml`) et répond toujours sur la PR. `PC_ACTIF = non` met le PC en
  pause.
- **Les pauses** : trois variables d'Actions du dépôt, où seul « non »
  arrête. `CHAINE_ACTIVE` met toute la chaîne principale en pause (un tour
  du pilote ne fait plus rien ; un agent déjà parti finit le sien),
  `STUDIO_ACTIF` la chaîne secondaire, `TESTEUR_ACTIF` le testeur (la note
  de démo part sans son passage), `PC_ACTIF` le PC. Elles se basculent
  dans GitHub, ou par la fenêtre `pc\Disponibilite.cmd`, qui a aussi un
  bouton « tout mettre en pause ».
- **L'écran du PC** : le testeur passe par `testeur-pc.yml`, qui démarre la
  tâche planifiée « LarsenTesteur » dans la session ouverte du propriétaire.
  Il ne lance rien tant que celui-ci est au clavier.
- **L'abonnement** borne le tout. Quand une fenêtre est pleine, les lots
  attendent sa remise à zéro ; rien n'échoue.

## La chaîne secondaire (Studio)

Une deuxième chaîne autonome (`python3 -m atelier studio`, réveillée toutes
les dix minutes sur le VPS aux minutes `:x7`) produit les **assets 3D,
animations, sons et musiques** sous la direction de **Gemini 4 Neon**
(`antigravity/gemini-4-neon@xhigh`). Elle travaille sur des issues `asset` et
des PR `asset/<n>-<slug>` totalement séparées des lots de code, délègue
Blender, Git LFS et le GPU au PC via `asset-pc.yml`, et **fusionne seule** un
asset que le CTO (Fable) a validé, dès que sa CI est verte. Rien n'y attend
le propriétaire : ce qu'il écrit sur une PR passe devant, et un asset arrêté
va au CTO. Le détail : [docs/STUDIO.md](STUDIO.md).

Le détail de chaque mécanisme, et ses pièges : [atelier/CLAUDE.md](../atelier/CLAUDE.md).
