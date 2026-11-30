"""Le côté PC de la chaîne secondaire d'assets (`asset-pc.yml`).

Exécute sur le PC Windows (où vivent Blender 5.2, Git LFS, GPU, Unity 6 et les
packs `Vendor`) la recette préparée par Neon sur le VPS :
1. prépare le worktree persistant `.atelier/chantiers/asset-pc` sur la branche
   `asset/<n>-<slug>` ;
2. exécute `outils.assets.executer.executer_recette(...)` (Blender, audio,
   `outils/decouper.py`, ou connecteur abonné configuré) ;
3. lance `outils.assets.verifier.verifier_depot(...)` et, si des fichiers ont
   été livrés sous `unity/Assets/`, joue les tests EditMode Unity ;
4. publie les aperçus PNG (turntable 3D / forme d'onde) sur la branche `journal` ;
5. commit via Git LFS, pousse, met la PR prête et passe l'issue en
   `en-attente-validation` pour le propriétaire — sans jamais auto-fusionner.
"""

from __future__ import annotations

from datetime import datetime, timezone
from pathlib import Path

from outils.assets import provenance as prov_mod

from . import captures, pc, studio
from .depot import Depot
from .github import GitHub
from .projet import Projet
from .verrous import AucunVerrou


def _marquer_attente(gh: GitHub, demande: studio.DemandeAsset, numero_pr: int | None,
                     raison: str, recette: str, maintenant) -> None:
    texte = (f"⏳ **PC Studio** — passage en attente : {raison}\n"
             + studio.marque_studio(
                 etat=studio.ATTENTE_PC,
                 recette=recette,
                 quand=maintenant().isoformat(timespec="seconds"),
             ))
    if numero_pr is not None:
        gh.commenter_pr(numero_pr, texte)
    else:
        gh.commenter_issue(demande.numero, texte)


def travailler(projet: Projet, gh: GitHub, depot: Depot, *, issue: int, recette: str,
               chantier: str = studio.CHANTIER_ASSET_PC, vendor: Path | None = None,
               verrous=None, maintenant=None,
               executer_fn=None,
               verifier_fn=None,
               tests_unity=pc.jouer_les_tests,
               publier=captures.publier) -> list[str]:
    """Exécute la recette sur le PC et répond toujours sur la PR."""
    if projet.studio is None:
        raise ValueError("atelier.toml ne déclare aucune section [studio]")
    if executer_fn is None:
        from outils.assets import executer as exec_recette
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
        if vendor is not None:
            pc.lier_vendor(chemin, vendor)

        dossier_recette = chemin / recette
        res = executer_fn(dossier_recette, chemin, fournisseurs=projet.studio.fournisseurs)
        fautes = list(res.fautes)
        if not fautes:
            fautes.extend(verifier_fn(chemin))

        # Si l'asset touche le projet Unity, on vérifie qu'il ne casse aucun test EditMode.
        touche_unity = any(f.startswith("unity/") for f in res.fichiers_livres)
        note_unity = ""
        if not fautes and touche_unity:
            import tempfile
            with tempfile.TemporaryDirectory(prefix="studio-unity-", ignore_cleanup_errors=True) as tmp:
                try:
                    joues, echecs, rates = tests_unity(chemin, Path(tmp))
                    if joues == 0 or echecs:
                        fautes.append(f"Unity EditMode en échec ({echecs}/{joues}) : {rates[:240]}")
                    else:
                        note_unity = f"\n- **Unity EditMode** : ✅ {joues} tests verts."
                except Exception as e:  # noqa: BLE001
                    note_unity = f"\n- **Unity EditMode** : ⚠️ non joué ({e})."

        # Publication des aperçus PNG sur la branche `journal`.
        urls_apercus: list[str] = []
        if res.apercus:
            jour = f"{maintenant():%Y-%m-%d}"
            try:
                urls_apercus = publier(depot, gh.depot, res.apercus, f"assets/{jour}")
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

        sha = depot.enregistrer(chemin, f"Asset #{issue} — livrables générés sur PC ({res.id_asset})", vide=not changements)
        depot.pousser(chemin, branche)

        if numero_pr is not None:
            gh.pr_prete(numero_pr)
        gh.etiqueter(issue, ajouter=("en-attente-validation",), retirer=("en-cours", "pret"))

        bloc_images = "\n".join(f"![{Path(u).name}]({u})" for u in urls_apercus)
        bloc_notes = "\n".join(f"- {n}" for n in res.notes)
        bloc_fichiers = "\n".join(f"- `{f}`" for f in res.fichiers_livres)
        prov_path = chemin / "assets" / "provenance.json"
        resume_steam = prov_mod.rapport_steam(prov_path) if prov_path.is_file() else ""
        rapport = (
            f"✅ **Asset prêt pour ta validation** (`{res.id_asset}`, `{sha[:7]}`)\n\n"
            + (f"### Aperçus\n{bloc_images}\n\n" if bloc_images else "")
            + f"### Livrables\n{bloc_fichiers or '- (aucun)'}\n\n"
            + (f"### Mesures\n{bloc_notes}{note_unity}\n\n" if (bloc_notes or note_unity) else "")
            + (f"### Licence et déclaration Steam\n{resume_steam}\n\n" if resume_steam else "")
            + f"@{projet.proprietaire} — **Fusionne cette PR** (ou réponds `oui`) pour livrer l'asset, "
              "ou écris ici les retouches souhaitées pour que Neon reprenne la recette.\n"
            + studio.marque_studio(
                etat=studio.PRET_VALIDATION,
                sha=sha,
                recette=recette,
                session=session,
                quand=maintenant().isoformat(timespec="seconds"),
            )
        )
        if numero_pr is not None:
            gh.commenter_pr(numero_pr, rapport)
        else:
            gh.commenter_issue(issue, rapport)
        lignes.append(f"asset #{issue} pret-validation — {len(res.fichiers_livres)} fichier(s)")
        return lignes
    except Exception as e:
        try:
            if demande is not None:
                _marquer_attente(gh, demande, numero_pr, f"{type(e).__name__}: {str(e)[:260]}", recette, maintenant)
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
