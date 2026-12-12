"""La découpe d'un morceau généré : sa carte des temps et ses quatre pistes.

    python3 -m outils.decouper [morceau|dossier ...] [--sortie dossier] [--sans-pistes]
    py -m outils.decouper                       # sur le PC

Sans argument, la commande prend chaque morceau de `musique/depot/`. Un
morceau est un fichier audio, ou un dossier qui porte un `couches.txt` : ses
pistes, déposées en couches (`outils/couches.py`).

Pour un fichier, dans cet ordre : lire, mesurer les temps, refuser si la
dérive dépasse le seuil (sans rien séparer), séparer les pistes, vérifier
leur calage, écrire. Pour un dossier en couches : lire `couches.txt`,
assembler la piste de chaque couche, mesurer les temps sur leur somme,
refuser si la dérive dépasse le seuil, compter les mesures où chaque couche
se tait, écrire ; rien ne se sépare.

Un morceau accepté va dans `<sortie>/<nom>/`, où `<nom>` est le nom du
fichier sans son extension, ou celui du dossier : percussions.wav,
basse.wav, voix.wav, reste.wav, carte.txt et releve.txt. Un morceau refusé
n'écrit rien. Le relevé de chaque morceau s'imprime.

Codes de sortie :
    0  chaque morceau est accepté et écrit
    1  un morceau est refusé : vide, muet, sans temps, tempo qui flotte, pistes décalées,
       couches.txt faux, pistes déposées qui ne vont pas ensemble
    2  un fichier est illisible ou n'est ni mono ni stéréo, un argument est faux, les réglages sont faux
       ou le séparateur manque
"""

from __future__ import annotations

import argparse
from pathlib import Path
import shutil
import sys

try:
    from outils import audio, carte, couches, pistes
    from outils.reglages import Reglages, ReglagesRefuses, charger
    from outils.tempo import Mesure, MorceauRefuse, mesurer
except ImportError as manque:
    if __name__ != "__main__":
        raise
    print(f"la découpe demande numpy, scipy et soundfile ({manque.name} manque) : "
          "py -m pip install -r outils/requirements.txt (python3 sous Linux)", file=sys.stderr)
    sys.exit(2)

RACINE = Path(__file__).resolve().parents[1]
DEPOT = RACINE / "musique" / "depot"
MORCEAUX = RACINE / "musique" / "morceaux"

ACCEPTE, REFUSE, ERREUR = 0, 1, 2


class _Analyseur(argparse.ArgumentParser):
    """Un argument faux se dit en français, avec le code 2."""

    def error(self, message):
        self.print_usage(sys.stderr)
        self.exit(ERREUR, f"argument refusé : {message}\n")


def _analyseur() -> argparse.ArgumentParser:
    a = _Analyseur(prog="python3 -m outils.decouper",
                   description="Découpe un morceau généré : sa carte des temps et ses quatre pistes. "
                               "Un dossier qui porte un couches.txt est un morceau déposé en couches : "
                               "ses pistes sont la somme des fichiers de chaque couche, sans séparation.")
    a.add_argument("chemins", nargs="*", type=Path, metavar="morceau|dossier",
                   help="un morceau, un dossier en couches, ou un dossier dont chaque morceau et chaque "
                        f"sous-dossier en couches est pris (défaut : {DEPOT})")
    a.add_argument("--sortie", type=Path, default=MORCEAUX,
                   help=f"où chaque morceau accepté reçoit son dossier (défaut : {MORCEAUX})")
    a.add_argument("--sans-pistes", action="store_true",
                   help="mesurer et écrire la carte sans écrire les pistes (ni torch ni demucs)")
    return a


def _est_un_morceau(p: Path) -> bool:
    return (p.is_file() and p.suffix.lower() in audio.EXTENSIONS) or (p.is_dir() and couches.est_en_couches(p))


def _morceaux(chemins: list[Path]) -> list[Path]:
    """Les morceaux nommés : un fichier ou un dossier en couches tel quel, un autre dossier pour
    chacun de ses fichiers et de ses sous-dossiers en couches, dans l'ordre des noms."""
    trouves = []
    for chemin in chemins:
        if chemin.is_dir() and not couches.est_en_couches(chemin):
            trouves += sorted(p for p in chemin.iterdir() if _est_un_morceau(p))
        else:
            trouves.append(chemin)
    return trouves


def _nom(morceau: Path) -> str:
    """Le nom du dossier de sa découpe : celui d'un dossier en couches, celui d'un fichier sans son extension."""
    return morceau.name if morceau.is_dir() else morceau.stem


def releve(chemin: Path, *, signal=None, frequence: int | None = None, mesure: Mesure | None = None,
           ecrites: dict[str, Path] | None = None, resultat: pistes.Pistes | None = None,
           refus: str | None = None, rangement: couches.Rangement | None = None,
           parts: dict[str, couches.PartMuette] | None = None, complete: int | None = None) -> str:
    """Le relevé d'un morceau : ce qui a été mesuré et écrit, et le verdict. Un morceau déposé en
    couches dit aussi le rangement de ses fichiers, la part des mesures où chaque couche se tait,
    et le silence ajouté au fichier le plus court."""
    lignes = [f"morceau        {chemin}"]
    if signal is not None and frequence:
        lignes.append(f"durée          {signal.shape[0] / frequence:.3f} s : {signal.shape[0]} échantillons "
                      f"à {frequence} par seconde, {signal.shape[1]} canaux")
    if mesure is not None:
        lignes += [
            f"tempo trouvé   {mesure.tempo:.4f} battements par minute",
            f"premier temps  {mesure.decalage:.4f} s (le décalage de la carte)",
            f"temps vus      {int(mesure.vus.sum())} sur {mesure.vus.size} ; "
            f"écartés comme isolés : {int(mesure.ecartes.sum())}",
            f"dérive         {mesure.derive_ms:.2f} ms vers {mesure.instant_derive:.1f} s, "
            f"seuil {mesure.seuil_derive_ms:g} ms",
        ]
    if rangement is not None:
        for k, (nom, fichiers) in enumerate(rangement.par_piste().items(), start=1):
            ligne = f"{'couche ' + str(k):<15}{nom}.wav = {' + '.join(fichiers)}"
            if parts is not None:
                p = parts[nom]
                ligne += f" ; muette sur {p.muettes} des {p.mesures} mesures ({100.0 * p.part:.0f} %)"
            lignes.append(ligne)
        lignes.append(f"écartés        {', '.join(rangement.ecartes) or 'aucun'}")
    if complete is not None and frequence:
        lignes.append("longueurs      " + ("égales" if complete == 0 else
                                          f"le fichier le plus court est complété de "
                                          f"{1000.0 * complete / frequence:.1f} ms de silence"))
    lignes.append(f"verdict        {'refusé : ' + refus if refus else 'accepté'}")
    if ecrites and resultat is not None:
        if rangement is not None:
            lignes.append(f"pistes         en {resultat.sous_type}, déposées en couches, sans séparation")
        else:
            calage = ", ".join(f"{c.decalage} à {c.instant:.1f} s" for c in resultat.calages)
            lignes.append(f"pistes         en {resultat.sous_type}, calage de leur somme (échantillons) : {calage}")
        for nom, p in ecrites.items():
            x = resultat.pistes[nom]
            canaux = 1 if x.ndim == 1 else x.shape[1]
            lignes.append(f"  {p.name:<16} {x.shape[0]} échantillons à {resultat.frequence} par seconde, {canaux} canaux")
    return "\n".join(lignes) + "\n"


def _decouper(chemin: Path, sortie: Path, r: Reglages, separateur_de, sans_pistes: bool) -> tuple[int, str]:
    """(code, relevé) d'un morceau."""
    try:
        signal, frequence = audio.lire(chemin)
    except audio.MorceauIllisible as e:
        return ERREUR, releve(chemin, refus=str(e))
    if signal.shape[1] not in (1, 2):
        return ERREUR, releve(chemin, signal=signal, frequence=frequence,
                              refus=f"le morceau a {signal.shape[1]} canaux : la découpe lit un morceau mono ou stéréo")
    try:
        mesure = mesurer(signal, frequence, r)
    except MorceauRefuse as e:
        return REFUSE, releve(chemin, signal=signal, frequence=frequence, refus=e.raison)
    if mesure.refus:
        return REFUSE, releve(chemin, signal=signal, frequence=frequence, mesure=mesure, refus=mesure.refus)

    resultat = None
    if not sans_pistes:
        separateur = separateur_de()
        try:
            resultat = pistes.separer(signal, frequence, separateur, r)
        except MorceauRefuse as e:
            return REFUSE, releve(chemin, signal=signal, frequence=frequence, mesure=mesure, refus=e.raison)

    return ACCEPTE, _ecrire(chemin, sortie, mesure, resultat,
                            lambda ecrites: releve(chemin, signal=signal, frequence=frequence, mesure=mesure,
                                                   ecrites=ecrites, resultat=resultat))


def _decouper_couches(dossier: Path, sortie: Path, r: Reglages, sans_pistes: bool) -> tuple[int, str]:
    """(code, relevé) d'un morceau déposé en couches. Rien ne se sépare."""
    rangement = None
    try:
        rangement = couches.lire(dossier)
        assemblage = couches.assembler(dossier, rangement, r)
    except couches.CouchesRefusees as e:
        return REFUSE, releve(dossier, rangement=rangement, refus=e.raison)
    except audio.MorceauIllisible as e:
        return ERREUR, releve(dossier, rangement=rangement, refus=str(e))
    signal, frequence = assemblage.somme, assemblage.pistes.frequence
    signal = signal[:, None] if signal.ndim == 1 else signal
    avant = dict(signal=signal, frequence=frequence, rangement=rangement, complete=assemblage.complete)
    if assemblage.canaux not in (1, 2):
        return ERREUR, releve(dossier, **avant, refus=f"les pistes déposées ont {assemblage.canaux} canaux : "
                                                      "la découpe lit un morceau mono ou stéréo")
    try:
        mesure = mesurer(signal, frequence, r)
    except MorceauRefuse as e:
        return REFUSE, releve(dossier, **avant, refus=e.raison)
    if mesure.refus:
        return REFUSE, releve(dossier, **avant, mesure=mesure, refus=mesure.refus)

    parts = couches.parts_muettes(assemblage.pistes, mesure, r)
    resultat = None if sans_pistes else assemblage.pistes
    return ACCEPTE, _ecrire(dossier, sortie, mesure, resultat,
                            lambda ecrites: releve(dossier, **avant, mesure=mesure, parts=parts,
                                                   ecrites=ecrites, resultat=resultat))


def _ecrire(morceau: Path, sortie: Path, mesure: Mesure, resultat: pistes.Pistes | None, releve_de) -> str:
    """Écrit les pistes, la carte et le relevé d'un morceau accepté dans `<sortie>/<nom>/`, et rend le relevé.

    Tout s'écrit à côté, puis prend la place d'une découpe précédente : un
    dossier de sortie n'est jamais à moitié écrit. `releve_de` reçoit le
    chemin final de chaque piste écrite et rend le relevé."""
    nom = _nom(morceau)
    final = sortie / nom
    en_cours = sortie / f".{nom}.en-cours"
    shutil.rmtree(en_cours, ignore_errors=True)
    ecrites = pistes.ecrire(resultat, en_cours) if resultat is not None else {}
    carte.ecrire(mesure, en_cours / "carte.txt", nom=morceau.name)
    texte = releve_de({piste: final / p.name for piste, p in ecrites.items()})
    texte += f"écrit dans     {final}\n"
    (en_cours / "releve.txt").write_text(texte, encoding="utf-8", newline="\n")
    if final.exists():
        shutil.rmtree(final)
    en_cours.rename(final)
    return texte


def main(argv: list[str] | None = None, separateur: pistes.Separateur | None = None) -> int:
    args = _analyseur().parse_args(argv)
    try:
        r = charger()
    except ReglagesRefuses as e:
        print(f"réglages refusés : {e}", file=sys.stderr)
        return ERREUR
    chemins = args.chemins or [DEPOT]
    morceaux = _morceaux(chemins)
    if not morceaux:
        print(f"aucun morceau à découper dans {', '.join(map(str, chemins))} "
              f"({', '.join(audio.EXTENSIONS)})", file=sys.stderr)
        return ERREUR
    noms = [_nom(m) for m in morceaux]
    doubles = sorted({n for n in noms if noms.count(n) > 1})
    if doubles:
        print(f"deux morceaux portent le même nom, leurs découpes se remplaceraient : {', '.join(doubles)}",
              file=sys.stderr)
        return ERREUR

    construit: list[pistes.Separateur] = [separateur] if separateur is not None else []

    def separateur_de() -> pistes.Separateur:
        # Le séparateur ne se construit qu'au premier morceau accepté : la mesure seule n'importe pas torch.
        if not construit:
            construit.append(pistes.Demucs(r.modele_separation))
        return construit[0]

    code = ACCEPTE
    for i, chemin in enumerate(morceaux):
        try:
            if chemin.is_dir():
                resultat, texte = _decouper_couches(chemin, args.sortie, r, args.sans_pistes)
            else:
                resultat, texte = _decouper(chemin, args.sortie, r, separateur_de, args.sans_pistes)
        except pistes.SeparateurAbsent as e:
            print(f"le séparateur manque : {e}", file=sys.stderr)
            return ERREUR
        except OSError as e:
            print(f"{chemin} : la découpe ne s'écrit pas dans {args.sortie} ({e})", file=sys.stderr)
            return ERREUR
        print(("\n" if i else "") + texte, end="")
        code = max(code, resultat)
    return code


if __name__ == "__main__":
    sys.exit(main())
