using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les cibles d'une mesure de la lisibilité (`LisibiliteDuLieu`) : le héros, et un ennemi de chaque type demandé autour de
    // lui, chacun à mi-annonce de son coup avec sa zone. La mesure sur la première scène et la capture du lieu les posent
    // ainsi, hors du jeu comme en jeu.
    //   - La place d'un ennemi est la première essayée, à des distances croissantes du héros et dans des directions
    //     régulières, son coup frappant dans des directions régulières : son corps et sa zone sur le sol (la zone à `debord`
    //     près), son corps et le départ de sa zone dans l'image de la caméra, son corps loin des autres corps (le héros et
    //     `autresCorps` compris), sa zone sans toucher une autre zone, un autre corps, ni le héros quand `zonesLoinDuHeros`.
    //   - L'annonce : à `tempsDeLaDecision`, chaque ennemi décide son coup vers un point devant lui, le héros posé là le
    //     temps de sa décision ; puis l'horloge est menée au milieu de l'annonce de chacun, dans l'ordre, et son automate, sa
    //     zone et son corps y sont lus une fois. Leurs composants sont alors éteints : ils gardent cette pose quelle que soit
    //     l'horloge ensuite, et aucun coup ne se résout. Le héros revient à sa place.
    // L'horloge ne recule jamais : `poserLeTemps` pose le temps du morceau en cours, et les milieux d'annonce viennent après
    // la décision.
    public sealed class CiblesDuLieu
    {
        public const string NOM_DU_HEROS = "héros";

        // Ce que les zones et les corps laissent entre eux, le rayon que la place d'un ennemi laisse au héros, et l'écart
        // entre deux corps.
        const float ECART_M = 0.3f;
        const float RAYON_DU_HEROS_M = 0.8f;
        const float ECART_DES_CORPS_M = 2.5f;
        // Ce qu'un point visé laisse au bord de l'image.
        const float MARGE_DE_L_IMAGE = 0.05f;
        // L'ennemi décide son coup vers un point à cette part de sa portée, ou de celle de son éveil si elle est plus courte :
        // il frappe sans approcher.
        const float PART_DE_LA_PORTEE = 0.8f;
        // Les places essayées autour du héros : à ces distances, dans ces directions, frappant dans ces directions.
        const float DISTANCE_MIN_M = 2.5f, DISTANCE_MAX_M = 9f, PAS_DE_DISTANCE_M = 0.5f;
        const int DIRECTIONS = 48;

        // Un cercle du plan du sol : de quoi juger qu'une zone, un corps ou le héros n'en touche pas un autre.
        public struct Rond
        {
            public Vector2 c;
            public float r;
        }

        // Ce que la pose des cibles lit et mène.
        public sealed class Lieu
        {
            public ControleDuHeros heros;
            public GestesDuHeros gestes;
            public HorlogeDuMorceau horloge;
            public CatalogueDesEnnemis catalogue;
            // La caméra de la photo, déjà à sa place : les cibles se posent dans son image.
            public Camera camera;
            // Les bornes du sol jouable, et la hauteur où le héros se tient.
            public Bounds sol;
            public float hauteurDuHeros;
            // Pose l'horloge au temps donné du morceau en cours.
            public Action<double> poserLeTemps;
            // Les corps qui sont déjà là, et qu'un ennemi ni sa zone ne touchent pas.
            public List<Rond> autresCorps = new List<Rond>();
        }

        readonly List<ControleDeLEnnemi> ennemis = new List<ControleDeLEnnemi>();

        public IReadOnlyList<ControleDeLEnnemi> Ennemis => ennemis;
        // Le héros, puis chaque ennemi et sa zone, dans l'ordre des codes de la photo.
        public List<CibleALire> Cibles { get; } = new List<CibleALire>();

        // Les types d'ennemis que les douze fichiers de la run font entrer, trouvés au catalogue : le couloir d'abord, puis du
        // plus large disque au plus petit, l'ordre où ils se placent le mieux.
        public static ReglagesDeLEnnemi[] TypesDeLaRun(CatalogueDesEnnemis catalogue)
        {
            if (catalogue == null) throw new InvalidOperationException("aucun catalogue des ennemis : les types de la run ne se trouvent pas");
            var noms = MesureDeLaCadence.SallesDeLaRun().SelectMany(s => s.Vagues).SelectMany(v => v.Ennemis).Select(e => e.Type).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();
            if (noms.Count == 0) throw new InvalidOperationException("les salles de la run ne font entrer aucun ennemi : la mesure ne prouve rien");
            return noms.Select(t => catalogue.Trouver(t) ?? throw new InvalidOperationException("le catalogue ne connaît pas le type « " + t + " » de la run"))
                .OrderByDescending(r => r.formeDeLaZone == FormeDeLaZone.Couloir ? float.MaxValue : r.rayonDeLaZone).ToArray();
        }

        // Les types d'ennemis que la salle `salle` fait entrer, trouvés au catalogue, dans l'ordre de `TypesDeLaRun` ; une salle
        // qui ne fait entrer aucun ennemi est une erreur.
        public static ReglagesDeLEnnemi[] TypesDeLaSalle(CatalogueDesEnnemis catalogue, Salle salle)
        {
            if (salle == null) throw new InvalidOperationException("aucune salle : ses types ne se trouvent pas");
            var noms = new HashSet<string>(salle.Vagues.SelectMany(v => v.Ennemis).Select(e => e.Type));
            var types = TypesDeLaRun(catalogue).Where(r => noms.Contains(r.type)).ToArray();
            if (types.Length == 0) throw new InvalidOperationException("la salle ne fait entrer aucun ennemi de la run : la mesure ne prouve rien");
            return types;
        }

        // Pose le héros en `ou` et un ennemi de chacun de `types` autour de lui, à mi-annonce. Une place introuvable est une
        // erreur qui dit, par raison, les places refusées.
        public static CiblesDuLieu Poser(Lieu lieu, Vector2 ou, IEnumerable<ReglagesDeLEnnemi> types, bool zonesLoinDuHeros, float debord, double tempsDeLaDecision)
        {
            var cibles = new CiblesDuLieu();
            try
            {
                cibles.PoserTout(lieu, ou, types, zonesLoinDuHeros, debord, tempsDeLaDecision);
            }
            catch
            {
                cibles.Retirer();
                throw;
            }
            return cibles;
        }

        void PoserTout(Lieu lieu, Vector2 ou, IEnumerable<ReglagesDeLEnnemi> types, bool zonesLoinDuHeros, float debord, double tempsDeLaDecision)
        {
            PlacerLeHeros(lieu, ou);
            var heros = new Rond { c = ou, r = RAYON_DU_HEROS_M };
            var occupes = zonesLoinDuHeros ? new List<Rond> { heros } : new List<Rond>();
            occupes.AddRange(lieu.autresCorps);
            var corps = new List<Rond> { heros };
            corps.AddRange(lieu.autresCorps);
            var places = new List<(ReglagesDeLEnnemi r, Vector2 corps, Vector2 sens)>();
            foreach (var r in types)
            {
                var refus = new Dictionary<string, int>();
                var place = Placer(lieu, r, ou, occupes, corps, zonesLoinDuHeros, debord, refus);
                if (!place.HasValue)
                    throw new InvalidOperationException("aucune place autour du héros en " + ou + " pour un ennemi « " + r.type + " » et sa zone, sur le sol et dans l'image ; places refusées : "
                        + string.Join(", ", refus.Select(x => x.Key + " " + x.Value)));
                var (centre, sens) = place.Value;
                places.Add((r, centre, sens));
                occupes.AddRange(Ronds(r, centre, sens));
                occupes.Add(new Rond { c = centre, r = r.rayonDuCorps });
                corps.Add(new Rond { c = centre, r = r.rayonDuCorps });
            }

            lieu.poserLeTemps(tempsDeLaDecision);
            foreach (var (r, centre, sens) in places)
            {
                float portee = PART_DE_LA_PORTEE * Mathf.Min(r.porteeDeDeclenchement, r.porteeDEveil);
                PlacerLeHeros(lieu, centre + sens * portee);
                var ennemi = lieu.catalogue.Fabriquer(r, new Vector3(centre.x, lieu.sol.max.y, centre.y), lieu.heros, lieu.horloge, new Vector3(sens.x, 0, sens.y));
                ennemis.Add(ennemi);
                ennemi.Avancer(0);
                if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi « " + r.type + " » ne décide pas son coup : " + ennemi.Automate.Etat);
            }

            foreach (var ennemi in ennemis.OrderBy(e => e.Automate.Attaque.Debut + e.reglages.tempsDAnnonce / 2.0))
            {
                string type = ennemi.reglages.type;
                lieu.poserLeTemps(ennemi.Automate.Attaque.Debut + ennemi.reglages.tempsDAnnonce / 2.0);
                ennemi.Avancer(0);
                if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi « " + type + " » n'annonce plus à mi-annonce : " + ennemi.Automate.Etat);
                ennemi.Zone.Actualiser();
                if (!ennemi.Zone.Visible) throw new InvalidOperationException("la zone de « " + type + " » ne se voit pas à mi-annonce");
                var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                gestes.Actualiser(0);
                if (gestes.CorpsPose == null) throw new InvalidOperationException("l'ennemi « " + type + " » n'est pas sur son squelette");
                ennemi.enabled = false;
                ennemi.Zone.enabled = false;
                gestes.enabled = false;
            }

            PlacerLeHeros(lieu, ou);
            lieu.gestes.Actualiser(0);
            if (lieu.gestes.CorpsPose == null) throw new InvalidOperationException("le héros n'est pas sur son squelette");

            Cibles.Add(new CibleALire { nom = NOM_DU_HEROS, genre = GenreDeCible.Corps, rendus = Rendus(lieu.gestes.CorpsPose) });
            foreach (var ennemi in ennemis)
            {
                string type = ennemi.reglages.type;
                Cibles.Add(new CibleALire { nom = type, genre = GenreDeCible.Corps, rendus = Rendus(ennemi.GetComponent<GestesDeLEnnemi>().CorpsPose) });
                var zone = ennemi.Zone;
                Cibles.Add(new CibleALire
                {
                    nom = "de " + type,
                    genre = GenreDeCible.Zone,
                    rendus = new Renderer[] { zone.RenduDuContour, zone.RenduDuRemplissage, zone.RenduDuTrait }.Where(x => x != null && x.enabled).ToArray(),
                });
            }
        }

        // Retire les ennemis posés et leurs zones.
        public void Retirer()
        {
            foreach (var ennemi in ennemis)
            {
                if (ennemi == null) continue;
                var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                if (gestes != null) gestes.Liberer();
                if (ennemi.Zone != null) Detruire(ennemi.Zone.gameObject);
                Detruire(ennemi.gameObject);
            }
            ennemis.Clear();
            Cibles.Clear();
        }

        static void Detruire(GameObject objet)
        {
            if (Application.isPlaying)
            {
                objet.SetActive(false);
                Object.Destroy(objet);
            }
            else Object.DestroyImmediate(objet);
        }

        static void PlacerLeHeros(Lieu lieu, Vector2 ou)
        {
            lieu.heros.Placer(new Vector3(ou.x, lieu.hauteurDuHeros, ou.y));
            Physics.SyncTransforms();
        }

        static Renderer[] Rendus(GameObject objet) =>
            objet.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy && (r is MeshRenderer || r is SkinnedMeshRenderer)).ToArray();

        // La première place essayée d'un ennemi de réglages `r` autour du héros en `ou`, ou nulle ; `refus` compte les places
        // refusées, par raison.
        static (Vector2 corps, Vector2 sens)? Placer(Lieu lieu, ReglagesDeLEnnemi r, Vector2 ou, List<Rond> occupes, List<Rond> corps, bool zonesLoinDuHeros, float debord,
            Dictionary<string, int> refus)
        {
            bool Refuser(string pourquoi)
            {
                refus[pourquoi] = refus.TryGetValue(pourquoi, out int n) ? n + 1 : 1;
                return true;
            }
            // Le héros est le premier corps : une zone peut le couvrir quand elle n'a pas à rester loin de lui.
            var corpsQuUneZoneEvite = zonesLoinDuHeros ? corps : corps.Skip(1).ToList();
            for (float distance = DISTANCE_MIN_M; distance <= DISTANCE_MAX_M; distance += PAS_DE_DISTANCE_M)
                for (int a = 0; a < DIRECTIONS; a++)
                {
                    var ici = ou + Direction(a) * distance;
                    var ceCorps = new Rond { c = ici, r = r.rayonDuCorps };
                    if (!SurLeSol(lieu, ceCorps, 0) && Refuser("corps hors du sol")) continue;
                    if (corps.Any(c => Vector2.Distance(c.c, ici) < Mathf.Max(ECART_DES_CORPS_M, c.r + r.rayonDuCorps + ECART_M)) && Refuser("corps trop près d'un autre")) continue;
                    if (occupes.Any(o => Touche(o, ceCorps)) && Refuser("corps dans une zone")) continue;
                    if (!DansLImage(lieu, ici, r.hauteurDuCorps / 2) && Refuser("corps hors de l'image")) continue;
                    for (int b = 0; b < DIRECTIONS; b++)
                    {
                        var sens = Direction(b);
                        var ronds = Ronds(r, ici, sens);
                        if (!ronds.All(z => SurLeSol(lieu, z, debord)) && Refuser("zone hors du sol")) continue;
                        if (ronds.Any(z => occupes.Any(o => Touche(o, z)) || corpsQuUneZoneEvite.Any(c => Touche(c, z))) && Refuser("zone sur une autre ou sur un corps")) continue;
                        if (!DansLImage(lieu, ronds[0].c, 0) && Refuser("zone hors de l'image")) continue;
                        return (ici, sens);
                    }
                }
            return null;
        }

        static Vector2 Direction(int i)
        {
            float angle = i * Mathf.PI * 2 / DIRECTIONS;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        // La zone d'un coup de réglages `r`, frappé de `ici` vers `sens`, en cercles : un disque, ou un couloir en cercles de
        // sa demi-largeur, espacés d'un quart de sa largeur.
        static List<Rond> Ronds(ReglagesDeLEnnemi r, Vector2 ici, Vector2 sens)
        {
            var centre = ici + sens * r.avanceeDeLaZone;
            if (r.formeDeLaZone != FormeDeLaZone.Couloir) return new List<Rond> { new Rond { c = centre, r = r.rayonDeLaZone } };
            float demi = r.largeurDeLaZone / 2;
            var ronds = new List<Rond>();
            for (float s = 0; s <= r.longueurDeLaZone; s += demi / 2) ronds.Add(new Rond { c = centre + sens * s, r = demi });
            return ronds;
        }

        static bool Touche(Rond a, Rond b) => Vector2.Distance(a.c, b.c) < a.r + b.r + ECART_M;

        // Le cercle est sur le sol, à `debord` près.
        static bool SurLeSol(Lieu lieu, Rond o, float debord)
        {
            var sol = lieu.sol;
            return o.c.x - o.r >= sol.min.x - debord && o.c.x + o.r <= sol.max.x + debord && o.c.y - o.r >= sol.min.z - debord && o.c.y + o.r <= sol.max.z + debord;
        }

        static bool DansLImage(Lieu lieu, Vector2 ou, float hauteur)
        {
            var v = lieu.camera.WorldToViewportPoint(new Vector3(ou.x, lieu.sol.max.y + hauteur, ou.y));
            return v.z > 0 && v.x >= MARGE_DE_L_IMAGE && v.x <= 1 - MARGE_DE_L_IMAGE && v.y >= MARGE_DE_L_IMAGE && v.y <= 1 - MARGE_DE_L_IMAGE;
        }
    }
}
