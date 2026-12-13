using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Larsen.Captures
{
    // Le texte du mannequin, dans le groupe « mannequin » : « a-nom-a-cote-du-panneau » (le héros se tient là où le texte,
    // au point du monde, passerait sous le panneau des commandes : le nom est entier à côté du panneau) puis
    // « b-chiffre-hors-du-temps » (le coup qui suit : le nom se tait, le chiffre du coup s'écrit), puis « c-nom-en-combat »
    // (la salle lancée : le panneau est replié en sa rangée d'icônes, le héros se tient là où le point du texte passerait sous le
    // panneau entier, et le nom reste à son point, au-dessus du mannequin, hors de la ligne « Vie »). Chacun échoue si le
    // rectangle du texte, ou du chiffre, sort de la photo ou coupe un rectangle de l'interface.
    // Le mannequin après un coup : dans le groupe « legendes » (photo « arene-au-depart-mannequin », jouée juste après
    // « arene-au-depart-au-clavier »), et dans le groupe « salle » (photo « a-mannequin », que `ScenarioSalle` joue après « a-depart »).
    // Avec la caméra de jeu, qui suit le héros : il s'est avancé à portée du mannequin et l'a frappé d'un vrai coup, hors du
    // temps. Au-dessus du mannequin, son nom est écrit avant le coup ; le coup le tait et écrit son chiffre, « 15 ».
    // L'horloge audio est figée au milieu d'un temps : le coup est hors du temps quelle que soit la cadence de la
    // capture. Le temps du jeu est arrêté, et le scénario mène le héros d'un pas fixe par image jusqu'au coup qui
    // touche. Le combo est remis à zéro ensuite, pour les photos qui suivent.
    static class ScenarioMannequin
    {
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le coup part : à un demi-temps de chaque temps, hors de toute fenêtre.
        const double TEMPS_DU_COUP = 4.5;
        const int IMAGES_DE_POSE = 10;
        const int IMAGES_MAX_POUR_TOUCHER = 300;
        // Le pas que le scénario donne au héros à chaque image, le temps du jeu figé : une image à soixante par seconde.
        const float PAS_DU_HEROS_S = 1f / 60f;
        // La part de l'arène où le héros peut se tenir, depuis son milieu ; le pas de la recherche ; l'écart que le héros
        // garde au mannequin et au cercle de départ, au-delà de leurs rayons.
        const float ARENE_UTILE_M = 8f;
        const float PAS_DE_LA_RECHERCHE_M = 0.5f;
        const float MARGE_DU_MANNEQUIN_M = 0.5f;
        // Le temps du morceau où la salle est lancée, sur une horloge figée : avant l'entrée de la première vague.
        const double TEMPS_DU_LANCEMENT = 6.5;
        // De combien de pixels deux rectangles se coupent : en deçà, ils se touchent.
        internal const float TOLERANCE_PX = 0.5f;

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // La caméra de jeu est là où la scène l'a posée : elle suit le héros depuis son écart.
        [ScenarioDeCapture("legendes", "arene-au-depart-mannequin")]
        static IEnumerator ApresUnCoup(Camera camera)
        {
            var ecart = camera.transform.position - Retrouver<ControleDuHeros>().transform.position;
            var coup = Frapper(camera, ecart);
            while (coup.MoveNext()) yield return coup.Current;
        }

        // Le héros s'avance à portée du mannequin et le frappe d'un vrai coup hors du temps ; la caméra le suit à `ecart`.
        // Échoue si le mannequin garde son nom, ou si le chiffre de ce coup ne s'écrit pas au-dessus de lui.
        public static IEnumerator Frapper(Camera camera, Vector3 ecart)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var combo = Retrouver<ComboDuHeros>();
            var reglages = controle.reglages;
            if (mannequin.CoupsRecus != 0) throw new InvalidOperationException("le mannequin a déjà reçu un coup : « " + mannequin.Ecrit + " »");
            if (mannequin.Ecrit != Mannequin.NOM) throw new InvalidOperationException("le mannequin ne porte pas son nom avant le coup : « " + mannequin.Ecrit + " »");

            Time.timeScale = 0f;
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            source.TempsDsp = horloge.Depart + TEMPS_DU_COUP * (60.0 / horloge.reglages.tempo);

            // De centre à centre : à mi-chemin entre le contact des deux corps et le bout de la portée du coup, du côté du
            // héros. La caméra de jeu le suit.
            float contact = controle.Corps.radius + mannequin.Rayon;
            float bout = AttaqueDuHeros.DeLaSuite(reglages, 0).portee + mannequin.Rayon;
            var versLeHeros = Vector3.ProjectOnPlane(controle.transform.position - mannequin.transform.position, Vector3.up);
            if (versLeHeros == Vector3.zero) versLeHeros = -Vector3.forward;
            var position = mannequin.transform.position + versLeHeros.normalized * ((contact + bout) / 2f);
            position.y = controle.transform.position.y;
            controle.Placer(position);
            camera.transform.position = controle.transform.position + ecart;
            Physics.SyncTransforms();
            yield return null;

            var vers = mannequin.transform.position - controle.transform.position;
            if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z))) throw new InvalidOperationException("l'attaque du héros ne part pas");
            int images = 0;
            while (mannequin.CoupsRecus == 0)
            {
                if (++images > IMAGES_MAX_POUR_TOUCHER) throw new InvalidOperationException("le coup n'a pas touché le mannequin en " + IMAGES_MAX_POUR_TOUCHER + " images");
                controle.Avancer(PAS_DU_HEROS_S);
                yield return null;
            }
            // Le héros finit son coup : il redevient libre, prêt pour les photos qui suivent.
            for (int i = 0; i < IMAGES_MAX_POUR_TOUCHER && controle.Automate.Etat != EtatDuHeros.Libre; i++)
            {
                controle.Avancer(PAS_DU_HEROS_S);
                yield return null;
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (mannequin.CoupsRecus != 1) throw new InvalidOperationException("le mannequin a reçu " + mannequin.CoupsRecus + " coups au lieu d'un");
            float premier = AttaqueDuHeros.DeLaSuite(reglages, 0).degats;
            if (!Mathf.Approximately(mannequin.DerniersDegats, premier))
                throw new InvalidOperationException("le coup hors du temps vaut " + mannequin.DerniersDegats + " au lieu de " + premier + ", le premier coup de la suite : il a été jugé sur le temps");
            if (mannequin.Ecrit.Length > 0 || (mannequin.Toile != null && mannequin.Toile.enabled))
                throw new InvalidOperationException("le mannequin touché écrit encore : « " + mannequin.Ecrit + " »");
            VerifierLeChiffre(camera, controle, horloge, Retrouver<PanneauDesCommandes>(), ChiffresALEcran.TexteDUnCoupPorte(premier));
            combo.Remettre();
        }

        // Le dernier chiffre des dégâts du héros dit `attendu`, et se pose sur l'écran de la photo : dans l'écran, hors de
        // chaque rectangle de l'interface.
        static void VerifierLeChiffre(Camera camera, ControleDuHeros controle, HorlogeDuMorceau horloge, PanneauDesCommandes panneau, string attendu)
        {
            var chiffres = controle.ChiffresFabriques;
            if (chiffres == null || chiffres.Chiffres.Vivants.Count == 0) throw new InvalidOperationException("le coup n'écrit aucun chiffre");
            var vivants = chiffres.Chiffres.Vivants;
            var chiffre = vivants[vivants.Count - 1];
            if (chiffre.texte != attendu) throw new InvalidOperationException("le chiffre dit « " + chiffre.texte + " » au lieu de « " + attendu + " »");
            chiffres.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR);
            if (!chiffre.Montre) throw new InvalidOperationException("le chiffre « " + chiffre.texte + " » ne trouve aucune place libre");
            var rect = chiffre.Rectangle;
            var fautes = new List<string>();
            if (rect.xMin < -TOLERANCE_PX || rect.yMin < -TOLERANCE_PX || rect.xMax > Capture.LARGEUR + TOLERANCE_PX || rect.yMax > Capture.HAUTEUR + TOLERANCE_PX)
                fautes.Add("le chiffre " + rect + " sort de l'écran de " + Capture.LARGEUR + " × " + Capture.HAUTEUR);
            foreach (var rectangle in Interface(controle, horloge, panneau))
                if (Recouvrement(rect, rectangle) > TOLERANCE_PX) fautes.Add("le chiffre " + rect + " coupe " + rectangle);
            if (fautes.Count > 0) throw new InvalidOperationException("le chiffre « " + chiffre.texte + " » est mal posé :\n" + string.Join("\n", fautes));
        }

        // Le texte du mannequin posé sur l'écran de la photo : son rectangle est dans l'écran et ne coupe aucun rectangle de
        // l'interface (les rectangles de chaque écran, plus le panneau des commandes entier quand il se montre), et sa place
        // est libre.
        static void VerifierLeTexte(Camera camera, Mannequin mannequin, ControleDuHeros controle, HorlogeDuMorceau horloge, PanneauDesCommandes panneau)
        {
            mannequin.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR);
            if (mannequin.RectangleDuTexte == null) throw new InvalidOperationException("le mannequin n'a pas de texte posé");
            var texte = mannequin.RectangleDuTexte.Value;
            var fautes = new List<string>();
            if (!(texte.width > 0 && texte.height > 0)) fautes.Add("le texte est vide : " + texte);
            if (texte.xMin < -TOLERANCE_PX || texte.yMin < -TOLERANCE_PX || texte.xMax > Capture.LARGEUR + TOLERANCE_PX || texte.yMax > Capture.HAUTEUR + TOLERANCE_PX)
                fautes.Add("le texte " + texte + " sort de l'écran de " + Capture.LARGEUR + " × " + Capture.HAUTEUR);
            foreach (var rectangle in Interface(controle, horloge, panneau))
                if (Recouvrement(texte, rectangle) > TOLERANCE_PX) fautes.Add("le texte " + texte + " coupe " + rectangle);
            if (!mannequin.TexteLibre) fautes.Add("le mannequin ne trouve aucune place libre pour son texte");
            if (fautes.Count > 0) throw new InvalidOperationException("le texte du mannequin « " + mannequin.Ecrit + " » est mal posé :\n" + string.Join("\n", fautes));
        }

        // Les rectangles de l'interface sur l'écran de la photo, chacun de la fonction de son écran : les deux jauges, la
        // rangée du combo (si le morceau a ses couches), le bandeau et la rangée repliée du panneau, plus le panneau entier quand il
        // se montre.
        static List<Rect> Interface(ControleDuHeros controle, HorlogeDuMorceau horloge, PanneauDesCommandes panneau)
        {
            var r = controle.reglages;
            var liste = new List<Rect>
            {
                JaugeDeVie.Rectangle(r, Capture.HAUTEUR),
                JaugeDeLUltime.Rectangle(r, Capture.HAUTEUR),
                BandeauDeLArene.Rectangle(r, Capture.LARGEUR, Capture.HAUTEUR),
                PanneauDesCommandes.RectangleDuRappel(r),
            };
            if (panneau.Visible) liste.Add(panneau.RectangleALEcran);
            if (horloge.couches != null) liste.Add(CompteurDuCombo.RectangleDeLaRangee(r, horloge.couches, Capture.HAUTEUR));
            return liste;
        }

        // De combien de pixels `a` et `b` se recouvrent, au plus sur un axe ; zéro s'ils ne se recouvrent pas ou se touchent.
        internal static float Recouvrement(Rect a, Rect b)
        {
            float largeur = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            float hauteur = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return largeur > 0 && hauteur > 0 ? Mathf.Min(largeur, hauteur) : 0;
        }

        // Le héros se tient là où le texte du mannequin, posé au point du monde sans plus, passerait sous le panneau des
        // commandes ; il est tiré des mesures de la scène (la caméra de jeu garde son écart au héros), et le scénario échoue
        // s'il n'y en a pas. Le nom est entier à côté du panneau.
        [ScenarioDeCapture("mannequin", "a-nom-a-cote-du-panneau")]
        static IEnumerator NomACoteDuPanneau(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var salle = Retrouver<ControleDeLaSalle>();
            if (mannequin.CoupsRecus != 0) throw new InvalidOperationException("le mannequin a déjà reçu un coup : « " + mannequin.Ecrit + " »");
            if (mannequin.Ecrit != Mannequin.NOM) throw new InvalidOperationException("le mannequin ne porte pas son nom : « " + mannequin.Ecrit + " »");
            if (!panneau.Visible) throw new InvalidOperationException("le panneau des commandes ne se voit pas alors que la salle attend");

            var ecart = camera.transform.position - controle.transform.position;
            var rectDuPanneau = panneau.RectangleALEcran;
            var pointDuTexte = mannequin.transform.position + Vector3.up * controle.reglages.hauteurDuTexteDuMannequin;
            var taille = new Vector2(mannequin.Texte.preferredWidth, mannequin.Texte.preferredHeight);

            var meilleur = ChercherLaPlaceSousLePanneau(camera, controle, mannequin, panneau, salle, ecart, false);
            if (!meilleur.HasValue) throw new InvalidOperationException("aucune place du héros ne met le texte du mannequin sous le panneau : la photo ne montrerait pas le cas");

            controle.Placer(meilleur.Value);
            camera.transform.position = controle.transform.position + ecart;
            Physics.SyncTransforms();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("le héros a lancé la salle en se plaçant : " + salle.Etat);
            if (mannequin.Ecrit != Mannequin.NOM) throw new InvalidOperationException("le mannequin ne porte plus son nom : « " + mannequin.Ecrit + " »");
            if (!panneau.Visible) throw new InvalidOperationException("le panneau des commandes ne se voit plus");
            // La preuve que le cas est là : au point du monde, le texte passerait sous le panneau ; il est ailleurs.
            var point = PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, pointDuTexte);
            if (Recouvrement(new Rect(point - taille / 2, taille), rectDuPanneau) <= TOLERANCE_PX)
                throw new InvalidOperationException("le texte du mannequin ne passerait pas sous le panneau à cette place : la photo ne montre pas le cas");
            VerifierLeTexte(camera, mannequin, controle, horloge, panneau);
            if (Vector2.Distance(mannequin.RectangleDuTexte.Value.center, point) <= TOLERANCE_PX)
                throw new InvalidOperationException("le texte du mannequin est resté au point du monde, sous le panneau");
        }

        // La salle est lancée, le panneau des commandes replié : il ne laisse que sa rangée d'icônes. Le héros se tient là où le
        // texte du mannequin, au point du monde, passerait sous le panneau entier : le nom reste à son point, au-dessus du
        // mannequin, et ne monte ni sur la ligne « Vie » ni sur aucun autre rectangle de l'interface.
        [ScenarioDeCapture("mannequin", "c-nom-en-combat")]
        static IEnumerator NomEnCombat(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var salle = Retrouver<ControleDeLaSalle>();
            if (mannequin.CoupsRecus != 0) mannequin.Remettre();
            if (mannequin.Ecrit != Mannequin.NOM) throw new InvalidOperationException("le mannequin ne porte pas son nom : « " + mannequin.Ecrit + " »");
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend pas avant d'être lancée : " + salle.Etat);

            // Le temps du jeu se fige et le morceau repart sur une horloge audio figée avant la première vague : elle
            // n'entre pas pendant la photo.
            var ecart = camera.transform.position - controle.transform.position;
            Time.timeScale = 0f;
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            source.TempsDsp = horloge.Depart + TEMPS_DU_LANCEMENT * (60.0 / horloge.reglages.tempo);

            // Le cercle de départ passe un instant sous le héros : la salle se lance, puis il reprend sa place.
            var placeDuCercle = salle.depart.position;
            salle.depart.position = new Vector3(controle.transform.position.x, placeDuCercle.y, controle.transform.position.z);
            yield return null;
            salle.depart.position = placeDuCercle;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la salle : " + salle.Etat);
            if (panneau.Visible) throw new InvalidOperationException("le panneau des commandes reste entier pendant le combat");
            if (!panneau.RappelVisible) throw new InvalidOperationException("la rangée repliée du panneau ne se voit pas pendant le combat");

            var meilleur = ChercherLaPlaceSousLePanneau(camera, controle, mannequin, panneau, salle, ecart, true);
            if (!meilleur.HasValue) throw new InvalidOperationException("aucune place du héros ne met le texte du mannequin sous le panneau entier, hors des autres rectangles : la photo ne montrerait pas le cas");
            controle.Placer(meilleur.Value);
            camera.transform.position = controle.transform.position + ecart;
            Physics.SyncTransforms();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle ne combat plus : " + salle.Etat);
            if (panneau.Visible || !panneau.RappelVisible) throw new InvalidOperationException("le panneau n'est pas replié en sa rangée d'icônes");
            if (mannequin.Ecrit != Mannequin.NOM) throw new InvalidOperationException("le mannequin ne porte plus son nom : « " + mannequin.Ecrit + " »");
            VerifierLeTexte(camera, mannequin, controle, horloge, panneau);
            var texte = mannequin.RectangleDuTexte.Value;
            var point = PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, mannequin.transform.position + Vector3.up * controle.reglages.hauteurDuTexteDuMannequin);
            if (Recouvrement(texte, panneau.RectangleALEcran) <= TOLERANCE_PX)
                throw new InvalidOperationException("le texte n'est pas là où le panneau entier se trouvait : la photo ne montre pas le cas");
            if (Vector2.Distance(texte.center, point) > TOLERANCE_PX)
                throw new InvalidOperationException("le texte " + texte + " n'est pas à son point du monde " + point + " alors que ce point est libre");
            var vie = JaugeDeVie.Rectangle(controle.reglages, Capture.HAUTEUR);
            if (Recouvrement(texte, vie) > TOLERANCE_PX)
                throw new InvalidOperationException("le texte " + texte + " est sur la ligne « Vie » " + vie);
        }

        // Le meilleur endroit de l'arène pour le héros : celui où l'ancienne pose du texte du mannequin, au point du monde,
        // entre le plus dans le panneau entier tout en tenant dans l'écran. Il reste hors du cercle de départ, qui lancerait
        // la salle, et à distance du mannequin. `sansLesAutres` demande de plus que ce point soit libre de tout autre
        // rectangle de l'interface (ceux que montre l'écran à cet instant). Nul s'il n'y en a aucun.
        static Vector3? ChercherLaPlaceSousLePanneau(Camera camera, ControleDuHeros controle, Mannequin mannequin, PanneauDesCommandes panneau,
            ControleDeLaSalle salle, Vector3 ecart, bool sansLesAutres)
        {
            var taille = new Vector2(mannequin.Texte.preferredWidth, mannequin.Texte.preferredHeight);
            var ecran = new Rect(0, 0, Capture.LARGEUR, Capture.HAUTEUR);
            var rectDuPanneau = panneau.RectangleALEcran;
            var pointDuTexte = mannequin.transform.position + Vector3.up * controle.reglages.hauteurDuTexteDuMannequin;
            float aDistance = controle.Corps.radius + mannequin.Rayon + MARGE_DU_MANNEQUIN_M;
            float horsDuCercle = salle.reglages.rayonDuDepart + controle.Corps.radius + MARGE_DU_MANNEQUIN_M;
            var autres = sansLesAutres ? Interface(controle, Retrouver<HorlogeDuMorceau>(), panneau) : new List<Rect>();

            var cameraDeDepart = camera.transform.position;
            Vector3? meilleur = null;
            float recouvrementMax = TOLERANCE_PX;
            for (float x = -ARENE_UTILE_M; x <= ARENE_UTILE_M; x += PAS_DE_LA_RECHERCHE_M)
            {
                for (float z = -ARENE_UTILE_M; z <= ARENE_UTILE_M; z += PAS_DE_LA_RECHERCHE_M)
                {
                    var place = new Vector3(x, controle.transform.position.y, z);
                    if (Vector2.Distance(new Vector2(x, z), new Vector2(mannequin.transform.position.x, mannequin.transform.position.z)) < aDistance) continue;
                    if (Vector2.Distance(new Vector2(x, z), new Vector2(salle.depart.position.x, salle.depart.position.z)) < horsDuCercle) continue;
                    camera.transform.position = place + ecart;
                    var centre = PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, pointDuTexte);
                    var ancienne = new Rect(centre - taille / 2, taille);
                    if (ancienne.xMin < 0 || ancienne.yMin < 0 || ancienne.xMax > ecran.xMax || ancienne.yMax > ecran.yMax) continue;
                    if (autres.Exists(r => Recouvrement(ancienne, r) > TOLERANCE_PX)) continue;
                    float recouvrement = Recouvrement(ancienne, rectDuPanneau);
                    if (recouvrement > recouvrementMax)
                    {
                        recouvrementMax = recouvrement;
                        meilleur = place;
                    }
                }
            }
            camera.transform.position = cameraDeDepart;
            return meilleur;
        }

        // Le héros frappe le mannequin d'un vrai coup hors du temps : le nom se tait, et le chiffre du coup, « 15 », s'écrit
        // au-dessus de lui, hors de tout rectangle de l'interface.
        [ScenarioDeCapture("mannequin", "b-chiffre-hors-du-temps")]
        static IEnumerator ChiffreHorsDuTemps(Camera camera)
        {
            var ecart = camera.transform.position - Retrouver<ControleDuHeros>().transform.position;
            var coup = Frapper(camera, ecart);
            while (coup.MoveNext()) yield return coup.Current;
        }

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
