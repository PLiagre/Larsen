"""La carte des temps d'un morceau mesuré, au format que l'horloge lit.

Le format est celui de docs/REGLES.md (« La carte des temps ») : du texte
UTF-8, une clé et sa valeur par ligne, `#` pour un commentaire. Un morceau
accepté est à tempo constant : la carte n'a que `tempo` et `decalage`, et le
temps k tombe à `decalage + k × 60 / tempo`. Les nombres s'écrivent avec un
point décimal et sans exposant, quelle que soit la langue de la machine. Un
morceau refusé n'a pas de carte : rien n'est écrit.
"""

from __future__ import annotations

import math
from pathlib import Path

from outils.tempo import Mesure


def nombre(x: float) -> str:
    """Un nombre fini, à point décimal, sans exposant, à la nanoseconde ou au
    milliardième de battement près."""
    if not math.isfinite(x):
        raise ValueError(f"un nombre de la carte doit être fini, reçu {x}")
    texte = f"{x:.9f}".rstrip("0").rstrip(".")
    return "0" if texte in ("", "-0") else texte


def texte(mesure: Mesure, nom: str | None = None) -> str:
    """Le texte de la carte ; lève `MorceauRefuse` si la dérive dépasse le seuil."""
    mesure.verifier()
    # Un nom ne doit pas finir le commentaire : un saut de ligne y ouvrirait une clé.
    titre = " ".join((nom or "").split())
    vus = int(mesure.vus.sum())
    lignes = [
        f"# la carte des temps{' de ' + titre if titre else ''}",
        f"# temps vus : {vus} sur {mesure.vus.size} ; écartés comme isolés : {int(mesure.ecartes.sum())}",
        f"# dérive {mesure.derive_ms:.2f} ms vers {mesure.instant_derive:.1f} s, seuil {mesure.seuil_derive_ms:g} ms",
        f"# {mesure.echantillons} échantillons à {mesure.frequence} par seconde, {mesure.duree:.3f} s",
        f"tempo {nombre(mesure.tempo)}",
        f"decalage {nombre(mesure.decalage)}",
    ]
    return "\n".join(lignes) + "\n"


def ecrire(mesure: Mesure, chemin: Path | str, nom: str | None = None) -> Path:
    """Écrit la carte à `chemin` et rend ce chemin. Un morceau refusé lève
    `MorceauRefuse` avant que rien ne soit écrit."""
    contenu = texte(mesure, nom)
    chemin = Path(chemin)
    chemin.parent.mkdir(parents=True, exist_ok=True)
    chemin.write_text(contenu, encoding="utf-8", newline="\n")
    return chemin
