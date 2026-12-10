# atelier — la chaîne

Ce que la chaîne fait, en une page : [docs/WORKFLOW.md](../docs/WORKFLOW.md).
Elle ne se change qu'en mode direct. Chaque mécanisme qu'on y ajoute répond
à un défaut mesuré, et se retire quand le défaut a disparu.

## Les règles de la zone

- **L'état se dérive de GitHub** : les étiquettes de l'issue, la PR, et les
  marques `<!-- atelier {…} -->` dans les commentaires. Rien ne se garde
  ailleurs ; un tour interrompu reprend où les faits disent qu'on en est.
- **Ce qui se décide se décide dans `lots.py`, en fonction pure** ; le
  pilote fait les gestes.
- **Un agent édite des fichiers ou rend un texte.** Le pilote seul commit,
  pousse, commente et fusionne : un avis ne peut pas être falsifié par celui
  qui le donne.
- **Personne ne répond (quota, session, outil qui ne démarre pas) : le lot
  attend**, sans essai compté. Ce n'est jamais un échec.
- **Une panne passagère se rejoue ; une écriture, jamais à l'aveugle.** Un
  `fetch`, une poussée ou une lecture de GitHub que le réseau ou une 502/504
  fait tomber sont rejoués deux fois avant de se dire. Un commentaire n'est
  reposé qu'après avoir relu qu'il n'y est pas ; rien d'autre ne s'écrit deux
  fois. Une révision enregistrée dont la poussée est tombée reste dans son
  chantier (`refs/worktree/a-pousser`) et repart au passage suivant : seule
  celle que le pilote y a notée, jamais un commit fait par un agent.
- **Une CI que GitHub n'a pas démarrée n'a rien dit** : un travail rouge
  sans aucune étape (un paiement tombé, une panne du service). Le lot attend
  sans essai compté ni blocage, master n'ouvre aucune réparation, et le run
  est rejoué tous les quarts d'heure (`lots.jamais_partis`).
- **Master se lit aussi sous Unity**, que la CI ne joue pas : sur le verdict
  du dernier lot fusionné que le PC a regardé (`lots.unity_de_master`).
  Rouge, il ouvre une réparation urgente, une par ensemble de tests en
  échec (`lots.cle_du_rouge_d_unity`). Une réparation que le CTO a laissée
  au propriétaire ne retient pas la suivante.
- **Chaque appel laisse son coût et sa trace**, même coupé par son délai :
  la sortie de l'agent s'écrit dans un fichier au fil de l'eau
  (`~/.atelier/appels/`), et sa mesure entre dans la marque du commentaire
  que le pilote pose : le coût d'un lot se relève sur GitHub. Une session
  reprise rend son coût depuis son premier appel : `journal.couts_par_appel`
  en tire celui de chaque appel.
- **Chaque rôle rend un objet dont le harnais vérifie la forme**
  (`consignes.SCHEMA_*`) : rien ne se lit par expression régulière dans un
  texte libre.
- **Un agent ne lance ni la suite entière ni une simulation longue** :
  `garde_commandes.py` les refuse avant qu'elles partent, et aucune tâche ne
  tourne en arrière-plan (`CLAUDE_CODE_DISABLE_BACKGROUND_TASKS`).
- **Un agent ne tourne jamais avec une clé d'API dans son environnement** :
  elle ferait basculer la facture de l'abonnement vers l'unité. Jamais
  `--bare` non plus : il ne chargerait pas les règles du dépôt.
- **Un secret ne passe ni par l'argv ni par un journal.**
- **Seul le compte du propriétaire commande** (`[projet].proprietaire`). Le
  dépôt est public : ce qu'un autre compte écrit sur une issue ou une PR
  n'est ni une réponse, ni une consigne, ni un « oui », ni une marque, et
  n'arrive jamais à un agent. `github.py` ne rend que les commentaires du
  propriétaire (`du_proprietaire`) : c'est le seul endroit où ils se lisent.
  Le pilote écrit sous le même compte : tout commentaire qu'il pose sur une
  issue porte une marque, sinon il serait lu comme la parole du propriétaire.
- **Une PR venue d'une fourche n'est jamais celle d'un lot**, même sous le
  nom de sa branche : le pilote ne la voit pas (`github.du_depot`). Aucun
  workflow des runners du PC ne part sur `pull_request`, et le dépôt exige
  l'approbation du propriétaire avant tout workflow d'une fourche.
- **Le testeur ne sait que ce qu'un joueur sait.** Il tourne hors du dépôt
  (`~/.atelier/testeur/<passage>`), avec deux outils, et `garde_testeur.py`
  refuse tout appel qui n'est ni son outil de jeu, écrit comme sa consigne
  l'écrit, ni la lecture de son dossier. Sa promesse ne porte ni « ce que je
  vois à la démo » ni la règle du jeu. Ce qui lui donnerait le chemin
  (une touche, un nom de bouton, une coordonnée) n'entre jamais dans sa
  consigne.
- **Son verdict se recalcule** (`testeur.verdict_qui_pese`) : la chaîne ne
  garde que le plus dur de ce qu'il dit et de ce que son récit impose, et
  une réussite sans photo ne compte pas. Ses repères d'histoire
  (`reperes.md`) et son outil vivent ici, hors de portée d'un lot.

## Les tests

- `python3 -m pytest atelier/tests -q` : un GitHub en mémoire et des agents
  dictés, aucun quota dépensé.
- **Un test n'écrit jamais dans le vrai `~/.atelier`** : il reçoit son
  journal et ses verrous dans un dossier temporaire.
- **Sur le PC**, lancer pytest avec `PYTHONUTF8=1`, `--basetemp=<dossier>`
  et `-p no:cacheprovider`. Les verrous y tiennent par `msvcrt`, sous Linux
  par `flock` : leurs tests se jouent sur les deux.

## Les machines

- **Le pilote tourne sur le VPS**, sous l'utilisateur `hermes`
  (`ssh hermes-boost`), depuis `~/Larsen` resté sur master. Le cron appelle
  `crons/repartiteur.sh` chaque minute ; le profil actif est
  `~/.atelier/etat/profil` (`jour`, `arret`), qu'on change par
  `crons/atelier-boucle jour` ou `arret`.
- **Ses journaux** : `~/.atelier/logs/pilote.log` (un bloc par tour),
  `~/.atelier/journal.jsonl` (un fait par ligne). « RIEN » : aucun lot à
  prendre.
- **Le VPS n'a que deux processeurs** : deux lots au plus, et jamais la
  suite entière du jeu pendant qu'un agent travaille.
- **Le `gh` du VPS est ancien** (2.45) : toujours lire en JSON (`--json`).
- **Le PC ne travaille qu'allumé.** Le pilote lui envoie un passage par
  `workflow_dispatch` (`lot-pc.yml`) ; le runner répond toujours sur la PR,
  par un compte rendu ou une attente, et une attente est renvoyée au bout
  d'un quart d'heure. La variable `PC_ACTIF = non` le met en pause sans que
  ce soit une panne ; `CHAINE_ACTIVE = non` met tout le pilote et la démo en
  pause (« RIEN — chaîne en pause »), `STUDIO_ACTIF = non` le studio, `TESTEUR_ACTIF = non` le testeur (la
  démo part sans lui). La fenêtre
  `pc\Disponibilite.cmd` les bascule.
- **Le PC mène `[machines] pc` lots Unity à la fois, un par chantier**
  (`.atelier/chantiers/pc`, `pc-2`…). Le pilote nomme le chantier à l'envoi
  (la marque `envoye` le porte) et le lot le garde. Un chantier ne porte
  qu'un passage à la fois (verrou `chantier-<nom>`), et les passages se
  partagent les verrous `git` et `captures`. Le PC a deux runners
  (`pc-larsen`, `pc-larsen-2`), un par lot ; chaque chantier a sa copie du
  code de la chaîne (`.atelier/pilote-<chantier>`), et le build de la nuit
  son propre chantier (`.atelier/chantiers/build`) : aucun travail ne
  remet sur master un dossier où un autre travaille.
- **`sonde-pc.yml` lancée deux fois de suite sonde les deux runners** :
  chacun en prend une, et le nom du runner se lit sur le travail.
- **Une session d'agent ne se reprend que sur sa machine, dans le dossier
  du lot** : un lot ne change ni de machine ni de chantier en cours de route.
- **La démo ne suit pas la semaine** : le cron regarde toutes les dix
  minutes (`demo`), et fait à chaque regard le pas que les marques de
  l'issue de l'étape disent venu : figer le build, envoyer le testeur, le
  renvoyer, poser la note. Le tour suivant fait proposer la suite au CTO,
  et le suivant l'ouvre sans attendre le propriétaire (`[testeur] ouvre`) :
  sur le verdict du testeur, ou sans lui s'il n'a pas pu jouer. Après
  `refus_max` « non tenue » de suite, le CTO tranche et propose l'étape
  suivante plutôt qu'une correction de plus.
- **La démo ne s'arrête sur personne.** Un build figé qui manque est relancé
  une fois, puis la note part sans lui et le dit. Deux passages du testeur
  sans récit prouvé, arrêtés en route compris, et elle part sans lui. Un CTO
  qui ne rend pas la suite est rappelé au tour suivant, puis d'heure en
  heure, sans que le propriétaire ait à écrire.
- **Le testeur joue dans la session ouverte du propriétaire**, la seule où
  le jeu a un écran : un runner en service n'a pas de bureau. `testeur-pc.yml`
  démarre la tâche planifiée « LarsenTesteur » (`pc\Installer_Testeur.cmd`,
  une fois, sans élévation), qui lance `pc\Testeur.cmd` sans fenêtre. Le
  passage guette l'écran trois quarts d'heure, joue, et répond toujours sur
  l'issue : son rapport, ou une attente.
- **L'écran est au propriétaire** : `jouer_le_build.ps1` ne lance rien tant
  qu'il est au clavier (dix minutes sans entrée), qu'une application tient
  tout l'écran, que la session est verrouillée ou que le jeu tourne déjà ; il
  n'envoie aucun geste hors de la fenêtre du jeu, et s'arrête dès qu'une
  autre main touche la souris.

## Les pièges

- **Le pilote prend le plus petit numéro prêt.** Pour imposer un ordre,
  écrire « Dépend de : #n » dans l'issue.
- **Un lot attend aussi les morceaux d'un lot découpé** : pour savoir ce qui
  retient un lot, calculer `lots.bloquantes` avec les issues fermées.
- **Un lot bloqué sort de l'étape** quand le CTO l'a reporté, l'a laissé au
  propriétaire, ou a échoué deux fois à décider (`lots.attend_la_demo`) :
  lui et les lots qui l'attendent (`lots.retenus_par`) ne retiennent plus la
  démo. Un échec du CTO ne vaut pas décision : il est rappelé.
- **Une fusion automatique armée vaut pour toute révision poussée ensuite**,
  pas pour la seule révision jugée : avant de laisser changer la révision
  d'un asset validé, le Studio la retire (`github.desarmer_fusion`) et ne la
  réarme que sur un verdict qui vaut pour la nouvelle.
- **L'audit du Studio n'a pas d'issue** : ce qui le retient (un quota vide,
  une consigne à laquelle Neon a déjà répondu qu'il n'avait rien à demander)
  se lit et s'écrit sur la dernière demande d'asset, ouverte ou fermée
  (`studio.audit_deja_rendu`). Une marque d'audit n'est jamais l'état de
  l'asset qui la porte (`studio.HORS_ETAT`).
- **La branche `journal` se pousse après un `fetch`** : sans lui, une image
  publiée entre-temps par l'autre machine fait refuser la poussée.
- **Windows compte les gestes du testeur comme des entrées** : sans la
  mémoire de sa propre main (`%TEMP%\larsen-testeur-main.txt`), l'outil se
  prend pour le propriétaire et refuse de relancer le jeu.
- **Une fenêtre lancée par une tâche de fond ne vient pas devant** : l'outil
  s'attache à la file d'entrée de la fenêtre qui y est, puis presse Alt.
- **`pc\Testeur.cmd --sonde`** dit si l'écran est libre sans rien lancer ;
  `gh workflow run testeur-pc.yml -f sonde=oui` le dit par le chemin de la
  chaîne, du runner jusqu'à la session ouverte.
