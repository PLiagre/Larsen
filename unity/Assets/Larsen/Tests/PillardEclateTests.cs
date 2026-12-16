using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le pillard éclate en tombant (« Tombé ») : rouge d'abord, aujourd'hui il reste couché.
    //   - Abattu par un coup, il compte tombé à l'image du coup ; il se fige l'arrêt du coup, glisse, et à la fin de sa
    //     glissade son corps ne se voit plus, bien avant son temps à terre, à 30, 60 et 144 images par seconde ; ses éclats
    //     froids partent dans le sens du coup, sous leur plafond, et s'éteignent en leur durée.
    //   - Un type réglé « non » (l'archer) reste couché comme avant.
    //   - Dans la salle livrée, jouée de bout en bout, la vague suivante et la fin de la salle partent à la même image
    //     qu'avec un pillard qui resterait couché.
    public class PillardEclateTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-600, 0, 600);
        const int FREQUENCE = 48000;
        const int TEMPS_DU_COUP = 8;
        const float TOLERANCE = 1e-4f;

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        readonly List<Object> aDetruire = new List<Object>();
        ReglagesDuHeros r;
        ReglagesDuTemps temps;
        ControleDuHeros heros;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;

        [SetUp]
        public void Preparer()
        {
            r = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            aDetruire.Add(r);
            aDetruire.Add(temps);
        }

        [TearDown]
        public void Ranger()
        {
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
        }

        double DureeDUnTemps => 60.0 / temps.tempo;

        // Le héros, et un morceau sur une horloge audio arrêtée, posée au milieu du temps du coup.
        void PoserLeHerosEtLeMorceau()
        {
            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            aDetruire.Add(morceau);
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True, "le morceau ne part pas");
            source.TempsDsp = horloge.Depart + (TEMPS_DU_COUP + 0.25) * DureeDUnTemps;

            var objet = new GameObject("Héros d'essai");
            aDetruire.Add(objet);
            heros = objet.AddComponent<ControleDuHeros>();
            heros.reglages = r;
            heros.horloge = horloge;
            heros.Placer(AILLEURS + Vector3.up);
            Physics.SyncTransforms();
        }

        // Un ennemi du type `type` livré, éveillé, loin devant le héros (il approche sans jamais être à portée).
        ControleDeLEnnemi PoserLEnnemi(string type)
        {
            var reglages = Object.Instantiate(TroisEnnemisTests.CatalogueLivre().Trouver(type));
            aDetruire.Add(reglages);
            var corps = new GameObject("Ennemi d'essai " + type);
            aDetruire.Add(corps);
            corps.AddComponent<MeshFilter>();
            corps.AddComponent<MeshRenderer>();
            var ennemi = corps.AddComponent<ControleDeLEnnemi>();
            ennemi.reglages = reglages;
            ennemi.heros = heros;
            ennemi.horloge = horloge;
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = heros.transform.position + Vector3.forward * (reglages.porteeDeDeclenchement + 10);
            ennemi.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();
            ennemi.Automate.Eveiller();
            return ennemi;
        }

        // Le coup du premier coup de la suite, de toute la vie de l'ennemi, porté du héros vers lui : sa force, sa part du
        // recul et son arrêt, sous leurs plafonds, comme le héros les donne.
        CoupPorte LePremierCoupVers(ControleDeLEnnemi ennemi)
        {
            var ligne = r.suiteDeLAttaque[0].impact;
            var vers = ennemi.transform.position - heros.transform.position;
            var sens = new Vector2(vers.x, vers.z).normalized;
            return new CoupPorte(ligne.force, sens, r.PartDuReculBornee(ligne), ligne.sansArret ? 0 : Mathf.Min(ligne.arret, r.arretSurImageMaximal));
        }

        static bool SeVoit(ControleDeLEnnemi ennemi) => ennemi.GetComponentsInChildren<Renderer>(true).Any(rendu => rendu.enabled);

        double Instant => horloge.Horloge.Instant(horloge.EchantillonsJoues);

        // Rouge d'abord : abattu, le pillard compte tombé à l'image du coup ; figé puis glissant, il se voit ; à l'image où sa
        // glissade finit, il éclate : son corps ne se voit plus et ne touche plus rien, son temps à terre loin d'être passé, et
        // ses éclats partent dans le sens du coup.
        [Test]
        public void AbattuLePillardCompteTombeEtEclateALaFinDeSaGlissade([Values(30, 60, 144)] int images)
        {
            PoserLeHerosEtLeMorceau();
            var pillard = PoserLEnnemi("contact");
            Assert.That(pillard.reglages.eclateEnTombant, Is.True, "le pillard livré n'éclate pas en tombant : le test ne prouve rien");
            int tombes = 0;
            pillard.EstTombe += _ => tombes++;
            var coup = LePremierCoupVers(pillard);
            var depuis = pillard.transform.position;
            long emisAvant = heros.Eclats.Emis;

            pillard.Encaisser(r, pillard.reglages.pointsDeVie, null, coup);
            Assert.That(tombes, Is.EqualTo(1), "le pillard ne compte pas tombé à l'image du coup");
            Assert.That(pillard.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Tombe));
            Assert.That(SeVoit(pillard), Is.True, "le pillard s'efface à l'image même du coup");
            Assert.That(pillard.Automate.Repousse, Is.True, "le coup ne fait pas glisser le pillard : le test ne prouve rien");

            float dt = 1f / images;
            int glissees = 0;
            for (int i = 0; i < 10000 && !pillard.Automate.Eclate; i++)
            {
                pillard.Avancer(dt);
                if (pillard.Automate.Eclate) break;
                glissees++;
                Assert.That(pillard.Automate.Repousse || pillard.Automate.Arret.EnCours, Is.True, "le pillard n'éclate pas à la fin de sa glissade, à " + images + " images/s");
                Assert.That(SeVoit(pillard), Is.True, "le pillard s'efface pendant sa glissade, à " + images + " images/s");
            }
            Assert.That(pillard.Automate.Eclate, Is.True, "le pillard n'éclate pas");
            Assert.That(glissees, Is.GreaterThan(0), "le pillard éclate sans glisser : le test ne prouve rien");
            Assert.That(pillard.Automate.Repousse, Is.False, "le pillard éclate en pleine glissade");
            var glisse = pillard.transform.position - depuis;
            glisse.y = 0;
            Assert.That(glisse.magnitude, Is.EqualTo(coup.partDuRecul * pillard.reglages.distanceDuRecul).Within(1e-3f), "le pillard ne glisse pas de sa part du recul avant d'éclater");
            Assert.That(SeVoit(pillard), Is.False, "le corps du pillard se voit encore à la fin de sa glissade, à " + images + " images/s");
            Assert.That(pillard.CorpsDeLEnnemi.enabled, Is.False, "le corps du pillard éclaté touche encore");
            Assert.That(Instant, Is.LessThan(pillard.Automate.InstantDuCorpsRetire), "son temps à terre est passé : le test ne distingue pas l'éclatement du retrait");
            Assert.That(pillard.Automate.CorpsATerre(Instant), Is.False, "le corps du pillard éclaté est encore à terre");
            Assert.That(tombes, Is.EqualTo(1), "le pillard compte tombé une seconde fois en éclatant");

            int voulus = pillard.reglages.EclatsDeLEclatement;
            Assert.That(voulus, Is.GreaterThan(0), "le pillard n'a pas d'éclats d'éclatement : le test ne prouve rien");
            Assert.That(heros.Eclats.Emis - emisAvant, Is.EqualTo(voulus), "le pillard ne fait pas partir ses éclats en éclatant");
            Assert.That(pillard.EclatsDeSonEclatement, Is.EqualTo(voulus));
            var sens = new Vector3(coup.sens.x, 0, coup.sens.y);
            int vus = 0;
            for (int i = 0; i < heros.Eclats.Capacite; i++)
            {
                if (!heros.Eclats.Vivant(i)) continue;
                vus++;
                Assert.That(Vector3.Dot(heros.Eclats.Vitesse(i).normalized, sens), Is.GreaterThan(0), "un éclat ne part pas dans le sens du coup");
                Assert.That(heros.Eclats.Taille(i), Is.LessThanOrEqualTo(r.tailleMaximaleDUnEclat + TOLERANCE), "un éclat passe la taille maximale");
                Assert.That(heros.Eclats.Couleur(i).a, Is.LessThanOrEqualTo(r.opaciteMaximaleDesTraces + TOLERANCE), "un éclat passe l'opacité maximale des traces");
                Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(heros.Eclats.Couleur(i), CouleurDuDangerTests.CouleurDuDanger()), Is.False, "un éclat est de la couleur du danger");
            }
            Assert.That(vus, Is.EqualTo(voulus), "les éclats de l'éclatement ne sont pas tous en vol");

            float vecu = 0;
            for (int i = 0; i < 10000 && heros.Eclats.Vivants > 0; i++)
            {
                heros.Eclats.Avancer(dt);
                vecu += dt;
            }
            Assert.That(heros.Eclats.Vivants, Is.EqualTo(0), "les éclats du pillard ne s'éteignent pas");
            Assert.That(vecu, Is.EqualTo(pillard.reglages.dureeDesEclatsDeLEclatement).Within(dt + TOLERANCE), "les éclats du pillard ne s'éteignent pas en leur durée");
        }

        // Des éclats d'éclatement réglés au-delà de leur plafond sont ramenés au plafond.
        [Test]
        public void LesEclatsDeLEclatementSontRamenesSousLeurPlafond()
        {
            PoserLeHerosEtLeMorceau();
            var pillard = PoserLEnnemi("contact");
            pillard.reglages.eclatsDeLEclatement = pillard.reglages.eclatsMaximauxDeLEclatement * 3;
            pillard.Encaisser(r, pillard.reglages.pointsDeVie, null, LePremierCoupVers(pillard));
            for (int i = 0; i < 10000 && !pillard.Automate.Eclate; i++) pillard.Avancer(1f / 60);
            Assert.That(pillard.EclatsDeSonEclatement, Is.EqualTo(pillard.reglages.eclatsMaximauxDeLEclatement), "des éclats réglés au-delà du plafond ne sont pas ramenés");
        }

        // Un type réglé « non » (l'archer) reste couché comme avant : sa glissade finie, son corps se voit, à terre, jusqu'à son
        // temps à terre ; aucun éclat ne part.
        [Test]
        public void UnTypeRegleNonResteCoucheCommeAvant()
        {
            PoserLeHerosEtLeMorceau();
            var archer = PoserLEnnemi("tireur");
            Assert.That(archer.reglages.eclateEnTombant, Is.False, "l'archer livré éclate en tombant : le test ne prouve rien");
            long emisAvant = heros.Eclats.Emis;
            archer.Encaisser(r, archer.reglages.pointsDeVie, null, LePremierCoupVers(archer));
            for (int i = 0; i < 10000 && (archer.Automate.Repousse || archer.Automate.Arret.EnCours); i++) archer.Avancer(1f / 60);
            archer.Avancer(1f / 60);
            Assert.That(archer.Automate.Eclate, Is.False, "un type réglé « non » éclate");
            Assert.That(SeVoit(archer), Is.True, "le corps d'un type réglé « non » ne se voit plus après sa glissade");
            Assert.That(archer.Automate.CorpsATerre(Instant), Is.True, "le corps d'un type réglé « non » n'est plus à terre");
            Assert.That(heros.Eclats.Emis, Is.EqualTo(emisAvant), "un type réglé « non » fait partir des éclats");
        }

        // ------------------------------- la salle livrée

        const string CHEMIN_DE_LA_PREMIERE_SALLE = "Assets/Larsen/Salles/Run/serie-1-salle-1.txt";
        static readonly Vector3 AILLEURS_DE_LA_SALLE = new Vector3(900, 0, -900);
        const int TEMPS_MAX = 400;

        // Ce qu'une partie de la salle a vu : l'image de chaque départ de vague, celle de la fin de la salle, les éclatements,
        // et, image par image, les corps encore dans la salle.
        sealed class Partie
        {
            public readonly List<int> departs = new List<int>();
            public int nettoyee = -1;
            public int eclatements;
            public readonly List<int> corps = new List<int>();
        }

        // Joue la première salle de la run en entier, le héros dans le cercle, chaque pillard abattu par le premier coup de la
        // suite à l'image où il sort de la neige ; `pillardQuiResteCouche`, ses pillards sont des pillards livrés réglés « non ».
        Partie JouerLaPremiereSalle(bool pillardQuiResteCouche)
        {
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DE_LA_PREMIERE_SALLE);
            Assert.That(texte, Is.Not.Null, "la première salle n'est pas à " + CHEMIN_DE_LA_PREMIERE_SALLE);
            var reglagesDeLaSalle = AssetDatabase.LoadAssetAtPath<ReglagesDeLaSalle>(SalleEnSceneTests.CHEMIN_DES_REGLAGES);
            var partie = new Partie();
            using (var essai = new SalleLivreeEnEssai(texte.text, reglagesDeLaSalle, AILLEURS_DE_LA_SALLE))
            {
                CatalogueDesEnnemis copie = null;
                ReglagesDeLEnnemi couche = null;
                if (pillardQuiResteCouche)
                {
                    copie = Object.Instantiate(essai.Salle.catalogue);
                    couche = Object.Instantiate(copie.Trouver("contact"));
                    couche.name = copie.Trouver("contact").name;
                    couche.eclateEnTombant = false;
                    copie.types = copie.types.Select(t => t.type == "contact" ? couche : t).ToArray();
                    essai.Salle.catalogue = copie;
                }
                try
                {
                    int image = 0;
                    essai.Salle.UneVagueEstPartie += _ => partie.departs.Add(image);
                    essai.Salle.EstNettoyee += () => partie.nettoyee = image;
                    essai.PlacerLeHerosDansLeCercle();
                    var abattus = new HashSet<ControleDeLEnnemi>();
                    float imageDuJeu = (float)(essai.DureeDUnTemps / SalleLivreeEnEssai.IMAGES_PAR_TEMPS);
                    for (; image < TEMPS_MAX * SalleLivreeEnEssai.IMAGES_PAR_TEMPS && partie.nettoyee < 0; image++)
                    {
                        essai.Image((double)image / SalleLivreeEnEssai.IMAGES_PAR_TEMPS);
                        // Le banc ne fait avancer que les ennemis vivants ; en jeu, chaque ennemi avance à chaque image, tombés
                        // compris : un corps tombé avance ici d'une image, pour glisser puis éclater comme en jeu.
                        foreach (var ennemi in essai.Salle.GetComponentsInChildren<ControleDeLEnnemi>(true).Where(e => !e.EnReserve))
                            if (ennemi.Automate.Etat == EtatDeLEnnemi.Tombe) ennemi.Avancer(imageDuJeu);
                        // Un abattu qui vient d'éclater compte un éclatement ; un corps retiré par la salle sort du compte.
                        foreach (var ennemi in abattus.ToList())
                        {
                            if (ennemi == null) abattus.Remove(ennemi);
                            else if (ennemi.Automate.Eclate)
                            {
                                partie.eclatements++;
                                abattus.Remove(ennemi);
                            }
                        }
                        foreach (var ennemi in essai.Salle.Ennemis.ToList())
                        {
                            if (!ennemi.Touchable) continue;
                            var vers = ennemi.transform.position - essai.Heros.transform.position;
                            var ligne = r.suiteDeLAttaque[0].impact;
                            var coup = new CoupPorte(ligne.force, new Vector2(vers.x, vers.z).normalized, r.PartDuReculBornee(ligne), Mathf.Min(ligne.arret, r.arretSurImageMaximal));
                            ennemi.Encaisser(r, ennemi.reglages.pointsDeVie, null, coup);
                            abattus.Add(ennemi);
                        }
                        partie.corps.Add(essai.Salle.GetComponentsInChildren<ControleDeLEnnemi>(true).Count(e => !e.EnReserve));
                    }
                }
                finally
                {
                    if (copie != null) Object.DestroyImmediate(copie);
                    if (couche != null) Object.DestroyImmediate(couche);
                }
            }
            return partie;
        }

        // Dans la salle livrée, le pillard qui éclate ne fait attendre ni la vague suivante ni la fin de la salle d'une image :
        // elles partent aux mêmes images qu'avec des pillards qui restent couchés. Les deux parties diffèrent bien : les corps
        // éclatés quittent la salle plus tôt.
        [Test]
        public void LaVagueSuivanteEtLaFinDeLaSalleNAttendentPasLEclatement()
        {
            var eclate = JouerLaPremiereSalle(false);
            var couche = JouerLaPremiereSalle(true);
            Assert.That(eclate.nettoyee, Is.GreaterThanOrEqualTo(0), "la salle livrée ne finit pas : le test ne prouve rien");
            Assert.That(eclate.departs, Has.Count.GreaterThan(1), "la salle livrée n'a pas plusieurs vagues : le test ne prouve rien");
            Assert.That(eclate.eclatements, Is.GreaterThan(0), "aucun pillard n'a éclaté : le test ne prouve rien");
            Assert.That(couche.eclatements, Is.EqualTo(0), "un pillard réglé « non » éclate");
            Assert.That(eclate.departs, Is.EqualTo(couche.departs), "l'éclatement change l'image où une vague part");
            Assert.That(eclate.nettoyee, Is.EqualTo(couche.nettoyee), "l'éclatement change l'image où la salle finit");
            int images = Math.Min(eclate.corps.Count, couche.corps.Count);
            Assert.That(Enumerable.Range(0, images).Any(i => eclate.corps[i] < couche.corps[i]), Is.True,
                "les corps éclatés ne quittent pas la salle plus tôt que les corps couchés : les deux parties ne diffèrent pas");
        }
    }
}
