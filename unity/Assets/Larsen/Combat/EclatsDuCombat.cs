using UnityEngine;

namespace Larsen
{
    // Les éclats du combat : ceux qu'un coup porté fait partir de chaque cible touchée, et ceux d'un ennemi qui éclate en
    // tombant. Une réserve de taille fixe (`Capacite`, le plafond des éclats vivants des réglages du héros), fabriquée une
    // fois : aucune émission ni aucun pas n'alloue.
    //   - `Emettre` fait partir des éclats d'une origine, au sol dans un sens : leurs directions sont réparties sans hasard
    //     dans le cône de l'ouverture de part et d'autre du sens, à la même vitesse, à la même taille (déjà sous son
    //     plafond), pour la même durée, à la même couleur (son opacité déjà sous son plafond). Quand la réserve est pleine,
    //     le plus vieux laisse sa place.
    //   - `Avancer` les fait voler et vieillir en temps de l'image : ils vivent pendant l'arrêt sur image, comme l'éclat
    //     d'impact. Un éclat s'éteint en sa durée : son opacité va de celle de sa couleur à 0.
    public sealed class EclatsDuCombat
    {
        readonly Vector3[] positions;
        readonly Vector3[] vitesses;
        readonly float[] ages;
        readonly float[] durees;
        readonly float[] tailles;
        readonly Color[] couleurs;
        // La place du prochain éclat : la plus vieille émise.
        int suivant;

        public EclatsDuCombat(int capacite)
        {
            int n = Mathf.Max(0, capacite);
            positions = new Vector3[n];
            vitesses = new Vector3[n];
            ages = new float[n];
            durees = new float[n];
            tailles = new float[n];
            couleurs = new Color[n];
        }

        // Le plus d'éclats vivants ensemble.
        public int Capacite => positions.Length;
        // Les éclats émis depuis la fabrication ou le dernier `Vider`.
        public long Emis { get; private set; }

        // Les éclats vivants maintenant.
        public int Vivants
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Capacite; i++)
                    if (Vivant(i)) n++;
                return n;
            }
        }

        public bool Vivant(int i) => ages[i] < durees[i];
        public Vector3 Position(int i) => positions[i];
        public Vector3 Vitesse(int i) => vitesses[i];
        public float Taille(int i) => tailles[i];
        // La part de sa vie qui reste à l'éclat : 1 à son émission, 0 éteint.
        public float Reste(int i) => Vivant(i) ? 1 - ages[i] / durees[i] : 0;
        // Sa couleur maintenant : celle de son émission, son opacité réduite de ce qui reste de sa vie.
        public Color Couleur(int i)
        {
            var c = couleurs[i];
            c.a *= Reste(i);
            return c;
        }

        // Fait partir `nombre` éclats de `origine`, dans le cône de `ouverture` degrés de part et d'autre de `sensAuSol` (x
        // vers x, y vers z), à `vitesse` m/s, de côté `taille`, pour `duree` secondes, à `couleur`. Rend le nombre émis : 0
        // sans place, sans nombre ou sans durée.
        public int Emettre(Vector3 origine, Vector2 sensAuSol, int nombre, float vitesse, float ouverture, float taille, float duree, Color couleur)
        {
            if (Capacite == 0 || nombre <= 0 || !(duree > 0)) return 0;
            var axe = sensAuSol.sqrMagnitude > 0 ? sensAuSol.normalized : Vector2.up;
            for (int k = 0; k < nombre; k++)
            {
                float angle = nombre > 1 ? (-ouverture + (ouverture + ouverture) * k / (nombre - 1)) * Mathf.Deg2Rad : 0;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                var d = new Vector2(cos * axe.x - sin * axe.y, sin * axe.x + cos * axe.y);
                positions[suivant] = origine;
                vitesses[suivant] = new Vector3(d.x, 0, d.y) * vitesse;
                ages[suivant] = 0;
                durees[suivant] = duree;
                tailles[suivant] = taille;
                couleurs[suivant] = couleur;
                suivant = (suivant + 1) % Capacite;
            }
            Emis += nombre;
            return nombre;
        }

        // Fait passer `dt` secondes de l'image : chaque éclat vivant vole et vieillit.
        public void Avancer(float dt)
        {
            for (int i = 0; i < Capacite; i++)
            {
                if (!Vivant(i)) continue;
                positions[i] += vitesses[i] * dt;
                ages[i] += dt;
            }
        }

        // Éteint tous les éclats et remet le compte à zéro.
        public void Vider()
        {
            for (int i = 0; i < Capacite; i++)
            {
                ages[i] = 0;
                durees[i] = 0;
            }
            suivant = 0;
            Emis = 0;
        }
    }
}
