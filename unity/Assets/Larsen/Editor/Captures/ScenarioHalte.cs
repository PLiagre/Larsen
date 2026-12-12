using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La halte et son marchand (groupe « halte » : `-larsenScenario halte`), sept photos dans l'ordre de leur nom ; ce que
    // l'une laisse dans la scène, la suivante le reprend. La scène, la run, la salle, le seuil, la bourse, le marchand, sa carte
    // et le bandeau sont ceux du jeu : rien n'est fabriqué à la main, et l'achat passe par `MarchandDeLaHalte.Echanger`, le
    // geste du bouton d'équipement à portée d'une place de l'étal. Les salles et les portes viennent de la graine de la run, tirée
    // sur l'horloge audio figée : aucun scénario ne suppose leur ordre, chacun lit ce que la run propose.
    // Du cercle à la halte, le héros nettoie les quatre salles de la première série (chaque ennemi qui entre tombe d'un coup qui
    // lui retire toute sa vie, l'horloge avance d'un temps par image), équipe l'objet de chaque seuil, et prend la porte
    // « cuivre » la première fois qu'elle est proposée, puis la porte d'un objet quand il y en a une, sinon la première : il
    // arrive à la halte avec un cuivre qui permet d'acheter un objet rare et pas un légendaire (de quoi acheter, puis se voir
    // refuser). Pour chaque photo, le héros est posé où elle le demande et la caméra le suit à l'écart où la scène la tient.
    //   - « a-etal » : le héros entre dans le cercle, la run part, la première série est jouée jusqu'à la halte, où aucun
    //     ennemi n'entre pendant quelques temps d'horloge : le bandeau dit « Halte », le héros est à sa place de départ, la vie
    //     pleine, la bourse entre le prix d'un rare et celui d'un légendaire ; l'étal est posé sur son plateau, chaque place
    //     montre l'objet à vendre, de la couleur de sa rareté, et se voit sans que le héros la cache ; la carte est cachée ;
    //     le feu et la veilleuse sont posés, se voient sur la photo, hors de l'interface, et elle regarde son feu à un degré
    //     près. Elle échoue si la bourse est hors de cet intervalle, si une place est vide, d'une autre couleur ou cachée, si un
    //     ennemi entre, si le feu ou la veilleuse manque ou ne se voit pas, ou si elle ne regarde pas son feu.
    //   - « b-carte » : le héros est posé à côté de l'objet le moins cher que sa bourse paie, à portée, à sa droite vue de
    //     la caméra ; la carte se montre devant l'étal, dit le nom et la rareté de l'objet sur sa première ligne et son prix, celui
    //     que le fichier de run donne à sa rareté, sur la deuxième (« 45 cuivre »). Elle échoue si l'étal n'a rien d'abordable,
    //     si une autre place est plus proche, si la carte dit autre chose, ou si la forme est cachée par le héros ou la carte.
    //   - « c-achat » : le bouton achète : la bourse baisse exactement du prix, l'objet est porté à son emplacement, dont la
    //     case a pris la couleur de sa rareté, et l'étal montre à sa place l'ancien objet (rien si l'emplacement était vide) ;
    //     une note a sonné, le compteur de la bourse dit la nouvelle bourse et la carte dit « rend 45 cuivre » sur sa deuxième
    //     ligne. Elle échoue si l'achat est refusé ou si l'un de ces effets manque.
    //   - « d-refus » : le héros achète les objets abordables, du moins cher au plus cher, jusqu'à ce que l'étal en montre
    //     un que la bourse ne paie plus, puis se pose devant lui : la carte dit son prix, le bouton est pressé et refusé.
    //     Rien ne change : ni la bourse, ni ce que le héros porte, ni l'étal, ni les notes sonnées ; seul le compte des refus
    //     du marchand monte de un. Elle échoue si l'étal est épuisé sans objet trop cher, si le bouton achète, ou si quelque
    //     chose a changé.
    //   - « e-carte-la-plus-large » : le héros se pose devant la place de l'étal dont le texte de la carte est le plus large ;
    //     la carte se montre devant l'étal avec son prix (« rend … » si la place est achetée), son texte tient dans sa place
    //     intérieure, la largeur de la carte moins deux marges sur la hauteur de la carte moins deux marges, et son rectangle
    //     ne couvre ni le héros ni l'objet de la place. Elle échoue si « d-refus » n'a pas joué, si l'étal n'a aucun objet, si
    //     le texte déborde de la place intérieure, ou si la carte cache le héros ou l'objet.
    //   - « f-legendaire » : le héros se pose devant un légendaire de l'étal, celui qui est encore à vendre de préférence ;
    //     la carte dit son nom et sa rareté, son prix, puis l'effet qu'il porte, le plafond de cet effet, avant « à la place
    //     de ». Elle échoue si l'étal de la run n'a aucun légendaire (elle n'en dresse pas à la main), si le prix d'un légendaire
    //     à vendre n'est pas celui de sa rareté (un légendaire laissé par un achat dit « rend … »), si la carte ne dit pas
    //     l'effet, ou si le héros ou la carte cachent la forme.
    //   - « g-veilleuse » : le héros se pose devant la première place de l'étal, la plus à gauche, et l'horloge audio avance
    //     d'un peu plus d'une seconde, un quart de temps par image : la veilleuse, qui regardait son feu, se tourne vers lui et
    //     se voit sur la photo. Elle échoue si le héros n'a pas la place à portée ou n'est pas à moins de la distance de son
    //     regard, si elle ne regarde pas le héros, si son regard en est écarté de plus d'un degré, ou si elle ne se voit pas.
    // L'horloge audio est figée et le temps du jeu arrêté : rien ne dépend de la cadence de la capture ; personne ne marche,
    // aucun coup ne frappe.
    static class ScenarioHalte
    {
        const int IMAGES_DE_POSE = 10;
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle.
        const int TEMPS_DE_L_ENTREE = 2;
        // Le héros franchit une porte quand il est posé à cette distance au-delà d'elle, le long de son axe z.
        const float AU_DELA_DE_LA_PORTE_M = 1.5f;
        // Les vagues d'une salle partent au plus tard ce nombre de temps après son ouverture ; chaque vague en laisse quatre de
        // plus avant que le nettoyage soit déclaré en retard.
        const int TEMPS_DE_L_OUVERTURE_AU_PLUS = 64;
        const int TEMPS_PAR_VAGUE_EN_PLUS = 4;
        // Le héros se tient à cette part du rayon du butin de la place de l'étal, à sa droite vue de la caméra : de là, il ne
        // cache pas l'objet sur la photo, et aucune autre place n'est plus proche.
        const float PART_DU_RAYON = 0.8f;
        // Les temps que la halte reste sous l'œil du scénario : aucun ennemi n'y entre.
        const int TEMPS_DE_LA_HALTE = 8;
        // L'écart toléré entre deux positions que le scénario pose et celles qu'il relit.
        const float TOLERANCE_M = 1e-3f;
        // L'écart à plat toléré entre le regard de la veilleuse et la direction de ce qu'elle regarde, en degrés.
        const float TOLERANCE_DU_REGARD_DEG = 1f;
        // Ce que « g-veilleuse » laisse passer d'horloge audio pour que la veilleuse ait le temps de se tourner (un demi-tour
        // lui prend moins d'une seconde), et la part d'un temps que l'horloge avance à chaque image.
        const double SECONDES_DU_REGARD = 1.1;
        const double PART_DE_TEMPS_PAR_IMAGE = 0.25;

        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        internal sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Ce que la scène porte et que les scénarios lisent.
        internal sealed class Scene
        {
            public ControleDuHeros heros;
            public ControleDeLaSalle salle;
            public ControleDeLaRun run;
            public HorlogeDuMorceau horloge;
            public ButinDuSeuil seuil;
            public BourseDuHeros bourse;
            public BandeauDeLArene bandeau;
            public EmplacementsDuHeros cases;
            public MarchandDeLaHalte marchand;
            public CarteDuButin carte;
        }

        internal static SourceAudioFigee source;
        internal static Vector3 ecartDeJeu;
        internal static float hauteurDuHeros;
        // L'emplacement de l'objet que « b-carte » choisit et que « c-achat » achète.
        static string emplacementAchete;

        [ScenarioDeCapture("halte", "a-etal")]
        static IEnumerator Etal(Camera camera)
        {
            foreach (var image in DemarrerLaRun(camera)) yield return null;
            emplacementAchete = null;
            var s = Retrouver();
            double duree = 60.0 / s.horloge.reglages.tempo;

            // La première série : chaque salle nettoyée, son objet équipé, puis une porte, jusqu'à celle de la halte.
            var prises = new List<string>();
            foreach (var image in PremiereSerie(s, false, EquiperToutAuSeuil, prises)) yield return null;

            // La bourse permet d'acheter un rare, pas un légendaire.
            var plan = s.run.Plan;
            int bourse = s.run.Cuivre;
            int rare = plan.Prix(Rarete.Rare);
            int legendaire = plan.Prix(Rarete.Legendaire);
            if (bourse < rare || bourse >= legendaire)
                throw new InvalidOperationException("la bourse est de " + bourse + " cuivre à la halte, hors de [" + rare + ", " + legendaire + "[ ; portes prises : [" + string.Join(", ", prises) + "]");

            // À la halte, aucun ennemi n'est là ni n'entre pendant quelques temps d'horloge.
            double temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            for (int i = 0; i < TEMPS_DE_LA_HALTE; i++)
            {
                if (s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0) throw new InvalidOperationException("un ennemi est entré à la halte au temps " + i);
                temps += 1;
                source.TempsDsp = s.horloge.Depart + temps * duree;
                yield return null;
            }
            camera.transform.position = s.heros.transform.position + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            s.carte.Actualiser();

            if (s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0) throw new InvalidOperationException("un ennemi est dans la halte");
            if (s.seuil.Pose || s.seuil.FormeVisible || s.seuil.AuSol != null) throw new InvalidOperationException("un objet est posé sur le seuil de la halte");
            VerifierLeBandeau(s, BandeauDeLArene.PHRASE_DE_LA_HALTE);
            if (s.heros.PointsDeVie != s.heros.reglages.pointsDeVie) throw new InvalidOperationException("le héros n'a pas la vie pleine à la halte : " + s.heros.PointsDeVie + " sur " + s.heros.reglages.pointsDeVie);
            if (Vector3.Distance(s.heros.transform.position, s.run.PlaceDeDepart) > TOLERANCE_M) throw new InvalidOperationException("le héros n'est pas à sa place de départ : " + s.heros.transform.position + " au lieu de " + s.run.PlaceDeDepart);
            if (Vector3.Distance(camera.transform.position - s.heros.transform.position, ecartDeJeu) > TOLERANCE_M) throw new InvalidOperationException("la caméra n'est pas à son écart de jeu du héros");

            if (!s.marchand.Pose || s.marchand.Emplacements.Count == 0) throw new InvalidOperationException("la halte ne pose aucune place de l'étal : " + (s.marchand.Pose ? "étal vide" : "étal non posé"));
            if (!s.marchand.PlateauVisible) throw new InvalidOperationException("le plateau de l'étal ne se voit pas");
            VerifierLesFormes(camera, s);
            if (s.carte.Visible) throw new InvalidOperationException("la carte se montre alors que le héros est à sa place de départ : « " + s.carte.Texte.Replace("\n", " / ") + " »");

            // Le feu et la veilleuse sont posés, se voient sur la photo, et elle regarde son feu.
            if (!s.marchand.FeuVisible || s.marchand.Feu == null) throw new InvalidOperationException("la halte ne pose pas le feu de la veilleuse");
            if (!s.marchand.VeilleuseVisible || s.marchand.Veilleuse == null || s.marchand.Veilleuse.Corps == null) throw new InvalidOperationException("la halte ne pose pas la veilleuse");
            VerifierQueCelaSeVoit(camera, s.salle, "le feu", s.marchand.Feu.transform.position);
            VerifierQueCelaSeVoit(camera, s.salle, "la veilleuse", MilieuDeLaVeilleuse(s));
            float ecart = EcartDuRegard(s.marchand.Veilleuse, s.marchand.Veilleuse.Feu);
            if (!(ecart < TOLERANCE_DU_REGARD_DEG)) throw new InvalidOperationException("la veilleuse ne regarde pas son feu : son regard en est écarté de " + ecart + "° (tolérance " + TOLERANCE_DU_REGARD_DEG + "°)");
        }

        [ScenarioDeCapture("halte", "b-carte")]
        static IEnumerator Carte(Camera camera)
        {
            var s = Retrouver();
            VerifierQueLaHalteEstLa(s, "« a-etal »");

            string emplacement = LeMoinsCherAbordable(s);
            if (emplacement == null) throw new InvalidOperationException("aucun objet de l'étal n'est abordable : " + DireLEtal(s));
            emplacementAchete = emplacement;
            foreach (var image in PoserLeHerosDevant(camera, s, emplacement)) yield return null;

            var objet = s.marchand.ObjetDe(emplacement);
            int prix = s.marchand.PrixDe(emplacement);
            if (objet == null || prix != s.run.Plan.Prix(objet.Rarete)) throw new InvalidOperationException("l'étal demande " + prix + " cuivre pour « " + emplacement + " » au lieu du prix de sa rareté, " + (objet != null ? s.run.Plan.Prix(objet.Rarete).ToString() : "aucun objet"));
            VerifierLaCarte(s, emplacement, objet, prix, false);
            if (!s.marchand.FormeVisible(emplacement)) throw new InvalidOperationException("la forme de l'objet de « " + emplacement + " » ne se voit pas");
            var forme = s.marchand.FormeDe(emplacement);
            VerifierQueCelaSeVoit(camera, s.salle, "l'objet de « " + emplacement + " »", forme.transform.position);
            VerifierQueLeHerosNeCachePas(camera, s, emplacement, forme);
            VerifierQueLaCarteSeVoit(camera, s, forme);
        }

        [ScenarioDeCapture("halte", "c-achat")]
        static IEnumerator Achat(Camera camera)
        {
            var s = Retrouver();
            VerifierQueLaHalteEstLa(s, "« b-carte »");
            string emplacement = emplacementAchete;
            if (emplacement == null || s.marchand.EmplacementAPortee() != emplacement) throw new InvalidOperationException("« b-carte » n'a pas laissé le héros devant l'objet à acheter");

            var equipement = s.marchand.equipement;
            var objet = s.marchand.ObjetDe(emplacement);
            int prix = s.marchand.PrixDe(emplacement);
            int bourseAvant = s.run.Cuivre;
            var ancien = equipement.Porte(emplacement);
            int notesAvant = s.seuil.NotesJouees;
            int echangesAvant = s.marchand.Echanges;
            if (objet == null || s.marchand.Achete(emplacement) || prix > bourseAvant) throw new InvalidOperationException("l'objet de « " + emplacement + " » n'est pas à vendre à la bourse du héros : " + DireLEtal(s));

            if (!s.marchand.Echanger()) throw new InvalidOperationException("le bouton devant l'objet de « " + emplacement + " » n'achète pas (" + prix + " cuivre pour une bourse de " + bourseAvant + ") : " + DireLEtal(s));
            if (s.run.Cuivre != bourseAvant - prix) throw new InvalidOperationException("la bourse passe de " + bourseAvant + " à " + s.run.Cuivre + " cuivre au lieu de " + (bourseAvant - prix));
            if (equipement.Porte(emplacement) != objet) throw new InvalidOperationException("l'emplacement « " + emplacement + " » ne porte pas l'objet acheté");
            if (s.marchand.Echanges != echangesAvant + 1 || !s.marchand.Achete(emplacement)) throw new InvalidOperationException("l'étal ne compte pas l'achat de « " + emplacement + " »");
            if (s.marchand.ObjetDe(emplacement) != ancien) throw new InvalidOperationException("l'étal ne montre pas l'ancien objet de « " + emplacement + " » : " + DireLEtal(s));
            if (s.marchand.FormeVisible(emplacement) != (ancien != null)) throw new InvalidOperationException("la place de « " + emplacement + " » " + (ancien != null ? "ne montre pas l'ancien objet" : "montre une forme alors que le héros ne portait rien"));
            if (ancien != null) VerifierLaCouleur(s, emplacement, ancien);
            int notes = s.seuil.NotesJouees - notesAvant;
            if (notes != 1) throw new InvalidOperationException("l'achat fait sonner " + notes + " note(s) au lieu d'une");

            // Les toiles se refont : la bourse, les cases et la carte disent l'achat.
            camera.transform.position = s.heros.transform.position + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            s.bourse.Actualiser();
            s.cases.Actualiser();
            s.carte.Actualiser();

            string dit = (bourseAvant - prix) + " cuivre";
            if (s.bourse.Ecrit != dit) throw new InvalidOperationException("le compteur dit « " + s.bourse.Ecrit + " » au lieu de « " + dit + " »");
            var butin = equipement.Butin;
            int rang = butin.IndiceDeLEmplacement(emplacement);
            if (rang < 0 || s.cases.Cases.Count != butin.Emplacements.Count) throw new InvalidOperationException("il n'y a pas une case par emplacement");
            var couleur = s.seuil.CouleurDe(objet.Rarete);
            var vide = s.cases.reglages.couleurDUneCaseVide;
            if (couleur == vide) throw new InvalidOperationException("la couleur de la rareté de l'objet est celle d'une case vide : la photo ne prouve rien");
            if (s.cases.Cases[rang].color != couleur) throw new InvalidOperationException("la case « " + emplacement + " » a la couleur " + s.cases.Cases[rang].color + " au lieu de " + couleur);

            VerifierLaCarte(s, emplacement, ancien, prix, true);
            VerifierQueLaCarteSeVoit(camera, s, ancien != null ? s.marchand.FormeDe(emplacement) : null);
            if (ancien != null)
            {
                var forme = s.marchand.FormeDe(emplacement);
                VerifierQueCelaSeVoit(camera, s.salle, "l'ancien objet de « " + emplacement + " »", forme.transform.position);
                VerifierQueLeHerosNeCachePas(camera, s, emplacement, forme);
            }
        }

        [ScenarioDeCapture("halte", "d-refus")]
        static IEnumerator Refus(Camera camera)
        {
            var s = Retrouver();
            VerifierQueLaHalteEstLa(s, "« c-achat »");
            if (s.marchand.Echanges < 1) throw new InvalidOperationException("« c-achat » n'a rien acheté : « d-refus » se joue après lui");

            // Les objets abordables s'achètent, du moins cher au plus cher, jusqu'à un objet que la bourse ne paie plus.
            string trop = LePremierTropCher(s);
            while (trop == null)
            {
                string abordable = LeMoinsCherAbordable(s);
                if (abordable == null) throw new InvalidOperationException("l'étal est épuisé sans objet trop cher pour la bourse : " + DireLEtal(s));
                foreach (var image in PoserLeHerosDevant(camera, s, abordable)) yield return null;
                int avant = s.run.Cuivre;
                int paye = s.marchand.PrixDe(abordable);
                if (!s.marchand.Echanger() || s.run.Cuivre != avant - paye) throw new InvalidOperationException("le bouton devant « " + abordable + " » n'achète pas pour " + paye + " cuivre : " + DireLEtal(s));
                trop = LePremierTropCher(s);
            }
            foreach (var image in PoserLeHerosDevant(camera, s, trop)) yield return null;

            var objet = s.marchand.ObjetDe(trop);
            int prix = s.marchand.PrixDe(trop);
            if (objet == null || prix != s.run.Plan.Prix(objet.Rarete) || prix <= s.run.Cuivre) throw new InvalidOperationException("l'objet de « " + trop + " » n'est pas trop cher : " + DireLEtal(s));
            VerifierLaCarte(s, trop, objet, prix, false);

            // Le bouton est refusé : rien ne change.
            var equipement = s.marchand.equipement;
            var emplacements = s.marchand.Emplacements.ToList();
            int bourseAvant = s.run.Cuivre;
            var portesAvant = equipement.Equipement.Portes.ToList();
            var montresAvant = emplacements.Select(e => s.marchand.ObjetDe(e)).ToList();
            var visiblesAvant = emplacements.Select(e => s.marchand.FormeVisible(e)).ToList();
            int notesAvant = s.seuil.NotesJouees;
            int echangesAvant = s.marchand.Echanges;
            int refusAvant = s.marchand.Refus;
            if (s.marchand.Echanger()) throw new InvalidOperationException("le bouton devant « " + trop + " » (" + prix + " cuivre pour une bourse de " + bourseAvant + ") achète");

            if (s.marchand.Refus != refusAvant + 1) throw new InvalidOperationException("le marchand compte " + (s.marchand.Refus - refusAvant) + " refus au lieu d'un");
            if (s.run.Cuivre != bourseAvant) throw new InvalidOperationException("la bourse passe de " + bourseAvant + " à " + s.run.Cuivre + " cuivre sur un achat refusé");
            if (!equipement.Equipement.Portes.SequenceEqual(portesAvant)) throw new InvalidOperationException("ce que le héros porte change sur un achat refusé");
            if (s.marchand.Echanges != echangesAvant) throw new InvalidOperationException("le marchand compte un achat refusé");
            if (!s.marchand.Emplacements.SequenceEqual(emplacements)) throw new InvalidOperationException("les places de l'étal changent sur un achat refusé");
            for (int i = 0; i < emplacements.Count; i++)
            {
                if (s.marchand.ObjetDe(emplacements[i]) != montresAvant[i] || s.marchand.FormeVisible(emplacements[i]) != visiblesAvant[i])
                    throw new InvalidOperationException("la place de « " + emplacements[i] + " » change sur un achat refusé");
            }
            if (s.seuil.NotesJouees != notesAvant) throw new InvalidOperationException("une note sonne sur un achat refusé");

            // Les toiles se refont : la bourse et la carte disent toujours la même chose.
            camera.transform.position = s.heros.transform.position + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            s.bourse.Actualiser();
            s.carte.Actualiser();

            string dit = bourseAvant + " cuivre";
            if (s.bourse.Ecrit != dit) throw new InvalidOperationException("le compteur dit « " + s.bourse.Ecrit + " » au lieu de « " + dit + " »");
            VerifierLaCarte(s, trop, objet, prix, false);
            if (!s.marchand.FormeVisible(trop)) throw new InvalidOperationException("la forme de l'objet trop cher de « " + trop + " » ne se voit pas");
            var forme = s.marchand.FormeDe(trop);
            VerifierQueCelaSeVoit(camera, s.salle, "l'objet trop cher de « " + trop + " »", forme.transform.position);
            VerifierQueLeHerosNeCachePas(camera, s, trop, forme);
            VerifierQueLaCarteSeVoit(camera, s, forme);
        }

        [ScenarioDeCapture("halte", "e-carte-la-plus-large")]
        static IEnumerator CarteLaPlusLarge(Camera camera)
        {
            var s = Retrouver();
            VerifierQueLaHalteEstLa(s, "« d-refus »");
            if (s.marchand.Refus < 1) throw new InvalidOperationException("« d-refus » n'a pas joué : « e-carte-la-plus-large » se joue après lui");

            // La carte de chaque place qui montre un objet se mesure ; on garde celle dont le texte est le plus large.
            string e = null;
            float plusLarge = -1f;
            foreach (string emplacement in s.marchand.Emplacements.ToList())
            {
                if (s.marchand.ObjetDe(emplacement) == null) continue;
                foreach (var image in PoserLeHerosDevant(camera, s, emplacement)) yield return null;
                float largeur = s.carte.Affichage.preferredWidth;
                if (largeur <= plusLarge) continue;
                plusLarge = largeur;
                e = emplacement;
            }
            if (e == null) throw new InvalidOperationException("aucune place de l'étal n'a d'objet : " + DireLEtal(s));
            foreach (var image in PoserLeHerosDevant(camera, s, e)) yield return null;

            var objet = s.marchand.ObjetDe(e);
            int prix = s.marchand.PrixDe(e);
            VerifierLaCarte(s, e, objet, prix, s.marchand.Achete(e));

            // Le texte tient dans la place intérieure de la carte : la carte moins une marge de chaque côté.
            var reglages = s.carte.reglages;
            float largeurInterieure = reglages.largeurDeLaCarte - 2 * reglages.margeDeLaCarte;
            float hauteurInterieure = reglages.hauteurDeLaCarte - 2 * reglages.margeDeLaCarte;
            float largeurDuTexte = s.carte.Affichage.preferredWidth;
            float hauteurDuTexte = s.carte.Affichage.preferredHeight;
            if (largeurDuTexte > largeurInterieure || hauteurDuTexte > hauteurInterieure)
                throw new InvalidOperationException("le texte de la carte de « " + e + " » (" + largeurDuTexte + " × " + hauteurDuTexte + " px) ne tient pas dans sa place intérieure (" + largeurInterieure + " × " + hauteurInterieure + " px) : « " + s.carte.Texte.Replace("\n", " / ") + " »");

            // La carte ne couvre pas le héros sur la photo.
            var rectangleDeLaCarte = CarteDuButin.Rectangle(reglages, Capture.LARGEUR, Capture.HAUTEUR);
            var herosAEcran = ScenarioRun.RectangleAEcran(camera, s.heros.Corps.bounds);
            if (rectangleDeLaCarte.Overlaps(herosAEcran)) throw new InvalidOperationException("la carte " + rectangleDeLaCarte + " couvre le héros " + herosAEcran);

            VerifierQueLaCarteSeVoit(camera, s, s.marchand.FormeDe(e));
            VerifierQueLeHerosNeCachePas(camera, s, e, s.marchand.FormeDe(e));
        }

        [ScenarioDeCapture("halte", "f-legendaire")]
        static IEnumerator Legendaire(Camera camera)
        {
            var s = Retrouver();
            VerifierQueLaHalteEstLa(s, "« e-carte-la-plus-large »");

            // Le légendaire que l'étal propose : celui qui est encore à vendre d'abord, sinon un légendaire laissé par un achat.
            // L'étal est celui de la run, tel que la graine le dresse : le scénario ne le complète pas.
            var places = s.marchand.Emplacements.ToList();
            string e = places.FirstOrDefault(p => s.marchand.ObjetDe(p) != null && s.marchand.ObjetDe(p).Rarete == Rarete.Legendaire && !s.marchand.Achete(p))
                ?? places.FirstOrDefault(p => s.marchand.ObjetDe(p) != null && s.marchand.ObjetDe(p).Rarete == Rarete.Legendaire);
            if (e == null) throw new InvalidOperationException("l'étal de la run ne propose aucun légendaire : la photo ne prouve rien, et le scénario ne dresse pas un étal à la main : " + DireLEtal(s));
            foreach (var image in PoserLeHerosDevant(camera, s, e)) yield return null;

            var objet = s.marchand.ObjetDe(e);
            int prix = s.marchand.PrixDe(e);
            bool rendu = s.marchand.Achete(e);
            if (!rendu && prix != s.run.Plan.Prix(Rarete.Legendaire)) throw new InvalidOperationException("l'étal demande " + prix + " cuivre pour « " + e + " » au lieu du prix d'un légendaire, " + s.run.Plan.Prix(Rarete.Legendaire));
            if (objet.Effet == null) throw new InvalidOperationException("le légendaire « " + objet.Nom + " » ne porte aucun effet : la carte n'aurait rien à dire");
            VerifierLaCarte(s, e, objet, prix, rendu);

            // La carte dit l'effet du légendaire, le plafond de cet effet, sous son nom et son prix, avant « à la place de ».
            string effet = TextesDuButin.Effet(objet.Effet.Value, s.marchand.equipement.Butin.Plafond(objet.Effet.Value));
            var lignes = s.carte.Texte.Split('\n');
            if (effet == TextesDuButin.CeQuIlPorte(null) || TextesDuButin.CeQuIlPorte(objet) != effet)
                throw new InvalidOperationException("le légendaire « " + objet.Nom + " » dit « " + TextesDuButin.CeQuIlPorte(objet) + " » au lieu du plafond de son effet « " + effet + " »");
            int effetDit = Array.IndexOf(lignes, effet);
            int place = Array.FindIndex(lignes, l => l.StartsWith("à la place de", StringComparison.Ordinal));
            if (effetDit < 2 || (place >= 0 && effetDit > place)) throw new InvalidOperationException("la carte ne dit pas « " + effet + " » sous le nom et le prix, avant « à la place de » : « " + s.carte.Texte.Replace("\n", " / ") + " »");

            // Le texte tient dans la place intérieure de la carte.
            var reglages = s.carte.reglages;
            float largeurInterieure = reglages.largeurDeLaCarte - 2 * reglages.margeDeLaCarte;
            float hauteurInterieure = reglages.hauteurDeLaCarte - 2 * reglages.margeDeLaCarte;
            if (s.carte.Affichage.preferredWidth > largeurInterieure || s.carte.Affichage.preferredHeight > hauteurInterieure)
                throw new InvalidOperationException("le texte de la carte du légendaire (" + s.carte.Affichage.preferredWidth + " × " + s.carte.Affichage.preferredHeight + " px) ne tient pas dans sa place intérieure (" + largeurInterieure + " × " + hauteurInterieure + " px)");

            if (!s.marchand.FormeVisible(e)) throw new InvalidOperationException("la forme du légendaire de « " + e + " » ne se voit pas");
            var forme = s.marchand.FormeDe(e);
            VerifierLaCouleur(s, e, objet);
            VerifierQueCelaSeVoit(camera, s.salle, "le légendaire de « " + e + " »", forme.transform.position);
            VerifierQueLeHerosNeCachePas(camera, s, e, forme);
            VerifierQueLaCarteSeVoit(camera, s, forme);
        }

        [ScenarioDeCapture("halte", "g-veilleuse")]
        static IEnumerator Veilleuse(Camera camera)
        {
            var s = Retrouver();
            VerifierQueLaHalteEstLa(s, "« f-legendaire »");
            if (!s.marchand.VeilleuseVisible || s.marchand.Veilleuse == null || s.marchand.Veilleuse.Corps == null) throw new InvalidOperationException("la halte ne montre pas la veilleuse : ce scénario se joue après « a-etal »");
            var veilleuse = s.marchand.Veilleuse;

            // Le héros devant la première place de l'étal, la plus à gauche : la veilleuse se tourne vers la caméra.
            string emplacement = s.marchand.Emplacements[0];
            foreach (var image in PoserLeHerosDevant(camera, s, emplacement)) yield return null;

            // L'horloge audio avance d'un peu plus d'une seconde, un quart de temps par image, puis la pose se tient.
            double duree = 60.0 / s.horloge.reglages.tempo;
            double temps = (source.TempsDsp - s.horloge.Depart) / duree;
            int images = (int)Math.Ceiling(SECONDES_DU_REGARD / (duree * PART_DE_TEMPS_PAR_IMAGE));
            for (int i = 0; i < images; i++)
            {
                temps += PART_DE_TEMPS_PAR_IMAGE;
                source.TempsDsp = s.horloge.Depart + temps * duree;
                yield return null;
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            string aPortee = s.marchand.EmplacementAPortee();
            if (aPortee != emplacement) throw new InvalidOperationException("le héros posé devant « " + emplacement + " » n'a pas cette place à portée, mais « " + aPortee + " »");
            var ecartAPlat = s.heros.transform.position - veilleuse.transform.position;
            ecartAPlat.y = 0;
            float distance = ecartAPlat.magnitude;
            float portee = s.marchand.reglages.distanceDuRegard;
            if (!(distance < portee)) throw new InvalidOperationException("le héros est à " + distance + " m de la veilleuse, au-delà de la distance de son regard, " + portee + " m : la scène ne prouve rien");
            if (!veilleuse.RegardeLeHeros) throw new InvalidOperationException("la veilleuse ne regarde pas le héros, à " + distance + " m d'elle pour " + portee + " m de portée, après " + images + " image(s) d'horloge avancée de " + SECONDES_DU_REGARD + " s");
            float ecart = EcartDuRegard(veilleuse, s.heros.transform.position);
            if (!(ecart < TOLERANCE_DU_REGARD_DEG)) throw new InvalidOperationException("la veilleuse ne fait pas face au héros : son regard en est écarté de " + ecart + "° (tolérance " + TOLERANCE_DU_REGARD_DEG + "°), après " + veilleuse.Temps + " s d'horloge audio");
            VerifierQueCelaSeVoit(camera, s.salle, "la veilleuse", MilieuDeLaVeilleuse(s));
            if (Vector3.Distance(camera.transform.position - s.heros.transform.position, ecartDeJeu) > TOLERANCE_M) throw new InvalidOperationException("la caméra n'est pas à son écart de jeu du héros");
        }

        // ----- les gestes de la run -----

        // Lance la run depuis le départ de la scène : l'horloge audio est figée et le temps du jeu arrêté, puis le héros entre
        // dans le cercle au milieu d'un temps ; la run part, et sa première salle s'ouvre sur le suivant. Elle pose
        // `source`, `ecartDeJeu` et `hauteurDuHeros`, que les gestes qui suivent lisent.
        internal static IEnumerable DemarrerLaRun(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var s = Retrouver();
            VerifierLeCablage(s);
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la run est déjà partie : la capture se joue depuis le départ de la scène");

            ecartDeJeu = camera.transform.position - s.heros.transform.position;
            hauteurDuHeros = s.heros.transform.position.y;

            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
            if (!s.horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            s.horloge.Taire();
            double duree = 60.0 / s.horloge.reglages.tempo;

            if (s.seuil.Pose || s.seuil.FormeVisible || s.marchand.Pose) throw new InvalidOperationException("un objet est posé sur le seuil ou l'étal avant le départ de la run");
            s.heros.Placer(s.salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            source.TempsDsp = s.horloge.Depart + (TEMPS_DE_L_ENTREE + 0.5) * duree;
            yield return null;
            if (!s.run.Partie) throw new InvalidOperationException("le héros dans le cercle ne fait pas partir la run");
            if (s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la première salle : " + s.salle.Etat);
        }

        // Joue la première série jusqu'à la halte : chaque salle nettoyée, `auSeuil` jouée sur son seuil, puis une porte ;
        // « cuivre » la première fois qu'elle est proposée, puis celle d'un objet quand il y en a une, sinon la première.
        // Avec `salleNettoyee`, la première salle l'est déjà et le héros n'a plus qu'à choisir sa porte. Les portes prises
        // s'ajoutent à `prises`. Elle échoue si la série ne mène pas à la halte.
        internal static IEnumerable PremiereSerie(Scene s, bool salleNettoyee, Action<Scene> auSeuil, List<string> prises)
        {
            bool cuivrePris = false;
            int sallesDeLaSerie = s.run.Plan.Series[0].SallesJouees;
            for (int salles = 1; ; salles++)
            {
                if (salles > sallesDeLaSerie) throw new InvalidOperationException("la première série ne mène pas à la halte après " + sallesDeLaSerie + " salle(s) : " + DirePortes(s));
                if (!(salleNettoyee && salles == 1))
                    foreach (var image in NettoyerLaSalle()) yield return null;
                auSeuil(s);

                int porte = cuivrePris ? -1 : IndiceDeLaPorte(s, NatureDeRecompense.Cuivre);
                if (porte >= 0) cuivrePris = true;
                else
                {
                    porte = IndiceDeLaPorte(s, NatureDeRecompense.Objet);
                    if (porte < 0) porte = 0;
                }
                bool versLaHalte = s.run.Run.Portes[porte].Destination == DestinationDePorte.Halte;
                prises.Add(MotsDesPortes.Mot(s.run.Run.Portes[porte]));
                foreach (var image in PasserLaPorte(porte)) yield return null;
                if (versLaHalte) break;
            }
            if (!s.run.EnHalte || !s.salle.EnHalte || s.salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("la porte de la dernière salle de la série ne mène pas à la halte : " + s.run.Run.Etat + ", " + s.salle.Etat);
        }

        // Équipe l'objet posé sur le seuil, s'il y en a un.
        static void EquiperToutAuSeuil(Scene s)
        {
            if (s.seuil.AuSol != null) EquiperAuSeuil(s);
        }

        // Nettoie la salle en cours : à chaque image, tous les ennemis vivants tombent, puis l'horloge avance d'un temps ; la
        // coroutine s'arrête à l'image où la salle est nettoyée.
        internal static IEnumerable NettoyerLaSalle()
        {
            var s = Retrouver();
            string nom = s.run.Run.Salle + " (salle " + s.run.NumeroDeLaSalle + ")";
            if (s.run.Run.Etat != EtatDeRun.EnSalle || s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle " + nom + " n'est pas en combat : " + s.salle.Etat);
            double duree = 60.0 / s.horloge.reglages.tempo;
            double temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            int bornes = TEMPS_DE_L_OUVERTURE_AU_PLUS + TEMPS_PAR_VAGUE_EN_PLUS * s.salle.NombreDeVagues;
            int tour = 0;
            while (s.salle.Etat == EtatDeLaSalle.Combat)
            {
                if (tour++ >= bornes) throw new InvalidOperationException("la salle " + nom + " n'est pas nettoyée après " + bornes + " temps : " + s.salle.EnnemisVivants + " ennemi(s), " + s.salle.VaguesParties + " vague(s) sur " + s.salle.NombreDeVagues);
                if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé dans la salle " + nom);
                foreach (var ennemi in s.salle.Ennemis.ToList()) ennemi.Encaisser(s.heros.reglages, ennemi.reglages.pointsDeVie);
                temps += 1;
                source.TempsDsp = s.horloge.Depart + temps * duree;
                yield return null;
            }
            if (s.salle.Etat != EtatDeLaSalle.Nettoyee || s.run.Run.Etat != EtatDeRun.SurLeSeuil) throw new InvalidOperationException("la salle " + nom + " n'est pas nettoyée : " + s.salle.Etat + ", " + s.run.Run.Etat);
        }

        // Le héros va sur le seuil et équipe l'objet posé : un achat de la halte laissera alors un ancien objet sur l'étal.
        internal static void EquiperAuSeuil(Scene s)
        {
            var objet = s.seuil.AuSol;
            s.heros.Placer(new Vector3(s.seuil.Seuil.x, hauteurDuHeros, s.seuil.Seuil.z));
            Physics.SyncTransforms();
            if (!s.seuil.Equiper() || s.seuil.equipement.Porte(objet.Emplacement) != objet) throw new InvalidOperationException("le héros sur le seuil n'équipe pas l'objet « " + objet.Nom + " »");
        }

        // Fait franchir la porte `i` : le héros est posé au-delà d'elle, le long de son axe z, une image passe, puis le passage
        // qu'elle lance se joue sur l'horloge figée jusqu'au voile levé (`PassageDesCaptures`). Après elle, la run n'est plus
        // dans l'état où elle était, et l'horloge a avancé : le temps des gestes qui suivent se relit sur `source`.
        static IEnumerable PasserLaPorte(int i)
        {
            var s = Retrouver();
            var run = s.run.Run;
            var avant = run.Etat;
            if (avant != EtatDeRun.SurLeSeuil && avant != EtatDeRun.ALaHalte) throw new InvalidOperationException("la run ne propose aucune porte : " + avant);
            if (i < 0 || i >= run.Portes.Count) throw new InvalidOperationException("la porte " + i + " n'existe pas : " + DirePortes(s));
            var battant = i == 0 ? s.salle.porte : s.salle.secondePorte;
            if (battant == null || !battant.Ouverte) throw new InvalidOperationException("la porte " + i + " n'est pas ouverte : " + DirePortes(s));

            var porte = run.Portes[i];
            var au = battant.transform.position + battant.transform.forward * AU_DELA_DE_LA_PORTE_M;
            au.y = hauteurDuHeros;
            s.heros.Placer(au);
            Physics.SyncTransforms();
            yield return null;

            if (!s.run.EnPassage && s.run.Run == run && run.Etat == avant) throw new InvalidOperationException("le héros posé au-delà de la porte « " + MotsDesPortes.Mot(porte) + " » ne la franchit pas");
            foreach (var image in PassageDesCaptures.JusquAuVoileLeve(s.run, s.horloge, t => source.TempsDsp = t)) yield return null;
            if (s.run.Run != run || run.Etat == avant) throw new InvalidOperationException("le héros posé au-delà de la porte « " + MotsDesPortes.Mot(porte) + " » ne la franchit pas");
        }

        // Pose le héros à côté de la place de `emplacement`, à portée, à sa droite vue de la caméra (à plat), et la caméra à
        // son écart de jeu ; des images passent, puis la carte se refait.
        internal static IEnumerable PoserLeHerosDevant(Camera camera, Scene s, string emplacement)
        {
            if (!s.marchand.Emplacements.Contains(emplacement)) throw new InvalidOperationException("l'étal n'a pas de place pour « " + emplacement + " » : " + DireLEtal(s));
            var place = s.marchand.PositionDe(emplacement);
            var aDroite = camera.transform.right;
            aDroite.y = 0;
            if (!(aDroite.sqrMagnitude > 0)) throw new InvalidOperationException("la caméra regarde à la verticale : sa droite n'a pas de direction au sol");
            var au = place + aDroite.normalized * (s.seuil.reglages.rayonDuButin * PART_DU_RAYON);
            au.y = hauteurDuHeros;
            s.heros.Placer(au);
            Physics.SyncTransforms();
            camera.transform.position = au + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            s.carte.Actualiser();
            if (s.marchand.EmplacementAPortee() != emplacement) throw new InvalidOperationException("le héros posé devant « " + emplacement + " » n'a pas cette place à portée, mais « " + s.marchand.EmplacementAPortee() + " »");
        }

        // ----- ce qui se choisit -----

        // Le moins cher des objets à vendre que la bourse paie ; nul s'il n'y en a pas.
        static string LeMoinsCherAbordable(Scene s)
        {
            string choisi = null;
            int moins = int.MaxValue;
            foreach (string emplacement in s.marchand.Emplacements)
            {
                if (s.marchand.Achete(emplacement) || s.marchand.ObjetDe(emplacement) == null) continue;
                int prix = s.marchand.PrixDe(emplacement);
                if (prix > s.run.Cuivre || prix >= moins) continue;
                moins = prix;
                choisi = emplacement;
            }
            return choisi;
        }

        // Le premier objet à vendre, de gauche à droite, que la bourse ne paie pas ; nul s'il n'y en a pas.
        static string LePremierTropCher(Scene s)
        {
            foreach (string emplacement in s.marchand.Emplacements)
                if (!s.marchand.Achete(emplacement) && s.marchand.ObjetDe(emplacement) != null && s.marchand.PrixDe(emplacement) > s.run.Cuivre) return emplacement;
            return null;
        }

        // L'indice de la première porte vers une salle qui promet cette récompense ; -1 sans elle.
        static int IndiceDeLaPorte(Scene s, NatureDeRecompense nature)
        {
            var portes = s.run.Run.Portes;
            for (int i = 0; i < portes.Count; i++)
                if (portes[i].Destination == DestinationDePorte.Salle && portes[i].Recompense.HasValue && portes[i].Recompense.Value.Nature == nature) return i;
            return -1;
        }

        // ----- ce qui se vérifie -----

        static void VerifierQueLaHalteEstLa(Scene s, string precedent)
        {
            if (source == null || !s.run.EnHalte || !s.marchand.Pose || s.marchand.Emplacements.Count == 0)
                throw new InvalidOperationException(precedent + " n'a pas laissé la run à la halte, l'étal posé : ce scénario se joue après lui");
        }

        static string DirePortes(Scene s) => "portes de la run : [" + string.Join(", ", s.run.Run.Portes.Select(MotsDesPortes.Mot)) + "], état " + s.run.Run.Etat;

        static string DireLEtal(Scene s) =>
            "étal : [" + string.Join(", ", s.marchand.Emplacements.Select(e => e + " " + (s.marchand.ObjetDe(e) != null ? s.marchand.ObjetDe(e).Nom : TextesDuButin.RIEN) + " " + s.marchand.PrixDe(e) + " cuivre" + (s.marchand.Achete(e) ? " acheté" : "")))
            + "], bourse " + s.run.Cuivre + " cuivre";

        static void VerifierLeBandeau(Scene s, string attendu)
        {
            s.bandeau.Actualiser();
            if (!s.bandeau.Visible || s.bandeau.Phrase != attendu) throw new InvalidOperationException("le bandeau dit « " + s.bandeau.Phrase + " » au lieu de « " + attendu + " »");
            if (s.bandeau.Texte == null || s.bandeau.Texte.text != attendu) throw new InvalidOperationException("le texte du bandeau n'est pas « " + attendu + " »");
        }

        // Chaque place de l'étal montre l'objet à vendre, de la couleur de sa rareté, à l'écran et pas derrière le héros.
        internal static void VerifierLesFormes(Camera camera, Scene s)
        {
            foreach (string emplacement in s.marchand.Emplacements)
            {
                var objet = s.marchand.ObjetDe(emplacement);
                var forme = s.marchand.FormeDe(emplacement);
                if (objet == null || forme == null || !s.marchand.FormeVisible(emplacement)) throw new InvalidOperationException("la place de « " + emplacement + " » ne montre pas son objet : " + DireLEtal(s));
                VerifierLaCouleur(s, emplacement, objet);
                VerifierQueCelaSeVoit(camera, s.salle, "l'objet de « " + emplacement + " »", forme.transform.position);
                VerifierQueLeHerosNeCachePas(camera, s, emplacement, forme);
            }
        }

        // La forme de la place est teinte de la couleur de la rareté de `objet`, lue dans son bloc de propriétés.
        static void VerifierLaCouleur(Scene s, string emplacement, Objet objet)
        {
            var attendue = s.seuil.CouleurDe(objet.Rarete);
            if (attendue.a <= 0) throw new InvalidOperationException("les réglages du butin ne donnent aucune couleur à la rareté de « " + objet.Nom + " »");
            var bloc = new MaterialPropertyBlock();
            s.marchand.FormeDe(emplacement).GetComponent<MeshRenderer>().GetPropertyBlock(bloc);
            if (bloc.isEmpty) throw new InvalidOperationException("la forme de « " + emplacement + " » n'est pas teinte");
            var couleur = bloc.GetColor(COULEUR);
            if (couleur != attendue) throw new InvalidOperationException("la forme de « " + emplacement + " » a la couleur " + couleur + " au lieu de " + attendue + ", celle de la rareté de « " + objet.Nom + " »");
        }

        // La carte est montrée devant l'étal et dit, sur sa première ligne, l'objet que la place montre (« rien » sans objet),
        // marqué « nouveau » si le joueur ne l'avait jamais vu ; sur la deuxième, son prix, « rend … » quand il est acheté ;
        // le texte entier est celui que la carte fabrique.
        static void VerifierLaCarte(Scene s, string emplacement, Objet auSol, int prix, bool rendu)
        {
            if (!s.carte.Visible || !s.carte.DevantLEtal) throw new InvalidOperationException("la carte ne se montre pas devant l'étal, le héros à portée de « " + emplacement + " »");
            string texte = s.carte.Texte;
            var lignes = texte.Split('\n');
            bool nouveau = s.marchand.EstNouveau(emplacement);
            string premiere = auSol != null ? TextesDuButin.NomEtRarete(auSol, nouveau) : TextesDuButin.RIEN;
            string deuxieme = (rendu ? "rend " : "") + prix + " cuivre";
            if (lignes.Length < 2 || lignes[0] != premiere || lignes[1] != deuxieme)
                throw new InvalidOperationException("la carte dit « " + texte.Replace("\n", " / ") + " » : sa première ligne devrait être « " + premiere + " » et sa deuxième « " + deuxieme + " »");
            string attendu = string.Join("\n", CarteDuButin.Lignes(auSol, emplacement, s.marchand.equipement.Porte(emplacement), s.carte.Touches(), prix, rendu, nouveau));
            if (texte != attendu) throw new InvalidOperationException("la carte dit « " + texte.Replace("\n", " / ") + " » au lieu de « " + attendu.Replace("\n", " / ") + " »");
        }

        // La carte est à l'écran : sa toile, son fond et son texte sont allumés, son rectangle tient dans la photo, et il ne
        // recouvre pas la forme qu'on lui montre (nulle : rien à comparer).
        internal static void VerifierQueLaCarteSeVoit(Camera camera, Scene s, GameObject forme)
        {
            var carte = s.carte;
            var toile = carte.Toile;
            if (!carte.Visible || toile == null || !toile.enabled || !toile.gameObject.activeInHierarchy || carte.Fond == null || carte.Fond.color.a <= 0
                || carte.Affichage == null || !carte.Affichage.enabled || carte.Affichage.color.a <= 0 || string.IsNullOrEmpty(carte.Affichage.text))
                throw new InvalidOperationException("la carte n'est pas à l'écran");
            var r = CarteDuButin.Rectangle(carte.reglages, Capture.LARGEUR, Capture.HAUTEUR);
            if (!(r.width > 0) || !(r.height > 0) || r.xMin < 0 || r.yMin < 0 || r.xMax > Capture.LARGEUR || r.yMax > Capture.HAUTEUR)
                throw new InvalidOperationException("la carte " + r + " ne tient pas dans la photo");
            if (forme == null) return;
            var formeAEcran = ScenarioRun.RectangleAEcran(camera, BornesDeLaForme(forme, "la forme de l'objet"));
            if (r.Overlaps(formeAEcran)) throw new InvalidOperationException("la carte " + r + " cache la forme " + formeAEcran);
        }

        // Les bornes de ce que la forme montre : son cube, ou son modèle et son socle quand elle est habillée. Un rendu éteint
        // n'a pas de bornes fiables : seuls les rendus allumés comptent, et une forme sans aucun rendu allumé ne se voit pas.
        internal static Bounds BornesDeLaForme(GameObject forme, string nom)
        {
            if (forme == null || !HabilleurStudio.Bornes(forme, out var bornes))
                throw new InvalidOperationException(nom + " n'a aucun rendu allumé : rien ne se voit");
            return bornes;
        }

        // La forme ne passe pas derrière le héros : leurs rectangles à l'écran, tirés de leurs volumes, ne se recouvrent pas.
        static void VerifierQueLeHerosNeCachePas(Camera camera, Scene s, string emplacement, GameObject forme)
        {
            var herosAEcran = ScenarioRun.RectangleAEcran(camera, s.heros.Corps.bounds);
            var formeAEcran = ScenarioRun.RectangleAEcran(camera, BornesDeLaForme(forme, "l'objet de « " + emplacement + " »"));
            if (herosAEcran.Overlaps(formeAEcran)) throw new InvalidOperationException("le héros " + herosAEcran + " cache l'objet de « " + emplacement + " » " + formeAEcran);
        }

        // Le centre des bornes du corps de la veilleuse : un point à mi-hauteur de ce qu'elle montre.
        static Vector3 MilieuDeLaVeilleuse(Scene s) => BornesDeLaForme(s.marchand.Veilleuse.Corps, "le corps de la veilleuse").center;

        // L'écart à plat, en degrés, entre le regard du corps de la veilleuse et la direction de `cible`.
        static float EcartDuRegard(VeilleuseDeLaHalte veilleuse, Vector3 cible)
        {
            var corps = veilleuse.Corps.transform;
            var vers = cible - corps.position;
            vers.y = 0;
            var avant = corps.forward;
            avant.y = 0;
            return Vector3.Angle(avant, vers);
        }

        // `point` tient dans la photo, hors de l'interface (y compris le compteur de la bourse) : il n'a pas besoin de repère au bord.
        internal static void VerifierQueCelaSeVoit(Camera camera, ControleDeLaSalle salle, string nom, Vector3 point)
        {
            var heros = salle.heros;
            var interfaceDeLEcran = ReperesAuBord.RectanglesDeLInterface(heros.reglages, heros.horloge != null ? heros.horloge.couches : null,
                salle.ReglagesDuButin, salle.Emplacements, Capture.LARGEUR, Capture.HAUTEUR, salle.ReglagesDeLaRun);
            var place = ReperesAuBord.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR, point, salle.reglages.tailleDUnRepereAuBord, salle.reglages.margeDesReperesAuBord, interfaceDeLEcran);
            if (!place.Visible) throw new InvalidOperationException(nom + " ne se voit pas sur la photo : " + place.Position);
        }

        // La scène relie ses écrans à la run, au marchand et à la salle que les scénarios jouent.
        static void VerifierLeCablage(Scene s)
        {
            if (s.run.salle != s.salle || s.run.heros != s.heros || s.run.seuil != s.seuil) throw new InvalidOperationException("la run ne joue pas la salle, le héros ou le seuil de la scène");
            if (s.seuil.salle != s.salle || s.seuil.heros != s.heros) throw new InvalidOperationException("le seuil ne suit pas la salle ou le héros de la scène");
            if (s.salle.porte == null || s.salle.secondePorte == null) throw new InvalidOperationException("la salle n'a pas ses deux portes");
            if (s.bourse.run != s.run) throw new InvalidOperationException("la bourse ne lit pas la run de la scène");
            if (s.bandeau.run != s.run || s.bandeau.salle != s.salle) throw new InvalidOperationException("le bandeau ne suit pas la run et la salle de la scène");
            if (s.seuil.equipement == null || s.seuil.equipement.Butin == null) throw new InvalidOperationException("le seuil n'a pas d'équipement au butin lu : " + (s.seuil.equipement != null ? s.seuil.equipement.Refus : "aucun"));
            if (s.marchand.run != s.run) throw new InvalidOperationException("le marchand ne suit pas la run de la scène");
            if (s.marchand.heros != s.heros || s.marchand.salle != s.salle || s.marchand.seuil != s.seuil) throw new InvalidOperationException("le marchand ne suit pas le héros, la salle ou le seuil de la scène");
            if (s.marchand.equipement != s.seuil.equipement || s.run.equipement != s.seuil.equipement || s.cases.equipement != s.seuil.equipement) throw new InvalidOperationException("le marchand, la run et les cases ne lisent pas l'équipement du seuil");
            if (s.carte.marchand != s.marchand || s.carte.seuil != s.seuil) throw new InvalidOperationException("la carte du butin ne lit pas le marchand et le seuil de la scène");
        }

        internal static Scene Retrouver() => new Scene
        {
            heros = Retrouver<ControleDuHeros>(),
            salle = Retrouver<ControleDeLaSalle>(),
            run = Retrouver<ControleDeLaRun>(),
            horloge = Retrouver<HorlogeDuMorceau>(),
            seuil = Retrouver<ButinDuSeuil>(),
            bourse = Retrouver<BourseDuHeros>(),
            bandeau = Retrouver<BandeauDeLArene>(),
            cases = Retrouver<EmplacementsDuHeros>(),
            marchand = Retrouver<MarchandDeLaHalte>(),
            carte = Retrouver<CarteDuButin>(),
        };

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
