using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// L'aperçu des couches : quand l'équipement change, le morceau joue toutes les couches du nouveau plafond
    /// pendant <see cref="MesuresDApercu"/> mesures, à partir du premier début de mesure où une demande peut
    /// s'entendre (<see cref="CouchesDuMorceau.ProchaineMesure"/>), puis revient aux couches que le combo ouvre. Le
    /// héros tombé garde la première couche, aperçu ou non. L'aperçu se compte en mesures du morceau, lues sur
    /// l'horloge audio : le retour au combo tombe au premier échantillon de la mesure qui le suit, jamais avant ni
    /// après.
    /// </summary>
    public sealed class ApercuDesCouches
    {
        /// <summary>La couche qui joue toujours, le premier seuil du combo valant 0 : celle que garde le héros tombé.</summary>
        public const int PremiereCouche = 1;

        // La mesure où l'aperçu finit, la première qui revient au combo ; -1 sans aperçu.
        private long _fin = -1;

        public CouchesDuMorceau Plan { get; }

        public int MesuresDApercu { get; }

        /// <summary>Le plafond que joue l'aperçu en cours, ou le dernier ; 0 avant le premier changement d'équipement.</summary>
        public int Plafond { get; private set; }

        public ApercuDesCouches(CouchesDuMorceau plan, int mesuresDApercu)
        {
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            if (mesuresDApercu < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(mesuresDApercu), mesuresDApercu, "l'aperçu dure au moins une mesure");
            }
            MesuresDApercu = mesuresDApercu;
        }

        /// <summary>
        /// L'équipement vient de changer pour un plafond de <paramref name="plafond"/> couches, le jeu lisant
        /// <paramref name="echantillonLu"/> sur l'horloge audio : le plan reçoit le plafond pour la prochaine mesure,
        /// et l'aperçu dure jusqu'à <see cref="MesuresDApercu"/> mesures plus loin. Un nouveau changement pendant
        /// l'aperçu le relance. Quand la carte n'a plus de mesure, rien ne se programme.
        /// </summary>
        public void Equiper(int plafond, long echantillonLu)
        {
            if (plafond < 1 || plafond > Plan.NombreDeCouches)
            {
                throw new ArgumentOutOfRangeException(nameof(plafond), plafond, $"le plafond des couches est entre 1 et {Plan.NombreDeCouches}");
            }
            long mesure = Plan.ProchaineMesure(echantillonLu);
            if (mesure < 0)
            {
                _fin = -1;
                return;
            }
            Plafond = plafond;
            _fin = mesure + MesuresDApercu;
            Plan.Vouloir(plafond, echantillonLu);
        }

        /// <summary>
        /// Les couches que le morceau doit jouer, le jeu lisant <paramref name="echantillonLu"/> : la première couche
        /// si le héros est tombé ; le plafond de l'aperçu tant que la prochaine mesure n'est pas celle où il finit ;
        /// sinon <paramref name="couchesDuCombo"/>. Le plan ne reçoit une demande que si elles diffèrent de celles
        /// qu'il attend. Rend les couches voulues.
        /// </summary>
        public int Suivre(int couchesDuCombo, bool tombe, long echantillonLu)
        {
            if (couchesDuCombo < 0 || couchesDuCombo > Plan.NombreDeCouches)
            {
                throw new ArgumentOutOfRangeException(nameof(couchesDuCombo), couchesDuCombo, $"entre 0 et {Plan.NombreDeCouches} couches");
            }
            int voulues = couchesDuCombo;
            if (tombe)
            {
                voulues = PremiereCouche;
            }
            else if (_fin >= 0)
            {
                long prochaine = Plan.ProchaineMesure(echantillonLu);
                if (prochaine >= 0 && prochaine < _fin)
                {
                    voulues = Plafond;
                }
            }
            if (voulues != Plan.CouchesVoulues)
            {
                Plan.Vouloir(voulues, echantillonLu);
            }
            return voulues;
        }
    }
}
