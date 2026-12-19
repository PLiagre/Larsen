using System;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Un ennemi sans scène mené image par image, comme `ControleDeLEnnemi` le mène : à chaque image, le pas de jeu de son
    // automate sur l'horloge audio, vers le héros, et sa place qui suit le pas ; ensuite son animation (`AnimationDeLEnnemi`)
    // lit l'automate, l'horloge et la distance parcourue. Avec le corps livré de son type, un lecteur (`LecteurDuSquelette`)
    // pose son squelette, et `Pose` en lit les os. L'horloge avance d'échantillons entiers au tempo des réglages du temps
    // livrés ; aucun coup n'est résolu : rien ne touche le héros.
    sealed class BancDeLEnnemi : IDisposable
    {
        public const int FREQUENCE = 48000;

        public readonly string type;
        public readonly ReglagesDeLEnnemi reglages;
        public readonly ReglagesDesModeles modeles;
        public readonly CorpsDesEnnemis.CorpsDUnType corps;
        public readonly float tempsDeDetente;
        public readonly Horloge horloge;
        GameObject instance;

        public Ennemi Automate { get; private set; }
        public AnimationDeLEnnemi Animation { get; private set; }
        public Animator Animateur { get; private set; }
        public LecteurDuSquelette Lecteur { get; private set; }
        // Sa place et celle du héros, dans le plan du sol.
        public Vector2 Ici;
        public Vector2 Heros;
        // Les secondes de jeu menées depuis le départ, et les échantillons que l'horloge a joués.
        public double Temps { get; private set; }
        public long Echantillons { get; private set; }
        public double Instant => horloge.Instant(Echantillons);

        // Le type `type` sur ses réglages livrés (copiés), les réglages des modèles livrés sauf `reglagesDesModeles` ; avec
        // `avecLeCorps`, le corps livré de son type posé dans la scène et son lecteur. Avec `dossierDuCorps`, le type porte
        // le corps de ce dossier de Modeles/, lu comme le build le lit, au lieu de son corps livré : rien ne s'enregistre.
        public BancDeLEnnemi(string type, bool avecLeCorps, ReglagesDesModeles reglagesDesModeles = null, string dossierDuCorps = null)
        {
            this.type = type;
            reglages = TroisEnnemisTests.ReglageLivre(type);
            modeles = reglagesDesModeles != null ? reglagesDesModeles : BancDuHeros.ModelesLivres();
            corps = dossierDuCorps != null ? CorpsDesEnnemisAuBuild.Lire(type, dossierDuCorps) : CorpsLivres().Trouver(type);
            Assert.That(corps, Is.Not.Null, "les corps des ennemis livrés n'ont pas de corps pour « " + type + " »");
            Assert.That(corps.Fautes(), Is.Empty, string.Join("\n", corps.Fautes()));
            Assert.That(PosesDuCorpsTests.CorpsLivres().Trouver(type, out var gestes), Is.True, "les réglages des corps n'ont pas les gestes de « " + type + " »");
            tempsDeDetente = gestes.tempsDeDetente;
            var temps = HorlogeDuMorceauTests.ReglagesLivres();
            horloge = new Horloge(CarteDesTemps.ATempoConstant(temps.tempo, 0), FREQUENCE);
            Object.DestroyImmediate(temps);
            if (avecLeCorps)
            {
                instance = Object.Instantiate(corps.corps);
                Animateur = instance.GetComponent<Animator>();
                Assert.That(Animateur, Is.Not.Null, "le corps de « " + type + " » n'a pas d'Animator");
                Lecteur = new LecteurDuSquelette(Animateur, corps.Animations());
            }
            Recommencer();
        }

        public static CorpsDesEnnemis CorpsLivres()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDesEnnemis>(CorpsDesEnnemisAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDesEnnemisAuBuild.CHEMIN + " ne se charge pas");
            return corps;
        }

        // Un ennemi neuf, éveillé, en approche, la vie pleine, le héros à `distanceDuHeros` mètres devant lui ; l'horloge
        // repart du début du morceau ; son animation pose son premier geste, sans fondu.
        public void Recommencer(float distanceDuHeros = 50)
        {
            Automate = new Ennemi(reglages);
            Automate.Eveiller();
            Animation = new AnimationDeLEnnemi(modeles, corps, tempsDeDetente);
            Ici = Vector2.zero;
            Heros = Vector2.up * distanceDuHeros;
            Temps = 0;
            Echantillons = 0;
            Animation.Avancer(Automate, horloge, Echantillons, 0);
        }

        // Le héros vient à mi-portée de déclenchement, devant lui : l'ennemi décide son attaque au pas suivant.
        public void AmenerLeHeros() => Heros = Ici + Vector2.up * (reglages.porteeDeDeclenchement / 2);

        // Une image de `dt` secondes : l'horloge joue ses échantillons, l'automate son pas, sa place suit, l'animation lit.
        public PasDeLEnnemi Image(float dt)
        {
            Temps += dt;
            Echantillons = (long)Math.Floor(Temps * FREQUENCE);
            var pas = Automate.Avancer(dt, Ici, Heros, horloge, Echantillons, 0);
            Ici += pas.Deplacement;
            Animation.Avancer(Automate, horloge, Echantillons, pas.Deplacement.magnitude);
            return pas;
        }

        // La pose du squelette, que le lecteur prend de l'animation.
        public Quaternion[] Pose()
        {
            Assert.That(Lecteur, Is.Not.Null, "le banc n'a pas de corps : il ne pose rien");
            Lecteur.Poser(Animation);
            return SautDePose.LirePose(Animateur);
        }

        public void Dispose()
        {
            Lecteur?.Dispose();
            Lecteur = null;
            if (instance != null) Object.DestroyImmediate(instance);
            if (reglages != null) Object.DestroyImmediate(reglages);
        }
    }
}
