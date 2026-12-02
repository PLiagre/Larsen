"""Le branchement du dépôt sur l'atelier : `atelier.toml`. L'atelier ne devine rien.

Le fichier dit le projet (dépôt, base, ce qu'un lot ne touche jamais, le
cœur du moteur, les pistes), les six rôles (une ligne chacun :
harnais/modèle@effort), leurs délais, le parallélisme : combien de lots
chaque machine tient en même temps (`[machines]`), combien d'agents tournent
ensemble (`[outils]`), et ce que pèse le verdict du testeur (`[testeur]`). Un
champ obligatoire qui manque se refuse, il ne s'invente pas.
"""

from __future__ import annotations

from dataclasses import dataclass, field
from pathlib import Path
import re
import tomllib


class ProjetIncomplet(ValueError):
    """Un champ obligatoire manque ou se lit mal : on refuse, on n'invente pas."""


# Les harnais que l'atelier sait appeler, et leurs binaires.
OUTILS = {"claude": "claude", "antigravity": "agy"}
HARNAIS = {"claude": "Claude Code", "antigravity": "Antigravity CLI"}
# L'effort que chaque harnais sait recevoir. Un effort hors de cette liste se
# refuse : le harnais l'ignorerait ou rejetterait l'appel.
EFFORTS = {
    "claude": ("low", "medium", "high", "xhigh", "max"),
    "antigravity": ("low", "medium", "high", "xhigh"),
}
# Seuls les modèles de chaque abonnement tournent : le chargement refuse le reste.
_CLAUDE = re.compile(r"^(?:claude-)?(opus|sonnet|haiku|fable)\b", re.I)
_ANTIGRAVITY = re.compile(r"^gemini-4-(?:neon|carbon|hydrogen)(?:-(?:low|medium|high|xhigh))?$", re.I)

# Les six rôles de la chaîne principale (code). Chacun a sa ligne dans [agents].
# Les cinq premiers se répartissent par niveau de jugement sur le code ; le
# testeur ne voit jamais le code : il joue le build d'une étape comme un joueur.
CTO, CHEF, DEVELOPPEUR, RELECTEUR, LECTEUR, TESTEUR = "cto", "chef", "developpeur", "relecteur", "lecteur", "testeur"
ROLES = (CTO, CHEF, DEVELOPPEUR, RELECTEUR, LECTEUR, TESTEUR)
# Ceux qui mènent un lot : ils écrivent des fichiers, dans la session du lot.
ROLES_MENEURS = (CHEF, DEVELOPPEUR)
# Les machines d'un lot : le VPS (Python) et le PC (Unity, Blender).
MACHINES = ("vps", "pc")

# Les fournisseurs autorisés pour chaque domaine de la chaîne secondaire (studio).
# Les valeurs locales (0 €) sont utilisables sans abonnement tiers ; les connecteurs
# cloud sont plafonnés sur abonnement (pas de facturation API ouverte).
FOURNISSEURS_STUDIO = {
    "modele_3d": ("blender", "meshy"),
    "animation": ("blender", "meshy", "mixamo"),
    "son": ("synthese", "supercollider", "elevenlabs"),
    "musique": ("synthese", "acestep", "elevenlabs", "suno-depot", "supercollider"),
}
CATEGORIES_STUDIO_DEFAUT = ("3d", "animation", "son", "musique")


@dataclass(frozen=True)
class Agent:
    """Un harnais, un modèle et un effort : `claude/claude-sonnet-5-5@high`
    ou `antigravity/gemini-4-neon@xhigh`."""

    outil: str
    modele: str
    effort: str | None = None

    def __str__(self) -> str:
        return f"{self.outil}/{self.modele}" + (f"@{self.effort}" if self.effort else "")

    @property
    def binaire(self) -> str:
        return OUTILS[self.outil]


@dataclass(frozen=True)
class Studio:
    """Le branchement de la chaîne secondaire (création d'assets 3D, animations,
    sons, musique), dirigée par un chef d'orchestre sur Antigravity CLI."""

    actif: bool
    prefixe_branche: str
    categories: tuple[str, ...]
    chef_orchestre: Agent
    delai: int
    en_attente_max: int
    corrections_max: int
    machines: dict[str, int]
    validation_proprietaire: bool
    dossier_assets: str
    fournisseurs: dict[str, str]
    credits_meshy_max: int = 40
    interdits_supplementaires: tuple[str, ...] = ("coeur/",)
    validation_cto: bool = True

    def capacite(self, machine: str) -> int:
        return self.machines.get(machine, 1)

    def interdit(self, chemin: str, interdits_projet: tuple[str, ...]) -> bool:
        """Un lot d'asset ne touche ni les chemins interdits du projet ni ceux
        réservés au code du cœur."""
        return _sous(chemin, (*interdits_projet, *self.interdits_supplementaires))


@dataclass(frozen=True)
class Projet:
    racine: Path
    nom: str
    depot: str
    branche_base: str
    prefixe_branche: str
    proprietaire: str
    interdits: tuple[str, ...]
    coeur: tuple[str, ...]
    pistes: tuple[str, ...]
    corrections_max: int
    coupures_max: int
    deblocages_max: int
    agents: dict[str, Agent] = field(default_factory=dict)
    delais: dict[str, int] = field(default_factory=dict)
    machines: dict[str, int] = field(default_factory=lambda: {m: 1 for m in MACHINES})
    plafonds: dict[str, int] = field(default_factory=dict)
    jours_max: int = 400
    # La suite proposée par le CTO s'ouvre-t-elle sans attendre le « oui » du
    # propriétaire ? Sans la section [testeur], non.
    testeur_ouvre: bool = False
    # Verdicts « non tenue » de suite après lesquels le CTO ne propose plus
    # une correction de plus : il tranche, et passe à l'étape suivante.
    testeur_refus_max: int = 2
    # La chaîne secondaire d'assets (optionnelle tant qu'elle n'est pas déclarée).
    studio: Studio | None = None

    def agent(self, role: str) -> Agent:
        if role not in self.agents:
            raise ProjetIncomplet(f"[agents] ne nomme pas le rôle {role!r}")
        return self.agents[role]

    def delai(self, role: str) -> int:
        return self.delais.get(role, 1800)

    def capacite(self, machine: str) -> int:
        """Combien de lots cette machine tient en même temps."""
        return self.machines.get(machine, 1)

    def plafond(self, outil: str) -> int | None:
        """Combien d'agents de cet outil tournent ensemble ; None : sans plafond."""
        return self.plafonds.get(outil)

    def interdit(self, chemin: str) -> bool:
        """Un lot ne touche jamais ce chemin : seul le mode direct y écrit."""
        return _sous(chemin, self.interdits)

    def touche_le_coeur(self, fichiers) -> bool:
        """Un de ces fichiers est-il du cœur du moteur, que le CTO relit après le relecteur ?"""
        return any(_sous(f, self.coeur) for f in fichiers)


def _sous(chemin: str, regles: tuple[str, ...]) -> bool:
    chemin = chemin.replace("\\", "/")
    return any(chemin == r or (r.endswith("/") and chemin.startswith(r)) for r in regles)


def lire_agent(role: str, texte: object, *, section: str = "agents") -> Agent:
    """`harnais/modèle@effort`. Un harnais inconnu, un effort qu'il ne sait pas
    recevoir ou un modèle hors de l'abonnement se refusent."""
    if not isinstance(texte, str) or not texte.strip():
        raise ProjetIncomplet(f"[{section}].{role} est vide")
    morceau = texte.strip()
    outil, barre, reste = morceau.partition("/")
    modele, arobase, effort = reste.partition("@")
    if not barre or not outil or not modele or (arobase and not effort) or " " in morceau:
        raise ProjetIncomplet(f"[{section}].{role} illisible : {texte!r} (attendu : harnais/modèle@effort)")
    if outil not in OUTILS:
        raise ProjetIncomplet(f"[{section}].{role} : outil inconnu {outil!r} (connus : {', '.join(sorted(OUTILS))})")
    if effort and effort not in EFFORTS[outil]:
        raise ProjetIncomplet(f"[{section}].{role} : {HARNAIS[outil]} ne connaît pas l'effort {effort!r} "
                              f"(connus : {', '.join(EFFORTS[outil])})")
    if outil == "claude" and not _CLAUDE.match(modele):
        raise ProjetIncomplet(f"[{section}].{role} : {morceau} — seuls les modèles de l'abonnement Claude tournent "
                              "(fable, opus, sonnet, haiku)")
    if outil == "antigravity" and not _ANTIGRAVITY.match(modele):
        raise ProjetIncomplet(f"[{section}].{role} : {morceau} — seuls les modèles Gemini 4 de l'abonnement "
                              "Antigravity tournent (gemini-4-neon, gemini-4-carbon, gemini-4-hydrogen)")
    return Agent(outil=outil, modele=modele, effort=effort or None)


def _charger_studio(bloc: dict) -> Studio:
    connus = {"actif", "prefixe_branche", "categories", "chef_orchestre", "delai", "en_attente_max",
              "corrections_max", "machines", "validation_cto", "validation_proprietaire", "dossier_assets",
              "fournisseurs", "credits_meshy_max", "interdits_supplementaires"}
    inconnus = sorted(set(bloc) - connus)
    if inconnus:
        raise ProjetIncomplet(f"[studio] ne connaît pas : {', '.join(inconnus)}")
    if "chef_orchestre" not in bloc:
        raise ProjetIncomplet("[studio] ne nomme pas : chef_orchestre")
    actif = bloc.get("actif", True)
    if not isinstance(actif, bool):
        raise ProjetIncomplet(f"[studio].actif doit être true ou false, pas {actif!r}")
    validation_cto = bloc.get("validation_cto", True)
    if not isinstance(validation_cto, bool):
        raise ProjetIncomplet(f"[studio].validation_cto doit être true ou false, pas {validation_cto!r}")
    validation = bloc.get("validation_proprietaire", False)
    if not isinstance(validation, bool):
        raise ProjetIncomplet(f"[studio].validation_proprietaire doit être true ou false, pas {validation!r}")
    prefixe = bloc.get("prefixe_branche", "asset/")
    if not isinstance(prefixe, str) or not prefixe.strip():
        raise ProjetIncomplet("[studio].prefixe_branche doit être un texte non vide")
    dossier = bloc.get("dossier_assets", "assets")
    if not isinstance(dossier, str) or not dossier.strip():
        raise ProjetIncomplet("[studio].dossier_assets doit être un texte non vide")
    categories = tuple(str(c) for c in bloc.get("categories", CATEGORIES_STUDIO_DEFAUT))
    if not categories:
        raise ProjetIncomplet("[studio].categories ne peut pas être vide")
    interdits_sup = tuple(str(x) for x in bloc.get("interdits_supplementaires", ("coeur/",)))
    nombres = _entiers_positifs(
        "studio",
        {k: bloc[k] for k in ("delai", "en_attente_max", "corrections_max", "credits_meshy_max") if k in bloc},
        ("delai", "en_attente_max", "corrections_max", "credits_meshy_max"),
    )
    machines = {m: 1 for m in MACHINES} | _entiers_positifs("studio.machines", bloc.get("machines") or {}, MACHINES)
    fournisseurs_defaut = {k: v[0] for k, v in FOURNISSEURS_STUDIO.items()}
    fournisseurs_lus = dict(bloc.get("fournisseurs") or {})
    fournisseurs = dict(fournisseurs_defaut)
    for domaine, valeur in fournisseurs_lus.items():
        if domaine not in FOURNISSEURS_STUDIO:
            raise ProjetIncomplet(f"[studio.fournisseurs] ne connaît pas {domaine!r} "
                                  f"(connus : {', '.join(FOURNISSEURS_STUDIO)})")
        if not isinstance(valeur, str) or valeur not in FOURNISSEURS_STUDIO[domaine]:
            raise ProjetIncomplet(f"[studio.fournisseurs].{domaine} refuse {valeur!r} "
                                  f"(connus : {', '.join(FOURNISSEURS_STUDIO[domaine])})")
        fournisseurs[domaine] = valeur
    return Studio(
        actif=actif,
        prefixe_branche=prefixe.strip(),
        categories=categories,
        chef_orchestre=lire_agent("chef_orchestre", bloc["chef_orchestre"], section="studio"),
        delai=nombres.get("delai", 2700),
        en_attente_max=nombres.get("en_attente_max", 3),
        corrections_max=nombres.get("corrections_max", 2),
        machines=machines,
        validation_proprietaire=validation,
        dossier_assets=dossier.strip().rstrip("/"),
        fournisseurs=fournisseurs,
        credits_meshy_max=nombres.get("credits_meshy_max", 40),
        interdits_supplementaires=interdits_sup,
        validation_cto=validation_cto,
    )


def charger(racine: Path | str) -> Projet:
    racine = Path(racine)
    chemin = racine / "atelier.toml"
    if not chemin.is_file():
        raise ProjetIncomplet(f"{chemin} introuvable : l'atelier ne devine pas le branchement")
    with chemin.open("rb") as f:
        doc = tomllib.load(f)
    bloc = doc.get("projet") or {}
    obligatoires = ("nom", "depot", "branche_base", "prefixe_branche", "proprietaire", "interdits", "pistes",
                    "corrections_max", "coupures_max", "deblocages_max")
    manquants = [cle for cle in obligatoires if cle not in bloc]
    if manquants:
        raise ProjetIncomplet(f"[projet] ne dit pas : {', '.join(manquants)}")
    agents = doc.get("agents") or {}
    manquants = [role for role in ROLES if role not in agents]
    if manquants:
        raise ProjetIncomplet(f"[agents] ne nomme pas : {', '.join(manquants)}")
    inconnus = sorted(set(agents) - set(ROLES))
    if inconnus:
        raise ProjetIncomplet(f"[agents] nomme des rôles inconnus : {', '.join(inconnus)} "
                              f"(les six rôles : {', '.join(ROLES)})")
    delais = doc.get("delais") or {}
    inconnus = sorted(set(delais) - set(ROLES))
    if inconnus:
        raise ProjetIncomplet(f"[delais] nomme des rôles inconnus : {', '.join(inconnus)}")
    gardes = _entiers_positifs("gardes", doc.get("gardes") or {}, ("jours_max",))
    testeur = dict(doc.get("testeur") or {})
    ouvre = testeur.pop("ouvre", False)
    if not isinstance(ouvre, bool):
        raise ProjetIncomplet(f"[testeur].ouvre doit être true ou false, pas {ouvre!r}")
    testeur = _entiers_positifs("testeur", testeur, ("refus_max",))
    studio_brut = doc.get("studio")
    studio = _charger_studio(studio_brut) if isinstance(studio_brut, dict) else None
    return Projet(
        racine=racine,
        nom=str(bloc["nom"]),
        depot=str(bloc["depot"]),
        branche_base=str(bloc["branche_base"]),
        prefixe_branche=str(bloc["prefixe_branche"]),
        proprietaire=str(bloc["proprietaire"]),
        interdits=tuple(str(x) for x in bloc["interdits"]),
        coeur=tuple(str(x) for x in bloc.get("coeur", ())),
        pistes=tuple(str(x) for x in bloc["pistes"]),
        corrections_max=int(bloc["corrections_max"]),
        coupures_max=int(bloc["coupures_max"]),
        deblocages_max=int(bloc["deblocages_max"]),
        agents={role: lire_agent(role, agents[role]) for role in ROLES},
        delais=_entiers_positifs("delais", delais, ROLES),
        machines={m: 1 for m in MACHINES} | _entiers_positifs("machines", doc.get("machines") or {}, MACHINES),
        plafonds=_entiers_positifs("outils", doc.get("outils") or {}, tuple(OUTILS)),
        jours_max=gardes.get("jours_max", 400),
        testeur_ouvre=ouvre,
        testeur_refus_max=testeur.get("refus_max", 2),
        studio=studio,
    )


def _entiers_positifs(section: str, bloc: dict, connus: tuple[str, ...]) -> dict[str, int]:
    """Une section de nombres : chaque clé est connue, chaque valeur un entier
    ≥ 1. Un zéro arrêterait la chaîne sans le dire ; une faute de frappe
    laisserait croire à un réglage qui ne joue pas."""
    lus = {}
    for cle, valeur in bloc.items():
        if cle not in connus:
            raise ProjetIncomplet(f"[{section}] ne connaît pas {cle!r} (connus : {', '.join(connus)})")
        if isinstance(valeur, bool) or not isinstance(valeur, int) or valeur < 1:
            raise ProjetIncomplet(f"[{section}].{cle} doit être un entier ≥ 1, pas {valeur!r}")
        lus[cle] = valeur
    return lus


def table_des_roles(projet: Projet) -> str:
    """Ce que `python3 -m atelier agents` imprime : chaque rôle, son modèle,
    son effort, son délai ; puis le parallélisme, le poids du verdict du
    testeur, et la chaîne secondaire d'assets si elle est branchée."""
    lignes = [f"{'rôle':14} {'modèle':22} {'effort':8} délai"]
    for role in ROLES:
        agent = projet.agents[role]
        lignes.append(f"{role:14} {agent.modele:22} {agent.effort or '—':8} {projet.delai(role)} s")
    lignes.append("")
    lignes.append("lots en même temps : " + ", ".join(f"{m} {projet.capacite(m)}" for m in MACHINES))
    lignes.append("agents en même temps : " + (", ".join(f"{o} {n}" for o, n in sorted(projet.plafonds.items()))
                                               or "sans plafond"))
    lignes.append("verdict du testeur : " + (
        f"la suite s'ouvre sans attendre le propriétaire ; après {projet.testeur_refus_max} « non tenue » de suite, "
        "le CTO tranche et passe à l'étape suivante"
        if projet.testeur_ouvre else "il informe ; le « oui » du propriétaire ouvre l'étape suivante"))
    if projet.studio is not None:
        s = projet.studio
        etat = "active" if s.actif else "en pause"
        fourn = ", ".join(f"{k}={v}" for k, v in s.fournisseurs.items())
        cto_modele = projet.agent(CTO).modele
        if s.validation_cto and s.validation_proprietaire:
            validation = f"validé par le CTO ({cto_modele}) puis validation du propriétaire"
        elif s.validation_cto:
            validation = f"validé par le CTO ({cto_modele}) puis fusion auto"
        elif s.validation_proprietaire:
            validation = "PR en attente de validation du propriétaire"
        else:
            validation = "fusion auto"
        lignes.append("")
        lignes.append(f"chaîne secondaire (studio, {etat}) : {s.chef_orchestre} ({s.delai} s)")
        lignes.append(f"fournisseurs assets : {fourn}")
        lignes.append(f"livraison assets : {validation} (max {s.en_attente_max} PR en attente)")
    return "\n".join(lignes)
