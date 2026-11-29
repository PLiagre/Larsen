"""Un séparateur de substitution, pour juger l'outil sans Demucs."""

import numpy as np

from outils import pistes


class Partage:
    """Coupe le mélange en quatre parts de gains fixes, à sa propre fréquence, avec des échantillons de trop."""

    def __init__(self, frequence=44_100, canaux=2, en_trop=7, decalage_ms=0.0, gain=1.0):
        self.frequence, self.canaux = frequence, canaux
        self.en_trop, self.decalage_ms, self.gain = en_trop, decalage_ms, gain
        self.recu = None

    def separer(self, signal):
        self.recu = signal
        assert signal.ndim == 2 and signal.shape[1] == self.canaux and signal.dtype == np.float32
        x = signal.astype(np.float64)
        retard = int(round(self.decalage_ms * self.frequence / 1000.0))
        if retard:
            x = np.vstack([np.zeros((retard, self.canaux)), x[:-retard]])
        x = np.vstack([x, np.tile(x[-1:], (self.en_trop, 1))])
        parts = dict(zip(pistes.NOMS, (0.4, 0.3, 0.2, 0.1)))
        return {nom: self.gain * part * x for nom, part in parts.items()}
