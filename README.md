# Larsen

**Hades × Diablo sur scène** : un action roguelite musical où le combat se
joue au tempo, et où le butin change ce qu'on joue et ce qu'on entend.

« Larsen » est un nom de travail : l'effet Larsen, le hurlement d'un ampli
qui s'emballe. Le jeu vise une démo Steam, sur PC et Steam Deck, en solo.

| pour savoir | lire |
|---|---|
| où en est le jeu (fonctionnalités, avance sur la feuille de route, choix du CTO) | [SUIVI.md](SUIVI.md) et le suivi quotidien sur GitHub |
| ce que le jeu doit devenir, ce qui est décidé et ce qui ne l'est pas | [docs/VISION.md](docs/VISION.md) |
| où on va, dans quel ordre, et ce qui reste à mettre en place | [CAP.md](CAP.md) |
| ce que le jeu fait, règle par règle | [docs/REGLES.md](docs/REGLES.md) |
| les règles du dépôt, en une page | [AGENTS.md](AGENTS.md) |
| l'étape, les rôles, le chemin d'un lot | [docs/WORKFLOW.md](docs/WORKFLOW.md) |
| tester | [CLAUDE.md](CLAUDE.md) |

## Comment le travail avance

Le dépôt reprend la chaîne d'agents de Forge, copiée et adaptée.

- **La chaîne** fait le travail d'une étape, comptée en jours : un chef de
  lot conçoit et construit chaque lot dans une seule session ; un relecteur
  qui ne l'a pas écrit rend son verdict, et `ACCEPTE` fusionne tout seul.
  Les lots avancent ensemble, deux par machine. Le dernier lot fermé, le PC
  fige un build, le CTO pose sa note et propose l'étape suivante ; le
  propriétaire joue manette en main, et seul son « oui » l'ouvre.
- **Le mode direct** sert à réparer, à retoucher ce que le propriétaire
  vient de sentir en jouant, et à changer la chaîne : une branche
  `direct/<sujet>`, une PR, fusion automatique sur CI verte.

## Le dépôt

| dossier | ce qu'il contient |
|---|---|
| `docs/` | la vision, les règles du jeu, le workflow, les étapes préparées |
| `atelier/` | la chaîne d'agents : le pilote, les rôles, le journal |
| `pc/` | les lanceurs Windows de la chaîne |
| `coeur/` | les règles du jeu en C# sans Unity : l'horloge du morceau ; ses tests et la console du relevé |
| `unity/` | le projet Unity : le jeu, ses tests EditMode, la capture et le build |
| `SUIVI.md` · `docs/suivi/` | le suivi d'avancement fonctionnel dans le temps et les choix du CTO (sans jargon technique) |
| `CAP.md` · `AGENTS.md` · `CLAUDE.md` · `atelier.toml` | le cap, les règles, le branchement de la chaîne |

Le dossier des outils en Python (`outils/`) n'existe pas encore : son lot le
pose.
