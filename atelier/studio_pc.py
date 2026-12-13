"""Le côté PC de la chaîne secondaire d'assets (`asset-pc.yml`).

Exécute sur le PC Windows (où vivent Blender 5.2, Git LFS, GPU, Unity 6 et les
packs `Vendor`) la recette préparée par Neon sur le VPS :
1. prépare le worktree persistant `.atelier/chantiers/asset-pc` sur la branche
   `asset/<n>-<slug>` et y reprend la base, registres partagés compris ;
2. exécute `outils.assets.executer.executer_recette(...)` (Blender, audio,
   `outils/decouper.py`, ou connecteur abonné configuré) et contrôle le dépôt ;
3. si l'asset cible `unity/Assets/`, lance `Larsen.IntegrationStudio.Integrer`
   pour importer les fichiers, convertir les matières FBX en URP Lit et relier
   le slot dans `CatalogueDesAssetsStudio.asset`, puis joue les tests EditMode
   pertinents (`pc.TESTS_STUDIO`) et photographie le rendu réel en jeu ;
4. publie tous les aperçus PNG (Blender / forme d'onde + captures Unity en jeu)
   sur la branche `journal` ;
5. commit via Git LFS, pousse, met la PR prête et passe la main au CTO (Fable)
   pour validation (`PRET_RELECTURE_CTO`), ou au propriétaire si
   `validation_cto = false` — sans jamais fusionner seul.
"""

from __future__ import annotations

from datetime import datetime, timezone
import inspect
from pathlib import Path
import tempfile

from outils.assets import executer as exec_recette
from outils.assets import provenance as prov_mod

from . import captures, pc, studio
from .depot import Depot
from .github import GitHub
from .projet import Projet
from .verrous import AucunVerrou


def _marquer_attente(gh: GitHub, demande: studio.DemandeAsset, numero_pr: int | None,
                     raison: str, recette: str, maintenant, *, alerte: bool = False) -> None:
    """Dit sur la PR (ou l'issue) pourquoi le passage attend. Une attente que
    la chaîne ne lèvera pas seule et qui dure (`alerte`) s'annonce au
    propriétaire sous son propre titre, pour ne pas se perdre parmi les
    attentes ordinaires qui reviennent à chaque renvoi."""
    entete = ("🚨 **PC Studio** — attente longue, à toi de trancher" if alerte
              else "⏳ **PC Studio** — passage en attente")
    texte = (f"{entete} : {raison}\n"
             + studio.marque_studio(
                 etat=studio.ATTENTE_PC,
                 recette=recette,
                 quand=maintenant().isoformat(timespec="seconds"),
                 **({"alerte": True} if alerte else {}),
             ))
    if numero_pr is not None:
        gh.commenter_pr(numero_pr, texte)
    else:
        gh.commenter_issue(demande.numero, texte)


# Le slot d'un personnage livré dans `unity/Assets/Larsen/Modeles/<nom>/` :
# son nom suit le préfixe, et il n'entre pas au catalogue des assets.
PREFIXE_MODELE = "modele:"
# Les slots d'un décor, d'un objet ou d'une arme : `CatalogueDesAssetsStudio`
# range leur modèle sous le slot entier, et `ModeleObjet(slot)` l'y retrouve.
PREFIXES_DES_OBJETS = ("decor:", "objet:", "arme:")


def _scenario_capture_studio(slot: str) -> str:
    """Choisit le scénario de capture Unity qui montre l'asset intégré en jeu."""
    if slot == "heros":
        return "studio-heros"
    if slot.startswith("ennemi:"):
        return "studio-ennemis"
    if slot.startswith(PREFIXE_MODELE):
        return "studio-personnage"
    if _objet_du_slot(slot):
        return "studio-decor"
    return ""


def _modele_du_slot(slot: str) -> str:
    """Le nom du personnage qu'un slot `modele:<nom>` montre ; vide sinon."""
    return slot[len(PREFIXE_MODELE):] if slot.startswith(PREFIXE_MODELE) else ""


def _objet_du_slot(slot: str) -> str:
    """Le slot qu'un décor, un objet ou une arme du catalogue porte, que la
    capture `studio-decor` pose à côté du héros ; vide pour tout autre slot."""
    return slot if slot.startswith(PREFIXES_DES_OBJETS) and slot.partition(":")[2] else ""


def _reprendre_la_base(depot: Depot, chemin: Path) -> list[str]:
    """Fusionne la base dans la branche avant que la recette y soit rejouée :
    un asset validé à côté d'un autre ne peut entrer qu'à jour de la base. Un
    conflit limité aux registres se résout seul : ils sont pris tels que la
    base les porte, et la recette y récrit l'entrée de l'asset, dans la même
    poussée. Tout autre conflit annule la fusion et laisse la branche comme
    elle était. Rend les fichiers restés en conflit."""
    conflits = depot.fusionner_base(chemin)
    if conflits and set(conflits) <= set(studio.REGISTRES):
        # Pendant la fusion de la base dans la branche, « theirs » est la base.
        depot.git("checkout", "--theirs", "--", *conflits, cwd=chemin)
        depot.conclure_fusion(chemin)
        return []
    if conflits:
        depot.git_code("merge", "--abort", cwd=chemin)
    return conflits


def _appeler_tests_unity(tests_unity, chemin: Path, dossier: Path, filtre: str) -> tuple[int, int, str]:
    """Passe `filtre` à `tests_unity` s'il l'accepte, sans casser les doublures à 2 arguments."""
    try:
        sig = inspect.signature(tests_unity)
        accepte_filtre = "filtre" in sig.parameters or any(
            p.kind == inspect.Parameter.VAR_KEYWORD for p in sig.parameters.values()
        )
    except (TypeError, ValueError):
        accepte_filtre = False
    if accepte_filtre:
        return tests_unity(chemin, dossier, filtre=filtre)
    return tests_unity(chemin, dossier)


def travailler(projet: Projet, gh: GitHub, depot: Depot, *, issue: int, recette: str,
               chantier: str = studio.CHANTIER_ASSET_PC, vendor: Path | None = None,
               verrous=None, maintenant=None,
               executer_fn=None,
               verifier_fn=None,
               integrer_fn=pc.integrer_asset_studio,
               tests_unity=pc.jouer_les_tests,
               capturer_fn=pc.compiler_et_photographier,
               publier=captures.publier) -> list[str]:
    """Exécute la recette sur le PC, intègre l'asset dans Unity et répond toujours sur la PR."""
    if projet.studio is None:
        raise ValueError("atelier.toml ne déclare aucune section [studio]")
    if executer_fn is None:
        executer_fn = exec_recette.executer_recette
    if verifier_fn is None:
        from outils.assets import verifier as verif_mod
        verifier_fn = verif_mod.verifier_depot
    verrous = verrous or AucunVerrou()
    maintenant = maintenant or (lambda: datetime.now(timezone.utc))
    verrou = f"chantier-{chantier}"
    lignes: list[str] = []
    demande: studio.DemandeAsset | None = None
    numero_pr: int | None = None

    try:
        demande = studio.DemandeAsset.de(gh.issue(issue))
        branche = demande.branche(projet.studio.prefixe_branche)
        resume_pr = gh.pr_de_branche(branche)
        numero_pr = resume_pr["number"] if resume_pr else None
        if not verrous.prendre(verrou):
            _marquer_attente(gh, demande, numero_pr, f"le chantier `{chantier}` est déjà occupé", recette, maintenant)
            return [f"asset #{issue} attente — chantier occupé"]

        depot.fetch()
        chemin = depot.preparer(chantier, branche)
        base_en_conflit = _reprendre_la_base(depot, chemin)
        if vendor is not None:
            pc.lier_vendor(chemin, vendor)

        dossier_recette = chemin / recette
        res = executer_fn(dossier_recette, chemin, fournisseurs=projet.studio.fournisseurs)
        fautes = list(res.fautes)
        if not fautes:
            fautes.extend(verifier_fn(chemin))

        fichiers_unity = [f for f in res.fichiers_livres if f.startswith("unity/")]
        touche_unity = bool(fichiers_unity)
        slot = getattr(res, "slot", "") or ""
        integre_unity = False
        notes_unity: list[str] = []
        urls_apercus: list[str] = []
        jour = f"{maintenant():%Y-%m-%d}"

        with tempfile.TemporaryDirectory(prefix="studio-unity-", ignore_cleanup_errors=True) as tmp:
            tmp_path = Path(tmp)
            apercus_a_publier: list[Path] = list(res.apercus)

            if not fautes and touche_unity:
                # 1. Import automatique dans Unity + conversion URP Lit + liaison CatalogueDesAssetsStudio.
                if slot and integrer_fn is not None:
                    try:
                        ok_int, detail_int = integrer_fn(chemin, slot, fichiers_unity, tmp_path / "integration")
                        if not ok_int:
                            fautes.append(f"Intégration Unity en échec ({slot}) : {detail_int[:240]}")
                        else:
                            integre_unity = True
                            exec_recette.marquer_integre(
                                chemin / "assets" / "catalogue.json", res.id_asset, slot=slot, integre=True,
                            )
                            notes_unity.append(
                                f"- **Intégration Unity** : ✅ personnage `{_modele_du_slot(slot)}` importé dans "
                                f"`unity/Assets/Larsen/Modeles/`, son calage mesuré, hors du catalogue."
                                if _modele_du_slot(slot) else
                                f"- **Intégration Unity** : ✅ slot `{slot}` relié dans `CatalogueDesAssetsStudio.asset`."
                            )
                    except Exception as e:  # noqa: BLE001
                        notes_unity.append(f"- **Intégration Unity** : ⚠️ non jouée ({e}).")

                # 2. Tests EditMode dédiés aux assets (danger, intégration Studio, arène, projet).
                if not fautes and tests_unity is not None:
                    try:
                        joues, echecs, rates = _appeler_tests_unity(
                            tests_unity, chemin, tmp_path / "tests", pc.TESTS_STUDIO,
                        )
                        if joues == 0 or echecs:
                            fautes.append(f"Unity EditMode en échec ({echecs}/{joues}) : {rates[:240]}")
                        else:
                            notes_unity.append(f"- **Unity EditMode** : ✅ {joues} tests verts.")
                    except Exception as e:  # noqa: BLE001
                        notes_unity.append(f"- **Unity EditMode** : ⚠️ non joué ({e}).")

                # 3. Capture réelle en jeu dans l'arène URP pour les modèles 3D / animations.
                if not fautes and res.categorie in ("3d", "animation") and capturer_fn is not None:
                    scenario = _scenario_capture_studio(slot)
                    try:
                        ok_cap, imgs_cap, fin_cap = capturer_fn(chemin, tmp_path / "captures", scenario=scenario,
                                                                modele=_modele_du_slot(slot),
                                                                slot=_objet_du_slot(slot))
                        if ok_cap and imgs_cap:
                            for img in imgs_cap:
                                cible = tmp_path / f"{res.id_asset}_unity_{img.name}"
                                img.rename(cible)
                                apercus_a_publier.append(cible)
                            notes_unity.append(
                                f"- **Capture Unity en jeu** : ✅ {len(imgs_cap)} photo(s) "
                                f"({scenario or 'plan fixe'})."
                            )
                        else:
                            notes_unity.append(f"- **Capture Unity en jeu** : ⚠️ non aboutie ({fin_cap[:160]}).")
                    except Exception as e:  # noqa: BLE001
                        notes_unity.append(f"- **Capture Unity en jeu** : ⚠️ non jouée ({e}).")

            # Publication de tous les aperçus PNG (Blender / onde + captures Unity) sur `journal`.
            if apercus_a_publier:
                try:
                    urls_apercus = publier(depot, gh.depot, apercus_a_publier, f"assets/{jour}")
                except Exception:  # noqa: BLE001
                    urls_apercus = []

        # Retrait des chemins interdits avant commit LFS.
        changements = depot.changements(chemin)
        interdits = [f for f in changements if projet.studio.interdit(f, projet.interdits)]
        if interdits:
            depot.annuler(chemin, interdits)
            changements = [f for f in changements if f not in interdits]
        # Les aperçus PNG publiés sur `journal` n'ont pas besoin d'alourdir `assets/recettes/`.
        for p in res.apercus:
            if p.is_file() and p.is_relative_to(dossier_recette):
                p.unlink()
        changements = depot.changements(chemin)

        pr_obj = gh.pr(numero_pr) if numero_pr is not None else None
        marques_avant = studio.marques_studio((pr_obj or {}).get("comments") or [])
        session = studio.derniere_session(marques_avant)

        if fautes:
            liste_fautes = "\n".join(f"- {f}" for f in fautes)
            msg = (
                f"⚠️ **PC Studio** — les contrôles automatiques ont refusé la production de `{recette}` :\n\n"
                f"{liste_fautes}\n\nNeon va reprendre sa session pour corriger la recette.\n"
                + studio.marque_studio(
                    etat=studio.ECHEC_CONTROLE,
                    recette=recette,
                    fautes=fautes[:10],
                    session=session,
                    quand=maintenant().isoformat(timespec="seconds"),
                )
            )
            if numero_pr is not None:
                gh.commenter_pr(numero_pr, msg)
            else:
                gh.commenter_issue(issue, msg)
            lignes.append(f"asset #{issue} echec-controle — {len(fautes)} faute(s)")
            return lignes

        sha = depot.enregistrer(chemin, f"Asset #{issue} — livrables générés et intégrés sur PC ({res.id_asset})",
                                vide=not changements)
        depot.pousser(chemin, branche)

        if numero_pr is not None:
            gh.pr_prete(numero_pr)

        bloc_images = "\n".join(f"![{Path(u).name}]({u})" for u in urls_apercus)
        note_base = ([f"- **Base** : ⚠️ `{projet.branche_base}` n'a pas été reprise, conflit sur "
                      + ", ".join(f"`{f}`" for f in base_en_conflit[:8]) + "."] if base_en_conflit else [])
        bloc_notes = "\n".join([*(f"- {n}" for n in res.notes), *notes_unity, *note_base])
        bloc_fichiers = "\n".join(f"- `{f}`" for f in res.fichiers_livres)
        prov_path = chemin / "assets" / "provenance.json"
        resume_steam = prov_mod.rapport_steam(prov_path) if prov_path.is_file() else ""

        if projet.studio.validation_cto:
            gh.etiqueter(issue, ajouter=("en-cours",), retirer=("pret", "en-attente-validation"))
            entete = f"✅ **Asset produit et intégré — prêt pour validation du CTO** (`{res.id_asset}`, `{sha[:7]}`)"
            pied = (
                "Le CTO (Fable) va relire les aperçus (Blender + rendu Unity en jeu), "
                "l'intégration dans `CatalogueDesAssetsStudio.asset` et la provenance Steam avant fusion."
            )
            etat_suivant = studio.PRET_RELECTURE_CTO
            action_log = "pret-relecture-cto"
        else:
            gh.etiqueter(issue, ajouter=("en-attente-validation",), retirer=("en-cours", "pret"))
            entete = f"✅ **Asset prêt pour ta validation** (`{res.id_asset}`, `{sha[:7]}`)"
            pied = (
                f"@{projet.proprietaire} — **Fusionne cette PR** (ou réponds `oui`) pour livrer l'asset, "
                "ou écris ici les retouches souhaitées pour que Neon reprenne la recette."
            )
            etat_suivant = studio.PRET_VALIDATION
            action_log = "pret-validation"

        rapport = (
            f"{entete}\n\n"
            + (f"- **Slot jeu** : `{slot}`\n\n" if slot else "")
            + (f"### Aperçus\n{bloc_images}\n\n" if bloc_images else "")
            + f"### Livrables\n{bloc_fichiers or '- (aucun)'}\n\n"
            + (f"### Mesures et intégration\n{bloc_notes}\n\n" if bloc_notes else "")
            + (f"### Licence et déclaration Steam\n{resume_steam}\n\n" if resume_steam else "")
            + pied + "\n"
            + studio.marque_studio(
                etat=etat_suivant,
                sha=sha,
                recette=recette,
                slot=slot,
                integre=integre_unity,
                session=session,
                quand=maintenant().isoformat(timespec="seconds"),
            )
        )
        if numero_pr is not None:
            gh.commenter_pr(numero_pr, rapport)
        else:
            gh.commenter_issue(issue, rapport)
        lignes.append(f"asset #{issue} {action_log} — {len(res.fichiers_livres)} fichier(s)")
        return lignes
    except Exception as e:
        try:
            if demande is not None:
                # Une création Meshy en suspens depuis longtemps (`OperationMeshyEnSuspens.alerte`)
                # porte un message écrit pour le propriétaire : il passe entier, sans le nom de l'exception.
                alerte = getattr(e, "alerte", False) is True
                raison = str(e)[:700] if alerte else f"{type(e).__name__}: {str(e)[:500]}"
                _marquer_attente(gh, demande, numero_pr, raison, recette, maintenant, alerte=alerte)
        except Exception:  # noqa: BLE001
            pass
        raise
    finally:
        verrous.lacher(verrou)


def repondre_au_silence(projet: Projet, gh: GitHub, *, issue: int, raison: str,
                        maintenant=None) -> str:
    """Filet de sécurité de `asset-pc.yml` si le job PC tombe hors de Python."""
    if projet.studio is None:
        return "RIEN — [studio] non configuré"
    maintenant = maintenant or (lambda: datetime.now(timezone.utc))
    demande = studio.DemandeAsset.de(gh.issue(issue))
    resume = gh.pr_de_branche(demande.branche(projet.studio.prefixe_branche))
    numero_pr = resume["number"] if resume else None
    commentaires = (gh.pr(numero_pr) if numero_pr else gh.issue(issue)).get("comments") or []
    liste = studio.marques_studio(commentaires)
    if not liste or liste[-1].get("etat") != studio.ENVOYE:
        return f"RIEN — l'asset #{issue} n'attend pas le PC"
    recette = str(liste[-1].get("recette") or "")
    _marquer_attente(gh, demande, numero_pr, raison, recette, maintenant)
    return f"attente marquée sur l'asset #{issue}"
