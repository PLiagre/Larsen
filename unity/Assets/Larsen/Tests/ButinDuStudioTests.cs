using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le butin a la forme que le Studio lui a donnée, sur la scène d'essai de la run : un catalogue d'essai range des modèles
    // non cubiques sous `objet:<nom>` ou `arme:<nom>`, et l'habilleur du Studio les pose sur les formes du seuil et de l'étal.
    //   - Chaque objet du fichier d'objets du jeu, posé sur le seuil, montre son modèle : sa plus grande dimension vaut
    //     `tailleDeLObjet` et aucune ne la dépasse, le centre de ses bornes est à `hauteurDeLObjet` au-dessus du seuil, sous
    //     lui un socle plat de `coteDuSocle` × `epaisseurDuSocle`, son dessus au bas du modèle, teint de la couleur de la
    //     rareté, sans ombre portée ; aucune collision, et le cube ne se voit plus. Une liste d'objets vide ne prouve rien.
    //   - Sans modèle, la forme simple reste : le cube se voit, ni modèle ni socle.
    //   - L'échange au seuil montre le modèle de l'objet rendu au sol, ou la forme simple s'il n'en a pas ; la relance ne
    //     laisse rien de visible.
    //   - À la halte, chaque place de l'étal dont l'objet a son modèle le montre, les autres restent des cubes ; l'achat
    //     montre le modèle de l'objet laissé, et la porte passée retire tout.
    // Les contrôles sont des fonctions qui rendent leurs fautes, prouvées sur un modèle déréglé : elles savent échouer.
    public class ButinDuStudioTests : RunEnSceneEnEssai
    {
        // Le nom de la partie qui marque le modèle d'essai d'un objet : on reconnaît ainsi quel modèle une forme porte.
        const string MARQUE = "Marque ";
        const float TOLERANCE_M = 1e-3f;
        static readonly Vector3 LOIN = new Vector3(5000, 0, 5000);

        ReglagesDuDecor decor;

        public override void Setup()
        {
            base.Setup();
            decor = ReglagesDuDecorTests.ReglagesLivres();
        }

        // Un modèle d'essai non cubique, posé loin : une racine tournée et agrandie, un fût décalé de son pivot (la marque de
        // l'objet) et une traverse, chacun avec sa collision de primitive, que l'habillage doit retirer.
        GameObject ModeleDEssai(string nom, int rang)
        {
            var racine = Poser(new GameObject("Modèle d'essai " + nom));
            racine.transform.position = LOIN;
            racine.transform.rotation = Quaternion.Euler(0, 30 + rang * 10, 0);
            racine.transform.localScale = Vector3.one * (1.5f + 0.1f * rang);
            var fut = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fut.name = MARQUE + nom;
            fut.transform.SetParent(racine.transform, false);
            fut.transform.localPosition = new Vector3(0.4f, 1.2f, -0.2f);
            fut.transform.localScale = new Vector3(0.3f, 0.8f + 0.05f * rang, 0.5f);
            var traverse = GameObject.CreatePrimitive(PrimitiveType.Cube);
            traverse.name = "Traverse";
            traverse.transform.SetParent(racine.transform, false);
            traverse.transform.localPosition = new Vector3(-0.3f, 1.5f, 0);
            traverse.transform.localScale = new Vector3(0.6f, 0.1f, 0.1f);
            return racine;
        }

        // Un catalogue d'essai qui range un modèle d'essai pour chaque objet de `avecModele` : sous `objet:<nom>` pour un
        // objet sur deux, sous `arme:<nom>` pour les autres.
        CatalogueDesAssetsStudio CatalogueDEssai(IEnumerable<Objet> avecModele)
        {
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            aDetruire.Add(catalogue);
            int rang = 0;
            foreach (var objet in avecModele)
            {
                string prefixe = rang % 2 == 0 ? HabilleurStudio.PREFIXE_OBJET : HabilleurStudio.PREFIXE_ARME;
                catalogue.objets.Add(new EntreeObjetStudio { cle = prefixe + objet.Nom, modele = ModeleDEssai(objet.Nom, rang) });
                rang++;
            }
            return catalogue;
        }

        HabilleurStudio Habilleur(CatalogueDesAssetsStudio catalogue)
        {
            var habilleur = Poser(new GameObject("Habilleur d'essai")).AddComponent<HabilleurStudio>();
            habilleur.catalogue = catalogue;
            habilleur.decor = decor;
            return habilleur;
        }

        // Les fautes de chaque objet de `objets`, rendues par `fautesDe` ; une seule faute si la liste est vide : un
        // contrôle sur rien ne prouve rien.
        public static List<string> Fautes(IReadOnlyList<Objet> objets, Func<Objet, IEnumerable<string>> fautesDe)
        {
            if (objets == null || objets.Count == 0) return new List<string> { "aucun objet : le contrôle ne prouve rien" };
            return objets.SelectMany(o => fautesDe(o).ToList()).ToList();
        }

        // Les fautes de `forme` habillée pour `objet` : son modèle d'essai, ramené à `tailleDeLObjet`, centré sur `centre`,
        // posé sur son socle teint de `couleur`, sans collision, le cube éteint.
        List<string> FautesDuModele(GameObject forme, Objet objet, Color couleur, Vector3 centre)
        {
            string qui = "« " + objet.Nom + " » : ";
            var fautes = new List<string>();
            if (forme == null) return new List<string> { qui + "aucune forme" };
            if (!forme.activeInHierarchy) fautes.Add(qui + "la forme est cachée");
            var cube = forme.GetComponent<MeshRenderer>();
            if (cube != null && cube.enabled) fautes.Add(qui + "le cube se voit encore sous le modèle");
            if (forme.GetComponentsInChildren<Collider>(true).Length > 0) fautes.Add(qui + "une collision reste sur la forme, le modèle ou le socle");

            var modele = forme.transform.Find(HabilleurStudio.NOM_MODELE);
            if (modele == null) return fautes.Append(qui + "aucun modèle sous la forme").ToList();
            if (modele.Find(MARQUE + objet.Nom) == null) fautes.Add(qui + "la forme ne porte pas le modèle de cet objet");
            if (!HabilleurStudio.Bornes(modele.gameObject, out var bornes)) return fautes.Append(qui + "le modèle n'a aucun rendu visible").ToList();
            float taille = reglagesDuButin.tailleDeLObjet;
            var cotes = new[] { bornes.size.x, bornes.size.y, bornes.size.z };
            if (Mathf.Abs(cotes.Max() - taille) > TOLERANCE_M) fautes.Add(qui + "sa plus grande dimension vaut " + cotes.Max() + " m, pas " + taille + " m");
            if (cotes.Any(c => c > taille + TOLERANCE_M)) fautes.Add(qui + "le modèle dépasse " + taille + " m : " + bornes.size);
            if (Vector3.Distance(bornes.center, centre) > TOLERANCE_M) fautes.Add(qui + "le centre du modèle est à " + bornes.center + ", pas à " + centre);

            var socle = forme.transform.Find(HabilleurStudio.NOM_SOCLE);
            if (socle == null) return fautes.Append(qui + "aucun socle sous le modèle").ToList();
            var rendu = socle.GetComponent<MeshRenderer>();
            if (rendu == null || !rendu.enabled) return fautes.Append(qui + "le socle ne se voit pas").ToList();
            var bloc = new MaterialPropertyBlock();
            rendu.GetPropertyBlock(bloc);
            if (bloc.GetColor("_BaseColor") != couleur) fautes.Add(qui + "le socle a la couleur " + bloc.GetColor("_BaseColor") + ", pas celle de sa rareté " + couleur);
            if (rendu.shadowCastingMode != ShadowCastingMode.Off) fautes.Add(qui + "le socle porte une ombre");
            var duSocle = rendu.bounds;
            var attendu = new Vector3(decor.coteDuSocle, decor.epaisseurDuSocle, decor.coteDuSocle);
            if (Vector3.Distance(duSocle.size, attendu) > TOLERANCE_M) fautes.Add(qui + "le socle mesure " + duSocle.size + ", pas " + attendu);
            if (Mathf.Abs(duSocle.max.y - bornes.min.y) > TOLERANCE_M) fautes.Add(qui + "le dessus du socle est à " + duSocle.max.y + " m, le bas du modèle à " + bornes.min.y + " m");
            if (Vector2.Distance(new Vector2(duSocle.center.x, duSocle.center.z), new Vector2(centre.x, centre.z)) > TOLERANCE_M) fautes.Add(qui + "le socle n'est pas sous le modèle");
            return fautes;
        }

        // Les fautes de `forme` restée simple : le cube se voit, sans modèle ni socle.
        static List<string> FautesDeLaFormeSimple(GameObject forme, string qui)
        {
            var fautes = new List<string>();
            if (forme == null) return new List<string> { qui + " : aucune forme" };
            var cube = forme.GetComponent<MeshRenderer>();
            if (cube == null || !cube.enabled) fautes.Add(qui + " : le cube ne se voit pas");
            if (forme.transform.Find(HabilleurStudio.NOM_MODELE) != null) fautes.Add(qui + " : un modèle est posé sans être au catalogue");
            if (forme.transform.Find(HabilleurStudio.NOM_SOCLE) != null) fautes.Add(qui + " : un socle est posé sans modèle");
            return fautes;
        }

        Vector3 CentreDuSeuil => seuil.Seuil + Vector3.up * reglagesDuButin.hauteurDeLObjet;

        // Laisse l'objet posé sortir de la neige : l'horloge audio avance des temps de sa sortie, plus deux échantillons (la
        // sortie se lit sur un compte d'échantillons entiers), puis le seuil avance. L'objet est alors à son centre.
        void FaireSortirLObjet()
        {
            Assert.That(horloge.Commence, Is.True, "le morceau ne joue pas : la sortie de l'objet ne se prouve pas");
            source.TempsDsp += reglagesDeLaSalle.TempsDApparitionDeLaRecompense * DureeDUnTempsEnCours +2.0 / source.Frequence;
            seuil.Avancer();
        }

        static List<Renderer> RendusVisibles(Component racine) =>
            racine.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToList();

        // Rouge d'abord : chaque objet du fichier d'objets du jeu, posé sur le seuil, montre son modèle, ramené dans
        // `tailleDeLObjet`, centré à `hauteurDeLObjet`, sur son socle à la couleur de sa rareté, sans collision ni cube.
        [Test]
        public void ChaqueObjetDuFichierMontreSonModeleSurLeSeuilSurSonSocle()
        {
            var objets = Butin.Objets;
            Assert.That(objets.Count, Is.EqualTo(15), "le fichier d'objets du jeu n'a pas ses quinze objets");
            var habilleur = Habilleur(CatalogueDEssai(objets));
            var fautes = Fautes(objets, objet =>
            {
                seuil.Poser(objet);
                Assert.That(seuil.FormeVisible, Is.True, "« " + objet.Nom + " » posé ne se voit pas : le test ne prouve rien");
                FaireSortirLObjet();
                habilleur.AppliquerAuButin();
                return FautesDuModele(seuil.Forme, objet, seuil.CouleurDe(objet.Rarete), CentreDuSeuil);
            });
            Assert.That(fautes, Is.Empty, "un objet ne montre pas son modèle comme la règle le dit :\n" + string.Join("\n", fautes));
            Assert.That(RendusVisibles(seuil), Has.Count.EqualTo(3), "le seuil ne montre pas exactement les deux parties du modèle et le socle");
        }

        // Le contrôle sait échouer : une liste vide est une faute, un modèle agrandi, un socle d'une autre couleur et une
        // collision rendue au modèle sont vus.
        [Test]
        public void LeControleDuModeleSaitEchouer()
        {
            Assert.That(Fautes(new List<Objet>(), o => Enumerable.Empty<string>()), Has.Count.EqualTo(1), "une liste d'objets vide passe le contrôle");

            var objet = Butin.Objets[0];
            var habilleur = Habilleur(CatalogueDEssai(new[] { objet }));
            seuil.Poser(objet);
            FaireSortirLObjet();
            habilleur.AppliquerAuButin();
            var couleur = seuil.CouleurDe(objet.Rarete);
            Assert.That(FautesDuModele(seuil.Forme, objet, couleur, CentreDuSeuil), Is.Empty, "le modèle bien posé est refusé : le contrôle ne prouve rien");

            var modele = seuil.Forme.transform.Find(HabilleurStudio.NOM_MODELE);
            modele.localScale *= 2;
            Assert.That(FautesDuModele(seuil.Forme, objet, couleur, CentreDuSeuil), Is.Not.Empty, "un modèle deux fois trop grand passe le contrôle");
            modele.localScale /= 2;
            Assert.That(FautesDuModele(seuil.Forme, objet, Color.white, CentreDuSeuil), Is.Not.Empty, "un socle d'une autre couleur passe le contrôle");
            modele.gameObject.AddComponent<BoxCollider>();
            Assert.That(FautesDuModele(seuil.Forme, objet, couleur, CentreDuSeuil), Is.Not.Empty, "une collision sur le modèle passe le contrôle");
        }

        // Rouge d'abord : un objet sans modèle au catalogue garde sa forme simple, le cube teint de sa rareté.
        [Test]
        public void SansModeleLaFormeSimpleReste()
        {
            var objets = Butin.Objets;
            var avec = objets[0];
            var sans = objets[1];
            var habilleur = Habilleur(CatalogueDEssai(new[] { avec }));
            seuil.Poser(sans);
            habilleur.AppliquerAuButin();
            var fautes = FautesDeLaFormeSimple(seuil.Forme, "« " + sans.Nom + " »");
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            var bloc = new MaterialPropertyBlock();
            seuil.Forme.GetComponent<MeshRenderer>().GetPropertyBlock(bloc);
            Assert.That(bloc.GetColor("_BaseColor"), Is.EqualTo(seuil.CouleurDe(sans.Rarete)), "le cube n'a pas la couleur de sa rareté");

            // Le contrôle sait échouer : la même forme habillée est refusée comme forme simple.
            seuil.Poser(avec);
            habilleur.AppliquerAuButin();
            Assert.That(FautesDeLaFormeSimple(seuil.Forme, avec.Nom), Is.Not.Empty, "une forme habillée passe pour une forme simple");
        }

        // Rouge d'abord : l'échange au seuil montre ce qui revient au sol, son modèle ou sa forme simple, et la relance ne
        // laisse rien de visible sur le seuil.
        [Test]
        public void LEchangeAuSeuilMontreLObjetRenduEtLaRelanceRetireTout()
        {
            string emplacement = Butin.Emplacements[0];
            var trois = Butin.Objets.Where(o => o.Emplacement == emplacement).ToList();
            Assert.That(trois, Has.Count.GreaterThanOrEqualTo(3), "l'emplacement « " + emplacement + " » n'a pas trois objets : le test ne prouve rien");
            var a = trois[0];
            var b = trois[1];
            var c = trois[2];
            var habilleur = Habilleur(CatalogueDEssai(new[] { a, b }));

            equipement.Echanger(emplacement, b);
            seuil.Poser(a);
            FaireSortirLObjet();
            habilleur.AppliquerAuButin();
            Assert.That(FautesDuModele(seuil.Forme, a, seuil.CouleurDe(a.Rarete), CentreDuSeuil), Is.Empty, "« " + a.Nom + " » posé ne montre pas son modèle");

            controle.Placer(seuil.Seuil + Vector3.up);
            Physics.SyncTransforms();
            Assert.That(seuil.Equiper(), Is.True, "le héros sur le seuil n'échange pas");
            Assert.That(seuil.AuSol, Is.SameAs(b));
            habilleur.AppliquerAuButin();
            var fautes = FautesDuModele(seuil.Forme, b, seuil.CouleurDe(b.Rarete), CentreDuSeuil);
            Assert.That(fautes, Is.Empty, "l'objet rendu au sol ne montre pas son modèle :\n" + string.Join("\n", fautes));

            seuil.Poser(c);
            FaireSortirLObjet();
            habilleur.AppliquerAuButin();
            fautes = FautesDeLaFormeSimple(seuil.Forme, "« " + c.Nom + " » posé");
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            Assert.That(seuil.Equiper(), Is.True);
            Assert.That(seuil.AuSol, Is.SameAs(a));
            habilleur.AppliquerAuButin();
            fautes = FautesDuModele(seuil.Forme, a, seuil.CouleurDe(a.Rarete), CentreDuSeuil);
            Assert.That(fautes, Is.Empty, "la forme simple ne reprend pas le modèle de l'objet rendu :\n" + string.Join("\n", fautes));

            Assert.That(seuil.Equiper(), Is.True);
            Assert.That(seuil.AuSol, Is.SameAs(c));
            habilleur.AppliquerAuButin();
            fautes = FautesDeLaFormeSimple(seuil.Forme, "« " + c.Nom + " » rendu au sol");
            Assert.That(fautes, Is.Empty, "l'objet sans modèle rendu au sol garde le modèle du précédent :\n" + string.Join("\n", fautes));

            Assert.That(seuil.Equiper(), Is.True);
            habilleur.AppliquerAuButin();
            Assert.That(RendusVisibles(seuil), Is.Not.Empty, "rien ne se voit sur le seuil avant la relance : le test ne prouve rien");
            relance.Relancer();
            habilleur.AppliquerAuButin();
            Assert.That(seuil.Pose, Is.False);
            Assert.That(RendusVisibles(seuil).Select(r => r.name), Is.Empty, "la relance laisse un modèle, un socle ou un cube visible sur le seuil");
        }

        // Rouge d'abord : à la halte, la place de l'étal dont l'objet a son modèle le montre, sur son socle, et les autres
        // restent des cubes ; l'achat montre le modèle de l'objet laissé à sa place ; la porte passée ne laisse rien de visible.
        [Test]
        public void LEtalMontreLesModelesEtLAchatMontreLObjetLaisse()
        {
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            Image(atteint + PAS);
            Assert.That(marchand.Pose, Is.True, "l'étal ne se montre pas à la halte");
            Assert.That(marchand.Emplacements, Has.Count.GreaterThanOrEqualTo(2), "l'étal n'a pas deux places : le test ne prouve rien");

            string sansModele = marchand.Emplacements[0];
            var habilleur = Habilleur(CatalogueDEssai(Butin.Objets.Where(o => o.Emplacement != sansModele)));
            habilleur.AppliquerAuButin();

            var fautes = new List<string>();
            foreach (var emplacement in marchand.Emplacements)
            {
                var forme = marchand.FormeDe(emplacement);
                if (emplacement == sansModele) fautes.AddRange(FautesDeLaFormeSimple(forme, "la place de « " + emplacement + " »"));
                else
                {
                    var objet = marchand.ObjetDe(emplacement);
                    fautes.AddRange(FautesDuModele(forme, objet, seuil.CouleurDe(objet.Rarete), marchand.PositionDe(emplacement) + Vector3.up * reglagesDuButin.hauteurDeLObjet));
                }
            }
            Assert.That(fautes, Is.Empty, "l'étal ne montre pas ses objets comme la règle le dit :\n" + string.Join("\n", fautes));

            // L'achat à une place dont l'emplacement est porté : l'objet laissé prend la place, avec son modèle.
            string achat = marchand.Emplacements[1];
            var laisse = equipement.Porte(achat);
            if (laisse == null)
            {
                laisse = Butin.Objets.First(o => o.Emplacement == achat && !ReferenceEquals(o, marchand.ObjetDe(achat)));
                equipement.Echanger(achat, laisse);
            }
            run.Run.Bourse.Vider();
            run.Run.Bourse.Ajouter(run.Plan.Prix(Rarete.Legendaire));
            AllerA(achat);
            Assert.That(marchand.Echanger(), Is.True, "l'achat n'a pas lieu : le test ne prouve rien");
            Assert.That(marchand.ObjetDe(achat), Is.SameAs(laisse), "la place ne montre pas l'objet laissé");
            habilleur.AppliquerAuButin();
            fautes = FautesDuModele(marchand.FormeDe(achat), laisse, seuil.CouleurDe(laisse.Rarete), marchand.PositionDe(achat) + Vector3.up * reglagesDuButin.hauteurDeLObjet);
            Assert.That(fautes, Is.Empty, "la place achetée ne montre pas le modèle de l'objet laissé :\n" + string.Join("\n", fautes));

            Franchir(0);
            habilleur.AppliquerAuButin();
            Assert.That(marchand.Pose, Is.False, "l'étal reste après la porte");
            Assert.That(RendusVisibles(marchand).Select(r => r.name), Is.Empty, "la porte passée laisse un modèle, un socle ou une forme visible sur l'étal");
        }
    }
}
