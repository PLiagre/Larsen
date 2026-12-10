"""L'étape se montre et se décide, sur son issue, sans attendre un jour de la semaine.

Chaque étape de `CAP.md` se mène comme un palier : elle a son issue,
étiquetée `palier` et épinglée (« Palier 2 — On s'y retrouve »), et son
jalon, qui porte ses lots. C'est sur l'issue que tout se dit.

- **Dès que l'étape n'a plus de lot qui puisse y aboutir** (les lots que le
  CTO a reportés, et ceux qui les attendent, ne la retiennent pas), le PC en
  fige un build, et le testeur le joue par l'écran seul, comme un joueur qui
  le découvre (`testeur.py`). Son rapport est posé sur l'issue, avec son verdict.
  Un build qui manque est relancé une fois ; s'il manque encore, ou si le PC
  est en pause, la note part sans build et le dit.
- **Le verdict rendu**, le CTO y pose la note de démo : quoi essayer, ce qui
  marche, ce qui manque, ce qu'il a décidé seul, ce que l'étape a coûté. Un
  testeur qui n'a pas pu jouer ne retient pas la note : elle le dit. Deux
  passages sans récit prouvé, arrêtés en route compris, et elle part sans lui.
- **Aussitôt la note posée**, le CTO propose la suite : l'étape suivante de
  `CAP.md` si le testeur dit l'étape tenue, ce qui la corrige s'il la dit non
  tenue. S'il ne rend rien, il est rappelé au tour suivant, puis d'heure en
  heure : l'étape ne s'arrête jamais sur le propriétaire.
- **La suite s'ouvre sans attendre le propriétaire** quand `atelier.toml`
  le règle ainsi (`[testeur] ouvre`), sinon sur son « oui ». Elle s'ouvre
  au tour qui suit la proposition, que le testeur ait joué ou non. Le
  propriétaire joue quand il veut : dès qu'il écrit sur l'issue, le CTO
  repropose en tenant compte de ce qu'il dit, et cette nouvelle proposition
  s'ouvre à son tour. Son « oui » l'ouvre tout de suite.
- **La chaîne ne tourne pas en rond** : après `refus_max` « non tenue » de
  suite, le CTO tranche. Il ne propose pas une correction de plus mais
  l'étape suivante de `CAP.md`, et y emporte les défauts qui restent.
- **Un lot reporté ne traîne pas** : quand l'étape suivante s'ouvre, les lots
  encore ouverts de celle qui se ferme le sont aussi. Le CTO les a lus dans
  l'état du palier, et il a repris dans ses fiches ce qui devait l'être.

Rien n'est gardé ailleurs : la proposition vit dans la marque de son
commentaire, le verdict dans celle du rapport, et le « oui » est un
commentaire.
"""

from __future__ import annotations

from dataclasses import dataclass, field
from datetime import datetime, timedelta
import re
import time

from . import agents as agents_mod
from . import consignes, journal, lots
from . import testeur as testeur_mod
from .github import VARIABLE_CHAINE
from .lots import Lot, marque
from .projet import CTO, TESTEUR

PROPOSITION, DEMO = "proposition", "demo"
# La marque du pilote dans le texte de l'issue d'une étape : comment elle a été ouverte.
OUVERT = "ouvert"
WORKFLOW_DU_TESTEUR = "testeur-pc.yml"
# Le testeur a répondu qu'il attend le bureau du PC, ou n'a rien prouvé : il
# est renvoyé au bout de tant d'heures. Le passage attend lui-même le bureau
# trois quarts d'heure avant de répondre.
HEURES_ATTENTE_TESTEUR = 0.25
# Un envoi resté sans aucune réponse (le PC est éteint) est renvoyé.
HEURES_SILENCE_TESTEUR = 3
# Depuis son premier envoi : au-delà, la note de démo part sans son verdict.
HEURES_SANS_TESTEUR = 6
# Passages sans récit prouvé (coupé, sans photo, arrêté en route) après lesquels on s'en passe.
ECHECS_DU_TESTEUR = 2
# La marque du pilote sur l'issue de l'étape pour un build figé qui n'a pas été construit.
BUILD_MANQUE = "build_manque"
# Combien de fois le build figé est lancé avant que la note de démo parte sans lui.
ESSAIS_DU_BUILD = 2
# Les états du build figé où il n'y a rien à lancer sur le PC.
SANS_BUILD = ("rate", "inacheve", "pause")
# Ce qui vaut accord : un mot, seul ou en tête d'un commentaire court.
_OUI = re.compile(r"^\W*(oui|ok|go|d'accord|valid[ée]e?s?|c'est bon|lance|vas-y)\b", re.I)
ACCORD_MAX = 80
# Combien de fois le CTO est appelé d'un tour sur l'autre quand il ne rend aucune proposition.
ESSAIS_DE_PROPOSITION = 2
# Ensuite, il est rappelé tant d'heures après son dernier échec, sans fin :
# l'étape n'attend jamais que le propriétaire écrive pour repartir.
HEURES_ENTRE_RAPPELS_DU_CTO = 1
# La note de démo attend le build figé : au plus tant de secondes, en le
# regardant à ce pas. Le tour de la démo (`crons/tour.sh`) laisse ce temps,
# plus le délai du CTO.
ATTENTE_DU_BUILD, PAS_DU_BUILD = 3000, 60
dormir = time.sleep


def issue_du_palier(gh, ouvertes: list[Lot]) -> Lot | None:
    """L'issue du palier en cours : la plus récente qui porte l'étiquette `palier`."""
    siennes = [l for l in ouvertes if lots.ETIQUETTE_PALIER in l.etiquettes]
    return max(siennes, key=lambda l: l.numero) if siennes else None


def est_un_accord(texte: str) -> bool:
    texte = (texte or "").strip()
    return len(texte) <= ACCORD_MAX and bool(_OUI.match(texte))


def _lots_du_palier(numero: int | None, ouvertes: list[Lot], fermes: list[Lot]) -> list[tuple[Lot, bool]]:
    return [(l, ouvert) for liste, ouvert in ((ouvertes, True), (fermes, False)) for l in liste
            if l.est_un_lot and numero is not None and l.palier == numero]


def etat_du_palier(pilote, numero: int | None, ouvertes: list[Lot], fermes: list[Lot]) -> tuple[str, list[str]]:
    """Où en est chaque lot du palier, et ce que le CTO y a décidé seul."""
    lignes, a_revoir = [], []
    for lot, ouvert in sorted(_lots_du_palier(numero, ouvertes, fermes), key=lambda x: x[0].numero):
        commentaires = pilote.gh.issue(lot.numero).get("comments") or []
        a_revoir += journal.a_revoir_samedi(lot.numero, lot.titre, commentaires)
        if not ouvert:
            etat = "livré" if lot.etat == "livre" else "fermé sans être livré"
        elif lot.etat == "bloque":
            trouve = lots.dernier_blocage(commentaires)
            etat = "arrêté : " + ((trouve[1].get("raison") if trouve else "") or "sans raison écrite")
        elif lot.etat == "en-cours":
            resume = pilote.gh.pr_de_branche(lot.branche(pilote.projet.prefixe_branche))
            pr = pilote.gh.pr(resume["number"]) if resume else None
            etat = "en cours, " + (journal.ou_en_est(lots.marques(pr.get("comments") or [])) if pr
                                   else "son plan s'écrit")
        else:
            etat = "pas commencé"
        lignes += [f"- #{lot.numero} « {lot.titre} » ({lot.piste(pilote.projet.pistes) or '—'}) : {etat}",
                   f"  Ce que je joue de plus : {journal.section(lot.corps, 'Ce que je joue de plus') or '(non dit)'}",
                   f"  Ce que je vois à la démo : {journal.section(lot.corps, 'Ce que je vois à la démo') or '(non dit)'}"]
    return "\n".join(lignes), a_revoir


def proposition_en_clair(sortie: dict, numero: int) -> str:
    """La proposition du CTO, lisible sur un téléphone : le palier `numero`."""
    lignes = [f"## Palier {numero} — {sortie.get('titre', '')}", "", (sortie.get("but") or "").strip(), ""]
    for rang, f in enumerate(sortie.get("fiches") or [], start=1):
        qui = "le développeur seul" if f.get("meneur") == "developpeur" else "le chef de lot"
        attend = ", ".join(str(k) for k in f.get("apres") or [])
        lignes += [f"### {rang}. {f.get('titre', '')}",
                   f"*{f.get('piste', '')} · {f.get('machine', 'vps')} · mené par {qui}"
                   + (f" · après {attend}" if attend else "") + "*", "",
                   f"**Ce que je joue de plus** : {f.get('joueur', '')}", "",
                   f"**Ce que je vois à la démo** : {f.get('samedi', '')}", "",
                   f"**La règle du jeu** : {f.get('regle', '')}", "",
                   "**Les preuves** :"] + [f"- {p}" for p in f.get("preuves") or []] + [""]
    if (sortie.get("note") or "").strip():
        lignes += ["### Ce que j'ai fait de ta note", sortie["note"].strip(), ""]
    return "\n".join(lignes)


@dataclass
class Fil:
    """Où en est l'issue de l'étape. Les rangs sont ceux des commentaires ; -1 : absent."""

    # La dernière proposition du CTO, celle qui attend une réponse.
    proposition: dict | None = None
    rang_proposition: int = -1
    rang_demo: int = -1
    # Le dernier verdict du testeur, et son rapport tel qu'il est posé.
    verdict: dict | None = None
    rang_verdict: int = -1
    rapport: str = ""
    # Là où l'étape a commencé à se juger : le premier envoi du testeur, sinon
    # la note de démo. Le build figé est prêt dès ce moment.
    debut: int = -1
    # Ce que le propriétaire a écrit depuis ce début et la dernière proposition.
    siens: list[int] = field(default_factory=list)
    # A-t-il écrit quoi que ce soit depuis ce début ? Sa parole décide alors.
    a_parle: bool = False


def _fil(commentaires: list[dict], proprietaire: str) -> Fil:
    fil, rang_jeu = Fil(), -1
    for i, c in enumerate(commentaires):
        for m in lots.marques([c]):
            if m.get("role") == CTO and m.get("etat") == PROPOSITION:
                fil.rang_proposition, fil.proposition = i, m
            elif m.get("etat") == DEMO:
                fil.rang_demo = i
            elif m.get("role") == TESTEUR:
                rang_jeu = i if rang_jeu < 0 else rang_jeu
                if m.get("etat") == testeur_mod.JOUE and m.get("verdict") in testeur_mod.VERDICTS:
                    fil.verdict, fil.rang_verdict = m, i
                    # Son rapport, sans la planche de ses photos : celui qui le lit n'ouvre pas les images.
                    fil.rapport = lots.sans_marque(c.get("body") or "").split("<details><summary>Ses ", 1)[0].strip()
    fil.debut = min((r for r in (rang_jeu, fil.rang_demo) if r >= 0), default=-1)
    ecrits = [i for i, c in enumerate(commentaires) if lots.ecrit_par_le_proprietaire(c, proprietaire)]
    fil.siens = [i for i in ecrits if i > max(fil.debut, fil.rang_proposition)]
    fil.a_parle = fil.debut >= 0 and any(i > fil.debut for i in ecrits)
    return fil


def _verdict(fil: Fil) -> str:
    return (fil.verdict or {}).get("verdict") or ""


def refus_de_suite(corps: str) -> int:
    """Combien d'étapes de suite le testeur a dites non tenues avant celle-ci,
    d'après la marque que le pilote a laissée dans son texte en l'ouvrant."""
    ouvertures = [m for m in lots.marques([{"body": corps}]) if m.get("etat") == OUVERT]
    return int(ouvertures[-1].get("refus") or 0) if ouvertures else 0


def _rates(commentaires: list[dict], depuis: int) -> list[dict]:
    """Les appels où le CTO n'a rien rendu depuis le rang `depuis`, chacun
    avec son instant : celui de sa marque, sinon celui de son commentaire."""
    return [m | {"quand": m.get("quand") or c.get("createdAt") or ""}
            for c in commentaires[depuis + 1:] for m in lots.marques([c])
            if m.get("role") == CTO and m.get("etat") in (lots.ECHEC, lots.COUPE)]


def cto_a_rappeler(rates: list[dict], maintenant: datetime) -> bool:
    """Le CTO qui n'a pas rendu la suite est-il appelé à ce tour ? Tant qu'il
    a échoué moins de `ESSAIS_DE_PROPOSITION` fois, oui ; ensuite,
    `HEURES_ENTRE_RAPPELS_DU_CTO` après son dernier échec, sans fin. Un échec
    dont l'instant ne se lit pas ne retient pas le rappel."""
    if len(rates) < ESSAIS_DE_PROPOSITION:
        return True
    age = _heures(rates[-1], maintenant)
    return age is None or age >= HEURES_ENTRE_RAPPELS_DU_CTO


def reponse(pilote, palier, ouvertes: list[Lot], fermes: list[Lot]) -> bool:
    """Le propriétaire a écrit sur l'issue de l'étape : son « oui » ouvre la
    proposition qui attend ; toute autre parole fait proposer, ou reproposer,
    l'étape suivante au CTO. Vrai quand le CTO a été appelé."""
    issue = issue_du_palier(pilote.gh, ouvertes)
    if issue is None:
        return False
    commentaires = pilote.gh.issue(issue.numero).get("comments") or []
    proprietaire = pilote.projet.proprietaire
    fil = _fil(commentaires, proprietaire)
    proposition, siens = fil.proposition, fil.siens
    if not siens:
        return False
    ecrits = [(commentaires[i].get("body") or "").strip() for i in siens]
    # Un CTO qui n'a rien rendu depuis la dernière parole du propriétaire est
    # rappelé sans qu'il récrive : au tour suivant, puis d'heure en heure.
    rates = _rates(commentaires, siens[-1])
    if not cto_a_rappeler(rates, pilote.maintenant()):
        return False
    numero = lots.numero_de_palier(issue.titre) or (palier.numero if palier else 0)
    if proposition is not None and est_un_accord(ecrits[-1]):
        ouvrir_le_palier(pilote, issue, palier, numero + 1, proposition.get("sortie") or {}, verdict=_verdict(fil))
        return False
    # Tout ce que le propriétaire a écrit depuis que l'étape se juge fait sa note.
    note = "\n\n".join((c.get("body") or "").strip() for c in commentaires[fil.debut + 1:]
                        if lots.ecrit_par_le_proprietaire(c, proprietaire) and not est_un_accord(c.get("body") or ""))
    etat, a_revoir = etat_du_palier(pilote, numero, ouvertes, fermes)
    avant = proposition_en_clair(proposition.get("sortie") or {}, numero + 1) if proposition else ""
    consigne = consignes.palier(pilote.projet, numero=numero, note_du_proprietaire=note, etat_du_palier=etat,
                                a_revoir="\n".join(f"- {l}" for l in a_revoir), proposition=avant,
                                remarques="\n\n".join(ecrits) if proposition else "",
                                rapport_du_testeur=fil.rapport, verdict_du_testeur=_verdict(fil))
    return _proposer(pilote, issue, numero, consigne, encore=len(rates) + 1 < ESSAIS_DE_PROPOSITION)


def sans_attendre(pilote, palier, ouvertes: list[Lot], fermes: list[Lot]) -> bool:
    """La suite que le CTO a proposée s'ouvre sans le « oui » du propriétaire,
    quand `[testeur] ouvre` le règle ainsi. C'est la dernière proposition,
    posée une fois l'étape jugée : après la note de démo, que le testeur ait
    joué ou non, ou après ce que le propriétaire a écrit. Elle ne s'ouvre pas
    si le propriétaire a écrit depuis : le CTO repropose d'abord. Le compte
    des « non tenue » de suite ne monte que pour une correction. N'appelle
    aucun agent."""
    if not pilote.projet.testeur_ouvre:
        return False
    issue = issue_du_palier(pilote.gh, ouvertes)
    if issue is None:
        return False
    commentaires = pilote.gh.issue(issue.numero).get("comments") or []
    fil = _fil(commentaires, pilote.projet.proprietaire)
    if fil.proposition is None or fil.siens or not 0 <= fil.debut < fil.rang_proposition:
        return False
    if not (fil.a_parle or 0 <= fil.rang_demo < fil.rang_proposition):
        return False
    # Un verdict rendu après la proposition ne l'a pas inspirée : il ne la qualifie pas.
    verdict = _verdict(fil) if fil.rang_verdict < fil.rang_proposition else ""
    refus = refus_de_suite(issue.corps) + 1 if fil.proposition.get("corrige") else 0
    par = CTO if fil.a_parle or not verdict else TESTEUR
    numero = lots.numero_de_palier(issue.titre) or (palier.numero if palier else 0)
    ouvrir_le_palier(pilote, issue, palier, numero + 1, fil.proposition.get("sortie") or {}, verdict=verdict,
                     par=par, refus=refus)
    return False


def d_avance(pilote, palier, ouvertes: list[Lot], fermes: list[Lot]) -> bool:
    """La démo de l'étape est posée, aucune proposition n'attend et le
    propriétaire n'a encore rien écrit : le CTO propose la suite, d'avance.
    C'est l'étape suivante de `CAP.md`, avec les défauts que le testeur
    demande de corriger d'abord ; ou, s'il a jugé l'étape non tenue, ce qui la
    corrige. Vrai quand le CTO a été appelé."""
    issue = issue_du_palier(pilote.gh, ouvertes)
    if issue is None:
        return False
    commentaires = pilote.gh.issue(issue.numero).get("comments") or []
    fil = _fil(commentaires, pilote.projet.proprietaire)
    if fil.rang_demo < 0 or fil.proposition is not None or fil.siens:
        return False
    rates = _rates(commentaires, fil.rang_demo)
    if not cto_a_rappeler(rates, pilote.maintenant()):
        return False
    numero = lots.numero_de_palier(issue.titre) or (palier.numero if palier else 0)
    etat, a_revoir = etat_du_palier(pilote, numero, ouvertes, fermes)
    verdict = _verdict(fil)
    # Sans le propriétaire pour arrêter les tours de correction, le CTO tranche
    # au bout de `refus_max` « non tenue » de suite : l'étape suivante part.
    refus = refus_de_suite(issue.corps) + 1 if verdict == testeur_mod.NON_TENUE else 0
    tranche = pilote.projet.testeur_ouvre and refus >= pilote.projet.testeur_refus_max
    consigne = consignes.palier(pilote.projet, numero=numero, note_du_proprietaire="", etat_du_palier=etat,
                                a_revoir="\n".join(f"- {l}" for l in a_revoir), d_avance=True,
                                rapport_du_testeur=fil.rapport, verdict_du_testeur=verdict,
                                refus_de_suite=refus if tranche else 0)
    return _proposer(pilote, issue, numero, consigne, encore=len(rates) + 1 < ESSAIS_DE_PROPOSITION, d_avance=True,
                     verdict=verdict, tranche=tranche)


def _proposer(pilote, issue: Lot, numero: int, consigne: str, *, encore: bool, d_avance: bool = False,
              verdict: str = "", tranche: bool = False) -> bool:
    """Le CTO est appelé, et ce qu'il rend est posé sur l'issue de l'étape :
    le palier `numero + 1`. `verdict` : celui du testeur, quand la suite se
    propose d'avance en le connaissant ; « non tenue » en fait une correction,
    jamais dite atteinte, sauf quand le CTO `tranche` après trop de tours de
    correction : il propose alors l'étape suivante. `encore` : s'il ne rend
    rien, il est rappelé au tour suivant ; sinon, après
    `HEURES_ENTRE_RAPPELS_DU_CTO`. Vrai quand le CTO a été appelé."""
    appel = agents_mod.Appel(role=CTO, lecture_seule=True, consigne=consigne,
                             schema=consignes.schema_palier(pilote.projet), jours_max=pilote.projet.jours_max)
    res = pilote._invoquer(CTO, appel, pilote.projet.racine, lot=issue.numero)
    if res.attente:
        pilote.noter(issue.numero, "attente", f"CTO : {res.raison}")
        return True
    sortie = res.sortie if res.reussi else None
    fiches = [f for f in (sortie or {}).get("fiches") or [] if isinstance(f, dict) and f.get("titre")]
    if not sortie or not fiches:
        raison = "coupé par son délai" if res.coupe else f"code {res.code}" if not res.reussi else "sans fiche"
        dans = "une heure" if HEURES_ENTRE_RAPPELS_DU_CTO == 1 else f"{HEURES_ENTRE_RAPPELS_DU_CTO} heures"
        # L'instant de l'échec entre dans sa marque : le rappel suivant s'y mesure.
        pilote.gh.commenter_issue(issue.numero, f"🤖 **CTO** ({res.agent or '—'}) n'a pas rendu le palier suivant "
                                                f"({raison}). "
                                  + ("Le pilote le rappelle au tour suivant." if encore else
                                     f"Le pilote le rappelle dans {dans}, et tant qu'il n'a rien rendu.") + "\n\n"
                                  + marque(**pilote._champs(CTO, res, etat=lots.COUPE if res.coupe else lots.ECHEC,
                                                            quand=pilote.maintenant().isoformat(timespec="seconds"))))
        pilote.noter(issue.numero, "CTO en échec", f"le palier suivant : {raison}", str(res.agent or ""))
        return True
    sortie["fiches"] = fiches
    non_tenue = d_avance and verdict == testeur_mod.NON_TENUE
    corrige = non_tenue and not tranche
    if non_tenue:
        sortie["palier_atteint"] = False
    if tranche:
        sortie["tranche"] = True
    au_oui = "« oui »** pour ouvrir ces lots, ou dis ce qu'il faut changer."
    apres_avoir_joue = "Joue le build figé de la note ci-dessus, puis **réponds " + au_oui
    seule = ("Ces lots s'ouvrent au prochain tour, sans t'attendre. Joue le build figé quand tu veux : ce que tu "
             "écris ici passe devant, et ton « non » fait reproposer la suite.")
    ouvre = pilote.projet.testeur_ouvre
    if tranche:
        entete = ("tranche : le testeur a jugé l'étape non tenue, et la chaîne ne fait pas un tour de correction "
                  "de plus. Il propose l'étape suivante, et y emporte les défauts qui restent.")
    elif corrige:
        entete = "propose la correction : le testeur a jugé l'étape non tenue."
    elif d_avance and verdict:
        entete = (f"propose l'étape suivante : le testeur a joué celle-ci "
                  f"(« {testeur_mod.EN_CLAIR[verdict].lower()} »), pas encore toi.")
    elif d_avance:
        entete = "propose l'étape suivante, d'avance : tu n'as pas encore joué celle-ci."
    else:
        entete = "propose le palier suivant, d'après ce que tu as écrit."
    appel_au_oui = seule if ouvre else apres_avoir_joue if d_avance else "**Réponds " + au_oui
    pilote.gh.commenter_issue(issue.numero, f"🤖 **CTO** ({res.agent}) {entete}\n\n"
                                            f"{proposition_en_clair(sortie, numero + 1)}\n\n{appel_au_oui}\n\n"
                              + marque(**pilote._champs(CTO, res, etat=PROPOSITION, sortie=sortie,
                                                        **({"corrige": True} if corrige else {}))))
    pilote.noter(issue.numero, "palier proposé", f"palier {numero + 1}, {len(fiches)} lot(s)", str(res.agent))
    return True


def ouvrir_le_palier(pilote, issue: Lot, palier, numero: int, sortie: dict, *, verdict: str = "",
                     par: str = "proprietaire", refus: int = 0) -> None:
    """Le jalon du palier, son issue et ses lots sont ouverts ; le palier
    d'avant se ferme avec ses lots encore ouverts, et la chaîne part. `par` :
    qui l'ouvre, le « oui » du propriétaire, le verdict du testeur, ou le CTO
    sans attendre personne. Le texte de la nouvelle issue garde
    ce verdict, ce qu'elle corrige et le compte des « non tenue » de suite :
    le testeur y relira l'étape qui reste à tenir."""
    titre = f"Palier {numero} — {(sortie.get('titre') or '').strip() or 'sans titre'}"
    pilote.gh.creer_jalon(titre)
    crees = pilote.ouvrir_les_fiches(sortie.get("fiches") or [], titre)
    # Quand le CTO a tranché, le palier ne corrige pas : il passe à l'étape suivante.
    non_tenu = verdict == testeur_mod.NON_TENUE and not sortie.get("tranche")
    suite = ("Dès que ces lots sont livrés, le build est figé et le testeur le joue ; son rapport et la note de démo "
             "arrivent ici, puis la suite. " + (
                 "La suite s'ouvre sans t'attendre. Joue quand tu veux : ce que tu écris ici passe devant."
                 if pilote.projet.testeur_ouvre else
                 "Joue quand tu veux : réponds « oui » pour l'ouvrir, ou écris ce qu'il faut changer."))
    corps = f"{(sortie.get('but') or '').strip()}\n\nSes lots : " + ", ".join(f"#{n}" for n in crees) + f"\n\n{suite}\n"
    if non_tenu:
        corps += (f"\nCe palier corrige le palier {numero - 1} (#{issue.numero}), que le testeur a jugé non tenu"
                  + (" : il s'est ouvert sur son verdict, sans t'attendre." if par == TESTEUR else ".") + "\n")
    elif par == TESTEUR:
        corps += (f"\nOuvert sur le verdict du testeur (« {testeur_mod.EN_CLAIR[verdict].lower()} », #{issue.numero}), "
                  "sans t'attendre : ton « non », écrit ici à tout moment, fait passer la correction devant.\n")
    elif par == CTO:
        corps += (f"\nOuvert sur la proposition du CTO (#{issue.numero}), sans t'attendre : ton « non », écrit ici "
                  "à tout moment, fait passer la correction devant.\n")
    if verdict:
        corps += "\n" + marque(role="pilote", etat=OUVERT, par=par, verdict=verdict, refus=refus,
                               **({"corrige": issue.numero} if non_tenu else {})) + "\n"
    nouvelle = pilote.gh.creer_issue(titre, corps, [lots.ETIQUETTE_PALIER], titre)
    try:
        pilote.gh.desepingler(issue.numero)
        pilote.gh.epingler(nouvelle)
    except Exception:  # noqa: BLE001 — une épingle manquée ne retient pas le palier
        pass
    atteint = ("non tenu d'après le testeur : le suivant le corrige" if non_tenu else
               f"{testeur_mod.EN_CLAIR[verdict].lower()} d'après le testeur" if par == TESTEUR else
               "atteint" if sortie.get("palier_atteint") else "clos sans être dit atteint")
    # Un lot que le CTO a sorti de l'étape (reporté, laissé de côté) ne
    # repartirait jamais seul : le CTO l'a lu dans l'état du palier, et a repris
    # ce qu'il fallait. Un lot qui travaille encore n'est pas touché.
    for lot, _ in _lots_du_palier(numero - 1, [Lot.de(i) for i in pilote.gh.issues()], []):
        if lot.etat == "bloque" and lots.attend_la_demo(pilote.gh.issue(lot.numero).get("comments") or []):
            pilote.gh.fermer_issue(lot.numero, f"🤖 **pilote** : le palier {numero} s'ouvre sans ce lot (#{nouvelle}) ; "
                                               "ce qui en restait est repris dans ses fiches s'il le fallait.\n\n"
                                               + marque(role="pilote", etat="clos", palier=numero), abandon=True)
    pilote.gh.fermer_issue(issue.numero, f"Palier {atteint}. Le suivant : #{nouvelle}.")
    if palier is not None:
        pilote.gh.fermer_jalon(palier.id)
    pilote.noter(nouvelle, "palier ouvert", f"{titre} : " + ", ".join(f"#{n}" for n in crees))


def attendre_le_build(pilote, depuis: datetime) -> tuple[str, str]:
    """Le build figé lancé à l'instant `depuis` : on le regarde jusqu'à ce
    qu'il finisse, `ATTENTE_DU_BUILD` secondes au plus. Rend son état
    (`construit`, `rate` ou `inacheve`) et l'adresse de son run."""
    # Deux minutes de marge : l'horloge du VPS n'est pas celle de GitHub.
    borne = f"{depuis - timedelta(minutes=2):%Y-%m-%dT%H:%M:%SZ}"
    run = None
    for regard in range(ATTENTE_DU_BUILD // PAS_DU_BUILD + 1):
        if regard:
            dormir(PAS_DU_BUILD)
        try:
            run = pilote.gh.run_lance("build-nuit.yml", borne)
        except Exception:  # noqa: BLE001 — GitHub qui ne répond pas une fois ne coupe pas l'attente
            continue
        if run is not None and run.get("status") == "completed":
            return ("construit" if run.get("conclusion") == "success" else "rate"), run.get("url") or ""
    return "inacheve", (run or {}).get("url") or ""


def _heures(marque_: dict, maintenant: datetime) -> float | None:
    """L'âge de la marque, en heures ; None quand son instant ne se lit pas.
    GitHub écrit ses instants avec un « Z »."""
    try:
        quand = datetime.fromisoformat((marque_.get("quand") or "").replace("Z", "+00:00"))
        return (maintenant - quand).total_seconds() / 3600
    except (TypeError, ValueError):
        return None


# Ce que la note de démo dit quand `TESTEUR_ACTIF = non`.
TESTEUR_EN_PAUSE = "le testeur est en pause"


def _sans_recit(marque_: dict) -> bool:
    """Ce passage du testeur a-t-il joué sans rendre un récit prouvé ? Un
    échec, une coupure, ou une attente posée après des gestes : il s'est
    arrêté en route. Une attente sans geste n'est pas un passage : il n'a pas
    eu le bureau."""
    if marque_.get("etat") in (lots.ECHEC, lots.COUPE):
        return True
    try:
        return marque_.get("etat") == lots.ATTENTE and int(marque_.get("gestes") or 0) > 0
    except (TypeError, ValueError):
        return False


def suite_du_testeur(siennes: list[dict], maintenant: datetime) -> tuple[str, str]:
    """Ce que le pilote fait d'un testeur déjà envoyé, d'après ses marques sur
    l'issue de l'étape : `attendre` (il joue, ou vient de dire qu'il attend le
    bureau), `renvoyer` (son attente a un quart d'heure, son envoi est resté
    sans réponse, son récit ne prouvait rien), ou `noter` : il a rendu son
    verdict, ou il n'a pas pu jouer et la note de démo part sans lui. Un
    passage arrêté après des gestes compte comme un passage sans récit :
    `ECHECS_DU_TESTEUR` de ces passages, et il n'est plus renvoyé. Avec la
    décision, sa raison."""
    derniere = siennes[-1]
    if derniere.get("etat") == testeur_mod.JOUE:
        return "noter", ""
    raison = (derniere.get("raison") or "").strip()
    echecs = sum(1 for m in siennes if _sans_recit(m))
    if echecs >= ECHECS_DU_TESTEUR:
        return "noter", f"{echecs} passages sans récit prouvé" + (f" : {raison}" if raison else "")
    age = _heures(derniere, maintenant)
    if derniere.get("etat") == lots.ENVOYE and (age is None or age < HEURES_SILENCE_TESTEUR):
        return "attendre", "joue le build figé, ou attend que le PC le prenne"
    envois = [h for h in (_heures(m, maintenant) for m in siennes if m.get("etat") == lots.ENVOYE) if h is not None]
    if envois and max(envois) >= HEURES_SANS_TESTEUR:
        return "noter", f"il n'a pas pu jouer en {HEURES_SANS_TESTEUR} heures" + (f" : {raison}" if raison else "")
    if derniere.get("etat") == lots.ENVOYE:
        return "renvoyer", "son envoi est resté sans réponse"
    if age is not None and age < HEURES_ATTENTE_TESTEUR:
        return "attendre", "attend pour jouer" + (f" ({raison})" if raison else "")
    return "renvoyer", raison or "son passage n'a rien rendu"


def envoyer_le_testeur(pilote, issue: Lot, numero: int, pourquoi: str = "") -> str:
    """Le testeur part jouer le build figé sur le PC ; la marque de l'envoi
    attend sa réponse sur l'issue de l'étape."""
    build = f"palier-{numero}"
    if not pilote.gh.pc_actif():
        return "RIEN — le PC est en pause : le testeur part à la reprise"
    pilote.gh.lancer_workflow(WORKFLOW_DU_TESTEUR, pilote.projet.branche_base, {})
    quand = pilote.maintenant().isoformat(timespec="seconds")
    encore = f" de nouveau ({pourquoi})" if pourquoi else ""
    pilote.gh.commenter_issue(
        issue.numero, f"🤖 **pilote** : le build figé `{build}` est construit, et le testeur est envoyé{encore} au PC "
                      "pour le jouer par l'écran, avant la note de démo. Il attend que l'écran soit libre : dix "
                      f"minutes sans clavier ni souris. Tu peux jouer sans l'attendre : `D:\\Larsen\\builds\\{build}"
                      "\\Jouer.cmd`.\n\n" + marque(role=TESTEUR, etat=lots.ENVOYE, quand=quand, build=build))
    pilote.noter(issue.numero, "testeur envoyé au PC", build + (f" ({pourquoi})" if pourquoi else ""))
    return f"le testeur est envoyé au PC pour jouer {build}"


def build_a_refaire(etat_du_build: str, manques: int) -> bool:
    """Le build figé qui vient de manquer est-il relancé au regard suivant ?
    Oui tant qu'il n'a pas eu `ESSAIS_DU_BUILD` essais, `manques` étant ceux
    d'avant celui-ci. Un PC en pause ne construira pas : rien n'est relancé,
    la note part."""
    return etat_du_build in ("rate", "inacheve") and manques + 1 < ESSAIS_DU_BUILD


def figer_le_build(pilote, issue: Lot, numero: int, publication: bool, *, essai: int = 1) -> tuple[str, str, str]:
    """Le PC fige un build de l'étape, et le pilote attend qu'il soit
    construit. Rend son état (`construit`, `rate`, `inacheve`, `pause` ou
    `sans`), ce que la note doit en savoir, et ce qu'elle en dit en tête :
    rien quand il est construit. `essai` : le rang de ce lancement pour
    l'étape."""
    build = f"palier-{numero}"
    if not pilote.gh.pc_actif():
        return "pause", "le PC est en pause : il n'a pas été construit", " (le PC est en pause : il n'a pas été construit)"
    if not publication:
        return "sans", "non lancé : essai sans publication", ""
    lance = pilote.maintenant()
    pilote.gh.lancer_workflow("build-nuit.yml", pilote.projet.branche_base, {"nom": build})
    etat_du_build, adresse = attendre_le_build(pilote, lance)
    pilote.noter(issue.numero, "build figé", f"{build} : {etat_du_build}")
    ou = f" ({adresse})" if adresse else ""
    fois = f", {essai} fois de suite" if essai > 1 else ""
    attendu = f"⚠️ pas encore construit après {ATTENTE_DU_BUILD // 60} minutes d'attente{fois}"
    construit, en_tete = {
        "construit": (f"construit à l'instant{ou}", ""),
        "rate": (f"⚠️ sa construction a échoué{fois}{ou} : le dossier porte un build plus ancien, ou rien",
                 f" (⚠️ sa construction a échoué{fois}{' : ' + adresse if adresse else ''})"),
        "inacheve": (f"{attendu}{ou}", f" ({attendu})"),
    }[etat_du_build]
    return etat_du_build, construit, en_tete


def lots_qui_retiennent_la_demo(pilote, siens: list[tuple[Lot, bool]], fermes: list[Lot]) -> list[Lot]:
    """Les lots ouverts de l'étape qui peuvent encore y aboutir. Un lot que le
    CTO a reporté ou laissé au propriétaire, ou qu'il n'a pas pu débloquer, ne
    repartira pas seul : il ne retient pas la démo, ni les lots qui
    l'attendent. Sans cela, l'étape attendrait le propriétaire."""
    ouverts = [l for l, ouvert in siens if ouvert]
    hors_etape = [l.numero for l in ouverts if l.etat == "bloque"
                  and lots.attend_la_demo(pilote.gh.issue(l.numero).get("comments") or [])]
    retenus = lots.retenus_par(ouverts, hors_etape, fermes)
    return [l for l in ouverts if l.numero not in retenus]


def demo_si_videe(pilote, *, publication: bool = True) -> str:
    """Dès que l'étape n'a plus de lot qui puisse y aboutir, une fois par
    étape, à toute heure : son build est figé, le testeur est envoyé le
    jouer, et la note de démo part quand il a rendu son verdict, ou qu'il n'a
    pas pu jouer. Les lots sortis de l'étape y sont dits « arrêtés ». Chaque
    regard fait le pas que les marques de l'issue disent venu. Un build qui
    manque est relancé au regard suivant, `ESSAIS_DU_BUILD` fois en tout ;
    ensuite, ou quand le PC est en pause, la note part sans build. Chaîne en
    pause, la démo ne fait rien."""
    if not pilote.gh.chaine_active():
        return f"RIEN — chaîne en pause ({VARIABLE_CHAINE} = non)"
    ouvertes = [Lot.de(i) for i in pilote.gh.issues("open")]
    fermes = [Lot.de(i) for i in pilote.gh.issues("closed")]
    issue = issue_du_palier(pilote.gh, ouvertes)
    if issue is None:
        return "RIEN — aucune issue de palier ouverte"
    numero = lots.numero_de_palier(issue.titre) or 0
    siens = _lots_du_palier(numero, ouvertes, fermes)
    if not siens:
        return "RIEN — l'étape n'a encore aucun lot"
    reste = sorted(l.numero for l in lots_qui_retiennent_la_demo(pilote, siens, fermes))
    if reste:
        return "RIEN — l'étape a encore des lots ouverts : " + ", ".join(f"#{n}" for n in reste)
    commentaires = pilote.gh.issue(issue.numero).get("comments") or []
    if any(m.get("etat") == DEMO for m in lots.marques(commentaires)):
        return "RIEN — la note de démo de l'étape est déjà posée"
    siennes = testeur_mod.marques_du_testeur(commentaires)
    testeur_actif = pilote.gh.testeur_actif()
    if not siennes:
        manques = sum(1 for m in lots.marques(commentaires) if m.get("role") == "pilote" and m.get("etat") == BUILD_MANQUE)
        etat_du_build, construit, en_tete = figer_le_build(pilote, issue, numero, publication, essai=manques + 1)
        if etat_du_build == "construit" and not testeur_actif:
            return _noter(pilote, issue, numero, ouvertes, fermes, construit, en_tete, publication,
                          sans_testeur=TESTEUR_EN_PAUSE)
        if etat_du_build == "construit":
            return envoyer_le_testeur(pilote, issue, numero)
        if build_a_refaire(etat_du_build, manques):
            # L'essai manqué se compte par sa marque : le regard suivant relance le build.
            build = f"palier-{numero}"
            pilote.gh.commenter_issue(
                issue.numero, f"🤖 **pilote** : le build figé `{build}` n'est pas construit{en_tete}. Il est relancé au "
                              "prochain regard ; s'il manque encore, la note de démo part sans lui.\n\n"
                              + marque(role="pilote", etat=BUILD_MANQUE, build=build, resultat=etat_du_build,
                                       quand=pilote.maintenant().isoformat(timespec="seconds")))
            return f"RIEN — le build figé {build} n'est pas construit{en_tete} : il est relancé au prochain regard"
        # Sans build, il n'y a rien à jouer : la note part, et dit pourquoi.
        return _noter(pilote, issue, numero, ouvertes, fermes, construit, en_tete, publication,
                      sans_build=etat_du_build in SANS_BUILD)
    if not testeur_actif and siennes[-1].get("etat") != testeur_mod.JOUE:
        # Mis en pause pendant son passage : la note ne l'attend plus.
        return _noter(pilote, issue, numero, ouvertes, fermes, "construit", "", publication,
                      sans_testeur=TESTEUR_EN_PAUSE)
    quoi, raison = suite_du_testeur(siennes, pilote.maintenant())
    if quoi == "attendre":
        return f"RIEN — le testeur {raison}"
    if quoi == "renvoyer":
        if not publication:
            return "RIEN — essai sans publication : le testeur n'est pas renvoyé"
        return envoyer_le_testeur(pilote, issue, numero, raison)
    return _noter(pilote, issue, numero, ouvertes, fermes,
                  "construit, puis joué par le testeur" if not raison else "construit", "", publication,
                  sans_testeur=raison)


def demo(pilote, *, publication: bool = True) -> str:
    """La démo de l'étape, tout de suite et sans attendre le testeur : le PC
    en fige un build, le pilote attend qu'il soit construit, et le CTO écrit
    la note d'une page sur l'issue de l'étape en sachant s'il l'est. Sans
    CTO, le pilote pose les faits tels quels : une démo ne se tait jamais."""
    ouvertes = [Lot.de(i) for i in pilote.gh.issues("open")]
    fermes = [Lot.de(i) for i in pilote.gh.issues("closed")]
    issue = issue_du_palier(pilote.gh, ouvertes)
    if issue is None:
        return "RIEN — aucune issue de palier ouverte"
    numero = lots.numero_de_palier(issue.titre) or 0
    jour = f"{pilote.maintenant():%Y-%m-%d}"
    commentaires = pilote.gh.issue(issue.numero).get("comments") or []
    if any(m.get("etat") == DEMO and m.get("jour") == jour for m in lots.marques(commentaires)):
        return f"RIEN — la note de démo du {jour} est déjà posée"
    etat_du_build, construit, en_tete = figer_le_build(pilote, issue, numero, publication)
    return _noter(pilote, issue, numero, ouvertes, fermes, construit, en_tete, publication,
                  sans_build=etat_du_build in SANS_BUILD)


def _noter(pilote, issue: Lot, numero: int, ouvertes: list[Lot], fermes: list[Lot], construit: str, en_tete: str,
           publication: bool, *, sans_testeur: str = "", sans_build: bool = False) -> str:
    """La note de démo du CTO sur l'issue de l'étape. `construit` et `en_tete`
    disent où en est le build figé ; `sans_testeur`, pourquoi le testeur n'a
    pas pu le jouer. S'il l'a joué, la note porte son verdict en tête, et le
    CTO écrit en ayant lu son rapport. `sans_build` : il n'a pas été
    construit ; la note le dit, et ni elle ni les faits ne nomment un lanceur
    qui n'existe pas."""
    jour = f"{pilote.maintenant():%Y-%m-%d}"
    fil = _fil(pilote.gh.issue(issue.numero).get("comments") or [], pilote.projet.proprietaire)
    etat, a_revoir = etat_du_palier(pilote, numero, ouvertes, fermes)
    siens = _lots_du_palier(numero, ouvertes, fermes)
    hors_lot = journal.issues_hors_lot(pilote.gh)
    couts = journal.table_des_couts(
        journal.mesures_des_lots(pilote.gh, pilote.projet, sorted({*(l.numero for l, _ in siens), *hors_lot})),
        {l.numero: l.titre for l, _ in siens} | hors_lot)
    build = f"palier-{numero}"
    du_build = "aucun à jouer" if sans_build else f"D:\\Larsen\\builds\\{build} (lancer {build}\\Jouer.cmd)"
    faits = (f"LE BUILD FIGÉ : {du_build} — {construit}\n\n"
             f"LES LOTS DU PALIER :\n"
             f"{etat or '(aucun)'}\n\nÀ REVOIR À LA DÉMO :\n" + ("\n".join(f"- {l}" for l in a_revoir) or "(rien)")
             + f"\n\nCE QUE L'ÉTAPE A COÛTÉ :\n{couts}")
    verdict = _verdict(fil) if not sans_testeur else ""
    if verdict:
        faits += ("\n\nCE QUE LE TESTEUR A TROUVÉ (il a joué ce build par l'écran seul, avant le propriétaire, sans "
                  f"connaître le code) :\n{fil.rapport}")
        en_tete += f"\n\nLe testeur l'a joué avant toi : **{testeur_mod.EN_CLAIR[verdict]}**. Son rapport est juste au-dessus."
    elif sans_testeur:
        faits += f"\n\nCE QUE LE TESTEUR A TROUVÉ :\n(il n'a pas pu jouer ce build : {sans_testeur})"
        en_tete += f"\n\nLe testeur n'a pas pu le jouer ({sans_testeur}) : personne n'a joué ce build avant toi."
    titre = issue.titre.split("—", 1)[-1].strip()
    appel = agents_mod.Appel(role=CTO, lecture_seule=True, jours_max=pilote.projet.jours_max,
                             consigne=consignes.note_de_demo(pilote.projet, numero=numero, titre=titre, faits=faits,
                                                             joue_par_le_testeur=bool(verdict)))
    res = pilote._invoquer(CTO, appel, pilote.projet.racine, lot=issue.numero)
    if res.reussi and "## Quoi essayer" in res.texte:
        note, signature = res.texte.strip(), f"Écrit par le CTO ({res.agent})."
    else:
        note = f"Le CTO n'a pas rendu sa note ({res.raison or f'code {res.code}'}). Les faits :\n\n```\n{faits}\n```"
        signature = "Écrit par le pilote, à partir des faits."
    a_jouer = "Pas de build figé à jouer" if sans_build else f"Le build figé : `D:\\Larsen\\builds\\{build}\\Jouer.cmd`"
    corps = f"# La démo du palier {numero} — {titre}\n\n{a_jouer}{en_tete}\n\n{note}\n\n<sub>{signature}</sub>"
    if publication:
        pilote.gh.commenter_issue(issue.numero, f"{corps}\n\n"
                                  + marque(**pilote._champs(CTO, res, etat=DEMO, jour=jour)))
    pilote.noter(issue.numero, "note de démo", f"palier {numero}", str(res.agent or "pilote"))
    return corps
