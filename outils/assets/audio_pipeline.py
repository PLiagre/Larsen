"""Pipeline audio pour les effets sonores (SFX) et les pistes musicales.

Fournit quatre briques déterministes sans outil externe payant :
- synthèse procédurale 0 € (recette JSON ou presets de combat viking-électro) ;
- post-traitement (48 kHz, découpe des silences, fondu anti-clic, normalisation
  crête, variations subtiles de hauteur/timbre) ;
- contrôle qualité (fréquence, durée, silence, écrêtage, clic aux bornes) ;
- aperçu PNG autonome (forme d'onde et niveau, sans dépendance Pillow).
"""

from __future__ import annotations

from dataclasses import dataclass
from math import gcd
from pathlib import Path
import struct
import zlib

import numpy as np
from scipy.signal import butter, lfilter, resample_poly
import soundfile as sf

from .reglages import ReglagesAssets, charger

# Presets 0 € couvrant les sons essentiels d'un action roguelite musical.
PRESETS_SFX: dict[str, dict] = {
    "impact": {
        "duree_s": 0.28,
        "couches": [
            {"forme": "sine", "freq_debut": 150.0, "freq_fin": 42.0, "gain": 0.85, "attaque_ms": 2.0, "declin_ms": 220.0},
            {"forme": "noise", "filtre_hz": 1800.0, "gain": 0.45, "attaque_ms": 1.0, "declin_ms": 95.0},
        ],
    },
    "parade": {
        "duree_s": 0.42,
        "couches": [
            {"forme": "sine", "freq_debut": 620.0, "freq_fin": 590.0, "gain": 0.6, "attaque_ms": 1.5, "declin_ms": 380.0},
            {"forme": "sine", "freq_debut": 1480.0, "freq_fin": 1420.0, "gain": 0.45, "attaque_ms": 1.0, "declin_ms": 310.0},
            {"forme": "sine", "freq_debut": 2640.0, "freq_fin": 2580.0, "gain": 0.25, "attaque_ms": 1.0, "declin_ms": 180.0},
            {"forme": "noise", "filtre_hz": 4500.0, "gain": 0.25, "attaque_ms": 0.5, "declin_ms": 40.0},
        ],
    },
    "dash": {
        "duree_s": 0.24,
        "couches": [
            {"forme": "noise", "filtre_hz": 2400.0, "gain": 0.75, "attaque_ms": 18.0, "declin_ms": 180.0},
            {"forme": "sine", "freq_debut": 320.0, "freq_fin": 140.0, "gain": 0.35, "attaque_ms": 10.0, "declin_ms": 160.0},
        ],
    },
    "geste_juste": {
        "duree_s": 0.22,
        "couches": [
            {"forme": "sine", "freq_debut": 523.25, "freq_fin": 523.25, "gain": 0.55, "attaque_ms": 2.0, "declin_ms": 180.0},
            {"forme": "sine", "freq_debut": 783.99, "freq_fin": 783.99, "gain": 0.45, "attaque_ms": 2.0, "declin_ms": 160.0},
            {"forme": "triangle", "freq_debut": 1046.5, "freq_fin": 1046.5, "gain": 0.25, "attaque_ms": 4.0, "declin_ms": 120.0},
        ],
    },
    "ultime": {
        "duree_s": 0.75,
        "couches": [
            {"forme": "saw", "freq_debut": 110.0, "freq_fin": 55.0, "gain": 0.55, "attaque_ms": 12.0, "declin_ms": 680.0},
            {"forme": "sine", "freq_debut": 165.0, "freq_fin": 110.0, "gain": 0.65, "attaque_ms": 8.0, "declin_ms": 650.0},
            {"forme": "noise", "filtre_hz": 1200.0, "gain": 0.35, "attaque_ms": 15.0, "declin_ms": 400.0},
        ],
    },
    "ui_clic": {
        "duree_s": 0.08,
        "couches": [
            {"forme": "sine", "freq_debut": 880.0, "freq_fin": 660.0, "gain": 0.65, "attaque_ms": 1.0, "declin_ms": 55.0},
        ],
    },
}


@dataclass(frozen=True)
class MesureAudio:
    frequence: int
    canaux: int
    echantillons: int
    duree_s: float
    crete_dbfs: float
    rms_dbfs: float
    bord_debut: float
    bord_fin: float


def _dbfs(amplitude: float) -> float:
    return float(20.0 * np.log10(max(amplitude, 1e-12)))


def _enveloppe(n: int, freq: int, attaque_ms: float, declin_ms: float) -> np.ndarray:
    t = np.arange(n, dtype=np.float64) / freq
    env = np.ones(n, dtype=np.float64)
    a_s = max(attaque_ms / 1000.0, 0.0)
    if a_s > 0:
        n_a = min(n, max(1, int(round(a_s * freq))))
        env[:n_a] = np.linspace(0.0, 1.0, n_a, endpoint=False)
    d_s = max(declin_ms / 1000.0, 1e-4)
    t_declin = np.maximum(0.0, t - a_s)
    env *= np.exp(-3.0 * t_declin / d_s)
    return env


def _couche(spec: dict, n: int, freq: int, rng: np.random.Generator, echelle_freq: float = 1.0) -> np.ndarray:
    forme = str(spec.get("forme", "sine")).lower()
    gain = float(spec.get("gain", 0.5))
    attaque_ms = float(spec.get("attaque_ms", 2.0))
    declin_ms = float(spec.get("declin_ms", 200.0))
    if forme == "noise":
        brut = rng.standard_normal(n)
        filtre_hz = float(spec.get("filtre_hz", 2000.0)) * echelle_freq
        coupure = min(max(filtre_hz / (0.5 * freq), 0.005), 0.95)
        b, a = butter(2, coupure, btype="low")
        signal = lfilter(b, a, brut)
    else:
        f0 = float(spec.get("freq_debut", 220.0)) * echelle_freq
        f1 = float(spec.get("freq_fin", f0)) * echelle_freq
        f_inst = np.linspace(f0, f1, n, dtype=np.float64)
        phase = 2.0 * np.pi * np.cumsum(f_inst) / freq
        if forme == "sine":
            signal = np.sin(phase)
        elif forme == "triangle":
            signal = 2.0 * np.abs(2.0 * ((phase / (2.0 * np.pi)) % 1.0) - 1.0) - 1.0
        elif forme == "saw":
            signal = 2.0 * ((phase / (2.0 * np.pi)) % 1.0) - 1.0
        elif forme == "square":
            signal = np.sign(np.sin(phase))
        else:
            raise ValueError(f"forme d'onde inconnue : {forme!r}")
    return gain * signal * _enveloppe(n, freq, attaque_ms, declin_ms)


def synthetiser_sfx(recette: dict, *, frequence: int = 48000, graine: int = 42,
                    echelle_freq: float = 1.0) -> np.ndarray:
    """Fabrique un signal mono flottant à partir d'une recette JSON ou d'un preset."""
    if "preset" in recette:
        nom = str(recette["preset"]).lower()
        if nom not in PRESETS_SFX:
            raise ValueError(f"preset SFX inconnu : {nom!r} (connus : {', '.join(sorted(PRESETS_SFX))})")
        base = dict(PRESETS_SFX[nom])
        base.update({k: v for k, v in recette.items() if k != "preset"})
        recette = base
    duree = float(recette.get("duree_s", 0.3))
    if duree <= 0:
        raise ValueError(f"duree_s doit être > 0, pas {duree}")
    n = max(1, int(round(duree * frequence)))
    couches = recette.get("couches") or []
    if not couches:
        raise ValueError("la recette audio ne déclare aucune couche")
    rng = np.random.default_rng(graine)
    somme = np.zeros(n, dtype=np.float64)
    for spec in couches:
        somme += _couche(spec, n, frequence, rng, echelle_freq=echelle_freq)
    return somme


def synthetiser_boucle_musicale(bpm: float, mesures: int = 8, *, frequence: int = 48000,
                                graine: int = 7) -> np.ndarray:
    """Fabrique une boucle viking-électro de référence à tempo mathématiquement
    constant (grosse caisse sur chaque temps, caisse claire sur 2/4, basse
    darksynth), compatible avec `outils/decouper.py` (dérive ≈ 0 ms)."""
    if bpm <= 0 or mesures < 1:
        raise ValueError("bpm et mesures doivent être positifs")
    temps_total = mesures * 4
    echantillons_par_temps = int(round(frequence * 60.0 / bpm))
    n = temps_total * echantillons_par_temps
    signal = np.zeros(n, dtype=np.float64)
    rng = np.random.default_rng(graine)
    t_total = np.arange(n, dtype=np.float64) / frequence
    # Basse darksynth rythmique sur croches.
    notes = (55.0, 55.0, 65.41, 55.0, 73.42, 65.41, 55.0, 49.0)
    for k in range(temps_total):
        debut = k * echantillons_par_temps
        fin = min(n, debut + int(0.18 * frequence))
        m = fin - debut
        t = np.arange(m, dtype=np.float64) / frequence
        # Grosse caisse franche sur chaque temps pour une ancre rythmique nette.
        f_kick = 135.0 * np.exp(-t * 24.0) + 46.0
        kick = 0.72 * np.sin(2.0 * np.pi * np.cumsum(f_kick) / frequence) * np.exp(-t * 14.0)
        signal[debut:fin] += kick
        # Caisse claire / frappe tribale sur les temps pairs.
        if k % 2 == 1:
            bruit = rng.standard_normal(m)
            b, a = butter(2, min(3200.0 / (0.5 * frequence), 0.9), btype="low")
            signal[debut:fin] += 0.32 * lfilter(b, a, bruit) * np.exp(-t * 18.0)
        # Basse sur la durée du temps.
        f_basse = notes[k % len(notes)]
        fin_b = min(n, debut + echantillons_par_temps)
        tb = t_total[debut:fin_b] - t_total[debut]
        basse = 0.24 * (np.sin(2.0 * np.pi * f_basse * tb) + 0.35 * np.sin(4.0 * np.pi * f_basse * tb))
        basse *= np.exp(-tb * 2.5)
        signal[debut:fin_b] += basse
    return signal


def post_traiter(signal: np.ndarray, frequence: int, reglages: ReglagesAssets, *,
                 decouper_silences: bool = True) -> tuple[np.ndarray, int]:
    """Rééchantillonne vers `frequence_cible`, découpe les silences de bord,
    applique un fondu cosinus anti-clic et normalise à `cible_crete_dbfs`."""
    x = np.asarray(signal, dtype=np.float64)
    if x.ndim == 1:
        x = x[:, np.newaxis]
    if frequence != reglages.frequence_cible:
        g = gcd(frequence, reglages.frequence_cible)
        up = reglages.frequence_cible // g
        down = frequence // g
        x = np.stack([resample_poly(x[:, c], up, down) for c in range(x.shape[1])], axis=1)
        frequence = reglages.frequence_cible
    if decouper_silences and x.shape[0] > 0:
        seuil = 10.0 ** (reglages.seuil_trim_dbfs / 20.0)
        enveloppe = np.max(np.abs(x), axis=1)
        actifs = np.flatnonzero(enveloppe >= seuil)
        if actifs.size > 0:
            marge = int(round(reglages.marge_trim_ms * frequence / 1000.0))
            debut = max(0, int(actifs[0]) - marge)
            fin = min(x.shape[0], int(actifs[-1]) + 1 + marge)
            x = x[debut:fin]
    # Fondu cosinus aux bords pour éliminer tout clic de discontinuité.
    n_fondu = min(x.shape[0] // 2, int(round(reglages.fondu_anti_clic_ms * frequence / 1000.0)))
    if n_fondu > 1:
        rampe = 0.5 * (1.0 - np.cos(np.linspace(0.0, np.pi, n_fondu)))
        x[:n_fondu] *= rampe[:, np.newaxis]
        x[-n_fondu:] *= rampe[::-1, np.newaxis]
    crete = float(np.max(np.abs(x))) if x.size else 0.0
    if crete > 0:
        cible = 10.0 ** (reglages.cible_crete_dbfs / 20.0)
        x = x * (cible / crete)
    return x, frequence


def ecrire_wav(chemin: Path, signal: np.ndarray, frequence: int) -> Path:
    chemin = Path(chemin)
    chemin.parent.mkdir(parents=True, exist_ok=True)
    sf.write(str(chemin), np.asarray(signal, dtype=np.float64), frequence, subtype="PCM_16")
    return chemin


def produire_sfx(recette: dict, sortie: Path, reglages: ReglagesAssets | None = None, *,
                 variations: int = 1) -> list[Path]:
    """Synthétise, post-traite et écrit un SFX et ses variations éventuelles."""
    reglages = reglages or charger()
    if variations < 1 or variations > reglages.variations_sfx_max:
        raise ValueError(f"variations doit être dans [1 ; {reglages.variations_sfx_max}], pas {variations}")
    sortie = Path(sortie)
    ecris: list[Path] = []
    graine_base = int(recette.get("graine", 42))
    for i in range(variations):
        # Légère variation de hauteur (±4 %) pour éviter la répétition mécanique.
        decalage = 0.0 if variations == 1 else ((i - (variations - 1) / 2.0) / max(variations - 1, 1)) * 0.08
        brut = synthetiser_sfx(recette, frequence=reglages.frequence_cible,
                               graine=graine_base + i * 17, echelle_freq=1.0 + decalage)
        propre, freq = post_traiter(brut, reglages.frequence_cible, reglages)
        cible = sortie if i == 0 else sortie.with_name(f"{sortie.stem}_v{i + 1}{sortie.suffix}")
        ecris.append(ecrire_wav(cible, propre, freq))
    return ecris


def mesurer_wav(chemin: Path) -> MesureAudio:
    data, freq = sf.read(str(chemin), always_2d=True, dtype="float64")
    if data.size == 0:
        return MesureAudio(freq, data.shape[1], 0, 0.0, -240.0, -240.0, 0.0, 0.0)
    crete = float(np.max(np.abs(data)))
    rms = float(np.sqrt(np.mean(data ** 2)))
    bord_debut = float(np.max(np.abs(data[0])))
    bord_fin = float(np.max(np.abs(data[-1])))
    return MesureAudio(
        frequence=freq,
        canaux=data.shape[1],
        echantillons=data.shape[0],
        duree_s=data.shape[0] / freq,
        crete_dbfs=_dbfs(crete),
        rms_dbfs=_dbfs(rms),
        bord_debut=bord_debut,
        bord_fin=bord_fin,
    )


def verifier_wav(chemin: Path, reglages: ReglagesAssets | None = None, *,
                 categorie: str = "son") -> tuple[MesureAudio | None, list[str]]:
    """Contrôle déterministe d'un WAV. Rend `(mesure, liste_des_fautes)`."""
    reglages = reglages or charger()
    chemin = Path(chemin)
    if not chemin.is_file():
        return None, [f"fichier audio introuvable : {chemin}"]
    try:
        data, freq = sf.read(str(chemin), always_2d=True, dtype="float64")
    except Exception as e:  # noqa: BLE001
        return None, [f"fichier audio illisible ({chemin.name}) : {e}"]
    fautes: list[str] = []
    if not np.all(np.isfinite(data)):
        fautes.append(f"{chemin.name} contient des échantillons NaN ou infinis")
        return None, fautes
    mesure = mesurer_wav(chemin)
    if mesure.echantillons == 0:
        return mesure, [f"{chemin.name} est vide (0 échantillon)"]
    if mesure.frequence != reglages.frequence_cible:
        fautes.append(f"{chemin.name} : fréquence {mesure.frequence} Hz au lieu de {reglages.frequence_cible} Hz")
    if mesure.crete_dbfs <= reglages.silence_dbfs:
        fautes.append(f"{chemin.name} est muet : crête {mesure.crete_dbfs:.1f} dBFS ≤ {reglages.silence_dbfs} dBFS")
    if mesure.crete_dbfs > reglages.crete_max_dbfs:
        fautes.append(f"{chemin.name} écrête : crête {mesure.crete_dbfs:.2f} dBFS > {reglages.crete_max_dbfs} dBFS")
    if categorie == "son":
        if mesure.duree_s < reglages.duree_sfx_min_s or mesure.duree_s > reglages.duree_sfx_max_s:
            fautes.append(f"{chemin.name} : durée {mesure.duree_s:.3f} s hors [{reglages.duree_sfx_min_s} ; "
                          f"{reglages.duree_sfx_max_s}] s")
        if mesure.bord_debut > reglages.seuil_clic_bord or mesure.bord_fin > reglages.seuil_clic_bord:
            fautes.append(f"{chemin.name} risque un clic aux bornes : début {mesure.bord_debut:.3f}, "
                          f"fin {mesure.bord_fin:.3f} (seuil {reglages.seuil_clic_bord})")
    return mesure, fautes


def _bloc_png(type_bloc: bytes, donnees: bytes) -> bytes:
    crc = zlib.crc32(type_bloc + donnees) & 0xFFFFFFFF
    return struct.pack(">I", len(donnees)) + type_bloc + donnees + struct.pack(">I", crc)


def _ecrire_png_rgb(chemin: Path, pixels: np.ndarray) -> Path:
    """Écrit une image RGB uint8 (H, W, 3) en PNG sans dépendance externe."""
    hauteur, largeur, _ = pixels.shape
    lignes = b"".join(b"\x00" + pixels[y].tobytes() for y in range(hauteur))
    ihdr = struct.pack(">IIBBBBB", largeur, hauteur, 8, 2, 0, 0, 0)
    png = (b"\x89PNG\r\n\x1a\n"
           + _bloc_png(b"IHDR", ihdr)
           + _bloc_png(b"IDAT", zlib.compress(lignes, level=6))
           + _bloc_png(b"IEND", b""))
    chemin.parent.mkdir(parents=True, exist_ok=True)
    chemin.write_bytes(png)
    return chemin


def rendre_apercu_wav(chemin_wav: Path, chemin_png: Path, *, largeur: int = 960, hauteur: int = 300) -> Path:
    """Génère un aperçu PNG de la forme d'onde (bleu glacier sur fond sombre)
    pour montrer le profil temporel du son directement dans une PR GitHub."""
    data, _ = sf.read(str(chemin_wav), always_2d=True, dtype="float64")
    mono = np.mean(data, axis=1) if data.size else np.zeros(1, dtype=np.float64)
    image = np.full((hauteur, largeur, 3), (18, 22, 30), dtype=np.uint8)
    milieu = hauteur // 2
    # Lignes de repère : 0, ±0.5, ±0.9.
    for ratio, couleur in ((0.0, (55, 68, 86)), (0.5, (34, 42, 54)), (0.9, (68, 42, 46))):
        decalage = int(round(ratio * (milieu - 12)))
        for y in {milieu - decalage, milieu + decalage}:
            if 0 <= y < hauteur:
                image[y, :, :] = couleur
    n = mono.size
    pas = max(1, n / largeur)
    for x in range(largeur):
        i0 = int(x * pas)
        i1 = min(n, max(i0 + 1, int((x + 1) * pas)))
        extrait = mono[i0:i1]
        vmin, vmax = float(np.min(extrait)), float(np.max(extrait))
        y_haut = max(4, min(hauteur - 5, int(round(milieu - vmax * (milieu - 12)))))
        y_bas = max(4, min(hauteur - 5, int(round(milieu - vmin * (milieu - 12)))))
        if y_haut > y_bas:
            y_haut, y_bas = y_bas, y_haut
        image[y_haut:y_bas + 1, x, :] = (79, 195, 247)
    return _ecrire_png_rgb(Path(chemin_png), image)
