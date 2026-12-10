"""GitHub, par `gh` : lire l'état d'un lot, faire les gestes du pilote.

C'est le seul module qui parle à GitHub. Il lit toujours en JSON (le `gh`
2.45 du VPS échoue sans `--json` sur plusieurs commandes) et il reçoit son exécuteur : les tests lui donnent un
faux GitHub, le pilote le vrai.
"""

from __future__ import annotations

import json
import re
import subprocess
import time
from typing import Any, Callable, Iterable

# Les contrôles que la protection de master exige. Une PR est verte quand
# chacun l'est sur sa révision courante ; un contrôle absent n'est pas vert.
CONTROLES_EXIGES = ("tests", "gitleaks")
# Le contrôle exigé qui agrège un workflow, et ce workflow : `tests` ne naît
# qu'une fois tous les travaux de `tests.yml` finis, et il est rouge dès que
# l'un l'est. Un travail de ce workflow déjà rouge le rend donc rouge
# d'avance : le meneur du lot doit le savoir sans attendre la fin du workflow.
AGREGATS = {"tests": "tests"}

# La variable d'Actions du dépôt qui met le PC en pause pour la chaîne : « non »
# l'arrête, tout le reste (absente comprise) la laisse travailler. Le
# propriétaire la bascule dans GitHub (Settings → Secrets and variables →
# Actions → Variables) ou par la fenêtre `pc\Disponibilite.cmd`.
VARIABLE_PC = "PC_ACTIF"
# La même chose pour toute la chaîne principale : sur « non », un tour du
# pilote ne fait rien (ni lot neuf, ni pas d'un lot en cours, ni palier) ; un
# agent déjà parti finit le sien. La chaîne secondaire a la sienne,
# `STUDIO_ACTIF` (atelier/studio.py).
VARIABLE_CHAINE = "CHAINE_ACTIVE"
# Et pour le testeur seul : sur « non », le build figé d'une étape n'est plus
# envoyé au testeur, et la note de démo part sans son passage.
VARIABLE_TESTEUR = "TESTEUR_ACTIF"

Executeur = Callable[[list[str], str | None], tuple[int, str, str]]

# Ce que `gh` écrit quand GitHub ou le réseau a flanché : la même lecture,
# rejouée un instant plus tard, passe.
_PANNE_PASSAGERE = re.compile(
    r"HTTP 5\d\d|status code: 5\d\d|Bad Gateway|Gateway Time-?out|Service Unavailable|"
    r"connection reset|connection refused|i/o timeout|TLS handshake timeout|unexpected EOF|"
    r"error connecting to|no such host|GraphQL: Something went wrong", re.I)
# Les attentes, en secondes, avant de rejouer une lecture tombée. Une écriture
# ne se rejoue jamais à l'aveugle : GitHub a pu la faire avant de répondre par
# une erreur, et la rejouer poserait un commentaire ou une issue en double.
# Seul un commentaire se repose, après avoir relu qu'il n'y est pas.
PAUSES_D_UNE_LECTURE = (3, 15)
dormir = time.sleep


class GitHubErreur(RuntimeError):
    pass


def du_proprietaire(commentaires: list[dict] | None, proprietaire: str) -> list[dict]:
    """Les commentaires écrits sous le compte du propriétaire, dans leur ordre.

    Le pilote écrit sous ce compte, et ses marques portent l'état d'un lot.
    Le dépôt est public : n'importe quel compte y commente, et une marque
    écrite par un autre passerait pour celle du pilote, son texte pour l'avis
    d'un rôle. Un commentaire sans auteur lisible n'est pas du propriétaire."""
    attendu = proprietaire.strip().lower()
    return [c for c in commentaires or []
            if ((c.get("author") or {}).get("login") or "").strip().lower() == attendu]


def du_depot(prs: list[dict] | None) -> list[dict]:
    """Les PR dont la branche vit dans ce dépôt.

    Une PR ouverte depuis une fourche peut porter le nom de la branche d'un
    lot sans en être le travail : le pilote ne la suit pas, ne la commente
    pas et ne la fusionne pas. Une PR dont la provenance n'est pas dite n'est
    pas du dépôt."""
    return [p for p in prs or [] if p.get("isCrossRepository") is False]


def executer(argv: list[str], entree: str | None) -> tuple[int, str, str]:
    fini = subprocess.run(argv, input=entree, capture_output=True, text=True,
                          encoding="utf-8", errors="replace", timeout=120)
    return fini.returncode, fini.stdout, fini.stderr


class GitHub:
    def __init__(self, depot: str, executeur: Executeur = executer, proprietaire: str = ""):
        self.depot = depot
        self._executer = executeur
        self.proprietaire = proprietaire

    @classmethod
    def du_projet(cls, projet) -> "GitHub":
        """Le client du dépôt d'un projet, qui sait quel compte y commande."""
        return cls(projet.depot, proprietaire=projet.proprietaire)

    # --------------------------------------------------------------- bas
    def gh(self, *args: str, entree: str | None = None) -> str:
        code, out, err = self._executer(["gh", *args], entree)
        if code != 0:
            raise GitHubErreur(f"gh {' '.join(args[:3])} : {(err or out).strip()[:400]}")
        return out

    def lire(self, *args: str) -> str:
        """Une commande `gh` qui ne fait que lire. Une panne passagère de
        GitHub (502, 504, réseau coupé) ne la fait pas tomber du premier
        coup : elle est rejouée après chaque pause de `PAUSES_D_UNE_LECTURE`.
        Tout autre refus (404, droit qui manque) tombe tout de suite."""
        for pause in PAUSES_D_UNE_LECTURE:
            try:
                return self.gh(*args)
            except GitHubErreur as e:
                if not _PANNE_PASSAGERE.search(str(e)):
                    raise
            dormir(pause)
        return self.gh(*args)

    def json(self, *args: str) -> Any:
        """Une lecture, rendue en objet ; rien ne s'écrit par ici."""
        sortie = self.lire(*args)
        return json.loads(sortie) if sortie.strip() else None

    def _sans_les_autres_comptes(self, objet: dict | None) -> dict | None:
        """L'issue ou la PR, avec les seuls commentaires du propriétaire. Sans
        propriétaire déclaré, rien ne dit lesquels sont de la chaîne : la
        lecture échoue plutôt que de tout croire ou de tout perdre."""
        if not objet or "comments" not in objet:
            return objet
        if not self.proprietaire.strip():
            raise GitHubErreur("aucun propriétaire déclaré : impossible de dire quels commentaires "
                               f"de {self.depot} viennent de la chaîne")
        return dict(objet, comments=du_proprietaire(objet["comments"], self.proprietaire))

    # ------------------------------------------------------------ issues
    def issues(self, etat: str = "open") -> list[dict]:
        return self.json("issue", "list", "-R", self.depot, "--state", etat, "--limit", "500",
                         "--json", "number,title,body,labels,milestone,state,createdAt,closedAt") or []

    def issue(self, numero: int) -> dict:
        return self._sans_les_autres_comptes(self.json(
            "issue", "view", str(numero), "-R", self.depot, "--json",
            "number,title,body,labels,milestone,state,comments,url,createdAt"))

    def creer_issue(self, titre: str, corps: str, etiquettes: Iterable[str] = (),
                    jalon: str | None = None) -> int:
        argv = ["issue", "create", "-R", self.depot, "--title", titre, "--body-file", "-"]
        for e in etiquettes:
            argv += ["--label", e]
        if jalon:
            argv += ["--milestone", jalon]
        url = self.gh(*argv, entree=corps).strip().splitlines()[-1]
        return int(url.rstrip("/").rsplit("/", 1)[-1])

    def commenter_issue(self, numero: int, texte: str) -> None:
        self._commenter("issue", numero, texte)

    def _commenter(self, quoi: str, numero: int, texte: str) -> None:
        """Pose un commentaire sur une issue ou une PR. Il porte la marque
        d'un passage : le perdre sur une panne passagère ferait rejouer le
        passage entier. Après une telle panne, le fil est relu : le
        commentaire n'est reposé que s'il n'y est pas."""
        for pause in (*PAUSES_D_UNE_LECTURE, None):
            try:
                self.gh(quoi, "comment", str(numero), "-R", self.depot, "--body-file", "-", entree=texte)
                return
            except GitHubErreur as e:
                if pause is None or not _PANNE_PASSAGERE.search(str(e)):
                    raise
            dormir(pause)
            if self._deja_dit(quoi, numero, texte):
                return

    def _deja_dit(self, quoi: str, numero: int, texte: str) -> bool:
        """Ce texte est-il déjà dans le fil, aux blancs près ?"""
        fil = (self.json(quoi, "view", str(numero), "-R", self.depot, "--json", "comments") or {}).get("comments") or []
        attendu = "".join(texte.split())
        return any("".join((c.get("body") or "").split()) == attendu for c in fil[-10:])

    def corps_de(self, numero: int, texte: str) -> None:
        self.gh("api", "-X", "PATCH", f"repos/{self.depot}/issues/{numero}", "--input", "-",
                entree=json.dumps({"body": texte}))

    def epingler(self, numero: int) -> None:
        self.gh("issue", "pin", str(numero), "-R", self.depot)

    def desepingler(self, numero: int) -> None:
        self.gh("issue", "unpin", str(numero), "-R", self.depot)

    def etiqueter(self, numero: int, ajouter: Iterable[str] = (), retirer: Iterable[str] = ()) -> None:
        argv = ["issue", "edit", str(numero), "-R", self.depot]
        ajouter, retirer = list(ajouter), list(retirer)
        if ajouter:
            argv += ["--add-label", ",".join(ajouter)]
        if retirer:
            argv += ["--remove-label", ",".join(retirer)]
        if ajouter or retirer:
            self.gh(*argv)

    def jalon_de(self, numero: int, titre_jalon: str) -> None:
        self.gh("issue", "edit", str(numero), "-R", self.depot, "--milestone", titre_jalon)

    def sortir_du_jalon(self, numero: int) -> None:
        # Par l'API : `gh issue edit --remove-milestone` n'existe pas dans le
        # gh 2.45 du VPS (chaque tour du pilote s'arrêtait là).
        self.gh("api", "-X", "PATCH", f"repos/{self.depot}/issues/{numero}", "--input", "-",
                entree=json.dumps({"milestone": None}))

    def fermer_issue(self, numero: int, commentaire: str | None = None, *, abandon: bool = False) -> None:
        argv = ["issue", "close", str(numero), "-R", self.depot,
                "--reason", "not planned" if abandon else "completed"]
        if commentaire:
            argv += ["--comment", commentaire]
        self.gh(*argv)

    # ----------------------------------------------------------- jalons
    def jalons(self) -> list[dict]:
        return self.json("api", f"repos/{self.depot}/milestones?state=all&per_page=100") or []

    def fermer_jalon(self, numero: int) -> None:
        self.gh("api", "-X", "PATCH", f"repos/{self.depot}/milestones/{numero}", "-f", "state=closed")

    def creer_jalon(self, titre: str) -> None:
        self.gh("api", "-X", "POST", f"repos/{self.depot}/milestones", "-f", f"title={titre}")

    def renommer_jalon(self, numero: int, titre: str) -> None:
        self.gh("api", "-X", "PATCH", f"repos/{self.depot}/milestones/{numero}", "-f", f"title={titre}")

    # --------------------------------------------------------------- PR
    def pr_de_branche(self, branche: str) -> dict | None:
        prs = du_depot(self.json("pr", "list", "-R", self.depot, "--head", branche, "--state", "all", "--json",
                                 "number,state,isDraft,headRefOid,url,title,mergedAt,isCrossRepository"))
        ouvertes = [p for p in prs if p["state"] == "OPEN"]
        return (ouvertes or sorted(prs, key=lambda p: p["number"], reverse=True) or [None])[0]

    def pr(self, numero: int) -> dict:
        return self._sans_les_autres_comptes(self.json(
            "pr", "view", str(numero), "-R", self.depot, "--json",
            "number,state,isDraft,headRefName,headRefOid,mergeable,comments,"
            "statusCheckRollup,url,title,body,autoMergeRequest,mergedAt"))

    def prs_ouvertes(self) -> list[dict]:
        return du_depot(self.json("pr", "list", "-R", self.depot, "--state", "open", "--limit", "100",
                                  "--json", "number,headRefName,isDraft,title,url,isCrossRepository"))

    def dernieres_fusions(self, prefixe: str, combien: int = 6) -> list[dict]:
        """Les dernières PR fusionnées dont la branche commence par
        `prefixe`, de la plus récente à la plus ancienne, avec les
        commentaires du propriétaire : c'est là que se lit ce qu'un lot
        fusionné a laissé derrière lui."""
        prs = du_depot(self.json("pr", "list", "-R", self.depot, "--state", "merged", "--search", f"head:{prefixe}",
                                 "--limit", str(combien),
                                 "--json", "number,mergedAt,headRefName,comments,isCrossRepository"))
        siennes = [self._sans_les_autres_comptes(p) for p in prs if (p.get("headRefName") or "").startswith(prefixe)]
        return sorted(siennes, key=lambda p: p.get("mergedAt") or "", reverse=True)

    def creer_pr(self, branche: str, base: str, titre: str, corps: str, *, brouillon: bool = True) -> int:
        argv = ["pr", "create", "-R", self.depot, "--base", base, "--head", branche,
                "--title", titre, "--body-file", "-"]
        if brouillon:
            argv.append("--draft")
        url = self.gh(*argv, entree=corps).strip().splitlines()[-1]
        return int(url.rstrip("/").rsplit("/", 1)[-1])

    def corps_de_pr(self, numero: int, texte: str) -> None:
        # Par l'API : `gh pr edit` lit les « Projects (classic) », que GitHub
        # refuse désormais ; le gh 2.45 du VPS y échoue.
        self.gh("api", "-X", "PATCH", f"repos/{self.depot}/pulls/{numero}", "--input", "-",
                entree=json.dumps({"body": texte}))

    def pr_prete(self, numero: int) -> None:
        self.gh("pr", "ready", str(numero), "-R", self.depot)

    def commenter_pr(self, numero: int, texte: str) -> None:
        self._commenter("pr", numero, texte)

    def fusion_auto(self, numero: int, tete: str | None = None) -> None:
        """Fusion (squash) dès que les contrôles exigés sont verts, de la
        révision `tete` seulement : celle que le relecteur a jugée.

        Une PR déjà fusionnable refuse l'auto-fusion (« clean status » : le
        pilote échouait à chaque tour).
        On la fusionne alors tout de suite : c'est ce que l'auto-fusion aurait
        fait, et la protection de master s'applique pareil."""
        garde = ["--match-head-commit", tete] if tete else []
        try:
            self.gh("pr", "merge", str(numero), "-R", self.depot, "--auto", "--squash", *garde)
        except GitHubErreur as e:
            if "clean status" not in str(e):
                raise
            self.gh("pr", "merge", str(numero), "-R", self.depot, "--squash", *garde)

    def desarmer_fusion(self, numero: int) -> None:
        """Retire la fusion automatique d'une PR. GitHub ne la garde pas pour
        la révision jugée seulement : armée, elle fait entrer toute révision
        poussée ensuite dès que ses contrôles sont verts."""
        self.gh("pr", "merge", str(numero), "-R", self.depot, "--disable-auto")

    def fermer_pr(self, numero: int, commentaire: str) -> None:
        self.gh("pr", "close", str(numero), "-R", self.depot, "--comment", commentaire)

    # --------------------------------------------------------- variables
    def variable(self, nom: str) -> str | None:
        """La valeur d'une variable d'Actions du dépôt, `None` si elle n'existe pas."""
        try:
            lue = self.json("api", f"repos/{self.depot}/actions/variables/{nom}")
        except GitHubErreur as e:
            if "404" in str(e) or "Not Found" in str(e):
                return None
            raise
        return lue.get("value") if isinstance(lue, dict) else None

    def pc_actif(self) -> bool:
        """Le PC travaille-t-il pour la chaîne ? Oui, sauf si `PC_ACTIF` vaut
        « non ». Une variable illisible (jeton sans droit de lecture, GitHub
        qui ne répond pas) ne met jamais le PC en pause : la pause se pose,
        elle ne s'invente pas."""
        return self.interrupteur(VARIABLE_PC)

    def chaine_active(self) -> bool:
        """La chaîne principale tourne-t-elle ? Oui, sauf si `CHAINE_ACTIVE`
        vaut « non », lue comme `PC_ACTIF`."""
        return self.interrupteur(VARIABLE_CHAINE)

    def testeur_actif(self) -> bool:
        """Le testeur joue-t-il le build d'une étape ? Oui, sauf si
        `TESTEUR_ACTIF` vaut « non »."""
        return self.interrupteur(VARIABLE_TESTEUR)

    def interrupteur(self, nom: str) -> bool:
        """Une variable d'Actions qui met en pause : seul « non » arrête, et une
        variable illisible laisse travailler."""
        try:
            valeur = self.variable(nom)
        except GitHubErreur:
            return True
        return (valeur or "").strip().lower() != "non"

    # --------------------------------------------------------------- CI
    def dernier_run(self, workflow: str, branche: str) -> dict | None:
        runs = self.json("run", "list", "-R", self.depot, "--workflow", workflow, "--branch", branche,
                         "--limit", "1", "--json", "status,conclusion,headSha,databaseId,url,event") or []
        return runs[0] if runs else None

    def run_lance(self, workflow: str, depuis: str) -> dict | None:
        """Le run le plus récent de `workflow` lancé à la main
        (`workflow_dispatch`) depuis l'instant `depuis` (ISO, UTC) ; None tant
        que GitHub ne le montre pas."""
        runs = self.json("run", "list", "-R", self.depot, "--workflow", workflow, "--event", "workflow_dispatch",
                         "--limit", "5", "--json", "status,conclusion,databaseId,url,createdAt") or []
        recents = [r for r in runs if (r.get("createdAt") or "") >= depuis]
        return max(recents, key=lambda r: r["createdAt"]) if recents else None

    def rejouer_les_echecs(self, run: int) -> None:
        """Rejoue les travaux en échec d'un run fini, et ceux qui les attendent."""
        self.gh("run", "rerun", str(run), "-R", self.depot, "--failed")

    def etapes_du_travail(self, travail: int) -> list[dict]:
        """Les étapes d'un travail de CI, dans l'ordre, chacune avec son nom
        et sa conclusion : c'est là qu'on lit si un travail rouge est tombé en
        se préparant (`lots.panne_d_infrastructure`)."""
        return self.json("api", f"repos/{self.depot}/actions/jobs/{travail}", "--jq",
                         "[.steps[] | {name, conclusion}]") or []

    def travaux_du_run(self, run: int) -> list[dict]:
        """Les travaux du dernier essai d'un run : leur numéro, leur nom, leur
        conclusion, l'instant où ils ont fini et leurs étapes. Un travail
        rouge sans étape n'a jamais démarré (`lots.jamais_partis`)."""
        return self.json("api", f"repos/{self.depot}/actions/runs/{run}/jobs?per_page=100", "--jq",
                         "[.jobs[] | {id, nom: .name, conclusion, fini: .completed_at, "
                         "etapes: [.steps[]? | {name, conclusion}]}]") or []

    def refus_du_travail(self, travail: int) -> str:
        """Ce que GitHub dit d'un travail qu'il n'a pas démarré : la première
        annotation de son contrôle. « » quand il n'en dit rien, ou que
        l'annotation ne se lit pas : elle éclaire, elle ne décide de rien."""
        try:
            return self.lire("api", f"repos/{self.depot}/check-runs/{travail}/annotations", "--jq",
                             '.[0].message // ""').strip()
        except GitHubErreur:
            return ""

    def base_de_fusion(self, base: str, tete: str) -> str:
        """Le commit de `base` d'où part la révision `tete`."""
        return self.lire("api", f"repos/{self.depot}/compare/{base}...{tete}", "--jq",
                         ".merge_base_commit.sha").strip()

    def travaux_du_commit(self, reference: str) -> dict[str, str]:
        """L'état de chaque travail de CI d'un commit (ou de la tête d'une
        branche) : vert, rouge ou attente. Un travail rejoué se lit à son
        passage le plus récent ; un travail annulé n'a rien dit, il n'est
        pas rouge."""
        bruts = self.json("api", f"repos/{self.depot}/commits/{reference}/check-runs?per_page=100", "--jq",
                          "[.check_runs[] | {name, status, conclusion, started_at}]") or []
        vus: dict[str, tuple[str, str]] = {}
        for c in bruts:
            if c.get("status") != "completed":
                etat = "attente"
            elif c.get("conclusion") in ("failure", "timed_out"):
                etat = "rouge"
            elif c.get("conclusion") in ("success", "neutral", "skipped"):
                etat = "vert"
            else:
                continue
            date = c.get("started_at") or ""
            if c["name"] not in vus or date >= vus[c["name"]][1]:
                vus[c["name"]] = (etat, date)
        return {nom: etat for nom, (etat, _) in vus.items()}

    def fichiers_de_pr(self, numero: int) -> list[str]:
        return [f["path"] for f in (self.json("pr", "view", str(numero), "-R", self.depot, "--json", "files")
                                    or {}).get("files") or []]

    def lancer_workflow(self, workflow: str, reference: str, champs: dict[str, str]) -> None:
        argv = ["workflow", "run", workflow, "-R", self.depot, "--ref", reference]
        for cle, valeur in champs.items():
            argv += ["-f", f"{cle}={valeur}"]
        self.gh(*argv)


def _controles(pr: dict) -> dict[str, dict[str, str]]:
    """Chaque contrôle de la révision courante de la PR, à son dernier
    passage : son état (`attente`, `vert`, `rouge`), la date où il est parti,
    son workflow et l'adresse de son travail."""
    vus: dict[str, dict[str, str]] = {}
    for c in pr.get("statusCheckRollup") or []:
        nom = c.get("name") or c.get("context") or ""
        if c.get("__typename") == "StatusContext":
            etat = {"SUCCESS": "vert", "PENDING": "attente", "EXPECTED": "attente"}.get(c.get("state", ""), "rouge")
        elif c.get("status") != "COMPLETED":
            etat = "attente"
        else:
            etat = "vert" if c.get("conclusion") in ("SUCCESS", "NEUTRAL", "SKIPPED") else "rouge"
        # Un même nom revient quand un travail est rejoué : c'est le passage
        # le plus récent qui dit l'état, pas le premier ni le pire.
        date = c.get("startedAt") or c.get("completedAt") or ""
        if nom not in vus or date >= vus[nom]["date"]:
            vus[nom] = {"etat": etat, "date": date, "workflow": c.get("workflowName") or "",
                        "adresse": c.get("detailsUrl") or ""}
    return vus


def controles_de_la_pr(pr: dict) -> dict[str, dict[str, str]]:
    """Tous les contrôles de la révision courante de la PR, quel que soit leur
    workflow, comme `_controles` les décrit."""
    return _controles(pr)


def travaux(pr: dict, workflow: str) -> dict[str, dict[str, str]]:
    """Les travaux d'un workflow sur la révision courante de la PR, comme
    `_controles` les décrit."""
    return {nom: c for nom, c in _controles(pr).items() if c["workflow"] == workflow}


def etat_des_controles(pr: dict, exiges: Iterable[str] = CONTROLES_EXIGES,
                       agregats: dict[str, str] = AGREGATS) -> tuple[str, dict[str, str]]:
    """`attente`, `vert` ou `rouge`, sur la révision courante de la PR.

    Un contrôle exigé absent retient (attente), il ne passe pas ; un travail
    rouge du workflow qu'il agrège le rend rouge sans attendre les autres.
    """
    controles = _controles(pr)
    vus = {nom: c["etat"] for nom, c in controles.items()}
    workflows = {nom: c["workflow"] for nom, c in controles.items()}
    exiges = list(exiges)
    etats = [vus.get(nom, "attente") for nom in exiges]
    agreges = {agregats[nom] for nom in exiges if nom in agregats}
    if "rouge" in etats or any(etat == "rouge" and workflows[nom] in agreges for nom, etat in vus.items()):
        return "rouge", vus
    if "attente" in etats:
        return "attente", vus
    return "vert", vus
