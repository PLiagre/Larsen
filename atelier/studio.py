"""La chaîne secondaire (Studio) : création d'assets dirigée par Neon.

Architecture miroir de `atelier/lots.py` + `atelier/pilote.py`, totalement
découplée des lots de code et des quotas Claude Code :
- issues GitHub dédiées (étiquette `asset`, états `pret`, `en-cours`,
  `en-attente-validation`, `bloque`, `livre`, catégories `3d`, `animation`,
  `son`, `musique`, `pc` quand Blender / LFS / GPU / Unity est requis) ;
- marques invisibles `<!-- studio {...} -->` (aucune collision avec
  `<!-- atelier {...} -->`) ;
- chef d'orchestre unique : Gemini 4 Neon (`xhigh`) sur Antigravity CLI (`agy`) ;
- VPS pour l'audit du projet, la conception des recettes et les appels cloud ;
  PC Windows (`asset-pc.yml`) pour Blender 5.2, Git LFS binaire, GPU et Unity ;
- livraison par PR dédiée (`asset/<n>-<slug>`) **en attente de validation
  visuelle/audio du propriétaire** avant toute fusion.
"""

from __future__ import annotations

from dataclasses import dataclass
from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
import re
from typing import Iterable

from . import agents as agents_mod
from . import lots, studio_consignes
from .depot import Depot, DepotErreur
from .github import GitHub, GitHubErreur
from .projet import Projet, Studio
from .verrous import AucunVerrou

ETIQUETTE_ASSET = "asset"
ETIQUETTE_PC = "pc"
ETATS_ASSET = ("pret", "en-cours", "en-attente-validation", "bloque", "livre")
WORKFLOW_ASSET_PC = "asset-pc.yml"
CHANTIER_ASSET_PC = "asset-pc"
VARIABLE_STUDIO = "STUDIO_ACTIF"

# États inscrits dans les marques `<!-- studio {...} -->`.
PREPARE = "prepare"
ENVOYE = "envoye"
ATTENTE_PC = "attente"
PRET_VALIDATION = "pret_validation"
ECHEC_CONTROLE = "echec_controle"
RETOUCHE_DEMANDEE = "retouche_demandee"
BLOQUE = "bloque"

_MARQUE = re.compile(r"<!-- studio (\{.*?\}) -->", re.S)
_VALIDATION_OUI = re.compile(
    r"^\s*(?:oui|ok|valid[ée]s?|approuv[ée]s?|go|merge|fusionne[rz]?|lgtm|c'est bon|parfait)\b[.!?\s]*$",
    re.I,
)
SIGNATURE_STUDIO = "\n\n🎨 Généré par la chaîne secondaire de Larsen (Antigravity CLI · Gemini 4 Neon)"


def marque_studio(**champs) -> str:
    """La marque invisible de la chaîne secondaire."""
    return "<!-- studio " + json.dumps(champs, ensure_ascii=False, sort_keys=True).replace("-->", "→") + " -->"


def marques_studio(commentaires: list[dict]) -> list[dict]:
    """Les marques `<!-- studio {...} -->`, dans l'ordre des commentaires."""
    trouvees = []
    for c in commentaires or []:
        for brut in _MARQUE.findall(c.get("body") or ""):
            try:
                trouvees.append(json.loads(brut))
            except json.JSONDecodeError:
                continue
    return trouvees


def sans_marque_studio(texte: str) -> str:
    return _MARQUE.sub("", texte or "").strip()


@dataclass(frozen=True)
class DemandeAsset:
    """Une issue GitHub portée par la chaîne secondaire (`asset`)."""

    numero: int
    titre: str
    corps: str
    etiquettes: tuple[str, ...]
    etat_issue: str = "OPEN"

    @classmethod
    def de(cls, issue: dict) -> "DemandeAsset":
        etiquettes = tuple(e["name"] for e in issue.get("labels") or [])
        return cls(
            numero=issue["number"],
            titre=issue["title"],
            corps=issue.get("body") or "",
            etiquettes=etiquettes,
            etat_issue=str(issue.get("state") or "OPEN"),
        )

    @property
    def est_un_asset(self) -> bool:
        return ETIQUETTE_ASSET in self.etiquettes

    @property
    def etat(self) -> str:
        return next((e for e in ETATS_ASSET if e in self.etiquettes), "pret")

    @property
    def machine(self) -> str:
        return "pc" if ETIQUETTE_PC in self.etiquettes else "vps"

    def categorie(self, categories: Iterable[str]) -> str:
        return next((c for c in categories if c in self.etiquettes), "")

    def slug_recette(self) -> str:
        m = re.search(r"Identifiant\s*:\s*`([a-z0-9][a-z0-9_-]*)`", self.corps, re.I)
        return m.group(1).lower() if m else lots.slug(self.titre, longueur=36)

    def branche(self, prefixe: str) -> str:
        return f"{prefixe}{self.numero}-{lots.slug(self.titre)}"


@dataclass(frozen=True)
class RetourHumain:
    """Un commentaire du propriétaire postérieur à la dernière marque du studio."""

    valide: bool
    texte: str
    horodatage: str


def retour_proprietaire(commentaires: list[dict], proprietaire: str) -> RetourHumain | None:
    """Lit la dernière parole du propriétaire après la dernière marque du studio.
    Seul le compte `proprietaire` commande ; un commentaire portant une marque
    `<!-- studio ... -->` vient du pilote et n'est jamais pris pour sa parole."""
    dernier_humain: dict | None = None
    for c in commentaires or []:
        corps = c.get("body") or ""
        if _MARQUE.search(corps):
            dernier_humain = None
            continue
        auteur = ((c.get("author") or {}).get("login") or "").strip().lower()
        if auteur != proprietaire.strip().lower():
            continue
        texte = corps.strip()
        if texte:
            dernier_humain = c
    if dernier_humain is None:
        return None
    texte = (dernier_humain.get("body") or "").strip()
    return RetourHumain(
        valide=bool(_VALIDATION_OUI.match(texte)),
        texte=texte,
        horodatage=str(dernier_humain.get("createdAt") or ""),
    )


def derniere_session(marques: list[dict]) -> str | None:
    for m in reversed(marques):
        if m.get("session"):
            return str(m["session"])
    return None


def dernier_dossier_recette(marques: list[dict], demande: DemandeAsset, dossier_assets: str) -> str:
    for m in reversed(marques):
        if m.get("recette"):
            return str(m["recette"])
    return f"{dossier_assets}/recettes/{demande.slug_recette()}"


def nombre_corrections(marques: list[dict]) -> int:
    return sum(1 for m in marques if m.get("etat") == ECHEC_CONTROLE)


def _date_iso(texte: str | None) -> datetime | None:
    if not texte:
        return None
    try:
        return datetime.fromisoformat(texte.replace("Z", "+00:00"))
    except ValueError:
        return None


def corps_pr_asset(demande: DemandeAsset, studio: Studio, *, resume: str, dossier_recette: str,
                   note_proprietaire: str = "") -> str:
    categorie = demande.categorie(studio.categories) or "asset"
    note = note_proprietaire.strip() or "Vérifie les aperçus visuels/audio ci-dessous puis fusionne la PR ou réponds `oui`."
    return (
        f"Closes #{demande.numero}\n\n"
        f"Catégorie : `{categorie}` · Machine : `{demande.machine}` · Recette : `{dossier_recette}`\n\n"
        f"## Ce qui est produit\n{resume.strip() or '(en préparation)'}\n\n"
        f"## À vérifier par le propriétaire\n{note}\n\n"
        "> Tant que tu ne valides pas (fusion GitHub ou commentaire `oui`), cette PR ne fusionne jamais seule."
        + SIGNATURE_STUDIO
    )


def studio_actif_sur_github(gh: GitHub) -> bool:
    """La variable Actions `STUDIO_ACTIF = non` met la chaîne secondaire en pause
    sans toucher à la chaîne principale."""
    try:
        valeur = gh.variable(VARIABLE_STUDIO)
    except GitHubErreur:
        return True
    return (valeur or "").strip().lower() != "non"


class PiloteStudio:
    """Pilote d'un tour de la chaîne secondaire (VPS)."""

    DELAI_RENVOI_ATTENTE = timedelta(minutes=15)
    DELAI_SILENCE_PC = timedelta(hours=12)

    def __init__(self, projet: Projet, gh: GitHub, depot: Depot, *, journal: Path,
                 executeur_agents: agents_mod.Executeur = agents_mod.executer,
                 maintenant=None, verrous=None, seul: int | None = None,
                 forcer_audit: bool = False, garder_les_traces: bool = True):
        if projet.studio is None:
            raise ValueError("atelier.toml ne déclare aucune section [studio]")
        self.projet = projet
        self.studio: Studio = projet.studio
        self.gh = gh
        self.depot = depot
        self.executeur_agents = executeur_agents
        self.maintenant = maintenant or (lambda: datetime.now(timezone.utc))
        self.verrous = verrous or AucunVerrou()
        self.journal = Path(journal)
        self.seul = seul
        self.forcer_audit = forcer_audit
        self.garder_les_traces = garder_les_traces
        self.lignes: list[str] = []

    def noter(self, asset: int | str, action: str, detail: str = "", *, mesure: dict | None = None) -> None:
        quand = self.maintenant().isoformat(timespec="seconds")
        entree = {
            "quand": quand, "chaine": "studio", "asset": asset, "action": action,
            "detail": detail, "agent": str(self.studio.chef_orchestre),
        }
        if mesure:
            entree["mesure"] = mesure
        try:
            self.journal.parent.mkdir(parents=True, exist_ok=True)
            with self.journal.open("a", encoding="utf-8") as f:
                f.write(json.dumps(entree, ensure_ascii=False) + "\n")
        except OSError:
            pass
        self.lignes.append(f"asset #{asset} {action}" + (f" — {detail}" if detail else ""))

    def _invoquer_neon(self, appel: agents_mod.Appel, cwd: Path, *, cible: int | str) -> agents_mod.Resultat:
        trace = (agents_mod.nom_de_trace(f"asset-{cible}", "neon", self.maintenant())
                 if self.garder_les_traces else None)
        agent = self.studio.chef_orchestre
        res = agents_mod.invoquer(
            agent, appel, cwd, self.studio.delai,
            executeur=self.executeur_agents, trace=trace,
            place=lambda outil: self.verrous.place(f"outil-{outil}", self.projet.plafond(outil)),
        )
        if res.mesure:
            self.noter(cible, "appel", f"neon : {res.mesure.get('duree', 0)} s", mesure=res.mesure)
        return res

    # --------------------------------------------------------------- tour
    def tour(self) -> list[str]:
        self.lignes = []
        if not self.studio.actif or not studio_actif_sur_github(self.gh):
            self.lignes.append("RIEN — chaîne secondaire en pause")
            return self.lignes

        with self.verrous.tenir("studio-decider"):
            ouvertes, fermees = self._ranger()

        if self.seul is not None:
            ouvertes = [d for d in ouvertes if d.numero == self.seul]

        agent_parti = False
        # 1. Faire avancer les demandes en cours (une invocation par tour au plus).
        for demande in sorted(ouvertes, key=lambda d: d.numero):
            if demande.etat != "en-cours" or agent_parti:
                continue
            verrou = f"asset-{demande.numero}"
            if not self.verrous.prendre(verrou):
                continue
            try:
                demande = DemandeAsset.de(self.gh.issue(demande.numero))
                if demande.etat != "en-cours":
                    continue
                agent_parti = self._avancer(demande)
            except (GitHubErreur, DepotErreur) as e:
                self.noter(demande.numero, "erreur", str(e))
            finally:
                self.verrous.lacher(verrou)

        # 2. Prendre une demande `pret` si capacité disponible.
        if not agent_parti:
            agent_parti = self._prendre_suivante(ouvertes)

        # 3. Audit autonome du projet par Neon si la file a de la place.
        if not agent_parti and (self.seul is None):
            actives = [d for d in ouvertes if d.etat in ("pret", "en-cours", "en-attente-validation")]
            places_libres = self.studio.en_attente_max - len(actives)
            if (places_libres > 0 or self.forcer_audit) and self.verrous.prendre("studio-audit"):
                try:
                    self._auditer_besoins(ouvertes, fermees, max(1, places_libres))
                except (GitHubErreur, DepotErreur) as e:
                    self.noter("audit", "erreur", str(e))
                finally:
                    self.verrous.lacher("studio-audit")

        if not self.lignes:
            self.lignes.append("RIEN")
        return self.lignes

    def _ranger(self) -> tuple[list[DemandeAsset], list[DemandeAsset]]:
        """Relit les issues `asset`, clôt celles dont la PR est fusionnée, et
        traite les réponses du propriétaire sur les PR en attente de validation."""
        ouvertes = [d for d in (DemandeAsset.de(i) for i in self.gh.issues("open")) if d.est_un_asset]
        fermees = [d for d in (DemandeAsset.de(i) for i in self.gh.issues("closed")) if d.est_un_asset]
        restantes: list[DemandeAsset] = []
        for d in ouvertes:
            branche = d.branche(self.studio.prefixe_branche)
            resume_pr = self.gh.pr_de_branche(branche)
            if resume_pr and (resume_pr.get("state") == "MERGED" or resume_pr.get("mergedAt")):
                self.gh.etiqueter(d.numero, ajouter=("livre",), retirer=("pret", "en-cours", "en-attente-validation", "bloque"))
                self.gh.fermer_issue(d.numero, f"Asset livré et validé via la PR #{resume_pr['number']}.")
                self.depot.retirer(f"asset-{d.numero}")
                self.noter(d.numero, "livre", f"PR #{resume_pr['number']} fusionnée")
                fermees.append(d)
                continue
            if d.etat == "en-attente-validation" and resume_pr and resume_pr.get("state") == "OPEN":
                pr = self.gh.pr(resume_pr["number"])
                retour = retour_proprietaire(pr.get("comments") or [], self.projet.proprietaire)
                if retour is not None:
                    if retour.valide:
                        self.gh.commenter_pr(
                            pr["number"],
                            f"Validation du propriétaire reçue : fusion automatique activée sur `{pr['headRefOid'][:7]}`.\n"
                            + marque_studio(etat="valide", sha=pr["headRefOid"]),
                        )
                        self.gh.fusion_auto(pr["number"], pr["headRefOid"])
                        self.noter(d.numero, "valide", f"PR #{pr['number']} mise en fusion sur accord propriétaire")
                    else:
                        self.gh.etiqueter(d.numero, ajouter=("en-cours",), retirer=("en-attente-validation",))
                        self.gh.commenter_pr(
                            pr["number"],
                            "Retouche demandée par le propriétaire : Neon reprend la recette.\n"
                            + marque_studio(etat=RETOUCHE_DEMANDEE, retour=retour.texte[:1500]),
                        )
                        self.noter(d.numero, "retouche", f"retour propriétaire sur PR #{pr['number']}")
                        d = DemandeAsset.de(self.gh.issue(d.numero))
            restantes.append(d)
        return restantes, fermees

    def _prendre_suivante(self, ouvertes: list[DemandeAsset]) -> bool:
        en_cours_par_machine = {"vps": 0, "pc": 0}
        for d in ouvertes:
            if d.etat == "en-cours":
                en_cours_par_machine[d.machine] = en_cours_par_machine.get(d.machine, 0) + 1
        pretes = [d for d in sorted(ouvertes, key=lambda x: x.numero) if d.etat == "pret"]
        for demande in pretes:
            if en_cours_par_machine.get(demande.machine, 0) >= self.studio.capacite(demande.machine):
                continue
            verrou = f"asset-{demande.numero}"
            if not self.verrous.prendre(verrou):
                continue
            try:
                self.gh.etiqueter(demande.numero, ajouter=("en-cours",), retirer=("pret",))
                self.noter(demande.numero, "pris", f"{demande.titre} ({demande.machine})")
                demande = DemandeAsset.de(self.gh.issue(demande.numero))
                return self._avancer(demande)
            except (GitHubErreur, DepotErreur) as e:
                self.noter(demande.numero, "erreur", str(e))
                return False
            finally:
                self.verrous.lacher(verrou)
        return False

    def _avancer(self, demande: DemandeAsset) -> bool:
        branche = demande.branche(self.studio.prefixe_branche)
        resume_pr = self.gh.pr_de_branche(branche)
        pr = self.gh.pr(resume_pr["number"]) if resume_pr and resume_pr.get("state") == "OPEN" else None
        commentaires = (pr.get("comments") if pr else self.gh.issue(demande.numero).get("comments")) or []
        liste = marques_studio(commentaires)
        derniere = liste[-1] if liste else None

        # Si déjà envoyé au PC : attendre la réponse, ou renvoyer après délai si silence/attente.
        if derniere and derniere.get("etat") == ENVOYE:
            quand = _date_iso(derniere.get("quand"))
            if quand and self.maintenant() - quand < self.DELAI_SILENCE_PC:
                self.noter(demande.numero, "attente-pc", "passage PC déjà en vol")
                return False
            return self._envoyer_au_pc(demande, pr, derniere.get("recette") or dernier_dossier_recette(liste, demande, self.studio.dossier_assets))

        if derniere and derniere.get("etat") == ATTENTE_PC:
            quand = _date_iso(derniere.get("quand"))
            if quand and self.maintenant() - quand < self.DELAI_RENVOI_ATTENTE:
                self.noter(demande.numero, "attente-pc", "PC en attente (renvoi différé)")
                return False
            return self._envoyer_au_pc(demande, pr, derniere.get("recette") or dernier_dossier_recette(liste, demande, self.studio.dossier_assets))

        if derniere and derniere.get("etat") == PRET_VALIDATION:
            self.gh.etiqueter(demande.numero, ajouter=("en-attente-validation",), retirer=("en-cours",))
            self.noter(demande.numero, "pret-validation", f"PR #{pr['number']}" if pr else "")
            return False

        # Préparation initiale ou retouche/correction par Neon sur le VPS.
        est_retouche = bool(derniere and derniere.get("etat") in (ECHEC_CONTROLE, RETOUCHE_DEMANDEE))
        if est_retouche and derniere.get("etat") == ECHEC_CONTROLE and nombre_corrections(liste) > self.studio.corrections_max:
            self.gh.etiqueter(demande.numero, ajouter=("bloque",), retirer=("en-cours",))
            msg = (f"@{self.projet.proprietaire} Cet asset a échoué aux contrôles automatiques après "
                   f"{self.studio.corrections_max} corrections. Intervention requise.\n"
                   + marque_studio(etat=BLOQUE))
            if pr:
                self.gh.commenter_pr(pr["number"], msg)
            else:
                self.gh.commenter_issue(demande.numero, msg)
            self.noter(demande.numero, "bloque", "trop d'échecs de contrôle")
            return False

        self.depot.fetch()
        chemin = self.depot.preparer(f"asset-{demande.numero}", branche)
        dossier_recette = dernier_dossier_recette(liste, demande, self.studio.dossier_assets)
        session = derniere_session(liste)

        if est_retouche:
            consigne = studio_consignes.retoucher_asset(
                self.projet,
                numero=demande.numero,
                titre=demande.titre,
                motif="échec de contrôle technique" if derniere.get("etat") == ECHEC_CONTROLE else "retour propriétaire",
                dossier_recette=dossier_recette,
                fautes=derniere.get("fautes") or [],
                retour_humain=str(derniere.get("retour") or ""),
            )
            schema = studio_consignes.SCHEMA_RETOUCHE_STUDIO
        else:
            consigne = studio_consignes.preparer_asset(
                self.projet,
                numero=demande.numero,
                titre=demande.titre,
                corps=demande.corps,
                categorie=demande.categorie(self.studio.categories) or "3d",
                dossier_recette=dossier_recette,
            )
            schema = studio_consignes.SCHEMA_PREPARATION_STUDIO

        res = self._invoquer_neon(
            agents_mod.Appel(
                role="studio-neon",
                consigne=consigne,
                lecture_seule=False,
                session=session,
                reprendre=bool(session and est_retouche),
                schema=schema,
            ),
            chemin,
            cible=demande.numero,
        )
        if res.attente:
            self.noter(demande.numero, "attente", res.raison)
            return False
        if not res.reussi or not isinstance(res.sortie, dict):
            detail = (res.texte[:200] or res.raison
                      or f"code={res.code}, sortie={type(res.sortie).__name__}" + (f" ({res.trace})" if res.trace else ""))
            self.noter(demande.numero, "echec-neon", detail)
            return True

        sortie = res.sortie
        etat_sortie = sortie.get("etat")
        if etat_sortie in ("question", "refus", "bloque"):
            self.gh.etiqueter(demande.numero, ajouter=("bloque",), retirer=("en-cours",))
            raison = sortie.get("raison") or sortie.get("resume") or "raison non précisée"
            self.gh.commenter_issue(
                demande.numero,
                f"@{self.projet.proprietaire} Neon a arrêté la préparation (`{etat_sortie}`) : {raison}\n"
                + marque_studio(etat=BLOQUE, session=res.session),
            )
            self.noter(demande.numero, "bloque", raison[:160])
            return True

        dossier_recette = str(sortie.get("dossier_recette") or dossier_recette).strip("/")
        # Retrait strict de tout fichier interdit touché par l'agent.
        changements = self.depot.changements(chemin)
        interdits = [f for f in changements if self.studio.interdit(f, self.projet.interdits)]
        if interdits:
            self.depot.annuler(chemin, interdits)
            changements = [f for f in changements if f not in interdits]
        sha = self.depot.enregistrer(chemin, f"Asset #{demande.numero} — {demande.titre}", vide=not changements)
        self.depot.pousser(chemin, branche)

        corps_pr = corps_pr_asset(
            demande, self.studio,
            resume=str(sortie.get("resume") or ""),
            dossier_recette=dossier_recette,
            note_proprietaire=str(sortie.get("note_proprietaire") or ""),
        )
        if pr is None:
            numero_pr = self.gh.creer_pr(branche, self.projet.branche_base, f"Asset #{demande.numero} — {demande.titre}",
                                         corps_pr, brouillon=True)
            pr = self.gh.pr(numero_pr)
        else:
            self.gh.corps_de_pr(pr["number"], corps_pr)

        note_interdits = (f"\n\n⚠️ Fichiers interdits retirés : {', '.join(f'`{f}`' for f in interdits)}."
                          if interdits else "")
        self.gh.commenter_pr(
            pr["number"],
            f"Recette préparée par Neon dans `{dossier_recette}` (`{sha[:7]}`).\n\n{sortie.get('resume', '')}"
            f"{note_interdits}\n"
            + marque_studio(etat=PREPARE, sha=sha, recette=dossier_recette, session=res.session,
                            quand=self.maintenant().isoformat(timespec="seconds")),
        )
        self.noter(demande.numero, "prepare", f"recette {dossier_recette} poussée sur PR #{pr['number']}")

        demande_pc = bool(sortie.get("execution_pc")) or demande.machine == "pc"
        if demande_pc:
            self._envoyer_au_pc(demande, pr, dossier_recette, session=res.session)
        else:
            self.gh.pr_prete(pr["number"])
            self.gh.etiqueter(demande.numero, ajouter=("en-attente-validation",), retirer=("en-cours",))
            self.gh.commenter_pr(
                pr["number"],
                "Prêt pour ta validation visuelle/audio (aucune exécution PC requise).\n"
                + marque_studio(etat=PRET_VALIDATION, sha=sha, recette=dossier_recette, session=res.session),
            )
            self.noter(demande.numero, "pret-validation", f"PR #{pr['number']} prête pour le propriétaire")
        return True

    def _envoyer_au_pc(self, demande: DemandeAsset, pr: dict | None, dossier_recette: str, *,
                       session: str | None = None) -> bool:
        if not self.gh.pc_actif():
            self.noter(demande.numero, "attente-pc", "PC_ACTIF = non")
            return False
        self.gh.lancer_workflow(
            WORKFLOW_ASSET_PC,
            self.projet.branche_base,
            {"issue": str(demande.numero), "chantier": CHANTIER_ASSET_PC, "recette": dossier_recette},
        )
        marque = marque_studio(
            etat=ENVOYE,
            chantier=CHANTIER_ASSET_PC,
            recette=dossier_recette,
            session=session,
            quand=self.maintenant().isoformat(timespec="seconds"),
        )
        texte = (f"Exécution Blender / LFS / contrôles envoyée au PC (`{WORKFLOW_ASSET_PC}`, chantier "
                 f"`{CHANTIER_ASSET_PC}`, recette `{dossier_recette}`).\n{marque}")
        if pr is not None:
            self.gh.commenter_pr(pr["number"], texte)
        else:
            self.gh.commenter_issue(demande.numero, texte)
        self.noter(demande.numero, "envoye-pc", f"{WORKFLOW_ASSET_PC} ({dossier_recette})")
        return True

    def _auditer_besoins(self, ouvertes: list[DemandeAsset], fermees: list[DemandeAsset],
                         places_libres: int) -> bool:
        """Neon lit le projet en lecture seule et décide des prochains assets à créer."""
        consigne = studio_consignes.audit_projet(
            self.projet,
            ouvertes=[f"#{d.numero} {d.titre} ({d.etat}, {d.categorie(self.studio.categories)})" for d in ouvertes],
            fermees=[f"#{d.numero} {d.titre} ({d.categorie(self.studio.categories)})" for d in fermees[-30:]],
            places_libres=places_libres,
        )
        res = self._invoquer_neon(
            agents_mod.Appel(
                role="studio-audit",
                consigne=consigne,
                lecture_seule=True,
                schema=studio_consignes.SCHEMA_AUDIT_STUDIO,
            ),
            self.projet.racine,
            cible="audit",
        )
        if res.attente:
            self.noter("audit", "attente", res.raison)
            return False
        if not res.reussi or not isinstance(res.sortie, dict):
            detail = (res.texte[:200] or res.raison
                      or f"code={res.code}, sortie={type(res.sortie).__name__}" + (f" ({res.trace})" if res.trace else ""))
            self.noter("audit", "echec", detail)
            return True

        deja_connus = {d.slug_recette() for d in (*ouvertes, *fermees)} | {lots.slug(d.titre) for d in (*ouvertes, *fermees)}
        creees = 0
        for item in (res.sortie.get("demandes") or []):
            if creees >= places_libres:
                break
            if not isinstance(item, dict):
                continue
            ident = lots.slug(str(item.get("id") or item.get("titre") or ""))
            cat = str(item.get("categorie") or "")
            if not ident or ident in deja_connus or cat not in self.studio.categories:
                continue
            etiquettes = [ETIQUETTE_ASSET, "pret", cat]
            if item.get("machine") == "pc" or cat in ("3d", "animation", "musique"):
                etiquettes.append(ETIQUETTE_PC)
            numero = self.gh.creer_issue(
                str(item["titre"]).strip(),
                studio_consignes.corps_issue_asset(item),
                etiquettes=etiquettes,
            )
            deja_connus.add(ident)
            creees += 1
            self.noter(numero, "ouvert", f"{item['titre']} ({cat}, {item.get('machine', 'pc')})")
        if creees == 0:
            self.noter("audit", "ras", str(res.sortie.get("resume") or "aucun nouvel asset à ouvrir"))
        return True
