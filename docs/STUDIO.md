# La chaîne secondaire (Studio) — création d'assets par Neon

Larsen dispose de **deux chaînes autonomes et indépendantes** :

| chaîne | harnais & modèle | rôle | issues / branches | fusion |
|---|---|---|---|---|
| **principale** (code) | Claude Code (`fable`, `opus`, `sonnet`, `haiku`) | code du jeu (`coeur/`, `unity/*.cs`, `outils/`) | `lot` / `lot/<n>-<slug>` | auto après CI + relecture |
| **secondaire** (`studio`) | **Antigravity CLI (`agy`) · Gemini 4 Neon (`xhigh`)** + **CTO (Fable)** | **modèles 3D, animations, sons du combat** | `asset` / `asset/<n>-<slug>` | **auto après import Unity + validation CTO (Fable)** |

Les deux chaînes ne partagent ni leurs issues, ni leurs branches, ni leurs
marques (`<!-- atelier ... -->` vs `<!-- studio ... -->`), ni leurs quotas
d'abonnement de production. Un lot de la chaîne principale ignore les issues
`asset` ; la chaîne secondaire ignore les issues `lot` et ne peut jamais
modifier `coeur/` ni la machinerie `atelier/`. Le **CTO (Fable)** relit et
valide les livrables des deux chaînes.

---

## Ce que le Studio fait pendant la finition

Le jeu ne grossit plus ([CAP.md](../CAP.md), « Rien de neuf avant la tranche
tenue ») : le Studio finit une tranche, dans l'univers que
[la vision](VISION.md) décide. Ses consignes (`atelier/studio_consignes.py`)
et la fiche que Neon charge le disent, et un test les garde de l'univers
quitté.

| quoi | ce que le Studio en fait |
|---|---|
| **la vision** | elle fait foi. Une fiche, une recette ou un asset livré qui date de l'univers quitté garde ce à quoi il sert, et reprend sa direction de la vision ; le CTO juge d'après elle, pas d'après la fiche |
| **la tranche** | un asset remplace ou habille ce qui existe : le champ de tertres, Brandr, les trois guerriers morts, le roi de tertre, la veilleuse de feu, l'arme qui tranche, les objets en place. Rien pour un lieu, une arme, un ennemi ou un objet de plus, ni pour ce qui est gelé |
| **les modèles 3D et les animations** | ils viennent de Meshy : des personnages à squelette humanoïde. `modele_3d` vaut `meshy` : les décors, les objets et les armes. `animation` vaut `meshy` : les personnages, livrés dans `unity/Assets/Larsen/Modeles/<id>/` sous le slot `modele:<id>` (voir « Meshy : ce que la chaîne demande »). Tant que `[studio.fournisseurs]` donne `blender` à une catégorie, Neon n'y demande rien : un modèle fait par script serait refait. Une demande déjà ouverte est menée à son terme |
| **les sons du combat** | ils restent au Studio, par synthèse : l'impact, la parade, le dash, le coup reçu, la réussite d'un geste sur le temps, l'ultime, l'interface. Un son livré dans l'univers quitté se refait par une demande neuve sur le même `slot` |
| **la musique** | la chaîne n'en génère pas : le propriétaire produit les morceaux avec Suno. Neon n'en demande pas, et refuse d'en préparer |
| **la couleur du danger** | le danger est vert spectral, lu par le jeu sur `Rendu/Danger.mat` ; la plage `[danger]` de `outils/assets/reglages.toml` en prend la teinte, et un test Python (`outils/assets/tests`) échoue si elle ne contient pas celle de `Danger.mat`. Un asset ne porte pas cette couleur ; la braise et le rouge lui sont permis |

---

## 1. Comment Neon orchestre le studio et comment le CTO valide

**Gemini 4 Neon** en raisonnement très élevé (`antigravity/gemini-4-neon@xhigh`)
est le chef d'orchestre de production ; le **CTO (Fable)** valide chaque asset
intégré avant fusion :

1. **Audit autonome du projet (VPS)** — toutes les 10 minutes sur le VPS
   (`:07, :17, :27, :37, :47, :57`), le pilote `python3 -m atelier studio`
   vérifie la file. S'il reste de la place (`en_attente_max`), Neon relit
   `docs/VISION.md`, `docs/REGLES.md`, `CAP.md`, `unity/Assets/Larsen/`,
   `musique/`, `assets/catalogue.json` et `assets/provenance.json`, puis ouvre
   des issues `asset` sans doublon, dans les bornes de la finition, chacune
   avec son `slot` cible (`heros`, `ennemi:contact`, `sfx:impact`, …).
2. **Conception de la recette (VPS)** — Neon prend une issue `asset` (`pret`),
   travaille dans son worktree `.atelier/chantiers/asset-<n>` sur la branche
   `asset/<n>-<slug>`, et écrit la recette reproductible dans
   `assets/recettes/<id>/` (`spec.json` avec `slot` + script `bpy` Blender ou
   recette audio). Le pilote retire tout chemin interdit, pousse la branche et
   ouvre une PR brouillon.
3. **Production binaire, import automatique Unity et captures en jeu (PC Windows)** —
   pour les catégories qui nécessitent Blender, Git LFS (`.fbx`, `.blend`,
   `.wav`, `.png`), GPU ou Unity (`3d`, `animation`, `musique`, ou tout asset
   marqué `pc`), le pilote déclenche `.github/workflows/asset-pc.yml` sur les
   runners self-hosted du PC (`[self-hosted, Windows, unity]`). Le PC :
   - reprend `master` dans la branche de l'asset. Un conflit limité aux
     registres que tous les assets complètent (`assets/catalogue.json`,
     `assets/provenance.json`, `CatalogueDesAssetsStudio.asset`) se résout
     seul : ils sont pris tels que `master` les porte, et la suite du passage
     y récrit l'entrée de l'asset, dans la même poussée. Tout autre conflit
     annule la fusion, et le compte rendu le dit ;
   - exécute `python -m outils.assets.executer` (Blender 5.2 headless, DSP /
     SuperCollider, `outils/decouper.py`, ou connecteur abonné) ;
   - lance les contrôles déterministes (`python -m outils.assets.verifier`) :
     budget triangles, échelle en mètres, pivot au sol (`Z = 0`), dépliage
     UV, **garde couleur danger ennemi**, audio 48 kHz sans saturation ni
     clics, dérive tempo ≤ 15 ms, licence commerciale et provenance Steam.
     Sans le contenu Git LFS (le checkout de la CI), un WAV n'est qu'un
     pointeur : il est déclaré « NON VÉRIFIÉ », sans faute, et c'est ici, sur
     le PC, qu'il est mesuré ; un pointeur mal formé reste une faute ;
   - lance `Larsen.IntegrationStudio.Integrer` (Unity batchmode) qui génère
     les `.meta`, **bâtit chaque matière du FBX sur le rendu à contours
     `Larsen/AContours`**, celui des personnages (des aplats, une ombre
     franche, un contour) : la texture embarquée par Meshy, écrite dans
     `Textures/`, en est le ton, sinon la couleur du FBX. Chaque matière est
     rangée dans `Materiaux/` à côté du FBX, et passe par
     `CouleurDuDangerTests` ; une intégration refaite repeint les matières
     sans changer leurs fichiers. Une texture embarquée sans extension
     d'image (Unity ne la lirait pas) arrête l'intégration. Elle relie
     enfin l'asset au bon
     `slot` dans `unity/Assets/Larsen/Studio/Resources/CatalogueDesAssetsStudio.asset`
     (lu au lancement du jeu par `HabilleurStudio`) ;
   - joue les tests EditMode dédiés aux assets (`CouleurDuDangerTests`,
     `IntegrationStudioTests`, `AreneTests`, `ProjetTests`) ;
   - photographie le rendu réel dans l'arène Unity URP en plus de l'aperçu
     Blender 3/4 ou forme d'onde : le héros (`studio-heros`), un ennemi
     (`studio-ennemis`), un personnage de `Modeles/` (`studio-personnage`,
     `-larsenModele <id>`), et un décor, un objet ou une arme
     (`decor:`, `objet:`, `arme:`) par `studio-decor`, qui reçoit son slot
     (`-larsenSlot <slot>`) et pose le modèle du catalogue au sol à côté du
     héros, à sa propre taille, pour que son ton et son contour se comparent
     aux siens. Un son n'a pas de photo en jeu ;
   - publie tous les aperçus PNG sur la branche `journal`, commit via Git LFS,
     pousse, passe la PR en prête et pose la marque `pret_relecture_cto`.
4. **Validation par le CTO (Fable, VPS, lecture seule)** — au tour suivant sur
   le VPS, `PiloteStudio` télécharge les aperçus (Blender + capture Unity en
   jeu) dans `.atelier/captures/` et appelle le **CTO (Fable)** en lecture
   seule. Le CTO vérifie la DA et la lisibilité de silhouette, le rendu à
   contours en jeu, l'absence de shader rose ou de couleur danger,
   l'intégration effective dans
   `CatalogueDesAssetsStudio.asset`, et la provenance Steam :
   - **`ACCEPTE`** → la fusion automatique GitHub (`fusion_auto`) est demandée
     pour la révision jugée, et la PR entre dès que ses contrôles exigés sont
     verts (ou la PR attend le propriétaire si
     `validation_proprietaire = true` dans `atelier.toml`). Dès que la PR est
     fusionnée, l'issue passe `livre`, se ferme, et le worktree de l'asset sur
     le VPS est retiré : l'asset apparaît dès le prochain build.
   - **`CORRIGER`** (ou un verdict `ACCEPTE` incohérent avec un constat
     bloquant) → marque `retouche_cto` avec les constats précis.

   **Un asset validé sort toujours seul.** Tant que sa PR est ouverte, chaque
   tour regarde ce qui la retient :
   - *la fusion n'est pas armée* (GitHub l'a refusée) : elle est redemandée ;
   - *la PR est en conflit*, ou sa tête n'est plus la révision jugée : elle
     repasse par le PC, qui reprend `master` et rejoue la recette. Le verdict
     du CTO est reconduit sur la révision rejouée, sans le rappeler, si les
     contrôles du PC passent et si l'asset est relié à Unity comme il l'était ;
     sinon le CTO la relit. Une seule PR validée est remise à jour à la fois :
     les autres attendent qu'elle soit entrée, sans quoi elles se
     retrouveraient en conflit sur les mêmes registres ;
   - *un conflit hors des registres*, que le PC ne résoudrait pas : le pilote
     le dit sur l'issue, et au deuxième tour le CTO tranche (étape 6) ;
   - *la CI est rouge* : la PR n'est pas fusionnée, et l'asset revient à Neon
     avec le journal du contrôle en échec.

   Une fusion déjà armée est retirée avant que la révision jugée change (le
   renvoi au PC, la correction d'une CI rouge, une retouche demandée) :
   GitHub ferait sinon entrer la nouvelle révision dès sa CI verte, sans que
   personne l'ait jugée. Elle est réarmée sur le verdict qui vaut pour elle.

   Un asset validé ne compte plus dans `en_attente_max` : il n'empêche pas
   l'audit d'ouvrir la suite.
5. **Boucle de correction automatique et priorité au propriétaire** — après un
   `echec_controle` PC, un `retouche_cto` du CTO ou un commentaire du
   propriétaire sur la PR, Neon **reprend sa même conversation**
   (`agy --conversation <id>`) pour corriger la recette (jusqu'à
   `corrections_max`, sinon l'asset passe en `bloque`). La parole du
   propriétaire sur une PR passe toujours devant, mais rien ne l'attend.
6. **Un asset bloqué passe au CTO** — quand Neon s'arrête, que les
   corrections sont épuisées ou que la validation échoue deux fois, le CTO
   (Fable, lecture seule) décide au tour suivant : `relancer` avec une
   consigne pour Neon (au plus `deblocages_max` fois, le compte de corrections
   repart de zéro), `attendre` que le code du jeu soit réparé (il regarde de
   nouveau six heures plus tard), ou `abandonner` (issue et PR fermées). Avant
   chaque passage, la branche de l'asset reprend `master` : une réparation du
   jeu atteint les tests Unity que le PC joue. Un asset bloqué occupe sa place
   dans `en_attente_max`, pour que l'audit n'en ouvre pas d'autres.
7. **Un quota épuisé fait attendre, sans marteler** — quand `agy` ou `claude`
   refuse un appel pour quota, plus aucun asset ne l'appelle dans ce tour. Le
   pilote le dit une fois sur l'issue de l'asset, avec l'heure avant laquelle
   il ne rappellera pas l'outil : celle que l'outil annonce (« Resets in
   2h30m »), six heures au plus, une heure s'il ne dit rien. Les tours
   suivants lisent cette marque avant tout appel.
8. **Un audit qui ne demande rien n'est pas reposé** — quand Neon répond
   qu'il n'a aucun asset à demander, le pilote le dit sur la dernière demande
   d'asset, ouverte ou fermée (l'audit n'a pas d'issue à lui), avec
   l'empreinte de la consigne posée. Tant que cette consigne ne change pas,
   elle n'est pas reposée avant vingt-quatre heures ; dès qu'elle change (un
   fournisseur dans `atelier.toml`, la file des assets, les fichiers du jeu),
   Neon est rappelé au tour suivant. `python3 -m atelier studio --auditer`
   passe devant cette attente. Sans asset en cours, un refus de quota de
   l'audit se dit au même endroit.
9. **Une attente du PC qui dure ne retient pas le Studio** — quand le PC
   répond qu'il attend (un outil absent ou déconnecté, des crédits épuisés,
   une création Meshy restée sans réponse, un chantier occupé), le passage
   est renvoyé au bout d'un quart d'heure, puis d'un délai doublé à chaque
   attente de suite, jamais plus de deux heures (`PiloteStudio`,
   `DELAI_RENVOI_ATTENTE`, `DELAI_RENVOI_ATTENTE_MAX`). Toute avancée de
   l'asset remet ce compte à zéro. Au-delà de trois heures sans avancer
   (`ATTENTE_LONGUE`) :
   - l'attente se dit une fois sur la PR, avec sa dernière raison (marque
     `attente_longue`, qui ne change pas l'état de l'asset) ;
   - le journal du matin la redit au propriétaire tant qu'elle dure, en mots
     simples, avec le lien vers le détail. Le PC écrit sous son compte : ses
     commentaires ne lui arrivent pas en notification ;
   - l'asset ne compte plus dans la capacité du PC : la demande suivante le
     prend. Il reste en cours et repart seul au premier passage qui aboutit.

---

## 2. Outils retenus et maîtrise des coûts (abonnements vs API)

Tous les réglages et seuils vivent dans [`atelier.toml`](../atelier.toml)
(`[studio]`) et [`outils/assets/reglages.toml`](../outils/assets/reglages.toml).

### Ce qui est branché aujourd'hui : 0 € (100 % local, droits commerciaux propres)

| domaine | outil branché | où | droits & déclaration Steam |
|---|---|---|---|
| **3D & animations** | **Blender 5.2 LTS** (`--background --python`), pour les seules demandes déjà ouvertes : les modèles de la tranche viennent de Meshy, branché ci-dessous | PC | 100 % procédural (`bpy`), aucun modèle IA génératif, libre de droits |
| **SFX (sons)** | **Synthèse Python** (`numpy`/`scipy`/`soundfile`, 48 kHz + variations) et **SuperCollider** (`sclang`) | VPS / PC | 100 % procédural, aucun modèle IA génératif |
| **Musique** | aucun : la chaîne n'en génère pas. Le propriétaire produit les morceaux avec Suno et les dépose ; `outils/decouper.py` les découpe et vérifie leur tempo | PC | les droits tiennent aux morceaux créés et téléchargés pendant l'abonnement ; un morceau généré se déclare sur Steam |

### Connecteurs par abonnement plafonné (activables en 1 ligne dans `atelier.toml`)

Plutôt que des API facturées à l'appel sans plafond, seuls des outils à
**abonnement mensuel fixe dont le CLI/MCP consomme les crédits de
l'abonnement** sont branchés :

| domaine | outil abonné | coût mensuel | pourquoi celui-ci (et qui est écarté) |
|---|---|---|---|
| **Orchestrateur** | **Google AI Pro** (Antigravity CLI `agy` · `gemini-4-neon-xhigh`) | ~20 $/mois (quota 5 h + hebdomadaire) | Piloté sans clé API (`GEMINI_API_KEY` / `GOOGLE_API_KEY` / `AGY_ADC_AUTH` retirées, `useG1Credits: false`). Aucune facturation à l'unité. |
| **3D + squelette et gestes** | **Meshy** Pro ou plus (CLI officiel `meshy-cli`) | à partir de 20 $/mois (environ 1 000 crédits) | **Branché pour `modele_3d`.** L'API exige Pro ou plus et consomme les crédits de l'abonnement ; la formule payante donne la licence d'usage commercial. Ce que la chaîne demande et ce que ça coûte : ci-dessous. *Tripo CLI est écarté pour l'automatisation car il impose des crédits API séparés hors abonnement Studio.* |
| **SFX + Musique** | **ElevenLabs** (Starter ~6 $/mois ou Creator ~22 $/mois) | 6 à 22 $/mois (crédits inclus) | Un seul abonnement couvre **Sound Effects v2** (0,5–22 s) et **Eleven Music v2.5** (licence commerciale jeu indépendant < 500 k\$ de revenus), avec serveur MCP officiel (`elevenlabs-mcp`). Les forfaits gratuits sont refusés par le contrôleur. |
| **Musique (assisté)** | **Suno Pro** (dépôt guidé dans `musique/depot/`) | 8 à 10 $/mois | Droits commerciaux sur les titres générés sous forfait Pro/Premier. Les consignes d'un morceau (genre, tempo, structure, couches) s'écrivent en mode direct avec le propriétaire, pas par Neon ; dès qu'il dépose l'audio, la chaîne découpe et vérifie le tempo via `outils/decouper.py`. |

**Outils explicitement interdits** (bloqués par `outils/assets/provenance.py` et la CI) :
- **Udio** : CGU non commerciales et téléchargements coupés ;
- tout **forfait gratuit cloud** (`free`, `gratuit`, `trial`, `essai`) sur un générateur IA cloud (droits commerciaux absents).

### Activer un connecteur abonné

1. Dans [`atelier.toml`](../atelier.toml), section `[studio.fournisseurs]`,
   changer la ligne voulue (`modele_3d = "meshy"`, `animation = "meshy"`
   pour les personnages à squelette, `son = "elevenlabs"`). Neon lit ces
   lignes à chaque audit : la catégorie s'ouvre d'elle-même.
2. Connecter l'outil sur le PC, dans la session ouverte où tournent les
   runners (jamais de clé dans git) :
   - Meshy : `npm install -g meshy-cli`, puis `meshy auth login` (la
     connexion se renouvelle seule à chaque appel). Une clé d'API
     (meshy.ai/settings/api) peut la remplacer : `meshy auth login --with-key`,
     ou `~/.atelier/meshy.token` ;
   - ElevenLabs : `~/.atelier/elevenlabs.token` (mode 600).
3. Vérifier : `py -m atelier studio-veille` dit si Meshy répond, connecté,
   et combien de crédits restent.
4. Optionnel pour un usage interactif MCP : copier
   [`.agents/mcp_config.example.json`](../.agents/mcp_config.example.json)
   vers `~/.gemini/antigravity-cli/mcp_config.json`. La chaîne n'en a pas
   besoin.

### Meshy : ce que la chaîne demande, et ce que ça coûte

Tout se règle dans `[meshy]` de
[`outils/assets/reglages.toml`](../outils/assets/reglages.toml).

- **La qualité.** Le modèle complet (Meshy 7.5), remaillé en triangles à
  90 % du budget de sa classe (`[trois_d]`) : le maillage garde le détail du
  modèle, et Blender n'a rien à décimer. Une texture `meshy-7` en 2K, sans
  cartes de métal ni de rugosité.
- **Le style.** Chaque texture reçoit `style_texture` : peinte à la main, en
  aplats et en traits d'encre, dans la palette de la vision, jamais en vert
  lumineux. Il ne nomme aucun autre jeu. Une recette peut y ajouter sa
  `consigne_texture`, 800 caractères au plus en tout.
- **Les personnages** (`heros`, `ennemi`, `boss`) se génèrent bras écartés
  (`a-pose`), pour que le squelette s'y pose, un squelette `mixamo`
  (`squelette`), qu'Unity reconnaît en humanoïde. Une recette d'animation
  nomme ses gestes : `actions_meshy` associe chaque geste (`repos`, `course`,
  …) à l'identifiant entier de son clip dans la bibliothèque de Meshy, repris
  de [`outils/assets/gestes_meshy.toml`](../outils/assets/gestes_meshy.toml)
  (les neuf gestes du héros, les sept d'un ennemi, et ce que chaque clip tient
  mal : la bibliothèque n'a ni esquive sur place, ni étourdissement). Les
  consignes de Neon lui donnent cette table ; elle n'invente aucun
  identifiant.
- **Le chemin d'un personnage.** Il est livré dans
  `unity/Assets/Larsen/Modeles/<id>/` : son corps `<id>.fbx` tel que Meshy
  l'a riggé (Blender n'en tire que le rapport et l'aperçu : un réexport
  pourrait changer le squelette que ses gestes attendent), un
  `<id>@<geste>.fbx` par geste, et `provenance.txt`. Son slot est
  `modele:<id>` : `IntegrationStudio` l'importe en humanoïde sur le rendu à
  contours (`ImportDesModeles`), extrait la texture de son corps dans
  `Textures/`, et mesure son calage (`calage.txt`, `MesureDuCalage`, seuils
  dans `Modeles/ReglagesDeLaMesure.asset`) : la course au glissement de ses
  pieds, le coup autour du pic de vitesse de la main droite, la garde à la
  hauteur des mains. La capture `studio-personnage` le pose dans l'arène,
  jouant son coup, et refuse un corps sans avatar humanoïde ou resté blanc.
  Il n'entre pas au catalogue : le jeu le prend quand `ReglagesDesModeles`
  nomme son dossier, ce que fait la chaîne principale, et le contrôle des
  modèles exige alors les gestes, le calage et l'arme de son rôle. Chaque
  geste embarque le maillage et la texture : un personnage pèse une
  quarantaine de Mo en LFS.
- **Le coût.** Le devis entier d'un asset (modèle, squelette, gestes) est
  tiré de la grille de prix de `[meshy]` et refusé au-delà de
  `credits_meshy_max_par_asset` avant la première dépense : un décor coûte
  30 crédits, un personnage avec ses neuf gestes 62. Le solde est lu avant
  chaque tâche (insuffisant : l'asset attend le renouvellement) et après (la
  dépense mesurée entre dans le rapport de la PR).
- **Rien ne se paie deux fois.** Les fichiers bruts de Meshy restent dans le
  chantier du PC (`assets/recettes/<id>/meshy/`, hors de git) : une demande
  identique reprend le modèle déjà rendu. Chaque tâche porte un
  `--operation-id` tiré de sa demande : rejouée, le CLI rend la tâche déjà
  créée au lieu d'en payer une autre.
- **Qui doit agir.** Un outil absent, une connexion expirée, des crédits
  épuisés ou un réseau coupé font attendre l'asset sans essai compté, de
  plus en plus loin, et au-delà de trois heures il laisse le PC à la
  demande suivante (section 1, point 9). Une
  demande refusée par Meshy, une tâche ratée ou un devis trop cher sont des
  fautes de la recette : Neon la corrige.
- **Sous Windows**, la chaîne lance le binaire natif que le paquet npm
  embarque, jamais le script `meshy.cmd` : `cmd.exe` relirait le texte d'une
  recette comme des commandes. `MESHY_BIN` peut le désigner.

---

## 3. Séparation VPS / PC et règles Antigravity

- **VPS Linux** (machine principale) :
  - cron `jour.sh` appelle `tour.sh studio` toutes les 10 min (`:x7`), sans
    collision avec le pilote principal (minutes paires), la démo (`:x3`), la
    veille (`06:45`) ni le journal (`07:15`) ;
  - lance `agy -p "@.atelier/consigne-studio.md …" --model gemini-4-neon-xhigh --effort xhigh --output-format stream-json --mode plan|accept-edits` avec `stdin` fermé et sans aucune clé API Gemini/Google ;
  - n'utilise jamais `--agent <personnalisé>` (contourne le bug de quota 4×
    d'`agy` 1.5.x) : Neon charge naturellement
    [`.agents/skills/larsen-studio-orchestrateur/SKILL.md`](../.agents/skills/larsen-studio-orchestrateur/SKILL.md) ;
  - n'exécute pas Blender et ne committe pas de gros binaires (le VPS n'a
    pas `git-lfs`).
- **PC Windows** (runners existants `pc-larsen` / `pc-larsen-2`) :
  - exécute `asset-pc.yml` dans le chantier dédié `.atelier/chantiers/asset-pc` ;
  - héberge Blender 5.2 LTS, Git LFS, Unity 6 et un éventuel GPU (`ACE-Step 1.5`) ;
  - respecte la variable GitHub Actions `PC_ACTIF = non` (pause PC) et
    `STUDIO_ACTIF = non` (pause complète de la chaîne secondaire).

---

## 4. Mise en route (une seule fois par machine)

### Sur le VPS (compte `hermes`)

```bash
cd ~/Larsen
bash atelier/crons/installer_studio.sh
# Connexion OAuth Google AI Pro (une seule fois, ouvre une URL d'authentification) :
agy
# Vérifier l'installation et sonder Neon :
python3 -m atelier studio-veille
python3 -m atelier studio-sonde
# Simulation sans rien modifier sur GitHub :
python3 -m atelier studio --a-sec
```

### Sur le PC Windows (`D:\Larsen`)

```cmd
pc\Installer_Studio.cmd
```

Le script vérifie `git-lfs`, installe **Blender LTS** via `winget` si absent,
installe les dépendances audio Python (`outils/requirements.txt`), et contrôle
l'environnement via `py -m atelier studio-veille`.

### Mettre en pause ou relancer

- **Mettre en pause la chaîne secondaire seule** : dans GitHub → Settings →
  Variables → Actions, poser `STUDIO_ACTIF = non` (ou `actif = false` dans
  `[studio]` d'`atelier.toml`). La chaîne de code continue normalement.
- **Tout mettre en pause** : la fenêtre `pc\Disponibilite.cmd` bascule
  `CHAINE_ACTIVE`, `STUDIO_ACTIF` et `PC_ACTIF`, une par une ou toutes
  ensemble.
- **Lancer un audit ou un asset précis à la main** :
  ```bash
  python3 -m atelier studio --auditer
  python3 -m atelier studio --asset 42
  python3 -m outils.assets.verifier --racine .
  ```
